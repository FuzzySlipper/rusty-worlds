using System.Numerics;
using Crossroads.Letter;
using RustyWorlds.Containers;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Houses;

/// <summary>Where the letter is: in a drawer, with the player, with a neighbour who brings it away, or nowhere any more. Where it has a story, also on the ground or with somebody in that.</summary>
internal enum LetterIs { InItsDrawer, WithYou, Burnt, Broken, WithANeighbour, OnTheGround, WithSomebody }

/// <summary>What a save has of the houses.</summary>
/// <param name="Cubes">Each house, cube by cube.</param>
/// <param name="NobodyHelps">Whether the neighbours were told to keep out of it.</param>
/// <param name="Rains">Whether it rains.</param>
/// <param name="Day">What the people of the letter are about, where there are any.</param>
/// <param name="Fires">What the fire was at in each house as the player last was near it, or null where none was.</param>
internal sealed record HousesSave(ClockState Clock, SitesState Sites, string[] Cubes, LetterSave Letter, Vector3 Feet, float Yaw, FireKept?[]? Fires = null, bool NobodyHelps = false, bool Rains = false, DaySave? Day = null);

/// <summary>What a fire near the player was at in a house, to go on with there later.</summary>
/// <param name="Bytes">In the words of whoever burns it.</param>
/// <param name="Burning">How many cubes of each part burnt.</param>
internal sealed record FireKept(byte[] Bytes, int[] Burning);

/// <summary>The fire near the player, which burns cube by cube. The Engine's does it in the scene.</summary>
internal interface INearFire
{
    /// <summary>A house has come near, and these parts of it burn already, each so far as its number says, from 0 to 1.</summary>
    /// <param name="kept">What the fire was at when it was last near, if that still goes for all that burns. Meanwhile some of it may have burnt, and other parts caught.</param>
    void Comes(House house, IReadOnlyList<(int Part, double Much)> burning, FireKept? kept);

    /// <summary>Somebody put some of it out while the house was far: of what comes near now only so many cubes of a part burn on, and the others are wet.</summary>
    void Damps(House house, int part, int left);

    /// <summary>
    /// What the fire is at in a house, or null if nothing burns there. What it has done up to then has been told when this returns. A part that a torch is held to right now counts
    /// only if it would take.
    /// </summary>
    /// <param name="cubes">Gets how many cubes of each part burn.</param>
    FireKept? Keeps(House house, Span<int> cubes);

    /// <summary>A part is lit, or lit again.</summary>
    void Lights(House house, int part, double much);

    /// <summary>How many cubes of each part burn now. Asking changes nothing.</summary>
    void Burning(House house, Span<int> cubes);

    /// <summary>A bucket of water goes over whatever of a part burns nearest to somebody.</summary>
    void Pours(House house, int part, Vector3 from, float high, float wide);

    /// <summary>How many burning cubes of a part they would put out from there, as well as they can.</summary>
    int Hits(House house, int part, Vector3 from, float high, float wide);

    void Leaves(House house);

    /// <summary>It begins to rain, or stops. Rain falls on whatever lies open to the sky.</summary>
    void Rains(bool falls);
}

/// <summary>
/// How fast the houses burn, near the player and far away. Both fires go by these two, so whoever turns one turns it for both. They are two because a fire that burns down slower
/// doesn't go on slower: the next room catches from the heat, and that is there at once.
/// </summary>
/// <param name="Burns">How many times as long timber and thatch last in the fire. Two minutes for a beam are for playing.</param>
/// <param name="Catches">How many times as long it takes until the next thing catches. With both the same it is the same fire in slow motion.</param>
/// <param name="Water">How much comes of the water that people throw, as a share of the usual. With twice as much each throw wets twice as much of a wall.</param>
internal sealed record FirePace(double Burns = 1, double Catches = 1, double Water = 1);

