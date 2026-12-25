using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Handling;

public sealed class PointingTests
{
    private readonly Cottage game = new();
    private static readonly Shape Knob = new(new Extent(new(-.05f), new(.05f)));

    /// <summary>Dagger #10105, #9909, #10282: any part of a thing will do, not only its middle or its top.</summary>
    [Fact]
    public void Any_part_of_a_thing_can_be_pointed_at()
    {
        game.Add("counter", new(0, 0, -1.5f), new Shape(new Extent(new(-3, 0, -.4f), new(3, 1, .4f))), 0, new Lid());
        game.Add("hatch", new(0, 0, 1.2f), new Shape(new Extent(new(-.5f, 0, -.5f), new(.5f, .02f, .5f))), 0, new Lid());
        foreach (Vector3 at in new Vector3[] { new(2.6f, .9f, -1.2f), new(-2.6f, .1f, -1.1f), new(0, 1, -1.8f), new(1, .02f, -1.1f) }) Assert.Equal("counter", game.At(at));
        foreach (Vector3 at in new Vector3[] { new(.4f, .02f, .8f), new(-.4f, 0, 1.6f) }) Assert.Equal("hatch", game.At(at));
        Assert.Null(game.At(new(0, 1.65f, -9)));
    }

    [Fact]
    public void Of_two_in_one_line_the_nearer_one_is_meant()
    {
        game.Add("chest", new(0, 0, -2), new Lid());
        game.Add("stool", new(0, 0, -1.2f), new Shape(new Extent(new(-.2f, 0, -.2f), new(.2f, .5f, .2f))), 0, new Lid());
        Assert.Equal("chest", game.At(new(0, .75f, -2)));
        Assert.Equal("stool", game.At(new(0, .3f, -1.2f)));
        Assert.Equal("chest", game.At(new(0, .75f, -2)));
    }

