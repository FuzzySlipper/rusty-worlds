using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Battles;

/// <summary>What a company is at.</summary>
internal enum Stage
{
    /// <summary>It waits in its camp.</summary>
    Camp,

    /// <summary>It is on its way to a stretch.</summary>
    Comes,

    /// <summary>It stands behind those who fight at a stretch, and takes the place of the next who goes.</summary>
    Behind,

    /// <summary>It fights there, with powder.</summary>
    Front,

    /// <summary>It runs at whoever holds the stretch.</summary>
    Charges,

    /// <summary>It has come to blows.</summary>
    Blows,

    /// <summary>It goes back to its camp in good order.</summary>
    Back,

    /// <summary>It runs.</summary>
    Runs,

    /// <summary>It has left the field.</summary>
    Away,
}

/// <summary>A company in this battle, with what the battle has to know of it beside what it is.</summary>
internal sealed class Unit(Company company, int side)
{
    internal Company Company { get; } = company;
    internal int Side { get; } = side;
    internal string Name => Company.Name;
    internal Stage Stage { get; set; }

    /// <summary>The stretch it is at or on its way to, or "".</summary>
    internal string At { get; set; } = "";

    /// <summary>When it does the next thing, or infinity while it waits to be told.</summary>
    internal double Next { get; set; } = double.PositiveInfinity;

    /// <summary>How many turns it has had.</summary>
    internal int Turn { get; set; }

    /// <summary>How many it was when it last came to the front.</summary>
    internal int CameWith { get; set; } = company.Strength;

    /// <summary>When it came to the front, and when it asked to be relieved, or null.</summary>
    internal double CameAt { get; set; }
    internal double? Asked { get; set; }

    /// <summary>Whether it is to go for the spot as soon as it can.</summary>
    internal bool Attacks { get; set; }

    /// <summary>When it began to run at them or to fight man against man.</summary>
    internal double Since { get; set; }
    /// <summary>How many they were when they came to blows.</summary>
    internal int Began { get; set; }
    internal bool Fights => Stage is Stage.Front or Stage.Charges or Stage.Blows;

    /// <summary>Whether it is out only to shoot.</summary>
    internal bool OnlyShoots => At != "" && Company.Order.Does == Battle.KeepsBusy;
    internal bool Deployed => Fights || Stage is Stage.Behind or Stage.Comes;
}

/// <summary>What is left of a side when it is over.</summary>
/// <param name="Away">How many got away, or stand there if they have won.</param>
/// <param name="Taken">How many the others caught.</param>
/// <param name="Dead">How many are dead.</param>
/// <param name="Brought">How many of the badly hurt were brought out.</param>
/// <param name="Lying">How many of them still lie there.</param>
internal readonly record struct Left(int Away, int Taken, int Dead, int Brought, int Lying);

/// <summary>A volley or the shot of a gun, for whoever stands there.</summary>
/// <param name="By">Which company fires, or null for a gun.</param>
/// <param name="Side">Whose it is.</param>
/// <param name="On">At which company.</param>
/// <param name="Falls">How many of them fall.</param>
/// <param name="Sees">Whether the smoke lets anybody see that far.</param>
internal readonly record struct Shot(string? By, int Side, string On, int Falls, bool Sees);

/// <summary>A line of the whole story, for whoever reads it afterwards.</summary>
/// <param name="At">When.</param>
/// <param name="Kind">What sort of thing it is: decides, news, order, fight, end.</param>
/// <param name="Side">Whose, or -1.</param>
/// <param name="Where">At which stretch, or "".</param>
/// <param name="Says">In words.</param>
/// <param name="Why">What whoever decided knew then, and why they did it, or null.</param>
/// <param name="Seen">What somebody of the first side who stands there sees of it, or null for nothing.</param>
/// <param name="Shot">What was fired, or null. Whoever stands there puts it into words themselves, because there is so much of it.</param>
internal readonly record struct Line(double At, string Kind, int Side, string Where, string Says, string? Why = null, string? Seen = null, Shot? Shot = null);

/// <summary>What somebody saw at a stretch, as it reaches whoever leads their side.</summary>
/// <param name="Seen">When it was so.</param>
/// <param name="Holder">Who had the spot.</param>
/// <param name="Own">How many of their own fought there.</param>
/// <param name="Others">How many of the others they made out there.</param>
/// <param name="Wants">The company that asks to be relieved, or null.</param>
/// <param name="Says">In words.</param>
/// <param name="Units">How strong each of their own companies there was.</param>
internal readonly record struct Report(string Stretch, double Seen, int Holder, int Own, int Others, string? Wants, string Says, (string Name, int Strength)[] Units, bool Barred = false);

