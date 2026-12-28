using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>An enemy's blow at you, without a roster: how he turns, commits himself, comes in, and where it counts.</summary>
public sealed class LungeTests
{
    private static readonly BodySize Man = new(.3f, 1.8f);
    private static readonly TurnValues Calm = new(60, .6f, 150, .25f);
    private static readonly StruckAt Inside = StruckAt.SeenFromInside, Outside = StruckAt.SeenFromOutside;

    private static readonly Lunge Above = new(new(.4f, .12f, .6f) { Holds = .48f }, new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 }, new(1.4f, 2.2f) { ToSide = .35f }, Calm)
    {
        ComesTo = 1.8f, ComesAtMost = 1.5f,
    };

    private static readonly Lunge Side = Above with { Path = new(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), 125, 12), Curve = new(1.4f, 2) { From = SwingsFrom.Right, Leads = 16, OutAt = .6f } };

    // Jaws that leap.
    private static readonly Lunge Bite = Above with { Path = new(new(0, .22f, .1f), new(0, .3f, .26f), 0, 0), Curve = new(.4f, 1.4f) { ToSide = .3f }, ComesTo = 1, Leaps = 1.1f };

    /// <summary>One who strikes at somebody and is moved by whoever has the body, as a game does it. He faces -Z, and stands at nothing.</summary>
    private sealed class He(Lunge lunge, StruckAt at)
    {
        internal readonly Doing Doing = new();
        internal readonly Lunging Lunging = new();
        internal Striker Stands = new(default, 0);
        internal Vector3 You = new(0, 0, -2.4f), Going;
        internal LungeNear? Met;
        internal float? Committed, MetAt;
        internal float Wall = float.PositiveInfinity;

        internal float HitsAt => lunge.TimesFor(at).HitsAt;

        internal void Begins()
        {
            Doing.Begin(lunge.TimesFor(at));
            Lunging.Begins(lunge);
        }

        internal void Goes(float seconds)
        {
            while (seconds > 1e-6f)
            {
                float piece = MathF.Min(seconds, Lunging.Until(Doing));
                DoingStep step = Doing.Step(piece);
                piece -= step.Left;
                seconds -= piece;
                You += Going * piece;
                LungeStep goes = Lunging.Goes(piece, Doing, Stands, new LungeTarget(You, Going));
                if (goes.Commits) Committed = Doing.Into;
                Vector3 feet = Stands.Feet + goes.By + Doing.Goes();
                Stands = new(feet with { Z = MathF.Max(feet.Z, -Wall) }, goes.Yaw, goes.Rise);
                if (Met is null && Doing.Is == DoingIs.Strike && lunge.Near(Doing.IntoStrike, Stands, You, Man, at) is { Meets: true } near) (Met, MetAt) = (near, Doing.Into);
                if (step.Hits) Doing.Next();
            }
        }
    }

    private static He Strikes(Lunge lunge, StruckAt at, float step = 1f / 60, Action<He>? each = null)
    {
        He he = new(lunge, at);
        he.Begins();
        float whole = he.HitsAt + .1f;
        for (float gone = 0; gone < whole; gone += step)
        {
            each?.Invoke(he);
            he.Goes(step);
        }
        return he;
    }

    [Fact]
    public void Who_stands_still_is_met_a_moment_before_the_hit_point_by_either_blow()
    {
        foreach (Lunge lunge in (Lunge[])[Above, Side])
        {
            He he = Strikes(lunge, Inside);
            Assert.NotNull(he.Met);
            Assert.InRange(he.MetAt!.Value, he.HitsAt - .08f, he.HitsAt);
            // He has come in as far as the blow brings him, and no further.
            Assert.Equal(-.6f, he.Stands.Feet.Z, .01f);
        }
    }

    [Theory]
    [InlineData(1f / 240)]
    [InlineData(1f / 60)]
    [InlineData(1f / 7)]
    [InlineData(2f)]
    public void A_long_step_comes_to_the_same_as_many_short_ones(float step)
    {
        He he = Strikes(Above, Inside, step), like = Strikes(Above, Inside);
        Assert.Equal(like.MetAt!.Value, he.MetAt!.Value, .003f);
        Assert.Equal(like.Committed!.Value, he.Committed!.Value, .0001f);
    }

    /// <summary>From outside the blade itself has to cross a body, and so he would have to come nearer.</summary>
    [Fact]
    public void For_one_who_is_seen_from_outside_there_is_no_smear()
    {
        Assert.Null(Strikes(Above, Outside).Met);
        Assert.True(Strikes(Above with { ComesTo = 1.3f }, Outside).Met is { ByTheBlade: true });
    }

    /// <summary>The time belongs to whoever is struck at: where the blow would leave them less, the arm stays back for longer.</summary>
    [Fact]
    public void There_is_always_time_to_get_away()
    {
        Lunge late = Above with { Times = Above.Times with { Holds = 0 }, Turns = Calm with { Until = 1.3f } };
        BlowTimes inside = late.TimesFor(Inside);
        Assert.Equal(.37f, inside.Back + inside.Holds + .35f * .12f - inside.CommitsAt, .0001f);
        Assert.True(late.TimesFor(Outside).Holds < inside.Holds);
        // One that leaves enough is as the blow has it.
        Assert.Equal(.48f, Above.TimesFor(Inside).Holds);
    }

    [Fact]
    public void Nobody_turns_once_they_have_committed_themselves()
    {
        float? yaw = null;
        He he = Strikes(Above, Inside, each: he =>
        {
            he.Going = Vector3.UnitX * 3;
            if (he.Committed is not null) Assert.Equal(yaw ??= he.Stands.Yaw, he.Stands.Yaw);
        });
        Assert.True(yaw > .02f, $"{yaw}");
        Assert.Null(he.Met);
    }

    [Fact]
    public void They_turn_no_faster_than_their_values_have_it_and_stop_in_time()
    {
        Lunging turner = new();
        float yaw = 0, fastest = 0;
        for (int i = 0; i < 300; i++)
        {
            (float next, _) = turner.Between(yaw, 2, Calm, 1f / 60);
            fastest = MathF.Max(fastest, (next - yaw) * 60 * 180 / MathF.PI);
            Assert.True(next <= 2.03f, $"{next}");
            yaw = next;
        }
        Assert.InRange(fastest, 140, 150.01f);
        Assert.Equal(2, yaw, .001f);
    }

    /// <summary>What he aims at: where you are, or where you would be at the hit point if you just went on.</summary>
    [Fact]
    public void Who_walks_on_is_met_by_one_who_aims_ahead()
    {
        Lunge fast = Above with { Turns = new(720, 1, 720, 0) };
        Assert.Null(Strikes(fast, Inside, each: Walks).Met);
        Assert.NotNull(Strikes(fast with { AimsAhead = 1 }, Inside, each: Walks).Met);

        static void Walks(He he) => he.Going = Vector3.UnitX * 1.5f;
    }

    /// <summary>It is asked from where he really is. What a wall held back isn't there, and what you see is that he struck short.</summary>
    [Fact]
    public void Who_is_stopped_by_a_wall_strikes_from_there()
    {
        He he = Strikes(Above, Inside, each: he => he.Wall = .1f);
        Assert.Equal(-.1f, he.Stands.Feet.Z, .0001f);
        Assert.Null(he.Met);
    }

    [Fact]
    public void Who_is_pushed_back_does_not_make_up_for_it_while_that_lasts()
    {
        bool pushed = false;
        He he = Strikes(Above, Inside, each: he =>
        {
            if (pushed || he.Committed is null) return;
            pushed = true;
            he.Doing.Takes(HitDoes.Jolt, Vector3.UnitZ * .3f, new() { Pushed = .15f });
            he.Goes(1f / 60);
            Assert.True(he.Stands.Feet.Z > 0);
        });
        Assert.True(pushed);
    }

    /// <summary>The lane and the smear have an upper and a lower end, and a slope or a step between the two is no wall.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(2.5f, false)]
    [InlineData(-2.5f, false)]
    [InlineData(.5f, true)]
    [InlineData(-.5f, true)]
    public void Who_stands_far_above_or_below_is_not_met(float up, bool meets)
    {
        foreach (Lunge lunge in (Lunge[])[Above, Side]) Assert.Equal(meets, lunge.Near(1, new(default, 0), new(0, up, -1.8f), Man, Inside).Meets);
    }

    [Fact]
    public void A_game_can_say_how_high_a_blow_counts()
    {
        Lunge high = Above with { Curve = Above.Curve with { Low = 1.9f, High = 3 } };
        Assert.False(high.Near(1, new(default, 0), new(0, 0, -1.8f), Man, Inside).Meets);
        Assert.True(high.Near(1, new(default, 0), new(0, .5f, -1.8f), Man, Inside).Meets);
    }

    [Fact]
    public void A_leap_reaches_as_much_higher_as_it_carries_them()
    {
        Vector3 ledge = new(0, 1.2f, -1);
        Assert.False(Bite.Near(1, new(default, 0), ledge, Man, Inside).Meets);
        Assert.True(Bite.Near(1, new(default, 0, 1.1f), ledge, Man, Inside).Meets);
        He he = Strikes(Bite, Inside, each: he => he.You = he.You with { Y = 1.2f });
        Assert.NotNull(he.Met);
        Assert.Equal(1.1f, he.Lunging.Rise, .001f);
        for (int i = 0; i < 30; i++) he.Lunging.ComesDown(1f / 60);
        Assert.Equal(0, he.Lunging.Rise);
    }

    /// <summary>A swing goes round with its blade, so whoever steps into it is met sooner, and from the other side it is the same, mirrored.</summary>
    [Fact]
    public void A_swing_meets_sooner_whoever_steps_into_it()
    {
        foreach (int side in (int[])[1, -1])
        {
            Lunge swing = side == 1 ? Side : Side with { Path = new(new(-.62f, 1.4f, -.1f), new(-.05f, 1.3f, .5f), -125, 12), Curve = Side.Curve with { From = SwingsFrom.Left } };
            float? ahead = First(0, 1.8f), into = First(1.2f, 1.5f), with = First(-1.1f, 1.7f);
            Assert.True(into < ahead, $"{into} {ahead}");
            Assert.Null(with);

            float? First(float toward, float far)
            {
                for (float into = 0; into <= 1; into += .002f)
                    if (swing.Near(into, new(default, 0), new(toward * side, 0, -far), Man, Inside).Meets) return into;
                return null;
            }
        }
    }

    [Fact]
    public void A_lane_asks_for_the_middle_and_the_blade_for_any_part()
    {
        LungeNear beside = Above.Near(1, new(default, 0), new(.4f, 0, -1.9f), Man, Inside);
        Assert.False(beside.Meets);
        Assert.Equal((1.9f, .4f), (beside.Ahead, MathF.Round(beside.Aside, 4)));
        Assert.True(Above.Near(1, new(default, 0), new(.34f, 0, -1.9f), Man, Inside) is { Meets: true, ByTheBlade: false });
        // So near that the drawn weapon itself touches a shoulder. That needs no lane.
        Assert.True(Above.Near(1, new(default, 0), new(-.2f, 0, -1.2f), Man, Outside) is { Meets: true, ByTheBlade: true });
    }

    /// <summary>Whoever strikes at nobody goes nowhere and turns nowhere.</summary>
    [Fact]
    public void A_blow_at_nobody_goes_the_way_they_face()
    {
        Doing doing = new();
        Lunging lunging = new();
        doing.Begin(Above.TimesFor(Outside));
        lunging.Begins(Above);
        while (doing.IsUnderWay)
        {
            LungeStep goes = lunging.Goes(1f / 60, doing, new(default, 1), null);
            Assert.Equal((1, Vector3.Zero), (goes.Yaw, goes.By));
            doing.Step(1f / 60);
        }
    }

    [Fact]
    public void Nothing_is_left_of_one_who_stops()
    {
        He he = new(Bite, Inside);
        he.Begins();
        he.Goes(.95f);
        Assert.True(he.Lunging.IsCommitted && he.Lunging.Rise > 0);
        he.Lunging.Stops();
        he.Doing.Stops();
        Assert.Equal((false, 0, 0, null), (he.Lunging.IsCommitted, he.Lunging.Rise, he.Lunging.Spin, he.Lunging.Lunge));
        Assert.Equal(default, he.Lunging.Goes(.1f, he.Doing, he.Stands, new LungeTarget(he.You)).By);
    }

    /// <summary>It is asked in every piece of every strike, so it makes nothing.</summary>
    [Fact]
    public void Asking_allocates_nothing()
    {
        He he = new(Side, Inside);
        he.Begins();
        he.Goes(1.5f);
        int met = 0;
        // The least of five, for the runtime may make something of its own meanwhile.
        long least = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = round * 200; i < (round + 1) * 200; i++)
            {
                if (Side.Near(i / 1000f, he.Stands, he.You, Man, Inside).Meets) met++;
                he.Lunging.Goes(.001f, he.Doing, he.Stands, new LungeTarget(he.You));
            }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
        Assert.True(met > 0);
    }
}