    /// <summary>Dagger #11203, #11349: nobody is talked to through somebody nearer, but between a bat's wings one looks.</summary>
    [Fact]
    public void Someone_nearer_stands_before_whoever_is_behind_them()
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -2.5f)), bat = game.Put("bat", new(0, 1.3f, -1.2f));
        game.Of(keeper).Give(new Tells(Tells.One("talk")));
        Vector3 face = new(.28f, 1.6f, -2.5f);
        Assert.Equal("bat", game.At(face));
        Assert.Empty(game.Pointing.Offered);
        game.Of(bat).Add(new Shape(new Extent(new(-.08f, .1f, -.08f), new(.08f, .5f, .08f)), new Extent(new(-.6f, .4f, -.05f), new(-.2f, .5f, .05f)), new Extent(new(.2f, .4f, -.05f), new(.6f, .5f, .05f))));
        Assert.Equal("keeper", game.At(face));
        Assert.Equal("bat", game.At(new(0, 1.6f, -1.2f)));
        // Dead on the floor it stands in nobody's way.
        game.Village.Harm.Hurt(bat, Blow.Everything("a broom"));
        game.Walk(bat, new(0, 0, -1.2f));
        Assert.Equal("keeper", game.At(new(0, 1.6f, -2.5f)));
    }

    [Fact]
    public void A_little_beside_a_small_thing_will_do_and_a_tremble_does_not_lose_it()
    {
        game.Add("ring", new(0, 1.6f, -1.5f), Knob, 0, new Lid());
        game.Add("key", new(.4f, 1.6f, -1.5f), Knob, 0, new Lid());
        Assert.Equal("ring", game.At(Aside(3, .05f)));
        // From four degrees off the other is nearer to the line, and what they had stays theirs.
        Assert.Equal("ring", game.At(new(.24f, 1.6f, -1.5f)));
        Assert.Equal("key", game.At(new(.4f, 1.6f, -1.5f)));
        Assert.Equal("key", game.At(new(.24f, 1.6f, -1.5f)));
        Assert.Null(game.At(new(-1, 1.6f, -1.5f)));
        Assert.Null(game.At(new(-.4f, 1.6f, -1.5f)));
        // Nothing is kept from before they turned away or were moved.
        Assert.Equal("ring", game.At(Aside(3, .05f)));
        game.Pointing.Forget();
        Assert.Null(game.Pointing.At);
        Assert.Equal("key", game.At(new(.24f, 1.6f, -1.5f)));

        static Vector3 Aside(float degrees, float from) => new(from + MathF.Tan(degrees * MathF.PI / 180) * 1.5f, 1.6f, -1.5f);
    }

    /// <summary>Aim comes before what a thing is, and only between two that are about equally in sight the game says which.</summary>
    [Fact]
    public void Aim_comes_before_kind()
    {
        game.OrderOf = thing => thing.Id == "corpse" ? 5 : 0;
        game.Add("ring", new(-.1f, 1.6f, -1.5f), Knob, 0, new Lid());
        game.Add("corpse", new(.1f, 1.6f, -1.5f), Knob, 0, new Lid());
        Assert.Equal("corpse", game.At(new(-.005f, 1.6f, -1.5f)));
        game.Pointing.Forget();
        Assert.Equal("ring", game.At(new(-.03f, 1.6f, -1.5f)));
        Assert.Equal("ring", game.At(new(-.1f, 1.6f, -1.5f)));
    }

    [Fact]
    public void Walls_and_shut_doors_hide_what_is_behind_them()
    {
        game.Add("chest", new(0, 0, -2), new Lid());
        Vector3 at = new(0, .7f, -2);
        Assert.Equal("chest", game.At(at));
        game.Village.Walls.Add((new(-1, 0, -1), new(1, 3, -.9f)));
        Assert.Null(game.At(at));
        // Through a gap they see a corner of it, and that is enough.
        game.Village.Walls[0] = (new(-.15f, 0, -1), new(1, 3, -.9f));
        Assert.Equal("chest", game.At(new(-.38f, .7f, -1.72f)));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
    }

    /// <summary>What they look straight at is named from a little further than they reach, and says so. What is beside the line isn't.</summary>
    [Fact]
    public void What_is_out_of_reach_is_named_and_not_done()
    {
        game.Add("chest", new(0, 0, -2.6f), new Lid());
        Assert.Equal("chest", game.At(new(0, .5f, -2.6f)));
        Assert.Equal(InHand.TooFar, game.Pointing.InHand);
        Assert.Null(game.At(new(.5f, .5f, -2.6f)));
        game.Add("table", new(0, 0, -5), new Lid());
        game.Things.Remove("chest");
        Assert.Null(game.At(new(0, .5f, -5)));
    }

    /// <summary>
    /// How far beside the line still counts is set for people and for things apart, down to nothing, and from one look to the
    /// next, as when somebody puts the mouse down and takes up a controller. However much it is, a wall hides what is behind it,
    /// and what is out of reach isn't meant.
    /// </summary>
    [Fact]
    public void How_far_beside_will_do_is_set_for_people_and_for_things_apart()
    {
        game.Add("ring", new(0, 1.6f, -1.5f), Knob, 0, new Lid());
        game.Of(game.Put("keeper", new(0, 0, 1.5f))).Give(new Tells(Tells.One("talk")));
        // Twenty degrees beside each of them, and then right at them.
        Vector3 byTheRing = new(-.6f, 1.6f, -1.5f), byTheKeeper = new(-1, 1.6f, 1.5f), atTheRing = new(0, 1.6f, -1.5f), atTheKeeper = new(0, 1.6f, 1.5f);
        PointingHelp much = new() { Beside = MathF.PI / 6, Slip = MathF.PI / 4 }, none = PointingHelp.None;
        foreach ((PointingHelp things, PointingHelp people) in ((PointingHelp, PointingHelp)[])[(none, none), (much, none), (none, much), (much, much), (none, none)])
        {
            game.Pointing.Tuning = new() { Things = things, People = people };
            Assert.Equal((things == much ? "ring" : null, people == much ? "keeper" : null), (game.At(byTheRing), game.At(byTheKeeper)));
            Assert.Equal(("ring", "keeper"), (game.At(atTheRing), game.At(atTheKeeper)));
        }
        game.Pointing.Tuning = new() { Things = much, People = much };
        game.Village.Walls.Add((new(-3, 0, -1.1f), new(3, 3, -1)));
        Assert.Null(game.At(byTheRing));
        game.Village.Walls.Clear();
        Assert.Equal("ring", game.At(byTheRing));
        game.Walk(game.Player, new(0, 0, 1));
        Assert.Null(game.At(byTheRing));
        Assert.Throws<ArgumentException>(() => game.Pointing.Tuning = new() { Things = new() { Beside = 1, Slip = .5f } });
        Assert.Throws<ArgumentException>(() => new Pointing(game.Uses, game.Player, new() { People = new() { Beside = -1 } }));
    }

    /// <summary>On the real Engine, with a thousand things about, wherever they point: at something, beside it, or at nothing.</summary>
    [Fact]
    public void An_ordinary_step_while_pointing_allocates_nothing() => Bed.Run([new(new(-6, 0, -5), new(6, 3, -4.8f))], bed =>
    {
        Cottage game = new(new Barriers(bed.Engine.Spatial, bed.Session));
        for (int i = 0; i < 1000; i++) game.Add($"barrel-{i}", new(i % 40 * 3 + 5, 0, -2 - i / 40 * 3), new Lid());
        game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick")));
        game.Add("ring", new(-.1f, 1.6f, -1.5f), Knob, 0, new Lid());
        game.Add("key", new(.1f, 1.6f, -1.5f), Knob, 0, new Lid());
        game.Of(game.Put("keeper", new(1, 0, -1))).Give(new Tells(Tells.One("talk")));

        Assert.Equal(0, Each(new(0, .5f, -1), "chest"));
        Assert.Equal(0, Each(new(1, 1.2f, -1), "keeper"));
        Assert.Equal(0, Each(new(0, 1.6f, 9), null));
        Assert.Equal(0, Each(new(-.03f, 1.6f, -1.5f), "ring"));

        long Each(Vector3 at, string? thing)
        {
            Assert.Equal(thing, game.At(at));
            game.Uses.Step(Cottage.Seconds);
            return Bytes(() =>
            {
                game.Pointing.Look(game.Gaze);
                game.Uses.Step(Cottage.Seconds);
            });
        }

        // The least that any of many steps took: .NET counts a thread's bytes by the block, and other tests share its collector.
        static long Bytes(Action step)
        {
            for (int i = 0; i < 50; i++) step();
            long least = long.MaxValue;
            for (int i = 0; i < 200; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                step();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }
    });
}
