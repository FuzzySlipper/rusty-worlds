using System.Numerics;
using RustyWorlds.Lasting;

namespace Crossroads.Houses;

/// <summary>
/// Two people who live across the road. When a house catches fire they fetch water from the well, and one of them brings the letter to the other house first if the way up is
/// still free. Each errand is one entry on the list of what goes on, near and far, and where they are follows from it. Only what a bucket does is another matter near you: there
/// it goes over the fire itself.
/// </summary>
internal sealed class Neighbours
{
    internal static readonly string[] Names = ["smith", "weaver"];
    internal const string Hurries = "hurries", Pours = "pours", Saves = "saves", Hides = "hides", Again = "again";
    /// <summary>How long it takes until a fire shows outside and they have found a bucket, how much longer the second does, how long it takes to fill one, and to go up a stair or down again, in seconds.</summary>
    private const double Sees = 75, Later = 15, Fills = 3, Climbs = 12;
    /// <summary>How fast they run, and walk with a full bucket, in metres a second.</summary>
    private const float Runs = 3, Walks = 2.2f;

    private readonly HousesGame game;
    private readonly int many;
    private readonly OngoingKind hurries, pours, saves, hides, again;

    internal Neighbours(HousesGame game, int many)
    {
        (this.game, this.many) = (game, many);
        hurries = new(Hurries, (one, moment) => Sets(one, moment)) { MeetsWhatIsThere = true };
        pours = new(Pours, Pour) { MeetsWhatIsThere = true };
        saves = new(Saves, Save) { MeetsWhatIsThere = true };
        hides = new(Hides, (one, moment) =>
        {
            game.Hide(one.Part, moment);
            Begin(again!, one.Part.Site.Part(HouseMap.Door), moment, Who(one));
        }) { MeetsWhatIsThere = true };
        again = new(Again, (one, moment) => Next(Who(one), moment)) { MeetsWhatIsThere = true };
        Kinds = [hurries, pours, saves, hides, again];
    }

    internal IReadOnlyList<OngoingKind> Kinds { get; }

    /// <summary>Whether they do anything about a fire. They finish what they are about.</summary>
    internal bool Help { get; set; } = true;

    /// <summary>A part has caught fire. Whoever has nothing to do comes.</summary>
    internal void Hear(SitePart part, double moment)
    {
        for (int who = 0; Help && who < many; who++)
            if (Errand(who) is null) game.Sites.Begin(hurries, part, moment, moment + Sees + who * Later, who);
    }

    /// <summary>What somebody is about, or null while they stand by the well.</summary>
    internal Ongoing? Errand(int who)
    {
        foreach (Ongoing one in game.Sites.Ongoing) if (IsOurs(one.Kind) && Who(one) == who) return one;
        return null;
    }

    /// <summary>Everybody who can be seen now: who, where they stand, which way they look, and whether they have a full bucket.</summary>
    internal IEnumerable<(int Who, Vector3 Feet, Vector3 Way, bool Full)> Seen()
    {
        for (int who = 0; who < many; who++)
        {
            if (Errand(who) is not Ongoing one || one.Kind == hurries)
            {
                yield return (who, Well(who), new(0, 0, -1), false);
                continue;
            }
            (Vector3[] way, double waits, float fast) = WayOf(one);
            double gone = (game.Clock.Now - one.Since - waits) * fast;
            // Inside a house nobody sees them.
            if ((one.Kind == hides || FromInside(one.Kind, one.Part)) && gone < 0 || (one.Kind == saves || one.Kind == hides) && gone > Long(way)) continue;
            (Vector3 at, Vector3 towards) = Along(way, (float)Math.Max(0, gone));
            yield return (who, at, towards, one.Kind == pours && gone > 0);
        }
    }

    private bool IsOurs(OngoingKind kind) => kind == hurries || kind == pours || kind == saves || kind == hides || kind == again;
    private static int Who(Ongoing one) => (int)one.Much;

    // The second looks after the letter first, if it is still there to be had.
    private void Sets(Ongoing one, double moment)
    {
        if (Help && Who(one) == 1 && game.Letter == LetterIs.InItsDrawer && IsFree(game.LetterIn) && game.SiteOf(game.LetterIn).Parts.Any(game.Burns)) Begin(saves, game.SiteOf(game.LetterIn).Part(HouseMap.UpperBack), moment, 1);
        else Next(Who(one), moment);
    }

