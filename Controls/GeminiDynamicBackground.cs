using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using ClassIsland.LiquidGlassPlugin.Engine;
using SkiaSharp;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public sealed class GeminiDynamicBackground : Control
{
	private sealed class GeminiDrawOp : ICustomDrawOperation, IEquatable<ICustomDrawOperation>, IDisposable
	{
		private readonly float _time;

		private readonly bool _isDark;

		public Rect Bounds
		{
			[CompilerGenerated]
			get
			{
				return field;
			}
		}

		public GeminiDrawOp(Rect bounds, float time, bool isDark)
		{
			Bounds = bounds;
			_time = time;
			_isDark = isDark;
		}

		public void Dispose()
		{
		}

		public bool HitTest(Point p)
		{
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
				ISkiaSharpApiLeaseFeature val = OptionalFeatureProviderExtensions.TryGetFeature<ISkiaSharpApiLeaseFeature>((IOptionalFeatureProvider)(object)context);
				if (val == null)
				{
					return;
				}
				ISkiaSharpApiLease val2 = val.Lease();
				try
				{
					SKCanvas skCanvas = val2.SkCanvas;
					Rect bounds = Bounds;
					float num = (float)bounds.Width;
					bounds = Bounds;
					float num2 = (float)bounds.Height;
					if (val2.GrContext != null)
					{
						SKRuntimeEffect geminiEffect = LiquidGlassShaderEngine.GeminiEffect;
						if (geminiEffect != null)
						{
							SKRuntimeEffectUniforms val3 = new SKRuntimeEffectUniforms(geminiEffect);
							val3["uResolution"] = new float[2] { num, num2 };
							val3["uTime"] = _time;
							val3["uIsDark"] = _isDark ? 1f : 0f;
							SKRuntimeEffectUniforms val4 = val3;
							SKShader val5 = geminiEffect.ToShader(true, val4);
							try
							{
								if (val5 != null)
								{
									SKPaint val6 = new SKPaint
									{
										Shader = val5,
										IsAntialias = false
									};
									try
									{
										skCanvas.DrawRect(0f, 0f, num, num2, val6);
										return;
									}
									finally
									{
										((IDisposable)val6)?.Dispose();
									}
								}
							}
							finally
							{
								((IDisposable)val5)?.Dispose();
							}
						}
					}
					SKColor[] array = ((!_isDark) ? new SKColor[3]
					{
						new SKColor((byte)246, (byte)248, (byte)253),
						new SKColor((byte)228, (byte)237, (byte)252),
						new SKColor((byte)186, (byte)210, byte.MaxValue)
					} : new SKColor[3]
					{
						new SKColor((byte)1, (byte)2, (byte)5),
						new SKColor((byte)6, (byte)12, (byte)34),
						new SKColor((byte)22, (byte)42, (byte)118)
					});
					SKShader val7 = SKShader.CreateLinearGradient(new SKPoint(0f, 0f), new SKPoint(0f, num2), array, new float[3] { 0f, 0.58f, 1f }, (SKShaderTileMode)0);
					try
					{
						SKPaint val8 = new SKPaint
						{
							Shader = val7
						};
						try
						{
							skCanvas.DrawRect(0f, 0f, num, num2, val8);
						}
						finally
						{
							((IDisposable)val8)?.Dispose();
						}
					}
					finally
					{
						((IDisposable)val7)?.Dispose();
					}
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
			}
			catch
			{
			}
		}
	}

	private double _time;

	private double _lastRenderTime;

	private bool _subscribed;

	public GeminiDynamicBackground()
	{
		((InputElement)this).IsHitTestVisible = false;
		((Visual)this).ClipToBounds = true;
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		LiquidGlassConfig.SyncThemeFromApplication();
		LiquidGlassConfig.ConfigChanged += OnConfigChanged;
		if (!_subscribed)
		{
			_subscribed = true;
			LiquidGlassClock.SubscribeAmbient(OnAmbientTick);
		}
		((Visual)this).InvalidateVisual();
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		LiquidGlassConfig.ConfigChanged -= OnConfigChanged;
		if (_subscribed)
		{
			_subscribed = false;
			LiquidGlassClock.UnsubscribeAmbient(OnAmbientTick);
		}
	}

	private void OnConfigChanged()
	{
		((Visual)this).InvalidateVisual();
	}

	private void OnAmbientTick(double now, double dt)
	{
		if (LiquidGlassConfig.EnableGeminiBackground && LiquidGlassClock.IsHostWindowActiveAndVisible((Visual)(object)this) && !(now - _lastRenderTime < 0.032))
		{
			_lastRenderTime = now;
			_time = now;
			((Visual)this).InvalidateVisual();
		}
	}

	public override void Render(DrawingContext context)
	{
		Rect bounds = ((Visual)this).Bounds;
		Rect val = new Rect(bounds.Size);
		if (!(val.Width <= 0.0) && !(val.Height <= 0.0))
		{
			if (!LiquidGlassConfig.EnableGeminiBackground)
			{
				SolidColorBrush val2 = (LiquidGlassConfig.IsDarkTheme ? new SolidColorBrush(Color.FromRgb((byte)24, (byte)24, (byte)28), 1.0) : new SolidColorBrush(Color.FromRgb((byte)245, (byte)247, (byte)250), 1.0));
				context.FillRectangle((IBrush)(object)val2, val, 0f);
			}
			else
			{
				context.Custom((ICustomDrawOperation)(object)new GeminiDrawOp(val, (float)_time, LiquidGlassConfig.IsDarkTheme));
			}
		}
	}
}
