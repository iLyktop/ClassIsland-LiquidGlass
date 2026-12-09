using Avalonia;
using Avalonia.Controls;
using ClassIsland.Core.Assists;

namespace ClassIsland.LiquidGlassPlugin.Engine;

internal static class EditModeHelper
{
    public static bool IsInEditMode(Visual? visual)
    {
        if (visual == null)
        {
            return false;
        }

        if (visual is Control control && MainWindowStylesAssist.GetMainWindowInEditMode(control))
        {
            return true;
        }

        TopLevel? topLevel = TopLevel.GetTopLevel(visual);
        if (topLevel != null)
        {
            if (topLevel.Classes.Contains(":edit-mode"))
            {
                return true;
            }

            if (MainWindowStylesAssist.GetMainWindowInEditMode(topLevel))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsTopLevelInEditMode(TopLevel? topLevel)
    {
        if (topLevel == null)
        {
            return false;
        }

        return topLevel.Classes.Contains(":edit-mode")
            || MainWindowStylesAssist.GetMainWindowInEditMode(topLevel);
    }
}
