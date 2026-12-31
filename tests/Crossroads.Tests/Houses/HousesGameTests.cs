using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Houses;
using Crossroads.Saving;
using RustyWorlds.Containers;
using RustyWorlds.Lasting;

namespace Crossroads.Tests.Houses;

/// <summary>The two houses while nobody is near, and with a stand-in for the fire that burns near the player.</summary>
public sealed class HousesGameTests
{
    private static readonly Vector3 There = new(0, 0, 4), Away = new(0, 0, 200);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_house_burns_down_far_away_the_same_in_one_piece_in_six_and_with_a_save_between(int neighbours)
    {
        string[] first = Burn(1, saves: false), six = Burn(6, saves: false), saved = Burn(6, saves: true);
        Assert.Equal(neighbours > 0, first.Any(line => line.Contains(" out ", StringComparison.Ordinal)));
        if (neighbours == 0) Assert.Contains(first, line => line.EndsWith("burnt left's roof back", StringComparison.Ordinal));
        Assert.Equal(first, six);
        Assert.Equal(first, saved);

        string[] Burn(int pieces, bool saves)
        {
            HousesGame game = new(helpers: Helper.Two[..neighbours]);
            game.Light(game.SiteOf(0).Part(HouseMap.Back));
            List<string> told = [];
            for (int i = 0; i < pieces; i++)
            {
                long before = game.Happenings.Count;
                game.Pass(1800d / pieces);
                List<RustyWorlds.Playing.Happening> since = [];
                game.Happenings.Since(before, since);
                told.AddRange(since.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.At:0.0000} {one.What} {one.With}")));
                if (saves) game = new(saved: Again(game.Save(Away, 0)), helpers: Helper.Two[..neighbours]);
            }
            return [.. told, .. game.Houses.Select(house => house.Written()), $"{game.Letter} {game.LetterSince:0.0000}"];
        }
    }

