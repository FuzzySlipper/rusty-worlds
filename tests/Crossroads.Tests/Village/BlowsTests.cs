using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Village;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>How many blows someone has struck, which their dice go by, is kept while there is something else to keep of them.</summary>
public sealed class BlowsTests
{
    /// <summary>What the dice say is told as chance, and a building by its name (docs/developer-tools.md, "Why a blow missed").</summary>
    [Fact]
    public void A_blow_that_misses_says_whether_it_was_chance_or_a_building() => VillagePlay.Run(homely: false, play =>
    {
        play.Step();
        Crossroads.Village.Village village = play.Village;
        StrikeLog log = village.Strikes.Log!;
        log.Switch(true);
        ActorId guard = village.Guard, player = village.Player;
        // The dice go by how many blows there were, so blows that meet nobody bring it to where they say no.
        MortalRules dice = new(seed: 7);
        int misses = Enumerable.Range(1, 200).First(number => dice.Hurts("sword", "guard", "player", number) is null);
        Assert.Equal(("guard", true), (Strikes() is var lands ? lands.Whom : "", lands.Landed));
        while (village.Save().People.Blows["player"] < misses) village.BlowOf(player, Crossroads.Village.Village.Sword, guard, out _);
        LoggedStrike missed = Strikes();
        Assert.Equal(("guard", false, "by chance"), (missed.Whom, missed.Landed, missed.Says));

        // Into a wall right before the player, with nobody in between whom it could have passed.
        Box wall = VillageMap.Boxes.Where(one => one.Size.Y > 1.9f && one.Size.X < 12 && one.Size.Z < 12).MinBy(one => Vector3.Distance(one.Centre, VillagePlay.Street));
        play.Go((wall.Centre + Vector3.UnitZ * (wall.Size.Z / 2 + .6f)) with { Y = 0 });
        LoggedStrike shot = Next("shoot", -Vector3.UnitZ, null);
        Assert.NotNull(VillageMap.SolidAt(shot.StoppedAt!.Value));
        Assert.Equal((VillageMap.SolidAt(shot.StoppedAt.Value), $"stopped by {shot.Between}"), (shot.Between, shot.Says));

        // Asks again and again, because one who is out of breath is refused.
        LoggedStrike Next(string deed, Vector3? aim, ActorId? at)
        {
            long before = log.Last.LastOrDefault()?.Number ?? 0;
            for (int i = 0; i < 1200; i++)
            {
                village.Strikes.Begin(player, deed, aim, at);
                play.Step();
                if (log.Last.FirstOrDefault(one => one.Number > before && one.By == "player") is { } one) return one;
            }
            throw new InvalidOperationException("The player never struck.");
        }

        LoggedStrike Strikes()
        {
            play.Go(village.Roster.StandingOf(guard).Feet + Vector3.UnitZ);
            return Next("strike", null, guard);
        }
    });

    [Fact]
    public void The_count_of_someones_blows_keeps_nobody_in_the_save() => VillagePlay.Run(homely: false, play =>
    {
        ActorId guard = play.Village.Guard, folk = play.Village.Of("folk-1"), wolf = play.Village.Of("wolf-1");
        for (int i = 0; i < 3; i++) foreach (ActorId one in (ActorId[])[guard, folk]) play.Village.BlowOf(one, Crossroads.Village.Village.Sword, wolf, out _);
        play.Village.Harm.Hurt(guard, new Blow(1, "a fall"));
        Assert.Equal(new Dictionary<string, int> { ["folk-1"] = 3, ["guard"] = 3 }, play.Village.Save().People.Blows);

        // Here both counts are kept, also through a save.
        play.SaveAndLoad();
        Assert.Equal(3, play.Village.Save().People.Blows["folk-1"]);

        // Out of the player's sight the guard's wound still is worth an entry, and with it the count. Folk-1 is as ever.
        play.Go(VillagePlay.FarMoor);
        play.Until(() => play.Village.Roster.PresenceOf(play.Village.Of("folk-1")) == Presence.Away && play.Village.Roster.PresenceOf(play.Village.Guard) == Presence.Away, 600, "both are away");
        Assert.Equal(3, play.Village.Save().People.Blows["guard"]);
        Assert.False(play.Village.Save().People.Blows.ContainsKey("folk-1"));
        Assert.DoesNotContain(play.Village.Save().People.Ledger.Entries, entry => entry.Id == folk);
    });

    [Fact]
    public void Saving_mid_swing_and_with_an_arrow_in_the_air_keeps_both_and_lands_them() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        ActorId guard = play.Village.Guard, player = play.Village.Player;
        play.Go(play.Village.Roster.StandingOf(guard).Feet + Vector3.UnitZ);

        // Save halfway through a sword swing: it finishes and hurts the guard after loading.
        double before = play.Village.HealthOf(guard);
        Assert.True(play.Village.Strikes.Begin(player, "strike", null, guard));
        for (int i = 0; i < 4; i++) play.Step();
        Assert.True(play.Village.Attacking);
        play.SaveAndLoad();
        Assert.True(play.Village.Attacking);
        play.Until(() => !play.Village.Attacking, 120, "the swing finishes");
        Assert.True(play.Village.HealthOf(guard) < before, "the saved swing landed");

        // Stand back, loose an arrow, save while it flies, and verify it still lands after loading.
        play.Go(play.Village.Roster.StandingOf(guard).Feet + Vector3.UnitZ * 8);
        play.Until(() => play.Village.Strikes.Begin(player, "shoot", -Vector3.UnitZ, null), 300, "enough breath to shoot");
        play.Until(() => play.Village.ArrowFlies, 60, "arrow leaves the bow");
        double beforeArrow = play.Village.HealthOf(guard);
        play.SaveAndLoad();
        Assert.True(play.Village.ArrowFlies);
        play.Until(() => !play.Village.ArrowFlies, 120, "arrow finishes flying");
        Assert.True(play.Village.HealthOf(guard) < beforeArrow, "the saved arrow landed");
    });
}