/// <summary>
/// How a part burns while nobody is near. It is gone once the fire has gone all over it and has eaten it up. The first of these takes much longer in a cold house than in one that
/// blazes, and only the second goes by <see cref="FirePace.Burns"/>. All times are in seconds, and the fire that burns near you says how long they are: <c>FireCounts</c> in the
/// tests sets them by it.
/// </summary>
/// <param name="Walls">How long the timber of a room, a stair or a door lasts.</param>
/// <param name="Grows">How long the fire takes until it is all over that, in a house that blazes.</param>
/// <param name="GrowsAlone">The same in a house that doesn't.</param>
/// <param name="Roofs">How long half of the roof lasts.</param>
/// <param name="RoofGrows">How long the fire takes until it is all over it, in a house that blazes.</param>
/// <param name="RoofGrowsAlone">The same in a house that doesn't.</param>
/// <param name="Up">When what is over a room catches.</param>
/// <param name="Eaves">When the roof over a room catches.</param>
/// <param name="Beside">When what is beside it on the same floor catches.</param>
/// <param name="Down">How long it takes on the whole until what is under it catches. Only a house that blazes sets light to that.</param>
/// <param name="Over">How long it takes on the whole until the same part of the other house catches. Only a house that blazes is hot enough.</param>
/// <param name="Many">How many parts of a house have to be well alight for it to blaze.</param>
/// <param name="Well">How long a part has to have burnt to be well alight.</param>
/// <param name="Douses">How many burning cubes a throw of the usual width puts out at the most.</param>
/// <param name="Share">How much of what burns in a part it puts out, while that is less.</param>
/// <param name="Spreads">How fast a fire goes over a part: after so long nearly three times as much of it burns, as long as that is little.</param>
/// <param name="Regains">The same after somebody has put some of it out: what is wet is slower to burn again.</param>
/// <param name="Again">How long it takes on the whole until something that was put out catches again from what burns beside it.</param>
/// <param name="Smoulders">How long the last of it burns on the whole where no water gets to.</param>
/// <param name="Under">When the room under a roof catches from it, in a house that doesn't blaze.</param>
internal sealed record FarFire(double Walls = 122, double Grows = 18, double GrowsAlone = 756, double Roofs = 53, double RoofGrows = 5, double RoofGrowsAlone = 83, double Up = 28, double Eaves = 13, double Beside = 93, double Down = 350, double Over = 31, int Many = 4, double Well = 68, double Douses = 43, double Share = .57, double Spreads = 22, double Regains = 253, double Again = 20, double Smoulders = 1590, double Under = 105)
{
    /// <summary>How it differs in the rain.</summary>
    internal WetFire Wet { get; init; } = new();
    /// <summary>How often it is looked at how far a part has burnt, in seconds.</summary>
    internal const double Looks = 5;
    /// <summary>How far a part is that has just caught.</summary>
    internal const double Begins = .1;
    /// <summary>How far one is when a fire near you is about to turn the first of it black. Until then it is counted by how much of it burns.</summary>
    internal const double Blackens = .2;
    /// <summary>How far one is when it is hurt, and when one can see through.</summary>
    internal const double Hurts = .4, Holes = .8;
    /// <summary>How much of what would burn has to burn for a part to set light to what is beside it.</summary>
    internal const double Tamed = .5;
    /// <summary>How much of a part burns as it catches, and how much of a room on the ground floor ever does while the house is cool. Both were counted near you.</summary>
    internal const double Catches = .027, Cool = .08;
    /// <summary>How much burns at once when it is all over a part: of timber that lasts the usual time two fifths, and nearly all where it lasts ten times as long.</summary>
    internal static double AllOver(double burns) => .7 * burns / (.7 * burns + 1);
    /// <summary>How few burning cubes are as good as none, and how many a throw gets even of a small fire.</summary>
    internal const double Few = 2, Least = 4;
    /// <summary>How long both halves of a roof have to burn together until the roof next door catches, 2 m away. While the fire is on both floors below as well, it is the shorter time. Both were counted near you, over every fire that crossed.</summary>
    internal const double Across = 64, AcrossHot = 24;
    /// <summary>How long what was put out stays wet, if nothing burns right beside it. So long a soaked roof near you withstood the one that burned next door. In the cold it takes hours.</summary>
    internal const double Dries = 1270;
    /// <summary>How much longer or shorter than usual a time may be.</summary>
    internal const double Either = .15;
}

/// <summary>
/// What rain changes: how many times as long things take, unless it says otherwise. A roof lasts longer then and keeps the heat in, so the house blazes sooner and the fire gets
/// down more often. <c>FireCounts</c> sets these too.
/// </summary>
/// <param name="Lasts">How long a roof lasts.</param>
/// <param name="Under">When the room under a roof catches from it.</param>
/// <param name="Down">How long it takes on the whole until a house that blazes sets light to what is under a part.</param>
/// <param name="Over">How long it takes on the whole until the other house catches, and that only from the ground floor.</param>
/// <param name="Drowns">How long it takes on the whole until a roof is out under which nothing burns, in seconds.</param>
/// <param name="Many">How many parts have to be well alight for the house to blaze.</param>
/// <param name="Well">How long a part has to have burnt to be well alight.</param>
internal sealed record WetFire(double Lasts = 1.84, double Under = .6, double Down = .35, double Over = 5.6, double Drowns = 980, int Many = 3, double Well = 1.3)
{
    /// <summary>When it doesn't rain.</summary>
    internal static readonly WetFire Dry = new(1, 1, 1, 1, double.PositiveInfinity, int.MaxValue, 1);
}

/// <summary>
/// Two houses that burn, without any picture. What stands is in <see cref="House"/>, what goes on is in <see cref="Sites"/>, and whatever changes a cube comes through here. One
/// second of the clock is one second.
/// </summary>
internal sealed class HousesGame : ISiteRules, ITimeRules, INearSites
{
    internal const string Burnt = "burnt", Caught = "caught", Out = "out", Holed = "holed", Blown = "blown", Lost = "lost", Lit = "lit", TheBomb = "bomb", Torch = "torch", Water = "water", Burning = "burns", Taken = "taken", Brought = "brought", Hidden = "hidden", OutOfReach = "out of reach";
    internal const double Fuse = 3;
    /// <summary>How long a spark is on its way to the other house, in seconds.</summary>
    internal const double Flies = 3;

    /// <summary>How near the player has to be for a house to burn cube by cube, and how far off for it to go back on the list, in metres.</summary>
    internal const float Comes = 45, Goes = 55;
    private static readonly int Drawer = HouseMap.Index(HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z);

