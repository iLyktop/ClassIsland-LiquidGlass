using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Models.Components;
using ClassIsland.Core.Assists;
using ClassIsland.Core.Controls;
using ClassIsland.LiquidGlassPlugin.Engine;

namespace ClassIsland.LiquidGlassPlugin.Controls;

public static class ScheduleTextOutlineAssist
{
    private static readonly AttachedProperty<bool> IsManagedForegroundProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, bool>("IsManagedForeground", typeof(ScheduleTextOutlineAssist));

    private static readonly AttachedProperty<bool> IsManagedEffectProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, bool>("IsManagedEffect", typeof(ScheduleTextOutlineAssist));

    private sealed class AdaptiveTextHost
    {
        private readonly WeakReference<Control> _controlRef;
        private readonly bool _isComponentRoot;
        private readonly bool _isOverlayRoot;
        private bool _clockSubscribed;
        private bool _configSubscribed;
        private double _lastSampleTime = -10.0;
        private bool _currentIsDarkBackdrop = true;
        private bool _hasAppliedAdaptiveState;
        private bool _wasInEditMode;
        private bool _overridesApplied;
        private bool _isApplyingBrushes;
        private bool _reapplyQueued;
        private bool _overlayWasVisible;
        private bool _overlayContentHooked;
        private IBrush? _appliedPrimaryBrush;
        private Color? _appliedOutlineColor;

        public AdaptiveTextHost(Control control, bool isComponentRoot, bool isOverlayRoot = false)
        {
            _controlRef = new WeakReference<Control>(control);
            _isComponentRoot = isComponentRoot;
            _isOverlayRoot = isOverlayRoot;
            _overlayWasVisible = control.Opacity > 0.01;
            AttachSubscriptions();
            control.AttachedToVisualTree += OnAttached;
            control.DetachedFromVisualTree += OnDetached;
            control.PropertyChanged += OnControlPropertyChanged;
            if (_isOverlayRoot)
            {
                TryHookOverlayContentPresenter(control);
            }
        }

        private void TryHookOverlayContentPresenter(Control overlayRoot)
        {
            if (_overlayContentHooked)
            {
                return;
            }
            try
            {
                foreach (Visual descendant in overlayRoot.GetVisualDescendants())
                {
                    if (descendant is Avalonia.Controls.Presenters.ContentPresenter cp)
                    {
                        _overlayContentHooked = true;
                        cp.PropertyChanged += (_, args) =>
                        {
                            if (args.Property == Avalonia.Controls.Presenters.ContentPresenter.ContentProperty
                                || args.Property == Avalonia.Controls.Presenters.ContentPresenter.ContentTemplateProperty)
                            {
                                ApplyCurrentConfig(force: true);
                                Dispatcher.UIThread.Post(SyncNewlyLoadedDescendants, DispatcherPriority.Render);
                            }
                        };
                        break;
                    }
                }
            }
            catch
            {
            }
        }

        private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            AttachSubscriptions();
            if (_isOverlayRoot && _controlRef.TryGetTarget(out Control? target))
            {
                TryHookOverlayContentPresenter(target);
            }
            ApplyCurrentConfig(force: true);
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            DetachSubscriptions();
        }

