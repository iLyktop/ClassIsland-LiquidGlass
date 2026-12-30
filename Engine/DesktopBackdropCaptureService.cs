using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Text;
using System.Threading;
using Avalonia.Threading;
using SkiaSharp;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public sealed class DesktopBackdropCaptureService : IDisposable
{
	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct BITMAPINFOHEADER
	{
		public uint biSize;

		public int biWidth;

		public int biHeight;

		public ushort biPlanes;

		public ushort biBitCount;

		public uint biCompression;

		public uint biSizeImage;

		public int biXPelsPerMeter;

		public int biYPelsPerMeter;

		public uint biClrUsed;

		public uint biClrImportant;
	}

	private struct BITMAPINFO
	{
		public BITMAPINFOHEADER bmiHeader;

		public uint bmiColors;
	}

	private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

	private readonly object _reqLock = new object();

	private readonly ManualResetEventSlim _wakeEvent = new ManualResetEventSlim(initialState: false);

	private Thread? _workerThread;

	private nint _targetExcludeHwnd;

	private int _reqX;

	private int _reqY;

	private int _reqW;

	private int _reqH;

	private long _lastRequestTicks;

	private volatile bool _disposed;

	private volatile bool _pausedForEditMode;

	private readonly object _frameLock = new object();

	private byte[]? _publishedPixels;

	private byte[]? _backBuffer;

	private int _pubX;

	private int _pubY;

	private int _pubW;

	private int _pubH;

	private long _publishedVersion;

	private long _lastRealCaptureTicks;

	private nint _affinityHwnd;

	private bool _affinityApplied;

	private long _lastAffinityCheckTicks;

	private readonly object _wallpaperLock = new object();

	private SKBitmap? _wallpaperBitmap;

	private string? _lastWallpaperPath;

	private double _lastWallpaperCheckTime = -100.0;

	[ThreadStatic]
	private static SKBitmap? _rtBitmap0;

	[ThreadStatic]
	private static SKBitmap? _rtBitmap1;

	[ThreadStatic]
	private static SKImage? _rtImage0;

	[ThreadStatic]
	private static SKImage? _rtImage1;

	[ThreadStatic]
	private static SKShader? _rtShader0;

	[ThreadStatic]
	private static SKShader? _rtShader1;

	[ThreadStatic]
	private static int _rtSlot;

	[ThreadStatic]
	private static long _rtVersion;

	[ThreadStatic]
	private static int _rtOriginX;

	[ThreadStatic]
	private static int _rtOriginY;

	[ThreadStatic]
	private static int _rtW;

	[ThreadStatic]
	private static int _rtH;

	private int _cachedScreenX;
	private int _cachedScreenY;
	private int _cachedScreenW;
	private int _cachedScreenH;
	private long _lastScreenMetricsTicks;

	private nint _bitBltMemDc;
	private nint _bitBltDib;
	private nint _bitBltOldObj;
	private nint _bitBltBits;
	private int _bitBltW;
	private int _bitBltH;

	private int _unionMinX = int.MaxValue;

	private int _unionMinY = int.MaxValue;

	private int _unionMaxX = int.MinValue;

	private int _unionMaxY = int.MinValue;

	private int _unionCycleMinX = int.MaxValue;

	private int _unionCycleMinY = int.MaxValue;

	private int _unionCycleMaxX = int.MinValue;

	private int _unionCycleMaxY = int.MinValue;

	private long _unionWindowStartTicks;

	private long _affinityJustAppliedTicks;

	private bool _wasAffinityMissing = true;

	private const uint SPI_GETDESKWALLPAPER = 115u;

	private const int SM_CXSCREEN = 0;

	private const int SM_CYSCREEN = 1;

	private const int SM_XVIRTUALSCREEN = 76;

	private const int SM_YVIRTUALSCREEN = 77;

	private const int SM_CXVIRTUALSCREEN = 78;

	private const int SM_CYVIRTUALSCREEN = 79;

	private const uint SRCCOPY = 13369376u;

	private const uint WDA_NONE = 0u;

	private const uint WDA_EXCLUDEFROMCAPTURE = 17u;

	public string LastCaptureModeSummary { get; private set; } = "初始化中";

	public float LastMeasuredLuminance { get; private set; } = 0.25f;

	public double MeasuredCaptureFps { get; private set; }

	public long PublishedVersion => Interlocked.Read(ref _publishedVersion);

	public static DesktopBackdropCaptureService Instance { get; } = new DesktopBackdropCaptureService();

	private DesktopBackdropCaptureService()
	{
	}

	private void GetCachedVirtualScreenBounds(long nowTicks, out int screenX, out int screenY, out int screenW, out int screenH)
	{
		if (_cachedScreenW > 0 && _cachedScreenH > 0 && (nowTicks - _lastScreenMetricsTicks) < Stopwatch.Frequency * 2)
		{
			screenX = _cachedScreenX;
			screenY = _cachedScreenY;
			screenW = _cachedScreenW;
			screenH = _cachedScreenH;
			return;
		}
		int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
		int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
		int vw = GetSystemMetrics(SM_CXVIRTUALSCREEN);
		int vh = GetSystemMetrics(SM_CYVIRTUALSCREEN);
		if (vw <= 0 || vh <= 0)
		{
			vx = 0;
			vy = 0;
			vw = Math.Max(640, GetSystemMetrics(SM_CXSCREEN));
			vh = Math.Max(480, GetSystemMetrics(SM_CYSCREEN));
		}
		screenX = vx;
		screenY = vy;
		screenW = Math.Max(640, vw);
		screenH = Math.Max(480, vh);
		_cachedScreenX = screenX;
		_cachedScreenY = screenY;
		_cachedScreenW = screenW;
		_cachedScreenH = screenH;
		_lastScreenMetricsTicks = nowTicks;
	}

	public SKImage? AcquireBackdropRegion(nint excludeHwnd, int minX, int minY, int maxX, int maxY, out int imgOriginX, out int imgOriginY)
	{
		if (AcquireBackdropBitmap(excludeHwnd, minX, minY, maxX, maxY, out imgOriginX, out imgOriginY) == null)
		{
			return null;
		}
		return _rtSlot != 0 ? _rtImage1 : _rtImage0;
	}

	public SKShader? AcquireBackdropShader(nint excludeHwnd, int minX, int minY, int maxX, int maxY, out int imgOriginX, out int imgOriginY, out int imgWidth, out int imgHeight)
	{
		imgWidth = 0;
		imgHeight = 0;
		if (AcquireBackdropBitmap(excludeHwnd, minX, minY, maxX, maxY, out imgOriginX, out imgOriginY) == null)
		{
			return null;
		}
		SKImage? img = _rtSlot != 0 ? _rtImage1 : _rtImage0;
		if (img == null)
		{
			return null;
		}
		ref SKShader? shaderSlot = ref (_rtSlot != 0 ? ref _rtShader1 : ref _rtShader0);
		shaderSlot ??= img.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
		imgWidth = img.Width;
		imgHeight = img.Height;
		return shaderSlot;
	}

	public unsafe SKBitmap? AcquireBackdropBitmap(nint excludeHwnd, int minX, int minY, int maxX, int maxY, out int imgOriginX, out int imgOriginY)
	{
		imgOriginX = minX;
		imgOriginY = minY;
		if (_disposed || !OperatingSystem.IsWindows() || maxX - minX <= 2 || maxY - minY <= 2)
		{
			return null;
		}
		long timestamp = Stopwatch.GetTimestamp();
		GetCachedVirtualScreenBounds(timestamp, out int vLeft, out int vTop, out int vW, out int vH);
		int vRight = vLeft + vW;
		int vBottom = vTop + vH;
		int unionMinX;
		int unionMinY;
		int unionMaxX;
		int unionMaxY;
		lock (_reqLock)
		{
			if (_unionMaxX < _unionMinX)
			{
				_unionMinX = minX;
				_unionMinY = minY;
				_unionMaxX = maxX;
				_unionMaxY = maxY;
				_unionCycleMinX = minX;
				_unionCycleMinY = minY;
				_unionCycleMaxX = maxX;
				_unionCycleMaxY = maxY;
				_unionWindowStartTicks = timestamp;
			}
			else
			{
				if (minX < _unionMinX || minY < _unionMinY || maxX > _unionMaxX || maxY > _unionMaxY)
				{
					_unionMinX = Math.Min(_unionMinX, minX);
					_unionMinY = Math.Min(_unionMinY, minY);
					_unionMaxX = Math.Max(_unionMaxX, maxX);
					_unionMaxY = Math.Max(_unionMaxY, maxY);
				}
				_unionCycleMinX = Math.Min(_unionCycleMinX, minX);
				_unionCycleMinY = Math.Min(_unionCycleMinY, minY);
				_unionCycleMaxX = Math.Max(_unionCycleMaxX, maxX);
				_unionCycleMaxY = Math.Max(_unionCycleMaxY, maxY);

				long cycleElapsedMs = (timestamp - _unionWindowStartTicks) * 1000 / Stopwatch.Frequency;
				if (cycleElapsedMs > 600)
				{
					// Shrink only after collecting all active islands over a generous 600ms cycle
					_unionMinX = _unionCycleMinX;
					_unionMinY = _unionCycleMinY;
					_unionMaxX = _unionCycleMaxX;
					_unionMaxY = _unionCycleMaxY;
					_unionCycleMinX = minX;
					_unionCycleMinY = minY;
					_unionCycleMaxX = maxX;
					_unionCycleMaxY = maxY;
					_unionWindowStartTicks = timestamp;
				}
			}
			unionMinX = _unionMinX;
			unionMinY = _unionMinY;
			unionMaxX = _unionMaxX;
			unionMaxY = _unionMaxY;
		}
		int num3 = Math.Clamp((unionMinX - 48) >> 6 << 6, vLeft, Math.Max(vLeft, vRight - 64));
		int reqW = Math.Clamp(Math.Clamp((unionMaxX + 48 + 63) >> 6 << 6, num3 + 64, vRight) - num3, 64, 3840);
		int num4 = Math.Clamp((unionMinY - 32) >> 5 << 5, vTop, Math.Max(vTop, vBottom - 64));
		int reqH = Math.Clamp(Math.Clamp((unionMaxY + 32 + 31) >> 5 << 5, num4 + 64, vBottom) - num4, 64, 1080);
		UpdateRequestAndStartWorker(excludeHwnd, num3, num4, reqW, reqH);
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		long rtVersion = 0L;
		int num9 = _rtSlot ^ 1;
		ref SKBitmap? reference = ref (num9 == 0 ? ref _rtBitmap0 : ref _rtBitmap1);
		ref SKImage? reference2 = ref (num9 == 0 ? ref _rtImage0 : ref _rtImage1);
		ref SKShader? shaderRef = ref (num9 == 0 ? ref _rtShader0 : ref _rtShader1);
		nint copiedPixels = IntPtr.Zero;
		long observedVer = Interlocked.Read(ref _publishedVersion);
		if (observedVer > 0 && _rtVersion == observedVer)
		{
			int slot = _rtSlot;
			SKBitmap? cachedBmp = ((slot == 0) ? _rtBitmap0 : _rtBitmap1);
			SKImage? cachedImg = ((slot == 0) ? _rtImage0 : _rtImage1);
			if (cachedBmp != null && cachedImg != null
				&& _rtW == cachedBmp.Width && _rtH == cachedBmp.Height
				&& Interlocked.Read(ref _publishedVersion) == observedVer)
			{
				imgOriginX = _rtOriginX;
				imgOriginY = _rtOriginY;
				return cachedBmp;
			}
		}
		lock (_frameLock)
		{
			if (_publishedPixels != null && _pubW > 0 && _pubH > 0)
			{
				SKBitmap? val = ((_rtSlot == 0) ? _rtBitmap0 : _rtBitmap1);
				SKImage? val2 = ((_rtSlot == 0) ? _rtImage0 : _rtImage1);
				if (val != null && val2 != null && _rtVersion == _publishedVersion && _rtW == _pubW && _rtH == _pubH)
				{
					imgOriginX = _rtOriginX;
					imgOriginY = _rtOriginY;
					return val;
				}
				num5 = _pubX;
				num6 = _pubY;
				num7 = _pubW;
				num8 = _pubH;
				rtVersion = _publishedVersion;
				if (reference == null || reference.Width != num7 || reference.Height != num8)
				{
					shaderRef?.Dispose();
					shaderRef = null;
					reference2?.Dispose();
					reference2 = null;
					reference?.Dispose();
					reference = new SKBitmap(new SKImageInfo(num7, num8, SKColorType.Bgra8888, SKAlphaType.Premul));
				}
				nint pixels = reference.GetPixels();
				int num10 = num7 * num8 * 4;
				if (pixels != IntPtr.Zero && _publishedPixels.Length >= num10)
				{
					fixed (byte* srcPtr = _publishedPixels)
					{
						Buffer.MemoryCopy(srcPtr, (void*)pixels, num10, num10);
					}
					copiedPixels = pixels;
				}
			}
		}
		if (copiedPixels != IntPtr.Zero && reference != null && num7 > 0 && num8 > 0)
		{
			shaderRef?.Dispose();
			shaderRef = null;
			reference2?.Dispose();
			reference2 = SKImage.FromPixels(reference.Info, copiedPixels, reference.RowBytes);
			_rtSlot = num9;
			_rtVersion = rtVersion;
			_rtOriginX = num5;
			_rtOriginY = num6;
			_rtW = num7;
			_rtH = num8;
			imgOriginX = num5;
			imgOriginY = num6;
			return reference;
		}
		SKBitmap? val3 = ((_rtSlot == 0) ? _rtBitmap0 : _rtBitmap1);
		SKImage? val4 = ((_rtSlot == 0) ? _rtImage0 : _rtImage1);
		if (val3 != null && val4 != null)
		{
			imgOriginX = _rtOriginX;
			imgOriginY = _rtOriginY;
			return val3;
		}
		return null;
	}

	public bool TrySampleRegionLuminance(int screenMinX, int screenMinY, int screenMaxX, int screenMaxY, out float luminance)
	{
		return TrySampleRegionLuminance(screenMinX, screenMinY, screenMaxX, screenMaxY, out luminance, updateGlobalSummary: false);
	}

	public bool TrySampleRegionLuminance(int screenMinX, int screenMinY, int screenMaxX, int screenMaxY, out float luminance, bool updateGlobalSummary)
	{
		luminance = LastMeasuredLuminance;
		int reqW = screenMaxX - screenMinX;
		int reqH = screenMaxY - screenMinY;
		if (reqW <= 0 || reqH <= 0)
		{
			return false;
		}
		Span<float> samples = stackalloc float[45];
		int sampleCount = 0;
		lock (_frameLock)
		{
			if (_publishedPixels == null || _pubW <= 0 || _pubH <= 0)
			{
				return false;
			}
			int pubRight = _pubX + _pubW;
			int pubBottom = _pubY + _pubH;
			int ix0 = Math.Max(screenMinX, _pubX);
			int iy0 = Math.Max(screenMinY, _pubY);
			int ix1 = Math.Min(screenMaxX, pubRight);
			int iy1 = Math.Min(screenMaxY, pubBottom);
			int interW = ix1 - ix0;
			int interH = iy1 - iy0;
			// Require meaningful overlap so a sliver at the capture edge cannot misclassify the whole island
			if (interW <= 0 || interH <= 0 || interW * 2 < reqW || interH * 2 < reqH)
			{
				return false;
			}
			int relX0 = ix0 - _pubX;
			int relY0 = iy0 - _pubY;
			for (int i = 0; i < 5; i++)
			{
				int py = Math.Clamp(relY0 + (int)((double)interH * ((i + 0.5) / 5.0)), 0, _pubH - 1);
				int rowOffset = py * _pubW * 4;
				for (int j = 0; j < 9; j++)
				{
					int px = Math.Clamp(relX0 + (int)((double)interW * ((j + 0.5) / 9.0)), 0, _pubW - 1);
					int idx = rowOffset + px * 4;
					if (idx + 2 < _publishedPixels.Length)
					{
						byte b = _publishedPixels[idx];
						byte g = _publishedPixels[idx + 1];
						byte r = _publishedPixels[idx + 2];
						samples[sampleCount++] = (float)((0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0);
					}
				}
			}
		}
		if (sampleCount == 0)
		{
			return false;
		}
		// Compute a 15% trimmed mean outside _frameLock so narrow bright/dark artifacts cannot skew backdrop polarity
		Span<float> used = samples.Slice(0, sampleCount);
		used.Sort();
		int trim = sampleCount >= 10 ? sampleCount / 7 : 0;
		double sum = 0.0;
		int kept = 0;
		for (int i = trim; i < sampleCount - trim; i++)
		{
			sum += used[i];
			kept++;
		}
		luminance = kept > 0 ? (float)(sum / kept) : used[sampleCount / 2];
		if (updateGlobalSummary)
		{
			LastMeasuredLuminance = luminance;
		}
		return true;
	}

	public void SyncCaptureExclusionForWindow(nint hwnd, bool excludeFromCapture)
	{
		if (hwnd == IntPtr.Zero || !OperatingSystem.IsWindows())
		{
			return;
		}
		uint desired = (excludeFromCapture ? 17u : 0u);
		if (GetWindowDisplayAffinity(hwnd, out var pdwAffinity) && pdwAffinity == desired)
		{
			_affinityHwnd = hwnd;
			_affinityApplied = excludeFromCapture;
			return;
		}
		Dispatcher.UIThread.Post((Action)(() =>
		{
			try
			{
				if (!_disposed && hwnd != IntPtr.Zero && IsWindow(hwnd))
				{
					SetWindowDisplayAffinity(hwnd, desired);
					_affinityHwnd = hwnd;
					_affinityApplied = excludeFromCapture;
				}
			}
			catch
			{
			}
		}), DispatcherPriority.Send);
	}

	private void UpdateRequestAndStartWorker(nint excludeHwnd, int reqX, int reqY, int reqW, int reqH)
	{
		long timestamp = Stopwatch.GetTimestamp();
		lock (_reqLock)
		{
			bool num = _reqX != reqX || _reqY != reqY || _reqW != reqW || _reqH != reqH;
			_targetExcludeHwnd = excludeHwnd;
			_reqX = reqX;
			_reqY = reqY;
			_reqW = reqW;
			_reqH = reqH;
			_lastRequestTicks = timestamp;
			if (_workerThread == null && !_disposed)
			{
				_workerThread = new Thread(CaptureWorkerLoop)
				{
					Name = "LiquidGlass.DesktopCapture",
					IsBackground = true,
					Priority = ThreadPriority.AboveNormal
				};
				_workerThread.Start();
			}
			if (num || !_wakeEvent.IsSet)
			{
				_wakeEvent.Set();
			}
		}
	}

	private void CaptureWorkerLoop()
	{
		bool flag = false;
		try
		{
			flag = timeBeginPeriod(1u) == 0;
		}
		catch
		{
		}
		try
		{
			CaptureWorkerLoopCore();
		}
		finally
		{
			if (flag)
			{
				try
				{
					timeEndPeriod(1u);
				}
				catch
				{
				}
			}
		}
	}

	public void SetEditModePaused(nint hwnd, bool paused)
	{
		_pausedForEditMode = paused;
		if (paused)
		{
			lock (_reqLock)
			{
				_lastRequestTicks = 0L;
			}
			_wakeEvent.Reset();
		}
		else
		{
			_wakeEvent.Set();
		}
	}

	private void CaptureWorkerLoopCore()
	{
		using DxgiDesktopDuplicator dxgiDesktopDuplicator = new DxgiDesktopDuplicator();
		long num = 0L;
		long frequency = Stopwatch.Frequency;
		int num2 = -1;
		int num3 = -1;
		int num4 = -1;
		int num5 = -1;
		int num6 = 0;
		long num7 = Stopwatch.GetTimestamp();
		try
		{
			while (!_disposed)
			{
				if (_pausedForEditMode)
				{
					MeasuredCaptureFps = 0.0;
					_wakeEvent.Reset();
					_wakeEvent.Wait(500);
					num7 = Stopwatch.GetTimestamp();
					num6 = 0;
					continue;
				}
				long num8;
				nint targetExcludeHwnd;
				int reqX;
				int reqY;
				int reqW;
				int reqH;
				bool shouldSleep;
				lock (_reqLock)
				{
					num8 = (Stopwatch.GetTimestamp() - _lastRequestTicks) * 1000 / frequency;
					targetExcludeHwnd = _targetExcludeHwnd;
					reqX = _reqX;
					reqY = _reqY;
					reqW = _reqW;
					reqH = _reqH;
					shouldSleep = _pausedForEditMode || num8 > 450 || reqW <= 0 || reqH <= 0;
					if (shouldSleep)
					{
						_wakeEvent.Reset();
					}
				}
				if (shouldSleep)
				{
					MeasuredCaptureFps = 0.0;
					_wakeEvent.Wait(500);
					num7 = Stopwatch.GetTimestamp();
					num6 = 0;
					continue;
				}
				long timestamp = Stopwatch.GetTimestamp();
				bool enableDxgiHardwareCapture = LiquidGlassConfig.EnableDxgiHardwareCapture;
				bool flag = true;
				if (targetExcludeHwnd != IntPtr.Zero && !_pausedForEditMode)
				{
					flag = GetWindowDisplayAffinity(targetExcludeHwnd, out var pdwAffinity) && pdwAffinity == 17;
					if (!flag)
					{
						_wasAffinityMissing = true;
						if ((timestamp - _lastAffinityCheckTicks) * 1000 / frequency > 60)
						{
							_lastAffinityCheckTicks = timestamp;
							SyncCaptureExclusionForWindow(targetExcludeHwnd, excludeFromCapture: true);
						}
					}
					else if (_wasAffinityMissing)
					{
						_wasAffinityMissing = false;
						_affinityJustAppliedTicks = timestamp;
					}
				}
				if (flag && _affinityJustAppliedTicks != 0L && (timestamp - _affinityJustAppliedTicks) * 1000 / frequency < 50)
				{
					flag = false;
				}
				try
				{
					bool flag2 = false;
					bool flag3 = reqX != num2 || reqY != num3 || reqW != num4 || reqH != num5;
					if (flag)
					{
						if (enableDxgiHardwareCapture)
						{
							int num9 = reqX + reqW / 2;
							int num10 = reqY + reqH / 2;
							if ((!dxgiDesktopDuplicator.IsInitialized || !dxgiDesktopDuplicator.ContainsPoint(num9, num10)) && timestamp >= num && !dxgiDesktopDuplicator.TryInitialize(num9, num10))
							{
								num = timestamp + frequency / 8;
							}
							if (dxgiDesktopDuplicator.IsInitialized)
							{
								byte[] array = RentBackBuffer(reqW * reqH * 4);
								bool published = false;
								try
								{
									uint dxgiWaitMs = flag3 ? 4u : (uint)Math.Clamp(1000 / Math.Clamp(LiquidGlassConfig.BackdropCaptureFps, 10, 120), 8, 25);
									DxgiCaptureStatus dxgiCaptureStatus = dxgiDesktopDuplicator.TryCaptureStrip(reqX, reqY, reqW, reqH, array, flag3, dxgiWaitMs);
									if (dxgiCaptureStatus == DxgiCaptureStatus.AccessLost)
									{
										if (dxgiDesktopDuplicator.TryInitialize(num9, num10))
										{
											dxgiCaptureStatus = dxgiDesktopDuplicator.TryCaptureStrip(reqX, reqY, reqW, reqH, array, forceRecropIfNoChange: true, 8u);
										}
										else
										{
											num = timestamp + frequency / 10;
										}
									}
									switch (dxgiCaptureStatus)
									{
									case DxgiCaptureStatus.NewFrame:
										PublishFrame(array, reqX, reqY, reqW, reqH, isRealCapture: true);
										published = true;
										num2 = reqX;
										num3 = reqY;
										num4 = reqW;
										num5 = reqH;
										LastCaptureModeSummary = $"DXGI 硬件实时复制 ({reqW}×{reqH})";
										flag2 = true;
										break;
									case DxgiCaptureStatus.NoChange:
										if (_publishedVersion > 0)
										{
											LastCaptureModeSummary = $"DXGI 硬件静止复用 ({reqW}×{reqH})";
											flag2 = true;
										}
										break;
									}
								}
								finally
								{
									if (!published)
									{
										ReturnBackBuffer(array);
									}
								}
							}
						}
						if (!flag2)
						{
							byte[] array2 = RentBackBuffer(reqW * reqH * 4);
							if (TryCaptureDesktopBitBlt(reqX, reqY, reqW, reqH, array2))
							{
								PublishFrame(array2, reqX, reqY, reqW, reqH, isRealCapture: true);
								num2 = reqX;
								num3 = reqY;
								num4 = reqW;
								num5 = reqH;
								LastCaptureModeSummary = $"BitBlt 实时捕获 ({reqW}×{reqH})";
								flag2 = true;
							}
							else
							{
								ReturnBackBuffer(array2);
							}
						}
					}
					else if (_publishedVersion > 0)
					{
						flag2 = true;
					}
					if (!flag2)
					{
						long num11 = ((_lastRealCaptureTicks > 0) ? ((timestamp - _lastRealCaptureTicks) * 1000 / frequency) : long.MaxValue);
						bool flag4 = IsForegroundFullscreenApp(targetExcludeHwnd);
						if (_publishedVersion > 0 && ((num11 < 2500) | flag4))
						{
							LastCaptureModeSummary = (flag4 ? "全屏应用切换保护（保留真实帧，等待 DXGI 恢复）" : "短暂切换保护（保留上一帧）");
						}
						else
						{
							byte[] array3 = RentBackBuffer(reqW * reqH * 4);
							if (TryCaptureWallpaperStrip(reqX, reqY, reqW, reqH, array3))
							{
								PublishFrame(array3, reqX, reqY, reqW, reqH, isRealCapture: false);
								num2 = reqX;
								num3 = reqY;
								num4 = reqW;
								num5 = reqH;
								LastCaptureModeSummary = "壁纸回退模式";
							}
							else
							{
								ReturnBackBuffer(array3);
							}
						}
					}
				}
				catch
				{
				}
				num6++;
				long timestamp2 = Stopwatch.GetTimestamp();
				double num12 = (double)(timestamp2 - num7) / (double)frequency;
				if (num12 >= 0.5)
				{
					MeasuredCaptureFps = (double)num6 / num12;
					num6 = 0;
					num7 = timestamp2;
				}
				int num13 = Math.Clamp(LiquidGlassConfig.BackdropCaptureFps, 10, 120);
				long num14 = (long)((double)frequency / (double)num13);
				long num15 = timestamp + num14;
				while (!_disposed && !_pausedForEditMode)
				{
					double num16 = (double)(num15 - Stopwatch.GetTimestamp()) * 1000.0 / (double)frequency;
					if (num16 <= 0.15)
					{
						break;
					}
					if (num16 > 1.5)
					{
						Thread.Sleep((int)(num16 - 0.5));
					}
					else if (num16 > 0.6)
					{
						Thread.Sleep(1);
					}
					else
					{
						Thread.Yield();
					}
				}
			}
		}
		finally
		{
			ReleaseBitBltCache();
			nint affinityHwnd = _affinityHwnd;
			if (affinityHwnd != IntPtr.Zero && _affinityApplied)
			{
				_affinityApplied = false;
				try
				{
					if (IsWindow(affinityHwnd))
					{
						SetWindowDisplayAffinity(affinityHwnd, 0u);
					}
				}
				catch
				{
				}
			}
		}
	}

	private static bool IsForegroundFullscreenApp(nint excludeHwnd)
	{
		try
		{
			nint foregroundWindow = GetForegroundWindow();
			if (foregroundWindow == IntPtr.Zero || foregroundWindow == excludeHwnd)
			{
				return false;
			}
			GetWindowThreadProcessId(foregroundWindow, out var lpdwProcessId);
			if (lpdwProcessId == CurrentProcessId)
			{
				return false;
			}
			string windowClassName = GetWindowClassName(foregroundWindow);
			switch (windowClassName)
			{
			case "Progman":
			case "WorkerW":
			case "Shell_TrayWnd":
				return false;
			default:
				if (!windowClassName.Contains("SlideShow", StringComparison.OrdinalIgnoreCase))
				{
					if (!GetWindowRect(foregroundWindow, out var lpRect))
					{
						return false;
					}
					int num = Math.Max(640, GetSystemMetrics(0));
					int num2 = Math.Max(480, GetSystemMetrics(1));
					int num3 = lpRect.Right - lpRect.Left;
					int num4 = lpRect.Bottom - lpRect.Top;
					return num3 >= num - 8 && num4 >= num2 - 8;
				}
				goto case "screenClass";
			case "screenClass":
				return true;
			}
		}
		catch
		{
			return false;
		}
	}

	private byte[] RentBackBuffer(int requiredBytes)
	{
		lock (_frameLock)
		{
			if (_backBuffer != null && _backBuffer.Length >= requiredBytes && _backBuffer.Length <= requiredBytes * 2)
			{
				byte[]? backBuffer = _backBuffer;
				_backBuffer = null;
				return backBuffer;
			}
		}
		return new byte[requiredBytes];
	}

	private void ReturnBackBuffer(byte[]? buffer)
	{
		if (buffer == null)
		{
			return;
		}
		lock (_frameLock)
		{
			if (!_disposed && _backBuffer == null)
			{
				_backBuffer = buffer;
			}
		}
	}

	private void PublishFrame(byte[] pixels, int x, int y, int w, int h, bool isRealCapture)
	{
		lock (_frameLock)
		{
			if (!_disposed)
			{
				_backBuffer = _publishedPixels;
				_publishedPixels = pixels;
				_pubX = x;
				_pubY = y;
				_pubW = w;
				_pubH = h;
				Interlocked.Increment(ref _publishedVersion);
				if (isRealCapture)
				{
					_lastRealCaptureTicks = Stopwatch.GetTimestamp();
				}
			}
		}
	}

	private void ReleaseBitBltCache()
	{
		if (_bitBltMemDc != IntPtr.Zero)
		{
			if (_bitBltOldObj != IntPtr.Zero)
			{
				SelectObject(_bitBltMemDc, _bitBltOldObj);
				_bitBltOldObj = IntPtr.Zero;
			}
			if (_bitBltDib != IntPtr.Zero)
			{
				DeleteObject(_bitBltDib);
				_bitBltDib = IntPtr.Zero;
			}
			DeleteDC(_bitBltMemDc);
			_bitBltMemDc = IntPtr.Zero;
		}
		else if (_bitBltDib != IntPtr.Zero)
		{
			DeleteObject(_bitBltDib);
			_bitBltDib = IntPtr.Zero;
		}
		_bitBltBits = IntPtr.Zero;
		_bitBltW = 0;
		_bitBltH = 0;
	}

	private unsafe static void CopyPixelsOpaqueSimd(uint* src, uint* dst, int pixelCount)
	{
		int i = 0;
		if (Vector256.IsHardwareAccelerated && pixelCount >= 8)
		{
			Vector256<uint> alphaMask = Vector256.Create(0xFF000000u);
			int limit = pixelCount - 7;
			for (; i < limit; i += 8)
			{
				Vector256<uint> v = Vector256.Load(src + i);
				Vector256.Store(Vector256.BitwiseOr(v, alphaMask), dst + i);
			}
		}
		else if (Vector128.IsHardwareAccelerated && pixelCount >= 4)
		{
			Vector128<uint> alphaMask = Vector128.Create(0xFF000000u);
			int limit = pixelCount - 3;
			for (; i < limit; i += 4)
			{
				Vector128<uint> v = Vector128.Load(src + i);
				Vector128.Store(Vector128.BitwiseOr(v, alphaMask), dst + i);
			}
		}
		for (; i < pixelCount; i++)
		{
			dst[i] = src[i] | 0xFF000000u;
		}
	}

	private unsafe bool TryCaptureDesktopBitBlt(int screenX, int screenY, int width, int height, byte[] destBgra)
	{
		nint dC = GetDC(IntPtr.Zero);
		if (dC == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			if (_bitBltMemDc == IntPtr.Zero || _bitBltDib == IntPtr.Zero || _bitBltBits == IntPtr.Zero || _bitBltW != width || _bitBltH != height)
			{
				ReleaseBitBltCache();
				nint memDc = CreateCompatibleDC(dC);
				if (memDc == IntPtr.Zero)
				{
					return false;
				}
				BITMAPINFO pbmi = new BITMAPINFO
				{
					bmiHeader = new BITMAPINFOHEADER
					{
						biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
						biWidth = width,
						biHeight = -height,
						biPlanes = 1,
						biBitCount = 32,
						biCompression = 0u
					}
				};
				nint dib = CreateDIBSection(memDc, ref pbmi, 0u, out var ppvBits, IntPtr.Zero, 0u);
				if (dib == IntPtr.Zero || ppvBits == IntPtr.Zero)
				{
					DeleteDC(memDc);
					return false;
				}
				_bitBltOldObj = SelectObject(memDc, dib);
				_bitBltMemDc = memDc;
				_bitBltDib = dib;
				_bitBltBits = ppvBits;
				_bitBltW = width;
				_bitBltH = height;
			}
			if (!BitBlt(_bitBltMemDc, 0, 0, width, height, dC, screenX, screenY, 13369376u))
			{
				ReleaseBitBltCache();
				return false;
			}
			int pixelCount = width * height;
			if (destBgra.Length < pixelCount * 4)
			{
				return false;
			}
			fixed (byte* dstPtr = destBgra)
			{
				CopyPixelsOpaqueSimd((uint*)_bitBltBits, (uint*)dstPtr, pixelCount);
			}
			return true;
		}
		finally
		{
			ReleaseDC(IntPtr.Zero, dC);
		}
	}

	private bool TryCaptureWallpaperStrip(int screenX, int screenY, int width, int height, byte[] destBgra)
	{
		EnsureWallpaperLoaded(LiquidGlassClock.ElapsedSeconds);
		SKBitmap val = new SKBitmap(new SKImageInfo(width, height, (SKColorType)6, (SKAlphaType)2));
		bool result;
		try
		{
			SKCanvas val2 = new SKCanvas(val);
			try
			{
				int num = Math.Max(1, GetSystemMetrics(0));
				int num2 = Math.Max(1, GetSystemMetrics(1));
				lock (_wallpaperLock)
				{
					if (_wallpaperBitmap != null)
					{
						float num3 = Math.Max((float)num / (float)_wallpaperBitmap.Width, (float)num2 / (float)_wallpaperBitmap.Height);
						float num4 = (float)_wallpaperBitmap.Width * num3;
						float num5 = (float)_wallpaperBitmap.Height * num3;
						float num6 = ((float)num - num4) * 0.5f - (float)screenX;
						float num7 = ((float)num2 - num5) * 0.5f - (float)screenY;
						SKPaint val3 = new SKPaint
						{
							FilterQuality = (SKFilterQuality)1,
							IsAntialias = false
						};
						try
						{
							val2.DrawBitmap(_wallpaperBitmap, new SKRect(num6, num7, num6 + num4, num7 + num5), val3);
						}
						finally
						{
							((IDisposable)val3)?.Dispose();
						}
					}
					else
					{
						val2.Clear(LiquidGlassConfig.IsDarkTheme ? new SKColor((byte)12, (byte)18, (byte)42) : new SKColor((byte)225, (byte)235, (byte)250));
					}
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
			nint pixels = val.GetPixels();
			if (pixels == IntPtr.Zero)
			{
				result = false;
			}
			else
			{
				Marshal.Copy(pixels, destBgra, 0, width * height * 4);
				result = true;
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		return result;
	}

	private void EnsureWallpaperLoaded(double now)
	{
		lock (_wallpaperLock)
		{
			if (_wallpaperBitmap != null && now - _lastWallpaperCheckTime < 15.0)
			{
				return;
			}
			_lastWallpaperCheckTime = now;
			try
			{
				StringBuilder stringBuilder = new StringBuilder(520);
				string text = null;
				if (SystemParametersInfoW(115u, (uint)stringBuilder.Capacity, stringBuilder, 0u))
				{
					string text2 = stringBuilder.ToString().TrimEnd('\0');
					if (!string.IsNullOrWhiteSpace(text2) && File.Exists(text2))
					{
						text = text2;
					}
				}
				if (text == null)
				{
					string text3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
					if (File.Exists(text3))
					{
						text = text3;
					}
				}
				if (text == null || (string.Equals(text, _lastWallpaperPath, StringComparison.OrdinalIgnoreCase) && _wallpaperBitmap != null))
				{
					return;
				}
				using FileStream fileStream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				SKBitmap val = SKBitmap.Decode((Stream)fileStream);
				try
				{
					if (val == null)
					{
						return;
					}
					if (val.Width > 1920)
					{
						float num = 1920f / (float)val.Width;
						SKImageInfo val2 = new SKImageInfo(1920, Math.Max(1, (int)((float)val.Height * num)), (SKColorType)6, (SKAlphaType)2);
						SKBitmap val3 = val.Resize(val2, (SKFilterQuality)2);
						if (val3 != null)
						{
							SKBitmap? wallpaperBitmap = _wallpaperBitmap;
							if (wallpaperBitmap != null)
							{
								((SKNativeObject)wallpaperBitmap).Dispose();
							}
							_wallpaperBitmap = val3;
							_lastWallpaperPath = text;
							return;
						}
					}
					SKBitmap? wallpaperBitmap2 = _wallpaperBitmap;
					if (wallpaperBitmap2 != null)
					{
						((SKNativeObject)wallpaperBitmap2).Dispose();
					}
					_wallpaperBitmap = val.Copy();
					_lastWallpaperPath = text;
				}
				finally
				{
					((IDisposable)val)?.Dispose();
				}
			}
			catch
			{
			}
		}
	}

	private static string GetWindowClassName(nint hwnd)
	{
		StringBuilder stringBuilder = new StringBuilder(128);
		if (GetClassNameW(hwnd, stringBuilder, stringBuilder.Capacity) <= 0)
		{
			return string.Empty;
		}
		return stringBuilder.ToString();
	}

	public void Dispose()
	{
		_disposed = true;
		_wakeEvent.Set();
		Thread? worker;
		lock (_reqLock)
		{
			worker = _workerThread;
		}
		if (worker != null && worker != Thread.CurrentThread && worker.IsAlive)
		{
			try
			{
				worker.Join(400);
			}
			catch
			{
			}
		}
		lock (_wallpaperLock)
		{
			SKBitmap? wallpaperBitmap = _wallpaperBitmap;
			if (wallpaperBitmap != null)
			{
				((SKNativeObject)wallpaperBitmap).Dispose();
			}
			_wallpaperBitmap = null;
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, StringBuilder pvParam, uint fWinIni);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll")]
	private static extern nint GetDC(nint hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(nint hWnd, nint hDC);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

	[DllImport("user32.dll")]
	private static extern bool SetWindowDisplayAffinity(nint hWnd, uint dwAffinity);

	[DllImport("user32.dll")]
	private static extern bool GetWindowDisplayAffinity(nint hWnd, out uint pdwAffinity);

	[DllImport("gdi32.dll")]
	private static extern nint CreateCompatibleDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(nint hdc);

	[DllImport("gdi32.dll")]
	private static extern nint SelectObject(nint hdc, nint hgdiobj);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(nint hObject);

	[DllImport("winmm.dll")]
	private static extern uint timeBeginPeriod(uint uPeriod);

	[DllImport("winmm.dll")]
	private static extern uint timeEndPeriod(uint uPeriod);

	[DllImport("gdi32.dll")]
	private static extern nint CreateDIBSection(nint hdc, ref BITMAPINFO pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

	[DllImport("gdi32.dll")]
	private static extern bool BitBlt(nint hdcDest, int xDest, int yDest, int width, int height, nint hdcSrc, int xSrc, int ySrc, uint rop);
}
