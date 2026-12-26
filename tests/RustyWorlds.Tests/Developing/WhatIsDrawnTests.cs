using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Developing;

/// <summary>What the overlays of each part of Worlds say is what that part itself goes by.</summary>
public sealed class WhatIsDrawnTests
{
    private const float Seconds = .05f;

    [Fact]
    public void Everyone_here_is_named_with_what_they_do_and_why_they_do_nothing()
    {
        Hamlet game = new() { Alone = Hamlet.Mill };
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1), child = Put(game, "child", 3), miller = Put(game, "guard", 2, place: Hamlet.Mill), far = Put(game, "guard", 70);
        Dictionary<ActorId, string> names = new() { [guard] = "guard", [captain] = "captain", [child] = "child", [miller] = "miller", [far] = "far" };
        Seen seen = new(new PeopleOverlay(game.Roster, who => names[who], who => who == guard ? "at the gate" : null));
        seen.Overlays.Switch("people", true);
        game.Strikes.Begin(guard, "cut", at: captain);
        game.Strikes.Step(Seconds);
        game.Roster.Sleep(captain);
        game.Roster.Hide(child, "indoors");
        game.Roster.Step(game.Roster.Now);
        seen.Draw(place: Hamlet.Gate);
        string[] words = seen.Words("people");
        Assert.Contains("guard, sword at captain, 0.1 of 0.5 s, at the gate", words);
        Assert.Contains("captain, asleep", words);
        Assert.Contains(words, line => line.StartsWith("child, out of sight: indoors"));
        // Somebody on other ground isn't here, whatever their coordinates say.
        Assert.Equal(3, words.Length);
        // Out of the guard's own eyes they would only be in the way.
        seen.Draw(place: Hamlet.Gate, fromWithin: true);
        Assert.Equal(2, seen.Words("people").Length);
        game.Harm.Hurt(guard, new Blow(100, "a fall"));
        seen.Draw(place: Hamlet.Gate);
        Assert.Contains(seen.Words("people"), line => line.StartsWith("guard, d"));
        // The dead aren't asleep as well, though they take no part in the steps either.
        game.Roster.Sleep(guard);
        game.Roster.Step(game.Roster.Now);
        seen.Draw(place: Hamlet.Gate);
        Assert.DoesNotContain(seen.Words("people"), line => line.StartsWith("guard") && line.Contains("asleep"));
    }

    [Fact]
    public void A_blow_is_drawn_as_far_as_it_reaches_and_by_the_moment_it_is_at_and_a_shot_while_it_flies()
    {
        Hamlet game = new();
        ActorId guard = Put(game, "guard", 0);
        Seen seen = new(new BodiesOverlay(game.Roster, game.Strikes));
        seen.Overlays.Switch("bodies", true);
        seen.Draw(place: Hamlet.Gate);
        Assert.NotEmpty(seen.Of("bodies", Ink.Room));
        Assert.Empty(seen.Of("bodies", Ink.Coming));
        game.Strikes.Begin(guard, "sweep");
        List<string> moments = [];
        for (int i = 0; i < 14; i++)
        {
            game.Strikes.Step(Seconds);
            seen.Draw(place: Hamlet.Gate);
            OverlayItem[] coming = seen.Of("bodies", Ink.Coming), meets = seen.Of("bodies", Ink.Refused);
            string now = coming.Length > 0 ? "coming" : meets.Length > 0 ? "meets" : seen.Of("bodies", Ink.Quiet).Length > 0 ? "over" : "none";
            if (moments.LastOrDefault() != now) moments.Add(now);
            Vector3 from = new(0, Hamlet.Person.Height / 2, 0);
            Assert.All(coming.Concat(meets), line => Assert.InRange(Vector3.Distance(from, line.B), 1.999f, 2.001f));
        }
        Assert.Equal(["coming", "meets", "over", "none"], moments);
        game.Strikes.Begin(guard, "shoot");
        for (int i = 0; i < 6; i++) game.Strikes.Step(Seconds);
        Shot shot = Assert.Single(game.Strikes.Shots.ToArray());
        seen.Draw(place: Hamlet.Gate);
        Assert.Contains(seen.Sets["bodies"], one => one.Shape == OverlayShape.WireSphere && one.A == shot.At);
        Assert.Contains($"bow, {shot.Gone:0} of 40 m", seen.Words("bodies"));
    }

    [Fact]
    public void A_thing_is_drawn_with_its_uses_and_whether_a_hand_gets_there()
    {
        Cottage game = new();
        game.Add("chest", new(0, 0, -1), new Lid());
        game.Add("post", new(0, 0, -6), new Tells(Tells.One("sniff")));
        game.Add("table", new(0, 0, -40), new Lid());
        Seen seen = new(new ThingsOverlay(game.Uses, () => game.Player));
        seen.Overlays.Switch("things", true);
        seen.Draw(place: Hamlet.Gate);
        Assert.Equal(["chest: Open", "post"], seen.Words("things"));
        Assert.Equal((1, 1), (seen.Of("things", Ink.Fine).Length, seen.Of("things", Ink.Quiet).Length));
        game.Village.Walls.Add((new(-2, 0, -.55f), new(2, 3, -.5f)));
        seen.Draw(place: Hamlet.Gate);
        Assert.Contains("chest, with something in the way: Open", seen.Words("things"));
        Assert.Single(seen.Of("things", Ink.Refused));
    }

    // A wall across the floor with two doorways, each with a door in it.
    private static readonly Solid[] Wall = [new(new(-20, 0, -.1f), new(-.6f, 3, .1f)), new(new(.6f, 0, -.1f), new(3.4f, 3, .1f)), new(new(4.6f, 0, -.1f), new(20, 3, .1f))];
    private static readonly Vector3 Least = new(-6, -1, -6), Most = new(8, 3, 6);

    [Fact]
    public void A_door_says_whether_the_grid_goes_through_it_and_not_round_by_another() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = new(new Door(1, new(-.6f, 0, -.05f), new(.6f, 2.5f, .05f), Shut: true), new Door(2, new(3.4f, 0, -.05f), new(4.6f, 2.5f, .05f), Shut: false));
        WalkGrid grid = bed.Grid(1, Least, Most, .25, new ShutDoors(doors)), blind = bed.Grid(2, Least, Most, .25);
        WalkGrid? walked = grid;
        Seen seen = new(new DoorsOverlay(doors, () => walked));
        seen.Overlays.Switch("doors", true);
        seen.Draw();
        Assert.Equal(["door 1 shut, no way through", "door 2 open, a way through"], seen.Words("doors"));
        Assert.All(seen.Sets["doors"].Where(one => one.Shape == OverlayShape.Label), one => Assert.Equal(Ink.Fine, one.Color));
        doors.Set(1, false);
        doors.Set(2, true);
        grid.Update();
        seen.Draw();
        Assert.Equal(["door 1 open, a way through", "door 2 shut, no way through"], seen.Words("doors"));
        // A grid that hears nothing of the doors leads through the shut one, and that is wrong.
        walked = blind;
        seen.Draw();
        Assert.Equal((Ink.Fine, Ink.Refused), (seen.Sets["doors"][1].Color, seen.Sets["doors"][3].Color));
        walked = null;
        seen.Draw();
        Assert.Equal("door 1 open, off the grid", seen.Words("doors")[0]);
        TestDoors shutter = new(new Door(3, new(-6, 1.2f, 2), new(-4, 2.2f, 2.1f), Shut: false));
        Seen other = new(new DoorsOverlay(shutter, () => grid));
        other.Overlays.Switch("doors", true);
        other.Draw();
        Assert.Equal(["door 3 open, above the floor"], other.Words("doors"));
    });

    [Fact]
    public void The_grid_is_drawn_as_walkers_have_it_and_read_again_only_when_it_changes() => Bed.Run(Wall, bed =>
    {
        Flood flood = new();
        WalkGrid grid = bed.Grid(1, Least, Most, .5, flood);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        Seen seen = new(new GridOverlay(() => grid, barriers, cells: 8));
        seen.Overlays.Switch("grid", true);
        seen.Draw();
        Assert.All(seen.Of("grid", Ink.Fine), one => Assert.False(grid.Blocks(Cell(grid, one.A))));
        int open = seen.Of("grid", Ink.Fine).Length;
        Assert.Empty(seen.Of("grid", Ink.Refused));
        flood.Rise();
        grid.Update();
        seen.Draw();
        OverlayItem[] closed = seen.Of("grid", Ink.Refused);
        Assert.NotEmpty(closed);
        Assert.All(closed, one => Assert.True(grid.Blocks(Cell(grid, one.A)) && one.A.X < -1, $"{one.A}"));
        Assert.Equal(open, seen.Of("grid", Ink.Fine).Length + closed.Length);
        // A wall that came after the grid was made stands across cells that it joins.
        bed.Add(9, new(0, 0, 3), new Solid(new(-20, 0, .0f), new(20, 3, .04f)));
        seen.Draw(at: new(.6f, 0, 0));
        Assert.Contains(seen.Of("grid", Ink.Refused), one => one.Shape == OverlayShape.Segment && MathF.Min(one.A.Z, one.B.Z) < 3.02f && MathF.Max(one.A.Z, one.B.Z) > 3.02f);
        Assert.DoesNotContain(", 0 ways", seen.Words("grid")[0]);
    });

    private sealed class Flood : IGridCells
    {
        private bool risen;
        public ulong Revision => risen ? 2ul : 1;
        internal void Rise() => risen = true;

        public void AddTo(GridCells cells)
        {
            for (long x = -4; risen && x < -2; x++)
                foreach (GridSupport one in cells.Column(x, 3)) cells.Block(one.Cell);
        }
    }

    private static PlanarNavCell Cell(WalkGrid grid, Vector3 stand)
    {
        (long x, long z) = grid.ColumnAt(stand);
        foreach (GridSupport support in grid.Column(x, z)) if (support.Stand == stand) return support.Cell;
        throw new InvalidOperationException($"Nobody stands at {stand}.");
    }

    [Fact]
    public void A_way_is_drawn_from_whoever_goes_it_to_where_they_are_going_and_kept_by_nobody_while_it_is_off() => Bed.Run(Wall, bed =>
    {
        WalkGrid grid = bed.Grid(1, Least, Most, .25);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules());
        Figure one = new(4, new(-3, 0, 3), Bed.Person), lost = new(5, new(2, 0, 3), Bed.Person);
        Vector3 goal = new(-3, 0, -3), nowhere = new(0, 30, 0);
        ulong step = 0;
        Seen seen = new(new WaysOverlay(() => [(ways, grid)], bed.Engine.Spatial, who => who == 4 ? "keeper" : "lost"));
        Step();
        seen.Overlays.Switch("ways", true);
        // Nobody has taken a step since, so there is nothing to tell yet.
        seen.Draw(steps: 0);
        Assert.Empty(seen.Sets["ways"]);
        Step();
        seen.Draw();
        Assert.Contains(seen.Words("ways"), line => line.StartsWith("keeper: Walk, Reached, "));
        Assert.Contains(seen.Words("ways"), line => line.StartsWith("lost: ") && !line.Contains("cells"));
        OverlayItem[] way = [.. seen.Of("ways", Ink.Asked).Where(item => item.Shape == OverlayShape.Segment)];
        Assert.True(Vector3.Distance(way[0].A, one.Feet) < .2f && Vector3.Distance(way[^1].B, goal) < .2f, $"{way[0].A} {way[^1].B}");
        // It goes through the doorway and not through the wall.
        Assert.Contains(way, line => MathF.Abs(line.A.X) < .6f && MathF.Abs(line.A.Z) < .3f);
        int drawn = seen.Sets["ways"].Length;
        seen.Draw(steps: 0);
        Assert.Equal(drawn, seen.Sets["ways"].Length);
        // A view that flies off in a held world leaves them behind, however long it stays away, and finds them again when it comes back.
        for (int i = 0; i < 25; i++) seen.Draw(steps: 0, at: new(100, 0, 0));
        Assert.Empty(seen.Sets["ways"]);
        seen.Draw(steps: 0);
        Assert.Equal(drawn, seen.Sets["ways"].Length);
        Assert.Contains(seen.Words("ways"), line => line.StartsWith("keeper: Walk, Reached, "));
        // Whoever stands still for a while has no way any more.
        for (int i = 0; i < 25; i++) seen.Draw();
        Assert.Empty(seen.Sets["ways"]);
        seen.Overlays.Switch("ways", false);
        Step();
        seen.Overlays.Switch("ways", true);
        seen.Draw(steps: 0);
        Assert.Empty(seen.Sets["ways"]);

        void Step()
        {
            step++;
            one.Place(ways.Step(one.Walker, new WalkRequest(goal, .1f, Seconds, [1], 4096, step)));
            lost.Place(ways.Step(lost.Walker, new WalkRequest(nowhere, .1f, Seconds, [1], 4096, step) { NoRoute = NoRoute.Wait }));
        }
    });

    private static ActorId Put(Hamlet game, string kind, float ahead, string place = Hamlet.Gate)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(place, new Vector3(0, 0, -ahead)));
        game.Roster.Step(game.Roster.Now);
        return who;
    }
}
