namespace Hourglass;

/// <summary>
/// What the hand on the hourglass is doing to it this frame, in the glass's own units (half its
/// height) per second.
/// </summary>
public readonly record struct Motion(
    double VelocityX, double VelocityY, double AccelX, double AccelY, bool Held);

/// <summary>A grain knocked loose by a shake. Decoration: it is not counted as sand.</summary>
public struct Grain
{
    public Vec Position;
    public Vec Velocity;
    public double Life;
    public int Chamber;
}

/// <summary>
/// The hourglass itself: how much sand is in each end, which way up it is, how it is swinging,
/// and — because the sand <em>is</em> the timer — how long is left.
/// </summary>
/// <remarks>
/// <para>
/// There is no separate countdown. The time remaining is the sand in the upper chamber, so
/// everything a real hourglass does falls out without being written: turning it over part-way
/// gives back exactly the time that had run, and one that has run out is restarted by turning it
/// over.
/// </para>
/// <para>
/// Free of Avalonia, so that it can be tested without a window.
/// </para>
/// </remarks>
public sealed class GlassScene
{
    /// <summary>Gravity, in half-heights per second squared. Tuned by eye, not by Newton.</summary>
    public const double Gravity = 12;

    private const double FlipSeconds = 0.8;

    /// <summary>How fast the hand has to be going for a change of direction to count as a shake.</summary>
    private const double ShakeSpeed = 4.5;

    private const int ShakeReversals = 4;
    private const double ShakeWindow = 0.9;

    private readonly double[] _amount = [1, 0];
    private readonly Vec[][] _samples = [GlassShape.Samples(0), GlassShape.Samples(1)];
    private readonly double[] _scratch;
    private readonly List<Grain> _grains = [];
    private readonly Queue<double> _reversals = new();
    private readonly Random _random;

    /// <summary>The chamber the timer is running out of: the uppermost one when the glass is at rest.</summary>
    private int _source;

    /// <summary>The resting angle: 0, or half a turn.</summary>
    private double _rest;

    /// <summary>How far through turning over, 0 to 1; negative when it is not.</summary>
    private double _flip = -1;

    private double _swing;
    private double _swingSpeed;
    private double _lean;
    private double _leanSpeed;

    private int _lastSignX;
    private int _lastSignY;
    private double _shakeQuietUntil;
    private double _finishedFor;

    public GlassScene(int seed = 0)
    {
        _random = seed == 0 ? new Random() : new Random(seed);
        _scratch = new double[Math.Max(_samples[0].Length, _samples[1].Length)];
    }

    /// <summary>How long a full glass takes.</summary>
    public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(25);

    public bool Running { get; private set; }

    /// <summary>Ran out, and nobody has touched it since.</summary>
    public bool Finished { get; private set; }

    public bool IsFlipping => _flip >= 0;

    /// <summary>Seconds this scene has been alive, for anything that animates on its own.</summary>
    public double Clock { get; private set; }

    /// <summary>0 to 1: how much the stream is running. Eased, so a pause closes it rather than cutting it.</summary>
    public double Pour { get; private set; }

    public int Source => _source;

    public IReadOnlyList<Grain> Grains => _grains;

    /// <summary>The sand ran out. Raised once, from inside <see cref="Advance"/>.</summary>
    public event Action? RanOut;

    /// <summary>Somebody shook it, and the sand has been put back.</summary>
    public event Action? Shaken;

    /// <summary>
    /// How long is left. Half-way through being turned over that is already the end about to be
    /// on top — otherwise the time would read as whatever the old one had, right up until it landed.
    /// </summary>
    public TimeSpan Remaining => Duration * _amount[IsFlipping ? 1 - _source : _source];

    /// <summary>How full a chamber is, 0 to 1. The two always add up to one.</summary>
    public double Amount(int chamber) => _amount[chamber];

    /// <summary>The angle the glass is drawn at, clockwise, in radians.</summary>
    public double Angle => _rest + (_flip >= 0 ? Math.PI * Ease(_flip) : 0) + _swing;

    /// <summary>
    /// Which way "down" is from inside the glass: the way the sand is being pulled, turned into
    /// the glass's own frame.
    /// </summary>
    /// <remarks>
    /// Not simply the angle of the glass. The sand has its own lean, on its own spring, so that
    /// it lags when the glass is yanked sideways and carries on after the glass has stopped —
    /// which is all that sloshing is.
    /// </remarks>
    public Vec GravityInGlass
    {
        get
        {
            var world = new Vec(Math.Sin(_lean), Math.Cos(_lean));
            var (sin, cos) = Math.SinCos(Angle);
            return new Vec(world.X * cos + world.Y * sin, -world.X * sin + world.Y * cos);
        }
    }

