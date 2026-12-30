using System.Numerics;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Houses;

/// <summary>Where the letter is: in a drawer, with the player, with a neighbour who brings it away, or nowhere any more.</summary>
internal enum LetterIs { InItsDrawer, WithYou, Burnt, Broken, WithANeighbour }

/// <summary>What a save has of the houses.</summary>
/// <param name="Cubes">Each house, cube by cube.</param>
/// <param name="LetterIn">In which house the letter lies, or lay last.</param>
/// <param name="NobodyHelps">Whether the neighbours were told to keep out of it.</param>
/// <param name="Fires">What the fire was at in each house as the player last was near it, or null where none was.</param>
internal sealed record HousesSave(ClockState Clock, SitesState Sites, string[] Cubes, LetterIs Letter, double LetterSince, Vector3 Feet, float Yaw, FireKept?[]? Fires = null, int LetterIn = 0, bool NobodyHelps = false);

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

    /// <summary>What the fire is at in a house, or null if nothing burns there. What it has done up to then has been told when this returns.</summary>
    FireKept? Keeps(House house);

    /// <summary>A part is lit, or lit again.</summary>
    void Lights(House house, int part, double much);

    /// <summary>How many cubes of each part burn now. Asking changes nothing.</summary>
    void Burning(House house, Span<int> cubes);

    /// <summary>A bucket of water goes over whatever of a part burns nearest to somebody.</summary>
    void Pours(House house, int part, Vector3 from);

    void Leaves(House house);
}

/// <summary>
/// How a part burns while nobody is near, in five pieces. After each it may light a part beside it, and after the last it is gone. The fire that burns near you says how long that
/// takes and how likely it is: it is up a wall in no time, needs minutes to get to the next room, and hardly ever comes down a floor.
/// </summary>
/// <param name="Walls">How long the walls of a room stand, in seconds.</param>
/// <param name="Roofs">How long half of the roof does.</param>
/// <param name="Small">How long a stair or a door does.</param>
/// <param name="First">How much of that is the first piece, in which only a little of it burns.</param>
/// <param name="Up">How likely it is after a piece that what is over the part catches.</param>
/// <param name="Beside">How likely it is, from the second piece on, that what is beside it on the same floor catches.</param>
/// <param name="Down">How likely it is after a piece that what is under it catches.</param>
/// <param name="Over">How likely it is, from the second piece on, that the same part of the other house catches, if the house blazes.</param>
/// <param name="Many">How many parts of a house have to burn at once for it to blaze. Only then is it hot enough for the other house.</param>
/// <param name="Alone">How many times as long a piece takes in a house that doesn't blaze.</param>
/// <param name="Douses">How likely it is that a bucket puts a part out before its first piece has burnt.</param>
/// <param name="DousesLater">How likely it is after that.</param>
/// <param name="GoesOut">How likely it is after a piece that it goes out by itself.</param>
internal sealed record FarFire(double Walls = 100, double Roofs = 32, double Small = 200, double First = .02, double Up = .65, double Beside = .98, double Down = 0, double Over = .46, int Many = 6, double Alone = 4.5, double Douses = .48, double DousesLater = .17, double GoesOut = 0)
{
    internal const int Pieces = 5;
    /// <summary>How much longer or shorter than usual a piece may take.</summary>
    internal const double Either = .15;
}

/// <summary>
/// Two houses that burn, without any picture. What stands is in <see cref="House"/>, what goes on is in <see cref="Sites"/>, and whatever changes a cube comes through here. One
/// second of the clock is one second.
/// </summary>
internal sealed class HousesGame : ISiteRules, ITimeRules, INearSites
{
    internal const string Burnt = "burnt", Caught = "caught", Out = "out", Holed = "holed", Blown = "blown", Lost = "lost", Lit = "lit", TheBomb = "bomb", Torch = "torch", Water = "water", Burning = "burns", Taken = "taken", Brought = "brought", Hidden = "hidden";
    internal const double Fuse = 3;
    /// <summary>How long a spark is on its way to the other house, in seconds.</summary>
    internal const double Flies = 3;

    /// <summary>How near the player has to be for a house to burn cube by cube, and how far off for it to go back on the list, in metres.</summary>
    internal const float Comes = 45, Goes = 55;
    private static readonly int Drawer = HouseMap.Index(HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z);

