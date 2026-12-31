using System.Globalization;
using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Towns;
using Crossroads.Trade;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Settling;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>What people sit and lie on: every chair, stool, bench, log and bed of Crossroads' towns.</summary>
public sealed class SeatsTests
{
    public static TheoryData<string> Towns => ["old, 0", "old, .4", "old, .9", "old, 1.4", "farm, 0", "farm, .5", "farm, 1.1", "walled 1, .3", "walled 7, .6"];

    /// <summary>One of them, turned so far, because the squares of the grid that people walk by aren't turned with it.</summary>
    private static LaidTown Laid(string which)
    {
        string town = which.Split(", ")[0];
        float turn = float.Parse(which.Split(", ")[1], CultureInfo.InvariantCulture);
        return town switch { "old" => OldVillage.Lay(new(3, 0, -8), turn), "farm" => Farm.Lay(new(8, 0, -5), turn), _ => WalledVillage.Lay(WalledVillageTests.Slope(turn), town[^1] - '0', out _)! };
    }

    [Theory, MemberData(nameof(Towns))]
    public void Under_whoever_sits_or_lies_is_what_the_spot_says_and_there_is_room_for_them(string which)
    {
        LaidTown town = Laid(which);
        List<string> wrong = [];
        List<(string Name, Vector3 At)> all = [];
        foreach (Building building in town.Buildings)
        {
            Box[] boxes = building.Number == Building.OpenAir ? [.. town.Outside] : [.. town.Boxes(town.House(building.Number), ruin: false)];
            foreach (TownSpot spot in town.SpotsIn(building.Number))
            {
                string name = $"{spot.Name} in {building.Name}, {building.Kind}";
                Posture? how = spot.For == Good.Bed || spot.For == Good.GuestBed ? Posture.Lies : spot.For == Good.Seat || spot.For == Good.HomeSeat ? Posture.Sits : null;
                if (spot.Rest?.How != how) wrong.Add($"{name}: {spot.Rest?.How.ToString() ?? "nothing"} and not {how?.ToString() ?? "nothing"}");
                if (spot.Rest is not Rest rest) continue;
                all.Add((name, rest.At));
                Vector3 ahead = Facing.Forward(rest.Yaw), right = new(-ahead.Z, 0, ahead.X);
                if (!Filled(rest.At - Vector3.UnitY * .02f)) wrong.Add($"{name}: nothing is under them");
                if (Filled(rest.At + Vector3.UnitY * .02f)) wrong.Add($"{name}: it is higher than that");
                // Down to the knees and up to the head, or from the head to the feet.
                foreach (Vector3 part in how == Posture.Lies ? (Vector3[])[-ahead * .8f, ahead * .8f] : [Vector3.UnitY * .4f, Vector3.UnitY * .85f, ahead * .45f, ahead * .45f + right * .15f, ahead * .45f - right * .15f, ahead * .4f - Vector3.UnitY * .2f])
                    if (Filled(rest.At + part + Vector3.UnitY * .08f)) wrong.Add($"{name}: something is in the way at {part}");
                if (Vector2.Distance(Flat(rest.At), Flat(spot.At.Feet)) is < .5f or > 1.01f) wrong.Add($"{name}: it isn't beside where one stands");

                bool Filled(Vector3 at) => boxes.Any(box => Inside(box, at));
            }
        }
        for (int i = 0; i < all.Count; i++)
            for (int j = 0; j < i; j++)
                if (Vector3.Distance(all[i].At, all[j].At) < .6f) wrong.Add($"{all[i].Name} and {all[j].Name} are on each other");
        Assert.NotEmpty(all);
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    /// <summary>Furniture leaves room for the way to every spot, so none has to be moved, and one can walk to each. Only whoever stands about in a market may have to make way for stairs.</summary>
    [Theory, MemberData(nameof(Towns))]
    public void No_spot_has_to_be_moved_for_what_stands_beside_it(string which) => TownPlay.Play(Laid(which), game =>
    {
        // A house that is for sale is locked, and nobody gets to anything in it until it is open.
        foreach (Home home in game.Life.Trade.Promised.Homes) if (game.Life.Uses.TryGet(home.Door, out Usable door)) door.Actor.Get<Openable>().Open();
        game.Step(1);
        string[] moved = [.. game.Town.Buildings.SelectMany(building => { Seen(building.Number); return game.Town.LookUpClose(building.Number)!.Where(spot => spot.Named.For != Good.Stand).Where(spot => spot.At is not Spot at || Vector2.Distance(Flat(at.Feet), Flat(spot.Named.At.Feet)) > .02f)
            .Select(spot => $"{building.Name}, {building.Kind}: {spot.Named.Name} from {spot.Named.At.Feet} to {spot.At?.Feet.ToString() ?? "nowhere"}"); })];
        Assert.True(moved.Length == 0, string.Join('\n', moved));

        void Seen(int building)
        {
            for (int i = 0; i < 400 && !game.Town.LookUpClose(building)!.All(spot => spot.Checked); i++) game.Step();
        }
    });

    /// <summary>Whoever is set down where somebody still is comes to stand beside them, and not on the log.</summary>
    [Fact]
    public void Nobody_is_set_down_on_what_others_sit_on() => TownPlay.Play(Farm.Lay(new(8, 0, -5), 1.1f), game =>
    {
        foreach (double hour in (double[])[9, 12.2, 14, 18, 23, 7, 12.2, 23])
        {
            game.Life.PassTo(hour);
            Assert.All(game.Life.People, who => Assert.InRange(game.Of(who).Feet.Y, -.05f, HouseKind.Floor + .05f));
            game.Step(1);
        }
    });

    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    private static bool Inside(Box box, Vector3 at)
    {
        Vector3 off = Vector3.Transform(at - box.Centre, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -box.Turned));
        return MathF.Abs(off.X) < box.Size.X / 2 && MathF.Abs(off.Y) < box.Size.Y / 2 && MathF.Abs(off.Z) < box.Size.Z / 2;
    }

