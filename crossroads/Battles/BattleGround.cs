using System.Numerics;

namespace Crossroads.Battles;

/// <summary>One of the two sides, with where it waits and who leads it.</summary>
/// <param name="Name">What people call it: the town, the Crown.</param>
/// <param name="Camp">Where its reserve stands and its powder lies.</param>
/// <param name="Lookout">Where whoever leads it stands. They see what can be seen from there, and hear of the rest.</param>
internal sealed record SideGround(string Name, Vector2 Camp, Vector2 Lookout);

/// <summary>
/// A stretch of ground worth fighting over. There is one spot in it that a side can hold, and for each side one from which it comes at that. Whoever
/// has the spot stands behind whatever there is to stand behind.
/// </summary>
/// <param name="Name">What people call it: the bridge.</param>
/// <param name="Spot">Where whoever holds it stands.</param>
/// <param name="From">Where the first and the second side come at it from, when the other holds it or nobody does.</param>
/// <param name="Room">How many companies of a side can fight here at once.</param>
/// <param name="Abreast">How many of a company get at the others when it comes to blows.</param>
/// <param name="Cover">What share of the shots at whoever holds it is stopped.</param>
/// <param name="Holder">Who has it when the battle begins: 0, 1, or -1 for nobody.</param>
/// <param name="After">What has to be taken before the first or the second side gets here at all, or null.</param>
/// <param name="Matters">What it is worth to have, against the others.</param>
/// <param name="Behind">The stretch whose defenders have the enemy behind them once this one is lost to them, or null.</param>
/// <param name="Hidden">Whether houses or trees keep it from the eyes of both who lead. They know of it only what they are told.</param>
internal sealed record Stretch(string Name, Vector2 Spot, Vector2[] From, int Room, int Abreast, float Cover, int Holder, string?[] After, float Matters = 1, string? Behind = null, bool Hidden = false)
{
    internal float Metres(int side) => Vector2.Distance(Spot, From[side]);
}

/// <summary>How a side means to go about it.</summary>
/// <param name="Wants">In words, for whoever reads the story.</param>
/// <param name="Attacks">Which stretches it wants to take, the most wanted first. Whatever it has it keeps if it can.</param>
/// <param name="OtherIdea">What it tries when that fails, or null.</param>
/// <param name="GivesUpAt">What share of its people it will lose, as far as whoever leads it knows, before it goes home.</param>
/// <param name="Day">What share it will lose in one go before it leaves it at that for a while. Later on the same day less is enough for that.</param>
/// <param name="Second">How much of that resolve is left in whoever leads after the first one has fallen, on average. One of them wants to go home, and another to see it through. With 1 whoever comes is as resolved as the first.</param>
/// <param name="Thrown">What share of that resolve goes with every time they were thrown back today, up to eight times.</param>
/// <param name="Leaves">What it leaves for its other idea because it can't keep both, or null when it only tries that as well.</param>
internal sealed record BattlePlan(string Wants, string[] Attacks, string? OtherIdea, float GivesUpAt, float Day = 1, float Second = .65f, string? Leaves = null, float Thrown = 0);

/// <summary>A gun, which stands where it stands and fires at one stretch.</summary>
internal sealed record GunGround(string Name, int Side, Vector2 At, string Target, int Shots);

/// <summary>Something with powder in it that belongs to a side and stands somewhere, because it hasn't got there.</summary>
/// <param name="For">The stretch where they wait for it.</param>
internal sealed record PowderCart(int Side, Vector2 At, string For, int Shots);

/// <summary>A company as it stands at the beginning.</summary>
/// <param name="Where">At which stretch, or "" in the camp.</param>
/// <param name="Steady">How steady they are, from a mob at 0 over soldiers in the middle to old soldiers at 1.</param>
internal sealed record Begins(string Name, int Side, int Full, string Where, int Volleys, float Steady = .5f);

