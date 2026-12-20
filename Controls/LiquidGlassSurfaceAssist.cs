using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.LiquidGlassPlugin.Engine;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public static class LiquidGlassSurfaceAssist
{
    private sealed class AttachedGlassHost
    {
        private readonly WeakReference<Border> _borderRef;
        private LiquidGlassBorder? _glass;
        private Panel? _wrapperPanel;
        private Control? _wrappedChild;
        private bool _attached;
        private bool _injected;
        private bool _injectQueued;

        public AttachedGlassHost(Border border)
        {
            _borderRef = new WeakReference<Border>(border);
        }

        public void InvalidateGlass()
        {
            _glass?.InvalidateVisual();
        }

        public void Attach()
        {
            if (!_attached && _borderRef.TryGetTarget(out Border? target))
            {
                _attached = true;
                target.AttachedToVisualTree += OnAttachedToVisualTree;
                target.PropertyChanged += OnBorderPropertyChanged;
                target.AddHandler(InputElement.PointerEnteredEvent, OnPointerEntered, Avalonia.Interactivity.RoutingStrategies.Direct | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
                target.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, Avalonia.Interactivity.RoutingStrategies.Direct | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
                target.AddHandler(InputElement.PointerExitedEvent, OnPointerExited, Avalonia.Interactivity.RoutingStrategies.Direct | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
                target.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Direct | Avalonia.Interactivity.RoutingStrategies.Bubble, true);
                target.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, Avalonia.Interactivity.RoutingStrategies.Direct | Avalonia.Interactivity.RoutingStrategies.Bubble, true);

                if (target.IsLoaded || target.Child != null || GetBackdropMode(target) == LiquidGlassBackdropMode.DesktopCapture)
                {
                    ScheduleInject(target);
                }
            }
        }

        public void Detach()
        {
            if (_attached && _borderRef.TryGetTarget(out Border? target))
            {
                _attached = false;
                target.AttachedToVisualTree -= OnAttachedToVisualTree;
                target.PropertyChanged -= OnBorderPropertyChanged;
                target.RemoveHandler(InputElement.PointerEnteredEvent, OnPointerEntered);
                target.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
                target.RemoveHandler(InputElement.PointerExitedEvent, OnPointerExited);
                target.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
                target.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);

                try
                {
                    if (_glass != null)
                    {
                        if (ReferenceEquals(target.Child, _glass))
                        {
                            target.Child = null;
                        }
                        else if (_wrapperPanel != null && ReferenceEquals(target.Child, _wrapperPanel))
                        {
                            _wrapperPanel.Children.Remove(_glass);
                            if (_wrappedChild != null)
                            {
                                _wrapperPanel.Children.Remove(_wrappedChild);
                                target.Child = _wrappedChild;
                            }
                            else
                            {
                                target.Child = null;
                            }
                        }
                        else if (_glass.Parent is Panel parentPanel)
                        {
                            parentPanel.Children.Remove(_glass);
                        }
                    }
                    target.ClearValue(Border.BackgroundProperty);
                    target.ClearValue(Border.BorderBrushProperty);
                    target.ClearValue(Border.BoxShadowProperty);
                }
                catch
                {
                }
                _glass = null;
                _wrapperPanel = null;
                _wrappedChild = null;
                _injected = false;
            }
        }

        private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
        {
            if (sender is Border border)
            {
                ScheduleInject(border);
                _glass?.InvalidateVisual();
            }
        }

        private void OnBorderPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (sender is not Border border)
            {
                return;
            }

            if (e.Property == Decorator.ChildProperty && !_injected)
            {
                ScheduleInject(border);
            }
            else if (_glass != null)
            {
                if (e.Property == Border.CornerRadiusProperty)
                {
                    _glass.CornerRadius = NormalizeRadius(border.CornerRadius);
                }
                else if (e.Property == Decorator.PaddingProperty)
                {
                    SyncMargin(border, _glass);
                }
                else if (e.Property == TintColorProperty)
                {
                    _glass.TintColor = GetTintColor(border);
                }
                else if (e.Property == TintOpacityProperty)
                {
                    _glass.TintOpacity = GetTintOpacity(border);
                }
                else if (e.Property == StrengthMultiplierProperty)
                {
                    _glass.StrengthMultiplier = GetStrengthMultiplier(border);
                }
                else if (e.Property == BackdropModeProperty)
                {
                    _glass.BackdropMode = GetBackdropMode(border);
                }
                else if (e.Property == EnableShadowProperty)
                {
                    _glass.EnableShadow = GetEnableShadow(border);
                }
            }
        }

        private void ScheduleInject(Border border)
        {
            if (_injected || _injectQueued)
            {
                return;
            }

            _injectQueued = true;
            Dispatcher.UIThread.Post(() =>
            {
                _injectQueued = false;
                if (_attached && !_injected && _borderRef.TryGetTarget(out Border? target))
                {
                    TryInject(target);
                }
            }, DispatcherPriority.Loaded);
        }

        private void TryInject(Border border)
        {
            if (_injected || border.Child is LiquidGlassBorder)
            {
                return;
            }

            try
            {
                LiquidGlassBackdropMode backdropMode = GetBackdropMode(border);
                LiquidGlassBorder glass = new LiquidGlassBorder
                {
                    IsHitTestVisible = false,
                    EnableJelly = false,
                    EnableShadow = GetEnableShadow(border),
                    StrengthMultiplier = GetStrengthMultiplier(border),
                    TintColor = GetTintColor(border),
                    TintOpacity = GetTintOpacity(border),
                    BackdropMode = backdropMode,
                    CornerRadius = NormalizeRadius(border.CornerRadius),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ZIndex = -100
                };

                bool wasEmpty = border.Child == null;
                if (wasEmpty)
                {
                    SyncMargin(border, glass);
                    border.Child = glass;
                }
                else if (border.Child is Grid grid)
                {
                    Grid.SetColumn(glass, 0);
                    Grid.SetRow(glass, 0);
                    Grid.SetColumnSpan(glass, Math.Max(1, grid.ColumnDefinitions.Count + 10));
                    Grid.SetRowSpan(glass, Math.Max(1, grid.RowDefinitions.Count + 10));
                    SyncMargin(border, glass);
                    grid.Children.Insert(0, glass);
                }
                else if (border.Child is Panel panel && panel is not StackPanel && panel is not WrapPanel && panel is not DockPanel)
                {
                    SyncMargin(border, glass);
                    panel.Children.Insert(0, glass);
                }
                else if (border.Child is Control child)
                {
                    border.Child = null;
                    if (child.Parent != null)
                    {
                        border.Child = child;
                        return;
                    }

                    Panel wrapper = new Panel
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        ClipToBounds = false
                    };
                    SyncMargin(border, glass);
                    wrapper.Children.Add(glass);
                    wrapper.Children.Add(child);
                    border.Child = wrapper;
                    _wrapperPanel = wrapper;
                    _wrappedChild = child;
                }

                border.Background = Brushes.Transparent;
                border.BorderBrush = Brushes.Transparent;
                border.BoxShadow = default;
                if (backdropMode == LiquidGlassBackdropMode.DesktopCapture)
                {
                    border.ClipToBounds = false;
                    if (wasEmpty)
                    {
                        border.IsHitTestVisible = false;
                    }
                }

                _glass = glass;
                _injected = true;
            }
            catch
            {
            }
        }

        private static CornerRadius NormalizeRadius(CornerRadius cr)
        {
            if (Math.Max(Math.Max(cr.TopLeft, cr.TopRight), Math.Max(cr.BottomLeft, cr.BottomRight)) < 2.0)
            {
                return new CornerRadius(14.0);
            }
            return cr;
        }

        private static void SyncMargin(Border border, LiquidGlassBorder glass)
        {
            Thickness padding = border.Padding;
            glass.Margin = new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom);
        }

        private void OnPointerEntered(object? sender, PointerEventArgs e)
        {
            if (_glass != null && sender is Border border && !EditModeHelper.IsInEditMode(border))
            {
                _glass.FeedPointerEnter(e.GetPosition(border));
            }
        }

        private void OnPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_glass != null && sender is Border border && !EditModeHelper.IsInEditMode(border))
            {
                _glass.FeedPointerMove(e.GetPosition(border));
            }
        }

        private void OnPointerExited(object? sender, PointerEventArgs e)
        {
            if (sender is Border border && EditModeHelper.IsInEditMode(border))
            {
                return;
            }
            _glass?.FeedPointerExit();
        }

        private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (_glass != null && sender is Border border && !EditModeHelper.IsInEditMode(border))
            {
                _glass.FeedPointerPress(e.GetPosition(border));
            }
        }

        private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (sender is Border border && EditModeHelper.IsInEditMode(border))
            {
                return;
            }
            _glass?.FeedPointerRelease();
        }
    }

    public static readonly AttachedProperty<bool> EnableGlassProperty =
        AvaloniaProperty.RegisterAttached<Border, bool>("EnableGlass", typeof(LiquidGlassSurfaceAssist), false);

    public static readonly AttachedProperty<double> StrengthMultiplierProperty =
        AvaloniaProperty.RegisterAttached<Border, double>("StrengthMultiplier", typeof(LiquidGlassSurfaceAssist), 0.72);

    public static readonly AttachedProperty<Color> TintColorProperty =
        AvaloniaProperty.RegisterAttached<Border, Color>("TintColor", typeof(LiquidGlassSurfaceAssist), Colors.Transparent);

    public static readonly AttachedProperty<double> TintOpacityProperty =
        AvaloniaProperty.RegisterAttached<Border, double>("TintOpacity", typeof(LiquidGlassSurfaceAssist), 0.0);

    public static readonly AttachedProperty<bool> EnableShadowProperty =
        AvaloniaProperty.RegisterAttached<Border, bool>("EnableShadow", typeof(LiquidGlassSurfaceAssist), true);

    public static readonly AttachedProperty<LiquidGlassBackdropMode> BackdropModeProperty =
        AvaloniaProperty.RegisterAttached<Border, LiquidGlassBackdropMode>("BackdropMode", typeof(LiquidGlassSurfaceAssist), LiquidGlassBackdropMode.WindowBackdrop);

    private static readonly ConditionalWeakTable<Border, AttachedGlassHost> Hosts = new ConditionalWeakTable<Border, AttachedGlassHost>();

    static LiquidGlassSurfaceAssist()
    {
        EnableGlassProperty.Changed.AddClassHandler<Border>(OnEnableGlassChanged);
    }

    public static void SetEnableGlass(Border element, bool value) => element.SetValue(EnableGlassProperty, value);
    public static bool GetEnableGlass(Border element) => element.GetValue(EnableGlassProperty);

    public static void SetStrengthMultiplier(Border element, double value) => element.SetValue(StrengthMultiplierProperty, value);
    public static double GetStrengthMultiplier(Border element) => element.GetValue(StrengthMultiplierProperty);

    public static void SetTintColor(Border element, Color value) => element.SetValue(TintColorProperty, value);
    public static Color GetTintColor(Border element) => element.GetValue(TintColorProperty);

    public static void SetTintOpacity(Border element, double value) => element.SetValue(TintOpacityProperty, value);
    public static double GetTintOpacity(Border element) => element.GetValue(TintOpacityProperty);

    public static void SetEnableShadow(Border element, bool value) => element.SetValue(EnableShadowProperty, value);
    public static bool GetEnableShadow(Border element) => element.GetValue(EnableShadowProperty);

    public static void SetBackdropMode(Border element, LiquidGlassBackdropMode value) => element.SetValue(BackdropModeProperty, value);
    public static LiquidGlassBackdropMode GetBackdropMode(Border element) => element.GetValue(BackdropModeProperty);

    internal static void InvalidateGlass(Border border)
    {
        if (Hosts.TryGetValue(border, out AttachedGlassHost? host))
        {
            host.InvalidateGlass();
        }
    }

    private static void OnEnableGlassChanged(Border border, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Hosts.GetValue(border, static b => new AttachedGlassHost(b)).Attach();
        }
        else if (Hosts.TryGetValue(border, out AttachedGlassHost? host))
        {
            host.Detach();
        }
    }
}