    [Theory, InlineData(12.2, Posture.Sits), InlineData(23, Posture.Lies)]
    public void Whoever_rests_is_pointed_at_there_and_gets_out_of_bed_to_talk_but_not_off_a_chair(double hour, Posture how) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(hour);
        game.Step(1);
        ActorId[] resting = [.. game.Life.People.Where(who => game.Town.RestOf(who)?.How == how)];
        Assert.True(resting.Length > 5, $"Only {resting.Length} of them do.");
        foreach (ActorId who in resting)
        {
            Rest rest = game.Town.RestOf(who)!.Value;
            Vector3 body = rest.At + Vector3.UnitY * (how == Posture.Lies ? .15f : .5f);
            Assert.True(Vector3.Distance(Pointed(who).Middle, body) < .1f, $"{game.Life.NameOf(who)} is pointed at round {Pointed(who).Middle} and rests at {body}.");
        }
        ActorId one = resting[0];
        Vector3 feet = game.Of(one).Feet;
        game.Player = feet + Vector3.Normalize(feet - game.Town.RestOf(one)!.Value.At with { Y = feet.Y }) * 1.2f;
        game.Step(.5);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, game.Life.NameOf(one), "talk"));
        game.Step(.5);
        Assert.Equal(how == Posture.Lies, Vector2.Distance(Flat(Pointed(one).Middle), Flat(feet)) < .05f);
        // The player goes, and they lie down again or go on sitting there. It takes them a while to get up and into bed again.
        game.Player = new(-55, 0, -55);
        game.Step(how == Posture.Lies ? 14 : 3);
        Assert.False(Vector2.Distance(Flat(Pointed(one).Middle), Flat(feet)) < .4f);
        // At work nobody rests.
        game.Life.PassTo(9);
        game.Step(1);
        Assert.All(game.Life.People.Where(who => game.Town.RestOf(who) is null), who => Assert.True(Vector2.Distance(Flat(Pointed(who).Middle), Flat(game.Of(who).Feet)) < .05f));

        Extent Pointed(ActorId who) => new People(game.Life.Roster, new BodySize(.9f, .3f), game.Life.NameOf).TryGet(game.Life.NameOf(who), out Usable usable) ? usable.Placed.Bounds : throw new InvalidOperationException("Nobody is there.");
    });

    [Fact]
    public void They_take_their_time_to_sit_down_and_walk_off_only_once_they_are_up() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(11.98);
        game.Step(1);
        ActorId[] all = [.. game.Life.People];
        // They come to their seats by walking there, and nobody is on one from one step to the next.
        Dictionary<ActorId, int> stood = [];
        HashSet<ActorId> sat = [];
        for (int i = 0; i < 120 / TownPlay.Seconds; i++)
        {
            game.Step();
            foreach (ActorId who in all)
            {
                // Whoever is about the loaf stands where that is.
                if (!game.Life.IsAtPlace(who) || game.Town.RestOf(who)?.How != Posture.Sits || game.Life.Loaf.Wants(who)) continue;
                if (game.Life.RestsOn(who) is null) stood[who] = stood.GetValueOrDefault(who) + 1;
                else sat.Add(who);
            }
        }
        Assert.True(sat.Count > 5, $"Only {sat.Count} of them sit.");
        Assert.All(sat, who => Assert.InRange(stood.GetValueOrDefault(who) * TownPlay.Seconds, .4f, 5));

        // Then they have to go back to work, and stay where their feet are until they are up.
        Vector3[] was = [.. all.Select(who => game.Of(who).Feet)];
        double? called = null;
        double[] left = new double[all.Length];
        for (int i = 0; i < 400 / TownPlay.Seconds && left.Count(at => at > 0) < 4; i++)
        {
            game.Step();
            for (int n = 0; n < all.Length; n++)
            {
                if (!sat.Contains(all[n])) continue;
                if (called is null && !game.Life.IsAtPlace(all[n])) called = game.Life.Clock.Played;
                if (left[n] == 0 && Vector3.Distance(game.Of(all[n]).Feet, was[n]) > .01f) left[n] = game.Life.Clock.Played;
            }
        }
        Assert.NotNull(called);
        Assert.InRange(left.Where(at => at > 0).Min() - called!.Value, 1.2, 2);
    });

    [Fact]
    public void Nobody_is_held_up_by_those_who_sit_already() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(11.98);
        game.Step(1);
        // How long each of them needs for the last three metres to their seat.
        Dictionary<ActorId, double> near = [], took = [];
        for (int i = 0; i < 120 / TownPlay.Seconds; i++)
        {
            game.Step();
            foreach (ActorId who in game.Life.People)
            {
                // The baker takes the loaf from the counter near their seat first, and brings it away.
                if (game.Town.RestOf(who) is not { How: Posture.Sits } rest || took.ContainsKey(who) || game.Life.Loaf.Wants(who)) continue;
                if (game.Life.RestsOn(who) is not null) took[who] = near.TryGetValue(who, out double from) ? game.Life.Clock.Played - from : 0;
                else if (!near.ContainsKey(who) && Vector2.Distance(Flat(game.Of(who).Feet), Flat(rest.At)) < 3) near[who] = game.Life.Clock.Played;
            }
        }
        Assert.True(took.Count(its => its.Value > 0) > 3, $"Only {took.Count(its => its.Value > 0)} of them came and sat down.");
        Assert.All(took, its => Assert.True(its.Value < 9, $"{game.Life.NameOf(its.Key)} needed {its.Value:0.0} s; all: {string.Join(' ', took.Values.Select(at => at.ToString("0.0")))}"));
    });

    [Theory, InlineData(.3), InlineData(1.8), InlineData(4)]
    public void Whoever_is_about_to_sit_down_goes_on_with_it_after_loading(double after) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(11.98);
        game.Step(1);
        ActorId? one = null;
        for (int i = 0; i < 120 / TownPlay.Seconds && one is null; i++)
        {
            game.Step();
            // Those who sit already have been there from the beginning.
            one = game.Life.People.Where(who => game.Life.Save().Life!.Stand.First(its => its.Who == game.Life.NameOf(who)).Sits is { Stage: Settles.Out }).Cast<ActorId?>().FirstOrDefault();
        }
        game.Step(after);
        string name = game.Life.NameOf(one!.Value);
        SitsThere? Sits() => game.Life.Save().Life!.Stand.First(its => its.Who == name).Sits;
        SitsThere before = Sits()!;
        game.Reload();
        game.Step();
        SitsThere now = Sits()!;
        Assert.Equal(before.On, now.On);
        Assert.InRange(now.Stood + (int)now.Stage * 10 + now.Into, before.Stood + (int)before.Stage * 10 + before.Into, 100);
        Assert.InRange(MathF.Abs(now.Into - before.Into), 0, now.Stage == before.Stage ? .1f : 1);
        game.Step(5);
        Assert.NotNull(game.Life.RestsOn(one.Value));
    });
}
