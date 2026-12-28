using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.LiquidGlassPlugin.Controls;
using ClassIsland.LiquidGlassPlugin.Engine;
using Microsoft.Extensions.DependencyInjection;

namespace ClassIsland.LiquidGlassPlugin.Views;

[SettingsPageInfo("classisland.liquid-glass.settings", "液态玻璃", "\ue2b7", "\ue2b6", SettingsPageCategory.External)]
public partial class LiquidGlassSettingsPage : SettingsPageBase
{
    private readonly LiquidGlassSettingsService? _settingsService;
    private readonly DispatcherTimer _diagTimer;
    private bool _initializing = true;

    public LiquidGlassSettingsPage()
    {
        InitializeComponent();
        _diagTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(450.0)
        };
        _diagTimer.Tick += (_, _) => UpdateDiagnostics();
        _initializing = false;
    }

    [ActivatorUtilitiesConstructor]
    public LiquidGlassSettingsPage(LiquidGlassSettingsService settingsService)
    {
        _settingsService = settingsService;
        InitializeComponent();
        LoadFromSettings();
        _diagTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(450.0)
        };
        _diagTimer.Tick += (_, _) => UpdateDiagnostics();
        _initializing = false;
        UpdateDiagnostics();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateDiagnostics();
        _diagTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _diagTimer.Stop();
    }

    private void UpdateDiagnostics()
    {
        if (TextDiagnostics != null)
        {
            string captureSummary = DesktopBackdropCaptureService.Instance.LastCaptureModeSummary;
            double renderFps = LiquidGlassClock.MeasuredRenderFps;
            double captureFps = DesktopBackdropCaptureService.Instance.MeasuredCaptureFps;
            string adaptiveSummary = ScheduleTextOutlineAssist.LastAdaptiveStateSummary;
            string? compileError = LiquidGlassShaderEngine.LastBackdropCompileError;
            string shaderStatus = string.IsNullOrWhiteSpace(compileError) ? "SkSL 正常" : ("SkSL 错误: " + compileError);
            TextDiagnostics.Text = $"帧率：渲染 {renderFps:F0} FPS / 采集 {captureFps:F0} FPS  |  捕获：{captureSummary}  |  文字：{adaptiveSummary}  |  {shaderStatus}";
        }
    }

    private void LoadFromSettings()
    {
        if (_settingsService == null)
        {
            return;
        }

        LiquidGlassSettings settings = _settingsService.Settings;
        ComboTextColorMode.SelectedIndex = settings.TextColorMode switch
        {
            ScheduleTextColorMode.AdaptiveWithOutline => 0,
            ScheduleTextColorMode.Adaptive => 1,
            ScheduleTextColorMode.BlackWithWhiteOutline => 2,
            ScheduleTextColorMode.FollowTheme => 3,
            _ => 0
        };
        SliderEdgeSensitivity.Value = settings.EdgeRefractionSensitivity;
        TextEdgeSensitivityValue.Text = $"{settings.EdgeRefractionSensitivity * 100.0:F0}%";
        SliderSideBoost.Value = settings.SideRefractionBoost;
        TextSideBoostValue.Text = $"{settings.SideRefractionBoost:F2}x";
        SliderTransparency.Value = settings.Transparency;
        TextTransparencyValue.Text = $"{settings.Transparency * 100.0:F1}%";
        SliderRefraction.Value = settings.RefractionStrength;
        TextRefractionValue.Text = $"{settings.RefractionStrength:F1}";
        SliderTargetFps.Value = settings.MainWindowTargetFps;
        TextTargetFpsValue.Text = $"{settings.MainWindowTargetFps} FPS";
        SliderCaptureFps.Value = settings.BackdropCaptureFps;
        TextCaptureFpsValue.Text = $"{settings.BackdropCaptureFps} FPS";
        ToggleDxgiCapture.IsChecked = settings.EnableDxgiHardwareCapture;
        ToggleMainWindowJelly.IsChecked = settings.EnableMainWindowJelly;
        ToggleGeminiBg.IsChecked = settings.EnableGeminiBackground;
    }

    private void ComboTextColorMode_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.TextColorMode = ComboTextColorMode.SelectedIndex switch
            {
                0 => ScheduleTextColorMode.AdaptiveWithOutline,
                1 => ScheduleTextColorMode.Adaptive,
                2 => ScheduleTextColorMode.BlackWithWhiteOutline,
                3 => ScheduleTextColorMode.FollowTheme,
                _ => ScheduleTextColorMode.AdaptiveWithOutline
            };
            UpdateDiagnostics();
        }
    }

    private void SliderEdgeSensitivity_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.EdgeRefractionSensitivity = e.NewValue;
            TextEdgeSensitivityValue.Text = $"{e.NewValue * 100.0:F0}%";
        }
    }

    private void ButtonResetEdgeSensitivity_OnClick(object? sender, RoutedEventArgs e) => SliderEdgeSensitivity.Value = 0.65;

    private void SliderSideBoost_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.SideRefractionBoost = e.NewValue;
            TextSideBoostValue.Text = $"{e.NewValue:F2}x";
        }
    }

    private void ButtonResetSideBoost_OnClick(object? sender, RoutedEventArgs e) => SliderSideBoost.Value = 1.15;

    private void SliderTransparency_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.Transparency = e.NewValue;
            TextTransparencyValue.Text = $"{e.NewValue * 100.0:F1}%";
        }
    }

    private void ButtonResetTransparency_OnClick(object? sender, RoutedEventArgs e) => SliderTransparency.Value = 0.88;

    private void SliderRefraction_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.RefractionStrength = e.NewValue;
            TextRefractionValue.Text = $"{e.NewValue:F1}";
        }
    }

    private void ButtonResetRefraction_OnClick(object? sender, RoutedEventArgs e) => SliderRefraction.Value = 72.0;

    private void SliderTargetFps_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            int fps = (int)Math.Round(e.NewValue);
            _settingsService.Settings.MainWindowTargetFps = fps;
            TextTargetFpsValue.Text = $"{fps} FPS";
        }
    }

    private void ButtonFps30_OnClick(object? sender, RoutedEventArgs e) => SliderTargetFps.Value = 30.0;
    private void ButtonFps60_OnClick(object? sender, RoutedEventArgs e) => SliderTargetFps.Value = 60.0;
    private void ButtonFps120_OnClick(object? sender, RoutedEventArgs e) => SliderTargetFps.Value = 120.0;

    private void SliderCaptureFps_OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            int fps = (int)Math.Round(e.NewValue);
            _settingsService.Settings.BackdropCaptureFps = fps;
            TextCaptureFpsValue.Text = $"{fps} FPS";
        }
    }

    private void ButtonCapFps30_OnClick(object? sender, RoutedEventArgs e) => SliderCaptureFps.Value = 30.0;
    private void ButtonCapFps60_OnClick(object? sender, RoutedEventArgs e) => SliderCaptureFps.Value = 60.0;
    private void ButtonCapFps120_OnClick(object? sender, RoutedEventArgs e) => SliderCaptureFps.Value = 120.0;

    private void ToggleDxgiCapture_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.EnableDxgiHardwareCapture = ToggleDxgiCapture.IsChecked == true;
        }
    }

    private void ToggleMainWindowJelly_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.EnableMainWindowJelly = ToggleMainWindowJelly.IsChecked == true;
        }
    }

    private void ToggleGeminiBg_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (!_initializing && _settingsService != null)
        {
            _settingsService.Settings.EnableGeminiBackground = ToggleGeminiBg.IsChecked == true;
        }
    }
}
