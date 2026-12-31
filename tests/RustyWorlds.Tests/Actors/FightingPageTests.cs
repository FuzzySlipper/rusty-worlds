using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using static RustyWorlds.Tests.Actors.FightingPageTests.Weapon;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// The examples in docs/fighting-in-code.md as they stand there, with a small game round them. Whoever changes one changes the other: the last test holds
/// them together.
/// </summary>
public sealed class FightingPageTests
{
    [Flags] internal enum Weapon { None = 0, Blunt = 1, Gun = 2, Musket = 4, Sword = 8 }

    private sealed class Dice
    {
        internal bool Lucky;
        internal bool Under(double chance) => Lucky && chance > 0;
        internal int BodyPart() => 0;
    }

    private sealed class Person
    {
        internal double Health = 100, Armour, Coat = 1;
        internal float Stamina = 60;
        internal bool Friend;
        internal readonly Guard Guard = new();
        internal readonly Doing Doing = new();
        internal readonly StruckAt StruckAt = StruckAt.SeenFromInside;
        internal readonly BodySize Body = new(.3f, 1.8f);
        internal Vector3 At, Going = default;
        internal float Yaw;
        internal Striker Stands => new(At, Yaw, Doing.Rise);
        internal ReelValues Reels = new();
        internal GuardNow Now => new() { Values = new() { Grace = 0, Grows = .1f }, Breath = Stamina };
        internal void Moves(Vector3 by) => At += by;
    }

    private readonly record struct Exchange(Person Striker, Person Struck, Weapon With);

    private readonly Dice dice = new();
    private readonly HitSteps<Exchange> steps = new() { Harm = Takes };
    private readonly Person striker = new(), who = new();

    private static double DodgeChance(Person _) => .3;
    private static float Accuracy(Person _) => 30;
    private static double ArmourOn(Person who, int _) => who.Armour;
    private static double CoatOf(Person who) => who.Coat;
    private static void Takes(ref Impact<Exchange> hit)
    {
        hit.Lost = Math.Min(hit.Harm, hit.Of.Struck.Health);
        hit.Of.Struck.Health -= hit.Lost;
        hit.Fells = hit.Of.Struck.Health <= 0;
    }

    [Fact]
    public void Dagger()
    {
        // page
        steps.Aside  = (ref Impact<Exchange> hit) => { if (dice.Under(DodgeChance(hit.Of.Struck))) hit.TurnAside(hit.Of.With.Is(Blunt) ? .5f : 1f); };
        steps.Armour = (ref Impact<Exchange> hit) => hit.Harm -= ArmourOn(hit.Of.Struck, dice.BodyPart());
        // end
        who.Armour = 2;
        Assert.Equal(8, Lost(Sword));
        dice.Lucky = true;
        Assert.Equal((0, 4), (Lost(Sword), Lost(Blunt)));
    }

    [Fact]
    public void Wandering()
    {
        // page
        steps.Aside    = null;
        steps.Critical = (ref Impact<Exchange> hit) => { if (dice.Under(Accuracy(hit.Of.Striker) * .01f)) hit.Harm *= 2; };
        steps.After(HitStep.Armour, "powder burn", (ref Impact<Exchange> hit) => { if (hit.Of.With.Is(Gun) && hit.Distance < 2) hit.Harm += 3; });
        // end
        Assert.Equal((13, 10, 10), (Lost(Gun), Lost(Gun, 3), Lost(Sword)));
        dice.Lucky = true;
        Assert.Equal(20, Lost(Sword));
    }

    [Fact]
    public void The_new_game()
    {
        // page
        steps.Critical = null;
        steps.Armour   = (ref Impact<Exchange> hit) => { if (!hit.Of.With.Is(Musket)) hit.Harm *= CoatOf(hit.Of.Struck); };
        // end
        who.Coat = .5;
        Assert.Equal((10, 5), (Lost(Musket), Lost(Sword)));
    }

