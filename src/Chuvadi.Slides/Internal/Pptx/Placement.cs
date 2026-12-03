using System;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>A shape's box in some coordinate space: unrotated rectangle, rotation (degrees clockwise) and flips.</summary>
internal readonly record struct Placed(double X, double Y, double W, double H, double Rot, bool FlipH, bool FlipV)
{
    public EmuRect Rect => new(R(X), R(Y), R(Math.Max(0, W)), R(Math.Max(0, H)));

    private static long R(double v) => (long)Math.Clamp(Math.Round(v), -(double)Chuvadi.Slides.Internal.Pptx.X.MaxCoordinate * 4, (double)Chuvadi.Slides.Internal.Pptx.X.MaxCoordinate * 4);
}

/// <summary>
/// The mapping from a group's child coordinate space to the slide (ECMA-376 §20.1.7.5 a:xfrm with chOff/chExt): child
/// coordinates are scaled and offset into the group's frame, then the group's own flips and rotation are applied about
/// the group's centre, then the enclosing group's mapping. A child's rotation adds the group's (negated when the group
/// is mirrored on exactly one axis) and its flips combine with the group's. A non-uniformly scaled, rotated group can
/// shear its rotated children; like a box-and-rotation model must, this keeps each child a rotated rectangle.
/// </summary>
internal sealed class Placement
{
    private readonly Placement? _outer;
    private readonly double _offX, _offY, _chOffX, _chOffY, _sx, _sy;
    private readonly double _cx, _cy, _rot;
    private readonly bool _flipH, _flipV;

    /// <summary>The identity (slide coordinates).</summary>
    public static readonly Placement Slide = new(null, 0, 0, 0, 0, 1, 1, 0, 0, 0, false, false);

    private Placement(Placement? outer, double offX, double offY, double chOffX, double chOffY, double sx, double sy,
        double cx, double cy, double rot, bool flipH, bool flipV)
    {
        _outer = outer;
        _offX = offX;
        _offY = offY;
        _chOffX = chOffX;
        _chOffY = chOffY;
        _sx = sx;
        _sy = sy;
        _cx = cx;
        _cy = cy;
        _rot = rot;
        _flipH = flipH;
        _flipV = flipV;
    }

    /// <summary>The mapping for the children of a group whose own box (in this space) is <paramref name="group"/>.</summary>
    public Placement Child(Placed group, double chOffX, double chOffY, double chExtX, double chExtY)
    {
        double sx = chExtX > 0 ? group.W / chExtX : 1;
        double sy = chExtY > 0 ? group.H / chExtY : 1;
        return new Placement(this, group.X, group.Y, chOffX, chOffY, sx, sy, group.X + group.W / 2, group.Y + group.H / 2,
            group.Rot, group.FlipH, group.FlipV);
    }

    /// <summary>A box in this space, mapped to slide coordinates.</summary>
    public Placed ToSlide(Placed p)
    {
        if (_outer is null) return p;
        double w = p.W * _sx, h = p.H * _sy;
        double x = _offX + (p.X - _chOffX) * _sx, y = _offY + (p.Y - _chOffY) * _sy;
        double ccx = x + w / 2, ccy = y + h / 2;
        if (_flipH) ccx = 2 * _cx - ccx;
        if (_flipV) ccy = 2 * _cy - ccy;
        if (_rot != 0)
        {
            double a = _rot * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            double dx = ccx - _cx, dy = ccy - _cy;
            ccx = _cx + dx * cos - dy * sin;
            ccy = _cy + dx * sin + dy * cos;
        }
        double rot = _flipH ^ _flipV ? -p.Rot : p.Rot;
        rot = Normalize(rot + _rot);
        var mapped = new Placed(ccx - w / 2, ccy - h / 2, w, h, rot, p.FlipH ^ _flipH, p.FlipV ^ _flipV);
        return _outer.ToSlide(mapped);
    }

    private static double Normalize(double deg)
    {
        deg %= 360;
        return deg < 0 ? deg + 360 : deg;
    }
}
