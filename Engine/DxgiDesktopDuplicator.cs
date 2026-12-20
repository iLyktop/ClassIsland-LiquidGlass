using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace ClassIsland.LiquidGlassPlugin.Engine;

internal sealed class DxgiDesktopDuplicator : IDisposable
{
	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DXGI_OUTPUT_DESC
	{
		public unsafe fixed char DeviceName[32];

		public RECT DesktopCoordinates;

		public int AttachedToDesktop;

		public int Rotation;

		public nint Monitor;
	}

	private struct DXGI_OUTDUPL_POINTER_POSITION
	{
		public int X;

		public int Y;

		public int Visible;
	}

	private struct DXGI_OUTDUPL_FRAME_INFO
	{
		public long LastPresentTime;

		public long LastMouseUpdateTime;

		public uint AccumulatedFrames;

		public int RectsCoalesced;

		public int ProtectedContentMaskedOut;

		public DXGI_OUTDUPL_POINTER_POSITION PointerPosition;

		public uint TotalMetadataBufferSize;

		public uint PointerShapeBufferSize;
	}

	private struct D3D11_TEXTURE2D_DESC
	{
		public uint Width;

		public uint Height;

		public uint MipLevels;

		public uint ArraySize;

		public uint Format;

		public uint SampleCount;

		public uint SampleQuality;

		public uint Usage;

		public uint BindFlags;

		public uint CPUAccessFlags;

		public uint MiscFlags;
	}

	private struct D3D11_BOX
	{
		public uint left;

		public uint top;

		public uint front;

		public uint right;

		public uint bottom;

		public uint back;
	}

	private struct D3D11_MAPPED_SUBRESOURCE
	{
		public nint pData;

		public uint RowPitch;

		public uint DepthPitch;
	}

	private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

	private static readonly Guid IID_IDXGIOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");

	private static readonly Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

	private const int DXGI_ERROR_WAIT_TIMEOUT = -2005270489;

	private const int DXGI_ERROR_ACCESS_LOST = -2005270490;

	private const int DXGI_ERROR_INVALID_CALL = -2005270527;

	private const int E_ACCESSDENIED = -2147024891;

	private nint _device;

	private nint _context;

	private nint _duplication;

	private nint _stagingTex;

	private uint _stagingW;

	private uint _stagingH;

	private uint _stagingFormat;

	private nint _cachedFrameTex;

	private uint _cachedW;

	private uint _cachedH;

	private uint _cachedFormat;

	private bool _hasCachedFrame;

	private int _monLeft;

	private int _monTop;

	private int _monRight;

	private int _monBottom;

	private bool _hasAcquiredValidFrame;

	public bool IsInitialized => _duplication != IntPtr.Zero;

	public bool HasCachedFrame
	{
		get
		{
			if (_hasCachedFrame)
			{
				return _cachedFrameTex != IntPtr.Zero;
			}
			return false;
		}
	}

	public int MonitorLeft => _monLeft;

	public int MonitorTop => _monTop;

	public int MonitorRight => _monRight;

	public int MonitorBottom => _monBottom;

	public bool ContainsPoint(int screenX, int screenY)
	{
		if (IsInitialized && screenX >= _monLeft && screenX < _monRight && screenY >= _monTop)
		{
			return screenY < _monBottom;
		}
		return false;
	}

