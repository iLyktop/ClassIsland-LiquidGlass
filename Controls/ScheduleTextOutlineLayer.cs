using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Assists;
using ClassIsland.Core.Controls;
using ClassIsland.LiquidGlassPlugin.Engine;

namespace ClassIsland.LiquidGlassPlugin.Controls;

/// <summary>
/// Renders crisp, zero-blur 8-direction text outlines directly behind TextBlocks
/// (matching LiquidGlassMonitor's Direct2D DrawOutlinedText technique), eliminating
/// DropShadowEffect blur halos, gray edges on completed lessons, and offscreen blur lag.
/// </summary>
public sealed class ScheduleTextOutlineLayer : Control
{
    // Exact 8-direction outline offsets modeled after LiquidGlassMonitor (renderer.h)
    private static readonly Point[] SolidOutlineOffsets =
    {
        new Point(-1.05, 0.0),
        new Point(1.05, 0.0),
        new Point(0.0, -1.05),
        new Point(0.0, 1.05),
        new Point(-0.85, -0.85),
        new Point(0.85, -0.85),
        new Point(-0.85, 0.85),
        new Point(0.85, 0.85)
    };

    // Tighter, lighter offsets for completed/faded lessons so small glyphs never plug up or turn muddy
    private static readonly Point[] FadedOutlineOffsets =
    {
        new Point(-0.72, 0.0),
        new Point(0.72, 0.0),
        new Point(0.0, -0.72),
        new Point(0.0, 0.72),
        new Point(-0.56, -0.56),
        new Point(0.56, -0.56),
        new Point(-0.56, 0.56),
        new Point(0.56, 0.56)
    };

    // Soft two-tap micro shadow for Adaptive (no-outline) mode
    private static readonly Point[] SoftShadowOffsets =
    {
        new Point(0.0, 0.55),
        new Point(0.0, 1.05)
    };

    private readonly WeakReference<Control> _hostRef;
    private readonly bool _isComponentRoot;
    private bool _enabled;
    private bool _isOutlineMode = true;
    private bool _isDarkBackdrop = true;
    private Color _outlineColor = Colors.Black;
    private bool _invalidateQueued;
    private bool _layoutHooked;

    private readonly Dictionary<uint, ImmutableSolidColorBrush> _brushCache = new Dictionary<uint, ImmutableSolidColorBrush>();

    private ImmutableSolidColorBrush GetImmutableBrush(Color color)
    {
        uint key = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        if (!_brushCache.TryGetValue(key, out ImmutableSolidColorBrush? brush))
        {
            if (_brushCache.Count > 32)
            {
                _brushCache.Clear();
            }
            brush = new ImmutableSolidColorBrush(color);
            _brushCache[key] = brush;
        }
        return brush;
    }

    public ScheduleTextOutlineLayer(Control hostControl, bool isComponentRoot)
    {
        _hostRef = new WeakReference<Control>(hostControl);
        _isComponentRoot = isComponentRoot;
        IsHitTestVisible = false;
        ClipToBounds = false;
        ZIndex = -50;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        AttachLayoutHook(hostControl);
    }

    public void AttachLayoutHook(Control hostControl)
    {
        if (_layoutHooked)
        {
            return;
        }
        _layoutHooked = true;
        hostControl.LayoutUpdated += OnHostLayoutUpdated;
    }

    public void DetachLayoutHook()
    {
        if (_layoutHooked && _hostRef.TryGetTarget(out Control? host))
        {
            host.LayoutUpdated -= OnHostLayoutUpdated;
        }
        _layoutHooked = false;
    }

