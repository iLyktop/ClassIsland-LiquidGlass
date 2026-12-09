using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace ClassIsland.LiquidGlassPlugin.Themes;

public partial class LiquidGlassPluginTheme : Styles
{
    public LiquidGlassPluginTheme()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
