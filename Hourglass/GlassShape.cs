namespace Hourglass;

/// <summary>A point or a direction, in the glass's own units.</summary>
public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);

    public double Dot(Vec other) => X * other.X + Y * other.Y;

    /// <summary>A quarter turn, for walking along a surface whose normal this is.</summary>
    public Vec Perpendicular => new(-Y, X);
}

/// <summary>
/// The outline of the hourglass, in units of half its height: the whole thing runs from -1 at the
/// top of one cap to +1 at the bottom of the other, with the neck at the origin.
/// </summary>
/// <remarks>
/// Chamber 0 is the one on the negative-y side and chamber 1 its mirror image. Neither is "the
/// top": which one is uppermost depends on which way up the glass currently is, and the scene
/// keeps track of that.
/// </remarks>
public static class GlassShape
{
    /// <summary>How far each chamber reaches from the neck. The caps take up the rest.</summary>
    public const double ChamberLength = 0.86;

    public const double MaxHalfWidth = 0.40;
    public const double NeckHalfWidth = 0.03;

    /// <summary>Half the width of the caps, and so of the whole body.</summary>
    public const double BodyHalfWidth = 0.5;

    /// <summary>
    /// Half the width of the glass, <paramref name="t"/> of the way from the cap (0) to the
    /// neck (1).
    /// </summary>
    /// <remarks>
    /// A quarter cosine: square to the cap where it meets the wood, and arriving at the neck as a
    /// cone rather than as a rounded end — which is the difference between an hourglass and two
    /// light bulbs.
    /// </remarks>
    public static double HalfWidth(double t) =>
        NeckHalfWidth + (MaxHalfWidth - NeckHalfWidth) * Math.Cos(Math.Clamp(t, 0, 1) * Math.PI / 2);

    /// <summary>Which side of the neck a chamber is on.</summary>
    public static int Sign(int chamber) => chamber == 0 ? -1 : 1;

    /// <summary>Where along a chamber a height is: 0 at the cap, 1 at the neck.</summary>
    public static double Along(double y) => 1 - Math.Abs(y) / ChamberLength;

    public static bool Contains(int chamber, Vec point)
    {
        if (point.Y * Sign(chamber) < 0) return false;

        var t = Along(point.Y);
        return t >= 0 && Math.Abs(point.X) <= HalfWidth(t);
    }

    /// <summary>
    /// An even scatter of points inside a chamber, each standing for the same amount of glass.
    /// </summary>
    /// <remarks>
    /// This is how the sand is levelled. "Fill 40% of this shape, with the surface square to a
    /// gravity that can point anywhere" has no tidy formula for a bulb, but it is one sort and
    /// one lookup over a few hundred points — and it keeps working when the glass is upside down
    /// or lying on its side, which a formula for the upright case would not.
    /// </remarks>
    public static Vec[] Samples(int chamber, int columns = 30, int rows = 40)
    {
        var points = new List<Vec>(columns * rows);
        var sign = Sign(chamber);

        for (var row = 0; row < rows; row++)
        {
            var t = (row + 0.5) / rows;
            var width = HalfWidth(t);
            var y = sign * ChamberLength * (1 - t);

            for (var column = 0; column < columns; column++)
            {
                var x = -MaxHalfWidth + (column + 0.5) / columns * 2 * MaxHalfWidth;
                if (Math.Abs(x) < width) points.Add(new Vec(x, y));
            }
        }

        return [.. points];
    }
}