    private readonly INearFire? near;
    private readonly OngoingKind bomb, burns, reaches, spark, doused;
    // When water last landed on a part of a house that is near.
    private readonly double?[,] watered = new double?[HouseMap.Houses.Length, HouseMap.Parts.Length];
    private readonly House[] houses;
    // For each house and part since when it burns near the player.
    private readonly double?[,] since = new double?[HouseMap.Houses.Length, HouseMap.Parts.Length];
    // When somebody last called out that the roof of a house is too high for them.
    private readonly double[] called = [.. HouseMap.Houses.Select(_ => double.NegativeInfinity)];
    // What the fire was at in each house as it was last near.
    private readonly FireKept?[] kept;
    private readonly int[] burning = new int[HouseMap.Parts.Length];
    // The part that a bomb goes off at while it does.
    private SitePart? blown;

    /// <param name="near">The fire near the player, or null where there is none. Then the list decides everywhere.</param>
    /// <param name="far">How it burns while nobody is near.</param>
    /// <param name="helpers">Who comes with water when something burns. Left out, nobody.</param>
    /// <param name="pace">How fast it burns. The fire near the player has to be given the same.</param>
    /// <param name="seed">What the throws of the far fire go by, so that a hundred fires aren't one.</param>
    /// <param name="letter">Whether the letter is somebody's who asks you to take it to his sister (<see cref="LetterDay"/>), and doesn't only lie there.</param>
    internal HousesGame(INearFire? near = null, FarFire? far = null, ulong seed = 1, HousesSave? saved = null, IReadOnlyList<Helper>? helpers = null, FirePace? pace = null, bool letter = false)
    {
        (this.near, Far, Seed, Pace) = (near, far ?? new(), seed, pace ?? new());
        houses = [.. HouseMap.Houses.Select((_, i) => new House(i, saved?.Cubes[i]))];
        bomb = new(TheBomb, GoesOff) { MeetsWhatIsThere = true };
        burns = new(Burning, BurnsOn) { FinerNear = true };
        reaches = new("reaches over", ReachesOver) { MeetsWhatIsThere = true };
        // Whatever stands there when it lands is what it lights.
        spark = new("spark", (one, moment) =>
        {
            if (!IsWet(one.Part)) Light(one.Part, moment, FarFire.Begins);
        }) { MeetsWhatIsThere = true };
        doused = new("doused", Regrows) { FinerNear = true };
        Neighbours = new(this, helpers ?? []) { Help = saved?.NobodyHelps != true };
        Sites = new Sites(this, [bomb, burns, reaches, spark, doused, .. Neighbours.Kinds], this);
        kept = [.. houses.Select((_, i) => saved?.Fires?[i])];
        foreach (House house in houses) Sites.Add(HouseMap.PlanOf(house.Name));
        if (saved is not null) Sites.Restore(saved.Sites);
        Day = letter ? new LetterDay(this, saved?.Day) : null;
        ClockState now = saved?.Clock ?? new ClockState(0);
        TheLetter = new(saved?.Letter, now.Now, Day?.People);
        Clock = new(this, [new Due("sites", () => Sites.NextAt, Sites.SettleAt), .. Day?.Lines ?? []], now);
        Rains = saved?.Rains == true;
        if (saved is null) Day?.Begin();
    }

    internal FarFire Far { get; }
    internal FirePace Pace { get; }
    internal ulong Seed { get; }
    internal Sites Sites { get; }
    internal Clock Clock { get; }
    internal IReadOnlyList<House> Houses => houses;
    internal TheLetter TheLetter { get; }

    /// <summary>The people whose letter it is, where it has a story.</summary>
    internal LetterDay? Day { get; }
    internal LetterIs Letter => TheLetter.Is;
    internal double LetterSince => TheLetter.Since;

    /// <summary>In which house it lies, or lay last.</summary>
    internal int LetterIn => TheLetter.House;
    /// <summary>Whether it rains, on both houses and whether or not anybody is there.</summary>
    internal bool Rains
    {
        get;
        set
        {
            field = value;
            near?.Rains(value);
        }
    }

    internal Neighbours Neighbours { get; }
    internal Happenings Happenings { get; } = new(kept: 600);

    /// <summary>Told of every cube that is another now, before anybody can see the house again.</summary>
    internal Action<House, int, Of>? Shows { get; set; }

    /// <summary>Told of a part that has nothing left to rest on, while its cubes are still there, so that they can be seen to fall.</summary>
    internal Action<House, int>? Falls { get; set; }

    internal HousesSave Save(Vector3 feet, float yaw)
    {
        Notices();
        // As these are read the fire is written down, and what it has done by then is in the cubes.
        SitesState sites = Sites.Read();
        return new(Clock.Read(), sites, [.. houses.Select(house => house.Written())], TheLetter.Read(), feet, yaw, kept, !Neighbours.Help, Rains, Day?.Now);
    }

    internal Site SiteOf(int house) => Sites.All[house];
    internal static int PartOf(SitePart part) => Array.IndexOf(HouseMap.Parts, part.Plan);
    private House HouseOf(Site site) => houses[site == Sites.All[0] ? 0 : 1];

    internal bool Burns(SitePart part)
    {
        if (!part.Site.IsNear) return Sites.Find(part, burns) is not null;
        near!.Burning(HouseOf(part.Site), burning);
        return burning[PartOf(part)] > 0;
    }

    internal bool AnythingBurns => Sites.All.Any(site => site.Parts.Any(Burns));
    internal bool BombWaits => Sites.Ongoing.Any(one => one.Kind == bomb);

