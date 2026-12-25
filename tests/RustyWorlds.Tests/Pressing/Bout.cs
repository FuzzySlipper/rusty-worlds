using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Pressing;

/// <summary>
/// A fight with nothing to it but how long things take: blows, a guard that tires, a bow, a wall to climb, and somebody who
/// strikes back. It is the smallest game with keys, and everything in it is counted in steps.
/// </summary>
internal sealed class Bout
{
    internal const double Seconds = 1d / 60;

    /// <summary>How many steps each of them keeps the player from anything else.</summary>
    internal const int Strike = 30, Hard = 60, Kick = 18, Stagger = 24, Draws = 24, GuardAtLeast = 15;

    internal static readonly PlayerKey Attack = PlayerKey.LetGo(new("strike"), new("strike-hard"), after: 20 * Seconds),
        Blow = PlayerKey.Once(new Asked("strike")), Foot = PlayerKey.Once(new Asked("kick")), Climb = PlayerKey.Once(new Asked("climb")),
        Shield = PlayerKey.While(new("guard"), new("lower-guard")), Bow = PlayerKey.Drawn(new("draw"), new("shoot"), new("lower-bow")),
        Reach = PlayerKey.Once(new("pull"), new("board"), new("climb"));

    private readonly Dictionary<PlayerKey, bool> isDown = [];
    private int busy, guardUp;
    private string at = "";
    private bool lowers;

    internal Bout()
    {
        Keys = new Presses(Ask, WouldRefuse) { KeepsFor = (asked, why) => Keeps(asked, why), Told = (asked, why) => Told.Add($"{asked}: {why.Why}") };
        Time.Takes(Presses.DrawingBack, () => Keys.Drawing is not null, canAct: true);
        Time.Takes("your blow", () => busy > 0);
        Time.Takes("your guard", () => Guards, canAct: true);
        Time.Takes("your bow", () => DrawnFor is not null, canAct: true);
        Time.Holds("a menu", () => Menu);
        Time.Holds("the pause", () => Paused);
    }

    internal PlayTime Time { get; } = new();
    internal Presses Keys { get; }
    internal Func<Asked, Refusal, double> Keeps { get; set; } = (_, why) => why.Kind == RefusalKind.NotReady ? Presses.UntilReady : 0;

    /// <summary>What was begun, with the step before which it was.</summary>
    internal List<string> Done { get; } = [];
    internal List<string> Told { get; } = [];
    internal int Steps { get; private set; }
    internal int Tired { get; private set; }
    internal int? DrawnFor { get; private set; }
    internal bool Guards { get; private set; }
    internal bool Fallen { get; set; }
    internal bool Menu { get; set; }

    /// <summary>The world is held, and whatever is asked for is refused with that.</summary>
    internal bool Paused { get; set; }
    internal bool AtTheWall { get; set; }
    internal bool Loads { get; set; }
    internal int Asks { get; private set; }

    /// <summary>Somebody strikes the player, who can do nothing until that is over.</summary>
    internal void Struck() => (busy, at) = (Stagger, "Their blow has you reeling.");

    internal void Down(PlayerKey key, string? button = null) => Keys.Down(key, button);
    internal void Up(PlayerKey key, string? button = null) => Keys.Up(key, button);

    internal void Tap(PlayerKey key)
    {
        Down(key);
        Up(key);
    }

    /// <summary>One update of the game with room for so many steps. As many are made as the world goes on for.</summary>
    internal void Update(int steps = 1)
    {
        int made = 0;
        for (; made < steps && Time.Goes; made++) Step();
        if (made == 0) Keys.Stepped(0);
    }

    internal void Updates(int many, int steps = 1)
    {
        for (int i = 0; i < many; i++) Update(steps);
    }

    private void Step()
    {
        Steps++;
        if (busy > 0) busy--;
        if (Guards)
        {
            Tired++;
            if (++guardUp >= GuardAtLeast && lowers) Guards = false;
        }
        if (DrawnFor is int drawn) DrawnFor = drawn + 1;
        Keys.Stepped(Seconds);
        Time.Passed(Seconds);
    }

    internal Refusal? Ask(Asked asked)
    {
        Asks++;
        if (WouldRefuse(asked) is Refusal no) return no;
        Done.Add($"{asked} {Steps}");
        switch (asked.Do)
        {
            case "strike": Begin(Strike); break;
            case "strike-hard": Begin(Hard); break;
            case "kick": Begin(Kick); break;
            case "guard": (Guards, guardUp, lowers) = (true, 0, false); break;
            case "lower-guard": lowers = true; break;
            case "draw": DrawnFor = 0; break;
            case "shoot" or "lower-bow": DrawnFor = null; break;
        }
        return null;

        void Begin(int steps) => (busy, at) = (steps, "You are still at your last blow.");
    }

    internal Refusal? WouldRefuse(Asked asked) => Paused ? new(RefusalKind.QuestionWaiting, "It is paused.") : asked.Do switch
    {
        "lower-guard" => Guards ? null : Never("Your guard is down."),
        "lower-bow" => DrawnFor is null ? Never("Your bow is down.") : null,
        "shoot" => DrawnFor is not int drawn ? Never("You haven't drawn.") : drawn < Draws ? new(RefusalKind.NotReady, "It isn't drawn yet.") : null,
        "strike" or "strike-hard" or "kick" or "guard" or "draw" or "climb" => Fallen ? Never("You are down.")
            : Loads ? new(RefusalKind.NotReady, "The ground is still loading.")
            : busy > 0 ? new(RefusalKind.NotReady, at)
            : asked.Do == "climb" && !AtTheWall ? new(RefusalKind.TooFar, "There is nothing to climb here.") : null,
        "pull" or "board" => new(RefusalKind.TooFar, $"There is nothing to {asked.Do} here."),
        _ => new(RefusalKind.NoSuchCommand, $"There is no '{asked.Do}'."),
    };

    private static Refusal Never(string why) => new(RefusalKind.AgainstTheRules, why);
}
