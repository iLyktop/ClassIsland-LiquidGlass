using System;
using Avalonia;
using Avalonia.Media;

namespace ClassIsland.LiquidGlassPlugin.Engine;

public sealed class SoftBodyJellyPhysics
{
    private double _velX;
    private double _velY;
    private double _velScaleX;
    private double _velScaleY;
    private double _velSkewX;
    private double _targetX;
    private double _targetY;
    private double _targetScaleX = 1.0;
    private double _targetScaleY = 1.0;
    private double _targetSkewX;
    private double _prevPullX;
    private double _prevPullY;
    private bool _isHovered;
    private bool _isDragging;

    private TransformGroup? _transformGroup;
    private ScaleTransform? _scaleTransform;
    private SkewTransform? _skewTransform;
    private TranslateTransform? _translateTransform;

    public double OffsetX { get; private set; }
    public double OffsetY { get; private set; }
    public double ScaleX { get; private set; } = 1.0;
    public double ScaleY { get; private set; } = 1.0;
    public double SkewX { get; private set; }
    public double MaxPullX { get; set; } = 52.0;
    public double MaxPullY { get; set; } = 26.0;
    public bool IsDragging => _isDragging;

    public bool IsActive =>
        _isDragging
        || Math.Abs(OffsetX - _targetX) > 0.08
        || Math.Abs(OffsetY - _targetY) > 0.08
        || Math.Abs(_velX) > 0.4
        || Math.Abs(_velY) > 0.4
        || Math.Abs(ScaleX - _targetScaleX) > 0.0008
        || Math.Abs(ScaleY - _targetScaleY) > 0.0008
        || Math.Abs(_velScaleX) > 0.005
        || Math.Abs(_velScaleY) > 0.005
        || Math.Abs(SkewX - _targetSkewX) > 0.04
        || Math.Abs(_velSkewX) > 0.25;

    public void SetHovered(bool hovered)
    {
        if (_isHovered != hovered)
        {
            _isHovered = hovered;
            if (!_isDragging)
            {
                _targetScaleX = hovered ? 1.022 : 1.0;
                _targetScaleY = hovered ? 1.022 : 1.0;
            }
        }
    }

    public void BeginGrab(double normX, double normY)
    {
        _isDragging = true;
        _prevPullX = 0.0;
        _prevPullY = 0.0;
        _targetScaleX = 1.065;
        _targetScaleY = 0.905;
        _velScaleX += 1.55;
        _velScaleY -= 2.15;
        _velSkewX += Math.Clamp(normX, -1.0, 1.0) * 34.0;
        _velY += 95.0;
    }

    public void UpdateDrag(double pullX, double pullY, double dt)
    {
        if (!_isDragging)
        {
            return;
        }

        double clampedDt = Math.Clamp(dt, 0.004, 0.05);
        double vx = (pullX - _prevPullX) / clampedDt;
        double vy = (pullY - _prevPullY) / clampedDt;
        _prevPullX = pullX;
        _prevPullY = pullY;
        _targetX = MaxPullX * Math.Tanh(pullX / (MaxPullX * 1.38));
        _targetY = MaxPullY * Math.Tanh(pullY / (MaxPullY * 1.65));
        double nx = Math.Abs(_targetX) / Math.Max(MaxPullX, 1.0);
        double ny = Math.Abs(_targetY) / Math.Max(MaxPullY, 1.0);
        double sx = 1.0 + 0.16 * nx - 0.08 * ny;
        double sy = 1.0 + 0.17 * ny - 0.085 * nx;
        double mag = Math.Clamp(Math.Sqrt(nx * nx + ny * ny), 0.0, 1.0);
        double inv = 1.0 - mag;
        _targetScaleX = sx * mag + 1.055 * inv;
        _targetScaleY = sy * mag + 0.92 * inv;
        _targetSkewX = Math.Clamp(_targetX * 0.21 + vx * 0.0065, -12.5, 12.5);
        _velY += Math.Clamp(vy * 0.02, -45.0, 45.0);
    }

    public void EndGrab()
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        double nx = Math.Abs(OffsetX) / Math.Max(MaxPullX, 1.0);
        double ny = Math.Abs(OffsetY) / Math.Max(MaxPullY, 1.0);
        double mag = Math.Clamp(Math.Sqrt(nx * nx + ny * ny), 0.18, 1.2);
        _targetX = 0.0;
        _targetY = 0.0;
        _targetScaleX = _isHovered ? 1.022 : 1.0;
        _targetScaleY = _isHovered ? 1.022 : 1.0;
        _targetSkewX = 0.0;
        if (nx >= ny)
        {
            _velScaleX -= 1.35 + nx * 3.8;
            _velScaleY += 1.65 + nx * 3.4;
        }
        else
        {
            _velScaleY -= 1.35 + ny * 3.8;
            _velScaleX += 1.5 + ny * 3.1;
        }