    // What the player does.

    /// <summary>A part is lit, by whatever it is that lights it.</summary>
    internal void Light(SitePart part) => Light(part, Clock.Now, FarFire.Begins);

    private void Light(SitePart part, double moment, double much)
    {
        // What is on fire already can't catch again.
        if (part.Left == Left.Gone || Burns(part)) return;
        if (part.Site.IsNear) near!.Lights(HouseOf(part.Site), PartOf(part), much);
        else
        {
            Tell(Caught, part, moment);
            // It burns wherever it was dry.
            if (Sites.Find(part, doused) is Ongoing wet) Sites.End(wet);
            Sites.Begin(burns, part, moment, moment + FarFire.Looks, much);
        }
    }

    /// <summary>A bomb lies by a part and goes off three seconds later, wherever the player is by then.</summary>
    internal void Bomb(SitePart part)
    {
        Tell(Lit, part, Clock.Now);
        Sites.Begin(bomb, part, Clock.Now, Clock.Now + Fuse);
    }

    /// <summary>Water on a part that burns while nobody is near it. Near the player it is thrown at the fire itself.</summary>
    internal void Quench(SitePart part)
    {
        if (Sites.Find(part, burns) is not Ongoing one) return;
        Tell(Out, part, Clock.Now);
        Sites.End(one);
    }

    /// <param name="feet">Where you stand, or null beside its drawer.</param>
    internal bool TakeLetter(Vector3? feet = null)
    {
        if (!TheLetter.Take(Clock.Now, feet)) return false;
        Tell(Taken, SiteOf(LetterIn).Part(HouseMap.UpperBack), Clock.Now);
        return true;
    }

    // What the neighbours do.

    /// <summary>One of them takes the letter from its drawer, if it is still there.</summary>
    internal bool HandOver(int who, double moment)
    {
        if (!TheLetter.Bring(moment)) return false;
        Tell(Brought, SiteOf(LetterIn).Part(HouseMap.UpperBack), moment, Neighbours.Helpers[who].Name);
        return true;
    }

    /// <summary>They put it into the drawer of the other house, unless you have it by now.</summary>
    internal void Hide(SitePart part, double moment)
    {
        if (part.Left != Left.Gone && TheLetter.Hide(HouseOf(part.Site).Number, moment)) Tell(Hidden, part, moment);
    }

    /// <summary>Water on a part that burns. Near the player it goes over the fire itself. Far away it sets the fire back, and more so if little burns yet.</summary>
    internal void Pour(Ongoing one, Helper helper, Vector3 from, double moment)
    {
        SitePart part = one.Part;
        // A fire that lasts an hour far away would else be told of in hundreds of buckets.
        if (part.Site.IsNear)
        {
            Tell(Water, part, moment, helper.Name);
            near!.Pours(HouseOf(part.Site), PartOf(part), from, helper.High, Wide(helper));
            Wets(part);
            return;
        }
        if (Sites.Find(part, burns) is not Ongoing fire) return;
        double burning = Alight(part, fire, moment), left = burning - Puts(part, fire, helper, moment) * (.5 + Throw(one, 3));
        if (Sites.Find(part, doused) is Ongoing before) Sites.End(before);
        // What burns higher than their water gets burns on.
        bool isOut = left * Cubes(part) < FarFire.Few && Shielded(part, fire, helper, moment) == 0;
        Sites.Begin(doused, part, moment, moment + FarFire.Looks, isOut ? 0 : Math.Max(left, Shielded(part, fire, helper, moment) * burning));
        if (!isOut) return;
        Sites.End(fire);
        Tell(Out, part, moment);
    }

    /// <summary>How far about it a throw of somebody's wets. Twice the water on a wall goes less than twice as far each way.</summary>
    private float Wide(Helper helper) => helper.Wide * (float)Math.Sqrt(Pace.Water);

    private int Cubes(SitePart part) => HouseOf(part.Site).Built(PartOf(part));

    /// <summary>How much of a part would burn by now if nobody had put any of it out, far away.</summary>
    private double Undisturbed(SitePart part, double since, double moment) => Grown(FarFire.Catches, (moment - since) / Far.Spreads, AtMost(part, moment));
    private double Undisturbed(SitePart part, Ongoing fire, double moment) => Undisturbed(part, fire.Since, moment);

    /// <summary>Water has landed on a part near you. If it is left like that, the list has to know.</summary>
    internal void Wets(SitePart part) => watered[HouseOf(part.Site).Number, PartOf(part)] = Clock.Now;

    /// <summary>Whether a part was put out and hasn't dried yet, far away.</summary>
    private bool IsWet(SitePart part) => Sites.Find(part, doused) is not null && Sites.Find(part, burns) is null;

    private double AtMost(SitePart part, double moment) => FarFire.AllOver(Pace.Burns) * (HouseMap.FloorOf(PartOf(part)) == 0 && !Blazes(part.Site, moment) ? FarFire.Cool : 1);

    /// <summary>A fire that has taken so much of a part goes over it, fast at first and then ever slower, as far as it gets.</summary>
    private static double Grown(double from, double times, double most) => from >= most ? most : most / (1 + (most / from - 1) * Math.Exp(-times));