    /// <summary>A game that has no roster, with everything that belongs to a blow in the order it goes.</summary>
    [Fact]
    public void A_game_that_calls_the_pieces_itself()
    {
        List<string> told = [];
        Person met = who;
        Exchange of = new(striker, met, Sword);
        Vector3 way = Vector3.UnitX;
        BlowTimes times = new(Back: .4f, Strike: .12f, Recovery: .6f) { Holds = .48f };
        steps.Allows = static (ref Impact<Exchange> hit) => { if (hit.Of.Struck.Friend) hit.Spare("a friend"); };
        met.Doing.Begin(new BlowTimes(5, 0, 1));

        void Meets()
        {
            // page
            Impact<Exchange> hit = new() { Of = of, Harm = 10, Way = way, Push = .4f };
            if (steps.May(ref hit))                                             // 1: a friend's blow ends here, and tires no guard
            {
                GuardedBlow blow = met.Guard.Meets(met.Now, off: 0, costs: 20);
                met.Guard.Takes(met.Now, ref blow);
                met.Stamina -= blow.Spends;
                hit.Stops = blow.Stops;                                         // before May it would be an error
                steps.Meets(ref hit, met.Doing, met.Reels);                     // 2 to 9
                met.Doing.Takes(hit, met.Reels);                                // they flinch, stagger or fall, and their blow is gone
            }
            // end
            told.Add($"{hit.Does} {hit.Lost}");
        }

        void Goes(float seconds)
        {
            // page
            for (float left = seconds; left > 0;)
            {
                DoingStep step = who.Doing.Step(left);                          // goes no further than to the next moment
                who.Moves(who.Doing.Goes());                                    // a push, once, and walls stop it
                if (step.Hits) Meets();
                left = step.Left;
            }
            // end
        }

        striker.Doing.Begin(times);
        Assert.Equal(1.0f, times.HitsAt, .0001f);
        for (float left = 1.1f; left > 0;)
        {
            DoingStep step = striker.Doing.Step(left);
            if (step.Hits) Meets();
            left = step.Left;
        }
        Assert.Equal((DoingIs.Recovery, DoingIs.Flinch), (striker.Doing.Is, met.Doing.Is));
        // Their own blow would have met somebody after five seconds.
        for (int i = 0; i < 400; i++) Goes(1f / 60);
        Assert.Equal(["Flinch 10"], told);
        Assert.Equal((.4f, 20), (MathF.Round(met.At.X, 4), met.Health - 70));
        met.Friend = true;
        met.Guard.Press();
        met.Guard.Step(.5f, met.Now);
        Meets();
        Assert.Equal(("Nothing 0", 60), (told[^1], met.Stamina));
        met.Friend = false;
        Meets();
        Assert.Equal("Nothing 0", told[^1]);
        Assert.True(met.Stamina <= 40);
    }

    /// <summary>An enemy's blow at you, from its values to the moment at which it meets you.</summary>
    [Theory]
    [InlineData(1f / 60, false, true)]
    [InlineData(.5f, false, true)]
    [InlineData(1f / 60, true, false)]
    public void An_enemy_who_comes_at_you(float seconds, bool wall, bool meets)
    {
        Person met = who;
        bool hasMet = false;
        int times = 0;
        met.At = new(.5f, 0, -2.4f);
        // page
        Lunge cut = new(
            new BlowTimes(Back: .4f, Strike: .12f, Recovery: .6f) { Holds = .48f },
            new BlowPath(From: new(.62f, 1.4f, -.1f), To: new(.05f, 1.3f, .5f), Right: 125, Up: 12),    // his hand, and how the blade is turned
            new BlowCurve(Drawn: 1.4f, Climax: 2) { From = SwingsFrom.Right, Leads = 16, OutAt = .6f },
            new TurnValues(InWarning: 60, Until: .6f, Between: 150, Smooth: .25f))
        {
            ComesTo = 1.8f, ComesAtMost = 1.5f,
        };
        // end

        // page
        striker.Doing.Begin(cut.TimesFor(met.StruckAt));                    // it takes longer if they would have too little time
        striker.Doing.Lunging.Begins(cut);
        // end
        for (float gone = 0; gone < 1.2f; gone += seconds) Goes(seconds);
        Assert.Equal((meets, meets ? 1 : 0), (hasMet, times));
        Assert.True(striker.At.Z < -.5f && striker.Yaw > .05f, $"{striker.At} {striker.Yaw}");

        void Goes(float seconds)
        {
            // page
            for (float left = seconds, piece; left > 0; left -= piece)
            {
                piece = MathF.Min(left, Lunging.Until(striker.Doing));          // a blow is cut finer, or its blade would go past somebody
                striker.Doing.Step(piece);
                LungeStep goes = striker.Doing.Lunging.Goes(piece, striker.Doing, striker.Stands, new LungeTarget(met.At, met.Going));
                striker.Yaw = goes.Yaw;                                         // toward them until the commitment, and then no more
                striker.Moves(goes.By + striker.Doing.Goes());                  // walls and other bodies stop it
                if (striker.Doing.Is != DoingIs.Strike || hasMet) continue;     // it meets each person once
                LungeNear near = cut.Near(striker.Doing.IntoStrike, striker.Stands, met.At, met.Body, met.StruckAt);
                if (!near.Meets || WallBetween(striker, met)) continue;
                hasMet = true;
                Meets();                                                        // their guard and the nine steps, as above
            }
            // end
        }

        void Meets() => times++;
        bool WallBetween(Person _, Person __) => wall;
    }

