using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Hourglass;

/// <summary>
/// The hand on the hourglass: a small transparent, always-on-top window that is clicked, dragged,
/// thrown and shaken, and tells the scene what was done to it.
/// </summary>
/// <remarks>
/// <para>
/// A window shrink-wrapped round the glass rather than one laid over the whole desktop, which is
/// the opposite of the lamp, for the opposite reason: the lamp is furniture nobody touches, and
/// this is a thing to be picked up. Moving the hourglass is moving the window, so "how hard was
/// it yanked" is simply how the window's position changed since the last frame — and that is
/// what makes the sand slosh.
/// </para>
/// <para>
/// The window is a square big enough for the glass to turn right over in, cut down each frame
/// with a region to the part the glass is actually in.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class GlassWindow : Window
{
    private const double Air = 8;
    private const double LabelHeight = 22;
    private const double LabelGap = 4;

    /// <summary>How far, in physical pixels, the mouse may wander and still have clicked.</summary>
    private const int ClickSlop = 5;

    private readonly GlassConfig _config;
    private readonly GlassCanvas _canvas;
    private readonly Func<TimeSpan> _lap;
    private readonly DispatcherTimer _frames;

    private double _sinceHousekeeping;

    // Where the window is and how it is moving, in physical pixels. Doubles, because a thrown
    // window slowing down moves by fractions of a pixel a frame long before it stops.
    private double _x, _y, _lastX, _lastY;
    private double _vx, _vy, _ax, _ay;
    private bool _placed;

    private bool _held;
    private bool _moved;
    private bool _swallowClick;
    private bool _thrown;
    private (int X, int Y) _grabCursor;
    private PixelPoint _grabWindow;

    private (int Left, int Top, int Right, int Bottom) _region;

    /// <param name="lap">
    /// The time since anybody last asked. The app owns the clock, because the sand has to keep
    /// running while this window is put away.
    /// </param>
    public GlassWindow(GlassConfig config, GlassScene scene, Func<TimeSpan> lap)
    {
        _config = config;
        _lap = lap;
        Scene = scene;

        Title = "Hourglass";
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = false;

        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Cursor = new Cursor(StandardCursorType.Hand);

        _canvas = new GlassCanvas(scene, config);
        Content = _canvas;

        _frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _frames.Tick += OnFrame;

        LayOut();
    }

    public GlassScene Scene { get; }

    /// <summary>The wheel changed how long a glass takes.</summary>
    public event EventHandler? DurationChanged;

    /// <summary>The side of the square the glass turns in: its diagonal, and a little air.</summary>
    private double Side => Math.Ceiling(Math.Sqrt(_config.Size * _config.Size * 1.25)) + Air * 2;

    private IntPtr Handle => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    private double Scaling => RenderScaling <= 0 ? 1 : RenderScaling;

    /// <summary>Take up a setting changed from the tray or the file.</summary>
    public void ApplyConfig()
    {
        LayOut();
        _region = default;
        _canvas.InvalidateVisual();
    }

    private void LayOut()
    {
        var side = Side;

        Width = side;
        Height = side + LabelGap + LabelHeight;

        _canvas.Opacity = _config.Opacity;
        _canvas.Centre = new Point(side / 2, side / 2);
        _canvas.Label = new Rect(0, side + LabelGap - Air, side, LabelHeight);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        GlassNative.Apply(Handle);
        Place();

        _lap();
        _frames.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _frames.Stop();
        base.OnClosed(e);
    }

    /// <summary>Where it was left; or, the first time, the bottom right of the main screen.</summary>
    private void Place()
    {
        var scaling = Scaling;
        var width = Width * scaling;
        var height = Height * scaling;

        var screen = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1280, 720);
        double x = screen.Right - width - 24 * scaling;
        double y = screen.Bottom - height - 12 * scaling;

        if (_config is { X: { } savedX, Y: { } savedY })
        {
            // Only if it is still somewhere a screen is. A monitor unplugged since last time
            // would otherwise leave an hourglass nobody can find or drag back.
            var middle = new PixelPoint((int)(savedX + width / 2), (int)(savedY + height / 2));
            if (Screens.ScreenFromPoint(middle) is not null)
            {
                x = savedX;
                y = savedY;
            }
        }

        _x = _lastX = x;
        _y = _lastY = y;
        Position = new PixelPoint((int)Math.Round(x), (int)Math.Round(y));
        _placed = true;
    }

    // ── the hand ──────────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (GlassNative.Cursor() is not { } cursor) return;

        _held = true;
        _moved = false;
        _thrown = false;
        _grabCursor = cursor;
        _grabWindow = Position;

        // The second press of a double click turns it over. Its release is then not a click of
        // its own, or the glass would be turned over and immediately paused.
        _swallowClick = e.ClickCount >= 2;
        if (_swallowClick) Scene.Flip();

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_held || GlassNative.Cursor() is not { } cursor) return;

        var dx = cursor.X - _grabCursor.X;
        var dy = cursor.Y - _grabCursor.Y;

        // Carried by the point it was grabbed at, and not at all until the mouse has really
        // moved: a click with a slightly unsteady hand should not shift it two pixels.
        if (!_moved && Math.Abs(dx) < ClickSlop && Math.Abs(dy) < ClickSlop) return;

        _moved = true;
        Position = new PixelPoint(_grabWindow.X + dx, _grabWindow.Y + dy);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_held) return;

        _held = false;
        e.Pointer.Capture(null);
        e.Handled = true;

        if (!_moved)
        {
            if (!_swallowClick) Scene.Click();
            return;
        }

        // Let go while it was still moving: it keeps going. Let go at rest: it stays put.
        _thrown = Math.Sqrt(_vx * _vx + _vy * _vy) > 180 * Scaling;
        if (!_thrown) Rest();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y == 0) return;

        // A minute a notch, five with Shift. The sand is left where it is: a longer glass with
        // the same amount run through has proportionally longer to go, which is what "make the
        // hourglass bigger" would do to a real one.
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 5 : 1;
        var minutes = Math.Clamp(Math.Round(_config.Minutes) + Math.Sign(e.Delta.Y) * step, 1, 180);

        _config.Minutes = minutes;
        _config.Save();
        Scene.Duration = TimeSpan.FromMinutes(minutes);

        DurationChanged?.Invoke(this, EventArgs.Empty);
        _canvas.InvalidateVisual();
        e.Handled = true;
    }

    // ── every frame ───────────────────────────────────────────────────────────

    private void OnFrame(object? sender, EventArgs e)
    {
        var elapsed = _lap();
        if (!_placed) return;

        var dt = Math.Clamp(elapsed.TotalSeconds, 0.001, 0.1);
        var scaling = Scaling;

        // Physical pixels per unit of glass: what turns the window's motion into the scene's.
        var unit = _config.Size / 2 * scaling;

        var lastVx = _vx;
        var lastVy = _vy;

        if (_thrown)
        {
            Glide(dt, scaling);
        }
        else
        {
            // Held, or sitting still: the window is wherever the mouse or Windows left it, and
            // its speed is read off rather than known. Smoothed, because mouse moves arrive in
            // lumps and a raw difference is mostly noise.
            var position = Position;
            _x = position.X;
            _y = position.Y;
            _vx += ((_x - _lastX) / dt - _vx) * 0.45;
            _vy += ((_y - _lastY) / dt - _vy) * 0.45;
        }

        _lastX = _x;
        _lastY = _y;

        _ax += ((_vx - lastVx) / dt / unit - _ax) * 0.5;
        _ay += ((_vy - lastVy) / dt / unit - _ay) * 0.5;

        Scene.Advance(elapsed, new Motion(_vx / unit, _vy / unit, _ax, _ay, _held));

        CutRegion(scaling);
        _canvas.InvalidateVisual();

        _sinceHousekeeping += dt;
        if (_sinceHousekeeping >= 1)
        {
            _sinceHousekeeping = 0;
            GlassNative.KeepOnTop(Handle);
        }

        // Nothing moving: ten frames a second is plenty to keep the clock honest, and an
        // hourglass that costs a core while it sits there would not be asked back.
        var quiet = Scene.IsQuiet && !_held && !_thrown;
        var interval = TimeSpan.FromMilliseconds(quiet ? 100 : 16);
        if (_frames.Interval != interval) _frames.Interval = interval;
    }

    /// <summary>Thrown: carry on, slow down, and come back off the edges of the screen.</summary>
    private void Glide(double dt, double scaling)
    {
        _x += _vx * dt;
        _y += _vy * dt;

        var drag = Math.Exp(-2.4 * dt);
        _vx *= drag;
        _vy *= drag;

        // The glass rather than the window: the window's empty corners are allowed off screen.
        var side = Side * scaling;
        var halfWidth = _config.Size / 4 * scaling;
        var halfHeight = _config.Size / 2 * scaling;
        var middleX = _x + side / 2;
        var middleY = _y + side / 2;

        var screen = Screens.ScreenFromPoint(new PixelPoint((int)middleX, (int)middleY)) ?? Screens.Primary;
        if (screen is not null)
        {
            var area = screen.WorkingArea;
            var unit = _config.Size / 2 * scaling;

            if (middleX - halfWidth < area.X && _vx < 0) BounceX(area.X + halfWidth - side / 2, unit);
            else if (middleX + halfWidth > area.Right && _vx > 0) BounceX(area.Right - halfWidth - side / 2, unit);

            if (middleY - halfHeight < area.Y && _vy < 0) BounceY(area.Y + halfHeight - side / 2);
            else if (middleY + halfHeight > area.Bottom && _vy > 0) BounceY(area.Bottom - halfHeight - side / 2);
        }

        Position = new PixelPoint((int)Math.Round(_x), (int)Math.Round(_y));

        if (Math.Sqrt(_vx * _vx + _vy * _vy) >= 14 * scaling) return;

        _thrown = false;
        _vx = _vy = 0;
        Rest();
    }

    private void BounceX(double x, double unit)
    {
        // Hitting a wall sets it rocking as well as sending it back.
        Scene.Knock(Math.Clamp(_vx / unit * 0.5, -6, 6));
        _x = x;
        _vx *= -0.6;
    }

    private void BounceY(double y)
    {
        _y = y;
        _vy *= -0.6;
    }

    /// <summary>It has stopped somewhere: that is where it lives now.</summary>
    private void Rest()
    {
        var position = Position;
        if (_config.X == position.X && _config.Y == position.Y) return;

        // Once, when it comes to rest, rather than on every frame of the drag.
        _config.X = position.X;
        _config.Y = position.Y;
        _config.Save();
    }

    /// <summary>
    /// Cut the window down to the box the glass is in at the angle it is at, plus the time
    /// underneath, so the square's empty corners neither show nor swallow clicks.
    /// </summary>
    private void CutRegion(double scaling)
    {
        var side = Side;
        var (sin, cos) = Math.SinCos(Scene.Angle);
        sin = Math.Abs(sin);
        cos = Math.Abs(cos);

        var width = _config.Size / 2 + Air * 2;
        var height = _config.Size + Air * 2;
        var halfX = (cos * width + sin * height) / 2;
        var halfY = (sin * width + cos * height) / 2;

        // Run out, it glows, and the glow is wider than the glass.
        if (Scene.Finished)
        {
            halfX = side / 2;
            halfY = side / 2;
        }

        var left = side / 2 - halfX;
        var right = side / 2 + halfX;
        var top = side / 2 - halfY;
        var bottom = _config.ShowTime ? Height : side / 2 + halfY;

        // Rounded outwards to a few pixels, so a glass that is barely swaying is not having its
        // window re-cut sixty times a second.
        const int grain = 4;
        var region = (
            (int)Math.Floor(left * scaling / grain) * grain,
            (int)Math.Floor(top * scaling / grain) * grain,
            (int)Math.Ceiling(right * scaling / grain) * grain,
            (int)Math.Ceiling(bottom * scaling / grain) * grain);

        if (region == _region) return;

        _region = region;
        GlassNative.SetRegion(Handle, region.Item1, region.Item2, region.Item3, region.Item4);
    }
}