    /// <summary>How much of a part burns, far away.</summary>
    private double Alight(SitePart part, Ongoing fire, double moment) => Sites.Find(part, doused)?.Much ?? Undisturbed(part, fire, moment);

    /// <summary>How much of a part burns far away, from nothing to 1.</summary>
    internal double Alight(SitePart part) => Sites.Find(part, burns) is Ongoing fire ? Alight(part, fire, Clock.Now) : 0;

    /// <summary>How far a part burns as it would if nobody had thrown any water, from nothing to 1.</summary>
    private double Vigour(SitePart part, Ongoing fire, double moment) => Sites.Find(part, doused) is Ongoing less ? Math.Min(1, less.Much / Undisturbed(part, fire, moment)) : 1;

    /// <summary>Whether somebody's water keeps a fire down, so that it doesn't heat the house. That goes by what would burn in a hot one.</summary>
    private bool IsKeptDown(SitePart part, double moment) => Sites.Find(part, burns) is Ongoing fire && Sites.Find(part, doused) is Ongoing less && less.Much < FarFire.Tamed * Grown(FarFire.Catches, (moment - fire.Since) / Far.Spreads, FarFire.AllOver(Pace.Burns));

    /// <summary>How much of a fire is higher than somebody's water gets. That is nothing before the fire has gone up the walls.</summary>
    private double Shielded(SitePart part, Ongoing fire, Helper helper, double moment)
    {
        double under = HouseMap.Under(PartOf(part), helper.High);
        return under > 0 && !IsUnderFire(part) && Undisturbed(part, fire, moment) < AtMost(part, moment) / 2 ? 0 : 1 - under;
    }

    /// <summary>How much of a part one throw puts out as a rule, far away.</summary>
    private double Puts(SitePart part, Ongoing fire, Helper helper, double moment)
    {
        double within = Alight(part, fire, moment) * (1 - Shielded(part, fire, helper, moment)), much = Pace.Water * Math.Pow(helper.Wide / NearFire.Splash, 2);
        return Math.Min(within, Math.Min(Far.Douses, Math.Max(within * Cubes(part) * Far.Share, FarFire.Least)) * much / Cubes(part));
    }

    /// <summary>What still burns goes over the part again, and what is out catches again from what burns beside it, sooner or later.</summary>
    private void Regrows(Ongoing one, double moment)
    {
        SitePart part = one.Part;
        if (Sites.Find(part, burns) is Ongoing fire)
        {
            double now = Grown(one.Much, FarFire.Looks / Far.Regains, AtMost(part, moment));
            if (now < Undisturbed(part, fire, moment) * .95) one.GoesOn(moment + FarFire.Looks, now);
            return;
        }
        bool beside = false;
        foreach (SitePart other in part.Site.Parts) beside |= other.SpreadsTo.Contains(part) && Sites.Find(other, burns) is Ongoing its && Vigour(other, its, moment) >= FarFire.Tamed;
        if (beside && Within(one, Far.Again, 5)) Light(part, moment, part.Left switch { Left.Through => FarFire.Holes, Left.Damaged => FarFire.Hurts, _ => FarFire.Begins });
        else if (moment - one.Since < FarFire.Dries) one.GoesOn(moment + FarFire.Looks, 0);
    }

    /// <summary>The roof burns, and one of them sees that no bucket gets up there. They call it out near you, and once in ten minutes for each house.</summary>
    internal void TooHigh(SitePart roof, string who, double moment)
    {
        ref double last = ref called[HouseOf(roof.Site).Number];
        if (!roof.Site.IsNear || moment < last + 600) return;
        last = moment;
        Tell(OutOfReach, roof, moment, who);
    }

    /// <summary>How much of a fire water thrown from there would reach. Far away that goes by how much of the part burns.</summary>
    internal int Hits(SitePart part, Helper helper, Vector3 from, double moment)
    {
        if (part.Site.IsNear) return near!.Hits(HouseOf(part.Site), PartOf(part), from, helper.High, Wide(helper));
        return Sites.Find(part, burns) is Ongoing fire ? (int)Math.Ceiling(Puts(part, fire, helper, moment) * Cubes(part)) : 0;
    }

    private bool IsUnderFire(SitePart part)
    {
        int over = HouseMap.FloorOf(PartOf(part)) + 1;
        foreach (SitePart other in part.SpreadsTo) if (over == 2 && HouseMap.FloorOf(PartOf(other)) == over && Burns(other)) return true;
        return false;
    }

    /// <summary>How much of a part has burnt, by what is black or missing of it, far away as near.</summary>
    internal double Spent(SitePart part) => HouseOf(part.Site).Spent(PartOf(part));

    // Time.

    /// <summary>One step of play. What the fire near the player has done to the cubes since the last one has been told by now.</summary>
    internal void Step(double seconds, Vector3 feet)
    {
        Notices();
        Meets(feet);
        Notices();
        Clock.Step(seconds);
        Day?.Step(feet);
    }