    /// <summary>Whose turn it is, for a game that has no roster.</summary>
    [Fact]
    public void Whose_turn_it_is()
    {
        // page
        Pressure pressure = new(new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true });    // on the one who is struck at
        Threat threat = pressure.Adds();                                    // one for each who is after them
        // end
        Person met = who;
        Vector3 looks = Vector3.UnitZ, aimed = default;
        List<Coming> all = [];
        bool began = false;
        float away = 10;
        striker.At = new(0, 0, 10);
        Looks(1);
        Assert.True(pressure.Knows(threat));
        Begins(0);
        Assert.True(began);
        all.Add(new(pressure.Adds(), 1.1f, IsShot: false));
        Begins(0);
        Assert.False(began);
        all.Clear();
        Shoots(aimedLonger: false);
        Assert.Equal((.65f, 1.5f), (MathF.Abs(aimed.X), aimed.Y));
        threat.Shoots();
        Shoots(aimedLonger: false);
        Assert.Equal(new(0, 1.2f, 0), aimed);

        void Looks(float seconds)
        {
            // page
            pressure.Step(seconds);
            if (!Pressure.Unseen(met.At, looks, striker.At) && !WallBetween(striker, met)) threat.Noticed();     // so is whoever is heard, or strikes
            // end
        }

        void Begins(float late)
        {
            began = false;
            ReadOnlySpan<Coming> coming = all.ToArray();
            // page
            if (!pressure.HasTurn(threat, hitsIn: 1, late, patience: 2, coming)) return;                          // coming: what else is under way at them
            // end
            began = true;
        }

        void Shoots(bool aimedLonger)
        {
            ReadOnlySpan<Coming> coming = all.ToArray();
            // page
            ShotSettled shot = pressure.Settles(threat, hitsIn: .6f, away, aimedLonger, coming);
            if (shot.AimsOn) return;                                            // too near to miss on purpose
            Vector3 way = Vector3.Normalize(met.At - striker.At), aim = met.At + Vector3.UnitY * 1.2f;
            if (shot.Why != Spared.No) aim = WideShot.PastTheEar(met.At, way, WideShot.Side(way, met.Going) is 0 ? 1 : WideShot.Side(way, met.Going), met.Body.Radius, ear: 1.5f);
            // end
            aimed = aim;
        }