        _velSkewX -= (OffsetX >= 0.0 ? 1.0 : -1.0) * (26.0 + mag * 52.0);
    }

    public bool Step(double dt)
    {
        double clamped = Math.Clamp(dt, 0.001, 0.05);
        int substeps = Math.Max(1, (int)Math.Ceiling(clamped / 0.008));
        double h = clamped / substeps;
        double kPos = _isDragging ? 420.0 : 275.0;
        double cPos = _isDragging ? 26.0 : 10.2;
        double kScale = _isDragging ? 380.0 : 335.0;
        double cScale = _isDragging ? 22.0 : 9.4;
        double kSkew = _isDragging ? 310.0 : 250.0;
        double cSkew = _isDragging ? 20.0 : 8.4;

        for (int i = 0; i < substeps; i++)
        {
            _velX += ((_targetX - OffsetX) * kPos - _velX * cPos) * h;
            _velY += ((_targetY - OffsetY) * kPos - _velY * cPos) * h;
            OffsetX = Math.Clamp(OffsetX + _velX * h, -MaxPullX * 1.45, MaxPullX * 1.45);
            OffsetY = Math.Clamp(OffsetY + _velY * h, -MaxPullY * 1.55, MaxPullY * 1.55);

            double aSx = (_targetScaleX - ScaleX) * kScale - _velScaleX * cScale;
            double aSy = (_targetScaleY - ScaleY) * kScale - _velScaleY * cScale;
            if (!_isDragging)
            {
                aSx += Math.Clamp(Math.Abs(_velX) * 0.0022 - Math.Abs(_velY) * 0.0018, -1.8, 1.8);
                aSy += Math.Clamp(Math.Abs(_velY) * 0.0024 - Math.Abs(_velX) * 0.0016, -1.8, 1.8);
            }

            _velScaleX += aSx * h;
            _velScaleY += aSy * h;
            ScaleX = Math.Clamp(ScaleX + _velScaleX * h, 0.8, 1.24);
            ScaleY = Math.Clamp(ScaleY + _velScaleY * h, 0.78, 1.26);

            double aSkew = (_targetSkewX - SkewX) * kSkew - _velSkewX * cSkew + (_isDragging ? 0.0 : _velX * 0.16);
            _velSkewX += aSkew * h;
            SkewX = Math.Clamp(SkewX + _velSkewX * h, -16.0, 16.0);
        }

        if (!IsActive)
        {
            OffsetX = _targetX;
            OffsetY = _targetY;
            ScaleX = _targetScaleX;
            ScaleY = _targetScaleY;
            SkewX = _targetSkewX;
            _velX = _velY = _velScaleX = _velScaleY = _velSkewX = 0.0;
            return false;
        }

        return true;
    }

    public void ApplyTo(Visual target)
    {
        if (_transformGroup == null)
        {
            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _skewTransform = new SkewTransform(0.0, 0.0);
            _translateTransform = new TranslateTransform(0.0, 0.0);
            _transformGroup = new TransformGroup();
            _transformGroup.Children.Add(_scaleTransform);
            _transformGroup.Children.Add(_skewTransform);
            _transformGroup.Children.Add(_translateTransform);
        }

        _scaleTransform!.ScaleX = ScaleX;
        _scaleTransform.ScaleY = ScaleY;
        _skewTransform!.AngleX = SkewX;
        _translateTransform!.X = OffsetX;
        _translateTransform.Y = OffsetY;
        target.RenderTransformOrigin = RelativePoint.Center;
        if (!ReferenceEquals(target.RenderTransform, _transformGroup))
        {
            target.RenderTransform = _transformGroup;
        }
    }

    public void Reset(Visual? target)
    {
        _isDragging = false;
        _isHovered = false;
        OffsetX = OffsetY = _targetX = _targetY = 0.0;
        ScaleX = ScaleY = _targetScaleX = _targetScaleY = 1.0;
        SkewX = _targetSkewX = 0.0;
        _velX = _velY = _velScaleX = _velScaleY = _velSkewX = 0.0;

        if (_scaleTransform != null)
        {
            _scaleTransform.ScaleX = 1.0;
            _scaleTransform.ScaleY = 1.0;
        }
        if (_skewTransform != null)
        {
            _skewTransform.AngleX = 0.0;
        }
        if (_translateTransform != null)
        {
            _translateTransform.X = 0.0;
            _translateTransform.Y = 0.0;
        }

        if (target != null)
        {
            if (_transformGroup != null && ReferenceEquals(target.RenderTransform, _transformGroup))
            {
                target.RenderTransform = null;
            }
            target.ClearValue(Visual.RenderTransformOriginProperty);
        }
    }
}