	public unsafe bool TryInitialize(int targetScreenX, int targetScreenY)
	{
		Reset();
		nint ppFactory = IntPtr.Zero;
		nint num = IntPtr.Zero;
		nint num2 = IntPtr.Zero;
		try
		{
			if (CreateDXGIFactory1(in IID_IDXGIFactory1, out ppFactory) < 0 || ppFactory == IntPtr.Zero)
			{
				return false;
			}
			DXGI_OUTPUT_DESC desc = default;
			DXGI_OUTPUT_DESC dXGI_OUTPUT_DESC = default;
			for (uint num3 = 0u; num3 < 16; num3++)
			{
				nint zero = IntPtr.Zero;
				if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)VTable(ppFactory, 12))(ppFactory, num3, &zero) < 0 || zero == IntPtr.Zero)
				{
					break;
				}
				try
				{
					for (uint num4 = 0u; num4 < 16; num4++)
					{
						nint zero2 = IntPtr.Zero;
						if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)VTable(zero, 7))(zero, num4, &zero2) < 0 || zero2 == IntPtr.Zero)
						{
							break;
						}
						try
						{
							if (((delegate* unmanaged[Stdcall]<nint, DXGI_OUTPUT_DESC*, int>)VTable(zero2, 7))(zero2, &dXGI_OUTPUT_DESC) < 0 || dXGI_OUTPUT_DESC.AttachedToDesktop == 0)
							{
								continue;
							}
							RECT desktopCoordinates = dXGI_OUTPUT_DESC.DesktopCoordinates;
							if (targetScreenX >= desktopCoordinates.Left && targetScreenX < desktopCoordinates.Right && targetScreenY >= desktopCoordinates.Top && targetScreenY < desktopCoordinates.Bottom)
							{
								if (TryCreateDuplicationForOutput(zero, zero2, dXGI_OUTPUT_DESC))
								{
									return true;
								}
							}
							else if (num2 == IntPtr.Zero)
							{
								AddRef(zero);
								AddRef(zero2);
								num = zero;
								num2 = zero2;
								desc = dXGI_OUTPUT_DESC;
							}
						}
						finally
						{
							Release(zero2);
						}
					}
				}
				finally
				{
					Release(zero);
				}
			}
			if (num2 != IntPtr.Zero && num != IntPtr.Zero)
			{
				return TryCreateDuplicationForOutput(num, num2, desc);
			}
			return false;
		}
		catch
		{
			Reset();
			return false;
		}
		finally
		{
			Release(num2);
			Release(num);
			Release(ppFactory);
		}
	}

	private unsafe bool TryCreateDuplicationForOutput(nint adapter, nint output, DXGI_OUTPUT_DESC desc)
	{
		nint ppDevice = IntPtr.Zero;
		nint ppImmediateContext = IntPtr.Zero;
		nint ppv = IntPtr.Zero;
		nint zero = IntPtr.Zero;
		try
		{
			uint* pFeatureLevels = stackalloc uint[4] { 45312u, 45056u, 41216u, 40960u };
			if (D3D11CreateDevice(adapter, 0, IntPtr.Zero, 32u, pFeatureLevels, 4u, 7u, out ppDevice, out var _, out ppImmediateContext) < 0 || ppDevice == IntPtr.Zero || ppImmediateContext == IntPtr.Zero)
			{
				return false;
			}
			if (QueryInterface(output, in IID_IDXGIOutput1, out ppv) < 0 || ppv == IntPtr.Zero)
			{
				return false;
			}
			if (((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)VTable(ppv, 22))(ppv, ppDevice, &zero) < 0 || zero == IntPtr.Zero)
			{
				return false;
			}
			_device = ppDevice;
			_context = ppImmediateContext;
			_duplication = zero;
			_monLeft = desc.DesktopCoordinates.Left;
			_monTop = desc.DesktopCoordinates.Top;
			_monRight = desc.DesktopCoordinates.Right;
			_monBottom = desc.DesktopCoordinates.Bottom;
			_hasAcquiredValidFrame = false;
			_hasCachedFrame = false;
			ppDevice = IntPtr.Zero;
			ppImmediateContext = IntPtr.Zero;
			zero = IntPtr.Zero;
			return true;
		}
		finally
		{
			Release(zero);
			Release(ppv);
			Release(ppImmediateContext);
			Release(ppDevice);
		}
	}

	public unsafe DxgiCaptureStatus TryCaptureStrip(int screenX, int screenY, int width, int height, byte[] destBgra, bool forceRecropIfNoChange, uint timeoutMs = 4u)
	{
		if (_duplication == IntPtr.Zero || _device == IntPtr.Zero || _context == IntPtr.Zero)
		{
			return DxgiCaptureStatus.Failed;
		}
		if (width <= 0 || height <= 0 || destBgra.Length < width * height * 4)
		{
			return DxgiCaptureStatus.Failed;
		}
		nint zero = IntPtr.Zero;
		DXGI_OUTDUPL_FRAME_INFO dXGI_OUTDUPL_FRAME_INFO = default;
		int num = ((delegate* unmanaged[Stdcall]<nint, uint, DXGI_OUTDUPL_FRAME_INFO*, nint*, int>)VTable(_duplication, 8))(_duplication, timeoutMs, &dXGI_OUTDUPL_FRAME_INFO, &zero);
		if (num == -2005270489)
		{
			if (forceRecropIfNoChange && _hasCachedFrame && _cachedFrameTex != IntPtr.Zero)
			{
				if (!CopyStripFromTexture(_cachedFrameTex, _cachedW, _cachedH, _cachedFormat, screenX, screenY, width, height, destBgra))
				{
					return DxgiCaptureStatus.NoChange;
				}
				return DxgiCaptureStatus.NewFrame;
			}
			return DxgiCaptureStatus.NoChange;
		}
		if (num == -2005270490 || num == -2147024891 || num == -2005270527)
		{
			Reset();
			return DxgiCaptureStatus.AccessLost;
		}
		if (num < 0 || zero == IntPtr.Zero)
		{
			return DxgiCaptureStatus.Failed;
		}
		nint ppv = IntPtr.Zero;
		try
		{
			if (_hasAcquiredValidFrame && dXGI_OUTDUPL_FRAME_INFO.LastPresentTime == 0L && dXGI_OUTDUPL_FRAME_INFO.AccumulatedFrames == 0)
			{
				if (forceRecropIfNoChange && _hasCachedFrame && _cachedFrameTex != IntPtr.Zero)
				{
					return (!CopyStripFromTexture(_cachedFrameTex, _cachedW, _cachedH, _cachedFormat, screenX, screenY, width, height, destBgra)) ? DxgiCaptureStatus.NoChange : DxgiCaptureStatus.NewFrame;
				}
				return DxgiCaptureStatus.NoChange;
			}
			if (QueryInterface(zero, in IID_ID3D11Texture2D, out ppv) < 0 || ppv == IntPtr.Zero)
			{
				return DxgiCaptureStatus.Failed;
			}
			D3D11_TEXTURE2D_DESC d3D11_TEXTURE2D_DESC = default;
			((delegate* unmanaged[Stdcall]<nint, D3D11_TEXTURE2D_DESC*, void>)VTable(ppv, 10))(ppv, &d3D11_TEXTURE2D_DESC);
			if (d3D11_TEXTURE2D_DESC.Width == 0 || d3D11_TEXTURE2D_DESC.Height == 0)
			{
				return DxgiCaptureStatus.Failed;
			}
			if (EnsureCachedFrameTexture(d3D11_TEXTURE2D_DESC.Width, d3D11_TEXTURE2D_DESC.Height, d3D11_TEXTURE2D_DESC.Format))
			{
				((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)VTable(_context, 47))(_context, _cachedFrameTex, ppv);
				_hasCachedFrame = true;
			}
			if (!CopyStripFromTexture(ppv, d3D11_TEXTURE2D_DESC.Width, d3D11_TEXTURE2D_DESC.Height, d3D11_TEXTURE2D_DESC.Format, screenX, screenY, width, height, destBgra))
			{
				return DxgiCaptureStatus.Failed;
			}
			_hasAcquiredValidFrame = true;
			return DxgiCaptureStatus.NewFrame;
		}
		finally
		{
			Release(ppv);
			Release(zero);
			((delegate* unmanaged[Stdcall]<nint, int>)VTable(_duplication, 14))(_duplication);
		}
	}

	private unsafe bool CopyStripFromTexture(nint sourceTex, uint texW, uint texH, uint format, int screenX, int screenY, int width, int height, byte[] destBgra)
	{
		int relX = screenX - _monLeft;
		int relY = screenY - _monTop;
		int dstOffX = Math.Clamp(relX < 0 ? -relX : 0, 0, width - 1);
		int dstOffY = Math.Clamp(relY < 0 ? -relY : 0, 0, height - 1);
		int num = Math.Clamp(relX, 0, (int)(texW - 1));
		int num2 = Math.Clamp(relY, 0, (int)(texH - 1));
		int num3 = Math.Clamp(width - dstOffX, 1, (int)texW - num);
		int num4 = Math.Clamp(height - dstOffY, 1, (int)texH - num2);
		if (!EnsureStagingTexture((uint)num3, (uint)num4, format))
		{
			return false;
		}
		D3D11_BOX d3D11_BOX = new D3D11_BOX
		{
			left = (uint)num,
			top = (uint)num2,
			front = 0u,
			right = (uint)(num + num3),
			bottom = (uint)(num2 + num4),
			back = 1u
		};
		((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, D3D11_BOX*, void>)VTable(_context, 46))(_context, _stagingTex, 0u, 0u, 0u, 0u, sourceTex, 0u, &d3D11_BOX);
		D3D11_MAPPED_SUBRESOURCE d3D11_MAPPED_SUBRESOURCE = default;
		if (((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, D3D11_MAPPED_SUBRESOURCE*, int>)VTable(_context, 14))(_context, _stagingTex, 0u, 1u, 0u, &d3D11_MAPPED_SUBRESOURCE) < 0 || d3D11_MAPPED_SUBRESOURCE.pData == IntPtr.Zero)
		{
			return false;
		}
		try
		{
			byte* ptr = (byte*)((IntPtr)d3D11_MAPPED_SUBRESOURCE.pData).ToPointer();
			int num5 = width * 4;
			bool isRgba8 = format == 28;
			bool isRgba16F = format == 10;
			bool isR10G10B10A2 = format == 24;
			fixed (byte* ptr2 = destBgra)
			{
				for (int i = 0; i < num4; i++)
				{
					byte* ptr3 = ptr + (nint)i * (nint)d3D11_MAPPED_SUBRESOURCE.RowPitch;
					byte* rowStart = ptr2 + (nint)(dstOffY + i) * (nint)num5;
					byte* ptr4 = rowStart + (nint)dstOffX * 4;
					if (isRgba16F)
					{
						Half* ptr5 = (Half*)ptr3;
						for (int j = 0; j < num3; j++)
						{
							byte b = LinearToSrgbByte((float)ptr5[j * 4]);
							byte b2 = LinearToSrgbByte((float)ptr5[j * 4 + 1]);
							byte b3 = LinearToSrgbByte((float)ptr5[j * 4 + 2]);
							ptr4[j * 4] = b3;
							ptr4[j * 4 + 1] = b2;
							ptr4[j * 4 + 2] = b;
							ptr4[j * 4 + 3] = byte.MaxValue;
						}
					}
					else if (isR10G10B10A2)
					{
						uint* src10 = (uint*)ptr3;
						for (int j = 0; j < num3; j++)
						{
							uint px = src10[j];
							ptr4[j * 4] = (byte)((px >> 22) & 0xFFu);
							ptr4[j * 4 + 1] = (byte)((px >> 12) & 0xFFu);
							ptr4[j * 4 + 2] = (byte)((px >> 2) & 0xFFu);
							ptr4[j * 4 + 3] = byte.MaxValue;
						}
					}
					else if (isRgba8)
					{
						for (int k = 0; k < num3; k++)
						{
							int num7 = k * 4;
							ptr4[num7] = ptr3[num7 + 2];
							ptr4[num7 + 1] = ptr3[num7 + 1];
							ptr4[num7 + 2] = ptr3[num7];
							ptr4[num7 + 3] = byte.MaxValue;
						}
					}
					else
					{
						CopyRowOpaqueSimd((uint*)ptr3, (uint*)ptr4, num3);
					}
					if (dstOffX > 0)
					{
						uint leftEdge = ((uint*)rowStart)[dstOffX];
						uint* rowU32 = (uint*)rowStart;
						for (int m = 0; m < dstOffX; m++)
						{
							rowU32[m] = leftEdge;
						}
					}
					int rightStart = dstOffX + num3;
					if (rightStart < width)
					{
						uint num8 = ((uint*)rowStart)[rightStart - 1];
						uint* ptr7 = (uint*)rowStart;
						for (int m = rightStart; m < width; m++)
						{
							ptr7[m] = num8;
						}
					}
				}
				if (dstOffY > 0)
				{
					byte* topSource = ptr2 + (nint)dstOffY * (nint)num5;
					for (int n = 0; n < dstOffY; n++)
					{
						Buffer.MemoryCopy(topSource, ptr2 + (nint)n * (nint)num5, num5, num5);
					}
				}
				int bottomStart = dstOffY + num4;
				if (bottomStart < height)
				{
					byte* source = ptr2 + (nint)(bottomStart - 1) * (nint)num5;
					for (int n = bottomStart; n < height; n++)
					{
						Buffer.MemoryCopy(source, ptr2 + (nint)n * (nint)num5, num5, num5);
					}
				}
			}
			return true;
		}
		finally
		{
			((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)VTable(_context, 15))(_context, _stagingTex, 0u);
		}
	}

	private static unsafe void CopyRowOpaqueSimd(uint* src, uint* dst, int count)
	{
		int i = 0;
		if (Vector256.IsHardwareAccelerated && count >= 8)
		{
			Vector256<uint> alphaMask = Vector256.Create(0xFF000000u);
			int limit = count - 7;
			for (; i < limit; i += 8)
			{
				Vector256<uint> v = Vector256.Load(src + i) | alphaMask;
				v.Store(dst + i);
			}
		}
		else if (Vector128.IsHardwareAccelerated && count >= 4)
		{
			Vector128<uint> alphaMask = Vector128.Create(0xFF000000u);
			int limit = count - 3;
			for (; i < limit; i += 4)
			{
				Vector128<uint> v = Vector128.Load(src + i) | alphaMask;
				v.Store(dst + i);
			}
		}
		for (; i < count; i++)
		{
			dst[i] = src[i] | 0xFF000000u;
		}
	}

	private static byte LinearToSrgbByte(float linear)
	{
		if (float.IsNaN(linear) || linear <= 0f)
		{
			return 0;
		}
		float num = Math.Clamp(linear, 0f, 1f);
		return (byte)Math.Clamp((int)(((num <= 0.0031308f) ? (num * 12.92f) : (1.055f * MathF.Pow(num, 5f / 12f) - 0.055f)) * 255f + 0.5f), 0, 255);
	}

	private unsafe bool EnsureCachedFrameTexture(uint w, uint h, uint format)
	{
		if (_cachedFrameTex != IntPtr.Zero && _cachedW == w && _cachedH == h && _cachedFormat == format)
		{
			return true;
		}
		Release(_cachedFrameTex);
		_cachedFrameTex = IntPtr.Zero;
		_hasCachedFrame = false;
		D3D11_TEXTURE2D_DESC d3D11_TEXTURE2D_DESC = new D3D11_TEXTURE2D_DESC
		{
			Width = w,
			Height = h,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = format,
			SampleCount = 1u,
			SampleQuality = 0u,
			Usage = 0u,
			BindFlags = 0u,
			CPUAccessFlags = 0u,
			MiscFlags = 0u
		};
		nint zero = IntPtr.Zero;
		if (((delegate* unmanaged[Stdcall]<nint, D3D11_TEXTURE2D_DESC*, nint, nint*, int>)VTable(_device, 5))(_device, &d3D11_TEXTURE2D_DESC, IntPtr.Zero, &zero) < 0 || zero == IntPtr.Zero)
		{
			return false;
		}
		_cachedFrameTex = zero;
		_cachedW = w;
		_cachedH = h;
		_cachedFormat = format;
		return true;
	}

	private unsafe bool EnsureStagingTexture(uint w, uint h, uint format)
	{
		if (_stagingTex != IntPtr.Zero && _stagingW == w && _stagingH == h && _stagingFormat == format)
		{
			return true;
		}
		Release(_stagingTex);
		_stagingTex = IntPtr.Zero;
		D3D11_TEXTURE2D_DESC d3D11_TEXTURE2D_DESC = new D3D11_TEXTURE2D_DESC
		{
			Width = w,
			Height = h,
			MipLevels = 1u,
			ArraySize = 1u,
			Format = format,
			SampleCount = 1u,
			SampleQuality = 0u,
			Usage = 3u,
			BindFlags = 0u,
			CPUAccessFlags = 131072u,
			MiscFlags = 0u
		};
		nint zero = IntPtr.Zero;
		if (((delegate* unmanaged[Stdcall]<nint, D3D11_TEXTURE2D_DESC*, nint, nint*, int>)VTable(_device, 5))(_device, &d3D11_TEXTURE2D_DESC, IntPtr.Zero, &zero) < 0 || zero == IntPtr.Zero)
		{
			return false;
		}
		_stagingTex = zero;
		_stagingW = w;
		_stagingH = h;
		_stagingFormat = format;
		return true;
	}

	public void Reset()
	{
		Release(_cachedFrameTex);
		_cachedFrameTex = IntPtr.Zero;
		_cachedW = (_cachedH = (_cachedFormat = 0u));
		_hasCachedFrame = false;
		Release(_stagingTex);
		_stagingTex = IntPtr.Zero;
		_stagingW = (_stagingH = (_stagingFormat = 0u));
		Release(_duplication);
		_duplication = IntPtr.Zero;
		Release(_context);
		_context = IntPtr.Zero;
		Release(_device);
		_device = IntPtr.Zero;
		_hasAcquiredValidFrame = false;
	}

	public void Dispose()
	{
		Reset();
	}

	private unsafe static void* VTable(nint obj, int slot)
	{
		return *(void**)((nint)(*(IntPtr*)obj) + (nint)slot * (nint)sizeof(void*));
	}

	private unsafe static void AddRef(nint p)
	{
		if (p != IntPtr.Zero)
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)VTable(p, 1))(p);
		}
	}

	private unsafe static void Release(nint p)
	{
		if (p != IntPtr.Zero)
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)VTable(p, 2))(p);
		}
	}

	private unsafe static int QueryInterface(nint p, in Guid iid, out nint ppv)
	{
		fixed (Guid* ptr = &iid)
		{
			fixed (nint* ptr2 = &ppv)
			{
				return ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)VTable(p, 0))(p, ptr, ptr2);
			}
		}
	}

	[DllImport("dxgi.dll")]
	private static extern int CreateDXGIFactory1(in Guid riid, out nint ppFactory);

	[DllImport("d3d11.dll")]
	private unsafe static extern int D3D11CreateDevice(nint pAdapter, int driverType, nint software, uint flags, uint* pFeatureLevels, uint featureLevels, uint sdkVersion, out nint ppDevice, out uint pFeatureLevel, out nint ppImmediateContext);
}
