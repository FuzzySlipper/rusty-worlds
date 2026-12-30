using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>A month in the cell, daylight on whoever is pale, and the moment after getting up.</summary>
public sealed class CellTests
{
    /// <summary>
    /// They are locked up at nine in the morning, bitten, pale, wet, hungry and tired, under the rules by which no wound heals
    /// by itself. Let out in the morning or in the evening, they are the same: the venom has done all of its work in there, and
    /// the daylight nothing.
    /// </summary>
    [Fact]
    public void The_same_month_in_the_cell_does_the_same_whether_it_ends_by_day_or_by_night()
    {
        (double Health, string On, double Food) day = After(Hours.Term), night = After(Hours.Term + 12 * Hours.Hour), pieces = After(Hours.Term, Hours.CellPace / 60);
        Assert.Equal(day.Health, night.Health, 1e-9);
        Assert.Equal(day.Health, pieces.Health, 1e-9);
        Assert.Equal(("pallor", 1), (day.On, day.Food));
        Assert.Equal((day.On, day.Food), (night.On, night.Food));
        Assert.Equal((day.On, day.Food), (pieces.On, pieces.Food));

        static (double, string, double) After(double lasts, double piece = double.PositiveInfinity)
        {
            (double, string, double) after = default;
            VillagePlay.Run(homely: false, play =>
            {
                Crossroads.Village.Village village = play.Village;
                play.Step();
                village.EatRaw(village.Player);
                village.Bodies.Give(village.Player, Ailments.Venom, lasts: Ailments.BiteLasts);
                foreach ((GaugeKind kind, double amount) in ((GaugeKind, double)[])[(Needs.Wet, .8), (Needs.Chill, .6), (Needs.Food, -1), (Needs.Tiredness, .7)]) village.Bodies.Change(village.Player, kind, amount);
                double had = village.HealthOf(village.Player);
                Passing came = village.Hours.LockUp(lasts, piece);
                while (came != Passing.Over) came = village.Hours.Pass(piece);
                // Four points of venom, and hunger until there was bread.
                Assert.InRange(had - village.HealthOf(village.Player), 4.0 / 25 + .01, 4.0 / 25 + .04);
                List<Sign> on = [];
                village.Bodies.List(village.Player, on);
                after = (village.HealthOf(village.Player), string.Join(", ", on.Select(static sign => sign.Name)), play.Amount(Needs.Food));
            });
            return after;
        }
    }

    /// <summary>By key and by hand: whoever has struck someone gives themselves up to the guard, watches a month go by, and is forgiven.</summary>
    [Fact]
    public void Whoever_gives_themselves_up_to_the_guard_is_let_out_after_a_month_and_forgiven() => VillagePlay.Run(homely: true, play =>
    {
        Crossroads.Village.Village village = play.Village;
        ActorId folk = village.Of("folk-1");
        play.Step();
        Assert.DoesNotContain("surrender", Offered());
        village.Harm.Hurt(folk, new Blow(5, "sword", village.Player));
        Assert.True(village.Wanted);
        Assert.Contains("surrender", Offered());
        // Going down in there lets nobody out.
        village.Bodies.Give(village.Player, Ailments.Venom, strength: 40, lasts: Ailments.BiteLasts);
        double began = village.Hours.Now;
        Assert.Null(village.Uses.Begin(village.Player, "guard", "surrender"));
        play.Step();
        Assert.True(village.Hours.LockedUp);
        Assert.Equal("You are locked up.", village.WhyNot);
        play.Until(() => !village.Hours.LockedUp, 600, "they are let out");
        Assert.InRange(village.Hours.Now - began, Hours.Term, Hours.Term + Hours.Hour / 6);
        Assert.False(village.Wanted);
        Assert.Equal([Fate.Down, Fate.Alive], play.Changes.Where(change => change.Who == village.Player).Select(static change => change.Is));
        Assert.Equal("You are let out after 30 days. Nobody has anything against you now.", village.Outcome);

        string[] Offered()
        {
            play.Go(village.Roster.StandingOf(village.Guard).Feet + System.Numerics.Vector3.UnitZ);
            List<RustyWorlds.Handling.Use> all = [];
            Assert.True(village.Uses.TryGet("guard", out RustyWorlds.Handling.Usable thing));
            village.Uses.Of(village.Player, thing, all);
            return [.. all.Select(static use => use.Verb.Name)];
        }
    });