/// <summary>Somebody runs with news or with an order.</summary>
internal sealed record Runner(int Id, int Side, double Left, double Arrives, Vector2 From, Vector2 To, Report? News, Command? Order);

/// <summary>What whoever leads a side has a company do.</summary>
internal readonly record struct Command(string Unit, string Does, string Where);

/// <summary>What a side's leader knows, or takes to be so.</summary>
internal sealed class Mind(int side)
{
    internal int Side { get; } = side;

    /// <summary>What they last heard or saw of each stretch.</summary>
    internal Dictionary<string, Report> Knows { get; } = [];

    /// <summary>What they last told each company to do.</summary>
    internal Dictionary<string, Command> Told { get; } = [];

    /// <summary>Where nobody gets through any more, as far as they have heard.</summary>
    internal HashSet<string> Barred { get; } = [];

    /// <summary>Who has asked to be relieved, as far as they have heard.</summary>
    internal HashSet<string> Asked { get; } = [];
    internal double Looks { get; set; }

    /// <summary>What share of their own was gone when they last began in earnest: in the morning, or when they tried once more. How often they have on this day.</summary>
    internal float LostBefore { get; set; }
    internal int Tries { get; set; }

    /// <summary>The one place where they try it once more, or null in the morning, when they go for everything they want.</summary>
    internal string? OnlyAt { get; set; }

    /// <summary>Whether they have said that it is enough, when they did, how many of their companies were fit to go then, and how many of the others they took to be at each stretch.</summary>
    internal bool Enough { get; set; }
    internal double EnoughAt { get; set; }
    internal int FitThen { get; set; }
    internal Dictionary<string, int> OthersThen { get; } = [];

    /// <summary>Before that they send nobody else out only to shoot.</summary>
    internal double KeepsBusyAgain { get; set; }

    /// <summary>Before that they begin no other attack.</summary>
    internal double AttacksAgain { get; set; }

    /// <summary>When the last runner got to them.</summary>
    internal double Heard { get; set; }

    /// <summary>How strong each of their companies was when they last saw it or heard of it.</summary>
    internal Dictionary<string, int> Strong { get; } = [];

    /// <summary>How often an attack of theirs has failed, as far as they have heard, and whether they have gone over to their other idea.</summary>
    internal Dictionary<string, int> Failed { get; } = [];
    internal bool OtherIdea { get; set; }

    /// <summary>Until when nobody leads, because whoever did has fallen, and whether that has happened.</summary>
    internal double NobodyUntil { get; set; }
    internal bool Fell { get; set; }

    /// <summary>How much of the first one's resolve is in whoever leads now.</summary>
    internal float Resolve { get; set; } = 1;
    internal bool GivesUp { get; set; }

    /// <summary>By when each company should have set out that they sent an order to, and how many orders of today came to nothing, as far as they have seen.</summary>
    internal Dictionary<string, double> Due { get; } = [];
    internal int Unheeded { get; set; }

    /// <summary>How bold they are, about 1.</summary>
    internal float Bold { get; set; } = 1;
}

/// <summary>
/// Two sides that fight over something, with or without the player (#13234). Everything in it is a moment: a volley, an arrival, a round of blows, news that
/// reaches somebody, a decision. The clock asks for the earliest one and lets it happen, and nothing is worked out ahead.
/// </summary>
internal sealed partial class Battle
{
    /// <summary>How fast a company marches, runs at somebody and runs away, and how fast somebody runs with news, in metres a second.</summary>
    internal const double Marches = 1.3, Charges = 2.2, Flees = 2.6, RunsWithNews = 2.8;

    /// <summary>How long smoke needs until half of it is gone, in seconds.</summary>
    internal const double SmokeHalves = 40;

    private readonly ulong seed;
    private readonly List<Unit> units = [];
    private readonly Dictionary<string, int> holder = [];
    private readonly Dictionary<string, (double Amount, double Since)> smoke = [];
    private readonly Dictionary<string, double> apart = [];
    private readonly List<Runner> runners = [];
    private readonly List<Line> story = [];
    private readonly Mind[] minds;
    private readonly int[] store;
    private readonly Gun[] guns;
    private readonly List<int> mine = [], theirs = [];
    private readonly List<Hit> hits = [];
    private int dice, runnerIds;
    private double heldSince, evening;