    /// <summary>The chamber gravity is currently emptying towards.</summary>
    public int Lower => GravityInGlass.Y >= 0 ? 1 : 0;

    /// <summary>Nothing moving and nothing running: there is no need to draw this sixty times a second.</summary>
    public bool IsQuiet =>
        !Running && !Finished && !IsFlipping && Pour < 0.01 && _grains.Count == 0
        && Math.Abs(_swing) < 0.002 && Math.Abs(_swingSpeed) < 0.02
        && Math.Abs(_lean) < 0.002 && Math.Abs(_leanSpeed) < 0.02;

    /// <summary>
    /// Where a chamber's sand comes up to: the sand is every point whose distance along
    /// <see cref="GravityInGlass"/> is at least this.
    /// </summary>
    public double Level(int chamber)
    {
        var gravity = GravityInGlass;
        var samples = _samples[chamber];
        var count = samples.Length;

        for (var i = 0; i < count; i++) _scratch[i] = samples[i].Dot(gravity);
        Array.Sort(_scratch, 0, count);

        // Just past either end rather than infinity, so an empty chamber still has a floor for
        // the first of the falling sand to pile up on.
        var amount = _amount[chamber];
        if (amount <= 0) return _scratch[count - 1] + 0.004;
        if (amount >= 1) return _scratch[0] - 0.004;

        var at = (1 - amount) * (count - 1);
        var below = (int)Math.Floor(at);
        var above = Math.Min(count - 1, below + 1);
        return _scratch[below] + (_scratch[above] - _scratch[below]) * (at - below);
    }

    /// <summary>What a click means: start or pause — or, with nothing left to run, turn it over.</summary>
    public void Click()
    {
        if (IsFlipping) return;

        if (_amount[_source] <= 0)
        {
            Flip();
            return;
        }

        Finished = false;
        Running = !Running;
    }

    /// <summary>Turn it over. Whatever had run through is what there now is to run.</summary>
    public void Flip()
    {
        if (IsFlipping) return;

        Finished = false;
        Running = false;
        _flip = 0;
    }

    /// <summary>All the sand back where it started, and stopped.</summary>
    public void Reset()
    {
        _amount[_source] = 1;
        _amount[1 - _source] = 0;
        Running = false;
        Finished = false;
    }

    /// <summary>A knock from outside — the edge of the screen, say. Sets the glass swinging.</summary>
    public void Knock(double amount) => _swingSpeed += amount;

    /// <summary>
    /// Move everything on. The sand drains by the real time that has passed, however long that
    /// was; the swinging and sloshing are only ever stepped a little, so a stall cannot throw the
    /// glass across the room.
    /// </summary>
    public void Advance(TimeSpan elapsed, Motion motion = default)
    {
        var real = Math.Max(0, elapsed.TotalSeconds);
        Clock += real;

        Drain(real);
        WatchForShake(motion);

        var left = Math.Min(real, 0.05);
        while (left > 1e-6)
        {
            var step = Math.Min(left, 1.0 / 120);
            Step(step, motion);
            left -= step;
        }
    }

    private void Drain(double seconds)
    {
        if (!Running || IsFlipping) return;

        var other = 1 - _source;
        var moved = Math.Min(_amount[_source], seconds / Math.Max(1, Duration.TotalSeconds));
        _amount[_source] -= moved;
        _amount[other] += moved;

        if (_amount[_source] > 1e-9) return;

        _amount[_source] = 0;
        _amount[other] = 1;
        Running = false;
        Finished = true;
        _finishedFor = 0;
        RanOut?.Invoke();
    }

