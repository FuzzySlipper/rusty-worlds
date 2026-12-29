using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Tests.Living;
using RustyWorlds.Tests.Roads;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// A protected person can be hurt and downed by anything, and dies only by a separate, deliberate request. Each way that
/// health can change is tried on one who is protected and on one who isn't, here and away.
/// </summary>
public sealed partial class ProtectedTests
{
    /// <summary>Every way that someone's health can come to nothing in play.</summary>
    private static readonly Dictionary<string, Action<Hamlet, ActorId>> Ways = new()
    {
        ["a blow"] = (game, who) => game.Harm.Hurt(who, new Blow(50, "bite")),
        ["everything at once"] = (game, who) => game.Harm.Hurt(who, Blow.Everything("spell")),
        ["a blow while down"] = (game, who) =>
        {
            game.Harm.Hurt(who, new Blow(10, "bite"));
            game.Harm.Hurt(who, Blow.Everything("bite"));
        },
        ["new numbers that keep the wounds"] = (game, who) =>
        {
            game.Harm.Hurt(who, new Blow(9, "bite"));
            game.Harm.Renew(who, game.Numbers("child"), Renewal.Kept, "changed");
        },
        ["the game writing the track itself"] = (game, who) =>
        {
            using (Visit visit = game.Roster.Visit(who)) visit.Actor.Get<StatsComponent>().GetTrack(Hamlet.Life).SetCurrent(0);
            game.Harm.Check(who, "poison");
        },
        ["a maximum brought down to nothing"] = (game, who) =>
        {
            // The test game doesn't keep a changed maximum, so it is checked while they are looked at.
            using Visit visit = game.Roster.Visit(who);
            visit.Actor.Get<StatsComponent>().GetStat(Hamlet.MostLife).BaseValue = 0;
            game.Harm.Check(who, "a curse");
        },
        ["healing that gives nothing after it was written away"] = (game, who) =>
        {
            using (Visit visit = game.Roster.Visit(who)) visit.Actor.Get<StatsComponent>().GetTrack(Hamlet.Life).SetCurrent(0);
            game.Harm.Heal(who, 0, "salve");
        },
        ["catching up with the time away"] = (game, who) =>
        {
            game.OnCatchUp = (caught, lapse) => game.Harm.Hurt(caught, new Blow(lapse.Elapsed, "the cold"));
            game.Roster.Leave(who);
            game.Roster.Step(0);
            game.Roster.Step(500);
            game.Roster.Visit(who).Dispose();
            game.OnCatchUp = null;
        },
        ["a jump in time"] = (game, who) =>
        {
            game.OnCatchUp = (caught, lapse) => game.Harm.Hurt(caught, new Blow(lapse.Elapsed, "the cold"));
            game.Roster.Jump(500);
            // Nobody away is told of a jump; they are caught up when next looked at.
            game.Harm.Check(who, "the cold");
            game.OnCatchUp = null;
        },
        ["harm in answer to harm"] = (game, who) =>
        {
            game.OnHurt = hurt =>
            {
                game.OnHurt = null;
                game.Harm.Hurt(hurt, Blow.Everything("thorns"));
            };
            game.Harm.Hurt(who, new Blow(1, "bite"));
        },
    };

    public static TheoryData<string, bool> EveryWay()
    {
        TheoryData<string, bool> all = [];
        foreach (string way in Ways.Keys)
            foreach (bool away in new[] { false, true }) all.Add(way, away);
        return all;
    }

