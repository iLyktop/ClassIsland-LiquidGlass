using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Assists;
using ClassIsland.Core.Controls;
using ClassIsland.LiquidGlassPlugin.Engine;
using System.Collections.Generic;

namespace ClassIsland.LiquidGlassPlugin.Controls;

/// <summary>
/// Renders crisp, zero-blur text outlines directly behind TextBlocks
/// (modeled after LiquidGlassMonitor's Direct2D DrawOutlinedText technique),
/// with dirty-signature gating and zero DispatcherPriority.Render loops so
/// idle CPU/GPU cost is virtually zero and ProgressBar/layout animations
/// never cause lag or stalls.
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

    // Crisp, airy 4-direction outline for completed/faded lessons (50% fewer draw calls & never muddy)
    private static readonly Point[] FadedOutlineOffsets =
    {
        new Point(-0.70, 0.0),
        new Point(0.70, 0.0),
        new Point(0.0, -0.70),
        new Point(0.0, 0.70)
    };

    // Ultra-light 1-tap micro shadow for Adaptive (no-outline) mode
    private static readonly Point[] SoftShadowOffsets =
    {
        new Point(0.0, 0.85)
    };

    private const double MinDirtyCheckIntervalSeconds = 0.08;

    private readonly WeakReference<Control> _hostRef;
    private readonly bool _isComponentRoot;
    private bool _enabled;
    private bool _isOutlineMode = true;
    private bool _isDarkBackdrop = true;
    private Color _outlineColor = Colors.Black;
    private bool _checkQueued;
    private bool _layoutHooked;
    private bool _hasRenderedOnce;
    private long _lastContentSignature;
    private double _lastDirtyCheckTime = -10.0;
    private bool _inEditModeCached;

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
        ClipToBounds = true;
        ZIndex = -50;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
    }

    /// <summary>
    /// Never contribute to parent Grid/Panel measurement so inserting this layer cannot perturb layout.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize) => default;

    public void AttachLayoutHook(Control hostControl)
    {
        if (_layoutHooked || !_enabled)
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
        if (!_enabled || _checkQueued)
        {
            return;
        }

        double now = LiquidGlassClock.ElapsedSeconds;
        if (now - _lastDirtyCheckTime < MinDirtyCheckIntervalSeconds)
        {
            return;
        }

        QueueDirtyCheck();
    }

    private void QueueDirtyCheck()
    {
        if (!_enabled || _checkQueued)
        {
            return;
        }
        _checkQueued = true;
        // Post at Background priority (NEVER Render) so layout animations can never starve the UI thread.
        Dispatcher.UIThread.Post(RunDirtyCheck, DispatcherPriority.Background);
    }

    private void RunDirtyCheck()
    {
        _checkQueued = false;
        if (!_enabled || !this.IsAttachedToVisualTree() || !_hostRef.TryGetTarget(out Control? host))
        {
            return;
        }

        double now = LiquidGlassClock.ElapsedSeconds;
        if (now - _lastDirtyCheckTime < MinDirtyCheckIntervalSeconds * 0.75)
        {
            return;
        }
        _lastDirtyCheckTime = now;

        bool inEditMode = EditModeHelper.IsInEditMode(host);
        if (inEditMode != _inEditModeCached)
        {
            _inEditModeCached = inEditMode;
            _hasRenderedOnce = false;
            InvalidateVisual();
            return;
        }
        if (inEditMode)
        {
            return;
        }

        long sig = ComputeContentSignature(host);
        if (!_hasRenderedOnce || sig != _lastContentSignature)
        {
            _lastContentSignature = sig;
            _hasRenderedOnce = false;
            InvalidateVisual();
        }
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

        if (_enabled)
        {
            if (this.IsAttachedToVisualTree() && _hostRef.TryGetTarget(out Control? host))
            {
                AttachLayoutHook(host);
            }
        }
        else
        {
            DetachLayoutHook();
        }

        if (changed)
        {
            _hasRenderedOnce = false;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Cheaply checks whether visible text/positions/opacity changed before invalidating visual.
    /// Avoids redundant full-layer GPU redraws when desktop and text are static.
    /// </summary>
    public void NotifyMaybeDirty()
    {
        if (!_enabled || !this.IsAttachedToVisualTree())
        {
            return;
        }
        QueueDirtyCheck();
    }

    public void RequestRedraw()
    {
        if (_enabled)
        {
            _hasRenderedOnce = false;
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_enabled && _hostRef.TryGetTarget(out Control? host))
        {
            AttachLayoutHook(host);
            _hasRenderedOnce = false;
            InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _checkQueued = false;
        DetachLayoutHook();
    }

    private long ComputeContentSignature(Control host)
    {
        if (!host.IsVisible || host.Opacity <= 0.02)
        {
            return 0L;
        }

        bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(host);
        bool skipSubComponentPresenters = !_isComponentRoot && isSeparated;

        long hash = 17L;
        hash = hash * 31L + (_isOutlineMode ? 1L : 0L);
        hash = hash * 31L + (_isDarkBackdrop ? 1L : 0L);
        hash = hash * 31L + _outlineColor.ToUInt32();
        hash = hash * 31L + (int)Math.Round(host.Bounds.Width * 2.0);
        hash = hash * 31L + (int)Math.Round(host.Bounds.Height * 2.0);
        hash = hash * 31L + (int)Math.Round(host.Opacity * 32.0);

        HashSubtree(host, host, skipSubComponentPresenters, 1.0, inFadedLesson: false, accX: 0.0, accY: 0.0, ref hash);
        return hash;
    }

    private void HashSubtree(
        Visual root,
        Visual current,
        bool skipSubComponentPresenters,
        double parentOpacity,
        bool inFadedLesson,
        double accX,
        double accY,
        ref long hash)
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

        if (!ReferenceEquals(current, root))
        {
            Rect b = current.Bounds;
            accX += b.X;
            accY += b.Y;
        }

        if (current is TextBlock tb)
        {
            if (!HasRenderableText(tb))
            {
                return;
            }

            Rect b = tb.Bounds;
            if (b.Width < 0.5 || b.Height < 0.5)
            {
                return;
            }

            unchecked
            {
                hash = hash * 31L + (int)Math.Round(accX * 2.0);
                hash = hash * 31L + (int)Math.Round(accY * 2.0);
                hash = hash * 31L + (int)Math.Round(b.Width * 2.0);
                hash = hash * 31L + (int)Math.Round(b.Height * 2.0);
                hash = hash * 31L + (int)Math.Round(effectiveOpacity * 32.0);
                hash = hash * 31L + (inFadedLesson ? 1L : 0L);

                string? text = tb.Text;
                if (text != null)
                {
                    hash = hash * 31L + text.Length;
                    hash = hash * 31L + text.GetHashCode(StringComparison.Ordinal);
                }
                else if (tb.Inlines != null)
                {
                    hash = hash * 31L + tb.Inlines.Count;
                    for (int i = 0; i < tb.Inlines.Count; i++)
                    {
                        if (tb.Inlines[i] is Avalonia.Controls.Documents.Run r && r.Text != null)
                        {
                            hash = hash * 31L + r.Text.GetHashCode(StringComparison.Ordinal);
                        }
                    }
                }
            }
            return;
        }

        foreach (Visual child in current.GetVisualChildren())
        {
            HashSubtree(root, child, skipSubComponentPresenters, effectiveOpacity, inFadedLesson, accX, accY, ref hash);
        }
    }

    private static bool HasRenderableText(TextBlock tb)
    {
        if (!string.IsNullOrWhiteSpace(tb.Text))
        {
            return true;
        }
        return tb.Inlines != null && tb.Inlines.Count > 0;
    }

    public override void Render(DrawingContext context)
    {
        if (!_enabled || !_hostRef.TryGetTarget(out Control? host))
        {
            return;
        }

        bool inEditMode = EditModeHelper.IsInEditMode(host);
        _inEditModeCached = inEditMode;
        if (inEditMode)
        {
            return;
        }

        bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(host);
        bool skipSubComponentPresenters = !_isComponentRoot && isSeparated;

        double hostOpacity = host.Opacity;
        if (hostOpacity <= 0.02 || !host.IsVisible)
        {
            _lastContentSignature = 0L;
            _hasRenderedOnce = true;
            return;
        }

        double layoutScale = LayoutHelper.GetLayoutScale(host);
        long sig = 17L;
        sig = sig * 31L + (_isOutlineMode ? 1L : 0L);
        sig = sig * 31L + (_isDarkBackdrop ? 1L : 0L);
        sig = sig * 31L + _outlineColor.ToUInt32();
        sig = sig * 31L + (int)Math.Round(host.Bounds.Width * 2.0);
        sig = sig * 31L + (int)Math.Round(host.Bounds.Height * 2.0);
        sig = sig * 31L + (int)Math.Round(host.Opacity * 32.0);

        try
        {
            RenderSubtree(context, host, host, skipSubComponentPresenters, 1.0, inFadedLesson: false, layoutScale, accX: 0.0, accY: 0.0, ref sig);
            _lastContentSignature = sig;
            _hasRenderedOnce = true;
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
        bool inFadedLesson,
        double layoutScale,
        double accX,
        double accY,
        ref long sig)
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

        if (!ReferenceEquals(current, root))
        {
            Rect b = current.Bounds;
            accX += b.X;
            accY += b.Y;
        }

        if (current is TextBlock tb)
        {
            if (!HasRenderableText(tb))
            {
                return;
            }

            Rect tbBounds = tb.Bounds;
            if (tbBounds.Width < 0.5 || tbBounds.Height < 0.5)
            {
                return;
            }

            unchecked
            {
                sig = sig * 31L + (int)Math.Round(accX * 2.0);
                sig = sig * 31L + (int)Math.Round(accY * 2.0);
                sig = sig * 31L + (int)Math.Round(tbBounds.Width * 2.0);
                sig = sig * 31L + (int)Math.Round(tbBounds.Height * 2.0);
                sig = sig * 31L + (int)Math.Round(effectiveOpacity * 32.0);
                sig = sig * 31L + (inFadedLesson ? 1L : 0L);

                string? text = tb.Text;
                if (text != null)
                {
                    sig = sig * 31L + text.Length;
                    sig = sig * 31L + text.GetHashCode(StringComparison.Ordinal);
                }
                else if (tb.Inlines != null)
                {
                    sig = sig * 31L + tb.Inlines.Count;
                    for (int i = 0; i < tb.Inlines.Count; i++)
                    {
                        if (tb.Inlines[i] is Avalonia.Controls.Documents.Run r && r.Text != null)
                        {
                            sig = sig * 31L + r.Text.GetHashCode(StringComparison.Ordinal);
                        }
                    }
                }
            }

            try
            {
                DrawTextBlockOutline(context, tb, tbBounds, effectiveOpacity, inFadedLesson, layoutScale);
            }
            catch
            {
            }
            return;
        }

        foreach (Visual child in current.GetVisualChildren())
        {
            RenderSubtree(context, root, child, skipSubComponentPresenters, effectiveOpacity, inFadedLesson, layoutScale, accX, accY, ref sig);
        }
    }

    private void DrawTextBlockOutline(
        DrawingContext context,
        TextBlock tb,
        Rect bounds,
        double effectiveOpacity,
        bool inFadedLesson,
        double layoutScale)
    {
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
            padding = LayoutHelper.RoundLayoutThickness(padding, layoutScale, layoutScale);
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
                // Completed lessons: lighter, tighter 4-direction halo scaled by effective opacity
                offsets = FadedOutlineOffsets;
                double baseAlpha = _isDarkBackdrop ? 0.52 : 0.60;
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

        Matrix m = toLayer.Value;
        bool isPureTranslation = Math.Abs(m.M11 - 1.0) < 0.0001
            && Math.Abs(m.M22 - 1.0) < 0.0001
            && Math.Abs(m.M12) < 0.0001
            && Math.Abs(m.M21) < 0.0001;

        if (isPureTranslation)
        {
            // Fold outer transform into run translation to halve PushTransform scene-graph nodes
            DrawTextLayoutOutlined(context, layout, brush, offsets, originX + m.M31, top + m.M32);
        }
        else
        {
            using (context.PushTransform(m))
            {
                DrawTextLayoutOutlined(context, layout, brush, offsets, originX, top);
            }
        }
    }

    private static void DrawTextLayoutOutlined(
        DrawingContext context,
        TextLayout layout,
        ImmutableSolidColorBrush brush,
        Point[] offsets,
        double baseOriginX,
        double baseTop)
    {
        double currentY = baseTop;
        IReadOnlyList<TextLine> lines = layout.TextLines;
        for (int li = 0; li < lines.Count; li++)
        {
            TextLine line = lines[li];
            double currentX = baseOriginX + line.Start;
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
