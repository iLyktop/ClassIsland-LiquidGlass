using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ClassIsland.LiquidGlassPlugin.Engine;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public static class LiquidGlassJellyAssist
{
    private sealed class JellyState
    {
        private readonly WeakReference<Control> _controlRef;
        private bool _attached;
        private bool _running;
        private double _scaleX = 1.0;
        private double _scaleY = 1.0;
        private double _velX;
        private double _velY;
        private double _targetX = 1.0;
        private double _targetY = 1.0;
        private bool _isHovered;
        private ScaleTransform? _transform;

        public JellyState(Control control)
        {
            _controlRef = new WeakReference<Control>(control);
        }

        public void Attach()
        {
            if (!_attached && _controlRef.TryGetTarget(out Control? target))
            {
                _attached = true;
                target.RenderTransformOrigin = RelativePoint.Center;
                target.PointerEntered += OnEnter;
                target.PointerExited += OnExit;
                target.PointerPressed += OnPress;
                target.PointerReleased += OnRelease;
                target.DetachedFromVisualTree += OnDetached;
            }
        }

        public void Detach()
        {
            Stop();
            _scaleX = _scaleY = _targetX = _targetY = 1.0;
            _velX = _velY = 0.0;
            _isHovered = false;
            if (_attached && _controlRef.TryGetTarget(out Control? target))
            {
                _attached = false;
                target.PointerEntered -= OnEnter;
                target.PointerExited -= OnExit;
                target.PointerPressed -= OnPress;
                target.PointerReleased -= OnRelease;
                target.DetachedFromVisualTree -= OnDetached;
                if (_transform != null && ReferenceEquals(target.RenderTransform, _transform))
                {
                    target.RenderTransform = null;
                }
            }
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            Stop();
            _scaleX = _scaleY = _targetX = _targetY = 1.0;
            _velX = _velY = 0.0;
        }

        private static double GetScaleIntensity(Control c) => Math.Clamp(GetIntensity(c), 0.2, 2.0);

        private void OnEnter(object? sender, PointerEventArgs e)
        {
            if (sender is Control control && !EditModeHelper.IsInEditMode(control))
            {
                _isHovered = true;
                double intensity = GetScaleIntensity(control);
                _targetX = 1.0 + 0.015 * intensity;
                _targetY = 1.0 + 0.015 * intensity;
                Start();
            }
        }

        private void OnExit(object? sender, PointerEventArgs e)
        {
            if (sender is Control control && EditModeHelper.IsInEditMode(control))
            {
                return;
            }
            _isHovered = false;
            _targetX = 1.0;
            _targetY = 1.0;
            Start();
        }

        private void OnPress(object? sender, PointerPressedEventArgs e)
        {
            if (sender is Control control && !EditModeHelper.IsInEditMode(control))
            {
                double intensity = GetScaleIntensity(control);
                _targetX = 1.0 - 0.016 * intensity;
                _targetY = 1.0 - 0.044 * intensity;
                _velX += 0.28 * intensity;
                _velY -= 0.55 * intensity;
                Start();
            }
        }

        private void OnRelease(object? sender, PointerReleasedEventArgs e)
        {
            if (sender is Control control && !EditModeHelper.IsInEditMode(control))
            {
                double intensity = GetScaleIntensity(control);
                _targetX = _isHovered ? (1.0 + 0.015 * intensity) : 1.0;
                _targetY = _isHovered ? (1.0 + 0.015 * intensity) : 1.0;
                _velX += 0.42 * intensity;
                _velY += 0.78 * intensity;
                Start();
            }
        }

        private void Start()
        {
            if (!_running)
            {
                _running = true;
                LiquidGlassClock.SubscribeFast(OnTick);
            }
        }

        private void Stop()
        {
            if (_running)
            {
                _running = false;
                LiquidGlassClock.UnsubscribeFast(OnTick);
            }
        }

        private void OnTick(double now, double dt)
        {
            if (!_controlRef.TryGetTarget(out Control? target)
                || !LiquidGlassClock.IsHostWindowActiveAndVisible(target)
                || EditModeHelper.IsInEditMode(target))
            {
                Stop();
                if (target != null && _transform != null && ReferenceEquals(target.RenderTransform, _transform))
                {
                    target.RenderTransform = null;
                }
                return;
            }

            double ax = (_targetX - _scaleX) * 410.0 - _velX * 17.5;
            double ay = (_targetY - _scaleY) * 410.0 - _velY * 17.5;
            _velX += ax * dt;
            _velY += ay * dt;
            _scaleX = Math.Clamp(_scaleX + _velX * dt, 0.88, 1.12);
            _scaleY = Math.Clamp(_scaleY + _velY * dt, 0.88, 1.12);
            if (Math.Abs(_velX) < 0.001 && Math.Abs(_velY) < 0.001
                && Math.Abs(_scaleX - _targetX) < 0.0005 && Math.Abs(_scaleY - _targetY) < 0.0005)
            {
                _scaleX = _targetX;
                _scaleY = _targetY;
                _velX = _velY = 0.0;
                ApplyTransform(target);
                Stop();
            }
            else
            {
                ApplyTransform(target);
            }
        }

        private void ApplyTransform(Control c)
        {
            if (c.RenderTransform == null || ReferenceEquals(c.RenderTransform, _transform))
            {
                _transform ??= new ScaleTransform();
                _transform.ScaleX = _scaleX;
                _transform.ScaleY = _scaleY;
                if (!ReferenceEquals(c.RenderTransform, _transform))
                {
                    c.RenderTransform = _transform;
                }
            }
        }
    }

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(LiquidGlassJellyAssist), false);

    public static readonly AttachedProperty<double> IntensityProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("Intensity", typeof(LiquidGlassJellyAssist), 1.0);

    private static readonly ConditionalWeakTable<Control, JellyState> States = new ConditionalWeakTable<Control, JellyState>();

    static LiquidGlassJellyAssist()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>(OnIsEnabledChanged);
    }

    public static void SetIsEnabled(Control element, bool value) => element.SetValue(IsEnabledProperty, value);
    public static bool GetIsEnabled(Control element) => element.GetValue(IsEnabledProperty);

    public static void SetIntensity(Control element, double value) => element.SetValue(IntensityProperty, value);
    public static double GetIntensity(Control element) => element.GetValue(IntensityProperty);

    private static void OnIsEnabledChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            States.GetValue(control, static c => new JellyState(c)).Attach();
        }
        else if (States.TryGetValue(control, out JellyState? state))
        {
            state.Detach();
        }
    }
}
