using System;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public sealed class LiquidGlassSettingsService : IDisposable
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private readonly string _settingsPath;

	private readonly object _saveLock = new object();

	private readonly object _fileWriteLock = new object();

	private CancellationTokenSource? _saveCts;

	public static LiquidGlassSettingsService? Instance { get; private set; }

	public LiquidGlassSettings Settings { get; }

	public LiquidGlassSettingsService(string configFolder)
	{
		Directory.CreateDirectory(configFolder);
		_settingsPath = Path.Combine(configFolder, "settings.json");
		Settings = Load(_settingsPath);
		ApplyToConfig();
		((ObservableObject)Settings).PropertyChanged += (object? _, PropertyChangedEventArgs _) =>
		{
			ApplyToConfig();
			ScheduleDebouncedSave();
		};
		Instance = this;
	}

	private static LiquidGlassSettings Load(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				string text = File.ReadAllText(path);
				LiquidGlassSettings liquidGlassSettings = JsonSerializer.Deserialize<LiquidGlassSettings>(text);
				if (liquidGlassSettings != null)
				{
					if (!text.Contains("\"TextColorMode\"", StringComparison.OrdinalIgnoreCase))
					{
						liquidGlassSettings.TextColorMode = ScheduleTextColorMode.AdaptiveWithOutline;
					}
					return liquidGlassSettings;
				}
			}
		}
		catch
		{
		}
		return new LiquidGlassSettings();
	}

	public void ApplyToConfig()
	{
		LiquidGlassConfig.Transparency = Settings.Transparency;
		LiquidGlassConfig.RefractionStrength = Settings.RefractionStrength;
		LiquidGlassConfig.EdgeRefractionSensitivity = Settings.EdgeRefractionSensitivity;
		LiquidGlassConfig.SideRefractionBoost = Settings.SideRefractionBoost;
		LiquidGlassConfig.MainWindowTargetFps = Settings.MainWindowTargetFps;
		LiquidGlassConfig.BackdropCaptureFps = Settings.BackdropCaptureFps;
		LiquidGlassConfig.EnableMainWindowJelly = Settings.EnableMainWindowJelly;
		LiquidGlassConfig.EnableGeminiBackground = Settings.EnableGeminiBackground;
		LiquidGlassConfig.TextColorMode = Settings.TextColorMode;
		LiquidGlassConfig.EnableDxgiHardwareCapture = Settings.EnableDxgiHardwareCapture;
	}

	private void ScheduleDebouncedSave()
	{
		CancellationToken token;
		lock (_saveLock)
		{
			_saveCts?.Cancel();
			_saveCts?.Dispose();
			_saveCts = new CancellationTokenSource();
			token = _saveCts.Token;
		}
		Task.Run(async () =>
		{
			try
			{
				await Task.Delay(350, token).ConfigureAwait(continueOnCapturedContext: false);
				if (!token.IsCancellationRequested)
				{
					SaveNow();
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch
			{
			}
		});
	}

	public void SaveNow()
	{
		lock (_fileWriteLock)
		{
			try
			{
				string contents = JsonSerializer.Serialize(Settings, JsonOptions);
				string text = _settingsPath + ".tmp";
				File.WriteAllText(text, contents);
				File.Move(text, _settingsPath, overwrite: true);
			}
			catch
			{
			}
		}
	}

	public void Dispose()
	{
		lock (_saveLock)
		{
			_saveCts?.Cancel();
			_saveCts?.Dispose();
			_saveCts = null;
		}
		SaveNow();
	}
}
