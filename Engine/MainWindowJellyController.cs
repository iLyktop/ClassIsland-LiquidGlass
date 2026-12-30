using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using ClassIsland.LiquidGlassPlugin.Controls;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public sealed class MainWindowJellyController : IDisposable
{
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private readonly Control _hostControl;
    private readonly Func<Control?> _hitTargetProvider;
    private readonly Func<Visual?> _transformTargetProvider;
    private readonly Func<bool> _isSuppressedProvider;
    private readonly Action<bool>? _onJellyInteractionChanged;

    private readonly SoftBodyJellyPhysics _physics = new SoftBodyJellyPhysics();
    private readonly List<LiquidGlassBorder> _glassCache = new List<LiquidGlassBorder>();
    private WeakReference<Control>? _cachedHitTarget;
    private WeakReference<Visual>? _cachedTransformTarget;
    private WeakReference<TopLevel>? _cachedTopLevel;

    private bool _attached;
    private bool _wasLeftDown;
    private bool _wasHovered;
    private bool _jellyVisualLock;
    private bool _wasSuppressed;
    private bool _hasLastFeedPos;
    private double _lastFeedLocalX;
    private double _lastFeedLocalY;
    private double _postReleaseKeepVisibleUntil;
    private Point _grabStartScreenDip;
    private double _grabAnchorX;
    private double _grabAnchorY;
    private double _grabAnchorW;
    private double _grabAnchorH;
    private double _grabLayoutScale = 1.0;
    private double _lastTickTime;

    private const int VK_LBUTTON = 1;

    public MainWindowJellyController(
        Control hostControl,
        Func<Control?> hitTargetProvider,
        Func<Visual?> transformTargetProvider,
        Func<bool> isSuppressedProvider,
        Action<bool>? onJellyInteractionChanged = null)
    {
        _hostControl = hostControl;
        _hitTargetProvider = hitTargetProvider;
        _transformTargetProvider = transformTargetProvider;
        _isSuppressedProvider = isSuppressedProvider;
        _onJellyInteractionChanged = onJellyInteractionChanged;
    }

    private Control? ResolveHitTarget()
    {
        if (_cachedHitTarget != null && _cachedHitTarget.TryGetTarget(out Control? cached) && cached.IsAttachedToVisualTree())
        {
            return cached;
        }
        Control? resolved = _hitTargetProvider();
        _cachedHitTarget = resolved != null ? new WeakReference<Control>(resolved) : null;
        return resolved;
    }

    private Visual? ResolveTransformTarget()
    {
        if (_cachedTransformTarget != null && _cachedTransformTarget.TryGetTarget(out Visual? cached) && cached.IsAttachedToVisualTree())
        {
            return cached;
        }
        Visual? resolved = _transformTargetProvider();
        _cachedTransformTarget = resolved != null ? new WeakReference<Visual>(resolved) : null;
        return resolved;
    }

    public void Attach()
    {
        if (!_attached && OperatingSystem.IsWindows())
        {
            _attached = true;
            _lastTickTime = LiquidGlassClock.ElapsedSeconds;
            LiquidGlassClock.SubscribeAmbient(OnTick);
        }
    }

    public void Detach()
    {
        if (_attached)
        {
            _attached = false;
            LiquidGlassClock.UnsubscribeAmbient(OnTick);
            LiquidGlassClock.UnsubscribeFast(OnTick);
            _physics.Reset(ResolveTransformTarget());
            _glassCache.Clear();
            _cachedHitTarget = null;
            _cachedTransformTarget = null;
            _cachedTopLevel = null;
            _hasLastFeedPos = false;
            SetJellyVisualLock(active: false);
        }
    }

    public void ForceSuppressForEditMode()
    {
        _wasSuppressed = true;
        _wasHovered = false;
        _wasLeftDown = false;
        _hasLastFeedPos = false;
        _physics.Reset(ResolveTransformTarget());
        _glassCache.Clear();
        _cachedHitTarget = null;
        _cachedTransformTarget = null;
        _cachedTopLevel = null;
        LiquidGlassClock.UnsubscribeFast(OnTick);
        SetJellyVisualLock(active: false);
    }

    public void Dispose()
    {
        Detach();
    }

    private void OnTick(double now, double dt)
    {
        if (!_attached)
        {
            return;
        }

        double elapsed = now - _lastTickTime;
        double minInterval = (_wasHovered || _physics.IsDragging || _physics.IsActive) ? 0.003 : 0.04;
        if (elapsed < minInterval)
        {
            return;
        }
        _lastTickTime = now;

        if (!LiquidGlassConfig.EnableMainWindowJelly
            || !LiquidGlassClock.IsHostWindowActiveAndVisible(_hostControl)
            || EditModeHelper.IsInEditMode(_hostControl)
            || _isSuppressedProvider())
        {
            if (!_wasSuppressed || _physics.IsDragging || _physics.IsActive || _jellyVisualLock)
            {
                ForceSuppressForEditMode();
            }
            return;
        }

        _wasSuppressed = false;
        Control? hitTarget = ResolveHitTarget();
        Visual? transformTarget = ResolveTransformTarget();
        if (hitTarget == null || transformTarget == null || !hitTarget.IsAttachedToVisualTree())
        {
            return;
        }

        Rect bounds = hitTarget.Bounds;
        if (bounds.Width < 10.0 || bounds.Height < 10.0 || !GetCursorPos(out POINT lpPoint))
        {
            return;
        }

        TopLevel? topLevel = null;
        if (_cachedTopLevel != null && _cachedTopLevel.TryGetTarget(out TopLevel? cachedTop) && cachedTop.IsVisible)
        {
            topLevel = cachedTop;
        }
        else
        {
            topLevel = TopLevel.GetTopLevel(hitTarget);
            _cachedTopLevel = topLevel != null ? new WeakReference<TopLevel>(topLevel) : null;
        }
        double renderScaling = topLevel?.RenderScaling ?? 1.0;
        if (renderScaling <= 0.1)
        {
            renderScaling = 1.0;
        }

        double anchorX;
        double anchorY;
        double anchorW;
        double anchorH;
        double layoutScale;

        if (_physics.IsDragging)
        {
            anchorX = _grabAnchorX;
            anchorY = _grabAnchorY;
            anchorW = _grabAnchorW;
            anchorH = _grabAnchorH;
            layoutScale = _grabLayoutScale;
        }
        else
        {
            PixelPoint tl = hitTarget.PointToScreen(new Point(0.0, 0.0));
            PixelPoint br = hitTarget.PointToScreen(new Point(bounds.Width, bounds.Height));
            anchorW = Math.Max(10.0, (br.X - tl.X) / renderScaling);
            anchorH = Math.Max(10.0, (br.Y - tl.Y) / renderScaling);
            layoutScale = Math.Clamp(anchorW / Math.Max(bounds.Width, 1.0), 0.5, 4.0);
            anchorX = tl.X / renderScaling - _physics.OffsetX * layoutScale;
            anchorY = tl.Y / renderScaling - _physics.OffsetY * layoutScale;
        }

        double cursorX = lpPoint.X / renderScaling;
        double cursorY = lpPoint.Y / renderScaling;
        double localX = (cursorX - anchorX) / layoutScale;
        double localY = (cursorY - anchorY) / layoutScale;

        bool isHovered = cursorX >= anchorX - 6.0 && cursorX <= anchorX + anchorW + 6.0
            && cursorY >= anchorY - 6.0 && cursorY <= anchorY + anchorH + 6.0;
        bool isLeftDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        bool justPressed = isLeftDown && !_wasLeftDown;
        bool justReleased = !isLeftDown && _wasLeftDown;
        _wasLeftDown = isLeftDown;

        if (isHovered != _wasHovered)
        {
            _wasHovered = isHovered;
            _physics.SetHovered(isHovered);
            if (isHovered)
            {
                _hasLastFeedPos = true;
                _lastFeedLocalX = localX;
                _lastFeedLocalY = localY;
                FeedGlassEnter(hitTarget, localX, localY);
                LiquidGlassClock.SubscribeFast(OnTick);
            }
            else if (!_physics.IsDragging)
            {
                _hasLastFeedPos = false;
                FeedGlassExit();
            }
        }
        else if (isHovered || _physics.IsDragging)
        {
            // Only wake the glass fast shader loop when the cursor actually moved
            if (!_hasLastFeedPos || Math.Abs(localX - _lastFeedLocalX) > 0.4 || Math.Abs(localY - _lastFeedLocalY) > 0.4)
            {
                _hasLastFeedPos = true;
                _lastFeedLocalX = localX;
                _lastFeedLocalY = localY;
                FeedGlassMove(hitTarget, localX, localY);
            }
        }

        if (justPressed && isHovered)
        {
            _grabAnchorX = anchorX;
            _grabAnchorY = anchorY;
            _grabAnchorW = anchorW;
            _grabAnchorH = anchorH;
            _grabLayoutScale = layoutScale;
            _grabStartScreenDip = new Point(cursorX, cursorY);
            _physics.BeginGrab(
                (cursorX - anchorX) / Math.Max(anchorW, 1.0) * 2.0 - 1.0,
                (cursorY - anchorY) / Math.Max(anchorH, 1.0) * 2.0 - 1.0);
            FeedGlassPress(hitTarget, localX, localY);
            SetJellyVisualLock(active: true);
            LiquidGlassClock.SubscribeFast(OnTick);
        }
        else if (_physics.IsDragging && isLeftDown)
        {
            _physics.UpdateDrag(
                (cursorX - _grabStartScreenDip.X) / _grabLayoutScale,
                (cursorY - _grabStartScreenDip.Y) / _grabLayoutScale,
                elapsed);
        }
        else if (_physics.IsDragging && (justReleased || !isLeftDown))
        {
            _physics.EndGrab();
            FeedGlassRelease();
            FeedGlassPress(hitTarget, bounds.Width * 0.5, bounds.Height * 0.5);
            FeedGlassRelease();
            _postReleaseKeepVisibleUntil = now + 0.95;
            LiquidGlassClock.SubscribeFast(OnTick);
        }

        bool wasActive = _physics.IsActive;
        bool stillActive = _physics.Step(elapsed);
        if (stillActive || wasActive || _physics.IsDragging || Math.Abs(_physics.OffsetX) > 0.01 || Math.Abs(_physics.ScaleX - 1.0) > 0.0005)
        {
            _physics.ApplyTo(transformTarget);
            Point? centerInTransform = hitTarget.TranslatePoint(new Point(bounds.Width * 0.5, bounds.Height * 0.5), transformTarget);
            if (centerInTransform.HasValue)
            {
                transformTarget.RenderTransformOrigin = new RelativePoint(centerInTransform.Value.X, centerInTransform.Value.Y, RelativeUnit.Absolute);
            }

            if (_glassCache.Count == 0)
            {
                CollectGlassBorders();
            }

            for (int i = _glassCache.Count - 1; i >= 0; i--)
            {
                if (_glassCache[i].IsAttachedToVisualTree())
                {
                    _glassCache[i].InvalidateVisual();
                }
                else
                {
                    _glassCache.RemoveAt(i);
                }
            }
            _hostControl.InvalidateVisual();
        }

        if (!stillActive && !_physics.IsDragging && !_wasHovered)
        {
            LiquidGlassClock.UnsubscribeFast(OnTick);
        }

        if (_jellyVisualLock && !_physics.IsDragging && !stillActive && now >= _postReleaseKeepVisibleUntil)
        {
            SetJellyVisualLock(active: false);
        }
    }

    private void SetJellyVisualLock(bool active)
    {
        if (_jellyVisualLock != active)
        {
            _jellyVisualLock = active;
            _onJellyInteractionChanged?.Invoke(active);
        }
    }

    private void CollectGlassBorders()
    {
        _glassCache.Clear();
        foreach (Visual visualDescendant in _hostControl.GetVisualDescendants())
        {
            if (visualDescendant is LiquidGlassBorder item)
            {
                _glassCache.Add(item);
            }
        }
    }

    private static Point ToGlassLocalPoint(Control hitTarget, LiquidGlassBorder item, double x, double y)
    {
        Point src = new Point(x, y);
        return hitTarget.TranslatePoint(src, item) ?? src;
    }

    private void FeedGlassEnter(Control hitTarget, double x, double y)
    {
        CollectGlassBorders();
        foreach (LiquidGlassBorder item in _glassCache)
        {
            item.FeedPointerEnter(ToGlassLocalPoint(hitTarget, item, x, y));
        }
    }

    private void FeedGlassMove(Control hitTarget, double x, double y)
    {
        if (_glassCache.Count == 0)
        {
            CollectGlassBorders();
        }
        for (int i = _glassCache.Count - 1; i >= 0; i--)
        {
            LiquidGlassBorder item = _glassCache[i];
            if (!item.IsAttachedToVisualTree())
            {
                _glassCache.RemoveAt(i);
                continue;
            }
            item.FeedPointerMove(ToGlassLocalPoint(hitTarget, item, x, y));
        }
    }

    private void FeedGlassExit()
    {
        foreach (LiquidGlassBorder item in _glassCache)
        {
            if (item.IsAttachedToVisualTree())
            {
                item.FeedPointerExit();
            }
        }
    }

    private void FeedGlassPress(Control hitTarget, double x, double y)
    {
        CollectGlassBorders();
        foreach (LiquidGlassBorder item in _glassCache)
        {
            item.FeedPointerPress(ToGlassLocalPoint(hitTarget, item, x, y));
        }
    }

    private void FeedGlassRelease()
    {
        foreach (LiquidGlassBorder item in _glassCache)
        {
            item.FeedPointerRelease();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}
