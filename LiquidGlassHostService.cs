using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Assists;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Models.Theming;
using ClassIsland.LiquidGlassPlugin.Controls;
using ClassIsland.LiquidGlassPlugin.Engine;
using ClassIsland.LiquidGlassPlugin.Themes;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.LiquidGlassPlugin;

public sealed class LiquidGlassHostService : IHostedService, IDisposable
{
    private sealed class BorderGlassBinder
    {
        private readonly Border _border;

        public BorderGlassBinder(Border border)
        {
            _border = border;
            _border.PropertyChanged += OnPropertyChanged;
        }

        public void SyncAll()
        {
            SyncCornerRadius();
            SyncTintAndOpacity();
            EnsureTransparentHostBorder();
        }

        private void EnsureTransparentHostBorder()
        {
            if (_border.Opacity < 0.99)
            {
                _border.Opacity = 1.0;
            }
            if (!ReferenceEquals(_border.Background, Brushes.Transparent))
            {
                _border.Background = Brushes.Transparent;
            }
            if (!ReferenceEquals(_border.BorderBrush, Brushes.Transparent))
            {
                _border.BorderBrush = Brushes.Transparent;
            }
            _border.BorderThickness = new Thickness(0.0);
            _border.BoxShadow = default;
            _border.ClipToBounds = false;
        }

        private void SyncCornerRadius()
        {
            SyncClassicCornerRadiusIfNeeded(_border);
        }

        private void SyncTintAndOpacity()
        {
            bool isCustomColor = MainWindowStylesAssist.GetIsCustomBackgroundColorEnabled(_border);
            double bgOpacity = MainWindowStylesAssist.GetBackgroundOpacity(_border);
            Color tintColor = isCustomColor ? MainWindowStylesAssist.GetBackgroundColor(_border) : Colors.Transparent;
            LiquidGlassSurfaceAssist.SetTintColor(_border, tintColor);
            LiquidGlassSurfaceAssist.SetTintOpacity(_border, isCustomColor ? bgOpacity : 0.0);
            LiquidGlassSurfaceAssist.InvalidateGlass(_border);
        }