        static bool WallBetween(Person _, Person __) => false;
    }

    /// <summary>The same blow for whoever is in a roster: the game begins it and answers three questions.</summary>
    [Fact]
    public void An_enemy_in_a_roster_who_comes_at_you()
    {
        Hamlet game = new() { Between = static (_, _) => Attitude.Hostile };
        Lunge cut = new(new(.4f, .12f, .6f) { Holds = .48f }, new(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), 125, 12), new(1.4f, 2) { From = SwingsFrom.Right, Leads = 16, OutAt = .6f }, new(60, .6f, 150, .25f)) { ComesTo = 1.8f, ComesAtMost = 1.5f };
        ActorId soldier = game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, default)), player = game.Roster.Make(ActorOrigin.Made("captain"), new Spot(Hamlet.Gate, new(0, 0, -2.4f)));
        game.Roster.Step(game.Roster.Now);
        InARoster rules = new(game.Roster, player);
        game.StrikesAt = who => rules.HowStruck(who, ActorOf(who));
        game.Guarding = who => rules.GuardsIn(who, ActorOf(who), soldier);
        game.Moves = (who, actor, step) => rules.Comes(who, actor, step, 0);
        Strikes strikes = game.Strikes;
        // page
        Attack swing = new("sword", cut) { Push = .4f };                    // its times and its reach are the lunge's
        // end
        game.Attacks["cut"] = swing;
        // page
        strikes.Begin(soldier, "cut", at: player);                          // as any other attack
        // end
        rules.Walks(soldier, ActorOf(soldier));
        for (int i = 0; i < 70; i++) strikes.Step(1f / 60);
        Assert.Equal((17, 0), (game.LifeOf(player), rules.Walked));
        Assert.Equal(-.6f, game.Roster.StandingOf(soldier).Feet.Z, .01f);

        Actor ActorOf(ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor : throw new InvalidOperationException();
    }

    /// <summary>Whose turn it is for whoever is in a roster: the game says who has a pressure, and Strikes does the rest.</summary>
    [Fact]
    public void Whose_turn_it_is_in_a_roster()
    {
        Hamlet game = new() { Between = static (_, _) => Attitude.Hostile };
        ActorId archer = game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, new(0, 0, -15))), player = game.Roster.Make(ActorOrigin.Made("captain"), new Spot(Hamlet.Gate, default));
        game.Roster.Step(game.Roster.Now);
        InARoster rules = new(game.Roster, player);
        Assert.True(game.Roster.TryGet(player, out Actor? actor));
        game.Presses = who => rules.PressureOn(who, actor);
        game.Attacks["shoot"] = new Attack("bow", 40, 1, .3f) { Speed = 20 };
        double had = game.LifeOf(player);
        Strikes strikes = game.Strikes;
        // page
        strikes.IsAfter(archer, player);                                    // sooner than their first blow, if the game wants it
        strikes.Begin(archer, "shoot", at: player);                         // asks for the turn at whoever is named
        // end
        for (int i = 0; i < 240; i++) strikes.Step(1f / 60);
        Assert.Equal((had, Spared.First), (game.LifeOf(player), Assert.Single(game.Ended).Shot.Spared));
        // page
        PressureState? kept = strikes.KeepsPressure(player);                // for a save, and Restores puts it back
        // end
        Assert.True(kept!.Threats[0].State.HasShot);
        // page
        strikes.FightIsOver(player);                                        // nobody is after them any more: only the game knows when
        // end
        Assert.Null(strikes.ThreatTo(player, archer));
        strikes.Restores(player, kept);
        Assert.True(strikes.ThreatTo(player, archer)!.HasShot);
    }

    private sealed class InARoster(Roster roster, ActorId player)
    {
        private readonly PressureValues adventurous = new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true };

        // page
        public PressureValues? PressureOn(ActorId who, Actor actor) => who == player ? adventurous : null;   // asked often, so it is one that is kept
        // end

        private static readonly GuardValues Values = new();
        internal int Walked { get; private set; }

        // page
        public StruckAt HowStruck(ActorId who, Actor actor) => who == player ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;

        public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
        {
            Vector3 way = step.By + actor.Get<Doing>().Goes();              // his way in, and a push
            roster.Walk(who, StopsAtWalls(who, way), step.Yaw);             // at once, for the blow is asked from there
        }

        // end

        internal void ComesPastZones(RustyWorlds.Living.Zones zones, ActorId who, Vector3 way, in LungeStep step)
        {
            // page
            Vector3 to = StopsAtWalls(who, way);                            // he stops before a ward or a fire, and still strikes
            roster.Walk(who, zones.MayStep(roster.WalkerOf(who), to) ? to : roster.StandingOf(who).Feet, step.Yaw);
            // end
        }

        // page
        public float? GuardsIn(ActorId who, Actor actor, ActorId by) =>     // how soon a guard would count, if they asked for it now
            actor.TryGet(out Doing? doing) && doing.Guard is Guard guard && !guard.Counts(Values) ? (Values.CountsFrom - guard.Height) * Values.Rises : null;
        // end

        internal void Walks(ActorId who, Actor actor)
        {
            Doing doing = actor.Get<Doing>();
            // page
            if (doing.IsComing) return;                                     // in whatever walks him: his feet are the blow's
            // end
            Walked++;
        }

        private Vector3 StopsAtWalls(ActorId who, Vector3 way) => roster.StandingOf(who).Feet + way;
    }

    [Fact]
    public void Something_is_cast()
    {
        Charge fire = new(new Attack("fire", 2.5f, 0, 0));
        // page
        Attack heals = new("heals", Reach: 0, WindUp: .8f, Recovery: .4f) { Cast = new(CastTo.Oneself) { Holds = float.PositiveInfinity, HandsFree = true } };
        Attack shock = new("shock", 2.5f, .4f, .3f) { Cast = new(CastTo.Somebody) { Harms = true, Slows = false } };      // BlowOf says what it does
        Attack ball = new("fireball", 30, 1.2f, .5f) { Speed = 15, Cast = new(CastTo.Line) { Harms = true, Bursts = fire } }; // Bursts needs Blasts
        // end
        (Hamlet game, BlastTests.Powder powder) = BlastTests.Field();
        Strikes strikes = game.Strikes;
        foreach (Attack one in (Attack[])[heals, shock, ball]) game.Attacks[one.Name] = one;
        ActorId who = BlastTests.Put(game, 0, 0), met = BlastTests.Put(game, 0, -2);
        for (int i = 0; i < 2; i++)
        {
            // page
            strikes.Begin(who, "heals", holds: true);                     // warning, and then it stays in the hand
            // end
            Goes(1);
            if (i == 0)
            {
                // page
                strikes.PutsAway(who);                                        // or not, and nothing is paid
                // end
            }
            // page
            strikes.LetsGo(who);                                          // it leaves a moment later (Cast.Release), or as soon as it is ready
            // end
            Goes(1);
            Assert.Equal(i, game.Cast.Count);
        }
        strikes.Begin(who, "shock", at: met);
        Goes(1);
        Assert.Equal((17, met), (game.LifeOf(met), game.Cast[^1].Who));
        strikes.Begin(who, "fireball", at: met);
        Goes(2);
        Assert.Equal(1, powder.Over);

        void Goes(int seconds)
        {
            for (int i = 0; i < seconds * 60; i++) strikes.Step(1 / 60f);
        }
    }

    /// <summary>The page has each of these examples line for line.</summary>
    [Fact]
    public void The_page_says_the_same()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "docs", "fighting-in-code.md"))) root = Path.GetDirectoryName(root) ?? throw new FileNotFoundException("docs/fighting-in-code.md");
        HashSet<string> page = [.. File.ReadAllLines(Path.Combine(root, "docs", "fighting-in-code.md")).Select(line => line.Trim())];
        string[] here = File.ReadAllLines(Path.Combine(root, "tests", "RustyWorlds.Tests", "Actors", "FightingPageTests.cs"));
        bool on = false;
        int count = 0;
        foreach (string line in here.Select(line => line.Trim()))
        {
            if (line is "// page" or "// end") on = line == "// page";
            else if (on && line.Length > 0)
            {
                Assert.True(page.Contains(line), $"docs/fighting-in-code.md hasn't got: {line}");
                count++;
            }
        }
        Assert.True(count > 20);
    }

    private double Lost(Weapon with, float distance = 1)
    {
        Impact<Exchange> hit = new() { Of = new(striker, who, with), Harm = 10, Way = Vector3.UnitX, Distance = distance };
        steps.Meets(ref hit, who.Doing, who.Reels);
        return hit.Lost;
    }
}

file static class Weapons
{
    internal static bool Is(this FightingPageTests.Weapon weapon, FightingPageTests.Weapon kind) => weapon.HasFlag(kind);
}
