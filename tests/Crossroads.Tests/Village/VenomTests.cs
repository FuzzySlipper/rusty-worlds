using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>One venom, from a wolf's teeth or on the player's weapons, in whoever it meets.</summary>
public sealed class VenomTests
{
    private const double Hour = Hours.Hour;

    [Fact]
    public void Bitten_an_animal_a_guard_and_the_player_lose_the_same() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        ActorId deer = play.Village.Ledger.Know(play.Village.Ledger.KnowHerd("deer", 6).Members.First());
        (ActorId Who, double Vigour)[] bitten = [(deer, 45), (play.Village.Guard, 140), (play.Village.Player, 100)];
        foreach ((ActorId who, _) in bitten) play.Village.Harm.Hurt(who, new Blow(2, "teeth", play.Village.Of("wolf-1")));
        play.Rest(3.5);
        foreach ((ActorId who, double vigour) in bitten) Assert.Equal(2 + 3, play.Missing(who) * vigour, 6);
        play.SaveAndLoad();
        play.Rest(1);
        // The fourth point went with the end of it, and half an hour of mending follows.
        foreach ((ActorId who, double vigour) in bitten) Assert.Equal(6 - vigour * .5 / 48, play.Missing(who) * vigour, 6);
        Assert.Contains(play.Village.Happenings, one => VillageWords.Say(one) == "The bite has stopped festering. It has cost you 4% of your health.");
    });

    [Fact]
    public void A_deer_that_is_left_with_venom_in_it_dies_that_day_and_its_herd_has_been_recovering_since() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillagePlay.FarMoor);
        Herd herd = play.Village.Ledger.KnowHerd("deer", 6);
        ActorId[] deer = [.. herd.Members.Select(play.Village.Ledger.Know)];
        play.Village.Smear(play.Village.Player);
        play.Village.Harm.Hurt(deer[0], new Blow(30, "bow", play.Village.Player));
        double shot = play.Village.Roster.Now;
        Assert.Equal(["The venom is in deer-1 now."], play.Village.Happenings.Where(one => one.What == "venom").Select(VillageWords.Say));
        // The next wound is a wound and no more.
        play.Village.Harm.Hurt(deer[1], new Blow(30, "bow", play.Village.Player));
        Assert.Equal((24, null), (play.Village.PoisonedFor(deer[0]) / Hour, play.Village.PoisonedFor(deer[1])));

        play.Go(VillagePlay.Street);
        play.SaveAndLoad();
        for (int day = 0; day < 5; day++) play.Rest(24);
        play.Go(VillagePlay.FarMoor);
        // Fifteen points at four an hour are gone with the fourth hour. One is born four days after that, though nobody came by.
        herd = play.Village.Ledger.KnowHerd("deer", 6);
        Assert.Equal((Fate.Dead, 4), (play.Village.Ledger.FateOf(deer[0]), Math.Round((play.Village.Ledger.FateSince(deer[0]) - shot) / Hour, 6)));
        Assert.Equal((6, shot + 4 * Hour + 4 * VillageMap.Day), (herd.Count, play.Village.Ledger.Read().Herds.Single().LastBorn!.Value));
        Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(deer[1]));
        Assert.Equal(0, play.Missing(deer[1]), 6);
    });

    [Fact]
    public void Left_behind_with_venom_in_them_the_guard_falls_on_the_second_day_and_is_well_again_on_the_tenth() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillagePlay.FarMoor);
        ActorId guard = play.Village.Guard;
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(guard));
        foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("a fall"));
        play.Village.Bodies.Give(guard, Ailments.Venom, 4, 2 * VillageMap.Day);
        double from = play.Village.Roster.Now;
        for (int day = 0; day < 10; day++)
        {
            play.Rest(24);
            if (day == 4) play.SaveAndLoad();
        }
        play.Go(VillagePlay.Street);
        // Down after 35 hours, no better until the venom is gone after 48, and up with a quarter of the health twelve hours later.
        Assert.Equal((Fate.Alive, 60), (play.Village.Ledger.FateOf(guard), Math.Round((play.Village.Ledger.FateSince(guard) - from) / Hour, 6)));
        Assert.Equal(0, play.Missing(guard), 9);
    });

    [Fact]
    public void Venom_on_a_weapon_dries_up_after_a_day() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        play.Village.Smear(play.Village.Player);
        play.Rest(23);
        play.SaveAndLoad();
        Assert.DoesNotContain(play.Village.Happenings, one => one is { What: "smear", Why: "dry" });
        play.Rest(2);
        Assert.Contains(play.Village.Happenings, one => VillageWords.Say(one) == "The venom on your weapons has dried up.");
        play.Village.Harm.Hurt(play.Village.Guard, new Blow(1, "sword", play.Village.Player));
        Assert.Null(play.Village.PoisonedFor(play.Village.Guard));
    });

    /// <summary>From the pack with the keyboard: opened, a line further down, used. It is still there after a save.</summary>
    [Fact]
    public void Smeared_by_key_it_goes_with_the_next_wound_and_with_no_other() => Loaded.InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Village.Village Village() => ((VillageScene)stage.Scene).Village;
        window.Update(60);
        Village().Take(Village().Of("wolf-1"), "venom", 1);
        foreach (KeyboardControl key in (KeyboardControl[])[KeyboardControl.KeyI, KeyboardControl.ArrowRight, KeyboardControl.KeyE])
        {
            window.Send(Window.Edge(key, InputEdge.Pressed), Window.Edge(key, InputEdge.Released));
            window.Update(2);
        }
        Assert.Equal(("3 bandage", "There is venom on your weapons, for the next wound you give."), (Village().PackOf(Village().Player).ToString(), Said().Last()));
        // One at a time.
        Village().Take(Village().Of("wolf-2"), "venom", 1);
        window.Update(180);
        Assert.Equal("There is venom on your weapons already.", stage.Actions.WouldRefuse(new("smear", "venom"))?.Why);

        stage.Reload();
        window.Update(2);
        ActorId guard = Village().Guard, folk = Village().Of("folk-1");
        foreach (ActorId who in (ActorId[])[guard, folk]) Village().Harm.Hurt(who, new Blow(1, "sword", Village().Player));
        Assert.Equal((true, false), (Village().PoisonedFor(guard) > 0, Village().PoisonedFor(folk) > 0));
        Assert.Null(stage.Actions.WouldRefuse(new("smear", "venom")));

        IEnumerable<string> Said()
        {
            List<Happening> all = [];
            stage.Scene.HappenedSince(0, all);
            return all.Select(VillageWords.Say);
        }
    });
}