    internal sealed class Gun(GunGround ground)
    {
        internal GunGround Ground { get; } = ground;
        internal int Shots { get; set; } = ground.Shots;
        internal double Next { get; set; }
        internal bool Silent { get; set; }
    }

    internal Battle(BattleGround ground, ulong seed, YourPart? part = null)
    {
        Ground = ground;
        You = new(this, part ?? new());
        this.seed = seed;
        Now = ground.Begin;
        evening = ground.Begin - TimeOfDay(ground.Begin) + ground.Evening;
        store = [.. ground.StoreShots];
        foreach (Stretch one in ground.Stretches) holder[one.Name] = one.Holder;
        foreach (Begins one in ground.Companies)
        {
            Vector2 at = one.Where == "" ? ground.Sides[one.Side].Camp : SpotOf(ground.Of(one.Where), one.Side);
            Company company = new(new(one.Name, ground.Sides[one.Side].Name, "foot", one.Full) { At = at, Powder = one.Full * one.Volleys, Leader = 1, Steady = one.Steady, Order = new(one.Where == "" ? "wait" : "hold", one.Where, Now) });
            Unit unit = new(company, one.Side) { At = one.Where, Stage = one.Where == "" ? Stage.Camp : Stage.Front, CameAt = Now, Next = one.Where == "" ? Now + 60 : Now + 20 + 20 * Throw() };
            units.Add(unit);
        }
        guns = [.. ground.Guns.Select(gun => new Gun(gun) { Next = Now + 180 + 60 * Throw() })];
        minds = [new(0), new(1)];
        foreach (Mind mind in minds)
        {
            mind.Heard = Now;
            mind.Bold = .85f + .3f * Throw();
            mind.Looks = Now + 20 + 40 * Throw() + (mind.Side == 1 ? ground.Late : 0);
            // They know their own ground and whom they put there.
            foreach (Unit unit in units.Where(unit => unit.Side == mind.Side)) (mind.Told[unit.Name], mind.Strong[unit.Name]) = (new(unit.Name, unit.At == "" ? "wait" : "hold", unit.At), unit.Company.Strength);
            foreach (Stretch one in ground.Stretches)
                mind.Knows[one.Name] = new(one.Name, Now, one.Holder, units.Where(unit => unit.Side == mind.Side && unit.At == one.Name).Sum(unit => unit.Company.Strength), 0, null, "as it was in the morning", []);
        }
        foreach (int side in (int[])[0, 1])
            Tell("decides", side, "", $"{Capital(ground.Sides[side].Name)} means to {ground.Plans[side].Wants}.");
    }

    /// <summary>The player in it.</summary>
    internal You You { get; }
    internal BattleGround Ground { get; }
    internal double Now { get; private set; }
    internal IReadOnlyList<Unit> Units => units;
    internal IReadOnlyList<Line> Story => story;
    internal IReadOnlyList<Runner> Runners => runners;
    internal IReadOnlyList<Mind> Minds => minds;
    internal IReadOnlyList<Gun> Guns => guns;

    /// <summary>Who has won: 0, 1, or -1 when neither has, and null while they fight.</summary>
    internal int? Won { get; private set; }
    internal double EndedAt { get; private set; }

    /// <summary>What is left of the sides, or null while they fight.</summary>
    internal Left[]? After { get; private set; }

    internal int HolderOf(string stretch) => holder[stretch];
    internal int StrengthOf(int side) => units.Where(unit => unit.Side == side).Sum(unit => unit.Company.Strength);
    internal int BeganWith(int side) => units.Where(unit => unit.Side == side).Sum(unit => unit.Company.Full);

    /// <summary>How much of somebody can be seen at a stretch, from 0 in the thickest smoke to 1.</summary>
    internal float SightAt(string stretch) => MathF.Exp(-(float)SmokeAt(stretch));

    private double SmokeAt(string stretch) => smoke.TryGetValue(stretch, out var there) ? there.Amount * Math.Pow(.5, (Now - there.Since) / SmokeHalves) : 0;

    private void Smokes(string stretch, double amount) => smoke[stretch] = (Math.Min(SmokeAt(stretch) + amount, 4), Now);