    /// <summary>
    /// What burns near the player since the last look, and what is out. It has to be done before a house goes far or into a save: what was lit a moment ago, by a bomb perhaps,
    /// would otherwise go over as something that everybody knows of, and nobody would come with water.
    /// </summary>
    private void Notices()
    {
        for (int each = 0; each < Sites.All.Count; each++)
        {
            Site site = Sites.All[each];
            if (!site.IsNear) continue;
            House house = HouseOf(site);
            Sees(site);
            near!.Burning(house, burning);
            for (int i = 0; i < burning.Length; i++)
            {
                // The fire near you goes from house to house by itself, if both are near. To one that isn't, sparks go by the list.
                if (burning[i] > 0 && !OtherOf(site).IsNear && Sites.Find(site.Parts[i], reaches) is null) Sites.Begin(reaches, site.Parts[i], Clock.Now, Clock.Now + FarFire.Looks);
                if (burning[i] > 0 == since[house.Number, i] is not null) continue;
                since[house.Number, i] = burning[i] > 0 ? Clock.Now : null;
                if (site.Parts[i].Left != Left.Gone) Tell(burning[i] > 0 ? Caught : Out, site.Parts[i], Clock.Now);
            }
        }
    }

    /// <summary>So much time passes at once. Meanwhile nobody looks at a house, and the list has them all.</summary>
    internal void Pass(double seconds, double piece = double.PositiveInfinity)
    {
        Notices();
        foreach (Site site in Sites.All) Sites.Leave(site);
        Clock.Begin("waits", seconds);
        while (Clock.Pass(piece) != Passing.Over) { }
    }

    private void Meets(Vector3 feet)
    {
        if (near is null) return;
        for (int i = 0; i < houses.Length; i++)
        {
            Vector3 middle = HouseMap.Middle(i, HouseMap.Wide / 2, 0, HouseMap.Deep / 2);
            float away = Vector2.Distance(new(feet.X, feet.Z), new(middle.X, middle.Z));
            if (away < Comes) Sites.Come(SiteOf(i));
            else if (away > Goes) Sites.Leave(SiteOf(i));
        }
    }

    /// <summary>What the cubes say of a part that the list doesn't know yet is seen now.</summary>
    private void Sees(Site site)
    {
        House house = HouseOf(site);
        for (int i = 0; i < site.Parts.Count; i++)
        {
            Left left = house.StateOf(i);
            if (left > site.Parts[i].Left) Sites.Saw(site.Parts[i], left, Clock.Now);
        }
    }

    // What goes on.

    private void GoesOff(Ongoing one, double moment)
    {
        Tell(Blown, one.Part, moment);
        Day?.Blast(HouseOf(one.Part.Site).Number, one.Part, moment);
        blown = one.Part;
        if (one.Part.Left != Left.Gone) Sites.Set(one.Part, one.Part.Left == Left.Through ? Left.Gone : Left.Through, moment);
        blown = null;
        // What is left of it burns, or what is beside it when nothing is.
        SitePart? burnsNow = one.Part.Left != Left.Gone ? one.Part : one.Part.SpreadsTo.FirstOrDefault(other => other.Left != Left.Gone);
        if (burnsNow is not null) Light(burnsNow, moment, .3);
    }

    private WetFire Wet => Rains ? Far.Wet : WetFire.Dry;
    private static bool IsRoof(SitePart part) => HouseMap.FloorOf(PartOf(part)) == 2;

    /// <summary>Whether the room under a roof burns.</summary>
    private bool BurnsUnder(SitePart roof)
    {
        for (int i = 0; i < roof.SpreadsTo.Count; i++) if (!IsRoof(roof.SpreadsTo[i]) && Burns(roof.SpreadsTo[i])) return true;
        return false;
    }

    private void BurnsOn(Ongoing one, double moment)
    {
        SitePart part = one.Part;
        if (Rains && IsRoof(part) && !BurnsUnder(part) && Within(one, Wet.Drowns, 2))
        {
            Tell(Out, part, moment);
            return;
        }
        double vigour = Vigour(part, one, moment);
        bool spreads = vigour >= FarFire.Tamed;
        // The last of it is where no water gets to, and burns itself out there.
        if (!spreads && Within(one, Far.Smoulders / Pace.Catches, 4))
        {
            Tell(Out, part, moment);
            return;
        }
        bool blazes = Blazes(part.Site, moment);
        double much = one.Much + (1 - FarFire.Begins) * FarFire.Looks / Lasts(part, blazes) * vigour;
        if (much >= 1)
        {
            Sites.Set(part, Left.Gone, moment);
            return;
        }
        Left left = much >= FarFire.Holes ? Left.Through : much >= FarFire.Hurts ? Left.Damaged : Left.Whole;
        if (left > part.Left) Sites.Set(part, left, moment);
        for (int i = 0; spreads && i < part.SpreadsTo.Count; i++)
        {
            SitePart other = part.SpreadsTo[i];
            // What was put out is wet, and catches again in its own time.
            if (other.Left == Left.Gone || IsWet(other)) continue;
            int floor = HouseMap.FloorOf(PartOf(other)), up = floor - HouseMap.FloorOf(PartOf(part));
            bool catches = up < 0 ? blazes && Within(one, Far.Down * Wet.Down, 10 + (ulong)i) || IsRoof(part) && IsDue(one, moment, Far.Under * Wet.Under, (ulong)i) : IsDue(one, moment, up == 0 ? Far.Beside : floor == 2 ? Far.Eaves : Far.Up, (ulong)i);
            if (catches) Light(other, moment, FarFire.Begins);
        }
        // The other house is so near that each part of it catches from the same one here.
        if (blazes && spreads) MayReachOver(one, moment);
        if (spreads && RoofReachesOver(part, moment)) Light(OtherOf(part.Site).Part(part.Name), moment, FarFire.Begins);
        one.GoesOn(moment + FarFire.Looks, much);
    }