/// <summary>Everything there is before the first shot.</summary>
internal sealed record BattleGround(string Name, SideGround[] Sides, Stretch[] Stretches, BattlePlan[] Plans, Begins[] Companies, GunGround[] Guns, PowderCart? Cart, int[] StoreShots)
{
    /// <summary>The hour at which it begins, and by which it is over for the day, in seconds of the day.</summary>
    internal double Begin { get; init; } = 7 * 3600;
    internal double Evening { get; init; } = 19 * 3600;

    /// <summary>How many times as long everything takes its time here as at the bridge: loading, waiting for the moment to run at them, thinking it over.</summary>
    internal double Pace { get; init; } = 1;

    /// <summary>How long whoever leads waits after sending people to take something before they send others to take something else, in seconds.</summary>
    internal double Between { get; init; }

    /// <summary>How much later whoever leads the second side begins, in seconds.</summary>
    internal double Late { get; init; } = 120;

    /// <summary>Whether everybody can see that the second side is far stronger.</summary>
    internal bool Outnumbered { get; init; }

    /// <summary>How many days it may last.</summary>
    internal int Days { get; init; } = 1;

    /// <summary>The stretch that decides it, for whoever has it this long, in seconds, or null when only giving up ends it.</summary>
    internal (string Stretch, int Side, double For)? Decides { get; init; }

    internal Stretch Of(string name) => Array.Find(Stretches, one => one.Name == name) ?? throw new ArgumentException($"There is no {name} in {Name}.", nameof(name));
    /// <summary>The stretch that matters most.</summary>
    internal Stretch Main => Stretches.MaxBy(one => one.Matters)!;
    internal bool Has(string name) => Array.Exists(Stretches, one => one.Name == name);

    /// <summary>Which stretch can be closed for good by whoever brings its wall down, or null.</summary>
    internal string? Wall { get; init; }

    /// <summary>How things stand between the sides before anybody else comes.</summary>
    internal enum Odds { Even, Weak, Hopeless }

    /// <summary>The bridge of docs/battles.md. The town holds it, and the Crown wants it.</summary>
    internal static BattleGround Bridge(Odds odds) => new("the bridge",
        [new("the town", new(-95, 15), new(-75, -20)), new("the Crown", new(430, 40), new(190, -20))],
        [
            new("the bridge", new(-40, 0), [new(-85, 0), new(40, 0)], Room: 2, Abreast: 8, Cover: .5f, Holder: 0, After: [null, null], Matters: 2),
            new("the ford", new(-40, 260), [new(-70, 220), new(40, 270)], Room: 2, Abreast: 20, Cover: .45f, Holder: 0, After: [null, null], Matters: 1, Hidden: true),
            new("the lane", new(-75, 120), [new(-90, 60), new(-60, 200)], Room: 1, Abreast: 5, Cover: .4f, Holder: 0, After: [null, "the ford"], Matters: 1.4f, Behind: "the bridge", Hidden: true),
        ],
        [
            new("keep the bridge until the evening", [], "the lane", .6f, Leaves: "the ford"),
            new("take the bridge and keep it whole", ["the bridge"], "the ford", odds is Odds.Weak ? .48f : Resolve(odds, .36f), Second: odds switch { Odds.Weak => .39f, Odds.Even => .4f, _ => 1 }),
        ],
        [
            new("the town guard", 0, 40, "the bridge", 14, Steady: .75f), new("Hanna's people", 0, 35, "the bridge", 12), new("the millers", 0, 30, "the ford", 14), new("the boatmen", 0, 25, "", 14, Steady: .25f),
            .. Crown(odds switch { Odds.Even => 5, Odds.Weak => 8, _ => 15 }),
        ],
        [new("the gun by the mill", 0, new(-60, -90), "the bridge", 30), new("the left gun", 1, new(230, -70), "the bridge", 40), new("the right gun", 1, new(230, 30), "the bridge", 40)],
        new(0, new(-78, 150), "the bridge", 900), [300, 6000])
    { Decides = ("the bridge", 1, 900), Wall = "the lane", Outnumbered = odds is not Odds.Even };

