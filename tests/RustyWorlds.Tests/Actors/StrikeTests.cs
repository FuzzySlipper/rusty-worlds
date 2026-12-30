using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A swing and a shot, the same whoever makes them.</summary>
public sealed class StrikeTests
{
    private const float Seconds = .05f;

    [Theory]
    [InlineData("cut", "sword")]
    [InlineData("shoot", "bow")]
    public void Any_weapon_hits_any_actor_and_every_kill_is_told_with_who_did_it(string deed, string weapon)
    {
        foreach (string kind in new[] { "captain", "child", "deer" })
        {
            Hamlet game = Field();
            ActorId guard = Put(game, "guard", 0), met = Put(game, kind, 1);
            int blows = 0;
            for (; game.Ledger.FateIfKnown(met) != Fate.Dead; blows++) Strike(game, guard, deed);
            Assert.Equal((int)Math.Ceiling(game.Kinds[kind].Life / 3), blows);
            Assert.Single(game.Told, line => line == $"{met} Dead by {guard}: {weapon}");
        }
    }

    [Fact]
    public void Blows_and_arrows_spare_allies_and_go_on_to_whoever_stands_behind_them()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0, "town"), friend = Put(game, "guard", 1, "town"), wolf = Put(game, "guard", 1.4f, "wild");
        Strike(game, guard, "sweep");
        Strike(game, guard, "shoot");
        Assert.Equal((10, 4), (game.LifeOf(friend), game.LifeOf(wolf)));
        // A grudge comes before their sides.
        game.Ledger.Hold(guard, friend, Attitude.Hostile);
        Strike(game, guard, "shoot");
        Assert.Equal((7, 4), (game.LifeOf(friend), game.LifeOf(wolf)));
        Assert.Equal((Attitude.Hostile, Attitude.Friendly), (game.Sides.Of(guard, friend), game.Sides.Of(friend, guard)));
    }

    /// <summary>Somebody who has yielded is alive and can be hurt. Only a blow that is meant for another goes past them, and an arrow doesn't.</summary>
    [Fact]
    public void A_blow_goes_past_somebody_who_has_yielded_unless_it_is_meant_for_them()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0, "town"), kneels = Put(game, "guard", 1, "wild"), stands = Put(game, "guard", 1.4f, "wild");
        Assert.True(game.Yields.Add(kneels, guard, 5));
        Assert.False(game.Yields.Add(kneels, stands, 6));
        Assert.Equal(new(kneels, guard, 5), game.Yields.Of(kneels));
        Strike(game, guard, "cut");
        Assert.Equal((10, 7), (game.LifeOf(kneels), game.LifeOf(stands)));
        Strike(game, guard, "cut", at: kneels);
        Assert.Equal((7, 7), (game.LifeOf(kneels), game.LifeOf(stands)));
        Strike(game, guard, "shoot");
        Assert.Equal((4, 7), (game.LifeOf(kneels), game.LifeOf(stands)));
        Assert.True(game.Yields.Ends(kneels));
        Strike(game, guard, "cut");
        Assert.Equal((1, 7), (game.LifeOf(kneels), game.LifeOf(stands)));
    }

    [Fact]
    public void A_swing_does_not_reach_the_floor_above_or_below_however_long_it_is()
    {
        Hamlet game = Field();
        game.Attacks["cut"] = game.Attacks["cut"] with { Reach = 4 };
        game.Walls.Add((new(-9, 2.8f, -9), new(9, 3, 9)));
        ActorId guard = Put(game, "guard", 0), above = Put(game, "captain", 1, height: 3), beside = Put(game, "captain", 3);
        Strike(game, guard, "cut");
        Strike(game, above, "cut", Vector3.UnitZ);
        Assert.Equal((10, 20, 17), (game.LifeOf(guard), game.LifeOf(above), game.LifeOf(beside)));
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("shoot")]
    public void Someone_only_heard_through_a_wall_is_not_struck_through_it(string deed)
    {
        Hamlet game = Field();
        game.Walls.Add((new(-9, 0, -.8f), new(9, 3, -.6f)));
        ActorId guard = Put(game, "guard", 0), heard = Put(game, "captain", 1.3f);
        Heard mind = new();
        Give(game, guard, mind);
        Strike(game, guard, deed, at: heard);
        Assert.Equal(20, game.LifeOf(heard));
        Assert.Equal([NewsKind.Began, NewsKind.Missed], mind.News.Select(news => news.Kind));
    }

    [Theory]
    [InlineData("cut", false)]
    [InlineData("cut", true)]
    [InlineData("shoot", false)]
    [InlineData("shoot", true)]
    public void What_starts_at_the_eyes_goes_over_a_low_wall_and_what_starts_lower_does_not(string deed, bool meant)
    {
        Hamlet game = Field();
        game.Walls.Add((new(-9, 0, -.8f), new(9, 1, -.6f)));
        ActorId guard = Put(game, "guard", 0), beyond = Put(game, "captain", 1.4f);
        Vector3? level = meant ? null : -Vector3.UnitZ;
        Strike(game, guard, deed, level, meant ? beyond : null);
        Assert.Equal(20, game.LifeOf(beyond));
        game.Attacks[deed] = game.Attacks[deed] with { Starts = .9f };
        Strike(game, guard, deed, level, meant ? beyond : null);
        Assert.Equal(17, game.LifeOf(beyond));
    }

    [Fact]
    public void A_swing_goes_where_it_is_aimed_and_strikes_no_more_than_it_can()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), ahead = Put(game, "captain", 1), further = Put(game, "captain", 1.5f), behind = Put(game, "captain", -1);
        Strike(game, guard, "cut");
        Assert.Equal((17, 20, 20), (game.LifeOf(ahead), game.LifeOf(further), game.LifeOf(behind)));
        Strike(game, guard, "cut", Vector3.UnitZ);
        Assert.Equal((17, 20, 17), (game.LifeOf(ahead), game.LifeOf(further), game.LifeOf(behind)));
        // The one it is meant for comes before one who stands nearer, and a long sweep strikes nobody twice.
        Strike(game, guard, "cut", at: further);
        Strike(game, guard, "sweep");
        Assert.Equal((14, 14, 17), (game.LifeOf(ahead), game.LifeOf(further), game.LifeOf(behind)));
    }

    [Fact]
    public void A_line_points_at_whoever_it_goes_through_most_nearly_and_at_the_nearest_of_those_in_one_line()
    {
        Hamlet game = Field();
        game.Walls.Add((new(-3, 0, .9f), new(3, 3, 1)));
        ActorId guard = Put(game, "guard", 0), ahead = Put(game, "captain", 1), further = Put(game, "captain", 1.4f), aside = Put(game, "captain", 1, aside: .5f), behind = Put(game, "captain", -1.4f);
        Attack cut = game.Attacks["cut"];
        Assert.Equal(ahead, Ahead(new(0, 0, -1)));
        Assert.Equal(aside, Ahead(new(.5f, 0, -1)));
        // How high it points makes no difference, and it goes through nobody at the side, behind a wall or beyond its reach.
        Assert.Equal(ahead, Ahead(new(0, 5, -1)));
        Assert.Null(Ahead(new(-1, 0, 0)));
        Assert.Null(Ahead(new(0, 0, 1)));
        Assert.Null(Ahead(new(0, 1, 0)));
        Assert.Null(game.Strikes.Ahead(guard, cut with { Reach = .2f }, new(0, 0, -1)));
        // Of the dead nobody is meant, and then it is the one beyond.
        game.Harm.Hurt(ahead, Blow.Everything("a fall"));
        Assert.Equal(Fate.Dead, game.Ledger.FateOf(ahead));
        Assert.Equal(further, Ahead(new(0, 0, -1)));

        ActorId? Ahead(Vector3 aim) => game.Strikes.Ahead(guard, cut, aim);
    }

    [Fact]
    public void Two_sides_fight_to_the_death_beside_the_player_and_neither_minds_him()
    {
        Hamlet game = new()
        {
            Between = static (side, other) => side == other ? Attitude.Friendly : (side, other) is ("guardians", "hunters") or ("hunters", "guardians") ? Attitude.Hostile : Attitude.Neutral,
        };
        ActorId[] hunters = [Put(game, "guard", 0, "hunters"), Put(game, "guard", 1, "hunters")], guardians = [Put(game, "captain", 9, "guardians"), Put(game, "captain", 10, "guardians")];
        // Nearer to each than the other side is, and out of the way of their blades.
        ActorId player = Put(game, "guard", 5, "party", aside: 3);
        foreach (ActorId who in (ActorId[])[.. hunters, .. guardians]) Give(game, who, new Quarrelsome());
        for (int i = 0; i < 1200 && !hunters.All(who => game.Ledger.FateOf(who) == Fate.Dead); i++) Step(game);

        Assert.All(hunters, who => Assert.Equal(Fate.Dead, game.Ledger.FateOf(who)));
        // The hunters gave as good as they could, and every death was the other side's doing.
        Assert.True(guardians.Sum(game.LifeOf) < 40);
        string[] deaths = [.. game.Told.Where(line => line.Contains(" Dead by "))];
        Assert.All(deaths, line => Assert.Contains(guardians.Concat(hunters), who => line.Contains($"by {who}:")));
        Assert.Equal((10, Fate.Alive), (game.LifeOf(player), game.Ledger.FateOf(player)));
    }

    [Fact]
    public void Something_that_is_nobody_can_be_struck_the_same_way()
    {
        Hamlet game = Field();
        game.Seals.Add(new Breakable(7, new(-1, 0, -1.2f), new(1, 2, -1)));
        game.Walls.Add((new(-1, 0, -1.2f), new(1, 2, -1)));
        ActorId guard = Put(game, "guard", 0), beyond = Put(game, "captain", 2);
        game.Told.Clear();
        Strike(game, guard, "sweep");
        Strike(game, guard, "shoot");
        Assert.Equal([$"{guard} struck thing 7: scythe", $"{guard} struck thing 7: bow"], game.Told.Where(line => line.Contains("struck")));
        Assert.Equal(20, game.LifeOf(beyond));
    }

    [Fact]
    public void The_same_wish_costs_the_same_and_takes_as_long_whoever_drives()
    {
        List<string> told = [];
        foreach (bool player in new[] { false, true })
        {
            Hamlet game = Field();
            Controls controls = new();
            Heard own = new() { Wish = new Wish(Do: "cut") };
            ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 1);
            Give(game, guard, player ? controls : own);
            string when = "";
            for (int step = 0; step < 24; step++)
            {
                if (player) controls.Press("cut");
                Step(game);
                when += $"{game.LifeOf(met)} ";
            }
            told.Add(when + game.Told.Count(line => line.Contains("began")));
            game.Tired = true;
            // The blow under way ends first.
            for (int step = 0; step < 12; step++)
            {
                if (player) controls.Press("cut");
                Step(game);
            }
            Assert.Equal(new News(NewsKind.Refused, Why: "tired"), player ? controls.Last : own.News[^1]);
        }
        Assert.Equal(told[0], told[1]);
    }

    [Fact]
    public void A_guard_can_be_handed_to_the_controls_and_back_with_his_shot_in_the_air()
    {
        Hamlet game = Field();
        Heard own = new();
        Controls controls = new();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 9);
        Give(game, guard, own);
        Step(game);

        // At the controls he walks while a way is held, and shoots once however long the key is down.
        Give(game, guard, controls);
        controls.Hold(new Vector3(0, 0, -1), -Vector3.UnitZ);
        controls.Press("shoot");
        for (int i = 0; i < 5; i++) Step(game);
        Assert.Equal(-.75f, game.Roster.WalkerOf(guard).Feet.Z, .001f);
        Assert.Equal(guard, Assert.Single(game.Strikes.Shots.ToArray()).By);

        // Handed back in mid-shot: nothing stays held, he strikes no second time, and the arrow is still his.
        Give(game, guard, own);
        controls.Release();
        float stood = game.Roster.WalkerOf(guard).Feet.Z;
        for (int i = 0; i < 40; i++) Step(game);
        Assert.Equal(stood, game.Roster.WalkerOf(guard).Feet.Z);
        Assert.Equal(17, game.LifeOf(met));
        Assert.Single(game.Told, line => line.Contains("began"));
        Assert.Equal([new News(NewsKind.Landed, met, 3)], own.News);

        // Taken up again, the controls ask for nothing that was pressed before.
        Give(game, guard, controls);
        Step(game);
        Assert.Null(game.Wishes[guard].Do);
    }

    [Fact]
    public void Someone_who_falls_or_sleeps_in_mid_swing_loses_it_and_a_shot_outlives_its_shooter()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), met = Put(game, "captain", 1);
        game.Strikes.Begin(guard, "cut");
        game.Roster.Sleep(guard);
        for (int i = 0; i < 10; i++) Step(game);
        game.Roster.Wake(guard);
        for (int i = 0; i < 10; i++) Step(game);
        Assert.Equal(20, game.LifeOf(met));
        Assert.Equal(Stance.Standing, DoingOf(game, guard).Now);

        ActorId far = Put(game, "captain", 9);
        game.Ledger.Hold(guard, met, Attitude.Friendly);
        game.Strikes.Begin(guard, "shoot");
        for (int i = 0; i < 5; i++) Step(game);
        game.Harm.Hurt(guard, Blow.Everything("bite"));
        game.Strikes.Begin(guard, "cut");
        for (int i = 0; i < 20; i++) Step(game);
        Assert.Equal((17, 20), (game.LifeOf(far), game.LifeOf(met)));
    }

    /// <summary>For a game that keeps the moments of its blows itself: whom one meets is only a question, and the answer is the one a blow here would have.</summary>
    [Fact]
    public void Whom_a_blow_or_a_shot_meets_can_be_asked_without_harming_anybody()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), near = Put(game, "deer", 1), far = Put(game, "deer", 1.8f), behind = Put(game, "deer", -1);
        Attack sweep = game.Attacks["sweep"], bow = game.Attacks["shoot"];
        List<ActorId> met = [];
        game.Strikes.Meets(guard, sweep, -Vector3.UnitZ, far, met);
        Assert.Equal([far, near], met);
        // Whom it has met it doesn't meet again.
        game.Strikes.Meets(guard, sweep, -Vector3.UnitZ, far, met);
        Assert.Equal([far, near], met);
        Shot shot = new(guard, bow, Hamlet.Gate, new(0, .9f, 0), -Vector3.UnitZ, 0);
        Assert.Null(game.Strikes.Meets(shot, .5f));
        Assert.Equal(near, game.Strikes.Meets(shot, 5)?.Who);
        Assert.All([near, far, behind], who => Assert.Equal(6, game.LifeOf(who)));
        Assert.Equal(0, game.Strikes.Shots.Length);
        Strike(game, guard, "sweep");
        Assert.Equal((3, 3, 6), (game.LifeOf(near), game.LifeOf(far), game.LifeOf(behind)));
    }

    private static Hamlet Field() => new() { Kinds = { ["deer"] = (6, new Body(new(.4f, 1.2f))) } };

    /// <summary>Someone this far ahead of the first, who looks toward -Z.</summary>
    private static ActorId Put(Hamlet game, string kind, float ahead, string? side = null, float height = 0, float aside = 0)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(aside, height, -ahead)));
        game.Roster.Step(game.Roster.Now);
        if (side is not null && game.Roster.TryGet(who, out Actor? actor)) actor.Add(new Side(side));
        return who;
    }

    private static void Give(Hamlet game, ActorId who, IMind mind)
    {
        Assert.True(game.Roster.TryGet(who, out Actor? actor));
        if (actor.Has<IMind>()) actor.Replace(mind);
        else actor.Add(mind);
    }

    private static Doing DoingOf(Hamlet game, ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException();

    private static void Strike(Hamlet game, ActorId who, string deed, Vector3? aim = null, ActorId? at = null)
    {
        Assert.True(game.Strikes.Begin(who, deed, aim, at));
        for (int i = 0; i < 60; i++) game.Strikes.Step(Seconds);
    }

    private static void Step(Hamlet game)
    {
        game.Roster.Step(game.Roster.Now + Seconds);
        game.Minds.Step(Seconds);
        game.Strikes.Step(Seconds);
    }

    /// <summary>Goes for the nearest foe still up, whoever that is, and cuts at them.</summary>
    private sealed class Quarrelsome : IMind
    {
        public Wish Choose(Knowing knowing)
        {
            Vector3 here = knowing.Here.Feet;
            Seen[] foes = [.. knowing.Others.Where(other => other is { Feeling: Attitude.Hostile, Fate: Fate.Alive }).OrderBy(other => Vector3.Distance(here, other.Feet))];
            if (foes.Length == 0) return new Wish();
            Vector3 way = foes[0].Feet - here;
            return way.Length() > 1.2f ? new Wish(Way.Along, Vector3.Normalize(way)) : new Wish(Do: "cut", At: foes[0].Who);
        }
    }

    private sealed class Heard : IMind
    {
        internal List<News> News { get; } = [];
        internal Wish Wish { get; init; }
        public Wish Choose(Knowing knowing) => Wish;
        public void Told(in News news) => News.Add(news);
    }
}