    /// <summary>Whether it is so long since the part caught. If what caught then has been put out, it comes again after as long.</summary>
    private bool IsDue(Ongoing one, double moment, double after, ulong which)
    {
        after *= Pace.Catches * Around(one.Part, 1 + which);
        // Never less than nothing: at the first look the difference may come out as a hair below it.
        return Math.Floor((moment - one.Since) / after) > Math.Floor(Math.Max(0, moment - FarFire.Looks - one.Since) / after);
    }

    /// <summary>Whether something that takes so long on the whole comes just now.</summary>
    private bool Within(Ongoing one, double seconds, ulong which) => Throw(one, which) < FarFire.Looks / (seconds * Pace.Catches);

    /// <summary>A part burns near you, and the other house is far. As long as that is so, it may send a spark over as often as if both were far.</summary>
    private void ReachesOver(Ongoing one, double moment)
    {
        if (!one.Part.Site.IsNear || OtherOf(one.Part.Site).IsNear || one.Part.Left == Left.Gone || !Burns(one.Part)) return;
        if (Blazes(one.Part.Site, moment)) MayReachOver(one, moment);
        if (RoofReachesOver(one.Part, moment)) Light(OtherOf(one.Part.Site).Part(one.Part.Name), moment, FarFire.Begins);
        one.GoesOn(moment + FarFire.Looks, 0);
    }

    private void MayReachOver(Ongoing one, double moment)
    {
        // In the rain the other house never caught before the ground floor of this one burned.
        if (Rains && HouseMap.FloorOf(PartOf(one.Part)) > 0) return;
        SitePart there = OtherOf(one.Part.Site).Part(one.Part.Name);
        if (there.Left != Left.Gone && Within(one, Far.Over * Wet.Over, 1)) Sites.Begin(spark, there, moment, moment + Flies);
    }

    /// <summary>Whether a roof has burned for so long that the one next door catches from it, however little burns in the rooms. Half a roof isn't hot enough, nor is one that somebody's water keeps down, and rain keeps the other wet.</summary>
    private bool RoofReachesOver(SitePart part, double moment)
    {
        if (Rains || !IsRoof(part)) return false;
        double together = 0;
        bool above = false, below = false;
        foreach (SitePart other in part.Site.Parts)
        {
            if (SinceOf(other) is not double at)
            {
                if (IsRoof(other)) return false;
                continue;
            }
            int floor = HouseMap.FloorOf(PartOf(other));
            (above, below) = (above || floor == 1, below || floor == 0);
            if (floor < 2) continue;
            if (!part.Site.IsNear && Vigour(other, Sites.Find(other, burns)!, moment) < FarFire.Tamed) return false;
            together = Math.Max(together, at);
        }
        SitePart there = OtherOf(part.Site).Part(part.Name);
        // What was put out is wet, and catches again in its own time.
        return moment - together >= (above && below ? FarFire.AcrossHot : FarFire.Across) * Pace.Catches && !IsWet(there);
    }

    /// <summary>Since when a part burns, or null.</summary>
    private double? SinceOf(SitePart part) => part.Site.IsNear ? since[HouseOf(part.Site).Number, PartOf(part)] : Sites.Find(part, burns)?.Since;

    /// <summary>Whether so many parts of a house are well alight that it is hot all over.</summary>
    private bool Blazes(Site site, double moment)
    {
        int many = 0;
        for (int i = 0; i < site.Parts.Count; i++)
            if (SinceOf(site.Parts[i]) is double at && moment - at >= Far.Well * Wet.Well * Pace.Catches && (site.IsNear || !IsKeptDown(site.Parts[i], moment))) many++;
        return many >= Math.Min(Far.Many, Wet.Many);
    }

    private Site OtherOf(Site site) => Sites.All[1 - HouseOf(site).Number];

    /// <summary>How long a part burns until it is gone, if the house stays as it is.</summary>
    private double Lasts(SitePart part, bool blazes)
    {
        bool roof = IsRoof(part);
        double grows = roof ? (blazes ? Far.RoofGrows : Far.RoofGrowsAlone) : blazes ? Far.Grows : Far.GrowsAlone;
        return ((roof ? Far.Roofs : Far.Walls) * Pace.Burns + grows * Pace.Catches) * (roof ? Wet.Lasts : 1) * Around(part, 0);
    }

    /// <summary>A little more or less than 1, and always the same for one part as it stands now.</summary>
    private double Around(SitePart part, ulong which) => 1 - FarFire.Either + 2 * FarFire.Either * Dice.Of(Seed, (ulong)HouseOf(part.Site).Number, (ulong)PartOf(part), (ulong)part.Make, which, 0);

    private double Throw(Ongoing one, ulong which) => Dice.Of(Seed, (ulong)HouseOf(one.Part.Site).Number, (ulong)PartOf(one.Part), (ulong)one.Number, (ulong)one.Times, which);

    // What the cubes do.

    /// <summary>A cube has burnt or charred near the player, or fell with what was over it.</summary>
    internal void Became(House house, int cube, Of now, bool fell = false)
    {
        if (house.Is(cube, now)) Changed(house, cube, now, Clock.Now, fell && !SiteOf(house.Number).Parts.Any(Burns) ? LetterIs.Broken : LetterIs.Burnt);
    }

