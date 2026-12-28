using System;
using Avalonia;
using Avalonia.Styling;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public static class LiquidGlassConfig
{
	private static double _transparency = 0.88;

	private static double _refractionStrength = 72.0;

	private static double _edgeRefractionSensitivity = 0.65;

	private static double _sideRefractionBoost = 1.15;

	private static int _mainWindowTargetFps = 60;

	private static int _backdropCaptureFps = 60;

	private static bool _isDarkTheme = true;

	private static bool _enableMainWindowJelly = true;

	private static bool _enableGeminiBackground = true;

	private static ScheduleTextColorMode _textColorMode = ScheduleTextColorMode.AdaptiveWithOutline;

	private static bool _enableDxgiHardwareCapture = true;

	public static double Transparency
	{
		get
		{
			return _transparency;
		}
		set
		{
			double num = Math.Clamp(value, 0.0, 1.0);
			if (!(Math.Abs(_transparency - num) < 0.0005))
			{
				_transparency = num;
				RaiseChanged();
			}
		}
	}

	public static double RefractionStrength
	{
		get
		{
			return _refractionStrength;
		}
		set
		{
			double num = Math.Clamp(value, 0.0, 160.0);
			if (!(Math.Abs(_refractionStrength - num) < 0.05))
			{
				_refractionStrength = num;
				RaiseChanged();
			}
		}
	}

	public static double EdgeRefractionSensitivity
	{
		get
		{
			return _edgeRefractionSensitivity;
		}
		set
		{
			double num = Math.Clamp(value, 0.0, 1.0);
			if (!(Math.Abs(_edgeRefractionSensitivity - num) < 0.002))
			{
				_edgeRefractionSensitivity = num;
				RaiseChanged();
			}
		}
	}

	public static double SideRefractionBoost
	{
		get
		{
			return _sideRefractionBoost;
		}
		set
		{
			double num = Math.Clamp(value, 0.5, 2.0);
			if (!(Math.Abs(_sideRefractionBoost - num) < 0.005))
			{
				_sideRefractionBoost = num;
				RaiseChanged();
			}
		}
	}

	public static int MainWindowTargetFps
	{
		get
		{
			return _mainWindowTargetFps;
		}
		set
		{
			int num = Math.Clamp(value, 10, 240);
			if (_mainWindowTargetFps != num)
			{
				_mainWindowTargetFps = num;
				LiquidGlassClock.RefreshInterval();
				RaiseChanged();
			}
		}
	}

	public static int BackdropCaptureFps
	{
		get
		{
			return _backdropCaptureFps;
		}
		set
		{
			int num = Math.Clamp(value, 10, 120);
			if (_backdropCaptureFps != num)
			{
				_backdropCaptureFps = num;
				RaiseChanged();
			}
		}
	}

	public static double MainWindowFrameIntervalSeconds => 1.0 / (double)Math.Clamp(_mainWindowTargetFps, 10, 240);

	public static bool IsDarkTheme
	{
		get
		{
			return _isDarkTheme;
		}
		set
		{
			if (_isDarkTheme != value)
			{
				_isDarkTheme = value;
				RaiseChanged();
			}
		}
	}

	public static bool EnableMainWindowJelly
	{
		get
		{
			return _enableMainWindowJelly;
		}
		set
		{
			if (_enableMainWindowJelly != value)
			{
				_enableMainWindowJelly = value;
				RaiseChanged();
			}
		}
	}

	public static bool EnableGeminiBackground
	{
		get
		{
			return _enableGeminiBackground;
		}
		set
		{
			if (_enableGeminiBackground != value)
			{
				_enableGeminiBackground = value;
				RaiseChanged();
			}
		}
	}

	public static ScheduleTextColorMode TextColorMode
	{
		get
		{
			return _textColorMode;
		}
		set
		{
			if (_textColorMode != value)
			{
				_textColorMode = value;
				RaiseChanged();
			}
		}
	}

	public static bool EnableDxgiHardwareCapture
	{
		get
		{
			return _enableDxgiHardwareCapture;
		}
		set
		{
			if (_enableDxgiHardwareCapture != value)
			{
				_enableDxgiHardwareCapture = value;
				RaiseChanged();
			}
		}
	}

	public static event Action? ConfigChanged;

	public static void SyncThemeFromApplication()
	{
		Application current = Application.Current;
		if (current != null)
		{
			IsDarkTheme = current.ActualThemeVariant != ThemeVariant.Light;
		}
	}

	private static void RaiseChanged()
	{
		Action configChanged = ConfigChanged;
		if (configChanged == null)
		{
			return;
		}
		Delegate[] invocationList = configChanged.GetInvocationList();
		foreach (Delegate obj in invocationList)
		{
			try
			{
				((Action)obj)();
			}
			catch
			{
			}
		}
	}
}
