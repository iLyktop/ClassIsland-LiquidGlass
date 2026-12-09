using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using ClassIsland.Core.Assists;
using ClassIsland.LiquidGlassPlugin.Controls;

namespace ClassIsland.LiquidGlassPlugin.Themes;

public sealed class LiquidGlassMainThemeStyles : Styles
{
    public LiquidGlassMainThemeStyles()
    {
        try
        {
            if (AvaloniaXamlLoader.Load(new Uri("avares://ClassIsland/XamlThemes/FluentTheme/Styles.axaml")) is IStyle fluentStyles)
            {
                Add(fluentStyles);
            }
        }
        catch
        {
        }

        Style lineBgStyle = new Style(x => x.OfType<Border>().Class("line-background"));
        lineBgStyle.Setters.Add(new Setter(Visual.OpacityProperty, 1.0));
        lineBgStyle.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Transparent));
        lineBgStyle.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Transparent));
        lineBgStyle.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(0.0)));
        lineBgStyle.Setters.Add(new Setter(Border.BoxShadowProperty, default(BoxShadows)));
        lineBgStyle.Setters.Add(new Setter(Visual.ClipToBoundsProperty, false));
        lineBgStyle.Setters.Add(new Setter(LiquidGlassSurfaceAssist.BackdropModeProperty, LiquidGlassBackdropMode.DesktopCapture));
        lineBgStyle.Setters.Add(new Setter(LiquidGlassSurfaceAssist.EnableShadowProperty, true));
        lineBgStyle.Setters.Add(new Setter(LiquidGlassSurfaceAssist.StrengthMultiplierProperty, 1.0));
        lineBgStyle.Setters.Add(new Setter(LiquidGlassSurfaceAssist.EnableGlassProperty, true));
        Add(lineBgStyle);

        Style customBgStyle = new Style(x => x.OfType<Border>()
            .PropertyEquals(MainWindowStylesAssist.IsCustomBackgroundColorEnabledProperty, true)
            .Class("line-background"));
        customBgStyle.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Transparent));
        Add(customBgStyle);
    }
}
