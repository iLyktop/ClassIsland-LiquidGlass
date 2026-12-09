using System;
using System.Reflection;
using System.Runtime.Loader;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Models.XamlTheme;
using ClassIsland.LiquidGlassPlugin.Engine;
using ClassIsland.LiquidGlassPlugin.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.LiquidGlassPlugin;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        Assembly pluginAssembly = typeof(Plugin).Assembly;
        string? pluginName = pluginAssembly.GetName().Name;
        AssemblyLoadContext.Default.Resolving += (AssemblyLoadContext _, AssemblyName name) =>
            !string.Equals(name.Name, pluginName, StringComparison.OrdinalIgnoreCase) ? null : pluginAssembly;

        LiquidGlassSettingsService settingsService = new LiquidGlassSettingsService(PluginConfigFolder);
        services.AddSingleton(settingsService);
        services.AddHostedService<LiquidGlassHostService>();

        services.AddXamlTheme(
            new Uri("avares://ClassIsland.LiquidGlassPlugin/Themes/LiquidGlassMainTheme.axaml"),
            new ThemeManifest
            {
                Id = "classisland.liquid-glass.theme",
                Name = "Liquid Glass 液态玻璃",
                Description = "仿 iOS 液态玻璃效果，实时折射岛下的元素，下拉灵动岛会有 Q 弹效果。",
                Version = "2.3.3.0",
                Author = "iLyktop",
                Url = "https://github.com/iLyktop/ClassIsland-LiquidGlass",
                Banner = "avares://ClassIsland.LiquidGlassPlugin/Assets/banner.png",
                VerticalSafeAreaPx = 42.0
            });

        services.AddSettingsPage<LiquidGlassSettingsPage>();
    }
}
