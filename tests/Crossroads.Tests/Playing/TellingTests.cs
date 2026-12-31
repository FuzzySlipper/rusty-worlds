using System.Numerics;
using System.Text.RegularExpressions;
using Crossroads.Tests.Village;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Playing;

/// <summary>Everything the village can tell of, brought about and told to a player who sees nobody.</summary>
public sealed class TellingTests
{
    private static readonly Regex Names = new(@"\b(guard|keeper|cousin|(folk|wolf|deer|raider|robber|outlaw|trader)(-\d+)?)\b", RegexOptions.IgnoreCase);
    private static readonly Vector3 Moor = new(-13, 0, -30);

    /// <summary>What has been told of so far, by its kind, and how many of the sentences would have named someone to a player who sees them.</summary>
    private readonly HashSet<string> kinds = [];
    private int naming;

    [Fact]
    public void With_everyone_out_of_sight_no_sentence_of_any_kind_names_anyone()
    {
        Night();
        Morning();
        Dealings();
        Fight();
        Imprisoned();
        Robbed();
        Assert.Equal(VillageWords.Sentences.Keys.Order(), kinds.Order());
        Assert.True(naming > 30, $"Only {naming} sentences would have named anyone.");
    }

    /// <summary>On the moor in the rain: a wolf, the cold, poison and hunger.</summary>
    private void Night() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(Moor);
        play.Village.Take(play.Village.Keeper, "apple", 1);
        Assert.Equal(Passing.Stopped, play.Village.Hours.Rest(8));
        play.Village.Hours.GoOn();
        play.Village.Harm.Hurt(play.Village.Player, new Blow(20, "teeth", play.Village.Of("wolf-1")));
        play.Village.Dress(play.Village.Player, 1, .05);
        foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("sword", play.Village.Player));
        play.Step(2);
        play.Rest(8);
        Tell(play);
        play.Go(VillageMap.Stall);
        for (int i = 0; i < 8; i++) play.Rest(12);
        Tell(play);
    }, hour: 22);

    /// <summary>A room for the night with a story in it, and then what the stall wants.</summary>
    private void Dealings() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillageMap.Inn);
        play.Village.Take(play.Village.Keeper, "coin", 1);
        play.Village.Hours.HireRoom();
        play.Rest(8);
        play.Go(VillageMap.Stall);
        play.Until(() => play.Village.Hours.Venison!.Has(KeepersVenison.Asks), 700, "the keeper asks");
        ActorId deer = Hunted(play);
        play.Go(VillageMap.Stall);
        play.Until(() => play.Village.Hours.Venison!.End == KeepersVenison.Kept, 700, "the venison is taken");
        play.Go(VillageMap.Gateway);
        Assert.Equal(Passing.Over, play.Village.Hours.SetOut());
        play.Village.Hours.SetOut(0);
        play.Village.Hours.GiveUp();
        Tell(play);
    }, hour: 22);

    /// <summary>Everything one can do with people, and what becomes of blows and arrows.</summary>
    private void Morning() => VillagePlay.Run(homely: true, play =>
    {
        ActorId keeper = play.Village.Keeper, folk = play.Village.Of("folk-1");
        play.Step(5);
        play.Village.Smear(play.Village.Player);
        foreach (float high in (float[])[.4f, .8f, 3])
        {
            play.ShootAt(keeper, high);
            play.Step(150);
        }
        play.Village.Controls.Press("strike");
        play.Step(60);
        play.Use(keeper);
        play.Use(keeper);
        play.Step();
        play.Use(keeper);
        play.Step(5);
        play.Village.Harm.Hurt(folk, new Blow(1000, "a fall"));
        play.Use(folk);
        play.Village.Harm.Hurt(play.Village.Guard, new Blow(1000, "a raid"));
        play.Use(Hunted(play));
        play.Village.Harm.Hurt(play.Village.Player, Blow.Everything("teeth", play.Village.Of("wolf-1")));
        play.Rest(1);
        Tell(play);
    });

    /// <summary>Blows that go wide, which they do only under the other rules, of the player's and of others, until they are out of breath.</summary>
    private void Fight() => VillagePlay.Run(homely: false, play =>
    {
        play.Step();
        ActorId wolf = play.Village.Of("wolf-1"), guard = play.Village.Guard, player = play.Village.Player;
        for (int i = 0; i < 100; i++)
        {
            play.Village.BlowOf(player, Crossroads.Village.Village.Bow, guard, out _);
            play.Village.BlowOf(wolf, Crossroads.Village.Village.Teeth, player, out _);
            play.Village.BlowOf(wolf, Crossroads.Village.Village.Teeth, guard, out _);
        }
        foreach (ActorId who in (ActorId[])[guard, player]) play.Village.Bodies.Change(who, Needs.Stamina, -1);
        Tell(play);
    });

    /// <summary>A month in the cell after eating venison raw, and another two weeks until the pallor is over.</summary>
    private void Imprisoned() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        play.Village.EatRaw(play.Village.Player);
        Tell(play);
        play.Village.Hours.LockUp(piece: double.PositiveInfinity);
        play.Go(VillageMap.Inn);
        play.Village.Hours.LockUp(15 * VillageMap.Day, double.PositiveInfinity);
        Tell(play);
    });

    /// <summary>What there is to say about the robber on the moor: brought to its good end, left until nightfall, and with the guard dead.</summary>
    private void Robbed()
    {
        HashSet<string?> whys = [];
        foreach (string way in (string[])["good", "late", "nobody"])
            VillagePlay.Run(homely: true, play =>
            {
                Hours hours = play.Village.Hours;
                play.Until(() => hours.Robbery!.Has(RobberOnTheMoor.Asks), 600, "the guard has it cried");
                hours.Deals(QuestAnswer.No, null);
                hours.Deals(QuestAnswer.Yes, null);
                hours.Deals(null, null);
                play.Go(RobberOnTheMoor.Holds + Vector3.UnitZ);
                play.Village.Wounds("robber-1");
                play.Village.Comes();
                play.Step(2);
                play.Village.Frees("trader-1");
                play.Step(120);
                if (way != "late") play.Village.Dies(way == "good" ? "robber-1" : "guard");
                play.Step(2);
                play.Go(VillageMap.PlayerStart);
                if (way == "good")
                {
                    hours.Deals(null, null);
                    play.Go(VillageMap.Stall + Vector3.UnitZ * 3);
                    play.Until(() => !hours.Robbery!.IsOpen, 1800, "she is at the stall");
                }
                else if (way == "late") play.Rest(12);
                play.Step(2);
                Assert.False(hours.Robbery!.IsOpen);
                whys.UnionWith(play.Village.Happenings.Where(static one => one.What == "robber").Select(static one => one.Why));
                Tell(play);
            }, robbers: true);
        Assert.Superset(new HashSet<string?> { "asks", "yes", "no", "not yet", "hurt", "she asks", "along", "dead", "paid", "thanks", "dusk, with her", "nobody" }, whys);
    }

    private static ActorId Hunted(VillagePlay play)
    {
        play.Go(new Vector3(-6, 0, -14));
        ActorId deer = play.Village.Roster.Here.First(who => play.Village.Ledger.OriginOf(who).Kind == OriginKind.Born);
        play.Village.Harm.Hurt(deer, Blow.Everything("bow", play.Village.Player));
        play.Village.Search(deer);
        play.Village.Leave(deer, "venison");
        play.Village.Search(deer);
        return deer;
    }

    private void Tell(VillagePlay play)
    {
        // As it goes in the game: what the player sees of it, which is nobody.
        Sight sight = new(new Nobody(play.Village), play.Village.Walkable);
        sight.Look(default, 0);
        Assert.NotEmpty(sight.News);
        // What the guard has cried in the street or says to them, and what comes of it, speaks of three whom they needn't see.
        HashSet<string> cried = [.. play.Village.Happenings.Where(static one => one.What == "robber").Select(VillageWords.Say)];
        foreach (Noticed news in sight.News) if (!cried.Contains(news.Said)) Says(news.Said);

        // And the sentence for each of them, whether or not they would be told it, with everything it has besides whom it is about.
        foreach (Happening one in play.Village.Happenings)
        {
            kinds.Add(one.What);
            if (one.What == "robber") continue;
            if (Names.IsMatch(VillageWords.Say(one))) naming++;
            Says(VillageWords.Say(one with { Who = Unseen(one.Who), By = Unseen(one.By) }));
            Says($"{one.What} {one.With} {one.Why} {one.Sound}", but: one.What is "wolf" or "stopped" ? "wolf" : null);
        }

        static string? Unseen(string? who) => who is null or "player" ? who : Sight.Someone;

        static void Says(string said, string? but = null) => Assert.DoesNotContain(Names.Matches(said), name => name.Value != but);
    }

    /// <summary>The village as someone meets it who sees nobody in it.</summary>
    private sealed class Nobody(Crossroads.Village.Village village) : ISightRules
    {
        public string Self => "player";
        public void About(List<Thing> things) { }
        public void HappenedSince(long number, List<Happening> into) => village.HappenedSince(number, into);
        public string Say(Happening known) => VillageWords.Say(known);
    }
}