    /// <summary>The next throw, from 0 to just under 1. They are thrown only when something happens, and never because time passes.</summary>
    private float Throw() => (Wear.Mix(seed ^ Wear.Mix((ulong)dice++)) >> 40) / (float)(1 << 24);

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private void Tell(string kind, int side, string where, string says, string? why = null, string? seen = null, Shot? shot = null)
    {
        Line line = new(Now, kind, side, where, says, why, seen, shot);
        story.Add(line);
        You.Notices(line);
    }

    /// <summary>Where a side stands at a stretch: on the spot if it has it, and otherwise where it comes at it from.</summary>
    private Vector2 SpotOf(Stretch stretch, int side) => holder[stretch.Name] == side ? stretch.Spot : stretch.From[side];

    /// <summary>When the next thing happens, or null when it is over.</summary>
    internal double? NextAt
    {
        get
        {
            if (Won is not null) return null;
            double next = evening;
            foreach (Unit unit in units) next = Math.Min(next, unit.Next);
            foreach (Gun gun in guns) if (!gun.Silent && gun.Shots > 0) next = Math.Min(next, gun.Next);
            foreach (Runner runner in runners) next = Math.Min(next, runner.Arrives);
            foreach (Mind mind in minds) next = Math.Min(next, mind.Looks);
            next = Math.Min(next, You.Next);
            if (Ground.Decides is { } decides && holder[decides.Stretch] == decides.Side) next = Math.Min(next, heldSince + decides.For);
            return Math.Max(next, Now);
        }
    }

    private static double TimeOfDay(double at) => at % 86400;

    /// <summary>Lets everything happen that is due at that moment: arrivals and shots first, then news, then decisions.</summary>
    internal void Happen(double at)
    {
        Now = at;
        // By name and not by who was asked first, so that it comes out the same.
        foreach (Unit unit in units) if (Won is null && unit.Next <= at) Act(unit);
        foreach (Gun gun in guns) if (Won is null && !gun.Silent && gun.Shots > 0 && gun.Next <= at) Fires(gun);
        for (int i = 0; i < runners.Count && Won is null;)
        {
            if (runners[i].Arrives > at) { i++; continue; }
            Runner runner = runners[i];
            runners.RemoveAt(i);
            Arrives(runner);
        }
        if (Won is null && You.Next <= at) You.Act();
        foreach (Mind mind in minds) if (Won is null && mind.Looks <= at) Decide(mind);
        if (Won is not null) return;
        // As long as the others still fight for it, it isn't decided.
        if (Ground.Decides is { } fought && Fighting(fought.Stretch, 1 - fought.Side) > 0) heldSince = at;
        if (Ground.Decides is { } decides && holder[decides.Stretch] == decides.Side && at >= heldSince + decides.For) Ends(decides.Side, $"{Capital(Ground.Sides[decides.Side].Name)} has had {decides.Stretch} for {decides.For / 60:0} minutes, and it stays that way.");
        else if (at >= evening)
        {
            if (Day < Ground.Days) Night(); else Ends(Ground.Decides is { } still ? 1 - still.Side : HasMore(), "It gets dark.");
        }
    }

    /// <summary>Fights it to the end, or until then.</summary>
    internal void RunTo(double until = double.PositiveInfinity)
    {
        while (NextAt is double next && next <= until) Happen(next);
        // The time that went by without anything happening.
        if (Won is null && double.IsFinite(until) && until > Now) Now = until;
    }

    private void Ends(int won, string says)
    {
        Won = won;
        EndedAt = Now;
        After = Afterwards();
        You.SeesTheEnd(SeesTheEnd(won));
        Tell("end", won, "", $"{says} {(won < 0 ? "Neither side has won." : $"{Capital(Ground.Sides[won].Name)} has won.")}");
    }

    private Unit? Find(string name) => units.Find(unit => unit.Name == name);
    private IEnumerable<Unit> At(string stretch, int side) => units.Where(unit => unit.Side == side && unit.At == stretch);
    private int Fighting(string stretch, int side) => At(stretch, side).Where(unit => unit.Fights).Sum(unit => unit.Company.Strength);

    internal static string Hour(double at) => TimeSpan.FromSeconds(TimeOfDay(at)).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

    /// <summary>The whole of it to read, with what each side's leader knew and why they did what they did.</summary>
    internal string AsStory(bool volleys = true) => string.Join('\n', story.Where(line => volleys || line.Kind != "volley").Select(line => $"{Hour(line.At)} {line.Says}{(line.Why is null ? "" : $"\n           why: {line.Why}")}"));
}