    private readonly INearFire? near;
    private readonly OngoingKind bomb, burns, reaches, spark;
    private readonly House[] houses;
    // For each house and part since when it burns near the player.
    private readonly double?[,] since = new double?[HouseMap.Houses.Length, HouseMap.Parts.Length];
    // What the fire was at in each house as it was last near.
    private readonly FireKept?[] kept;
    private readonly int[] burning = new int[HouseMap.Parts.Length];
    // The part that a bomb goes off at while it does.
    private SitePart? blown;

    /// <param name="near">The fire near the player, or null where there is none. Then the list decides everywhere.</param>
    /// <param name="far">How it burns while nobody is near.</param>
    /// <param name="neighbours">How many people come with buckets when something burns.</param>
    /// <param name="seed">What the throws of the far fire go by, so that a hundred fires aren't one.</param>
    internal HousesGame(INearFire? near = null, FarFire? far = null, ulong seed = 1, HousesSave? saved = null, int neighbours = 0)
    {
        (this.near, Far, Seed) = (near, far ?? new(), seed);
        houses = [.. HouseMap.Houses.Select((_, i) => new House(i, saved?.Cubes[i]))];
        bomb = new(TheBomb, GoesOff) { MeetsWhatIsThere = true };
        burns = new(Burning, BurnsOn) { FinerNear = true };
        reaches = new("reaches over", ReachesOver) { MeetsWhatIsThere = true };
        // Whatever stands there when it lands is what it lights.
        spark = new("spark", (one, moment) => Light(one.Part, moment, .1)) { MeetsWhatIsThere = true };
        Neighbours = new(this, neighbours) { Help = saved?.NobodyHelps != true };
        Sites = new Sites(this, [bomb, burns, reaches, spark, .. Neighbours.Kinds], this);
        kept = [.. houses.Select((_, i) => saved?.Fires?[i])];
        foreach (House house in houses) Sites.Add(HouseMap.PlanOf(house.Name));
        if (saved is not null)
        {
            Sites.Restore(saved.Sites);
            (Letter, LetterSince, LetterIn) = (saved.Letter, saved.LetterSince, saved.LetterIn);
        }
        Clock = new(this, [new Due("sites", () => Sites.NextAt, Sites.SettleAt)], saved?.Clock ?? new ClockState(0));
    }

    internal FarFire Far { get; }
    internal ulong Seed { get; }
    internal Sites Sites { get; }
    internal Clock Clock { get; }
    internal IReadOnlyList<House> Houses => houses;
    internal LetterIs Letter { get; private set; }
    internal double LetterSince { get; private set; }

    /// <summary>In which house it lies, or lay last.</summary>
    internal int LetterIn { get; private set; }
    internal Neighbours Neighbours { get; }
    internal Happenings Happenings { get; } = new(kept: 600);

    /// <summary>Told of every cube that is another now, before anybody can see the house again.</summary>
    internal Action<House, int, Of>? Shows { get; set; }

    /// <summary>Told of a part that has nothing left to rest on, while its cubes are still there, so that they can be seen to fall.</summary>
    internal Action<House, int>? Falls { get; set; }