    private void OnHostLayoutUpdated(object? sender, EventArgs e)
    {
        if (!_enabled || _invalidateQueued)
        {
            return;
        }
        _invalidateQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _invalidateQueued = false;
            if (_enabled && this.IsAttachedToVisualTree())
            {
                InvalidateVisual();
            }
        }, DispatcherPriority.Render);
    }

    public void Configure(bool enabled, bool isOutlineMode, bool isDarkBackdrop, Color outlineColor)
    {
        bool changed = _enabled != enabled
            || _isOutlineMode != isOutlineMode
            || _isDarkBackdrop != isDarkBackdrop
            || _outlineColor != outlineColor;

        _enabled = enabled;
        _isOutlineMode = isOutlineMode;
        _isDarkBackdrop = isDarkBackdrop;
        _outlineColor = outlineColor;

        if (changed)
        {
            InvalidateVisual();
        }
    }

    public void RequestRedraw()
    {
        if (_enabled)
        {
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_hostRef.TryGetTarget(out Control? host))
        {
            AttachLayoutHook(host);
        }
        if (_enabled)
        {
            InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DetachLayoutHook();
    }

    public override void Render(DrawingContext context)
    {
        if (!_enabled || !_hostRef.TryGetTarget(out Control? host))
        {
            return;
        }

        if (EditModeHelper.IsInEditMode(host))
        {
            return;
        }

        bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(host);
        bool skipSubComponentPresenters = !_isComponentRoot && isSeparated;

        double hostOpacity = host.Opacity;
        if (hostOpacity <= 0.02 || !host.IsVisible)
        {
            return;
        }

        try
        {
            RenderSubtree(context, host, host, skipSubComponentPresenters, 1.0, inFadedLesson: false);
        }
        catch
        {
        }
    }

    private void RenderSubtree(
        DrawingContext context,
        Visual root,
        Visual current,
        bool skipSubComponentPresenters,
        double parentOpacity,
        bool inFadedLesson)
    {
        if (!ReferenceEquals(current, root))
        {
            if (ReferenceEquals(current, this) || !current.IsVisible)
            {
                return;
            }

            if (current is ComponentPresenter presenter)
            {
                if (skipSubComponentPresenters && presenter.IsRootComponent)
                {
                    return;
                }
                if (presenter.Settings?.IsCustomForegroundColorEnabled == true)
                {
                    return;
                }
            }
        }

        double effectiveOpacity = ReferenceEquals(current, root) ? 1.0 : parentOpacity * current.Opacity;
        if (effectiveOpacity <= 0.02)
        {
            return;
        }

        if (!inFadedLesson && current is Control ctrl && ctrl.Name == "_LessonsRoot" && ctrl.Classes.Contains("faded"))
        {
            inFadedLesson = true;
        }

        if (current is TextBlock tb)
        {
            DrawTextBlockOutline(context, tb, effectiveOpacity, inFadedLesson);
            return;
        }

        foreach (Visual child in current.GetVisualChildren())
        {
            RenderSubtree(context, root, child, skipSubComponentPresenters, effectiveOpacity, inFadedLesson);
        }
    }

    private void DrawTextBlockOutline(DrawingContext context, TextBlock tb, double effectiveOpacity, bool inFadedLesson)
    {
        Rect bounds = tb.Bounds;
        if (bounds.Width < 0.5 || bounds.Height < 0.5)
        {
            return;
        }

        TextLayout? layout = tb.TextLayout;
        if (layout == null || layout.TextLines == null || layout.TextLines.Count == 0)
        {
            return;
        }

        Matrix? toLayer = tb.TransformToVisual(this);
        if (!toLayer.HasValue)
        {
            return;
        }

        // Match Avalonia TextBlock.RenderCore exact origin calculation
        Thickness padding = tb.Padding;
        if (tb.UseLayoutRounding)
        {
            double scale = LayoutHelper.GetLayoutScale(tb);
            padding = LayoutHelper.RoundLayoutThickness(padding, scale, scale);
        }

        double originX = padding.Left;
        double top = padding.Top;
        double textHeight = layout.Height;
        if (bounds.Height < textHeight)
        {
            switch (tb.VerticalAlignment)
            {
                case VerticalAlignment.Center:
                    top += (bounds.Height - textHeight) * 0.5;
                    break;
                case VerticalAlignment.Bottom:
                    top += bounds.Height - textHeight;
                    break;
            }
        }

        bool isFaded = inFadedLesson || effectiveOpacity < 0.85;
        Point[] offsets;
        byte alpha;

        if (_isOutlineMode)
        {
            if (isFaded)
            {
                // Completed lessons: lighter, tighter halo scaled by effective opacity so glyphs stay airy & readable
                offsets = FadedOutlineOffsets;
                double baseAlpha = _isDarkBackdrop ? 0.48 : 0.56;
                alpha = (byte)Math.Clamp((int)Math.Round(255.0 * baseAlpha * effectiveOpacity), 0, 255);
            }
            else
            {
                // Active/upcoming lessons: crisp 8-direction solid outline matching LiquidGlassMonitor
                offsets = SolidOutlineOffsets;
                double baseAlpha = _isDarkBackdrop ? 0.89 : 0.92;
                alpha = (byte)Math.Clamp((int)Math.Round(255.0 * baseAlpha * effectiveOpacity), 0, 255);
            }
        }
        else
        {
            offsets = SoftShadowOffsets;
            double baseAlpha = isFaded ? 0.34 : 0.58;
            alpha = (byte)Math.Clamp((int)Math.Round(255.0 * baseAlpha * effectiveOpacity), 0, 255);
        }

        // Quantize alpha to multiples of 4 so animations reuse cached immutable brushes smoothly
        alpha = (byte)Math.Clamp((alpha / 4) * 4, 0, 255);
        if (alpha < 6)
        {
            return;
        }

        ImmutableSolidColorBrush brush = GetImmutableBrush(Color.FromArgb(alpha, _outlineColor.R, _outlineColor.G, _outlineColor.B));

        using (context.PushTransform(toLayer.Value))
        {
            double currentY = top;
            IReadOnlyList<TextLine> lines = layout.TextLines;
            for (int li = 0; li < lines.Count; li++)
            {
                TextLine line = lines[li];
                double currentX = originX + line.Start;
                IReadOnlyList<TextRun> runs = line.TextRuns;

                for (int ri = 0; ri < runs.Count; ri++)
                {
                    if (runs[ri] is not DrawableTextRun drawableRun)
                    {
                        continue;
                    }

                    double baselineOffset = GetBaselineOffset(line, drawableRun);
                    if (drawableRun is ShapedTextRun shaped
                        && shaped.GlyphRun != null
                        && shaped.GlyphRun.GlyphInfos.Count > 0
                        && shaped.Properties.Typeface != default)
                    {
                        double runY = currentY + baselineOffset;
                        GlyphRun glyphRun = shaped.GlyphRun;
                        for (int oi = 0; oi < offsets.Length; oi++)
                        {
                            Point off = offsets[oi];
                            using (context.PushTransform(Matrix.CreateTranslation(currentX + off.X, runY + off.Y)))
                            {
                                context.DrawGlyphRun(brush, glyphRun);
                            }
                        }
                    }

                    currentX += drawableRun.Size.Width;
                }

                currentY += line.Height;
            }
        }
    }

    private static double GetBaselineOffset(TextLine textLine, DrawableTextRun textRun)
    {
        double baseline = textRun.Baseline;
        BaselineAlignment alignment = textRun.Properties?.BaselineAlignment ?? BaselineAlignment.Baseline;
        double offset = -baseline;

        switch (alignment)
        {
            case BaselineAlignment.Baseline:
                offset += textLine.Baseline;
                break;
            case BaselineAlignment.Top:
            case BaselineAlignment.TextTop:
                offset += textLine.Height - textLine.Extent + textRun.Size.Height * 0.5;
                break;
            case BaselineAlignment.Center:
                offset += textLine.Height * 0.5 + baseline - textRun.Size.Height * 0.5;
                break;
            case BaselineAlignment.Subscript:
            case BaselineAlignment.Bottom:
            case BaselineAlignment.TextBottom:
                offset += textLine.Height - textRun.Size.Height + baseline;
                break;
            case BaselineAlignment.Superscript:
                offset += baseline;
                break;
            default:
                offset += textLine.Baseline;
                break;
        }

        return offset;
    }

    /// <summary>
    /// Inserts the outline layer directly behind text content and above the liquid glass surface.
    /// </summary>
    public static ScheduleTextOutlineLayer? EnsureInstalled(Control hostControl, bool isComponentRoot, bool isOverlayRoot)
    {
        try
        {
            if (isOverlayRoot)
            {
                Panel? innerPanel = FindOverlayContentPanel(hostControl);
                if (innerPanel == null)
                {
                    return null;
                }
                foreach (Control child in innerPanel.Children)
                {
                    if (child is ScheduleTextOutlineLayer existing)
                    {
                        return existing;
                    }
                }
                ScheduleTextOutlineLayer layer = new ScheduleTextOutlineLayer(hostControl, isComponentRoot: false);
                if (innerPanel is Grid ig)
                {
                    Grid.SetRowSpan(layer, Math.Max(1, ig.RowDefinitions.Count + 4));
                    Grid.SetColumnSpan(layer, Math.Max(1, ig.ColumnDefinitions.Count + 4));
                }
                innerPanel.Children.Insert(0, layer);
                return layer;
            }

            if (isComponentRoot)
            {
                Panel? hostPanel = FindSeparatedComponentPanel(hostControl, depth: 0);
                if (hostPanel == null)
                {
                    return null;
                }
                foreach (Control child in hostPanel.Children)
                {
                    if (child is ScheduleTextOutlineLayer existing)
                    {
                        return existing;
                    }
                }
                foreach (Control child in hostPanel.Children)
                {
                    if (child is Border b && b.Classes.Contains("line-background"))
                    {
                        b.ZIndex = -100;
                    }
                }
                ScheduleTextOutlineLayer layer = new ScheduleTextOutlineLayer(hostControl, isComponentRoot: true);
                if (hostPanel is Grid hg)
                {
                    Grid.SetRowSpan(layer, Math.Max(1, hg.RowDefinitions.Count + 4));
                    Grid.SetColumnSpan(layer, Math.Max(1, hg.ColumnDefinitions.Count + 4));
                }
                hostPanel.Children.Insert(0, layer);
                return layer;
            }

            if (hostControl is Grid grid)
            {
                foreach (Control child in grid.Children)
                {
                    if (child is ScheduleTextOutlineLayer existing)
                    {
                        return existing;
                    }
                }
                ScheduleTextOutlineLayer layer = new ScheduleTextOutlineLayer(hostControl, isComponentRoot: false);
                Grid.SetRowSpan(layer, Math.Max(1, grid.RowDefinitions.Count + 4));
                Grid.SetColumnSpan(layer, Math.Max(1, grid.ColumnDefinitions.Count + 4));
                grid.Children.Insert(0, layer);
                return layer;
            }
        }
        catch
        {
        }

        return null;
    }

    private static Panel? FindOverlayContentPanel(Control overlayRoot)
    {
        foreach (Visual descendant in overlayRoot.GetVisualDescendants())
        {
            if (descendant is Avalonia.Controls.Presenters.ContentPresenter cp && cp.GetVisualParent() is Panel panel)
            {
                return panel;
            }
        }
        return null;
    }

    private static Panel? FindSeparatedComponentPanel(Visual current, int depth)
    {
        if (depth > 5)
        {
            return null;
        }
        foreach (Visual child in current.GetVisualChildren())
        {
            if (child is ComponentPresenter)
            {
                continue;
            }
            if (child is Border b && b.Classes.Contains("line-background") && b.GetVisualParent() is Panel panel)
            {
                return panel;
            }
            Panel? found = FindSeparatedComponentPanel(child, depth + 1);
            if (found != null)
            {
                return found;
            }
        }
        return null;
    }
}
