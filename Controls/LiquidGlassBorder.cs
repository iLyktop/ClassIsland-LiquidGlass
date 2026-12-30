using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using ClassIsland.Core.Assists;
using ClassIsland.LiquidGlassPlugin.Engine;
using SkiaSharp;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public class LiquidGlassBorder : Decorator
{
	private sealed class LiquidGlassDrawOp : ICustomDrawOperation, IEquatable<ICustomDrawOperation>, IDisposable
	{
		private readonly Rect _glassBounds;

		private readonly float _radius;

		private readonly float _strength;

		private readonly float _transparency;

		private readonly float _edgeStart;

		private readonly float _sideBoost;

		private readonly float _time;

		private readonly SKPoint _mouse;

		private readonly float _hover;

		private readonly float _press;

		private readonly SKPoint _ripplePos;

		private readonly float _rippleRadius;

		private readonly float _rippleAlpha;

		private readonly bool _isDark;

		private readonly float _tintR;

		private readonly float _tintG;

		private readonly float _tintB;

		private readonly float _tintA;

		private readonly LiquidGlassBackdropMode _mode;

		private readonly bool _enableShadow;

		private readonly SKPoint _winOrigin;

		private readonly SKSize _winSize;

		private readonly nint _hwnd;

		private readonly PixelPoint _winScreenOrigin;

		[ThreadStatic]
		private static SKMaskFilter? _darkShadowBlur;

		[ThreadStatic]
		private static SKMaskFilter? _lightShadowBlur;

		[ThreadStatic]
		private static SKPaint? _glassPaint;

		[ThreadStatic]
		private static SKPaint? _shadowPaint;

		[ThreadStatic]
		private static SKRoundRect? _shadowRoundRect;

		[ThreadStatic]
		private static SKRuntimeEffectUniforms? _backdropUniforms;

		[ThreadStatic]
		private static SKRuntimeEffectChildren? _backdropChildren;

		[ThreadStatic]
		private static SKRuntimeEffectUniforms? _procUniforms;

		[ThreadStatic]
		private static float[]? _f2Size;

		[ThreadStatic]
		private static float[]? _f2SnapTL;

		[ThreadStatic]
		private static float[]? _f2SnapAxisX;

		[ThreadStatic]
		private static float[]? _f2SnapAxisY;

		[ThreadStatic]
		private static float[]? _f2SnapMaxPx;

		[ThreadStatic]
		private static float[]? _f2Mouse;

		[ThreadStatic]
		private static float[]? _f2RipplePos;

		[ThreadStatic]
		private static float[]? _f2WinOrigin;

		[ThreadStatic]
		private static float[]? _f2WinSize;

		[ThreadStatic]
		private static float[]? _f4Tint;

		public Rect Bounds { get; }

		public LiquidGlassDrawOp(Rect glassBounds, float radius, float strength, float transparency, float edgeStart, float sideBoost, float time, SKPoint mouse, float hover, float press, SKPoint ripplePos, float rippleRadius, float rippleAlpha, bool isDark, float tintR, float tintG, float tintB, float tintA, LiquidGlassBackdropMode mode, bool enableShadow, SKPoint winOrigin, SKSize winSize, nint hwnd, PixelPoint winScreenOrigin)
		{
			_glassBounds = glassBounds;
			Bounds = (Rect)(enableShadow ? new Rect(glassBounds.X - 38.0, glassBounds.Y - 30.0, glassBounds.Width + 76.0, glassBounds.Height + 80.0) : glassBounds);
			_radius = radius;
			_strength = strength;
			_transparency = transparency;
			_edgeStart = edgeStart;
			_sideBoost = sideBoost;
			_time = time;
			_mouse = mouse;
			_hover = hover;
			_press = press;
			_ripplePos = ripplePos;
			_rippleRadius = rippleRadius;
			_rippleAlpha = rippleAlpha;
			_isDark = isDark;
			_tintR = tintR;
			_tintG = tintG;
			_tintB = tintB;
			_tintA = tintA;
			_mode = mode;
			_enableShadow = enableShadow;
			_winOrigin = winOrigin;
			_winSize = winSize;
			_hwnd = hwnd;
			_winScreenOrigin = winScreenOrigin;
		}

		public void Dispose()
		{
		}

		public bool HitTest(Point p)
		{
			if (_mode != LiquidGlassBackdropMode.DesktopCapture)
			{
				return _glassBounds.Contains(p);
			}
			return false;
		}

		public bool Equals(ICustomDrawOperation? other)
		{
			return false;
		}

		public void Render(ImmediateDrawingContext context)
		{
			try
			{
				RenderCore(context);
			}
			catch
			{
			}
		}

		private static float[] Fill2(ref float[]? slot, float a, float b)
		{
			float[] arr = slot ?? (slot = new float[2]);
			arr[0] = a;
			arr[1] = b;
			return arr;
		}

		private static float[] Fill4(ref float[]? slot, float a, float b, float c, float d)
		{
			float[] arr = slot ?? (slot = new float[4]);
			arr[0] = a;
			arr[1] = b;
			arr[2] = c;
			arr[3] = d;
			return arr;
		}

		private void RenderCore(ImmediateDrawingContext context)
		{
			ISkiaSharpApiLeaseFeature val = OptionalFeatureProviderExtensions.TryGetFeature<ISkiaSharpApiLeaseFeature>((IOptionalFeatureProvider)(object)context);
			if (val == null)
			{
				return;
			}
			ISkiaSharpApiLease val2 = val.Lease();
			try
			{
				SKCanvas skCanvas = val2.SkCanvas;
				bool flag = val2.GrContext != null;
				float num = (float)_glassBounds.Width;
				float num2 = (float)_glassBounds.Height;
				float num3 = Math.Clamp(_radius, 1f, Math.Min(num, num2) * 0.5f);
				SKMatrix totalMatrix = skCanvas.TotalMatrix;
				SKPoint val3 = totalMatrix.MapPoint(0f, 0f);
				SKPoint val4 = totalMatrix.MapPoint(1f, 0f);
				SKPoint val5 = totalMatrix.MapPoint(0f, 1f);
				SKPoint val6 = new SKPoint(val4.X - val3.X, val4.Y - val3.Y);
				SKPoint val7 = new SKPoint(val5.X - val3.X, val5.Y - val3.Y);
				float num4 = MathF.Sqrt(val6.X * val6.X + val6.Y * val6.Y);
				float num5 = MathF.Sqrt(val7.X * val7.X + val7.Y * val7.Y);
				float num6 = Math.Clamp((num4 + num5) * 0.5f, 0.5f, 4f);
				if (_enableShadow)
				{
					DrawDropShadow(skCanvas, num, num2, num3, _isDark);
				}
				SKImage? val8 = null;
				SKShader? cachedBackdropShader = null;
				SKShader? ownedBackdropShader = null;
				int backdropImgW = 0;
				int backdropImgH = 0;
				SKBitmap? val10 = null;
				SKPoint snapTL = default;
				SKPoint snapAxisX = new SKPoint(num6, 0f);
				SKPoint snapAxisY = new SKPoint(0f, num6);
				try
				{
					if (_mode == LiquidGlassBackdropMode.DesktopCapture)
					{
						SKPoint val11 = totalMatrix.MapPoint(num, 0f);
						SKPoint val12 = totalMatrix.MapPoint(0f, num2);
						SKPoint val13 = totalMatrix.MapPoint(num, num2);
						float num7 = (float)_winScreenOrigin.X + val3.X;
						float num8 = (float)_winScreenOrigin.Y + val3.Y;
						float y = (float)_winScreenOrigin.X + val11.X;
						float y2 = (float)_winScreenOrigin.Y + val11.Y;
						float x = (float)_winScreenOrigin.X + val12.X;
						float x2 = (float)_winScreenOrigin.Y + val12.Y;
						float y3 = (float)_winScreenOrigin.X + val13.X;
						float y4 = (float)_winScreenOrigin.Y + val13.Y;
						int num9 = (int)Math.Ceiling(20f * num6);
						int num10 = (int)Math.Ceiling(20f * num6);
						int minX = (int)MathF.Floor(MathF.Min(MathF.Min(num7, y), MathF.Min(x, y3))) - num9;
						int minY = (int)MathF.Floor(MathF.Min(MathF.Min(num8, y2), MathF.Min(x2, y4))) - num10;
						int maxX = (int)MathF.Ceiling(MathF.Max(MathF.Max(num7, y), MathF.Max(x, y3))) + num9;
						int maxY = (int)MathF.Ceiling(MathF.Max(MathF.Max(num8, y2), MathF.Max(x2, y4))) + num10;
						if (flag)
						{
							cachedBackdropShader = DesktopBackdropCaptureService.Instance.AcquireBackdropShader(_hwnd, minX, minY, maxX, maxY, out var imgOriginX, out var imgOriginY, out backdropImgW, out backdropImgH);
							if (cachedBackdropShader != null)
							{
								snapTL = new SKPoint(num7 - (float)imgOriginX, num8 - (float)imgOriginY);
								snapAxisX = val6;
								snapAxisY = val7;
							}
						}
						else
						{
							val10 = DesktopBackdropCaptureService.Instance.AcquireBackdropBitmap(_hwnd, minX, minY, maxX, maxY, out var imgOriginX2, out var imgOriginY2);
							if (val10 != null)
							{
								snapTL = new SKPoint(num7 - (float)imgOriginX2, num8 - (float)imgOriginY2);
								snapAxisX = val6;
								snapAxisY = val7;
							}
						}
					}
					else if (((_mode == LiquidGlassBackdropMode.WindowBackdrop) & flag) && val2.SkSurface != null)
					{
						SKRect val14 = totalMatrix.MapRect(new SKRect(0f, 0f, num, num2));
						int num11 = (int)Math.Ceiling(20f * num6);
						int num12 = (int)Math.Ceiling(20f * num6);
						SKRectI clipBounds = val2.SkSurface.Canvas.DeviceClipBounds;
						int num13 = clipBounds.Width > 4 ? clipBounds.Right : Math.Max(4, (int)Math.Ceiling(_winSize.Width * num6));
						int num14 = clipBounds.Height > 4 ? clipBounds.Bottom : Math.Max(4, (int)Math.Ceiling(_winSize.Height * num6));
						int num15 = Math.Clamp((int)Math.Floor(val14.Left) - num11, 0, Math.Max(0, num13 - 2));
						int num16 = Math.Clamp((int)Math.Floor(val14.Top) - num12, 0, Math.Max(0, num14 - 2));
						int num17 = Math.Clamp((int)Math.Ceiling(val14.Right) + num11, Math.Min(num13, num15 + 2), num13);
						int num18 = Math.Clamp((int)Math.Ceiling(val14.Bottom) + num12, Math.Min(num14, num16 + 2), num14);
						SKRectI val15 = new SKRectI(num15, num16, num17, num18);
						if (val15.Width > 2 && val15.Height > 2)
						{
							val8 = val2.SkSurface.Snapshot(val15);
							if (val8 != null)
							{
								ownedBackdropShader = val8.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
								backdropImgW = val8.Width;
								backdropImgH = val8.Height;
								snapTL = new SKPoint(val3.X - (float)val15.Left, val3.Y - (float)val15.Top);
								snapAxisX = val6;
								snapAxisY = val7;
							}
						}
					}
					if (!flag)
					{
						if (_mode == LiquidGlassBackdropMode.DesktopCapture && val10 != null)
						{
							LiquidGlassSoftwareFallback.RenderBackdropGlass(skCanvas, val10, num, num2, num3, num6, _strength, _transparency, _edgeStart, _sideBoost, _isDark, snapTL, snapAxisX, snapAxisY, _mouse);
						}
						else
						{
							DrawSimpleGlassFallback(skCanvas, num, num2, num3, _isDark, _transparency);
						}
						return;
					}
					SKShader? backdropShader = ownedBackdropShader ?? cachedBackdropShader;
					SKRuntimeEffect? glassBackdropEffect = LiquidGlassShaderEngine.GlassBackdropEffect;
					if (backdropShader != null && glassBackdropEffect != null)
					{
						SKRuntimeEffectUniforms val18 = _backdropUniforms ?? (_backdropUniforms = new SKRuntimeEffectUniforms(glassBackdropEffect));
						val18["uSize"] = Fill2(ref _f2Size, num, num2);
						val18["uSnapTL"] = Fill2(ref _f2SnapTL, snapTL.X, snapTL.Y);
						val18["uSnapAxisX"] = Fill2(ref _f2SnapAxisX, snapAxisX.X, snapAxisX.Y);
						val18["uSnapAxisY"] = Fill2(ref _f2SnapAxisY, snapAxisY.X, snapAxisY.Y);
						val18["uSnapMaxPx"] = Fill2(ref _f2SnapMaxPx, Math.Max(1f, (float)backdropImgW - 0.5f), Math.Max(1f, (float)backdropImgH - 0.5f));
						val18["uRadius"] = num3;
						val18["uDpi"] = num6;
						val18["uStrength"] = _strength;
						val18["uTransparency"] = _transparency;
						val18["uEdgeStart"] = _edgeStart;
						val18["uSideBoost"] = _sideBoost;
						val18["uTime"] = _time;
						val18["uMouse"] = Fill2(ref _f2Mouse, _mouse.X, _mouse.Y);
						val18["uHover"] = _hover;
						val18["uPress"] = _press;
						val18["uRipplePos"] = Fill2(ref _f2RipplePos, _ripplePos.X, _ripplePos.Y);
						val18["uRippleRadius"] = _rippleRadius;
						val18["uRippleAlpha"] = _rippleAlpha;
						val18["uIsDark"] = _isDark ? 1f : 0f;
						val18["uTint"] = Fill4(ref _f4Tint, _tintR, _tintG, _tintB, _tintA);
						SKRuntimeEffectChildren val20 = _backdropChildren ?? (_backdropChildren = new SKRuntimeEffectChildren(glassBackdropEffect));
						val20["uBackdrop"] = backdropShader;
						SKShader? val21 = glassBackdropEffect.ToShader(false, val18, val20);
						try
						{
							if (val21 != null)
							{
								SKPaint paint = _glassPaint ?? (_glassPaint = new SKPaint
								{
									IsAntialias = true,
									FilterQuality = SKFilterQuality.Low
								});
								paint.Shader = val21;
								try
								{
									skCanvas.DrawRect(0f, 0f, num, num2, paint);
									return;
								}
								finally
								{
									paint.Shader = null;
								}
							}
						}
						finally
						{
							val21?.Dispose();
						}
					}
					SKRuntimeEffect? glassProceduralEffect = LiquidGlassShaderEngine.GlassProceduralEffect;
					if (glassProceduralEffect != null)
					{
						SKRuntimeEffectUniforms val23 = _procUniforms ?? (_procUniforms = new SKRuntimeEffectUniforms(glassProceduralEffect));
						val23["uSize"] = Fill2(ref _f2Size, num, num2);
						val23["uWinOrigin"] = Fill2(ref _f2WinOrigin, _winOrigin.X, _winOrigin.Y);
						val23["uWinSize"] = Fill2(ref _f2WinSize, _winSize.Width, _winSize.Height);
						val23["uRadius"] = num3;
						val23["uDpi"] = num6;
						val23["uStrength"] = _strength;
						val23["uTransparency"] = _transparency;
						val23["uEdgeStart"] = _edgeStart;
						val23["uSideBoost"] = _sideBoost;
						val23["uTime"] = _time;
						val23["uMouse"] = Fill2(ref _f2Mouse, _mouse.X, _mouse.Y);
						val23["uHover"] = _hover;
						val23["uPress"] = _press;
						val23["uRipplePos"] = Fill2(ref _f2RipplePos, _ripplePos.X, _ripplePos.Y);
						val23["uRippleRadius"] = _rippleRadius;
						val23["uRippleAlpha"] = _rippleAlpha;
						val23["uIsDark"] = _isDark ? 1f : 0f;
						val23["uTint"] = Fill4(ref _f4Tint, _tintR, _tintG, _tintB, _tintA);
						SKShader? val24 = glassProceduralEffect.ToShader(false, val23);
						try
						{
							if (val24 != null)
							{
								SKPaint paint = _glassPaint ?? (_glassPaint = new SKPaint
								{
									IsAntialias = true,
									FilterQuality = SKFilterQuality.Low
								});
								paint.Shader = val24;
								try
								{
									skCanvas.DrawRect(0f, 0f, num, num2, paint);
									return;
								}
								finally
								{
									paint.Shader = null;
								}
							}
						}
						finally
						{
							val24?.Dispose();
						}
					}
					DrawSimpleGlassFallback(skCanvas, num, num2, num3, _isDark, _transparency);
				}
				finally
				{
					if (ownedBackdropShader != null && _backdropChildren != null)
					{
						_backdropChildren["uBackdrop"] = null;
					}
					ownedBackdropShader?.Dispose();
					if (val8 != null)
					{
						((SKNativeObject)val8).Dispose();
					}
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}

		private static void DrawSimpleGlassFallback(SKCanvas skCanvas, float w, float h, float rd, bool isDark, float transparency)
		{
			SKRoundRect val = new SKRoundRect(new SKRect(0f, 0f, w, h), rd, rd);
			try
			{
				byte b = (byte)Math.Clamp((int)((1f - transparency * 0.65f) * 185f), 45, 195);
				SKPaint val2 = new SKPaint
				{
					Color = (isDark ? new SKColor((byte)28, (byte)36, (byte)62, b) : new SKColor(byte.MaxValue, byte.MaxValue, byte.MaxValue, b)),
					IsAntialias = true
				};
				try
				{
					skCanvas.DrawRoundRect(val, val2);
					SKPaint val3 = new SKPaint
					{
						Color = (isDark ? new SKColor(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)120) : new SKColor((byte)80, (byte)100, (byte)145, (byte)95)),
						Style = (SKPaintStyle)1,
						StrokeWidth = 1f,
						IsAntialias = true
					};
					try
					{
						skCanvas.DrawRoundRect(val, val3);
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
		}

		private static void DrawDropShadow(SKCanvas canvas, float w, float h, float rd, bool isDark)
		{
			SKMaskFilter maskFilter = (isDark ? (_darkShadowBlur ?? (_darkShadowBlur = SKMaskFilter.CreateBlur((SKBlurStyle)0, 11f))) : (_lightShadowBlur ?? (_lightShadowBlur = SKMaskFilter.CreateBlur((SKBlurStyle)0, 8f))));
			SKPaint paint = _shadowPaint ?? (_shadowPaint = new SKPaint
			{
				IsAntialias = true
			});
			paint.Color = (isDark ? new SKColor((byte)0, (byte)0, (byte)0, (byte)84) : new SKColor((byte)15, (byte)28, (byte)65, (byte)34));
			paint.MaskFilter = maskFilter;
			SKRoundRect rr = _shadowRoundRect ?? (_shadowRoundRect = new SKRoundRect());
			rr.SetRect(new SKRect(1f, 6f, w - 1f, h + 6f), rd, rd);
			canvas.DrawRoundRect(rr, paint);
		}
	}

	public static readonly StyledProperty<CornerRadius> CornerRadiusProperty;

	public static readonly StyledProperty<Color> TintColorProperty;

	public static readonly StyledProperty<double> TintOpacityProperty;

	public static readonly StyledProperty<LiquidGlassBackdropMode> BackdropModeProperty;

	public static readonly StyledProperty<bool> EnableJellyProperty;

	public static readonly StyledProperty<bool> EnableShadowProperty;

	public static readonly StyledProperty<double> StrengthMultiplierProperty;

	public static readonly StyledProperty<double?> TransparencyOverrideProperty;

	private double _scaleX = 1.0;

	private double _scaleY = 1.0;

	private double _velX;

	private double _velY;

	private double _targetScaleX = 1.0;

	private double _targetScaleY = 1.0;

	private double _hoverLevel;

	private double _targetHover;

	private double _pressLevel;

	private double _targetPress;

	private Point _mousePos = new Point(60.0, 0.0);

	private Point _targetMousePos = new Point(60.0, 0.0);

	private bool _hasMousePos;

	private Point _ripplePos;

	private double _rippleRadius;

	private double _rippleAlpha;

	private bool _fastSubscribed;

	private bool _ambientSubscribed;

	private double _lastAmbientRenderTime;

	private ScaleTransform? _jellyTransform;

	private bool _adaptiveGlassDark = true;

	private double _lastAdaptiveLuminanceSampleTime = -1.0;

	private long _lastRenderedBackdropVersion = -1L;

	private long _lastLuminanceBackdropVersion = -1L;

	private bool _lastRenderedIsDark;

	private double _lastRenderedWidth;

	private double _lastRenderedHeight;

	private WeakReference<TopLevel>? _cachedTopLevel;

	private bool _hasAdaptiveSample;

	private bool _wasInEditMode;

	private Color _cachedEditFillColor;

	private SolidColorBrush? _cachedEditFillBrush;

	private bool _cachedEditStrokeIsDark;

	private Pen? _cachedEditStrokePen;

	public CornerRadius CornerRadius
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<CornerRadius>(CornerRadiusProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<CornerRadius>(CornerRadiusProperty, value, (BindingPriority)0);
		}
	}

	public Color TintColor
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<Color>(TintColorProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<Color>(TintColorProperty, value, (BindingPriority)0);
		}
	}

	public double TintOpacity
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<double>(TintOpacityProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<double>(TintOpacityProperty, value, (BindingPriority)0);
		}
	}

	public LiquidGlassBackdropMode BackdropMode
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<LiquidGlassBackdropMode>(BackdropModeProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<LiquidGlassBackdropMode>(BackdropModeProperty, value, (BindingPriority)0);
		}
	}

	public bool EnableJelly
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<bool>(EnableJellyProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<bool>(EnableJellyProperty, value, (BindingPriority)0);
		}
	}

	public bool EnableShadow
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<bool>(EnableShadowProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<bool>(EnableShadowProperty, value, (BindingPriority)0);
		}
	}

	public double StrengthMultiplier
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<double>(StrengthMultiplierProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<double>(StrengthMultiplierProperty, value, (BindingPriority)0);
		}
	}

	public double? TransparencyOverride
	{
		get
		{
			return ((AvaloniaObject)this).GetValue<double?>(TransparencyOverrideProperty);
		}
		set
		{
			((AvaloniaObject)this).SetValue<double?>(TransparencyOverrideProperty, value, (BindingPriority)0);
		}
	}

	static LiquidGlassBorder()
	{
		CornerRadiusProperty = AvaloniaProperty.Register<LiquidGlassBorder, CornerRadius>("CornerRadius", new CornerRadius(18.0), false, (BindingMode)1, (Func<CornerRadius, bool>)null, (Func<AvaloniaObject, CornerRadius, CornerRadius>)null, false);
		TintColorProperty = AvaloniaProperty.Register<LiquidGlassBorder, Color>("TintColor", Colors.Transparent, false, (BindingMode)1, (Func<Color, bool>)null, (Func<AvaloniaObject, Color, Color>)null, false);
		TintOpacityProperty = AvaloniaProperty.Register<LiquidGlassBorder, double>("TintOpacity", 0.0, false, (BindingMode)1, (Func<double, bool>)null, (Func<AvaloniaObject, double, double>)null, false);
		BackdropModeProperty = AvaloniaProperty.Register<LiquidGlassBorder, LiquidGlassBackdropMode>("BackdropMode", LiquidGlassBackdropMode.Auto, false, (BindingMode)1, (Func<LiquidGlassBackdropMode, bool>)null, (Func<AvaloniaObject, LiquidGlassBackdropMode, LiquidGlassBackdropMode>)null, false);
		EnableJellyProperty = AvaloniaProperty.Register<LiquidGlassBorder, bool>("EnableJelly", true, false, (BindingMode)1, (Func<bool, bool>)null, (Func<AvaloniaObject, bool, bool>)null, false);
		EnableShadowProperty = AvaloniaProperty.Register<LiquidGlassBorder, bool>("EnableShadow", true, false, (BindingMode)1, (Func<bool, bool>)null, (Func<AvaloniaObject, bool, bool>)null, false);
		StrengthMultiplierProperty = AvaloniaProperty.Register<LiquidGlassBorder, double>("StrengthMultiplier", 1.0, false, (BindingMode)1, (Func<double, bool>)null, (Func<AvaloniaObject, double, double>)null, false);
		TransparencyOverrideProperty = AvaloniaProperty.Register<LiquidGlassBorder, double?>("TransparencyOverride", (double?)null, false, (BindingMode)1, (Func<double?, bool>)null, (Func<AvaloniaObject, double?, double?>)null, false);
		Visual.AffectsRender<LiquidGlassBorder>(new AvaloniaProperty[7]
		{
			(AvaloniaProperty)CornerRadiusProperty,
			(AvaloniaProperty)TintColorProperty,
			(AvaloniaProperty)TintOpacityProperty,
			(AvaloniaProperty)BackdropModeProperty,
			(AvaloniaProperty)EnableShadowProperty,
			(AvaloniaProperty)StrengthMultiplierProperty,
			(AvaloniaProperty)TransparencyOverrideProperty
		});
	}

	public LiquidGlassBorder()
	{
		((Visual)this).RenderTransformOrigin = RelativePoint.Center;
		((Visual)this).ClipToBounds = false;
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		TopLevel? topLevel = TopLevel.GetTopLevel((Visual)(object)this);
		_cachedTopLevel = topLevel != null ? new WeakReference<TopLevel>(topLevel) : null;
		LiquidGlassClock.AttachTopLevel(topLevel);
		LiquidGlassConfig.ConfigChanged += OnConfigChanged;
		if (!_ambientSubscribed)
		{
			_ambientSubscribed = true;
			LiquidGlassClock.SubscribeAmbient(OnAmbientTick);
		}
		((Visual)this).InvalidateVisual();
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		_cachedTopLevel = null;
		LiquidGlassConfig.ConfigChanged -= OnConfigChanged;
		if (_ambientSubscribed)
		{
			_ambientSubscribed = false;
			LiquidGlassClock.UnsubscribeAmbient(OnAmbientTick);
		}
		StopFastLoop();
	}

	private TopLevel? ResolveCachedTopLevel()
	{
		if (_cachedTopLevel != null && _cachedTopLevel.TryGetTarget(out TopLevel? cached))
		{
			return cached;
		}
		TopLevel? resolved = TopLevel.GetTopLevel((Visual)(object)this);
		_cachedTopLevel = resolved != null ? new WeakReference<TopLevel>(resolved) : null;
		return resolved;
	}

	private void OnConfigChanged()
	{
		((Visual)this).InvalidateVisual();
	}

	private void OnAmbientTick(double now, double dt)
	{
		if (!((Visual)this).IsVisible)
		{
			return;
		}
		TopLevel? topLevel = ResolveCachedTopLevel();
		if (topLevel == null || !topLevel.IsVisible || (topLevel is Window win && win.WindowState == WindowState.Minimized))
		{
			return;
		}
		Rect bounds = ((Visual)this).Bounds;
		if (bounds.Width < 2.0 || bounds.Height < 2.0)
		{
			return;
		}
		if (MainWindowStylesAssist.GetMainWindowInEditMode(this) || EditModeHelper.IsTopLevelInEditMode(topLevel))
		{
			StopFastLoop();
			if (!_wasInEditMode)
			{
				_wasInEditMode = true;
				((Visual)this).InvalidateVisual();
			}
			return;
		}
		_wasInEditMode = false;
		if (_fastSubscribed)
		{
			return;
		}
		LiquidGlassBackdropMode resolvedMode = ResolveBackdropMode(topLevel);
		if (resolvedMode == LiquidGlassBackdropMode.DesktopCapture)
		{
			long publishedVersion = DesktopBackdropCaptureService.Instance.PublishedVersion;
			bool sizeChanged = Math.Abs(bounds.Width - _lastRenderedWidth) > 0.5 || Math.Abs(bounds.Height - _lastRenderedHeight) > 0.5;
			bool darkChanged = _hasAdaptiveSample && _adaptiveGlassDark != _lastRenderedIsDark;
			// Redraw immediately on new captured frame, resize, or polarity flip; idle static shimmer at ~10 FPS
			if (publishedVersion == _lastRenderedBackdropVersion && !sizeChanged && !darkChanged && now - _lastAmbientRenderTime < 0.10)
			{
				return;
			}
		}
		else if (now - _lastAmbientRenderTime < 0.032)
		{
			return;
		}
		_lastAmbientRenderTime = now;
		((Visual)this).InvalidateVisual();
	}

	internal void FeedPointerEnter(Point p)
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		_targetMousePos = p;
		if (!_hasMousePos)
		{
			_mousePos = p;
			_hasMousePos = true;
		}
		_targetHover = 1.0;
		if (EnableJelly)
		{
			_targetScaleX = 1.012;
			_targetScaleY = 1.012;
		}
		StartFastLoop();
	}

	internal void FeedPointerMove(Point p)
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		_targetMousePos = p;
		if (!_hasMousePos)
		{
			_mousePos = p;
			_hasMousePos = true;
		}
		StartFastLoop();
	}

	internal void FeedPointerExit()
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		_targetHover = 0.0;
		_targetPress = 0.0;
		_targetScaleX = 1.0;
		_targetScaleY = 1.0;
		StartFastLoop();
	}

	internal void FeedPointerPress(Point p)
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		_targetMousePos = p;
		_mousePos = p;
		_hasMousePos = true;
		_targetPress = 1.0;
		_ripplePos = p;
		_rippleRadius = 4.0;
		_rippleAlpha = 0.95;
		if (EnableJelly)
		{
			_targetScaleX = 0.985;
			_targetScaleY = 0.952;
			_velX += 0.35;
			_velY -= 0.55;
		}
		StartFastLoop();
	}

	internal void FeedPointerRelease()
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		_targetPress = 0.0;
		if (EnableJelly)
		{
			_targetScaleX = ((_targetHover > 0.5) ? 1.012 : 1.0);
			_targetScaleY = ((_targetHover > 0.5) ? 1.012 : 1.0);
			_velX += 0.45;
			_velY += 0.85;
		}
		StartFastLoop();
	}

	protected override void OnPointerEntered(PointerEventArgs e)
	{
		base.OnPointerEntered(e);
		FeedPointerEnter(e.GetPosition((Visual)(object)this));
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		FeedPointerMove(e.GetPosition((Visual)(object)this));
	}

	protected override void OnPointerExited(PointerEventArgs e)
	{
		base.OnPointerExited(e);
		FeedPointerExit();
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);
		FeedPointerPress(((PointerEventArgs)e).GetPosition((Visual)(object)this));
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);
		FeedPointerRelease();
	}

	private void StartFastLoop()
	{
		if (EditModeHelper.IsInEditMode(this))
		{
			return;
		}
		if (!_fastSubscribed)
		{
			_fastSubscribed = true;
			LiquidGlassClock.SubscribeFast(OnFastTick);
		}
	}

	private void StopFastLoop()
	{
		if (_fastSubscribed)
		{
			_fastSubscribed = false;
			LiquidGlassClock.UnsubscribeFast(OnFastTick);
		}
	}

	private void OnFastTick(double now, double dt)
	{
		if (!LiquidGlassClock.IsHostWindowActiveAndVisible((Visual)(object)this) || EditModeHelper.IsInEditMode(this))
		{
			StopFastLoop();
			if (_jellyTransform != null && ReferenceEquals(((Visual)this).RenderTransform, _jellyTransform))
			{
				((Visual)this).RenderTransform = null;
			}
			return;
		}
		bool flag = false;
		if (EnableJelly)
		{
			double num = (_targetScaleX - _scaleX) * 390.0 - _velX * 16.5;
			double num2 = (_targetScaleY - _scaleY) * 390.0 - _velY * 16.5;
			_velX += num * dt;
			_velY += num2 * dt;
			_scaleX = Math.Clamp(_scaleX + _velX * dt, 0.88, 1.12);
			_scaleY = Math.Clamp(_scaleY + _velY * dt, 0.88, 1.12);
			if (Math.Abs(_velX) > 0.001 || Math.Abs(_velY) > 0.001 || Math.Abs(_scaleX - _targetScaleX) > 0.0005 || Math.Abs(_scaleY - _targetScaleY) > 0.0005)
			{
				flag = true;
			}
			else
			{
				_scaleX = _targetScaleX;
				_scaleY = _targetScaleY;
				_velX = 0.0;
				_velY = 0.0;
			}
			if (Math.Abs(_scaleX - 1.0) > 0.0005 || Math.Abs(_scaleY - 1.0) > 0.0005)
			{
				if (_jellyTransform == null)
				{
					_jellyTransform = new ScaleTransform();
				}
				_jellyTransform.ScaleX = _scaleX;
				_jellyTransform.ScaleY = _scaleY;
				if ((object)((Visual)this).RenderTransform != _jellyTransform)
				{
					((Visual)this).RenderTransform = (ITransform)(object)_jellyTransform;
				}
			}
			else if (_jellyTransform != null && (object)((Visual)this).RenderTransform == _jellyTransform)
			{
				_jellyTransform.ScaleX = 1.0;
				_jellyTransform.ScaleY = 1.0;
			}
		}
		double num3 = 1.0 - Math.Exp(-14.0 * dt);
		_hoverLevel += (_targetHover - _hoverLevel) * num3;
		_pressLevel += (_targetPress - _pressLevel) * num3;
		_mousePos = new Point(_mousePos.X + (_targetMousePos.X - _mousePos.X) * num3, _mousePos.Y + (_targetMousePos.Y - _mousePos.Y) * num3);
		if (Math.Abs(_targetHover - _hoverLevel) > 0.004 || Math.Abs(_targetPress - _pressLevel) > 0.004 || Math.Abs(_targetMousePos.X - _mousePos.X) > 0.5 || Math.Abs(_targetMousePos.Y - _mousePos.Y) > 0.5)
		{
			flag = true;
		}
		if (_rippleAlpha > 0.004)
		{
			Rect bounds = ((Visual)this).Bounds;
			double width = bounds.Width;
			bounds = ((Visual)this).Bounds;
			double num4 = Math.Max(140.0, Math.Max(width, bounds.Height));
			_rippleRadius += num4 * 2.1 * dt;
			_rippleAlpha *= Math.Exp(-4.8 * dt);
			flag = true;
		}
		else
		{
			_rippleAlpha = 0.0;
		}
		((Visual)this).InvalidateVisual();
		if (!flag)
		{
			StopFastLoop();
		}
	}

	private LiquidGlassBackdropMode ResolveBackdropMode(TopLevel? topLevel)
	{
		if (BackdropMode != LiquidGlassBackdropMode.Auto)
		{
			return BackdropMode;
		}
		Window? val = topLevel as Window;
		if (val != null && val.SystemDecorations == SystemDecorations.None && val.TransparencyLevelHint.Count > 0)
		{
			WindowTransparencyLevel val2 = val.TransparencyLevelHint[0];
			if (val2 == WindowTransparencyLevel.Transparent || val2 == WindowTransparencyLevel.AcrylicBlur)
			{
				return LiquidGlassBackdropMode.DesktopCapture;
			}
		}
		return LiquidGlassBackdropMode.WindowBackdrop;
	}

	public override void Render(DrawingContext context)
	{
		Rect bounds = ((Visual)this).Bounds;
		Rect val = new Rect(bounds.Size);
		if (val.Width < 2.0 || val.Height < 2.0)
		{
			return;
		}
		TopLevel? topLevel = TopLevel.GetTopLevel((Visual)(object)this);
		LiquidGlassBackdropMode liquidGlassBackdropMode = ResolveBackdropMode(topLevel);
		CornerRadius cornerRadius = CornerRadius;
		double num = Math.Max(Math.Max(cornerRadius.TopLeft, cornerRadius.TopRight), Math.Max(cornerRadius.BottomLeft, cornerRadius.BottomRight));
		if (liquidGlassBackdropMode == LiquidGlassBackdropMode.DesktopCapture && EditModeHelper.IsInEditMode(this))
		{
			bool isDarkTheme = ActualThemeVariant != ThemeVariant.Light;
			double bgOpacity = Math.Clamp(MainWindowStylesAssist.GetBackgroundOpacity(this), 0.0, 1.0);
			bool hasCustomColor = MainWindowStylesAssist.GetIsCustomBackgroundColorEnabled(this);
			Color fillColor;
			if (hasCustomColor)
			{
				Color custom = MainWindowStylesAssist.GetBackgroundColor(this);
				byte alpha = (byte)Math.Clamp((int)Math.Round(custom.A * bgOpacity), 24, 240);
				fillColor = Color.FromArgb(alpha, custom.R, custom.G, custom.B);
			}
			else if (TintColor.A > 0 && TintOpacity > 0.001)
			{
				byte alpha = (byte)Math.Clamp((int)Math.Round(TintColor.A * Math.Clamp(TintOpacity, 0.0, 1.0)), 24, 240);
				fillColor = Color.FromArgb(alpha, TintColor.R, TintColor.G, TintColor.B);
			}
			else
			{
				double effectiveOpacity = Math.Clamp(0.22 + bgOpacity * 0.62, 0.22, 0.88);
				byte alpha = (byte)Math.Round(255.0 * effectiveOpacity);
				fillColor = isDarkTheme ? Color.FromArgb(alpha, 32, 36, 46) : Color.FromArgb(alpha, 245, 248, 255);
			}
			if (_cachedEditFillBrush == null || _cachedEditFillColor != fillColor)
			{
				_cachedEditFillColor = fillColor;
				_cachedEditFillBrush = new SolidColorBrush(fillColor);
			}
			if (_cachedEditStrokePen == null || _cachedEditStrokeIsDark != isDarkTheme)
			{
				_cachedEditStrokeIsDark = isDarkTheme;
				_cachedEditStrokePen = new Pen(
					new SolidColorBrush(isDarkTheme ? Color.FromArgb(135, 255, 255, 255) : Color.FromArgb(115, 60, 80, 120)),
					1.0);
			}
			context.DrawRectangle(_cachedEditFillBrush, _cachedEditStrokePen, val, num, num);
			return;
		}
		double num2 = TransparencyOverride ?? LiquidGlassConfig.Transparency;
		double num3 = LiquidGlassConfig.RefractionStrength * StrengthMultiplier;
		double edgeRefractionSensitivity = LiquidGlassConfig.EdgeRefractionSensitivity;
		double sideRefractionBoost = LiquidGlassConfig.SideRefractionBoost;
		bool isDark = LiquidGlassConfig.IsDarkTheme;
		double elapsed = LiquidGlassClock.ElapsedSeconds;
		Point val4 = (Point)(_hasMousePos ? _mousePos : new Point(val.Width * 0.3, 0.0));
		Point val5 = default;
		Size val6 = new Size(1200.0, 800.0);
		nint hwnd = IntPtr.Zero;
		PixelPoint winScreenOrigin = default;
		if (topLevel != null)
		{
			bounds = ((Visual)topLevel).Bounds;
			val6 = bounds.Size;
			Point? val7 = VisualExtensions.TranslatePoint((Visual)(object)this, new Point(0.0, 0.0), (Visual)(object)topLevel);
			if (val7.HasValue)
			{
				val5 = val7.Value;
			}
			if (liquidGlassBackdropMode == LiquidGlassBackdropMode.DesktopCapture)
			{
				IPlatformHandle val8 = topLevel.TryGetPlatformHandle();
				hwnd = ((val8 != null) ? val8.Handle : IntPtr.Zero);
				winScreenOrigin = VisualExtensions.PointToScreen((Visual)(object)topLevel, new Point(0.0, 0.0));
				long publishedVersion = DesktopBackdropCaptureService.Instance.PublishedVersion;
				_lastRenderedBackdropVersion = publishedVersion;
				if (LiquidGlassConfig.TextColorMode == ScheduleTextColorMode.Adaptive || LiquidGlassConfig.TextColorMode == ScheduleTextColorMode.AdaptiveWithOutline)
				{
					bool versionChanged = publishedVersion != _lastLuminanceBackdropVersion;
					if ((_lastAdaptiveLuminanceSampleTime < 0.0 || (versionChanged && elapsed - _lastAdaptiveLuminanceSampleTime >= 0.14)))
					{
						_lastAdaptiveLuminanceSampleTime = elapsed;
						PixelPoint val9 = VisualExtensions.PointToScreen((Visual)(object)this, new Point(0.0, 0.0));
						PixelPoint val10 = VisualExtensions.PointToScreen((Visual)(object)this, new Point(val.Width, val.Height));
						if (DesktopBackdropCaptureService.Instance.TrySampleRegionLuminance(val9.X, val9.Y, val10.X, val10.Y, out var luminance))
						{
							_lastLuminanceBackdropVersion = publishedVersion;
							if (!_hasAdaptiveSample)
							{
								_adaptiveGlassDark = luminance < 0.5f;
								_hasAdaptiveSample = true;
							}
							else if (_adaptiveGlassDark && luminance > 0.56f)
							{
								_adaptiveGlassDark = false;
							}
							else if (!_adaptiveGlassDark && luminance < 0.44f)
							{
								_adaptiveGlassDark = true;
							}
						}
					}
					if (_hasAdaptiveSample)
					{
						isDark = _adaptiveGlassDark;
					}
				}
			}
		}
		Color tintColor = TintColor;
		float num4 = (float)Math.Clamp(TintOpacity * ((double)(int)tintColor.A / 255.0), 0.0, 1.0);
		_lastRenderedWidth = val.Width;
		_lastRenderedHeight = val.Height;
		_lastRenderedIsDark = isDark;
		context.Custom((ICustomDrawOperation)(object)new LiquidGlassDrawOp(val, (float)num, (float)num3, (float)num2, (float)edgeRefractionSensitivity, (float)sideRefractionBoost, (float)elapsed, new SKPoint((float)val4.X, (float)val4.Y), (float)_hoverLevel, (float)_pressLevel, new SKPoint((float)_ripplePos.X, (float)_ripplePos.Y), (float)_rippleRadius, (float)_rippleAlpha, isDark, (float)(int)tintColor.R / 255f, (float)(int)tintColor.G / 255f, (float)(int)tintColor.B / 255f, num4, liquidGlassBackdropMode, EnableShadow, new SKPoint((float)val5.X, (float)val5.Y), new SKSize((float)Math.Max(1.0, val6.Width), (float)Math.Max(1.0, val6.Height)), hwnd, winScreenOrigin));
	}
}
