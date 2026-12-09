using System;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.LiquidGlassPlugin.Engine;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public sealed class LiquidGlassPreviewStage : Border
{
	private readonly Canvas _dragCanvas;

	private readonly LiquidGlassBorder _lensPill;

	private readonly SoftBodyJellyPhysics _pillPhysics = new SoftBodyJellyPhysics
	{
		MaxPullX = 24.0,
		MaxPullY = 16.0
	};

	private bool _isDragging;

	private Point _dragOffset;

	private Point _lastDragPos;

	private bool _positioned;

	private bool _pillFastSubscribed;

	public LiquidGlassPreviewStage()
	{
		((Layoutable)this).Height = 176.0;
		((Border)this).CornerRadius = new CornerRadius(20.0);
		((Visual)this).ClipToBounds = true;
		((Border)this).BorderThickness = new Thickness(1.0);
		((Border)this).BorderBrush = (IBrush)new SolidColorBrush(Color.FromArgb((byte)48, byte.MaxValue, byte.MaxValue, byte.MaxValue), 1.0);
		Grid val = new Grid();
		((AvaloniaList<Control>)(object)((Panel)val).Children).Add((Control)(object)new GeminiDynamicBackground());
		StackPanel val2 = new StackPanel
		{
			VerticalAlignment = (VerticalAlignment)2,
			HorizontalAlignment = (HorizontalAlignment)2,
			Spacing = 6.0,
			IsHitTestVisible = false
		};
		((AvaloniaList<Control>)(object)((Panel)val2).Children).Add((Control)new TextBlock
		{
			Text = "ClassIsland · Liquid Glass v2.2",
			FontSize = 25.0,
			FontWeight = (FontWeight)700,
			HorizontalAlignment = (HorizontalAlignment)2,
			LetterSpacing = 0.5
		});
		((AvaloniaList<Control>)(object)((Panel)val2).Children).Add((Control)new TextBlock
		{
			Text = "拖动悬浮玻璃胶囊靠近文字或徽章边缘，实时观察边缘即刻折射、左右侧圆弧色散与果冻回弹",
			FontSize = 12.5,
			Opacity = 0.8,
			HorizontalAlignment = (HorizontalAlignment)2
		});
		StackPanel val3 = new StackPanel
		{
			Orientation = (Orientation)0,
			HorizontalAlignment = (HorizontalAlignment)2,
			Spacing = 10.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		((AvaloniaList<Control>)(object)((Panel)val3).Children).Add((Control)(object)MakeBadge("边缘即刻折射", Color.FromRgb((byte)94, (byte)132, byte.MaxValue)));
		((AvaloniaList<Control>)(object)((Panel)val3).Children).Add((Control)(object)MakeBadge("左右双侧增强", Color.FromRgb((byte)186, (byte)98, byte.MaxValue)));
		((AvaloniaList<Control>)(object)((Panel)val3).Children).Add((Control)(object)MakeBadge("智能字色自适应", Color.FromRgb((byte)56, (byte)204, (byte)248)));
		((AvaloniaList<Control>)(object)((Panel)val3).Children).Add((Control)(object)MakeBadge("全屏防蓝屏", Color.FromRgb((byte)110, (byte)231, (byte)183)));
		((AvaloniaList<Control>)(object)((Panel)val2).Children).Add((Control)(object)val3);
		((AvaloniaList<Control>)(object)((Panel)val).Children).Add((Control)(object)val2);
		_dragCanvas = new Canvas
		{
			Background = (IBrush)(object)Brushes.Transparent
		};
		LiquidGlassBorder liquidGlassBorder = new LiquidGlassBorder();
		((Layoutable)liquidGlassBorder).Width = 224.0;
		((Layoutable)liquidGlassBorder).Height = 52.0;
		liquidGlassBorder.CornerRadius = new CornerRadius(26.0);
		liquidGlassBorder.BackdropMode = LiquidGlassBackdropMode.WindowBackdrop;
		liquidGlassBorder.EnableJelly = false;
		liquidGlassBorder.EnableShadow = true;
		((InputElement)liquidGlassBorder).Cursor = new Cursor((StandardCursorType)9);
		((Decorator)liquidGlassBorder).Child = (Control)new TextBlock
		{
			Text = "拖动 / 点击体验",
			FontSize = 14.0,
			FontWeight = (FontWeight)600,
			HorizontalAlignment = (HorizontalAlignment)2,
			VerticalAlignment = (VerticalAlignment)2,
			IsHitTestVisible = false
		};
		_lensPill = liquidGlassBorder;
		((InputElement)_lensPill).PointerPressed += OnLensPointerPressed;
		((InputElement)_lensPill).PointerMoved += OnLensPointerMoved;
		((InputElement)_lensPill).PointerReleased += OnLensPointerReleased;
		((AvaloniaList<Control>)(object)((Panel)_dragCanvas).Children).Add((Control)(object)_lensPill);
		((AvaloniaList<Control>)(object)((Panel)val).Children).Add((Control)(object)_dragCanvas);
		((Decorator)this).Child = (Control)(object)val;
		((Control)this).SizeChanged += (object? _, SizeChangedEventArgs _) =>
		{
			if (!_positioned)
			{
				Rect bounds = ((Visual)this).Bounds;
				if (bounds.Width > 240.0)
				{
					_positioned = true;
					LiquidGlassBorder lensPill = _lensPill;
					bounds = ((Visual)this).Bounds;
					Canvas.SetLeft((AvaloniaObject)(object)lensPill, (bounds.Width - ((Layoutable)_lensPill).Width) * 0.5);
					LiquidGlassBorder lensPill2 = _lensPill;
					bounds = ((Visual)this).Bounds;
					Canvas.SetTop((AvaloniaObject)(object)lensPill2, (bounds.Height - ((Layoutable)_lensPill).Height) * 0.5);
				}
			}
		};
	}

	private static Border MakeBadge(string text, Color accent)
	{
		return new Border
		{
			CornerRadius = new CornerRadius(99.0),
			Padding = new Thickness(12.0, 4.0),
			Background = (IBrush)new SolidColorBrush(Color.FromArgb((byte)72, accent.R, accent.G, accent.B), 1.0),
			BorderBrush = (IBrush)new SolidColorBrush(Color.FromArgb((byte)155, accent.R, accent.G, accent.B), 1.0),
			BorderThickness = new Thickness(1.0),
			Child = (Control)new TextBlock
			{
				Text = text,
				FontSize = 12.0,
				FontWeight = (FontWeight)600
			}
		};
	}

	private void OnLensPointerPressed(object? sender, PointerPressedEventArgs e)
	{
		_isDragging = true;
		_dragOffset = ((PointerEventArgs)e).GetPosition((Visual)(object)_lensPill);
		_lastDragPos = ((PointerEventArgs)e).GetPosition((Visual)(object)_dragCanvas);
		double normX = _dragOffset.X / Math.Max(((Layoutable)_lensPill).Width, 1.0) * 2.0 - 1.0;
		double normY = _dragOffset.Y / Math.Max(((Layoutable)_lensPill).Height, 1.0) * 2.0 - 1.0;
		_pillPhysics.BeginGrab(normX, normY);
		StartPillPhysics();
		((PointerEventArgs)e).Pointer.Capture((IInputElement)(object)_lensPill);
		((RoutedEventArgs)e).Handled = true;
	}

	private void OnLensPointerMoved(object? sender, PointerEventArgs e)
	{
		if (_isDragging)
		{
			Point position = e.GetPosition((Visual)(object)_dragCanvas);
			double num = position.X - _lastDragPos.X;
			double num2 = position.Y - _lastDragPos.Y;
			_lastDragPos = position;
			double value = position.X - _dragOffset.X;
			Rect bounds = ((Visual)_dragCanvas).Bounds;
			double num3 = Math.Clamp(value, 4.0, Math.Max(4.0, bounds.Width - ((Layoutable)_lensPill).Width - 4.0));
			double value2 = position.Y - _dragOffset.Y;
			bounds = ((Visual)_dragCanvas).Bounds;
			double num4 = Math.Clamp(value2, 4.0, Math.Max(4.0, bounds.Height - ((Layoutable)_lensPill).Height - 4.0));
			Canvas.SetLeft((AvaloniaObject)(object)_lensPill, num3);
			Canvas.SetTop((AvaloniaObject)(object)_lensPill, num4);
			_pillPhysics.UpdateDrag(num * 2.4, num2 * 2.2, 0.016);
			StartPillPhysics();
			((Visual)_lensPill).InvalidateVisual();
		}
	}

	private void OnLensPointerReleased(object? sender, PointerReleasedEventArgs e)
	{
		if (_isDragging)
		{
			_isDragging = false;
			_pillPhysics.EndGrab();
			StartPillPhysics();
			((PointerEventArgs)e).Pointer.Capture((IInputElement)null);
		}
	}

	private void StartPillPhysics()
	{
		if (!_pillFastSubscribed)
		{
			_pillFastSubscribed = true;
			LiquidGlassClock.SubscribeFast(OnPillPhysicsTick);
		}
	}

	private void OnPillPhysicsTick(double now, double dt)
	{
		if (!LiquidGlassClock.IsHostWindowActiveAndVisible((Visual)(object)this))
		{
			_pillFastSubscribed = false;
			LiquidGlassClock.UnsubscribeFast(OnPillPhysicsTick);
			return;
		}
		bool flag = _pillPhysics.Step(dt);
		_pillPhysics.ApplyTo((Visual)(object)_lensPill);
		((Visual)_lensPill).InvalidateVisual();
		if (!flag && !_isDragging)
		{
			_pillFastSubscribed = false;
			LiquidGlassClock.UnsubscribeFast(OnPillPhysicsTick);
		}
	}

	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		if (_pillFastSubscribed)
		{
			_pillFastSubscribed = false;
			LiquidGlassClock.UnsubscribeFast(OnPillPhysicsTick);
		}
	}
}