        private void OnControlPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == MainWindowStylesAssist.MainWindowInEditModeProperty
                || e.Property == MainWindowStylesAssist.IsIslandSeperatedProperty)
            {
                ApplyCurrentConfig(force: true);
                return;
            }

            if (_isOverlayRoot && e.Property == Visual.OpacityProperty)
            {
                if (_controlRef.TryGetTarget(out Control? overlayTarget))
                {
                    TryHookOverlayContentPresenter(overlayTarget);
                    bool nowVisible = overlayTarget.Opacity > 0.01;
                    if (nowVisible && !_overlayWasVisible)
                    {
                        _overlayWasVisible = true;
                        ApplyCurrentConfig(force: true);
                        Dispatcher.UIThread.Post(SyncNewlyLoadedDescendants, DispatcherPriority.Render);
                    }
                    else if (!nowVisible)
                    {
                        _overlayWasVisible = false;
                    }
                }
                return;
            }

            // ComponentPresenter.UpdateTheme() calls ControlColorHelper.SetControlForegroundColor(..., enabled: false)
            // on Loaded and on every LastWidthCache size change, which wipes TextElement.Foreground and Resources.
            // Detect that external wipe immediately and re-apply our active adaptive/outline brushes.
            if (!_isApplyingBrushes
                && _overridesApplied
                && _appliedPrimaryBrush != null
                && (e.Property == TextElement.ForegroundProperty || e.Property == TemplatedControl.ForegroundProperty)
                && !_reapplyQueued)
            {
                if (_controlRef.TryGetTarget(out Control? target)
                    && !ReferenceEquals(TextElement.GetForeground(target), _appliedPrimaryBrush))
                {
                    _reapplyQueued = true;
                    Dispatcher.UIThread.Post(() =>
                    {
                        _reapplyQueued = false;
                        ApplyCurrentConfig(force: true);
                    }, DispatcherPriority.Render);
                }
            }
        }

        private void AttachSubscriptions()
        {
            if (!_configSubscribed)
            {
                _configSubscribed = true;
                LiquidGlassConfig.ConfigChanged += OnConfigChanged;
            }
            if (!_clockSubscribed)
            {
                _clockSubscribed = true;
                LiquidGlassClock.SubscribeAmbient(OnAmbientTick);
            }
        }

        private void DetachSubscriptions()
        {
            if (_configSubscribed)
            {
                _configSubscribed = false;
                LiquidGlassConfig.ConfigChanged -= OnConfigChanged;
            }
            if (_clockSubscribed)
            {
                _clockSubscribed = false;
                LiquidGlassClock.UnsubscribeAmbient(OnAmbientTick);
            }
        }

        private void OnConfigChanged()
        {
            Dispatcher.UIThread.Post(() => ApplyCurrentConfig(force: true), DispatcherPriority.Render);
        }

        public void OnEditModeChanged(bool inEditMode)
        {
            _wasInEditMode = inEditMode;
            if (!_controlRef.TryGetTarget(out Control? target))
            {
                return;
            }

            if (inEditMode)
            {
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                else
                {
                    target.Effect = null;
                }
            }
            else
            {
                ApplyCurrentConfig(force: true);
            }
        }

        public void SyncNewlyLoadedDescendants()
        {
            if (!_controlRef.TryGetTarget(out Control? target))
            {
                return;
            }

            if (EditModeHelper.IsInEditMode(target) || HasCustomForegroundColor(target, _isComponentRoot))
            {
                return;
            }

            if (_isComponentRoot && !MainWindowStylesAssist.GetIsIslandSeperated(target))
            {
                return;
            }

            if (_overridesApplied && _appliedPrimaryBrush != null)
            {
                if (NeedsReapply(target))
                {
                    ApplyCurrentConfig(force: true);
                }
                else
                {
                    SyncDescendantInlineForegrounds(target, _appliedPrimaryBrush);
                    SyncDescendantOutlineEffects(target, _appliedOutlineColor, _isComponentRoot, _isOverlayRoot);
                    InvalidateDescendantVisuals(target);
                }
            }
            else if (LiquidGlassConfig.TextColorMode != ScheduleTextColorMode.FollowTheme)
            {
                ApplyCurrentConfig(force: true);
            }
        }

        private bool NeedsReapply(Control target)
        {
            if (!_overridesApplied || _appliedPrimaryBrush == null)
            {
                return true;
            }

            if (!ReferenceEquals(TextElement.GetForeground(target), _appliedPrimaryBrush))
            {
                return true;
            }

            if (!target.Resources.TryGetValue("TextFillColorPrimaryBrush", out object? res)
                || !ReferenceEquals(res, _appliedPrimaryBrush))
            {
                return true;
            }

            return false;
        }

        private void OnAmbientTick(double now, double dt)
        {
            if (now - _lastSampleTime < 0.09)
            {
                return;
            }
            _lastSampleTime = now;

            if (!_controlRef.TryGetTarget(out Control? target) || !LiquidGlassClock.IsHostWindowActiveAndVisible(target))
            {
                return;
            }

            if (_isOverlayRoot && target.Opacity <= 0.01)
            {
                return;
            }

            bool inEditMode = EditModeHelper.IsInEditMode(target);
            if (inEditMode != _wasInEditMode)
            {
                _wasInEditMode = inEditMode;
                if (inEditMode)
                {
                    if (_overridesApplied)
                    {
                        ClearOverrides(target);
                    }
                    else
                    {
                        target.Effect = null;
                    }
                    return;
                }
                ApplyCurrentConfig(force: true);
            }

            // Never override text foreground/brushes/effects during Edit Mode so Edit Mode UI & live color editing work cleanly
            if (inEditMode)
            {
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                return;
            }

            // Yield to user's custom foreground color configured in MainWindowLine / Component settings
            if (HasCustomForegroundColor(target, _isComponentRoot))
            {
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                return;
            }

            if (_isComponentRoot && !MainWindowStylesAssist.GetIsIslandSeperated(target))
            {
                if (_hasAppliedAdaptiveState || _overridesApplied)
                {
                    _hasAppliedAdaptiveState = false;
                    ClearOverrides(target);
                }
                return;
            }

            if (LiquidGlassConfig.TextColorMode == ScheduleTextColorMode.BlackWithWhiteOutline)
            {
                if (NeedsReapply(target))
                {
                    ApplyClassicBlackWithWhiteOutline(target);
                }
                return;
            }

            bool isAdaptiveOutline = LiquidGlassConfig.TextColorMode == ScheduleTextColorMode.AdaptiveWithOutline;
            if (!isAdaptiveOutline && LiquidGlassConfig.TextColorMode != ScheduleTextColorMode.Adaptive)
            {
                return;
            }

            Rect bounds = target.Bounds;
            if (bounds.Width < 8.0 || bounds.Height < 8.0)
            {
                return;
            }

            try
            {
                PixelPoint tl = target.PointToScreen(new Point(0.0, 0.0));
                PixelPoint br = target.PointToScreen(new Point(bounds.Width, bounds.Height));
                bool sampled = DesktopBackdropCaptureService.Instance.TrySampleRegionLuminance(tl.X, tl.Y, br.X, br.Y, out float luminance);
                if (!sampled)
                {
                    // Fallback to latest measured desktop luminance so a newly added or edge island never stays stuck on white
                    luminance = DesktopBackdropCaptureService.Instance.LastMeasuredLuminance;
                    if (!NeedsReapply(target) && _hasAppliedAdaptiveState)
                    {
                        return;
                    }
                }

                bool isDark = _currentIsDarkBackdrop;
                if (!_hasAppliedAdaptiveState)
                {
                    isDark = luminance < 0.5f;
                }
                else if (_currentIsDarkBackdrop && luminance > 0.56f)
                {
                    isDark = false;
                }
                else if (!_currentIsDarkBackdrop && luminance < 0.44f)
                {
                    isDark = true;
                }

                if (!_isComponentRoot && !_isOverlayRoot && sampled)
                {
                    LastAdaptiveStateSummary = isAdaptiveOutline
                        ? (isDark
                            ? $"深色背景 → 白字包黑边 (亮度 {luminance:F2})"
                            : $"浅色背景 → 黑字包白边 (亮度 {luminance:F2})")
                        : (isDark
                            ? $"深色背景 → 亮白字 (亮度 {luminance:F2})"
                            : $"浅色背景 → 深黑字 (亮度 {luminance:F2})");
                }

                if (!_hasAppliedAdaptiveState || isDark != _currentIsDarkBackdrop || NeedsReapply(target))
                {
                    _currentIsDarkBackdrop = isDark;
                    _hasAppliedAdaptiveState = true;
                    if (isAdaptiveOutline)
                    {
                        ApplyAdaptiveWithOutlineStyle(target, isDark);
                    }
                    else
                    {
                        ApplyAdaptiveStyle(target, isDark);
                    }
                }
            }
            catch
            {
            }
        }

        public void ApplyCurrentConfig(bool force = false)
        {
            if (!_controlRef.TryGetTarget(out Control? target))
            {
                return;
            }

            bool inEditMode = EditModeHelper.IsInEditMode(target);
            _wasInEditMode = inEditMode;

            // In Edit Mode, yield all foreground & effect overrides back to ClassIsland
            if (inEditMode)
            {
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                else
                {
                    target.Effect = null;
                }
                return;
            }

            if (_isComponentRoot && !MainWindowStylesAssist.GetIsIslandSeperated(target))
            {
                _hasAppliedAdaptiveState = false;
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                return;
            }

            // Respect user's custom foreground color configured in MainWindowLine / Component settings
            if (HasCustomForegroundColor(target, _isComponentRoot))
            {
                _hasAppliedAdaptiveState = false;
                if (_overridesApplied)
                {
                    ClearOverrides(target);
                }
                return;
            }

            switch (LiquidGlassConfig.TextColorMode)
            {
                case ScheduleTextColorMode.Adaptive:
                case ScheduleTextColorMode.AdaptiveWithOutline:
                {
                    bool isAdaptiveOutline = LiquidGlassConfig.TextColorMode == ScheduleTextColorMode.AdaptiveWithOutline;
                    float lum = DesktopBackdropCaptureService.Instance.LastMeasuredLuminance;
                    if (target.Bounds.Width >= 8.0 && target.Bounds.Height >= 8.0)
                    {
                        try
                        {
                            PixelPoint tl = target.PointToScreen(new Point(0.0, 0.0));
                            PixelPoint br = target.PointToScreen(new Point(target.Bounds.Width, target.Bounds.Height));
                            if (DesktopBackdropCaptureService.Instance.TrySampleRegionLuminance(tl.X, tl.Y, br.X, br.Y, out float regionLum))
                            {
                                lum = regionLum;
                            }
                        }
                        catch
                        {
                        }
                    }

                    if (force || !_hasAppliedAdaptiveState)
                    {
                        _currentIsDarkBackdrop = lum < 0.5f;
                        _hasAppliedAdaptiveState = true;
                        if (!_isComponentRoot && !_isOverlayRoot)
                        {
                            LastAdaptiveStateSummary = isAdaptiveOutline
                                ? (_currentIsDarkBackdrop
                                    ? $"深色背景 → 白字包黑边 (亮度 {lum:F2})"
                                    : $"浅色背景 → 黑字包白边 (亮度 {lum:F2})")
                                : (_currentIsDarkBackdrop
                                    ? $"深色背景 → 亮白字 (亮度 {lum:F2})"
                                    : $"浅色背景 → 深黑字 (亮度 {lum:F2})");
                        }
                    }
                    if (isAdaptiveOutline)
                    {
                        ApplyAdaptiveWithOutlineStyle(target, _currentIsDarkBackdrop);
                    }
                    else
                    {
                        ApplyAdaptiveStyle(target, _currentIsDarkBackdrop);
                    }
                    break;
                }
                case ScheduleTextColorMode.BlackWithWhiteOutline:
                    _hasAppliedAdaptiveState = false;
                    if (!_isComponentRoot && !_isOverlayRoot)
                    {
                        LastAdaptiveStateSummary = "已锁定：高对比黑字白边";
                    }
                    ApplyClassicBlackWithWhiteOutline(target);
                    break;
                default:
                    _hasAppliedAdaptiveState = false;
                    if (!_isComponentRoot && !_isOverlayRoot)
                    {
                        LastAdaptiveStateSummary = "已交还：跟随系统主题";
                    }
                    if (_overridesApplied)
                    {
                        ClearOverrides(target);
                    }
                    break;
            }
        }

        private void ApplyAdaptiveStyle(Control target, bool isDarkBackdrop)
        {
            SolidColorBrush primary = isDarkBackdrop ? CrispWhiteBrush : CrispBlackBrush;
            SolidColorBrush secondary = isDarkBackdrop ? CrispWhiteSecondaryBrush : CrispBlackSecondaryBrush;
            SetBrushes(target, primary, secondary);
            _appliedPrimaryBrush = primary;
            _appliedOutlineColor = null;
            _overridesApplied = true;
            ClearDescendantManagedEffects(target);
            if (_isComponentRoot || _isOverlayRoot)
            {
                target.Effect = null;
            }
            else
            {
                target.Effect = isDarkBackdrop
                    ? new DropShadowEffect
                    {
                        Color = Color.FromArgb(205, 0, 0, 0),
                        OffsetX = 0.0,
                        OffsetY = 0.8,
                        BlurRadius = 2.6,
                        Opacity = 0.92
                    }
                    : new DropShadowEffect
                    {
                        Color = Color.FromArgb(215, 255, 255, 255),
                        OffsetX = 0.0,
                        OffsetY = 0.5,
                        BlurRadius = 2.2,
                        Opacity = 0.88
                    };
            }
            SyncDescendantInlineForegrounds(target, primary);
            InvalidateDescendantVisuals(target);
        }

        private void ApplyAdaptiveWithOutlineStyle(Control target, bool isDarkBackdrop)
        {
            SolidColorBrush primary = isDarkBackdrop ? CrispWhiteBrush : CrispBlackBrush;
            Color outlineColor = isDarkBackdrop ? Colors.Black : Colors.White;
            ApplyCrispOutlineStyle(target, primary, outlineColor);
        }

        private void ApplyClassicBlackWithWhiteOutline(Control target)
        {
            ApplyCrispOutlineStyle(target, CrispBlackBrush, Colors.White);
        }

        private void ApplyCrispOutlineStyle(Control target, SolidColorBrush primary, Color outlineColor)
        {
            SetBrushes(target, primary, primary);
            _appliedPrimaryBrush = primary;
            _appliedOutlineColor = outlineColor;
            _overridesApplied = true;
            bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(target);
            if (_isComponentRoot || _isOverlayRoot || isSeparated)
            {
                target.Effect = null;
            }
            else
            {
                SetOutlineEffectIfNeeded(target, outlineColor, 2.0);
            }
            SyncDescendantInlineForegrounds(target, primary);
            SyncDescendantOutlineEffects(target, outlineColor, _isComponentRoot, _isOverlayRoot);
            InvalidateDescendantVisuals(target);
        }

        private void SetBrushes(Control target, IBrush primary, IBrush secondary)
        {
            _isApplyingBrushes = true;
            try
            {
                if (target is TemplatedControl templated)
                {
                    templated.SetValue(TemplatedControl.ForegroundProperty, primary);
                }
                TextElement.SetForeground(target, primary);
                foreach (string key in PrimaryBrushKeys)
                {
                    target.Resources[key] = primary;
                }
                foreach (string key in SecondaryBrushKeys)
                {
                    target.Resources[key] = secondary;
                }
            }
            finally
            {
                _isApplyingBrushes = false;
            }
        }

        private void ClearOverrides(Control target)
        {
            _isApplyingBrushes = true;
            try
            {
                _overridesApplied = false;
                _appliedPrimaryBrush = null;
                _appliedOutlineColor = null;
                if (target is TemplatedControl templated)
                {
                    templated.ClearValue(TemplatedControl.ForegroundProperty);
                }
                target.ClearValue(TextElement.ForegroundProperty);
                foreach (string key in PrimaryBrushKeys)
                {
                    target.Resources.Remove(key);
                }
                foreach (string key in SecondaryBrushKeys)
                {
                    target.Resources.Remove(key);
                }
                target.Effect = null;
                ClearDescendantManagedInlineForegrounds(target);
                ClearDescendantManagedEffects(target);
            }
            finally
            {
                _isApplyingBrushes = false;
            }
            InvalidateDescendantVisuals(target);
        }

        private static void SyncDescendantInlineForegrounds(Control target, IBrush primary)
        {
            try
            {
                bool targetIsMergedRoot = target is not ComponentPresenter;
                bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(target);
                foreach (Visual descendant in target.GetVisualDescendants())
                {
                    if (descendant is not TextBlock tb || tb.Inlines == null || tb.Inlines.Count == 0)
                    {
                        continue;
                    }

                    // If we are the outer GridContentRoot in separated-island mode, let each ComponentPresenter manage its own Run foregrounds
                    if (targetIsMergedRoot && isSeparated && HasAncestorComponentPresenter(tb, target))
                    {
                        continue;
                    }

                    // Skip TextBlocks inside a component that explicitly configured a custom foreground color
                    if (HasCustomForegroundAncestor(tb, target))
                    {
                        continue;
                    }

                    if (!tb.IsSet(TextBlock.ForegroundProperty) || tb.GetValue(IsManagedForegroundProperty))
                    {
                        tb.SetValue(IsManagedForegroundProperty, true);
                        tb.SetValue(TextBlock.ForegroundProperty, primary);
                    }

                    foreach (Inline inline in tb.Inlines)
                    {
                        if (!inline.IsSet(TextElement.ForegroundProperty) || inline.GetValue(IsManagedForegroundProperty))
                        {
                            inline.SetValue(IsManagedForegroundProperty, true);
                            inline.SetValue(TextElement.ForegroundProperty, primary);
                        }
                    }

                    tb.InvalidateMeasure();
                    tb.InvalidateVisual();
                }
            }
            catch
            {
            }
        }

        private static void ClearDescendantManagedInlineForegrounds(Control target)
        {
            try
            {
                foreach (Visual descendant in target.GetVisualDescendants())
                {
                    if (descendant is not TextBlock tb)
                    {
                        continue;
                    }

                    bool changed = false;
                    if (tb.GetValue(IsManagedForegroundProperty))
                    {
                        tb.ClearValue(TextBlock.ForegroundProperty);
                        tb.ClearValue(IsManagedForegroundProperty);
                        changed = true;
                    }

                    if (tb.Inlines != null && tb.Inlines.Count > 0)
                    {
                        foreach (Inline inline in tb.Inlines)
                        {
                            if (inline.GetValue(IsManagedForegroundProperty))
                            {
                                inline.ClearValue(TextElement.ForegroundProperty);
                                inline.ClearValue(IsManagedForegroundProperty);
                                changed = true;
                            }
                        }
                    }

                    if (changed)
                    {
                        tb.InvalidateMeasure();
                        tb.InvalidateVisual();
                    }
                }
            }
            catch
            {
            }
        }

        private static bool HasAncestorComponentPresenter(Visual leaf, Visual stopAt)
        {
            Visual? cur = leaf.GetVisualParent();
            while (cur != null && !ReferenceEquals(cur, stopAt))
            {
                if (cur is ComponentPresenter { IsRootComponent: true })
                {
                    return true;
                }
                cur = cur.GetVisualParent();
            }
            return false;
        }

        private static void SetOutlineEffectIfNeeded(Visual visual, Color outlineColor, double blurRadius)
        {
            if (visual.Effect is DropShadowEffect existing
                && existing.Color == outlineColor
                && Math.Abs(existing.BlurRadius - blurRadius) < 0.01
                && existing.OffsetX == 0.0
                && existing.OffsetY == 0.0
                && existing.Opacity >= 0.99)
            {
                return;
            }

            visual.Effect = new DropShadowEffect
            {
                Color = outlineColor,
                OffsetX = 0.0,
                OffsetY = 0.0,
                BlurRadius = blurRadius,
                Opacity = 1.0
            };
        }

        private static void SyncDescendantOutlineEffects(Control target, Color? outlineColor, bool isComponentRoot, bool isOverlayRoot)
        {
            if (!outlineColor.HasValue)
            {
                ClearDescendantManagedEffects(target);
                return;
            }

            try
            {
                Color color = outlineColor.Value;
                bool targetIsMergedRoot = target is not ComponentPresenter;
                bool isSeparated = MainWindowStylesAssist.GetIsIslandSeperated(target);
                bool appliedContentPresenterPass = false;

                foreach (Visual descendant in target.GetVisualDescendants())
                {
                    if (targetIsMergedRoot && isSeparated && HasAncestorComponentPresenter(descendant, target))
                    {
                        continue;
                    }

                    if (HasCustomForegroundAncestor(descendant, target))
                    {
                        continue;
                    }

                    if (descendant is TextBlock tb)
                    {
                        if (tb.Effect == null || tb.GetValue(IsManagedEffectProperty))
                        {
                            tb.SetValue(IsManagedEffectProperty, true);
                            SetOutlineEffectIfNeeded(tb, color, 1.6);
                        }
                        continue;
                    }

                    if (descendant is ClassIsland.Core.Abstractions.Controls.ComponentBase cb)
                    {
                        if (cb.Effect == null || cb.GetValue(IsManagedEffectProperty))
                        {
                            cb.SetValue(IsManagedEffectProperty, true);
                            SetOutlineEffectIfNeeded(cb, color, 1.8);
                        }
                        continue;
                    }

                    if ((isComponentRoot || isOverlayRoot)
                        && !appliedContentPresenterPass
                        && descendant is Avalonia.Controls.Presenters.ContentPresenter cp)
                    {
                        appliedContentPresenterPass = true;
                        if (cp.Effect == null || cp.GetValue(IsManagedEffectProperty))
                        {
                            cp.SetValue(IsManagedEffectProperty, true);
                            SetOutlineEffectIfNeeded(cp, color, 2.0);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ClearDescendantManagedEffects(Control target)
        {
            try
            {
                foreach (Visual descendant in target.GetVisualDescendants())
                {
                    if (descendant is StyledElement se && se.GetValue(IsManagedEffectProperty))
                    {
                        descendant.ClearValue(Visual.EffectProperty);
                        se.ClearValue(IsManagedEffectProperty);
                    }
                }
            }
            catch
            {
            }
        }

        private static bool HasCustomForegroundAncestor(Visual leaf, Visual stopAt)
        {
            Visual? cur = leaf;
            while (cur != null && !ReferenceEquals(cur, stopAt))
            {
                if (cur is ComponentPresenter presenter && presenter.Settings?.IsCustomForegroundColorEnabled == true)
                {
                    return true;
                }
                cur = cur.GetVisualParent();
            }
            return false;
        }

        private static PropertyInfo? _cachedMainWindowLineSettingsProp;
        private static bool _mainWindowLineSettingsPropResolved;

        private static bool HasCustomForegroundColor(Control target, bool isComponentRoot)
        {
            try
            {
                if (isComponentRoot && target is ComponentPresenter presenter)
                {
                    if (presenter.Settings?.IsCustomForegroundColorEnabled == true)
                    {
                        return true;
                    }
                }

                // Check ancestor MainWindowLine.Settings.IsCustomForegroundColorEnabled
                Visual? current = target;
                while (current != null)
                {
                    if (current.GetType().Name == "MainWindowLine")
                    {
                        if (!_mainWindowLineSettingsPropResolved)
                        {
                            _cachedMainWindowLineSettingsProp = current.GetType().GetProperty("Settings", BindingFlags.Public | BindingFlags.Instance);
                            _mainWindowLineSettingsPropResolved = true;
                        }
                        if (_cachedMainWindowLineSettingsProp?.GetValue(current) is IMainWindowCustomizableNodeSettings lineSettings
                            && lineSettings.IsCustomForegroundColorEnabled)
                        {
                            return true;
                        }
                        break;
                    }
                    current = current.GetVisualParent();
                }
            }
            catch
            {
            }
            return false;
        }

        private static void InvalidateDescendantVisuals(Control target)
        {
            try
            {
                foreach (Visual descendant in target.GetVisualDescendants())
                {
                    if (descendant is TextBlock tb)
                    {
                        if (tb.Inlines != null && tb.Inlines.Count > 0)
                        {
                            tb.InvalidateMeasure();
                        }
                        tb.InvalidateVisual();
                    }
                    else if (descendant is Control ctrl && ctrl.GetType().Name.EndsWith("Icon", StringComparison.Ordinal))
                    {
                        ctrl.InvalidateVisual();
                    }
                }
            }
            catch
            {
            }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (!target.IsAttachedToVisualTree())
                    {
                        return;
                    }
                    foreach (Visual descendant in target.GetVisualDescendants())
                    {
                        if (descendant is TextBlock tb && tb.Inlines != null && tb.Inlines.Count > 0)
                        {
                            tb.InvalidateMeasure();
                            tb.InvalidateVisual();
                        }
                        else if (descendant is Control ctrl && ctrl.GetType().Name.EndsWith("Icon", StringComparison.Ordinal))
                        {
                            ctrl.InvalidateVisual();
                        }
                    }
                }
                catch
                {
                }
            }, DispatcherPriority.Render);
        }
    }

    private static readonly string[] PrimaryBrushKeys =
    {
        "TextFillColorPrimaryBrush",
        "MaterialDesignBody",
        "SystemControlForegroundBaseHighBrush",
        "TextControlForeground"
    };

    private static readonly string[] SecondaryBrushKeys =
    {
        "TextFillColorInformativeSecondaryBrush",
        "TextFillColorSecondaryBrush",
        "TextFillColorTertiaryBrush",
        "TextFillColorDisabledBrush",
        "SystemControlForegroundBaseMediumHighBrush",
        "SystemControlForegroundBaseMediumBrush"
    };

    private static readonly SolidColorBrush CrispBlackBrush = new SolidColorBrush(Color.FromRgb(10, 13, 18), 1.0);
    private static readonly SolidColorBrush CrispBlackSecondaryBrush = new SolidColorBrush(Color.FromArgb(236, 16, 20, 28), 1.0);
    private static readonly SolidColorBrush CrispWhiteBrush = new SolidColorBrush(Color.FromRgb(252, 253, 255), 1.0);
    private static readonly SolidColorBrush CrispWhiteSecondaryBrush = new SolidColorBrush(Color.FromArgb(242, 240, 245, 255), 1.0);

    private static readonly ConditionalWeakTable<Control, AdaptiveTextHost> Hosts = new ConditionalWeakTable<Control, AdaptiveTextHost>();
    private static readonly List<WeakReference<AdaptiveTextHost>> ActiveHosts = new List<WeakReference<AdaptiveTextHost>>();

    public static string LastAdaptiveStateSummary { get; private set; } = "自适应测光等待中";

    public static void AttachToContentRoot(Control contentRoot, bool isComponentRoot = false, bool isOverlayRoot = false)
    {
        AdaptiveTextHost host = Hosts.GetValue(contentRoot, c =>
        {
            AdaptiveTextHost created = new AdaptiveTextHost(c, isComponentRoot, isOverlayRoot);
            lock (ActiveHosts)
            {
                ActiveHosts.Add(new WeakReference<AdaptiveTextHost>(created));
            }
            return created;
        });
        host.ApplyCurrentConfig(force: true);
    }

    public static void RefreshHostForDescendant(Control control)
    {
        try
        {
            Visual? cur = control;
            while (cur != null)
            {
                if (cur is Control c && Hosts.TryGetValue(c, out AdaptiveTextHost? host))
                {
                    host.SyncNewlyLoadedDescendants();
                }
                cur = cur.GetVisualParent();
            }
        }
        catch
        {
        }
    }

    internal static void NotifyEditModeChanged(bool inEditMode)
    {
        List<AdaptiveTextHost> live = new List<AdaptiveTextHost>();
        lock (ActiveHosts)
        {
            for (int i = ActiveHosts.Count - 1; i >= 0; i--)
            {
                if (ActiveHosts[i].TryGetTarget(out AdaptiveTextHost? host))
                {
                    live.Add(host);
                }
                else
                {
                    ActiveHosts.RemoveAt(i);
                }
            }
        }

        foreach (AdaptiveTextHost host in live)
        {
            try
            {
                host.OnEditModeChanged(inEditMode);
            }
            catch
            {
            }
        }
    }
}
