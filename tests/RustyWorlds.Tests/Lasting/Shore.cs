using System.Globalization;
using RustyWorlds.Lasting;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Lasting;

/// <summary>
/// Two timber houses beside each other and a stretch of town wall, only as numbers. The houses burn by a rough rule, the wall is shot at and mended, and all of it is the same
/// few parts. Everything that changes is told with its moment.
/// </summary>
internal sealed class Shore : ISiteRules, ITimeRules, INearSites
{
    internal const string Person = "person", Wagon = "wagon";
    private const double Flies = 10;

    private static readonly SitePlan wall = new("wall", new PartPlan("foot") { Asked = [Person, Wagon] }, new PartPlan("walk") { RestsOn = ["foot"] });

    internal Shore(Shore? before = null)
    {
        Mends = new("mends", (one, moment) => Sites!.Set(one.Part, Left.Whole, moment));
        // A shot makes a hole, and the next one makes a gap of it. What it has left goes on into the part behind.
        Shot = new("shot", (one, moment) =>
        {
            Told.Add(Said(moment, $"lands on {one.Part}"));
            if (one.Part.Left != Left.Gone) Sites!.Set(one.Part, one.Part.Left == Left.Through ? Left.Gone : Left.Through, moment);
            else Sites!.Set(one.Part, Left.Gone, moment);
            if (one.Much > 0) Sites!.Begin(Shot!, one.Part.Site.Part("back"), moment, moment + .25);
        }) { MeetsWhatIsThere = true };
        Burns = new("burns", Burn) { FinerNear = true };
        Sites = new Sites(this, [Mends, Shot, Burns], this);
        foreach (SitePlan plan in (SitePlan[])[House("left"), House("right"), wall]) Sites.Add(plan);
        if (before is not null)
        {
            Told = before.Told;
            // It goes through text, as a save does.
            Sites.Restore(System.Text.Json.JsonSerializer.Deserialize<SitesState>(System.Text.Json.JsonSerializer.Serialize(before.Sites.Read()))!);
        }
        Clock = new(this, [new Due("sites", () => Sites.NextAt, Sites.SettleAt)], before?.Clock.Read() ?? new ClockState(0));
    }

    internal OngoingKind Mends { get; }
    internal OngoingKind Shot { get; }
    internal OngoingKind Burns { get; }
    internal Sites Sites { get; }
    internal Clock Clock { get; }
    internal List<string> Told { get; } = [];

    /// <summary>What burns near the player and how far it has got, as the test has it.</summary>
    internal List<NearState> Near { get; } = [];
    internal int Asked { get; private set; }

    /// <summary>What has happened near the player that is only told when somebody asks how far it is.</summary>
    internal Action? Untold { get; set; }

    private static SitePlan House(string name) => new(name,
        new PartPlan("front") { SpreadsTo = ["back", "door", "upper front"] },
        new PartPlan("back") { SpreadsTo = ["front", "stair", "upper back"] },
        new PartPlan("door") { SpreadsTo = ["front"], Asked = [Person] },
        new PartPlan("stair") { RestsOn = ["back"], SpreadsTo = ["upper front", "upper back"] },
        new PartPlan("upper front") { RestsOn = ["front"], SpreadsTo = ["upper back", "roof front"] },
        new PartPlan("upper back") { RestsOn = ["back"], SpreadsTo = ["upper front", "roof back"] },
        new PartPlan("roof front") { RestsOn = ["upper front"], SpreadsTo = ["roof back"] },
        new PartPlan("roof back") { RestsOn = ["upper back"], SpreadsTo = ["roof front"] });

    internal SitePart At(string site, string part) => Sites.TryGet(site, out Site? its) ? its.Part(part) : throw new ArgumentException(site);
    internal Site Of(string site) => Sites.TryGet(site, out Site? its) ? its : throw new ArgumentException(site);

    internal void Light(string site, string part) => Sites.Begin(Burns, At(site, part), Clock.Now, Clock.Now + 20);
    internal void Fires(string site, string part, double at, double through = 0) => Sites.Begin(Shot, At(site, part), at, at + Flies, through);
    internal void Mend(string site, string part, double hours) => Sites.Begin(Mends, At(site, part), Clock.Now, Clock.Now + hours);

    internal void Pass(double time)
    {
        Clock.Begin("waits", time);
        while (Clock.Pass() != Passing.Over) { }
    }

    /// <summary>A part burns in five pieces. After each it may catch another or go out, and after the last it is gone.</summary>
    private void Burn(Ongoing one, double moment)
    {
        if (one.Times == 0) Told.Add(Said(moment, $"burns in {one.Part}"));
        if (one.Times == 4)
        {
            Sites.Set(one.Part, Left.Gone, moment);
            return;
        }
        if (one.Times == 2) Sites.Set(one.Part, Left.Damaged, moment);
        foreach (SitePart other in one.Part.SpreadsTo)
            if (other.Left != Left.Gone && Sites.Find(other, Burns) is null && Throw(one, other.Name) < .3) Sites.Begin(Burns, other, moment, moment + 5 + 20 * Throw(one, other.Name + " when"));
        if (one.Part is { Site.Name: "left", Name: "roof back" } && At("right", "roof back") is { Left: not Left.Gone } next && Sites.Find(next, Burns) is null && Throw(one, "over") < .5) Sites.Begin(Burns, next, moment, moment + 30);
        one.GoesOn(moment + 10 + 20 * Throw(one, "on"), (one.Times + 1) / 5d);
    }

    /// <summary>A throw that follows from what it is for, and not from who else has thrown before.</summary>
    private static double Throw(Ongoing one, string which)
    {
        ulong mixed = 14695981039346656037;
        foreach (char letter in $"{one.Part}/{one.Part.Make}/{one.Times}/{which}") mixed = (mixed ^ letter) * 1099511628211;
        mixed ^= mixed >> 29;
        mixed *= 0xBF58476D1CE4E5B9;
        return (mixed >> 40) / (double)(1 << 24);
    }

    // What the sites ask.

    public bool Is(SitePart part, string asked) => part.Left >= (asked == Wagon ? Left.Gone : Left.Through);
    public void Changed(SitePart part, Left was, double moment) => Told.Add(Said(moment, $"{part} {part.Left}"));
    public void Answers(SitePart part, string asked, bool now, double moment)
    {
        Assert.Equal(moment, Clock.Now);
        Told.Add(Said(moment, $"a {asked} {(now ? "gets" : "no longer gets")} through {part}"));
    }

    public void Takes(Site site, IReadOnlyList<Ongoing> ongoing)
    {
        Near.Clear();
        Near.AddRange(ongoing.Select(one => new NearState(one.Part.Name, one.What, one.Since, one.Next, one.Much, one.Times)));
    }

    public IReadOnlyList<NearState> Reads(Site site)
    {
        Asked++;
        Untold?.Invoke();
        return [.. Near];
    }

    public void Leaves(Site site) => Near.Clear();


    private static string Said(double moment, string what) => string.Create(CultureInfo.InvariantCulture, $"{moment:0.###} {what}");
}
