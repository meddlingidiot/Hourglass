using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hourglass;

/// <summary>
/// Draws the hourglass. Everything comes off the scene's numbers each frame, in the glass's own
/// units under one transform — so turning it over is a rotation rather than a second drawing.
/// </summary>
public sealed class GlassCanvas : Control
{
    private const double Cap = GlassShape.ChamberLength;
    private const int WallSteps = 24;

    private static readonly Geometry[] Chambers = [ChamberOutline(0), ChamberOutline(1)];
    private static readonly Geometry[] Shines = [Shine(0), Shine(1)];

    // Dark behind the sand rather than clear, so the wallpaper has no vote on whether the sand
    // can be seen.
    private static readonly IBrush GlassFill = new SolidColorBrush(Color.FromArgb(150, 14, 18, 26));
    private static readonly IPen ShinePen = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 0.028)
    {
        LineCap = PenLineCap.Round,
    };

    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromArgb(175, 13, 14, 17));
    private static readonly Typeface LabelFace = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);

    private readonly GlassConfig _config;
    private readonly Dictionary<string, Color> _colours = [];

    public GlassCanvas(GlassScene scene, GlassConfig config)
    {
        Scene = scene;
        _config = config;

        // The window does its own pointer handling; there are no controls in here to hit.
        IsHitTestVisible = false;
    }

    public GlassScene Scene { get; }

    /// <summary>The middle of the glass, and what it turns about.</summary>
    public Point Centre { get; set; }

    /// <summary>Where the time is written, already placed by the window.</summary>
    public Rect Label { get; set; }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Height <= 1 || Bounds.Width <= 1) return;

        var unit = _config.Size / 2;
        var sand = Colour(_config.Sand, Color.FromRgb(233, 180, 76));
        var frame = Colour(_config.Frame, Color.FromRgb(123, 75, 42));
        var glass = Colour(_config.Glass, Color.FromRgb(220, 233, 248));

        if (Scene.Finished) DrawGlow(context, sand, unit);

        var transform = Matrix.CreateScale(unit, unit)
                        * Matrix.CreateRotation(Scene.Angle)
                        * Matrix.CreateTranslation(Centre.X, Centre.Y);

        using (context.PushTransform(transform))
        {
            DrawPosts(context, frame);

            foreach (var chamber in Chambers) context.DrawGeometry(GlassFill, null, chamber);

            DrawSand(context, sand);

            var edge = new Pen(new SolidColorBrush(glass, 0.62), 0.02) { LineJoin = PenLineJoin.Round };
            for (var chamber = 0; chamber < 2; chamber++)
            {
                context.DrawGeometry(null, edge, Chambers[chamber]);
                context.DrawGeometry(null, ShinePen, Shines[chamber]);
            }

            DrawCaps(context, frame);
        }

        if (_config.ShowTime) DrawLabel(context, sand);
    }

    // ── the sand ──────────────────────────────────────────────────────────────

    private void DrawSand(DrawingContext context, Color colour)
    {
        var gravity = Scene.GravityInGlass;
        var lower = Scene.Lower;
        var upper = 1 - lower;

        // Only when it is more or less the right way up. A cone of sand sticking out sideways
        // from a glass that is half-way over is not something sand does.
        var upright = Math.Clamp((Math.Abs(gravity.Y) - 0.6) / 0.3, 0, 1);
        var pour = Scene.Pour * upright;

        var body = new SolidColorBrush(colour);
        var light = new Pen(new SolidColorBrush(Lighten(colour, 0.35), 0.9), 0.016)
        {
            LineJoin = PenLineJoin.Round,
        };

        Point landing = default;

        for (var chamber = 0; chamber < 2; chamber++)
        {
            var level = Scene.Level(chamber);

            // The mound under the stream, and the dimple above it: the same notch in the
            // surface, pushed opposite ways.
            var offset = chamber == lower
                ? -0.10 * pour
                : Scene.Amount(chamber) > 0.002 ? 0.07 * pour : 0;
            var spread = chamber == lower ? 0.24 : 0.15;

            var surface = Surface(gravity, level, offset, spread, out var tip);
            if (chamber == lower) landing = tip;

            // Nothing in it and nothing arriving: the polygon would be a sliver along the cap.
            if (Scene.Amount(chamber) <= 0 && offset == 0) continue;

            using (context.PushGeometryClip(Chambers[chamber]))
            {
                context.DrawGeometry(body, null, surface.Fill);
                context.DrawGeometry(null, light, surface.Top);
            }
        }

        if (pour > 0.03 && Scene.Amount(upper) > 0)
        {
            var stream = new Pen(new SolidColorBrush(colour, pour), 0.02) { LineCap = PenLineCap.Round };
            context.DrawLine(stream, new Point(0, 0), landing);

            // A few brighter grains riding down it, so the stream reads as falling rather than
            // as a wire.
            var bright = new SolidColorBrush(Lighten(colour, 0.5), pour);
            for (var i = 0; i < 4; i++)
            {
                var along = (Scene.Clock * 2.3 + i / 4.0) % 1.0;
                var wobble = Math.Sin((Scene.Clock * 9 + i) * 2.1) * 0.008;
                var at = new Point(landing.X * along + wobble, landing.Y * along);
                context.DrawEllipse(bright, null, at, 0.012, 0.012);
            }
        }

        if (Scene.Grains.Count == 0) return;

        for (var chamber = 0; chamber < 2; chamber++)
        {
            using var clip = context.PushGeometryClip(Chambers[chamber]);

            foreach (var grain in Scene.Grains)
            {
                if (grain.Chamber != chamber) continue;

                var brush = new SolidColorBrush(colour, Math.Clamp(grain.Life * 3, 0, 1));
                context.DrawEllipse(brush, null, new Point(grain.Position.X, grain.Position.Y), 0.014, 0.014);
            }
        }
    }

    /// <summary>
    /// Everything on the far side of a surface line from gravity's point of view, with a notch
    /// in the line where the glass's axis crosses it.
    /// </summary>
    private static (Geometry Fill, Geometry Top) Surface(
        Vec gravity, double level, double offset, double spread, out Point tip)
    {
        const double far = 3;

        var along = gravity.Perpendicular;

        // The point of the surface on the axis, where the stream leaves or lands. Sideways-on
        // the axis never meets the surface, and the nearest point to the neck will do.
        var middle = Math.Abs(gravity.Y) > 0.35 ? new Vec(0, level / gravity.Y) : gravity * level;
        var peak = middle + gravity * offset;
        tip = new Point(peak.X, peak.Y);

        Vec[] top =
        [
            middle - along * far,
            middle - along * spread,
            peak,
            middle + along * spread,
            middle + along * far,
        ];

        var fill = new StreamGeometry();
        using (var path = fill.Open())
        {
            path.BeginFigure(At(top[0]), isFilled: true);
            for (var i = 1; i < top.Length; i++) path.LineTo(At(top[i]));
            path.LineTo(At(top[^1] + gravity * far));
            path.LineTo(At(top[0] + gravity * far));
            path.EndFigure(isClosed: true);
        }

        var line = new StreamGeometry();
        using (var path = line.Open())
        {
            path.BeginFigure(At(top[0]), isFilled: false);
            for (var i = 1; i < top.Length; i++) path.LineTo(At(top[i]));
            path.EndFigure(isClosed: false);
        }

        return (fill, line);
    }

    // ── the furniture ─────────────────────────────────────────────────────────

    private static void DrawPosts(DrawingContext context, Color frame)
    {
        var pen = new Pen(new SolidColorBrush(Darken(frame, 0.25)), 0.045) { LineCap = PenLineCap.Flat };

        foreach (var x in (double[])[-0.445, 0.445])
            context.DrawLine(pen, new Point(x, -Cap), new Point(x, Cap));
    }

    private static void DrawCaps(DrawingContext context, Color frame)
    {
        var half = GlassShape.BodyHalfWidth;
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Darken(frame, 0.2), 0),
                new GradientStop(Lighten(frame, 0.22), 0.35),
                new GradientStop(frame, 0.7),
                new GradientStop(Darken(frame, 0.3), 1),
            },
        };
        var edge = new Pen(new SolidColorBrush(Darken(frame, 0.5)), 0.012);

        context.DrawRectangle(brush, edge, new RoundedRect(new Rect(-half, -1, half * 2, 1 - Cap), 0.035));
        context.DrawRectangle(brush, edge, new RoundedRect(new Rect(-half, Cap, half * 2, 1 - Cap), 0.035));
    }

    /// <summary>The light it throws once it has run out: rings, each fainter and wider than the last.</summary>
    private void DrawGlow(DrawingContext context, Color colour, double unit)
    {
        const int rings = 14;
        var pulse = 0.55 + 0.45 * Math.Sin(Scene.Clock * 3.2);

        for (var ring = 0; ring < rings; ring++)
        {
            var reach = (ring + 1.0) / rings;
            var brush = new SolidColorBrush(colour, 0.05 * pulse * (1 - reach * 0.6));
            context.DrawEllipse(brush, null, Centre, unit * (0.35 + 0.72 * reach), unit * (0.5 + 0.6 * reach));
        }
    }

    private void DrawLabel(DrawingContext context, Color sand)
    {
        if (Label.Width <= 0) return;

        var left = Scene.Remaining;
        var text = $"{(int)left.TotalMinutes}:{left.Seconds:00}";

        // Lit while it runs, the sand's own colour when it has run out, and dim while it waits.
        var colour = Scene.Finished ? sand
            : Scene.Running || Scene.IsFlipping ? Colors.White
            : Color.FromArgb(170, 255, 255, 255);

        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            LabelFace, 13, new SolidColorBrush(colour));

        var width = formatted.Width + 16;
        var pill = new Rect(Label.Center.X - width / 2, Label.Y, width, Label.Height);

        context.DrawRectangle(LabelBack, null, new RoundedRect(pill, pill.Height / 2));
        context.DrawText(formatted,
            new Point(pill.Center.X - formatted.Width / 2, pill.Center.Y - formatted.Height / 2));
    }

    // ── geometry ──────────────────────────────────────────────────────────────

    private static Geometry ChamberOutline(int chamber)
    {
        var sign = GlassShape.Sign(chamber);
        var geometry = new StreamGeometry();

        using var path = geometry.Open();
        path.BeginFigure(Wall(sign, 0, -1), isFilled: true);
        for (var i = 1; i <= WallSteps; i++) path.LineTo(Wall(sign, (double)i / WallSteps, -1));
        for (var i = WallSteps; i >= 0; i--) path.LineTo(Wall(sign, (double)i / WallSteps, 1));
        path.EndFigure(isClosed: true);

        return geometry;
    }

    /// <summary>A streak of reflected light down one side, which is most of what says "glass".</summary>
    private static Geometry Shine(int chamber)
    {
        var sign = GlassShape.Sign(chamber);
        var geometry = new StreamGeometry();

        using var path = geometry.Open();
        for (var i = 0; i <= 10; i++)
        {
            var t = 0.14 + 0.5 * i / 10;
            var point = new Point(
                -GlassShape.HalfWidth(t) * 0.74, sign * GlassShape.ChamberLength * (1 - t));

            if (i == 0) path.BeginFigure(point, isFilled: false);
            else path.LineTo(point);
        }

        path.EndFigure(isClosed: false);
        return geometry;
    }

    private static Point Wall(int sign, double t, int side) =>
        new(side * GlassShape.HalfWidth(t), sign * GlassShape.ChamberLength * (1 - t));

    private static Point At(Vec point) => new(point.X, point.Y);

    // ── colour ────────────────────────────────────────────────────────────────

    private Color Colour(string hex, Color fallback)
    {
        if (_colours.TryGetValue(hex, out var known)) return known;

        // A typo in the file gets the default rather than an exception sixty times a second.
        var colour = Color.TryParse(hex, out var parsed) ? parsed : fallback;
        _colours[hex] = colour;
        return colour;
    }

    private static Color Lighten(Color colour, double by) => Color.FromArgb(
        colour.A,
        (byte)(colour.R + (255 - colour.R) * by),
        (byte)(colour.G + (255 - colour.G) * by),
        (byte)(colour.B + (255 - colour.B) * by));

    private static Color Darken(Color colour, double by) => Color.FromArgb(
        colour.A,
        (byte)(colour.R * (1 - by)),
        (byte)(colour.G * (1 - by)),
        (byte)(colour.B * (1 - by)));
}
