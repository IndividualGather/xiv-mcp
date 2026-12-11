using System.Numerics;
using XivMcp.Maps;

namespace XivMcp.Tests;

public class WalkUnstickTests
{
    private static readonly DateTime T0 = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private static WalkUnstick Watch() => new(TimeSpan.FromSeconds(3), maxJumps: 3);

    [Fact]
    public void A_walk_that_gets_closer_never_jumps()
    {
        var watch = Watch();
        for (var i = 0; i < 40; i++)
            Assert.Equal(WalkStep.Walking, watch.Observe(true, 100 - i, T0.AddSeconds(i)));
        Assert.Equal(0, watch.Jumps);
    }

    [Fact]
    public void No_progress_for_the_window_while_walking_jumps()
    {
        var watch = Watch();
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3f, T0));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 2.9f, T0.AddSeconds(1)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3.1f, T0.AddSeconds(2)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 3f, T0.AddSeconds(3)));
        Assert.Equal(1, watch.Jumps);
        Assert.Equal(TimeSpan.FromSeconds(3), watch.StuckFor(T0.AddSeconds(3)));
    }

    [Fact]
    public void Each_jump_gets_the_window_to_show_progress_then_it_gives_up_after_the_last()
    {
        var watch = Watch();
        watch.Observe(true, 3f, T0);
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 3f, T0.AddSeconds(3)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3f, T0.AddSeconds(5)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 3f, T0.AddSeconds(6)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 3f, T0.AddSeconds(9)));
        Assert.Equal(WalkStep.GiveUp, watch.Observe(true, 3f, T0.AddSeconds(12)));
        Assert.Equal(3, watch.Jumps);
        Assert.Equal(TimeSpan.FromSeconds(12), watch.StuckFor(T0.AddSeconds(12)));
    }

    [Fact]
    public void Progress_after_a_jump_starts_over_so_a_later_obstacle_gets_its_own_jumps()
    {
        var watch = Watch();
        watch.Observe(true, 50f, T0);
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 50f, T0.AddSeconds(3)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 50f, T0.AddSeconds(6)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 40f, T0.AddSeconds(7)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 40f, T0.AddSeconds(10)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 40f, T0.AddSeconds(13)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 40f, T0.AddSeconds(16)));
        Assert.Equal(WalkStep.GiveUp, watch.Observe(true, 40f, T0.AddSeconds(19)));
        Assert.Equal(5, watch.Jumps);
    }

    [Fact]
    public void Jitter_below_half_a_yalm_is_no_progress()
    {
        var watch = Watch();
        watch.Observe(true, 3f, T0);
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 2.7f, T0.AddSeconds(1)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 2.6f, T0.AddSeconds(2)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 2.6f, T0.AddSeconds(3)));
    }

    [Fact]
    public void Not_walking_or_an_unknown_distance_stops_the_clock()
    {
        var watch = Watch();
        watch.Observe(true, 3f, T0);
        // vnavmesh computes a path, the character stands at a vendor, crafts, or no distance is known: none of that is stuck.
        Assert.Equal(WalkStep.Walking, watch.Observe(false, 3f, T0.AddSeconds(2)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3f, T0.AddSeconds(4)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, null, T0.AddSeconds(6)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3f, T0.AddSeconds(7)));
        Assert.Equal(WalkStep.Walking, watch.Observe(true, 3f, T0.AddSeconds(9)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 3f, T0.AddSeconds(10)));
    }

    [Fact]
    public void A_new_walk_after_a_stop_gets_all_its_jumps_again()
    {
        var watch = Watch();
        watch.Observe(true, 3f, T0);
        watch.Observe(true, 3f, T0.AddSeconds(3));
        watch.Observe(true, 3f, T0.AddSeconds(6));
        watch.Observe(true, 3f, T0.AddSeconds(9));
        watch.Observe(false, 3f, T0.AddSeconds(10));
        watch.Observe(true, 30f, T0.AddSeconds(11));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 30f, T0.AddSeconds(14)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 30f, T0.AddSeconds(17)));
        Assert.Equal(WalkStep.Jump, watch.Observe(true, 30f, T0.AddSeconds(20)));
        Assert.Equal(WalkStep.GiveUp, watch.Observe(true, 30f, T0.AddSeconds(23)));
    }

    [Theory]
    [InlineData("Moving to <-58.2132, -29.49734, -52.17065>")]
    [InlineData("Moving to <-58,2132; -29,49734; -52,17065>")]
    public void Reads_the_target_from_Satisfiers_status_in_any_number_format(string status)
    {
        var target = WalkUnstick.TargetIn(status);
        Assert.NotNull(target);
        Assert.Equal(-58.2132f, target.Value.X, 3);
        Assert.Equal(-29.49734f, target.Value.Y, 3);
        Assert.Equal(-52.17065f, target.Value.Z, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Turning in")]
    [InlineData("Moving to <1, 2>")]
    [InlineData("Moving to <a, b, c>")]
    public void A_status_without_a_point_has_no_target(string status) => Assert.Null(WalkUnstick.TargetIn(status));

    [Fact]
    public void The_notes_say_where_for_how_long_and_where_to()
    {
        var at = new Vector3(-58.27f, -29.5f, -55.12f);
        var to = new Vector3(-58.2132f, -29.49734f, -52.17065f);
        Assert.Equal("Stuck at <-58.3, -29.5, -55.1> for 3s while walking to <-58.2, -29.5, -52.2>: jumped (1 of 3).",
                     WalkUnstick.Jumped(at, TimeSpan.FromSeconds(3.2), to, 1, 3));
        Assert.Equal("Stuck at <-58.3, -29.5, -55.1> for 12s while walking: jumped (2 of 3).",
                     WalkUnstick.Jumped(at, TimeSpan.FromSeconds(12), null, 2, 3));
        Assert.Equal("The character is stuck at <-58.3, -29.5, -55.1> while walking to <-58.2, -29.5, -52.2>: no closer in 12s, " +
                     "also after 3 jumps. Move it past the obstacle, then retry.",
                     WalkUnstick.GaveUp(at, TimeSpan.FromSeconds(12), to, 3));
    }
}
