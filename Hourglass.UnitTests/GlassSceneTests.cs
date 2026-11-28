using Hourglass;

namespace Hourglass.UnitTests;

public class GlassSceneTests
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    private static GlassScene Fresh() => new(seed: 7);

    private static void Run(GlassScene scene, TimeSpan time, Motion motion = default)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += Frame) scene.Advance(Frame, motion);
    }

    [Fact]
    public void A_fresh_glass_is_a_full_pomodoro_and_is_not_running()
    {
        var scene = Fresh();

        Assert.Equal(TimeSpan.FromMinutes(25), scene.Remaining);
        Assert.False(scene.Running);
        Assert.True(scene.IsQuiet);
    }

    [Fact]
    public void Nothing_drains_until_it_is_clicked()
    {
        var scene = Fresh();

        scene.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(TimeSpan.FromMinutes(25), scene.Remaining);
    }

    [Fact]
    public void A_click_starts_it_and_another_pauses_it()
    {
        var scene = Fresh();

        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(5));
        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(5));

        Assert.False(scene.Running);
        Assert.Equal(20, scene.Remaining.TotalMinutes, 3);
    }

    [Fact]
    public void The_sand_drains_by_real_time_even_across_a_long_stall()
    {
        var scene = Fresh();
        scene.Click();

        // One enormous frame, as after the machine has been asleep.
        scene.Advance(TimeSpan.FromMinutes(12));

        Assert.Equal(13, scene.Remaining.TotalMinutes, 3);
        Assert.Equal(1, scene.Amount(0) + scene.Amount(1), 9);
    }

    [Fact]
    public void Running_out_stops_it_and_says_so_once()
    {
        var scene = Fresh();
        var rang = 0;
        scene.RanOut += () => rang++;
        scene.Click();

        scene.Advance(TimeSpan.FromMinutes(26));
        scene.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, rang);
        Assert.True(scene.Finished);
        Assert.False(scene.Running);
        Assert.Equal(TimeSpan.Zero, scene.Remaining);
    }

    [Fact]
    public void Turning_it_over_part_way_gives_back_the_time_that_had_run()
    {
        var scene = Fresh();
        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(10));

        scene.Flip();
        Run(scene, TimeSpan.FromSeconds(1));

        Assert.False(scene.IsFlipping);
        Assert.True(scene.Running);
        Assert.Equal(1, scene.Source);
        Assert.Equal(10, scene.Remaining.TotalMinutes, 1);
    }

    [Fact]
    public void A_click_on_a_glass_that_has_run_out_turns_it_over_and_starts_again()
    {
        var scene = Fresh();
        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(26));

        scene.Click();
        Run(scene, TimeSpan.FromSeconds(1));

        Assert.False(scene.Finished);
        Assert.True(scene.Running);
        Assert.Equal(25, scene.Remaining.TotalMinutes, 1);
    }

    [Fact]
    public void Shaking_it_puts_the_sand_back_and_stops_it()
    {
        var scene = Fresh();
        var shaken = 0;
        scene.Shaken += () => shaken++;
        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(10));

        // Back and forth, hard, five frames each way.
        for (var i = 0; i < 60; i++)
        {
            var direction = i / 5 % 2 == 0 ? 1 : -1;
            scene.Advance(Frame, new Motion(direction * 9, 0, 0, 0, Held: true));
        }

        Assert.Equal(1, shaken);
        Assert.False(scene.Running);
        Assert.Equal(25, scene.Remaining.TotalMinutes, 3);
        Assert.NotEmpty(scene.Grains);
    }

    [Fact]
    public void Being_carried_somewhere_briskly_is_not_a_shake()
    {
        var scene = Fresh();
        var shaken = 0;
        scene.Shaken += () => shaken++;

        // One way, then back: two changes of mind, not four.
        Run(scene, TimeSpan.FromSeconds(0.3), new Motion(9, 0, 0, 0, Held: true));
        Run(scene, TimeSpan.FromSeconds(0.3), new Motion(-9, 0, 0, 0, Held: true));
        Run(scene, TimeSpan.FromSeconds(0.3), new Motion(9, 0, 0, 0, Held: true));

        Assert.Equal(0, shaken);
    }

    [Fact]
    public void The_loose_grains_settle_and_the_glass_goes_quiet_again()
    {
        var scene = Fresh();
        for (var i = 0; i < 60; i++)
            scene.Advance(Frame, new Motion(i / 5 % 2 == 0 ? 9 : -9, 0, 60, 0, Held: true));

        Run(scene, TimeSpan.FromSeconds(8));

        Assert.Empty(scene.Grains);
        Assert.True(scene.IsQuiet);
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(0.5)]
    [InlineData(0.8)]
    public void The_level_leaves_the_right_share_of_the_chamber_under_the_sand(double share)
    {
        var scene = Fresh();
        scene.Click();
        scene.Advance(TimeSpan.FromMinutes(25 * share));

        // The lower chamber has taken that share, so that share of its points are beneath the
        // surface, measured along gravity.
        var level = scene.Level(1);
        var gravity = scene.GravityInGlass;
        var points = GlassShape.Samples(1);
        var under = points.Count(point => point.Dot(gravity) >= level);

        // To within a row of points: upright, a whole row shares one height and goes under together.
        Assert.InRange((double)under / points.Length, share - 0.03, share + 0.03);
    }

    [Fact]
    public void Upright_the_sand_falls_towards_the_second_chamber_and_turned_over_towards_the_first()
    {
        var scene = Fresh();
        Assert.Equal(1, scene.Lower);

        scene.Flip();
        Run(scene, TimeSpan.FromSeconds(3));

        Assert.Equal(0, scene.Lower);
    }

    [Fact]
    public void A_sideways_yank_swings_the_glass_and_it_comes_back_to_rest()
    {
        var scene = Fresh();

        Run(scene, TimeSpan.FromSeconds(0.2), new Motion(0, 0, 60, 0, Held: true));
        Assert.True(Math.Abs(scene.Angle) > 0.05);

        Run(scene, TimeSpan.FromSeconds(8));
        Assert.Equal(0, scene.Angle, 2);
    }
}

public class GlassShapeTests
{
    [Fact]
    public void The_neck_is_narrow_and_the_cap_end_is_wide()
    {
        Assert.Equal(GlassShape.NeckHalfWidth, GlassShape.HalfWidth(1), 9);
        Assert.Equal(GlassShape.MaxHalfWidth, GlassShape.HalfWidth(0), 9);
    }

    [Fact]
    public void A_chamber_only_contains_its_own_side_of_the_neck()
    {
        Assert.True(GlassShape.Contains(0, new Vec(0, -0.5)));
        Assert.False(GlassShape.Contains(1, new Vec(0, -0.5)));
        Assert.False(GlassShape.Contains(0, new Vec(0.3, -0.05)));
        Assert.False(GlassShape.Contains(0, new Vec(0, -0.95)));
    }

    [Fact]
    public void The_two_chambers_are_mirror_images()
    {
        var top = GlassShape.Samples(0);
        var bottom = GlassShape.Samples(1);

        Assert.Equal(top.Length, bottom.Length);
        Assert.All(top, point => Assert.True(GlassShape.Contains(1, new Vec(point.X, -point.Y))));
    }
}