    [Fact]
    public void The_list_and_the_cubes_say_the_same_of_every_part_whenever_one_looks()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            HousesGame game = new(far: new(Beside: .2, Down: .2, Over: .3), seed: seed);
            game.Bomb(game.SiteOf(1).Part(HouseMap.Front));
            for (int i = 0; i < 60; i++)
            {
                game.Pass(20);
                foreach (Site site in game.Sites.All)
                    foreach (SitePart part in site.Parts)
                    {
                        Assert.Equal(part.Left, game.Houses[site == game.Sites.All[0] ? 0 : 1].StateOf(HousesGame.PartOf(part)));
                        Assert.True(part.Left == Left.Gone || part.IsHeld, $"{part} stands on nothing");
                    }
            }
        }
    }

    [Fact]
    public void The_letter_is_lost_at_the_moment_its_drawer_goes_unless_somebody_has_it()
    {
        HousesGame game = new();
        game.Light(game.SiteOf(0).Part(HouseMap.UpperBack));
        game.Pass(1800);
        Assert.True(game.Letter == LetterIs.Burnt, $"{game.Letter} at {game.LetterSince}: {string.Join("; ", game.Happenings.Last.Select(one => $"{one.At:0} {one.What} {one.With}"))}");
        Assert.InRange(game.LetterSince, 1, 1799);
        Assert.False(game.TakeLetter());

        game = new();
        Assert.True(game.TakeLetter());
        game.Light(game.SiteOf(0).Part(HouseMap.UpperBack));
        game.Pass(1800);
        Assert.Equal(LetterIs.WithYou, game.Letter);

        // What holds the drawer up is blown away twice, and nothing has burnt there.
        game = new();
        game.Bomb(game.SiteOf(0).Part(HouseMap.Back));
        game.Bomb(game.SiteOf(0).Part(HouseMap.Back));
        game.Pass(4);
        Assert.Equal((LetterIs.Broken, HousesGame.Fuse), (game.Letter, game.LetterSince));
    }

    /// <summary>The roof of the left house burns, and the way up is free. The weaver brings the letter next door, and there it burns when the fire has come over, and not before.</summary>
    [Fact]
    public void A_neighbour_brings_the_letter_next_door_and_it_burns_where_it_is_then()
    {
        // Water does nothing here, and the fire goes over late.
        HousesGame game = new(far: new(Douses: 0, Down: 1e6, Over: 1e6, Under: 1e6), helpers: Helper.Two);
        game.Light(game.SiteOf(0).Part(HouseMap.RoofBack));
        // By now they are inside, on the stair.
        game.Pass(100);
        Assert.Equal((LetterIs.InItsDrawer, 0), (game.Letter, game.LetterIn));
        Assert.Equal([0], game.Neighbours.Seen().Select(one => one.Who));
        game = new(far: game.Far, saved: Again(game.Save(Away, 0)), helpers: Helper.Two);
        game.Pass(60);
        Assert.Equal((LetterIs.InItsDrawer, 1), (game.Letter, game.LetterIn));
        Assert.Equal(["brought left's upper back weaver", "hidden right's upper back "], Told(game).Where(one => one.What is HousesGame.Brought or HousesGame.Hidden).Select(one => $"{one.What} {one.With} {one.By}"));
        game.Pass(1800);
        Assert.Equal(LetterIs.InItsDrawer, game.Letter);

        // Now the way up burns, or they would bring it back.
        game.Light(game.SiteOf(1).Part(HouseMap.Stair));
        double lit = game.Clock.Now;
        game.Pass(1800);
        Assert.Equal((LetterIs.Burnt, 1), (game.Letter, game.LetterIn));
        Assert.InRange(game.LetterSince, lit + 10, lit + 1800);
        Assert.Equal("right's upper back", Told(game).Single(one => one.What == HousesGame.Lost).With);
    }

    /// <summary>Whoever asks later learns who had the letter, in which drawer it burned and when, also after a load. A quest needs no more than that.</summary>
    [Fact]
    public void The_letters_history_says_who_had_it_and_where_and_when_it_burned()
    {
        HousesGame game = new(far: new(Douses: 0, Down: 1e6, Over: 1e6, Under: 1e6), helpers: Helper.Two);
        game.Light(game.SiteOf(0).Part(HouseMap.RoofBack));
        while (game.Letter == LetterIs.InItsDrawer) game.Pass(1);
        // It is in the weaver's hands while the game is saved.
        Assert.Equal(LetterIs.WithANeighbour, game.Letter);
        Load();
        game.Pass(60);
        Load();
        game.Light(game.SiteOf(1).Part(HouseMap.Stair));
        game.Pass(1800);
        double lost = Told(game).Single(one => one.What == HousesGame.Lost).At;
        Load();
        IReadOnlyList<Happened> lines = game.TheLetter.Contents.Histories!.Of(TheLetter.Name)!.Lines;
        Assert.Equal(["lies: the drawer upstairs in the left house", "brought: the weaver by the weaver", "hidden: the drawer upstairs in the right house by the weaver", "burnt: the drawer upstairs in the right house, a fire in the right house"],
            lines.Select(line => $"{line.What}: {line.InName}{(line.ByName is null ? "" : $" by {line.ByName}")}{(line.Because is null ? "" : $", {line.Because}")}"));
        Assert.Equal((lost, true), (lines[^1].At, lines[^1].IsEnd));
        // The first two were in the left house, and the last two in the right.
        Assert.Equal([true, true, false, false], lines.Select(line => line.Where!.Value.Feet.X < 0));
        Assert.Equal((LetterIs.Burnt, 1, lost), (game.Letter, game.LetterIn, game.LetterSince));

        void Load() => game = new(far: game.Far, saved: Again(game.Save(Away, 0)), helpers: Helper.Two);
    }

    /// <summary>With you it outlasts both houses, and after a load you still have it.</summary>
    [Fact]
    public void A_letter_that_you_took_is_still_yours_when_both_drawers_have_burnt()
    {
        HousesGame game = new();
        Assert.True(game.TakeLetter(new(-5, 3, -6)));
        foreach (Site site in game.Sites.All) game.Light(site.Part(HouseMap.UpperBack));
        game.Pass(1800);
        game = new(saved: Again(game.Save(Away, 0)));
        Assert.Equal((LetterIs.WithYou, 0d), (game.Letter, game.LetterSince));
        Assert.Equal(["lies the drawer upstairs in the left house", "taken you"], game.TheLetter.History.Lines.Select(line => $"{line.What} {line.InName}"));
        Assert.Equal(new Vector3(-5, 3, -6), game.TheLetter.History.Last.Where?.Feet);
        Assert.False(game.TakeLetter());
    }

    /// <summary>A bomb goes off beside the player, and in that very step they save and load, or rest, or walk off. The neighbours have seen it all the same, and come once and at the same time.</summary>
    [Theory]
    [InlineData("save", false)]
    [InlineData("save", true)]
    [InlineData("rest", false)]
    [InlineData("leave", false)]
    public void The_neighbours_come_when_the_bomb_goes_off_whatever_the_player_does_in_that_step(string does, bool rains)
    {
        string[] usual = Errands("stay", rains);
        Assert.Equal(["hurries 0 3.00", "hurries 1 3.00"], usual);
        Assert.Equal(usual, Errands(does, rains));

        static string[] Errands(string does, bool rains)
        {
            HousesGame game = new(new StandIn(), helpers: Helper.Two) { Rains = rains };
            game.Step(.5, There);
            game.Bomb(game.SiteOf(0).Part(HouseMap.Front));
            double gone = game.Clock.Now + HousesGame.Fuse;
            while (game.Clock.Now < gone) game.Step(.5, There);
            Assert.True(game.Burns(game.SiteOf(0).Part(HouseMap.Front)));
            if (does == "save") game = new(new StandIn(), saved: Again(game.Save(There, 0)), helpers: Helper.Two);
            if (does == "rest") game.Pass(1);
            else for (int i = 0; i < 2; i++) game.Step(.5, does == "leave" ? Away : There);
            return [.. game.Sites.Ongoing.Where(one => one.What == Neighbours.Hurries).OrderBy(one => one.Much).Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.What} {one.Much} {one.Since - gone + HousesGame.Fuse:0.00}"))];
        }
    }

    /// <summary>Far away as near: wet thatch lasts longer, goes out if nothing burns under it, and doesn't take a spark. A stair burns as it does in the dry.</summary>
    [Fact]
    public void Rain_keeps_the_roof_and_not_what_burns_indoors()
    {
        double dry = Lasts(HouseMap.RoofBack, false, 1e6)!.Value, wet = Lasts(HouseMap.RoofBack, true, 1e6)!.Value;
        Assert.InRange(wet, dry * 1.6, dry * 2.1);
        Assert.Null(Lasts(HouseMap.RoofBack, true, FarFire.Looks));
        Assert.Equal(Lasts(HouseMap.Stair, false, FarFire.Looks), Lasts(HouseMap.Stair, true, FarFire.Looks));

        // It is on as many roofs as in the count beside the player: some go out by themselves, and most burn.
        int gone = Enumerable.Range(1, 100).Count(seed => Lasts(HouseMap.RoofBack, true, new WetFire().Drowns, (ulong)seed) is not null);
        Assert.InRange(gone, 60, 95);

        static double? Lasts(string part, bool rains, double drowns, ulong seed = 1)
        {
            HousesGame game = new(far: new(Up: 1e6, Eaves: 1e6, Beside: 1e6, Under: 1e6) { Wet = new(Drowns: drowns) }, seed: seed) { Rains = rains };
            game.Light(game.SiteOf(0).Part(part));
            game.Pass(3000);
            return Told(game).FirstOrDefault(one => one.What == HousesGame.Burnt && one.With == game.SiteOf(0).Part(part).ToString())?.At;
        }
    }

    /// <summary>A hot house sends sparks to the other. In the rain only its ground floor does. A save keeps the rain, and the fire near the player has it again after a load.</summary>
    [Fact]
    public void Sparks_come_only_from_the_ground_floor_in_the_rain_and_a_save_keeps_it()
    {
        FarFire sure = new(Over: FarFire.Looks, Many: 1, Well: 0, Up: 1e6, Eaves: 1e6, Beside: 1e6, Down: 1e6, Under: 1e6) { Wet = new(Over: 1, Drowns: 1e6) };
        Assert.True(Comes(HouseMap.RoofFront, false));
        Assert.False(Comes(HouseMap.RoofFront, true));
        Assert.False(Comes(HouseMap.UpperFront, true));
        Assert.True(Comes(HouseMap.Front, true));

        StandIn near = new();
        HousesGame game = new(near) { Rains = true };
        Assert.True(near.Wet);
        near = new();
        game = new(near, saved: Again(game.Save(There, 0)));
        Assert.True(near.Wet && game.Rains);
        game.Rains = false;
        Assert.False(near.Wet);

        bool Comes(string part, bool rains)
        {
            HousesGame game = new(far: sure) { Rains = rains };
            game.Light(game.SiteOf(0).Part(part));
            game.Pass(40);
            return game.Burns(game.SiteOf(1).Part(part));
        }
    }

    [Fact]
    public void Nobody_goes_up_for_the_letter_when_the_way_burns()
    {
        HousesGame game = new(helpers: Helper.Two);
        game.Light(game.SiteOf(0).Part(HouseMap.Stair));
        game.Pass(140);
        Assert.Equal((LetterIs.InItsDrawer, 0), (game.Letter, game.LetterIn));
    }

    /// <summary>Near the player their buckets go over the fire itself, and far away the list says what they do. Coming and going doesn't lose an errand or double it.</summary>
    [Fact]
    public void Neighbours_go_on_with_their_errands_while_the_player_comes_and_goes()
    {
        StandIn near = new();
        HousesGame game = new(near, helpers: Helper.Two);
        game.Step(.1, There);
        game.Light(game.SiteOf(0).Part(HouseMap.Stair));
        Vector3[] were = [.. game.Neighbours.Seen().Select(one => one.Feet)];
        for (int i = 0; i < 1200; i++)
        {
            game.Step(.1, i / 100 % 2 == 0 ? There : Away);
            Assert.Equal([0, 1], game.Neighbours.Seen().Select(one => one.Who));
            Vector3[] are = [.. game.Neighbours.Seen().Select(one => one.Feet)];
            for (int who = 0; who < 2; who++) Assert.True(Vector3.Distance(were[who], are[who]) < .5f, $"the {Helper.Two[who].Name} jumps from {were[who]} to {are[who]} at {game.Clock.Now:0.0}");
            were = are;
            foreach (int who in (int[])[0, 1]) Assert.True(game.Sites.Ongoing.Count(one => game.Neighbours.Kinds.Contains(one.Kind) && Neighbours.Who(one) == who) <= 1);
        }
        Assert.NotEmpty(near.Poured);
        Assert.Equal(near.Poured.Count, Told(game).Count(one => one.What == HousesGame.Water));
    }

    /// <summary>They throw at what they can reach, watch from the well while that is nothing, and throw again as soon as it is something.</summary>
    [Fact]
    public void Neighbours_leave_what_they_cant_reach_and_say_once_that_the_roof_is_too_high()
    {
        StandIn near = new();
        near.Shielded.Add(HouseMap.UpperFront);
        HousesGame game = new(near, helpers: Helper.Two);
        game.Step(.1, There);
        game.Light(game.SiteOf(0).Part(HouseMap.UpperFront));
        game.Light(game.SiteOf(0).Part(HouseMap.Front));
        for (int i = 0; i < 1500; i++) game.Step(.1, There);
        Assert.NotEmpty(near.Poured);
        Assert.All(near.Poured, one => Assert.Equal((0, HousesGame.PartOf(game.SiteOf(0).Part(HouseMap.Front))), one));
        Assert.DoesNotContain(Told(game), one => one.What == HousesGame.OutOfReach);

        near.Shielded.Add(HouseMap.Front);
        game.Light(game.SiteOf(0).Part(HouseMap.RoofFront));
        for (int i = 0; i < 300; i++) game.Step(.1, There);
        int thrown = near.Poured.Count;
        Vector3[] stand = [.. game.Neighbours.Seen().Select(one => one.Feet)];
        for (int i = 0; i < 300; i++) game.Step(.1, There);
        Assert.Equal(thrown, near.Poured.Count);
        Assert.Equal(stand, game.Neighbours.Seen().Select(one => one.Feet));
        Assert.Single(Told(game), one => one.What == HousesGame.OutOfReach);

        near.Shielded.Clear();
        for (int i = 0; i < 300; i++) game.Step(.1, There);
        Assert.True(near.Poured.Count > thrown);
    }

    /// <summary>The firemen come when somebody tells them, once however often they are told, and go home when nothing burns any more. Nobody jumps meanwhile, and no throw counts twice.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void The_firemen_come_when_they_are_told_and_once_while_the_player_comes_and_goes(int each)
    {
        StandIn near = new();
        HousesGame game = new(near, helpers: [Helper.Firemen]);
        game.Step(.1, There);
        Assert.False(game.Neighbours.Tell(0, game.Clock.Now));
        SitePart roof = game.SiteOf(0).Part(HouseMap.RoofFront), upper = game.SiteOf(0).Part(HouseMap.UpperFront);
        game.Light(roof);
        for (int i = 0; i < 1000; i++) game.Step(.1, There);
        Assert.Null(game.Neighbours.Errand(0));
        Assert.True(game.Neighbours.Tell(0, game.Clock.Now));
        Assert.False(game.Neighbours.Tell(0, game.Clock.Now));
        double told = game.Clock.Now;
        Vector3 was = game.Neighbours.Seen().Single().Feet;
        for (int i = 0; i < 1200; i++)
        {
            game.Step(.1, each == 1 || i / each % 2 == 0 ? There : Away);
            if (game.Burns(roof) && roof.Left == Left.Gone) break;
            Vector3 now = game.Neighbours.Seen().Single().Feet;
            Assert.True(Vector3.Distance(was, now) < .5f, $"They jump from {was} to {now} at {game.Clock.Now:0.0}");
            was = now;
            Assert.True(game.Sites.Ongoing.Count(one => game.Neighbours.Kinds.Contains(one.Kind)) <= 1);
        }
        // They had some sixty metres to go.
        Assert.NotEmpty(near.Poured);
        Assert.Equal(near.Poured.Count, Told(game).Count(one => one.What == HousesGame.Water));
        Assert.True(Told(game).First(one => one.What == HousesGame.Water).At > told + 20);
        Assert.DoesNotContain(Told(game), one => one.What == HousesGame.OutOfReach);

        game.Step(.1, There);
        near.GoesOut();
        for (int i = 0; i < 1200; i++) game.Step(.1, There);
        Assert.Null(game.Neighbours.Errand(0));
        Assert.Equal(Helper.Firemen.From, game.Neighbours.Seen().Single().Feet);
    }

    /// <summary>
    /// They come with the pump, use it, and go home when nothing burns any more. Whatever they turn from and to, none of the six is in another place from one picture to
    /// the next than they get to on their feet.
    /// </summary>
    [Theory, InlineData(0), InlineData(1)]
    public void Nobody_at_the_pump_jumps_when_they_begin_or_leave_off(int house)
    {
        StandIn near = new();
        HousesGame game = new(near, helpers: [Helper.Firemen]);
        game.Step(.1, There);
        game.Light(game.SiteOf(house).Part(HouseMap.Front));
        Assert.True(game.Neighbours.Tell(0, game.Clock.Now));
        PumpCart cart = new();
        Vector3[]? before = null;
        const float step = 1 / 60f;
        (int began, int ended, bool did, float most, string when) = (0, 0, false, 0, "");
        for (int i = 0; i < 60 * 240; i++)
        {
            game.Step(step, There);
            var pump = game.Neighbours.Seen().Single();
            bool sprays = game.Neighbours.Errand(0)?.What == Neighbours.Sprays;
            // Once they have been at it for a while nothing burns any more.
            if (sprays && i > 60 * 70) near.GoesOut();
            cart.Step(pump.Feet, pump.Way, sprays, game.Clock.Now);
            Vector3[] feet = [.. Enumerable.Range(0, Helper.Firemen.People).Select(who => cart.Of(who).Feet)];
            if (before is not null)
                for (int who = 0; who < feet.Length; who++)
                    if (Vector3.Distance(feet[who], before[who]) is var far && far > most) (most, when) = (far, $"{who} at {game.Clock.Now:0.00}, {game.Neighbours.Errand(0)?.What}");
            if (sprays != did) (began, ended, did) = (began + (sprays ? 1 : 0), ended + (sprays ? 0 : 1), sprays);
            before = feet;
        }
        Assert.True(began > 0 && ended > 0, $"They began {began} times and left off {ended} times.");
        // Faster than that nobody's legs go along.
        Assert.True(most < 4 * step, $"One goes {most:0.000} m in a picture: {when}");
    }

    /// <summary>The pump and the six at it take up room, and nobody with a bucket walks through them or throws from where they stand.</summary>
    [Theory, InlineData(0), InlineData(1)]
    public void Nobody_with_a_bucket_goes_where_the_pump_stands(int house)
    {
        StandIn near = new();
        HousesGame game = new(near, helpers: [.. Helper.Two, Helper.Firemen]);
        game.Step(.1, There);
        foreach (string part in (string[])[HouseMap.Front, HouseMap.UpperFront, HouseMap.Back]) game.Light(game.SiteOf(house).Part(part));
        for (int i = 0; i < 900; i++) game.Step(.1, There);
        Assert.True(game.Neighbours.Tell(2, game.Clock.Now));
        int thrown = 0, runs = 0;
        PumpCart cart = new();
        for (int i = 0; i < 2000; i++)
        {
            game.Step(.1, There);
            var all = game.Neighbours.Seen().ToArray();
            if (all.FirstOrDefault(one => one.Who == 2) is not { Who: 2 } pump) continue;
            bool sprays = game.Neighbours.Errand(2)?.What == Neighbours.Sprays;
            cart.Step(pump.Feet, pump.Way, sprays, game.Clock.Now);
            if (!sprays) continue;
            runs++;
            foreach (var one in all.Where(one => one.Who != 2))
            {
                float close = Enumerable.Range(0, Helper.Firemen.People).Min(who => Vector3.Distance(cart.Of(who).Feet, one.Feet));
                Assert.True(close > .55f, $"The {game.Neighbours.Helpers[one.Who].Name} is {close:0.00} m from one of those at the pump at {game.Clock.Now:0.0}, at {one.Feet:0.0}, the pump at {pump.Feet:0.0} turned {cart.Yaw:0.00}");
                if (one.Throws is >= 0) thrown++;
            }
        }
        Assert.True(runs > 500 && thrown > 50, $"The pump ran in {runs} steps, and they threw in {thrown}.");
    }

    [Fact]
    public void Whoever_is_to_help_again_while_a_house_burns_comes_without_waiting_for_more_to_catch()
    {
        HousesGame game = new(helpers: Helper.Two, far: new(Up: 1e6, Eaves: 1e6, Beside: 1e6, Under: 1e6, Down: 1e6, Over: 1e6));
        game.Neighbours.Help = false;
        game.Light(game.SiteOf(0).Part(HouseMap.UpperFront));
        game.Pass(60);
        Assert.Null(game.Neighbours.Errand(0));
        game.Neighbours.Help = true;
        Assert.NotNull(game.Neighbours.Errand(0));
        Assert.NotNull(game.Neighbours.Errand(1));
    }

    /// <summary>Near you the roof next door caught in every fire in which both halves of a roof burned for so long, also where people kept the rooms below from blazing.</summary>
    [Fact]
    public void A_roof_that_burns_long_enough_sets_the_one_next_door_alight()
    {
        FarFire still = new(Up: 1e6, Eaves: 1e6, Beside: 1e6, Under: 1e6, Down: 1e6, Over: 1e6);
        FirePace slow = new(Burns: 10);
        HousesGame both = new(far: still, pace: slow), half = new(far: still, pace: slow), quick = new(far: still);
        both.Light(both.SiteOf(0).Part(HouseMap.RoofFront));
        both.Light(both.SiteOf(0).Part(HouseMap.RoofBack));
        half.Light(half.SiteOf(0).Part(HouseMap.RoofFront));
        both.Pass(FarFire.Across - FarFire.Looks);
        Assert.DoesNotContain(both.SiteOf(1).Parts, both.Burns);
        both.Pass(2 * FarFire.Looks);
        Assert.True(both.Burns(both.SiteOf(1).Part(HouseMap.RoofFront)));
        Assert.True(both.Burns(both.SiteOf(1).Part(HouseMap.RoofBack)));
        half.Pass(3600);
        Assert.All(half.SiteOf(1).Parts, part => Assert.Equal(Left.Whole, part.Left));

        // At the usual pace the first half has fallen by then.
        quick.Light(quick.SiteOf(0).Part(HouseMap.RoofFront));
        quick.Pass(100);
        quick.Light(quick.SiteOf(0).Part(HouseMap.RoofBack));
        quick.Pass(3600);
        Assert.All(quick.SiteOf(1).Parts, part => Assert.Equal(Left.Whole, part.Left));
    }

    /// <summary>Who comes with water goes by how much of a part has burnt. That a house comes near changes nothing about it.</summary>
    [Fact]
    public void What_has_burnt_counts_the_same_when_a_house_comes_near()
    {
        HashSet<double> seen = [];
        for (int seconds = 10; seconds <= 400; seconds += 30)
        {
            HousesGame game = new(new StandIn());
            game.Light(game.SiteOf(0).Part(HouseMap.UpperBack));
            game.Pass(seconds);
            double[] far = [.. game.SiteOf(0).Parts.Select(game.Spent)];
            game.Step(.1, There);
            Assert.True(game.SiteOf(0).IsNear);
            Assert.Equal(far, game.SiteOf(0).Parts.Select(game.Spent));
            seen.UnionWith(far);
        }
        Assert.True(seen.Count > 2, "Nothing burnt far enough to tell.");
    }

    [Fact]
    public void What_water_keeps_down_sends_no_sparks_to_the_other_house()
    {
        HousesGame game = new(far: new(Over: FarFire.Looks, Many: 2, Well: 0, Up: 1e6, Eaves: 1e6, Beside: 1e6, Down: 1e6, Under: 1e6));
        Site here = game.SiteOf(0), there = game.SiteOf(1);
        game.Light(here.Part(HouseMap.UpperBack));
        game.Pass(100);
        Douse(game, here.Part(HouseMap.UpperBack), () => game.Alight(here.Part(HouseMap.UpperBack)) < .1);
        Assert.True(game.Burns(here.Part(HouseMap.UpperBack)));
        game.Light(here.Part(HouseMap.UpperFront));
        game.Light(here.Part(HouseMap.Front));
        game.Pass(20);
        Assert.True(game.Burns(there.Part(HouseMap.UpperFront)));
        Assert.False(game.Burns(there.Part(HouseMap.UpperBack)));
    }

    /// <summary>What was put out can be lit again, and then it burns. By itself it is dry again after a while.</summary>
    [Fact]
    public void What_was_put_out_burns_again_when_it_is_lit_and_dries()
    {
        foreach (bool dries in (bool[])[false, true])
        {
            HousesGame game = new(far: new(Up: 1e6, Eaves: 1e6, Beside: 1e6, Down: 1e6, Under: 1e6));
            SitePart room = game.SiteOf(0).Part(HouseMap.UpperBack);
            game.Light(room);
            game.Pass(60);
            Douse(game, room, () => !game.Burns(room));
            Assert.Contains(game.Sites.Ongoing, one => one.Part == room);
            if (dries)
            {
                game.Pass(FarFire.Dries + FarFire.Looks);
                Assert.Empty(game.Sites.Ongoing);
            }
            game.Light(room);
            game.Pass(100);
            Assert.True(game.Alight(room) > .3, $"Only {game.Alight(room):0.00} of it burns.");
        }
    }

    private static void Douse(HousesGame game, SitePart part, Func<bool> enough)
    {
        for (int i = 0; i < 200 && !enough(); i++)
        {
            game.Pour(game.Sites.Ongoing.First(one => one.Part == part && one.Much > 0), Helper.Firemen, default, game.Clock.Now);
        }
        Assert.True(enough());
    }

    /// <summary>Far away as near you, water sets a fire back, and it gains again where they stop. So how much water there is decides.</summary>
    [Fact]
    public void Far_away_enough_water_puts_a_fire_out_and_less_of_it_saves_less()
    {
        Helper six = Helper.Firemen with { From = null, Sees = 75 };
        int nobody = Lost(1), little = Lost(.05, six), usual = Lost(1, six);
        Assert.True(usual < little && little <= nobody, $"{usual} with the usual water, {little} with little, {nobody} without");

        static int Lost(double water, params Helper[] helpers) => Enumerable.Range(1, 20).Sum(seed =>
        {
            HousesGame game = new(seed: (ulong)seed, helpers: helpers, pace: new(Water: water));
            game.Light(game.SiteOf(0).Part(HouseMap.Back));
            game.Pass(3600);
            return game.Sites.All.Sum(site => site.Parts.Count(part => part.Left == Left.Gone));
        });
    }

    /// <summary>One bucket on a room that burns all over: far less than all of it is out, and after ten minutes it burns as before.</summary>
    [Fact]
    public void Far_away_one_bucket_puts_out_some_of_a_room_and_that_burns_again()
    {
        HousesGame game = new(helpers: [Helper.Smith with { Sees = 200 }], far: new(Up: 1e6, Eaves: 1e6, Beside: 1e6, Under: 1e6, Down: 1e6, Over: 1e6));
        SitePart room = game.SiteOf(0).Part(HouseMap.UpperFront);
        game.Light(room);
        game.Pass(200);
        double was = Alight();
        while (Alight() >= was) game.Pass(1);
        double then = Alight();
        game.Neighbours.Help = false;
        Assert.InRange(then, was * .5, was * .95);
        Assert.True(game.Burns(room));
        game.Pass(600);
        Assert.True(!game.Burns(room) || Alight() >= was * .95);

        double Alight() => game.Alight(room);
    }

    [Fact]
    public void A_bomb_goes_off_and_lights_what_is_left_wherever_the_player_is_by_then()
    {
        StandIn near = new();
        HousesGame game = new(near);
        SitePart front = game.SiteOf(0).Part(HouseMap.Front);
        game.Step(.1, There);
        Assert.True(front.Site.IsNear);
        game.Bomb(front);
        for (int i = 0; i < 40; i++) game.Step(.1, There);
        Assert.Equal(Left.Through, front.Left);
        Assert.True(game.Burns(front));
        Assert.Equal(1, near.Lit);

        // Away before it goes off, and nothing is lost in between.
        near = new();
        game = new(near);
        front = game.SiteOf(0).Part(HouseMap.Front);
        game.Step(.1, There);
        game.Bomb(front);
        for (int i = 0; i < 40; i++) game.Step(.1, Away);
        Assert.False(front.Site.IsNear);
        Assert.Equal((Left.Through, true, 0), (front.Left, game.Burns(front), near.Lit));
    }

    [Fact]
    public void What_burns_near_you_goes_on_when_you_leave_and_is_taken_up_again_when_you_come()
    {
        StandIn near = new();
        HousesGame game = new(near);
        SitePart stair = game.SiteOf(0).Part(HouseMap.Stair);
        game.Step(.1, There);
        game.Light(stair);
        near.Eat(game, 0, HousesGame.PartOf(stair), .27);
        game.Step(.1, There);
        Assert.Equal(Left.Damaged, stair.Left);

        // Saving beside it changes nothing.
        string saved = JsonSerializer.Serialize(game.Save(There, 0), AsJson.Whole);
        Assert.Equal(saved, JsonSerializer.Serialize(game.Save(There, 0), AsJson.Whole));
        Assert.Empty(game.Sites.Ongoing);

        game.Step(.1, Away);
        Ongoing goesOn = Assert.Single(game.Sites.Ongoing);
        Assert.Equal("burns", goesOn.What);
        Assert.True(goesOn.Much > .3);
        game.Step(.1, There);
        Assert.Empty(game.Sites.Ongoing);
        Assert.True(near.Came.Single(one => one.Part == HousesGame.PartOf(stair)).Much > .3);

        // Loaded far away, it goes on from the same.
        HousesGame loaded = new(new StandIn(), saved: JsonSerializer.Deserialize<HousesSave>(saved, AsJson.Whole));
        Assert.Equal(goesOn.Much, Assert.Single(loaded.Sites.Ongoing).Much, .01);
        loaded.Pass(600);
        Assert.Equal(Left.Gone, loaded.SiteOf(0).Part(HouseMap.Stair).Left);
    }

    /// <summary>Timber that lasts ten times as long burns down later, and the next room catches as soon as before. Only with both numbers it is the same fire in slow motion.</summary>
    [Fact]
    public void What_burns_slower_spreads_as_fast_unless_that_is_slower_too()
    {
        (double usual, double usualGone) = Fire(new());
        (double lasting, double lastingGone) = Fire(new(Burns: 10));
        (double slow, double slowGone) = Fire(new(10, 10));
        Assert.Equal(usual, lasting);
        Assert.True(lastingGone > usualGone * 2, $"{usualGone} and {lastingGone} s");
        // It is looked at every five seconds, whatever the pace.
        Assert.Equal(usual * 10, slow, FarFire.Looks * 10);
        Assert.InRange(slowGone, usualGone * 8.5, usualGone * 11.5);

        static (double Next, double Gone) Fire(FirePace pace)
        {
            HousesGame game = new(pace: pace);
            game.Light(game.SiteOf(0).Part(HouseMap.Front));
            game.Pass(20_000);
            return (When(HousesGame.Caught, HouseMap.Back), When(HousesGame.Burnt, HouseMap.Front));
            double When(string what, string part) => Told(game).First(one => one.What == what && one.With == game.SiteOf(0).Part(part).ToString()).At;
        }
    }

    /// <summary>The player stands where one house is near and the other is far. A spark goes from one to the other, a save has it in the air, and it lands once. A second one changes nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_spark_goes_over_the_border_between_the_houses_once(bool fromNear)
    {
        Vector3 between = new(fromNear ? -48 : 48, 0, -5);
        // It is hot at once and at every look, and nothing else catches.
        FarFire sure = new(Over: FarFire.Looks, Many: 1, Well: 0, Up: 1e6, Eaves: 1e6, Beside: 1e6, Down: 1e6);
        StandIn near = new();
        HousesGame game = new(near, sure);
        SitePart from = game.SiteOf(0).Part(HouseMap.UpperBack);
        game.Step(.1, between);
        Assert.Equal((fromNear, !fromNear), (game.SiteOf(0).IsNear, game.SiteOf(1).IsNear));
        game.Light(from);
        Until(() => game.Sites.Ongoing.Any(one => one.What == "spark"));
        Assert.False(game.Burns(To()));

        HousesSave inTheAir = Again(game.Save(between, 0));
        near = new();
        game = new(near, sure, saved: inTheAir);
        game.Step(.1, between);
        Until(() => game.Burns(To()));
        // The house it came from is taken up again after the load where it was near.
        int lit = near.Lit;
        Assert.Equal(fromNear ? 0 : 1, lit);
        for (int i = 0; i < 600; i++) game.Step(.1, between);
        Assert.Equal(lit, near.Lit);
        Assert.Single(Told(game), one => one.What == HousesGame.Caught && one.With == To().ToString());

        SitePart To() => game.SiteOf(1).Part(HouseMap.UpperBack);
        void Until(Func<bool> so)
        {
            for (int i = 0; !so(); i++)
            {
                Assert.True(i < 3000);
                game.Step(.1, between);
            }
        }
    }

    private static List<RustyWorlds.Playing.Happening> Told(HousesGame game)
    {
        List<RustyWorlds.Playing.Happening> all = [];
        game.Happenings.Since(0, all);
        return all;
    }

    [Fact]
    public void When_a_wall_has_burnt_near_you_all_that_rests_on_it_falls_and_is_told_before_it_goes()
    {
        StandIn near = new();
        HousesGame game = new(near);
        List<string> falls = [];
        game.Falls = (house, part) =>
        {
            Assert.True(house.Missing(part) < House.Falls);
            falls.Add(HouseMap.Parts[part].Name);
        };
        game.Step(.1, There);
        near.Eat(game, 0, 0, .7);
        game.Step(.1, There);
        game.Step(.1, There);
        Assert.Equal([HouseMap.Door, HouseMap.UpperFront, HouseMap.RoofFront], falls);
        Assert.Equal(Left.Whole, game.SiteOf(0).Part(HouseMap.UpperBack).Left);
    }

    private static HousesSave Again(HousesSave save) => JsonSerializer.Deserialize<HousesSave>(JsonSerializer.Serialize(save, AsJson.Whole), AsJson.Whole)!;

    /// <summary>A fire near the player that burns what the test says.</summary>
    private sealed class StandIn : INearFire
    {
        private readonly HashSet<(int House, int Part)> burning = [];
        internal int Lit { get; private set; }
        internal IReadOnlyList<(int Part, double Much)> Came { get; private set; } = [];

        internal void Eat(HousesGame game, int house, int part, double share)
        {
            burning.Add((house, part));
            for (int i = 0; i < HouseMap.Built.Length && game.Houses[house].Missing(part) < share; i++)
                if (HouseMap.Built[i] is var (of, its) && of != Of.Nothing && its == part) game.Became(game.Houses[house], i, Of.Nothing);
        }

        internal FireKept? Kept { get; private set; }

        /// <summary>What the fire has done that it only tells when it is written down.</summary>
        internal Action? Untold { get; set; }

        public FireKept? Keeps(House house, Span<int> cubes)
        {
            Untold?.Invoke();
            Untold = null;
            Burning(house, cubes);
            return cubes.ContainsAnyExcept(0) ? new([(byte)house.Number], cubes.ToArray()) : null;
        }

        public void Comes(House house, IReadOnlyList<(int Part, double Much)> now, FireKept? kept)
        {
            if (house.Number == 0) Kept = kept;
            if (house.Number == 0) Came = now;
            foreach ((int part, _) in now) burning.Add((house.Number, part));
        }

        internal List<(int House, int Part, int Left)> Damped { get; } = [];
        public void Damps(House house, int part, int left) => Damped.Add((house.Number, part, left));

        public void Lights(House house, int part, double much)
        {
            Lit++;
            burning.Add((house.Number, part));
        }

        public void Burning(House house, Span<int> cubes)
        {
            for (int i = 0; i < cubes.Length; i++) cubes[i] = burning.Contains((house.Number, i)) ? 1 : 0;
        }

        internal List<(int House, int Part)> Poured { get; } = [];
        /// <summary>The parts that no water gets to.</summary>
        internal HashSet<string> Shielded { get; } = [];
        internal void GoesOut() => burning.Clear();
        public int Hits(House house, int part, Vector3 from, float high, float wide) => Shielded.Contains(HouseMap.Parts[part].Name) ? 0 : 1;
        public void Pours(House house, int part, Vector3 from, float high, float wide) => Poured.Add((house.Number, part));

        internal bool Wet { get; private set; }
        public void Rains(bool falls) => Wet = falls;

        public void Leaves(House house) => burning.RemoveWhere(one => one.House == house.Number);
    }
}
