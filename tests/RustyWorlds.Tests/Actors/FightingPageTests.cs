using System.Numerics;
using RustyWorlds.Actors;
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
        internal Vector3 At;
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