    private void Step(double dt, Motion motion)
    {
        var accelX = Math.Clamp(motion.AccelX, -160, 160);
        var accelY = Math.Clamp(motion.AccelY, -160, 160);

        // The glass, hung from the hand: pulled to the right, its far end trails to the left.
        const double swingRate = 10, swingDamping = 0.18;
        _swingSpeed += (-swingRate * swingRate * _swing - 2 * swingDamping * swingRate * _swingSpeed
                        + 0.5 * accelX) * dt;
        _swing += _swingSpeed * dt;
        if (Math.Abs(_swing) > 0.7)
        {
            _swing = Math.Sign(_swing) * 0.7;
            _swingSpeed *= -0.3;
        }

        // The sand, which feels the hand's acceleration as a second gravity pulling the other way.
        const double leanRate = 13, leanDamping = 0.22;
        var target = Math.Clamp(Math.Atan2(-accelX, Math.Max(Gravity - accelY, 2)), -1.2, 1.2);
        _leanSpeed += (leanRate * leanRate * (target - _lean) - 2 * leanDamping * leanRate * _leanSpeed) * dt;
        _lean += _leanSpeed * dt;

        if (_flip >= 0)
        {
            _flip += dt / FlipSeconds;
            if (_flip >= 1)
            {
                // Half a turn on, and the two angles look identical, so the rest angle only ever
                // needs to be one of two values.
                _flip = -1;
                _rest = _rest > 1 ? 0 : Math.PI;
                _source = 1 - _source;
                Running = _amount[_source] > 0;
            }
        }

        var pouring = Running && !IsFlipping ? 1.0 : 0.0;
        Pour += (pouring - Pour) * Math.Min(1, dt * 7);

        // Run out and ignored: a little rattle every so often, so it is noticed.
        if (Finished)
        {
            var before = _finishedFor;
            _finishedFor += dt;
            if (Math.Floor(_finishedFor / 2.4) > Math.Floor(before / 2.4))
                _swingSpeed += (Math.Floor(_finishedFor / 2.4) % 2 == 0 ? 1 : -1) * 2.6;
        }

        StepGrains(dt);
    }

    private void StepGrains(double dt)
    {
        if (_grains.Count == 0) return;

        var pull = GravityInGlass * Gravity;

        for (var i = _grains.Count - 1; i >= 0; i--)
        {
            var grain = _grains[i];
            grain.Life -= dt;
            if (grain.Life <= 0)
            {
                _grains.RemoveAt(i);
                continue;
            }

            grain.Velocity += pull * dt;
            var next = grain.Position + grain.Velocity * dt;

            // Off the glass and back, losing most of it. Crude, and nobody can tell.
            if (GlassShape.Contains(grain.Chamber, next)) grain.Position = next;
            else grain.Velocity *= -0.35;

            _grains[i] = grain;
        }
    }

    private void WatchForShake(Motion motion)
    {
        while (_reversals.Count > 0 && Clock - _reversals.Peek() > ShakeWindow) _reversals.Dequeue();

        if (!motion.Held)
        {
            _lastSignX = _lastSignY = 0;
            _reversals.Clear();
            return;
        }

        // Either axis, counted together: nobody shakes anything in a straight line.
        Reversal(motion.VelocityX, ref _lastSignX);
        Reversal(motion.VelocityY, ref _lastSignY);

        if (_reversals.Count < ShakeReversals || Clock < _shakeQuietUntil) return;

        _reversals.Clear();
        _shakeQuietUntil = Clock + 1.2;

        // Thrown up from wherever the sand was, before it is put back: the spray is what covers
        // for the sand changing ends.
        Spray();
        Reset();
        Shaken?.Invoke();
    }

    private void Reversal(double velocity, ref int lastSign)
    {
        if (Math.Abs(velocity) < ShakeSpeed) return;

        var sign = Math.Sign(velocity);
        if (lastSign != 0 && sign != lastSign) _reversals.Enqueue(Clock);
        lastSign = sign;
    }

    private void Spray()
    {
        var gravity = GravityInGlass;

        for (var chamber = 0; chamber < 2; chamber++)
        {
            var samples = _samples[chamber];
            var level = Level(chamber);
            var wanted = (int)(70 * Math.Max(_amount[chamber], 0.25));

            for (var made = 0; made < wanted; made++)
            {
                var from = samples[_random.Next(samples.Length)];

                // From the sand if there is any; a few from anywhere, so a shaken empty end is
                // not conspicuously still.
                if (from.Dot(gravity) < level && made % 4 != 0) continue;

                _grains.Add(new Grain
                {
                    Position = from,
                    Velocity = gravity * -(2 + _random.NextDouble() * 4)
                               + gravity.Perpendicular * ((_random.NextDouble() - 0.5) * 6),
                    Life = 0.5 + _random.NextDouble() * 0.6,
                    Chamber = chamber,
                });
            }
        }
    }

    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
