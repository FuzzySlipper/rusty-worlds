using System.Numerics;
using Crossroads.Battles;
using Crossroads.Ring;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Time;

namespace Crossroads.Skirmish;

/// <summary>Who is a person: whoever is near the player, everybody, or nobody.</summary>
internal enum Shows { Near, Everybody, Nobody }

/// <summary>What is otherwise than usual here.</summary>
internal sealed record SkirmishRules
{
    public ulong Seed { get; init; } = 1;
    public Shows Shows { get; init; } = Shows.Near;

    /// <summary>How many bodies there is room for beside the player's, and how many updates ground takes to load.</summary>
    public int Room { get; init; } = 40;
    public int Loads { get; init; }

    /// <summary>Whether the others go for the player. Without it they only watch, which is for counting what coming and going does by itself.</summary>
    public bool SeesYou { get; init; } = true;
    /// <summary>Whether they can lose heart.</summary>
    public bool Hearts { get; init; }
    /// <summary>What kind of soldiers they are.</summary>
    public SoldiersHeart Soldiers { get; init; } = SoldiersHeart.Soldiers;
    public FarValues Far { get; init; } = FarValues.Measured;
}

/// <summary>Everything a save has of the battle, in one part.</summary>
/// <param name="Near">Who is a person, in the order in which they are asked. It doesn't follow from where they stand.</param>
internal sealed record SkirmishSave(ClockState Clock, int Round, IReadOnlyList<CompanyState> Companies, IReadOnlyList<OneState> Ones, IReadOnlyList<NearState> Near, LedgerState<Nothing, Nothing> People, StrikesState Strikes, Vector2 Centre, double YouDownSince, PressureState? Pressure, BreathSave YourBreath, ulong Seed, bool SeesYou)
{
    /// <summary>Whether they can lose heart, how often they have been asked, and how many have run and come back.</summary>
    public bool Hearts { get; init; }

    /// <summary>Who has won, or "nobody". Null while they still fight.</summary>
    public string? Winner { get; init; }

    /// <summary>What kind of soldiers they are.</summary>
    public SoldiersHeart? Soldiers { get; init; }
    public int Asked { get; init; }
    public Lost Lost { get; init; }
}

/// <summary>How many have lost heart and run, and how many of them came back.</summary>
internal readonly record struct Lost(int Ran, int Back);

internal sealed record Nothing;

/// <summary>
/// Two companies in the open and a reserve behind each, ten and ten (#13235). Far from the player everybody is a number, and near them the same soldiers are people. Each soldier
/// is a number, a person or fallen, and exactly one of these. There is one list of who has fallen, in <see cref="Company"/>, one clock, and one record of what somebody has borne.
/// </summary>
internal sealed partial class Skirmish : ITimeRules, INearRules
{
    internal const string Hours = "hours that pass at once", Waits = "wait", Attacks = "attack", ComesIn = "go", GoesBack = "go back", IsBack = "rest";

    /// <summary>How near somebody comes who becomes a person, how far off they are when they become a number again, and how far about the player ground is there, in metres.</summary>
    internal const float Near = 12, Far = 16, Sight = 28;

    // How far apart they stand in a row, how far the front rows are from the middle, where reserves wait, and how fast a company marches.
    private const float InARow = 1.6f, OutOfLine = 1, Front = 8, Behind = 55, Marches = 1.8f;

    private readonly SkirmishRules rules;
    private readonly One[] all;
    private readonly int[] order;
    private readonly float[] ranks;
    private readonly FarRule far;
    private readonly Func<One, bool> fights;
    private readonly Func<One, int> near;
    // How many are at each of them. It is added up anew whenever it is asked for, so that a save needn't have it.
    private readonly int[] crowd, numbers;
    private readonly Func<One, Vector2> where;
    private readonly Action<One, Vector2, float> moves;
    private readonly Action<One, float> hit;
    private Vector2 centre, loads;
    private int loaded, round;
    private bool ends;