    internal HousesSave Save(Vector3 feet, float yaw)
    {
        // As these are read the fire is written down, and what it has done by then is in the cubes.
        SitesState sites = Sites.Read();
        return new(Clock.Read(), sites, [.. houses.Select(house => house.Written())], Letter, LetterSince, feet, yaw, kept, LetterIn, !Neighbours.Help);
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
    internal void Light(SitePart part) => Light(part, Clock.Now, .1);

    private void Light(SitePart part, double moment, double much)
    {
        // What is on fire already can't catch again.
        if (part.Left == Left.Gone || Burns(part)) return;
        if (part.Site.IsNear) near!.Lights(HouseOf(part.Site), PartOf(part), much);
        else
        {
            Tell(Caught, part, moment);
            Sites.Begin(burns, part, moment, moment + Lasts(part, 0), much);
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

    internal bool TakeLetter()
    {
        if (Letter is not (LetterIs.InItsDrawer or LetterIs.WithANeighbour)) return false;
        (Letter, LetterSince) = (LetterIs.WithYou, Clock.Now);
        Tell(Taken, SiteOf(LetterIn).Part(HouseMap.UpperBack), Clock.Now);
        return true;
    }

    // What the neighbours do.

    /// <summary>One of them takes the letter from its drawer, if it is still there.</summary>
    internal bool HandOver(int who, double moment)
    {
        if (Letter != LetterIs.InItsDrawer) return false;
        (Letter, LetterSince) = (LetterIs.WithANeighbour, moment);
        Tell(Brought, SiteOf(LetterIn).Part(HouseMap.UpperBack), moment, Neighbours.Names[who]);
        return true;
    }

    /// <summary>They put it into the drawer of the other house, unless you have it by now.</summary>
    internal void Hide(SitePart part, double moment)
    {
        if (Letter != LetterIs.WithANeighbour || part.Left == Left.Gone) return;
        (Letter, LetterSince, LetterIn) = (LetterIs.InItsDrawer, moment, HouseOf(part.Site).Number);
        Tell(Hidden, part, moment);
    }

    internal void Pour(Ongoing one, string who, double moment)
    {
        SitePart part = one.Part;
        // A fire that lasts an hour far away would else be told of in hundreds of buckets.
        if (part.Site.IsNear) Tell(Water, part, moment, who);
        if (part.Site.IsNear) near!.Pours(HouseOf(part.Site), PartOf(part), HouseMap.Middle(HouseOf(part.Site).Number, HouseMap.Wide / 2, 5, part.Name is HouseMap.Back or HouseMap.UpperBack ? -12 : HouseMap.Deep + 11));
        else if (Sites.Find(part, burns) is Ongoing fire && Throw(one, 3) < (fire.Times == 0 ? Far.Douses : Far.DousesLater))
        {
            Sites.End(fire);
            Tell(Out, part, moment);
        }
    }

    /// <summary>How much of a part has burnt, near and far.</summary>
    internal double Spent(SitePart part) => part.Site.IsNear ? HouseOf(part.Site).Spent(PartOf(part)) : Sites.Find(part, burns)?.Times / (double)FarFire.Pieces ?? 0;

    // Time.

    /// <summary>One step of play. What the fire near the player has done to the cubes since the last one has been told by now.</summary>
    internal void Step(double seconds, Vector3 feet)
    {
        Meets(feet);
        foreach (Site site in Sites.All)
        {
            if (!site.IsNear) continue;
            House house = HouseOf(site);
            Sees(site);
            near!.Burning(house, burning);
            for (int i = 0; i < burning.Length; i++)
            {
                // The fire near you goes from house to house by itself, if both are near. To one that isn't, sparks go by the list.
                if (burning[i] > 0 && !OtherOf(site).IsNear && Sites.Find(site.Parts[i], reaches) is null) Sites.Begin(reaches, site.Parts[i], Clock.Now, Clock.Now + Lasts(site.Parts[i], 1));
                if (burning[i] > 0 == since[house.Number, i] is not null) continue;
                since[house.Number, i] = burning[i] > 0 ? Clock.Now : null;
                if (site.Parts[i].Left != Left.Gone) Tell(burning[i] > 0 ? Caught : Out, site.Parts[i], Clock.Now);
            }
        }
        Clock.Step(seconds);
    }

    /// <summary>So much time passes at once. Meanwhile nobody looks at a house, and the list has them all.</summary>
    internal void Pass(double seconds, double piece = double.PositiveInfinity)
    {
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
        blown = one.Part;
        if (one.Part.Left != Left.Gone) Sites.Set(one.Part, one.Part.Left == Left.Through ? Left.Gone : Left.Through, moment);
        blown = null;
        // What is left of it burns, or what is beside it when nothing is.
        SitePart? burnsNow = one.Part.Left != Left.Gone ? one.Part : one.Part.SpreadsTo.FirstOrDefault(other => other.Left != Left.Gone);
        if (burnsNow is not null) Light(burnsNow, moment, .3);
    }

    private void BurnsOn(Ongoing one, double moment)
    {
        SitePart part = one.Part;
        int pieces = one.Times + 1;
        if (pieces == FarFire.Pieces)
        {
            Sites.Set(part, Left.Gone, moment);
            return;
        }
        Left left = pieces switch { 1 => Left.Whole, 4 => Left.Through, _ => Left.Damaged };
        if (left > part.Left) Sites.Set(part, left, moment);
        for (int i = 0; i < part.SpreadsTo.Count; i++)
        {
            SitePart other = part.SpreadsTo[i];
            int up = HouseMap.FloorOf(PartOf(other)) - HouseMap.FloorOf(PartOf(part));
            double likely = up > 0 ? Far.Up : up < 0 ? Far.Down : pieces > 1 ? Far.Beside : 0;
            if (other.Left != Left.Gone && Throw(one, 10 + (ulong)i) < likely) Light(other, moment, .1);
        }
        // The other house is so near that each part of it catches from the same one here.
        if (pieces > 1) MayReachOver(one, moment);
        if (Throw(one, 2) < Far.GoesOut)
        {
            Tell(Out, part, moment);
            return;
        }
        one.GoesOn(moment + Lasts(part, pieces), pieces / (double)FarFire.Pieces);
    }

    /// <summary>A part burns near you, and the other house is far. As long as that is so, it may send a spark over as often as if both were far.</summary>
    private void ReachesOver(Ongoing one, double moment)
    {
        if (!one.Part.Site.IsNear || OtherOf(one.Part.Site).IsNear || one.Part.Left == Left.Gone || !Burns(one.Part)) return;
        MayReachOver(one, moment);
        one.GoesOn(moment + Lasts(one.Part, 1), 0);
    }

    private void MayReachOver(Ongoing one, double moment)
    {
        SitePart there = OtherOf(one.Part.Site).Part(one.Part.Name);
        if (there.Left != Left.Gone && Blazes(one.Part.Site) && Throw(one, 1) < Far.Over) Sites.Begin(spark, there, moment, moment + Flies);
    }

    private bool Blazes(Site site)
    {
        int many = 0;
        for (int i = 0; i < site.Parts.Count; i++) if (Burns(site.Parts[i])) many++;
        return many >= Far.Many;
    }

    private Site OtherOf(Site site) => Sites.All[1 - HouseOf(site).Number];

    /// <summary>How long a piece takes.</summary>
    private double Lasts(SitePart part, int piece)
    {
        int its = PartOf(part);
        double all = HouseMap.FloorOf(its) == 2 ? Far.Roofs : part.Name is HouseMap.Door or HouseMap.Stair ? Far.Small : Far.Walls;
        double share = piece == 0 ? Far.First : (1 - Far.First) / (FarFire.Pieces - 1);
        if (!Blazes(part.Site)) all *= Far.Alone;
        return all * share * (1 - FarFire.Either + 2 * FarFire.Either * Dice.Of(Seed, (ulong)HouseOf(part.Site).Number, (ulong)its, (ulong)part.Make, (ulong)piece, 0));
    }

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
        if (cube != Drawer || house.Number != LetterIn || now != Of.Nothing || Letter != LetterIs.InItsDrawer) return;
        (Letter, LetterSince) = (how, moment);
        Tell(Lost, SiteOf(LetterIn).Part(HouseMap.UpperBack), moment);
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
        foreach (Ongoing one in ongoing) since[house.Number, PartOf(one.Part)] = one.Since;
        // Where something has gone out since, what was kept would set it alight again.
        FireKept? was = kept[house.Number];
        for (int i = 0; was is not null && i < was.Burning.Length; i++)
            if (was.Burning[i] > 0 && site.Parts[i].Left != Left.Gone && !ongoing.Any(one => PartOf(one.Part) == i)) was = null;
        kept[house.Number] = null;
        near!.Comes(house, [.. ongoing.Select(one => (PartOf(one.Part), one.Much))], was);
    }

    public IReadOnlyList<NearState> Reads(Site site)
    {
        House house = HouseOf(site);
        kept[house.Number] = near!.Keeps(house);
        Sees(site);
        near.Burning(house, burning);
        List<NearState> states = [];
        for (int i = 0; i < burning.Length; i++)
        {
            if (burning[i] == 0 || site.Parts[i].Left == Left.Gone) continue;
            // How far it is, by what is black or missing. Before anything is, by how much of it burns.
            double much = Math.Max(house.Spent(i), house.Alight(i, burning[i]));
            int piece = Math.Min(FarFire.Pieces - 1, (int)(much * FarFire.Pieces));
            states.Add(new(site.Parts[i].Name, burns.Name, since[house.Number, i] ?? Clock.Now, Clock.Now + Lasts(site.Parts[i], piece), much, piece));
        }
        return states;
    }

    public void Leaves(Site site)
    {
        House house = HouseOf(site);
        for (int i = 0; i < HouseMap.Parts.Length; i++) since[house.Number, i] = null;
        near!.Leaves(house);
    }

    internal void Tell(string what, SitePart part, double moment, string? by = null)
    {
        Happenings.Add(new(0, moment, what) { With = part.ToString(), By = by });
        if (what == Caught) Neighbours.Hear(part, moment);
    }
}
