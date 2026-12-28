using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// A mage against three who come at them on foot, decided by numbers alone: a long fireball from afar, a short shock from near. Nobody dodges and nothing is by chance, so
/// each fight comes out the same every time.
/// </summary>
public sealed class CastFightTests
{
    private const float Seconds = 1 / 60f;

    /// <param name="Won">Who was left standing.</param>
    /// <param name="Life">How much life the mage had then, of sixty.</param>
    /// <param name="Balls">How many fireballs left the hand, and how many shocks.</param>
    /// <param name="Broken">How many spells were broken.</param>
    private sealed record Outcome(string Won, double Life, int Balls, int Shocks, int Broken);

    /// <summary>
    /// Light blows stop no spell, and the mage wins with ease. If the game says that a flinch does, it is harder. Hammers stagger and break one after the other. Whoever is
    /// silenced can only be struck.
    /// </summary>
    [Theory]
    [InlineData("knives", false, false, "the mage", 27, 2, 10, 0)]
    [InlineData("knives", true, false, "the mage", 18, 2, 10, 6)]
    [InlineData("hammers", false, false, "them", 0, 2, 1, 6)]
    [InlineData("knives", false, true, "them", 0, 0, 0, 0)]
    public void It_comes_out_as_the_rules_have_it(string with, bool flinchBreaks, bool silenced, string won, double life, int balls, int shocks, int broken) =>
        Assert.Equal(new Outcome(won, life, balls, shocks, broken), Fight(with, flinchBreaks, silenced));

    /// <summary>
    /// Two mages and a swordsman at one who is seen from inside. With the values for that no two hits come close together, whether they are spells, bursts or blows.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Spells_wait_for_their_turn_among_the_blows(bool pressed)
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field(game: new Hamlet
        {
            Kinds = new() { ["you"] = (1000, new Body(Hamlet.Person)), ["foe"] = (20, new Body(Hamlet.Person)) },
            Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
        });
        game.Attacks["ball"] = new("ball", 30, 1, .4f) { Speed = 15, Starts = .6f, Cast = new(CastTo.Line) { Harms = true, Bursts = new(new Attack("fire", 1.5f, 0, 0)) } };
        game.Attacks["shock"] = new("shock", 2.5f, .5f, .3f) { Cast = new(CastTo.Somebody) { Harms = true } };
        game.Attacks["cut"] = new("cut", 1.4f, .5f, .5f);
        ActorId you = Put(game, "you", new(0, 0, 0));
        (ActorId Who, string With)[] foes = [(Put(game, "foe", new(0, 0, -9)), "ball"), (Put(game, "foe", new(-2, 0, 0)), "shock"), (Put(game, "foe", new(1, 0, 0)), "cut")];
        powder.Spares = met => met != you;
        game.Presses = who => pressed && who == you ? new() { Pause = 0, AtOnce = 2, Knows = 5 } : null;
        List<float> hits = [];
        float now = 0;
        double before = 1000;
        for (; now < 30; now += Seconds)
        {
            foreach ((ActorId who, string with) in foes)
                if (Free(game, who)) game.Strikes.Begin(who, with, at: you);
            game.Strikes.Step(Seconds);
            if (game.LifeOf(you) is var life && life == before) continue;
            hits.Add(now);
            before = life;
        }
        // Each of them has had a turn, and more than one.
        foreach ((ActorId who, string with) in foes) Assert.True(game.Told.Count(told => told == $"{who} began: {with}") > 2, with);
        Assert.True(hits.Count > 20, $"{hits.Count} hits.");
        float nearest = hits.Zip(hits.Skip(1), static (one, next) => next - one).Min();
        if (pressed) Assert.True(nearest > .27f, $"Two came {nearest:0.00} seconds apart.");
        else Assert.True(nearest < .1f, $"None came nearer than {nearest:0.00} seconds.");
    }

    private static Outcome Fight(string with, bool flinchBreaks, bool silenced)
    {
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field(game: new Hamlet
        {
            Kinds = new() { ["mage"] = (60, new Body(Hamlet.Person)), ["foe"] = (30, new Body(Hamlet.Person)) },
            Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
        });
        game.Steps = new();
        game.Attacks["ball"] = new("ball", 30, 1, .4f)
        {
            Speed = 15, Starts = .6f, Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = flinchBreaks, Bursts = new(new Attack("fire", 2.5f, 0, 0)) },
        };
        game.Attacks["shock"] = new("shock", 2.5f, .4f, .3f) { Cast = new(CastTo.Somebody) { Harms = true, FlinchBreaks = flinchBreaks, Slows = false } };
        game.Attacks["knives"] = new("knife", 1.4f, .3f, .6f);
        game.Attacks["hammers"] = new("hammer", 1.4f, .3f, 1.4f) { Heavy = true };
        game.HarmOf = static attack => attack.Name == "shock" ? 9 : 3;
        powder.Harm = 8;
        ActorId mage = Put(game, "mage", default);
        ActorId[] foes = [Put(game, "foe", new(0, 0, -9)), Put(game, "foe", new(0, 0, -11)), Put(game, "foe", new(0, 0, -13))];
        powder.Spares = met => met == mage;
        OneWish mind = new("nothing");
        ActorOf(game, mage).Add<IMind>(mind);
        if (silenced) game.Breaking = _ => "silenced";
        int balls = 0, shocks = 0;
        game.LetsGo = _ => ActorOf(game, mage).Get<Doing>().Attack?.Name == "ball" ? ++balls > 0 : ++shocks > 0;
        for (float took = 0; took < 60 && Alive(mage) && foes.Any(Alive); took += Seconds)
        {
            if (Alive(mage) && Free(game, mage) && foes.Where(Alive).OrderBy(Away).First() is var first) game.Strikes.Begin(mage, Away(first) > 3 ? "ball" : "shock", at: first);
            foreach (ActorId foe in foes)
            {
                if (!Alive(foe) || !Free(game, foe)) continue;
                Vector3 way = Vector3.Normalize(-Feet(foe));
                if (Away(foe) > 1.5f) game.Roster.Walk(foe, Feet(foe) + way * (3 * Seconds), RustyWorlds.Walking.Facing.Yaw(way));
                else game.Strikes.Begin(foe, with, at: mage);
            }
            game.Strikes.Step(Seconds);
        }
        return new(Alive(mage) ? foes.Any(Alive) ? "nobody" : "the mage" : "them", Alive(mage) ? game.LifeOf(mage) : 0, balls, shocks, mind.Heard.Count(static news => news.Kind == NewsKind.BrokeOff));

        bool Alive(ActorId who) => game.Ledger.FateOf(who) == Fate.Alive;
        Vector3 Feet(ActorId who) => game.Roster.StandingOf(who).Feet;
        float Away(ActorId who) => Vector3.Distance(Feet(who), Feet(mage));
    }

    private static ActorId Put(Hamlet game, string kind, Vector3 at)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, at));
        game.Roster.Step(game.Roster.Now);
        ActorOf(game, who).Add(new Side(kind));
        return who;
    }

    private static Actor ActorOf(Hamlet game, ActorId who)
    {
        Assert.True(game.Roster.TryGet(who, out Actor? actor));
        return actor;
    }

    private static bool Free(Hamlet game, ActorId who) => !ActorOf(game, who).TryGet(out Doing? doing) || doing.Is == DoingIs.Free;
}