    internal Skirmish(Barriers barriers, IReadOnlyList<CompanyState> companies, SkirmishRules rules, Vector3 player, SkirmishSave? saved = null)
    {
        this.rules = rules;
        CourageValues lines = new RingValues().Lines;
        Companies = [.. (saved?.Companies ?? companies).Select(one => new Company(one))];
        all = [.. Companies.SelectMany(of => Enumerable.Range(1, of.Full).Select(number => (of, number))).Select((one, index) => new One(one.of, one.number, index, lines))];
        (order, ranks, crowd, numbers) = (new int[all.Length], new float[all.Length], new int[all.Length], new int[all.Length]);
        (fights, near, where, moves, hit) = (Fights, one => crowd[one.Index], FeetOf, Stand, Hit);
        far = new FarRule(all, rules.Seed, rules.Far);
        Soldiers = saved?.Soldiers ?? rules.Soldiers;
        nerve = [.. all.Select(one => (Wear.Mix(rules.Seed ^ Wear.Mix(Wear.Of(one.Name) + 2)) >> 40) / (float)(1 << 24) * 2 - 1)];
        if (saved is null) foreach (One one in all) (one.Off, one.Yaw) = (SlotOf(one), one.Of.Facing);
        else for (int i = 0; i < all.Length; i++) (all[i].Off, all[i].Yaw, all[i].Borne, all[i].At, all[i].Lies, all[i].Ready, all[i].Since) = (saved.Ones[i].Off, saved.Ones[i].Yaw, saved.Ones[i].Borne, saved.Ones[i].At, saved.Ones[i].Lies, saved.Ones[i].Ready, saved.Ones[i].Since);
        for (int i = 0; i < (saved is null ? 0 : all.Length); i++)
        {
            all[i].Fled = saved!.Ones[i].Fled;
            all[i].Heart.State = saved.Ones[i].Heart;
        }
        round = saved?.Round ?? 0;
        centre = loads = saved?.Centre ?? new(player.X, player.Z);
        People = new NearFight(barriers, all, rules.Seed, this, saved?.Clock.Now ?? 0, saved?.People);
        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) People.Roster.Lived(stretch.To);
                else People.Roster.Pass(stretch.To);
            }),
            new Due("marches", NextArrival, Arrive),
            new Due("rounds", () => Winner is null ? (round + 1) * FarRule.Round : null, _ => Rounds()),
            new Due("hearts", NextAsked, _ => AskHearts()),
            new AtAStop("everyone", _ => People.Roster.Place()),
        ], saved?.Clock ?? new ClockState(0));
        if (saved is null) foreach (One one in all) one.Ready = People.AtFirst(one);
        People.Begins(player, saved?.Near, saved?.Strikes, saved?.Pressure, saved?.YouDownSince ?? 0, saved?.YourBreath ?? new(0, 100));
        foreach (NearState one in saved?.Near ?? []) if (one.One >= 0) (all[one.One].IsNear, all[one.One].Leaves) = (true, one.Leaves);
        Winner = saved?.Winner;
        (Hearts, asked, Lost) = (saved?.Hearts ?? rules.Hearts, saved?.Asked ?? 0, saved?.Lost ?? default);
        if (saved is null) See();
    }

    /// <summary>Ten and ten in front, and ten behind each.</summary>
    internal static IReadOnlyList<CompanyState> TenAndTen(int blue = 10, int red = 10, bool reserves = true) =>
    [
        new("the first blue", "blue", "foot", blue) { At = new(0, Front), Order = new(Attacks, "", 0), Leader = 1 },
        new("the first red", "red", "foot", red) { At = new(0, -Front), Facing = MathF.PI, Order = new(Attacks, "", 0), Leader = 1 },
        .. reserves ? (CompanyState[])
        [
            new("the second blue", "blue", "foot", blue) { At = new(0, Front + Behind), Order = new(Waits, "", 0), Leader = 1 },
            new("the second red", "red", "foot", red) { At = new(0, -Front - Behind), Facing = MathF.PI, Order = new(Waits, "", 0), Leader = 1 },
        ] : [],
    ];

    internal SkirmishRules Rules => rules;
    internal IReadOnlyList<Company> Companies { get; }
    internal IReadOnlyList<One> All => all;
    internal Clock Clock { get; }
    internal NearFight People { get; }

    /// <summary>Which side has the field, once the other has nobody left who fights or comes to.</summary>
    internal string? Winner { get; private set; }

    internal SkirmishSave Save()
    {
        IReadOnlyList<NearState> near = People.Save();
        return new(Clock.Read(), round, [.. Companies.Select(one => one.Read())], [.. all.Select(one => new OneState(one.Off, one.Yaw, one.Borne, one.At, one.Lies, one.Ready, one.Fled, one.Heart.State, one.Since))], near, People.Ledger.Read(), People.Strikes.Save(), loads, People.YouDownSince, People.Strikes.KeepsPressure(People.Player), People.YourBreath.Save(), rules.Seed, rules.SeesYou) { Hearts = Hearts, Winner = Winner, Soldiers = Soldiers, Asked = asked, Lost = Lost };
    }

    // Time.

    string? ITimeRules.HeldBy
    {
        get
        {
            Rank();
            foreach (One one in all) if (Wanted(one) && !one.IsNear && Vector2.Distance(FeetOf(one), centre) > Sight) return "the ground";
            return null;
        }
    }

    /// <summary>One update. Returns whether the world went on.</summary>
    internal bool Step(double seconds, Vector3 player, float yaw = 0)
    {
        People.YouAre(player, yaw);
        Vector2 at = new(player.X, player.Z);
        // What has begun to load is loaded, and then the ground follows the player again.
        if (centre == loads && Vector2.Distance(centre, at) > 1) (loads, loaded) = (at, 0);
        if (centre != loads && loaded++ >= rules.Loads) centre = loads;
        if (!Clock.Step(seconds)) return false;
        Array.Clear(crowd);
        People.CountsAt(crowd);
        Array.Clear(numbers);
        foreach (One one in all) if (one is { IsNear: false, At: >= 0, Stands: true }) numbers[one.At]++;
        People.Step(Clock.Now, (float)seconds);
        Judges();
        See();
        People.Roster.Step(Clock.Now);
        return true;
    }

    /// <summary>So many seconds pass at once. First everybody becomes a number, in ordinary steps in which nobody begins anything, so that one rule has the whole of it.</summary>
    internal void Rest(double seconds, double step, Vector3 player)
    {
        ends = true;
        See();
        while (all.Any(one => one.IsNear)) Step(step, player);
        Clock.Begin(Hours, seconds);
    }

    /// <summary>A piece of the hours passes, or what is left of them. Returns whether they are over.</summary>
    internal bool Pass(double seconds = double.PositiveInfinity)
    {
        if (Clock.Pass(seconds) != Passing.Over) return false;
        ends = false;
        See();
        People.Roster.Step(Clock.Now);
        return true;
    }

    // Far away.

    private void Rounds()
    {
        round++;
        Array.Clear(crowd);
        People.CountsAt(crowd);
        far.Goes(round, People.Pace, fights, near, where, moves, hit);
        Judges();
    }

    private void Stand(One one, Vector2 feet, float yaw)
    {
        one.Yaw = yaw;
        if (one.Fled is null) one.Off = feet - one.Of.Where(Clock.Now);
        else one.Fled = feet;
    }

    private void Hit(One one, float how)
    {
        if (++one.Borne >= People.Bears) Falls(one, FeetOf(one), how);
    }

    private void Falls(One one, Vector2 feet, float how)
    {
        // Whoever had run was lost to them already, and now it is for good.
        bool ran = one.Fled is not null, led = one.Of.Leader == one.Number;
        if (ran) one.Of.Returns(one.Number);
        one.Fled = null;
        if (!one.Of.Falls(one.Number, how < .3f ? Gone.Dead : how < .6f ? Gone.BadlyHurt : Gone.LightlyHurt, Clock.Now)) throw new InvalidOperationException($"{one.Name} has fallen twice.");
        (one.Lies, one.At, one.IsNear, one.Leaves) = (feet, -1, false, false);
        if (!ran) SeeLost(one, Loss.Fell, feet, led);
    }

    // The companies.

    private bool Fights(One one) => one.Of.Order.Does == Attacks && one.Fled is null;

    /// <summary>Whether a company that has lost a third goes back now, and somebody comes in for it. Without anybody to come it stays.</summary>
    private void Judges()
    {
        if (Winner is not null) return;
        foreach (Company one in Companies)
        {
            if (one.Order.Does != Attacks || one.Fallen.Count * 3 < one.Full) continue;
            if (Reserve(one.Side) is not Company fresh) continue;
            Sends(fresh, ComesIn, one.At);
            Sends(one, GoesBack, one.At + new Vector2(24, one.Side == "blue" ? Behind : -Behind));
        }
        string? left = null;
        foreach (Company one in Companies)
        {
            if (one.Strength == 0 || one.Order.Does is not (Attacks or ComesIn) && !(one.Order.Does == Waits && Reserve(one.Side) == one)) continue;
            if (left is not null && left != one.Side) return;
            left = one.Side;
        }
        Winner = left ?? "nobody";
    }

    private Company? Reserve(string side)
    {
        foreach (Company one in Companies) if (one.Side == side && one.Order.Does == Waits && one.Strength > 0) return one;
        return null;
    }

    private void Sends(Company one, string does, Vector2 to)
    {
        // Where each of them stands is counted from the middle, and that goes on from where it is.
        one.Order = new(does, "", Clock.Now);
        one.SetsOut(to, Clock.Now, Clock.Now + Vector2.Distance(one.Where(Clock.Now), to) / Marches);
        foreach (One soldier in all) if (soldier.Of == one) (soldier.At, soldier.Yaw) = (-1, soldier.IsNear ? soldier.Yaw : one.Facing);
    }

    private double? NextArrival()
    {
        double? next = null;
        foreach (Company one in Companies) if (one.March is March march && !(march.Arrives >= next)) next = march.Arrives;
        return next;
    }

    private void Arrive(double now)
    {
        foreach (Company one in Companies)
        {
            if (one.March is not March march || march.Arrives > now) continue;
            one.Halts(Clock.Now);
            one.Facing = one.Side == "blue" ? 0 : MathF.PI;
            one.Order = new(one.Order.Does == ComesIn ? Attacks : IsBack, "", Clock.Now);
        }
    }

    // Who is a person.

    /// <summary>Where they stand, whether they are a number or a person, or where they lie.</summary>
    internal Vector2 FeetOf(One one) => one.Lies ?? (one.IsNear ? People.FeetOf(one) : one.Fled ?? one.Of.Where(Clock.Now) + one.Off);

    /// <summary>
    /// Where somebody has their place in the row, from its middle. No row is quite straight. If this one were, all would meet in the same step, and then who strikes first is the
    /// same for every pair and follows from nothing but who is asked first.
    /// </summary>
    private Vector2 SlotOf(One one) => new((one.Number - (one.Of.Full + 1) / 2f) * InARow, ((Wear.Mix(rules.Seed ^ Wear.Mix(Wear.Of(one.Name) + 1)) >> 40) / (float)(1 << 24) - .5f) * 2 * OutOfLine);

    /// <summary>
    /// Who comes near and who leaves, between two steps. A number may become a person at any time, for between two rounds nothing of theirs is under way. A person becomes a
    /// number once no blow of theirs or at them is on its way. Until then they begin none and nobody begins one at them, so that never takes longer than one blow.
    /// </summary>
    private void See()
    {
        // Time may have passed at once since their last step, and whoever becomes a person now counts from this moment.
        People.IsAt(Clock.Now);
        Rank();
        int room = rules.Room;
        foreach (One one in all)
        {
            if (!one.IsNear) continue;
            // They begin nothing more, but they stay with whom they had, also as a number.
            bool left = one.Leaves;
            one.Leaves = !Wanted(one);
            if (one.Leaves != left) one.At = one.Leaves ? People.AtWhom(one) : -1;
            if (one.Leaves && !People.IsBusy(one)) Goes(one);
            else room--;
        }
        foreach (int i in order)
        {
            if (room <= 0 || i < 0) break;
            One one = all[i];
            if (one.IsNear || !Wanted(one)) continue;
            People.Comes(one, far.Meanwhile(one, round, Clock.Now, People.Pace, fights, where));
            (one.IsNear, one.Leaves, one.At) = (true, false, -1);
            room--;
        }
    }

    private void Goes(One one)
    {
        (Vector2 feet, float yaw, int borne, one.Ready) = People.Goes(one);
        one.IsNear = one.Leaves = false;
        (one.Borne, one.Since) = (borne, Clock.Now);
        Stand(one, feet, yaw);
    }

    private bool Wanted(One one) => ranks[one.Index] < float.PositiveInfinity;

    /// <summary>
    /// Says who is to be a person, the nearest first, as far as there is room. Whoever is one already keeps it a little longer, and so does whoever has only a person to fight:
    /// two who stand before each other are not to wait for ever because one is a number.
    /// </summary>
    private void Rank()
    {
        const float holds = Far - Near;
        Array.Fill(ranks, float.PositiveInfinity);
        Array.Fill(order, -1);
        if (ends || rules.Shows == Shows.Nobody) return;
        Vector2 you = People.You;
        int many = 0;
        foreach (One one in all)
        {
            if (!one.IsHere) continue;
            float off = 0;
            if (rules.Shows == Shows.Near)
            {
                off = Vector2.Distance(FeetOf(one), you);
                if (off > Far) continue;
                if (one.IsNear ? !Fights(one) || People.HasSomebody(one) : MeetsAPerson(one)) off -= holds;
                if (off > Near) continue;
            }
            // Those who are as near go by a throw, and never by who comes first in the list.
            ranks[one.Index] = off * 1000 + (Wear.Mix(rules.Seed ^ (ulong)one.Index) >> 54) / 1024f;
            int at = many++;
            for (; at > 0 && ranks[order[at - 1]] > ranks[one.Index]; at--) order[at] = order[at - 1];
            order[at] = one.Index;
        }
        for (int i = rules.Room; i < many; i++) (ranks[order[i]], order[i]) = (float.PositiveInfinity, -1);
    }

    private bool MeetsAPerson(One one)
    {
        if (!Fights(one) || one.At >= 0 && !all[one.At].IsNear) return false;
        foreach (One other in all) if (other.IsNear && other.Stands && other.Of.Side != one.Of.Side && Vector2.DistanceSquared(FeetOf(other), FeetOf(one)) < 9) return true;
        return false;
    }

    // What the people near ask.

    bool INearRules.SeesYou => rules.SeesYou;
    bool INearRules.Fights(One one) => Fights(one) && !ends;
    int INearRules.NumbersAt(One one) => numbers[one.Index];

    (int Who, float Far) INearRules.NearestFar(One one, int already)
    {
        (int best, float least) = (-1, float.PositiveInfinity);
        Vector2 own = FeetOf(one);
        foreach (One other in all)
        {
            if (other.IsNear || !other.Stands || other.Of.Side == one.Of.Side || !Fights(other)) continue;
            float much = Vector2.Distance(own, FeetOf(other)) + 3 * (crowd[other.Index] + numbers[other.Index] - (already == other.Index ? 1 : 0)) - (already == other.Index ? 1 : 0);
            if (much < least) (best, least) = (other.Index, much);
        }
        return (best, least);
    }

    bool INearRules.Runs(One one) => one.Fled is not null;
    void INearRules.Fell(One one, Vector2 feet, float how) => Falls(one, feet, how);

    /// <summary>Whoever marches keeps to their place in the row. Whoever has nobody to fight near them goes where somebody is, also where there are only numbers.</summary>
    Vector2? INearRules.GoesTo(One one, int toward)
    {
        if (one.Fled is not null) return Gathering(one);
        if (!Fights(one)) return one.Of.March is null && one.Of.Order.Does != IsBack ? null : one.Of.Where(Clock.Now) + SlotOf(one);
        if (toward >= 0 && all[toward].Stands && Fights(all[toward])) return FeetOf(all[toward]);
        (Vector2? best, float least) = (null, float.PositiveInfinity);
        Vector2 own = FeetOf(one);
        foreach (One other in all)
            if (other.Stands && other.Of.Side != one.Of.Side && Fights(other) && Vector2.Distance(own, FeetOf(other)) is float off && off < least) (best, least) = (FeetOf(other), off);
        return best;
    }
}