        private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Visual.OpacityProperty)
            {
                if (_border.Opacity < 0.99)
                {
                    _border.Opacity = 1.0;
                }
            }
            else if (args.Property == Border.BackgroundProperty)
            {
                if (!ReferenceEquals(_border.Background, Brushes.Transparent))
                {
                    _border.Background = Brushes.Transparent;
                }
            }
            else if (args.Property == MainWindowStylesAssist.CornerRadiusProperty)
            {
                SyncCornerRadius();
            }
            else if (args.Property == MainWindowStylesAssist.IsCustomBackgroundColorEnabledProperty
                || args.Property == MainWindowStylesAssist.BackgroundCorlorProperty
                || args.Property == MainWindowStylesAssist.BackgroundOpacityProperty
                || args.Property == MainWindowStylesAssist.MainWindowInEditModeProperty)
            {
                SyncTintAndOpacity();
            }
        }
    }

    private readonly LiquidGlassSettingsService _settingsService;
    private readonly IThemeService? _themeService;
    private readonly IXamlThemeService? _xamlThemeService;

    private static readonly ConditionalWeakTable<Control, MainWindowJellyController> LineJellyMap = new();
    private static readonly List<WeakReference<MainWindowJellyController>> ActiveJellyControllers = new();
    private static readonly ConditionalWeakTable<Grid, object> UnclippedGridRoots = new();
    private static readonly ConditionalWeakTable<Border, BorderGlassBinder> EnhancedGlassBorders = new();
    private static readonly ConditionalWeakTable<Window, object> HookedMainWindows = new();
    private static readonly ConditionalWeakTable<Control, object> TransparentLessonLists = new();

    private static readonly string[] LessonItemBackgroundKeys =
    {
        "ListViewItemBackground",
        "ListViewItemBackgroundPointerOver",
        "ListViewItemBackgroundPressed",
        "ListViewItemBackgroundSelected",
        "ListViewItemBackgroundSelectedPointerOver",
        "ListViewItemBackgroundSelectedPressed"
    };

    private LiquidGlassPluginTheme? _themeStyles;
    private IDisposable? _windowOpenedSub;
    private IDisposable? _controlLoadedSub;
    private IDisposable? _templateAppliedSub;
    private bool _started;

    public LiquidGlassHostService(
        LiquidGlassSettingsService settingsService,
        IThemeService? themeService = null,
        IXamlThemeService? xamlThemeService = null)
    {
        _settingsService = settingsService;
        _themeService = themeService;
        _xamlThemeService = xamlThemeService;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            return Task.CompletedTask;
        }
        _started = true;
        _settingsService.ApplyToConfig();

        SyncThemeMode();
        if (_themeService != null)
        {
            _themeService.ThemeUpdated += OnThemeUpdated;
        }
        if (_xamlThemeService != null)
        {
            TryBumpSafeArea(_xamlThemeService, 42.0);
        }

        Dispatcher.UIThread.Post(InitializeUiHooks, DispatcherPriority.Loaded);
        AppBase.Current.AppStarted += OnAppStarted;
        AppBase.Current.AppStopping += OnAppStopping;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Cleanup();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        Cleanup();
    }

    private void Cleanup()
    {
        if (_themeService != null)
        {
            _themeService.ThemeUpdated -= OnThemeUpdated;
        }
        _windowOpenedSub?.Dispose();
        _windowOpenedSub = null;
        _controlLoadedSub?.Dispose();
        _controlLoadedSub = null;
        _templateAppliedSub?.Dispose();
        _templateAppliedSub = null;
        if (Application.Current != null)
        {
            Application.Current.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
            if (_themeStyles != null)
            {
                Application.Current.Styles.Remove(_themeStyles);
                _themeStyles = null;
            }
        }
        AppBase.Current.AppStarted -= OnAppStarted;
        AppBase.Current.AppStopping -= OnAppStopping;
        DesktopBackdropCaptureService.Instance.Dispose();
        _settingsService.Dispose();
    }

    private void SyncThemeMode()
    {
        if (Application.Current != null)
        {
            LiquidGlassConfig.SyncThemeFromApplication();
        }
        else if (_themeService != null)
        {
            LiquidGlassConfig.IsDarkTheme = _themeService.CurrentRealThemeMode == 1;
        }
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        LiquidGlassConfig.SyncThemeFromApplication();
        Dispatcher.UIThread.Post(ScanOpenWindows, DispatcherPriority.Loaded);
    }

    private void OnThemeUpdated(object? sender, ThemeUpdatedEventArgs e)
    {
        LiquidGlassConfig.IsDarkTheme = e.RealThemeMode == 1;
        Dispatcher.UIThread.Post(ScanOpenWindows, DispatcherPriority.Loaded);
    }

    private void OnAppStarted(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SyncThemeMode();
            ScanOpenWindows();
        }, DispatcherPriority.Loaded);
    }

    private void OnAppStopping(object? sender, EventArgs e)
    {
        DesktopBackdropCaptureService.Instance.Dispose();
        _settingsService.SaveNow();
    }

    private void InitializeUiHooks()
    {
        try
        {
            if (Application.Current != null)
            {
                Application.Current.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
                Application.Current.ActualThemeVariantChanged += OnActualThemeVariantChanged;
                LiquidGlassConfig.SyncThemeFromApplication();

                if (_themeStyles == null)
                {
                    _themeStyles = new LiquidGlassPluginTheme();
                    Application.Current.Styles.Add(_themeStyles);
                }
            }

            _windowOpenedSub ??= Window.WindowOpenedEvent.AddClassHandler<Window>(OnAnyWindowOpened, RoutingStrategies.Bubble, true);
            _controlLoadedSub ??= Control.LoadedEvent.AddClassHandler<Control>(OnAnyControlLoaded, RoutingStrategies.Bubble, true);
            _templateAppliedSub ??= TemplatedControl.TemplateAppliedEvent.AddClassHandler<TemplatedControl>(OnAnyTemplateApplied, RoutingStrategies.Bubble, true);
            ScanOpenWindows();
        }
        catch
        {
        }
    }

    private void ScanOpenWindows()
    {
        try
        {
            IReadOnlyList<Window>? windows = AppBase.Current.DesktopLifetime?.Windows;
            if (windows != null)
            {
                foreach (Window window in windows.ToArray())
                {
                    HookWindow(window);
                }
            }
            if (AppBase.Current.MainWindow != null)
            {
                HookWindow(AppBase.Current.MainWindow);
            }
        }
        catch
        {
        }
    }

    private void OnAnyWindowOpened(Window window, RoutedEventArgs e)
    {
        SyncThemeMode();
        HookWindow(window);
    }

    private void HookWindow(Window? window)
    {
        if (window != null && (window == AppBase.Current.MainWindow || window.GetType().Name == "MainWindow"))
        {
            EnhanceMainWindow(window);
        }
    }

    private void EnhanceMainWindow(Window mainWindow)
    {
        LiquidGlassClock.AttachTopLevel(mainWindow);

        if (!HookedMainWindows.TryGetValue(mainWindow, out _))
        {
            HookedMainWindows.Add(mainWindow, new object());
            AttachMainWindowEditModeWatcher(mainWindow);
        }

        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_xamlThemeService != null)
                {
                    TryBumpSafeArea(_xamlThemeService, 42.0);
                }

                bool inEditMode = EditModeHelper.IsTopLevelInEditMode(mainWindow);
                HandleMainWindowEditModeTransition(mainWindow, inEditMode);

                foreach (Visual visualDescendant in mainWindow.GetVisualDescendants())
                {
                    if (visualDescendant is Control control)
                    {
                        switch (control.Name)
                        {
                            case "WorkingRoot":
                            case "RootLayoutTransformControl":
                            case "GridRoot":
                            case "ResourceLoaderBorder":
                            case "RootMainWindowLinesItemsControl":
                                control.ClipToBounds = false;
                                break;
                        }

                        if (control.GetType().Name == "MainWindowLine")
                        {
                            EnhanceMainWindowLine(control);
                        }
                    }
                }
            }
            catch
            {
            }
        }, DispatcherPriority.Loaded);
    }

    private static void AttachMainWindowEditModeWatcher(Window mainWindow)
    {
        bool lastEditMode = EditModeHelper.IsTopLevelInEditMode(mainWindow);

        void CheckEditMode()
        {
            bool current = EditModeHelper.IsTopLevelInEditMode(mainWindow);
            if (!current)
            {
                Control? windowRoot = mainWindow.FindControl<Control>("WindowRoot");
                if (windowRoot != null && MainWindowStylesAssist.GetMainWindowInEditMode(windowRoot))
                {
                    current = true;
                }
            }

            if (current != lastEditMode)
            {
                lastEditMode = current;
                HandleMainWindowEditModeTransition(mainWindow, current);
            }
        }

        mainWindow.PropertyChanged += (_, args) =>
        {
            if (args.Property == MainWindowStylesAssist.MainWindowInEditModeProperty
                || args.Property == Window.TitleProperty)
            {
                CheckEditMode();
            }
        };

        mainWindow.Classes.CollectionChanged += (_, _) => CheckEditMode();

        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                Control? windowRoot = mainWindow.FindControl<Control>("WindowRoot");
                if (windowRoot != null)
                {
                    windowRoot.PropertyChanged += (_, args) =>
                    {
                        if (args.Property == MainWindowStylesAssist.MainWindowInEditModeProperty)
                        {
                            CheckEditMode();
                        }
                    };
                }
                CheckEditMode();
            }
            catch
            {
            }
        }, DispatcherPriority.Loaded);
    }

    private static void HandleMainWindowEditModeTransition(Window mainWindow, bool inEditMode)
    {
        try
        {
            LiquidGlassConfig.SyncThemeFromApplication();
            nint hwnd = mainWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            DesktopBackdropCaptureService.Instance.SetEditModePaused(hwnd, inEditMode);
            LiquidGlassClock.SetMainWindowEditMode(inEditMode);
            ScheduleTextOutlineAssist.NotifyEditModeChanged(inEditMode);

            if (inEditMode)
            {
                lock (ActiveJellyControllers)
                {
                    for (int i = ActiveJellyControllers.Count - 1; i >= 0; i--)
                    {
                        if (ActiveJellyControllers[i].TryGetTarget(out MainWindowJellyController? ctrl))
                        {
                            ctrl.ForceSuppressForEditMode();
                        }
                        else
                        {
                            ActiveJellyControllers.RemoveAt(i);
                        }
                    }
                }
            }

            foreach (Visual descendant in mainWindow.GetVisualDescendants())
            {
                if (descendant is LiquidGlassBorder glass)
                {
                    glass.InvalidateVisual();
                }
            }
        }
        catch
        {
        }
    }

    private static bool IsMainWindowLineBackgroundBorder(Border border)
    {
        if (border.Classes.Contains("line-background"))
        {
            return true;
        }
        if (border.Name == "BackgroundBorder" && border.Classes.Contains("background"))
        {
            return true;
        }
        return false;
    }

    private void OnAnyControlLoaded(Control control, RoutedEventArgs e)
    {
        if (control.GetType().Name == "MainWindowLine")
        {
            EnhanceMainWindowLine(control);
            return;
        }
        if (control is Border border && IsMainWindowLineBackgroundBorder(border))
        {
            EnhanceMainWindowLineBackgroundBorder(border);
            return;
        }
        if (control is Grid grid && grid.Name == "GridContentRoot")
        {
            ScheduleTextOutlineAssist.AttachToContentRoot(grid);
            return;
        }
        if (control is Grid overlayGrid && overlayGrid.Name == "GridOverlay")
        {
            ScheduleTextOutlineAssist.AttachToContentRoot(overlayGrid, isComponentRoot: false, isOverlayRoot: true);
            return;
        }
        if (control is ComponentPresenter presenter && presenter.IsOnMainWindow)
        {
            if (presenter.IsRootComponent)
            {
                ScheduleTextOutlineAssist.AttachToContentRoot(presenter, isComponentRoot: true);
            }
            Dispatcher.UIThread.Post(() => ScheduleTextOutlineAssist.RefreshHostForDescendant(presenter), DispatcherPriority.Background);
            return;
        }
        if (control is ClassIsland.Core.Abstractions.Controls.ComponentBase)
        {
            ScheduleTextOutlineAssist.RefreshHostForDescendant(control);
            Dispatcher.UIThread.Post(() => ScheduleTextOutlineAssist.RefreshHostForDescendant(control), DispatcherPriority.Background);
            return;
        }
        string typeName = control.GetType().Name;
        if (typeName == "LessonsListBox")
        {
            if (IsInsideMainWindow(control))
            {
                EnsureTransparentLessonsListBox(control);
            }
            ScheduleTextOutlineAssist.RefreshHostForDescendant(control);
            return;
        }
        if (typeName == "LessonControlExpanded"
            || typeName == "LessonControlMinimized"
            || typeName.Contains("NotificationProvider", StringComparison.Ordinal))
        {
            ScheduleTextOutlineAssist.RefreshHostForDescendant(control);
            Dispatcher.UIThread.Post(() => ScheduleTextOutlineAssist.RefreshHostForDescendant(control), DispatcherPriority.Render);
        }
    }

    private static bool IsInsideMainWindow(Control control)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(control);
        return topLevel != null && (topLevel == AppBase.Current.MainWindow || topLevel.GetType().Name == "MainWindow");
    }

    private static void EnsureTransparentLessonsListBox(Control listBox)
    {
        if (TransparentLessonLists.TryGetValue(listBox, out _))
        {
            return;
        }
        TransparentLessonLists.Add(listBox, new object());
        try
        {
            foreach (string key in LessonItemBackgroundKeys)
            {
                listBox.Resources[key] = Brushes.Transparent;
            }
        }
        catch
        {
        }
    }

    private void OnAnyTemplateApplied(TemplatedControl control, TemplateAppliedEventArgs e)
    {
        if (control.GetType().Name == "MainWindowLine")
        {
            Dispatcher.UIThread.Post(() => EnhanceMainWindowLine(control), DispatcherPriority.Loaded);
        }
    }

    private void EnhanceMainWindowLine(Control line)
    {
        try
        {
            line.ClipToBounds = false;
            Grid? contentRoot = null;
            Grid? overlayRoot = null;

            foreach (Visual visualDescendant in line.GetVisualDescendants())
            {
                if (visualDescendant is Grid g)
                {
                    if (g.Name == "GridRoot")
                    {
                        g.ClipToBounds = false;
                        if (g.Clip != null)
                        {
                            g.Clip = null;
                        }
                        if (!UnclippedGridRoots.TryGetValue(g, out _))
                        {
                            UnclippedGridRoots.Add(g, new object());
                            g.PropertyChanged += (_, args) =>
                            {
                                if (args.Property == Visual.ClipProperty && g.Clip != null)
                                {
                                    g.Clip = null;
                                }
                            };
                        }
                    }
                    else if (g.Name == "PART_GridWrapper")
                    {
                        g.ClipToBounds = false;
                    }
                    else if (g.Name == "GridContentRoot")
                    {
                        contentRoot = g;
                    }
                    else if (g.Name == "GridOverlay")
                    {
                        overlayRoot = g;
                    }
                    continue;
                }

                if (visualDescendant is Border border && IsMainWindowLineBackgroundBorder(border))
                {
                    EnhanceMainWindowLineBackgroundBorder(border);
                    continue;
                }

                if (visualDescendant is Control ctrl && ctrl.GetType().Name == "LessonsListBox")
                {
                    EnsureTransparentLessonsListBox(ctrl);
                    continue;
                }

                if (visualDescendant is ComponentPresenter presenter && presenter.IsOnMainWindow && presenter.IsRootComponent)
                {
                    ScheduleTextOutlineAssist.AttachToContentRoot(presenter, isComponentRoot: true);
                }
            }

            if (contentRoot != null)
            {
                ScheduleTextOutlineAssist.AttachToContentRoot(contentRoot);
            }
            if (overlayRoot != null)
            {
                ScheduleTextOutlineAssist.AttachToContentRoot(overlayRoot, isComponentRoot: false, isOverlayRoot: true);
            }

            if (!LineJellyMap.TryGetValue(line, out MainWindowJellyController? controller))
            {
                AvaloniaProperty? isLineFadedProp = AvaloniaPropertyRegistry.Instance.FindRegistered(line.GetType(), "IsLineFaded");
                WeakReference<Control> lineRef = new WeakReference<Control>(line);
                controller = new MainWindowJellyController(
                    line,
                    () => !lineRef.TryGetTarget(out Control? target)
                        ? null
                        : target.GetVisualDescendants().OfType<Grid>().FirstOrDefault(x => x.Name == "PART_GridWrapper"),
                    () => !lineRef.TryGetTarget(out Control? target)
                        ? null
                        : (Visual?)target.GetVisualDescendants().OfType<Grid>().FirstOrDefault(x => x.Name == "GridRoot") ?? target,
                    () => lineRef.TryGetTarget(out Control? target) && EditModeHelper.IsInEditMode(target),
                    isInteracting =>
                    {
                        if (isLineFadedProp != null && lineRef.TryGetTarget(out Control? target))
                        {
                            try
                            {
                                if (isInteracting)
                                {
                                    target.SetValue(isLineFadedProp, false, BindingPriority.LocalValue);
                                }
                                else
                                {
                                    target.ClearValue(isLineFadedProp);
                                }
                            }
                            catch
                            {
                            }
                        }
                    });
                LineJellyMap.Add(line, controller);
                lock (ActiveJellyControllers)
                {
                    ActiveJellyControllers.Add(new WeakReference<MainWindowJellyController>(controller));
                }
                line.Unloaded += (_, _) => controller.Detach();
            }

            controller.Attach();
        }
        catch
        {
        }
    }

    private static void SyncClassicCornerRadiusIfNeeded(Border border)
    {
        if (border.Classes.Contains("line-background"))
        {
            return;
        }

        double cornerRadius = MainWindowStylesAssist.GetCornerRadius(border);
        CornerRadius cr = border.CornerRadius;
        double currentMax = Math.Max(Math.Max(cr.TopLeft, cr.TopRight), Math.Max(cr.BottomLeft, cr.BottomRight));
        if (cornerRadius >= 2.0)
        {
            if (Math.Abs(currentMax - cornerRadius) > 0.25)
            {
                border.CornerRadius = new CornerRadius(cornerRadius);
            }
        }
        else if (currentMax < 2.0)
        {
            border.CornerRadius = new CornerRadius(20.0);
        }
    }

    private static void EnhanceMainWindowLineBackgroundBorder(Border border)
    {
        try
        {
            SyncClassicCornerRadiusIfNeeded(border);
            border.Opacity = 1.0;
            border.Background = Brushes.Transparent;
            border.BorderBrush = Brushes.Transparent;
            border.BorderThickness = new Thickness(0.0);
            border.BoxShadow = default;
            border.ClipToBounds = false;

            LiquidGlassSurfaceAssist.SetBackdropMode(border, LiquidGlassBackdropMode.DesktopCapture);
            LiquidGlassSurfaceAssist.SetEnableShadow(border, true);
            LiquidGlassSurfaceAssist.SetStrengthMultiplier(border, 1.0);

            bool isCustomColor = MainWindowStylesAssist.GetIsCustomBackgroundColorEnabled(border);
            LiquidGlassSurfaceAssist.SetTintColor(border, isCustomColor ? MainWindowStylesAssist.GetBackgroundColor(border) : Colors.Transparent);
            LiquidGlassSurfaceAssist.SetTintOpacity(border, isCustomColor ? MainWindowStylesAssist.GetBackgroundOpacity(border) : 0.0);
            LiquidGlassSurfaceAssist.SetEnableGlass(border, true);

            BorderGlassBinder binder = EnhancedGlassBorders.GetValue(border, static b => new BorderGlassBinder(b));
            binder.SyncAll();
        }
        catch
        {
        }
    }

    private static void TryBumpSafeArea(IXamlThemeService svc, double minPx)
    {
        try
        {
            PropertyInfo? property = svc.GetType().GetProperty("ActualVerticalSafeAreaPx");
            if (property != null && property.CanWrite && svc.ActualVerticalSafeAreaPx < minPx)
            {
                property.SetValue(svc, minPx);
            }
        }
        catch
        {
        }
    }
}
