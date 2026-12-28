using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public partial class LiquidGlassSettings : ObservableObject
{
    [ObservableProperty]
    private double _transparency = 0.88;

    [ObservableProperty]
    private double _refractionStrength = 72.0;

    [ObservableProperty]
    private double _edgeRefractionSensitivity = 0.65;

    [ObservableProperty]
    private double _sideRefractionBoost = 1.15;

    [ObservableProperty]
    private int _mainWindowTargetFps = 60;

    [ObservableProperty]
    private int _backdropCaptureFps = 60;

    [ObservableProperty]
    private bool _enableMainWindowJelly = true;

    [ObservableProperty]
    private bool _enableGeminiBackground = true;

    [ObservableProperty]
    private ScheduleTextColorMode _textColorMode = ScheduleTextColorMode.AdaptiveWithOutline;

    [ObservableProperty]
    private bool _enableScheduleTextOutline = true;

    [ObservableProperty]
    private bool _enableDxgiHardwareCapture = true;
}