    /// <summary>The month goes by of itself, so there is nothing to go on with by key, and what you see doesn't offer it.</summary>
    [Fact]
    public void In_the_cell_the_key_for_resting_is_not_offered() => Loaded.InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        Hours hours = ((VillageScene)stage.Scene).Village.Hours;
        window.Update(2);
        Assert.EndsWith("F: rest six hours.", stage.SceneHelp);
        Assert.DoesNotContain("F:", stage.Notice);
        hours.LockUp();
        window.Update(2);
        Assert.Contains("Locked up for 30 more days", stage.Notice);
        Assert.DoesNotContain("F:", stage.SceneHelp);
    });

    /// <summary>Six hours of daylight take six times four from whoever is pale and lies in the open, and nothing under the awning.</summary>
    [Fact]
    public void Daylight_hurts_whoever_is_pale_and_has_no_roof_over_them()
    {
        Assert.Equal(.24, Lost(VillagePlay.Street, 6), 1e-6);
        Assert.Equal(0, Lost(VillageMap.Stall, 6), 1e-6);
        // From nine in the morning until nine in the evening there are eleven hours of light, and it is dark when the last quarter of them is over.
        Assert.Equal(.43, Lost(VillagePlay.Street, 12), 1e-6);

        static double Lost(System.Numerics.Vector3 where, double hours)
        {
            double lost = 0;
            VillagePlay.Run(homely: false, play =>
            {
                play.Go(where);
                play.Village.EatRaw(play.Village.Player);
                play.Rest(hours);
                lost = play.Missing(play.Village.Player);
            });
            return lost;
        }
    }

    /// <summary>
    /// Five hours on the road with an empty stomach, once as they are, and once right after they have got up again. The blows of
    /// a wolf do nothing in that moment, and hunger takes the same as ever.
    /// </summary>
    [Fact]
    public void The_same_hungry_march_costs_the_same_before_and_after_a_defeat() => VillagePlay.Run(homely: true, play =>
    {
        Crossroads.Village.Village village = play.Village;
        ActorId player = village.Player, wolf = village.Of("wolf-1");
        play.Go(VillageMap.Gateway);
        village.Bodies.Change(player, Needs.Food, -1);
        // With a wound that mends all the way, in both.
        village.Harm.Hurt(player, new Blow(30, "a fall"));
        double before = March();
        Assert.True(before > .01, $"{before}");

        // They fall three minutes before hunger takes its next, so it does within the moment after they are up.
        play.Rest(57.0 / 60);
        village.Harm.Hurt(player, Blow.Everything("teeth", wolf));
        village.Bodies.EndAll(player, static effect => effect.Kind == Ailments.Venom, Ending.Cured);
        Assert.Equal(Passing.Over, village.Hours.Rest());
        Assert.True(village.Has(player, Ailments.Spared));
        Assert.Equal(0, village.Harm.Hurt(player, new Blow(14, "teeth", wolf)).Amount);
        Assert.False(village.Has(player, Ailments.Venom));
        Assert.Equal(before, March(), 1e-6);

        Assert.False(village.Has(player, Ailments.Spared));
        Assert.Equal(14, village.Harm.Hurt(player, new Blow(14, "teeth", wolf)).Amount, 1e-9);

        double March()
        {
            double had = village.HealthOf(player);
            village.Hours.SetOut(0);
            Assert.Equal(Passing.GoesOn, village.Hours.Pass(5 * Hours.Hour));
            village.Hours.GiveUp();
            return had - village.HealthOf(player);
        }
    });

    /// <summary>An empty stomach never takes the last of their health, and takes nothing more once they have eaten.</summary>
    [Fact]
    public void Hunger_leaves_a_last_point_and_ends_with_a_meal() => VillagePlay.Run(homely: false, play =>
    {
        Crossroads.Village.Village village = play.Village;
        play.Step();
        village.Bodies.Change(village.Player, Needs.Food, -1);
        for (int i = 0; i < 10; i++) play.Rest(12);
        Assert.Equal(1.0 / 25, village.HealthOf(village.Player), 1e-9);
        village.Bodies.Change(village.Player, Needs.Food, .4);
        Assert.False(village.Has(village.Player, Ailments.Hunger));
        Assert.Equal(1.0 / 25, village.HealthOf(village.Player), 1e-9);
    });
}