    /// <summary>What the Crown will lose before it goes home. When it has come with so many that it can't fail, it won't be put off by much.</summary>
    private static float Resolve(Odds odds, float usual) => odds is Odds.Hopeless ? .95f : usual;

    /// <summary>An open field with fifteen companies of forty on each side when they are even, for two days. Nobody has anything of it when it begins.</summary>
    internal static BattleGround Field(Odds odds)
    {
        string[] names = ["the town guard", "Hanna's people", "the millers", "the boatmen", "the smiths", "the carters", "the bakers", "the upper street", "the lower street", "the quarrymen", "the woodcutters", "the tanners", "the students", "the old guard", "the farmhands"];
        int town = odds switch { Odds.Even => 15, Odds.Weak => 10, _ => 6 };
        BattlePlan both = new("have the farm and the road by the second evening", ["the farm", "the road", "the mound"], "the brook", .76f, Day: .075f, Thrown: .05f, Second: odds is Odds.Hopeless ? 1 : .66f);
        return new("the field",
            [new("the town", new(-380, 0), new(-200, 50)), new("the Crown", new(380, 0), new(200, -50))],
            [
                new("the mound", new(0, -240), [new(-80, -240), new(80, -240)], Room: 1, Abreast: 20, Cover: .3f, Holder: -1, After: [null, null], Matters: 1.2f),
                new("the farm", new(0, -110), [new(-70, -110), new(70, -110)], Room: 2, Abreast: 12, Cover: .5f, Holder: -1, After: [null, null], Matters: 2),
                new("the road", new(0, 20), [new(-80, 20), new(80, 20)], Room: 1, Abreast: 20, Cover: .2f, Holder: -1, After: [null, null], Matters: 1.5f),
                new("the hedge", new(-40, 140), [new(-60, 140), new(60, 140)], Room: 1, Abreast: 20, Cover: .35f, Holder: 0, After: [null, null], Hidden: true),
                new("the brook", new(40, 260), [new(-60, 260), new(70, 260)], Room: 1, Abreast: 20, Cover: .35f, Holder: 1, After: [null, null], Hidden: true),
            ],
            [both, both with { OtherIdea = "the hedge", GivesUpAt = odds is Odds.Weak ? .97f : Resolve(odds, .76f), Thrown = odds is Odds.Hopeless ? 0 : .05f }],
            [
                .. names.Take(town).Select((name, i) => new Begins(name, 0, 40, i == 0 ? "the hedge" : "", 14, name switch { "the old guard" => 1, "the town guard" => .75f, "the carters" or "the students" or "the farmhands" => .25f, _ => .5f })),
                .. Crown(15).Select((one, i) => one with { Full = 40, Volleys = 14, Where = i == 0 ? "the brook" : "", Steady = i switch { 0 => .75f, 4 => 1, 6 or 12 or 14 => .25f, _ => .5f } }),
            ],
            [new("the gun by the barn", 0, new(-190, -120), "the farm", 60), new("the gun on the road", 0, new(-190, 0), "the road", 60), new("the left gun", 1, new(190, -120), "the farm", 60), new("the right gun", 1, new(190, 0), "the road", 60)],
            new(0, new(-260, 330), "the farm", 2400), [3000, 3000])
        { Wall = "the hedge", Days = 2, Pace = 2.5, Late = 0, Between = 3300, Outnumbered = odds is not Odds.Even };
    }

    private static IEnumerable<Begins> Crown(int companies)
    {
        string[] names = ["First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth", "Ninth", "Tenth", "Eleventh", "Twelfth", "Thirteenth", "Fourteenth", "Fifteenth"];
        for (int i = 0; i < companies; i++) yield return new($"the {names[i]}", 1, 42, "", 24, Steady: i == 0 ? .75f : i == companies - 1 ? .25f : .5f);
    }
}
