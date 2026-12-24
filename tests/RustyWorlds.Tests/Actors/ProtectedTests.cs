using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// A protected person can be hurt and downed by anything, and dies only by a separate, deliberate request. Each way that
/// health can change is tried on one who is protected and on one who isn't, here and away.
/// </summary>
public sealed class ProtectedTests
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
}