    private void Save(Ongoing one, double moment)
    {
        int house = game.Sites.All[0] == one.Part.Site ? 0 : 1;
        if (IsFree(house) && game.HandOver(Who(one), moment) && IsFree(1 - house)) Begin(hides, game.SiteOf(1 - house).Part(HouseMap.UpperBack), moment, Who(one));
        else Begin(again, one.Part.Site.Part(HouseMap.Door), moment, Who(one));
    }

    /// <summary>Whether somebody gets up to the drawer of a house and down again.</summary>
    private bool IsFree(int house)
    {
        Site site = game.SiteOf(house);
        foreach (string name in (string[])[HouseMap.Front, HouseMap.Door, HouseMap.Stair, HouseMap.UpperBack])
            if (site.Part(name) is var part && (part.Left == Left.Gone || game.Burns(part))) return false;
        return true;
    }

    private void Pour(Ongoing one, double moment)
    {
        if (game.Burns(one.Part)) game.Pour(one, Names[Who(one)], moment);
        // To come back from the door means to come out of it.
        Begin(again, one.Part.Name == HouseMap.Door ? one.Part.Site.Part(HouseMap.Front) : one.Part, moment, Who(one));
    }

    private bool FromInside(OngoingKind kind, SitePart part) => kind == again && part.Name == HouseMap.Door;

    /// <summary>With the next bucket to what burns within a throw. The roof is too high. What has burnt least comes first, because it can still be saved, and the two go to different ones.</summary>
    private void Next(int who, double moment)
    {
        if (!Help) return;
        SitePart[] burning = [.. game.Sites.All.SelectMany(site => site.Parts).Where(part => part.Left != Left.Gone && HouseMap.FloorOf(HousesGame.PartOf(part)) < 2 && game.Burns(part)).OrderBy(game.Spent)];
        if (burning.Length > 0) Begin(pours, burning[who % burning.Length], moment, who);
    }

    private void Begin(OngoingKind kind, SitePart part, double moment, int who)
    {
        (Vector3[] way, double waits, float fast) = WayOf(kind, part, who);
        double inside = kind == saves || kind == hides ? Climbs : 0;
        game.Sites.Begin(kind, part, moment, moment + waits + Long(way) / fast + inside, who);
    }

    // Where they go.

    private (Vector3[] Way, double Waits, float Fast) WayOf(Ongoing one) => WayOf(one.Kind, one.Part, Who(one));

    private (Vector3[] Way, double Waits, float Fast) WayOf(OngoingKind kind, SitePart part, int who)
    {
        int house = game.Sites.All[0] == part.Site ? 0 : 1;
        bool inside = FromInside(kind, part);
        Vector3[] there = inside ? [Well(who), Doorstep(house)] : [Well(who), .. To(house, part.Name)];
        if (kind == pours) return (there, Fills, Walks);
        if (kind == saves) return ([Well(who), Doorstep(house)], 0, Runs);
        if (kind == hides) return ([Doorstep(1 - house), Doorstep(house)], Climbs, Runs);
        Array.Reverse(there);
        return (there, inside ? Climbs : 0, Runs);
    }

    private static Vector3 Well(int who) => new(who == 0 ? 3.1f : 4.9f, 0, 7.4f);
    private static Vector3 Doorstep(int house) => HouseMap.Middle(house, HouseMap.Wide / 2, 0, HouseMap.Deep + 2) with { Y = 0 };

    /// <summary>To where a part is within a throw: before the house, or round its outer side to the back.</summary>
    private static Vector3[] To(int house, string part)
    {
        Vector3 before = HouseMap.Middle(house, HouseMap.Wide / 2, 0, HouseMap.Deep + 11) with { Y = 0 }, behind = HouseMap.Middle(house, HouseMap.Wide / 2, 0, -12) with { Y = 0 };
        if (part is not (HouseMap.Back or HouseMap.UpperBack)) return [before];
        float side = house == 0 ? -8.5f : 8.5f;
        return [new(side, 0, before.Z), new(side, 0, behind.Z), behind];
    }

    private static float Long(Vector3[] way)
    {
        float sum = 0;
        for (int i = 1; i < way.Length; i++) sum += Vector3.Distance(way[i - 1], way[i]);
        return sum;
    }

    private static (Vector3 At, Vector3 Towards) Along(Vector3[] way, float gone)
    {
        for (int i = 1; i < way.Length; i++)
        {
            float leg = Vector3.Distance(way[i - 1], way[i]);
            if (gone < leg || i == way.Length - 1) return (Vector3.Lerp(way[i - 1], way[i], Math.Min(1, gone / leg)), Vector3.Normalize(way[i] - way[i - 1]));
            gone -= leg;
        }
        return (way[^1], new(0, 0, -1));
    }
}