    private void Changed(House house, int cube, Of now, double moment, LetterIs how)
    {
        Shows?.Invoke(house, cube, now);
        if (cube != Drawer || now != Of.Nothing) return;
        SitePart room = SiteOf(house.Number).Part(HouseMap.UpperBack);
        if (TheLetter.Loses(house.Number, new(how == LetterIs.Burnt ? RustyWorlds.Containers.Became.Burnt : RustyWorlds.Containers.Became.BrokenToPieces, Because: how == LetterIs.Burnt ? $"a fire in the {house.Name} house" : $"a bomb at the {house.Name} house"), moment)) Tell(Lost, room, moment);
    }

    // What the sites ask.

    public bool Is(SitePart part, string asked) => asked == HouseMap.Open ? part.Left >= Left.Through : part.Left < Left.Through;

    public void Changed(SitePart part, Left was, double moment)
    {
        House house = HouseOf(part.Site);
        int its = PartOf(part);
        if (part.Left == Left.Gone && !part.IsHeld) Falls?.Invoke(house, its);
        // What falls into a fire burns. Only what a blast took is broken, with all that rested on it.
        LetterIs how = blown is not null ? LetterIs.Broken : LetterIs.Burnt;
        if (part.Left > was) house.Cut(its, part.Left, (cube, now) => Changed(house, cube, now, moment, how));
        else house.Mend(its, (cube, now) => Changed(house, cube, now, moment, how));
        if (part.Left >= Left.Through) Tell(part.Left == Left.Gone ? Burnt : Holed, part, moment);
    }

    public void Answers(SitePart part, string asked, bool now, double moment) { }

    // What is near.

    public void Takes(Site site, IReadOnlyList<Ongoing> ongoing)
    {
        House house = HouseOf(site);
        // What somebody has thrown water at burns in fewer places.
        Ongoing[] less = [.. ongoing.Where(one => one.Kind == doused)];
        ongoing = [.. ongoing.Where(one => one.Kind == burns)];
        foreach (Ongoing one in ongoing) since[house.Number, PartOf(one.Part)] = one.Since;
        // Where something has gone out since, what was kept would set it alight again.
        FireKept? was = kept[house.Number];
        for (int i = 0; was is not null && i < was.Burning.Length; i++)
            if (was.Burning[i] > 0 && site.Parts[i].Left != Left.Gone && !ongoing.Any(one => PartOf(one.Part) == i)) was = null;
        kept[house.Number] = null;
        near!.Comes(house, [.. ongoing.Select(one => (PartOf(one.Part), Array.Find(less, other => other.Part == one.Part) is Ongoing few ? Math.Min(one.Much, few.Much / House.AtOnce * FarFire.Blackens) : one.Much))], was);
        foreach (Ongoing few in less)
        {
            int part = PartOf(few.Part);
            watered[house.Number, part] = few.Since;
            if (few.Much > 0) near.Damps(house, part, (int)Math.Ceiling(few.Much * house.Built(part)));
        }
    }

    public IReadOnlyList<NearState> Reads(Site site)
    {
        House house = HouseOf(site);
        kept[house.Number] = near!.Keeps(house, burning);
        Sees(site);
        List<NearState> states = [];
        for (int i = 0; i < burning.Length; i++)
        {
            if (site.Parts[i].Left == Left.Gone) continue;
            if (burning[i] == 0)
            {
                if (watered[house.Number, i] is double at && Clock.Now - at < FarFire.Dries) states.Add(new(site.Parts[i].Name, doused.Name, at, Clock.Now + FarFire.Looks, 0));
                continue;
            }
            // How far it is, by what is black or missing. Before anything is, by how much of it burns.
            double much = Math.Max(house.Spent(i), house.Alight(i, burning[i]));
            double from = since[house.Number, i] ?? Clock.Now, share = burning[i] / (double)house.Built(i);
            states.Add(new(site.Parts[i].Name, burns.Name, from, Clock.Now + FarFire.Looks, much));
            // Where somebody has put some of it out, less burns than would have by now.
            if (watered[house.Number, i] is double last && share < Undisturbed(site.Parts[i], from, Clock.Now) * .95) states.Add(new(site.Parts[i].Name, doused.Name, last, Clock.Now + FarFire.Looks, share));
        }
        return states;
    }

    public void Leaves(Site site)
    {
        House house = HouseOf(site);
        for (int i = 0; i < HouseMap.Parts.Length; i++)
        {
            // A torch was still held to it, and by now it is known whether it took, there or beside it.
            if (site.Parts[i].Left != Left.Gone && Burns(site.Parts[i]) is var burns && burns != since[house.Number, i] is not null) Tell(burns ? Caught : Out, site.Parts[i], Clock.Now);
            since[house.Number, i] = watered[house.Number, i] = null;
        }
        near!.Leaves(house);
    }

    internal void Tell(string what, SitePart part, double moment, string? by = null)
    {
        // Where people live at both ends of the road, nobody there is told what goes on at the houses.
        if (Day?.IsNear(HouseOf(part.Site).Number) != false) Happenings.Add(new(0, moment, what) { With = part.ToString(), By = by });
        if (what == Caught) Neighbours.Hear(part, moment);
    }
}