    [Theory]
    [MemberData(nameof(EveryWay))]
    public void Whatever_takes_the_last_of_their_health_the_protected_go_down_and_others_die(string way, bool away)
    {
        foreach (bool safe in new[] { true, false })
        {
            Hamlet game = new();
            if (safe) game.Protected.Add(Hamlet.Gate);
            ActorId guard = game.PutGuard();
            // Someone away has a time that they are worked out to only once something has happened to them.
            game.Ledger.Note(guard, "met");
            if (away)
            {
                game.Roster.Leave(guard);
                game.Roster.Step(0);
            }
            Assert.Equal(safe, game.Harm.Protects(guard));
            Ways[way](game, guard);
            Assert.Equal(safe ? Fate.Down : Fate.Dead, game.Ledger.FateOf(guard));
            Assert.Single(game.Told, line => line.StartsWith($"{guard} {(safe ? "Down" : "Dead")}"));

            Hamlet loaded = new(game.Ledger.Read(), game.Roster.Now);
            if (safe) loaded.Protected.Add(Hamlet.Gate);
            Assert.Equal(safe ? Fate.Down : Fate.Dead, loaded.Ledger.FateOf(guard));
            Assert.Equal(safe ? Fate.Alive : Fate.Dead, loaded.Harm.Heal(guard, 5, "salve").Is);
            Assert.Equal(!safe, loaded.Harm.KillOnPurpose(guard, "the story") is { Died: false });
            Assert.Equal((Fate.Dead, Fate.Dead), (loaded.Ledger.FateOf(guard), loaded.Harm.Heal(guard, 5, "salve").Is));
        }
    }

    [Fact]
    public void Health_the_game_wrote_away_itself_leaves_them_standing_until_someone_checks()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Roster.TryGet(guard, out Actor? actor);
        actor!.Get<StatsComponent>().GetTrack(Hamlet.Life).SetCurrent(0);
        game.Roster.Step(1);
        Assert.Equal(Fate.Alive, game.Ledger.FateOf(guard));
        Assert.True(game.Harm.Check(guard, "poison").Died);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mark_on_one_person_comes_before_what_the_game_says_of_all_like_them(bool townIsSafe)
    {
        Hamlet game = new();
        if (townIsSafe) game.Protected.Add(Hamlet.Gate);
        ActorId guard = game.PutGuard();
        game.Ledger.Protect(guard, !townIsSafe);
        Assert.Equal(!townIsSafe, game.Harm.Protects(guard));

        // The mark is kept when they have left and the game is loaded again, and through any change of parts.
        game.Roster.Leave(guard);
        game.Roster.Step(0);
        Hamlet loaded = new(game.Ledger.Read());
        if (townIsSafe) loaded.Protected.Add(Hamlet.Gate);
        loaded.Harm.Renew(guard, loaded.Numbers("captain"), Renewal.Fresh, "promoted");
        Assert.Equal(townIsSafe ? Fate.Dead : Fate.Down, loaded.Harm.Hurt(guard, Blow.Everything("bite")).Is);

        ActorId other = loaded.Ledger.Know(ActorOrigin.Seeded(Hamlet.Gate, "captain"));
        Assert.Equal(townIsSafe ? Fate.Down : Fate.Dead, loaded.Harm.Hurt(other, Blow.Everything("bite")).Is);
    }

    [Fact]
    public void A_mark_taken_off_leaves_nothing_behind()
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = game.PutGuard();
        game.Ledger.Protect(guard, false);
        Assert.Single(game.Ledger.Read().Entries);
        game.Ledger.Protect(guard, null);
        Assert.True(game.Harm.Protects(guard));
        Assert.Empty(game.Ledger.Read().Entries);
    }

    [Fact]
    public void A_story_kill_in_answer_to_the_blow_stays_a_death()
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = game.PutGuard();
        game.OnHurt = who => game.Harm.KillOnPurpose(who, "the story");
        Assert.Equal(Fate.Dead, game.Harm.Hurt(guard, new Blow(50, "bite")).Is);
        Assert.Equal([$"{guard} Dead by nobody: the story"], game.Told.Where(line => line.Contains(" by ")));
    }

    [Fact]
    public void Killing_on_purpose_needs_a_reason() =>
        Assert.Throws<ArgumentException>(() =>
        {
            Hamlet game = new();
            game.Harm.KillOnPurpose(game.PutGuard(), "");
        });

    /// <summary>
    /// Every later way someone can lose their health — shots, blasts and chains of them, zones, periodic effects, a night
    /// passing at once, driver and guard on the road, and unseen away fights — downs the protected and kills everyone else,
    /// each with a save and load in between.
    /// </summary>
    [Theory]
    [InlineData("a shot")]
    [InlineData("a blast")]
    [InlineData("a chain of blasts")]
    [InlineData("a zone")]
    [InlineData("an effect that acts by itself (here)")]
    [InlineData("an effect that acts by itself (away)")]
    [InlineData("a night that passes at once (here)")]
    [InlineData("a night that passes at once (away)")]
    [InlineData("a driver on the road")]
    [InlineData("a guard on the road")]
    [InlineData("a fight that nobody sees")]
    public void Later_ways_down_the_protected_and_kill_others_with_a_save_in_between(string way)
    {
        foreach (bool safe in new[] { true, false })
        {
            switch (way)
            {
                case "a shot":
                    Shot(safe);
                    break;
                case "a blast":
                    Blast(safe, chain: false);
                    break;
                case "a chain of blasts":
                    Blast(safe, chain: true);
                    break;
                case "a zone":
                    Zone(safe);
                    break;
                case "an effect that acts by itself (here)":
                    EffectByItself(safe, away: false);
                    break;
                case "an effect that acts by itself (away)":
                    EffectByItself(safe, away: true);
                    break;
                case "a night that passes at once (here)":
                    NightAtOnce(safe, away: false);
                    break;
                case "a night that passes at once (away)":
                    NightAtOnce(safe, away: true);
                    break;
                case "a driver on the road":
                    OnTheRoad(safe, driver: true);
                    break;
                case "a guard on the road":
                    OnTheRoad(safe, driver: false);
                    break;
                case "a fight that nobody sees":
                    UnseenFight(safe);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(way), way, null);
            }
        }
    }

    private static void Shot(bool safe)
    {
        Hamlet first = new();
        if (safe) first.Protected.Add(Hamlet.Gate);
        ActorId guard = first.PutGuard();
        first.Ledger.Note(guard, "watched");
        // Save and load before the shot is fired.
        Hamlet game = new(first.Ledger.Read(), first.Roster.Now) { HarmOf = static _ => 50 };
        if (safe) game.Protected.Add(Hamlet.Gate);
        game.Roster.Belong(Hamlet.Gate, [new(ActorOrigin.Seeded(Hamlet.Gate, "guard"), Hamlet.Post)]);
        ActorId archer = game.Roster.Make(ActorOrigin.Made("captain"), new Spot(Hamlet.Gate, new(2, 0, 0)));
        game.Roster.Step(game.Roster.Now);
        game.Roster.TryGet(archer, out Actor? actor);
        actor!.Add(new Doing());
        Assert.True(game.Strikes.Begin(archer, "shoot", Vector3.UnitZ));
        for (int i = 0; i < 60 && game.Ledger.FateOf(guard) == Fate.Alive; i++) game.Strikes.Step(1 / 60f);
        CheckHamletAfter(game, guard, safe);
    }

    private static void Blast(bool safe, bool chain)
    {
        (Hamlet first, BlastTests.Powder powder1) = BlastTests.Field();
        powder1.Harm = 90;
        if (safe) first.Protected.Add(Hamlet.Gate);
        ActorId guard = first.Ledger.Know(ActorOrigin.Seeded(Hamlet.Gate, "guard"));
        first.Ledger.Note(guard, "watched");
        Spot guardSpot = new(Hamlet.Gate, chain ? new(5, 0, 0) : new(1, 0, 0));
        first.Roster.Belong(Hamlet.Gate, [new(ActorOrigin.Seeded(Hamlet.Gate, "guard"), guardSpot)]);
        first.Roster.Step(0);
        Breakable firstBarrel = new(1, new(-.3f, 0, -.3f), new(.3f, .9f, .3f));
        Breakable secondBarrel = new(2, new(2.7f, 0, -.3f), new(3.3f, .9f, .3f));
        if (chain)
        {
            first.Seals.AddRange([firstBarrel, secondBarrel]);
            powder1.SetsOff = thing => thing.Key == 2 ? new(powder1.Barrel, .15f) : null;
            powder1.WhenOver = () => first.Seals.RemoveAll(one => one.Key == powder1.Went[^1].Thing?.Key);
            // First barrel detonates and lights the second barrel's fuse; guard is outside barrel 1's reach (4 m).
            first.Blasts!.GoesOff(new Burst(powder1.Barrel, Hamlet.Gate, new(0, .5f, 0)) { Thing = firstBarrel });
            Assert.Equal(Fate.Alive, first.Ledger.FateOf(guard));
            Assert.Equal(1, first.Blasts.Lit.Length);
        }
        else
        {
            Assert.True(first.Blasts!.Lights(new Lit(powder1.Barrel, Hamlet.Gate, new(0, .5f, 0), null) { Fuse = .15f }));
        }

        // Save and load while the fuse is burning.
        JsonSerializerOptions json = new() { IncludeFields = true };
        string litJson = JsonSerializer.Serialize(first.Blasts.Save(), json);
        (Hamlet loaded, BlastTests.Powder powder2) = BlastTests.Field(game: new Hamlet(first.Ledger.Read(), first.Roster.Now));
        powder2.Harm = 90;
        if (safe) loaded.Protected.Add(Hamlet.Gate);
        if (chain) loaded.Seals.Add(secondBarrel);
        loaded.Roster.Belong(Hamlet.Gate, [new(ActorOrigin.Seeded(Hamlet.Gate, "guard"), guardSpot)]);
        loaded.Roster.Step(loaded.Roster.Now);
        loaded.Blasts!.Restore(JsonSerializer.Deserialize<LitState[]>(litJson, json)!, _ => powder2.Barrel);

        for (int i = 0; i < 60 && loaded.Ledger.FateOf(guard) == Fate.Alive; i++) loaded.Strikes.Step(1 / 60f);
        CheckHamletAfter(loaded, guard, safe);
    }

    private static void Zone(bool safe)
    {
        EffectKind burns = new("burns") { Every = 1, AtOnce = true, Takes = static (_, _) => 10 };
        ZoneKind fire = new("fire", burns, ZoneShape.Round(2, 1.5f));
        Ward ward = new([burns], zones: [fire]) { MendsBy = static (_, _) => 0 };
        ward.Admit("deer");
        ActorId deer = ward.Of("deer");
        if (safe) ward.Ledger.Protect(deer, true);
        ward.Zones.Lay(fire, Ward.Place, Vector3.Zero);
        ward.Play(4.5, .5);
        Assert.Equal(Fate.Alive, ward.Ledger.FateOf(deer));

        // Save and load mid-zone.
        ward = ward.SaveAndLoad("deer");
        deer = ward.Of("deer");
        ward.Play(8, .5);
        CheckWardAfter(ward, deer, safe);
    }

    private static void EffectByItself(bool safe, bool away)
    {
        int acts = 0;
        EffectKind venom = new("venom") { Every = 1, Takes = static (_, _) => 10, Acts = _ => acts++ };
        Ward ward = new([venom]) { MendsBy = static (_, _) => 0 };
        ward.Admit("deer");
        ActorId deer = ward.Of("deer");
        if (safe) ward.Ledger.Protect(deer, true);
        ward.Give("deer", venom, lasts: 20);
        if (away) ward.Leave("deer");
        ward.Play(5, 1);

        // Save and load halfway through the effect.
        ward = away ? ward.SaveAndLoad() : ward.SaveAndLoad("deer");
        deer = ward.Of("deer");
        ward.Play(6, 1);
        if (away) ward.Roster.Visit(deer).Dispose();
        Assert.True(acts > 0);
        CheckWardAfter(ward, deer, safe);
    }

    private static void NightAtOnce(bool safe, bool away)
    {
        EffectKind bleed = new("bleed") { Same = "poison", Every = 1, Takes = static (_, _) => .5 };
        Ward ward = new([bleed]) { MendsBy = static (_, _) => 0 };
        ward.Admit("deer");
        ActorId deer = ward.Of("deer");
        if (safe) ward.Ledger.Protect(deer, true);
        ward.Give("deer", bleed, lasts: 8 * Ward.Hour);
        if (away) ward.Leave("deer");
        ward.Sleep(2 * Ward.Hour);

        // Save and load midway through the night, then let the rest of the night pass at once.
        ward = away ? ward.SaveAndLoad() : ward.SaveAndLoad("deer");
        deer = ward.Of("deer");
        ward.Sleep(6 * Ward.Hour);
        if (away) ward.Roster.Visit(deer).Dispose();
        Assert.Contains(ward.Told, line => line.StartsWith($"200 deer {(safe ? "Down" : "Dead")}", StringComparison.Ordinal));
        if (safe) Assert.DoesNotContain(ward.Told, line => line.Contains("deer Dead", StringComparison.Ordinal));
        CheckWardAfter(ward, deer, safe);
    }

    private static void OnTheRoad(bool safe, bool driver)
    {
        Carters first = new Carters().SetOut(guards: 1);
        ActorOrigin targetOrigin = driver ? Carters.Driver : Carters.First;
        ActorId target = first.Know(targetOrigin);
        if (safe) first.Game.Ledger.Protect(target, true);
        first.Wound(targetOrigin, 25);
        first.Play(10);

        // Save and load while under way on the road.
        Carters loaded = first.SaveAndLoad();
        target = loaded.Know(targetOrigin);
        loaded.Rest(60);
        Assert.Equal(safe ? Fate.Down : Fate.Dead, loaded.Game.Ledger.FateOf(target));

        // Save and load again after the lethal road wound, then verify healing and deliberate kill.
        Carters after = loaded.SaveAndLoad();
        target = after.Know(targetOrigin);
        Assert.Equal(safe ? Fate.Down : Fate.Dead, after.Game.Ledger.FateOf(target));
        Assert.Equal(safe ? Fate.Alive : Fate.Dead, after.Game.Harm.Heal(target, 5, "salve").Is);
        Assert.Equal(!safe, after.Game.Harm.KillOnPurpose(target, "the story") is { Died: false });
        Assert.Equal((Fate.Dead, Fate.Dead), (after.Game.Ledger.FateOf(target), after.Game.Harm.Heal(target, 5, "salve").Is));
    }

    private static void UnseenFight(bool safe)
    {
        Hamlet first = new();
        if (safe) first.Protected.Add(Hamlet.Gate);
        ActorId defender = first.PutGuard();
        ActorId raider = first.Ledger.Know(ActorOrigin.Seeded(Hamlet.Mill, "captain"));
        first.Ledger.Note(defender, "at-post");
        first.Roster.Leave(defender);
        first.Roster.Step(0);

        // Round 1 of an unseen away fight at t = 10 wounds the defender halfway.
        first.Roster.Jump(10);
        Assert.Equal(Fate.Alive, first.Harm.Hurt(defender, new Blow(5, "raid", raider)).Is);

        // Save and load mid-fight while both fighters remain away.
        Hamlet loaded = new(first.Ledger.Read(), first.Roster.Now);
        if (safe) loaded.Protected.Add(Hamlet.Gate);
        loaded.Roster.Jump(20);
        loaded.Harm.Hurt(defender, new Blow(10, "raid", raider));
        CheckHamletAfter(loaded, defender, safe);
    }

    private static void CheckHamletAfter(Hamlet game, ActorId who, bool safe)
    {
        Assert.Equal(safe ? Fate.Down : Fate.Dead, game.Ledger.FateOf(who));
        Hamlet reloaded = new(game.Ledger.Read(), game.Roster.Now);
        if (safe) reloaded.Protected.Add(Hamlet.Gate);
        Assert.Equal(safe ? Fate.Down : Fate.Dead, reloaded.Ledger.FateOf(who));
        Assert.Equal(safe ? Fate.Alive : Fate.Dead, reloaded.Harm.Heal(who, 5, "salve").Is);
        Assert.Equal(!safe, reloaded.Harm.KillOnPurpose(who, "the story") is { Died: false });
        Assert.Equal((Fate.Dead, Fate.Dead), (reloaded.Ledger.FateOf(who), reloaded.Harm.Heal(who, 5, "salve").Is));
    }

    private static void CheckWardAfter(Ward ward, ActorId who, bool safe)
    {
        Fate expected = safe ? Fate.Down : Fate.Dead;
        Assert.Equal(expected, ward.Ledger.FateOf(who));
        Ward reloaded = ward.SaveAndLoad();
        who = reloaded.Of("deer");
        Assert.Equal(expected, reloaded.Ledger.FateOf(who));
        if (safe)
        {
            reloaded.Bodies.EndAll(who, static effect => effect.Kind == Ward.OutCold, Ending.Cured);
            Assert.Equal(Fate.Alive, reloaded.Harm.Heal(who, 10, "salve").Is);
            Assert.True(reloaded.Harm.KillOnPurpose(who, "the story").Died);
        }
        else
        {
            Assert.False(reloaded.Harm.KillOnPurpose(who, "the story").Died);
        }
        Assert.Equal((Fate.Dead, Fate.Dead), (reloaded.Ledger.FateOf(who), reloaded.Harm.Heal(who, 10, "salve").Is));
    }

    /// <summary>
    /// Every caller of <c>Become</c> in Worlds, Crossroads and Words. A new way to change someone's fate past <see cref="Harm"/>
    /// (including an unqualified <c>Become(...)</c> call inside <see cref="Ledger"/>) fails the check until somebody has thought about protection.
    /// </summary>
    private static readonly (string File, string Line, string For)[] FateCallers =
    [
        ("src/RustyWorlds/Actors/Harm.cs", "return new HarmDone(lost, was, Become(who, visit.Actor, Fate.Dead, new Blow(0, reason, by), onPurpose: true));", "KillOnPurpose calls Harm.Become"),
        ("src/RustyWorlds/Actors/Harm.cs", "return Become(who, actor, without, blow, onPurpose: false);", "zero-health transition calls Harm.Become"),
        ("src/RustyWorlds/Actors/Harm.cs", "return was == Fate.Down && rules.GetsUp(who, actor, health) ? Become(who, actor, Fate.Alive, blow, onPurpose: false) : was;", "recovery transition calls Harm.Become"),
        ("src/RustyWorlds/Actors/Harm.cs", "ledger.Become(line, fate, roster.TimeOf(who));", "changes fate through Harm, which enforces protection"),
        ("src/RustyWorlds/Actors/Roster.cs", "ledger.Become(line, Fate.Removed, TimeOf(who));", "deliberate out-of-play removal with a reason"),
        ("src/RustyWorlds/Actors/Ledger.cs", "line.Become(fate, now);", "Ledger.Become writes the line"),
        ("src/RustyWorlds/Actors/Ledger.cs", "line.Become(entry.Fate, entry.FateSince);", "restores a saved fate"),
        ("crossroads/Cubes/CubeScene.cs", "if (way != chosen.Now) Become(chosen.Now);", "unrelated CubeScene mode switch"),
    ];

    [Fact]
    public void Only_named_places_change_someones_fate_in_the_ledger()
    {
        // Sanity-check the matcher itself: unqualified calls inside Ledger must match, declarations must not.
        Assert.Matches(CallsBecome(), "        Become(line, Fate.Removed, 0);");
        Assert.Matches(CallsBecome(), "        ledger.Become(line, fate, now);");
        Assert.DoesNotMatch(CallsBecome(), "    internal void Become(Line line, Fate fate, double now)");
        Assert.DoesNotMatch(CallsBecome(), "    private Fate Become(ActorId who, Actor actor, Fate fate, in Blow blow, bool onPurpose)");

        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "docs", "actors.md"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository isn't here.");
        HashSet<(string, string, string)> found = [];
        List<string> others = [];
        foreach (string folder in (string[])["src", "crossroads", "words"])
            foreach (string path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                string file = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (file.Contains("/obj/") || file.Contains("/bin/")) continue;
                int number = 0;
                foreach (string line in File.ReadLines(path))
                {
                    number++;
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal) || !CallsBecome().IsMatch(line)) continue;
                    if (FateCallers.FirstOrDefault(caller => caller.File == file && line.Contains(caller.Line, StringComparison.Ordinal)) is { File: not null } known) found.Add(known);
                    else others.Add($"{file}:{number}: {line.Trim()}");
                }
            }
        Assert.True(others.Count == 0, "These call Become outside the named paths. Every way to die in play must go through Harm so protected people are safe.\n" + string.Join('\n', others));
        Assert.Empty(FateCallers.Except(found));
    }

    [GeneratedRegex(@"(?<!\b(?:void|Fate|Way)\s+)\bBecome\s*\(")]
    private static partial Regex CallsBecome();
}
