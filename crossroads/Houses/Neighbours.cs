using System.Numerics;
using Crossroads.Bodily;
using RustyWorlds.Lasting;

namespace Crossroads.Houses;

/// <summary>
/// The people who come with water when a house catches fire: those who live across the road, and whoever else the scene has. Each errand is one entry on the list of what goes on,
/// near and far, and where they are follows from it. So nobody is in two places, and no bucket counts twice when you come or go. Only what the water does is another matter near
/// you: there it goes over the fire itself.
/// </summary>
internal sealed class Neighbours
{
    internal const string Hurries = "hurries", Pours = "pours", Saves = "saves", Hides = "hides", Again = "again", Sprays = "sprays", Watches = "watches", Leaves = "leaves";
    /// <summary>How long it takes to go up a stair or down again, and how often they look whether they can reach something by now, in seconds.</summary>
    private const double Climbs = 12, Looks = 5;
    /// <summary>From how high up they throw, in metres.</summary>
    private const float Hands = 1.4f;
    /// <summary>Where one can stand to throw at a house: before its middle, before either window, and at the window in its outer side. Then the same behind it.</summary>
    private const int Places = 4;
    private const int Most = 64;
    /// <summary>How far round a pump they go, in metres.</summary>
    private const float Around = 2.5f;
    /// <summary>How many times as much they have to achieve elsewhere for it to be worth moving a pump.</summary>
    private const int Better = 3;

    private readonly HousesGame game;
    private readonly OngoingKind hurries, pours, saves, hides, again, sprays, watches, leaves;
    private bool helps = true;

    internal Neighbours(HousesGame game, IReadOnlyList<Helper> helpers)
    {
        (this.game, Helpers) = (game, helpers);
        hurries = new(Hurries, Sets) { MeetsWhatIsThere = true };
        pours = new(Pours, Pour) { MeetsWhatIsThere = true };
        saves = new(Saves, Save) { MeetsWhatIsThere = true };
        hides = new(Hides, (one, moment) =>
        {
            game.Hide(one.Part, moment);
            Begin(again!, one.Part.Site.Part(HouseMap.Door), moment, Who(one));
        }) { MeetsWhatIsThere = true };
        again = new(Again, (one, moment) => Next(Who(one), moment)) { MeetsWhatIsThere = true };
        sprays = new(Sprays, Pour) { MeetsWhatIsThere = true };
        watches = new(Watches, (one, moment) => Next(Who(one), moment, one)) { MeetsWhatIsThere = true };
        leaves = new(Leaves, (one, moment) =>
        {
            // Something may have caught while they were on their way home.
            if (Help && Helpers[Who(one)].Sees is not null && game.AnythingBurns) Begin(hurries!, one.Part, moment, Who(one));
        }) { MeetsWhatIsThere = true };
        Kinds = [hurries, pours, saves, hides, again, sprays, watches, leaves];
    }

    internal IReadOnlyList<Helper> Helpers { get; }
    internal IReadOnlyList<OngoingKind> Kinds { get; }

    /// <summary>Whether they do anything about a fire. They finish what they are about, and once they help again they see what burns already.</summary>
    internal bool Help
    {
        get => helps;
        set
        {
            bool before = helps;
            helps = value;
            if (helps && !before && Burns() is SitePart part) Hear(part, game.Clock.Now);
        }
    }

    /// <summary>A part has caught fire. Whoever has nothing to do, and would see it, comes.</summary>
    internal void Hear(SitePart part, double moment)
    {
        for (int who = 0; who < Helpers.Count; who++) if (Helpers[who].Sees is not null) Comes(who, part, moment);
    }

    /// <summary>Somebody tells them of a fire, and they set out at once.</summary>
    /// <returns>Whether they do. They don't if they are on their way or at work, or if nothing burns.</returns>
    internal bool Tell(int who, double moment)
    {
        return Burns() is SitePart part && Comes(who, part, moment);
    }

    private SitePart? Burns() => game.Sites.All.SelectMany(site => site.Parts).FirstOrDefault(game.Burns);

    private bool Comes(int who, SitePart part, double moment)
    {
        if (!Help || Errand(who) is not null) return false;
        Begin(hurries, part, moment, who);
        return true;
    }

    /// <summary>What somebody is about, or null while they are where they belong.</summary>
    internal Ongoing? Errand(int who)
    {
        foreach (Ongoing one in game.Sites.Ongoing) if (IsOurs(one.Kind) && Who(one) == who) return one;
        return null;
    }

    /// <summary>Everybody who can be seen now: who, where they stand, which way they look, and whether they have water in their hands. While they throw it, also for how many seconds.</summary>
    internal IEnumerable<(int Who, Vector3 Feet, Vector3 Way, bool Full, float? Throws)> Seen()
    {
        for (int who = 0; who < Helpers.Count; who++)
        {
            if (Errand(who) is not Ongoing one)
            {
                yield return (who, Home(who), new(0, 0, -1), false, null);
                continue;
            }
            (Vector3[] way, double waits, float fast) = WayOf(one);
            if (one.Kind == hurries) waits = one.Next - one.Since - Long(way) / fast;
            double gone = (game.Clock.Now - one.Since - waits) * fast;
            // Inside a house nobody sees them.
            if ((one.Kind == hides || FromInside(one.Kind, one.Part)) && gone < 0 || (one.Kind == saves || one.Kind == hides) && gone > Long(way)) continue;
            (Vector3 at, Vector3 towards) = Along(way, (float)Math.Max(0, gone));
            float? throws = !IsThrown(one.Kind, who, Place(one)) ? null : one.Kind == pours ? Since(one.Next - Pail.Swings) : gone < 0 ? Pail.Swings + Since(one.Since) : null;
            if (throws < 0) throws = null;
            if (one.Kind == sprays || throws is not null) towards = Vector3.Normalize(HouseMap.Middle(HouseOf(one.Part), HouseMap.Wide / 2, 0, HouseMap.Deep / 2) with { Y = 0 } - at);
            yield return (who, at, towards, one.Kind == pours && gone > 0 || one.Kind == sprays, throws);
        }

        float Since(double moment) => (float)(game.Clock.Now - moment);
    }

    private bool IsOurs(OngoingKind kind) => Kinds.Contains(kind);
    private int HouseOf(SitePart part) => game.Sites.All[0] == part.Site ? 0 : 1;
    private Vector3 Home(int who) => Helpers[who].From ?? Helpers[who].Stands;

    // Who it is and where they stand to throw are one number. The place is nothing while they are by their water.
    internal static int Who(Ongoing one) => (int)one.Much % Most;
    private static int Place(Ongoing one) => (int)one.Much / Most;

    // One of them looks after the letter first, if it is still there to be had.
    private void Sets(Ongoing one, double moment)
    {
        if (Help && Helpers[Who(one)].SavesTheLetter && game.Letter == LetterIs.InItsDrawer && IsFree(game.LetterIn) && game.SiteOf(game.LetterIn).Parts.Any(game.Burns)) Begin(saves, game.SiteOf(game.LetterIn).Part(HouseMap.UpperBack), moment, Who(one));
        else Next(Who(one), moment);
    }

    private void Save(Ongoing one, double moment)
    {
        int house = HouseOf(one.Part);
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
        int who = Who(one);
        if (game.Burns(one.Part)) game.Pour(one, Helpers[who], Throws(who, one.Part, Place(one)), moment);
        if (Helpers[who].Stays) Next(who, moment, one);
        // To come back from the door means to come out of it.
        else Begin(again, one.Part.Name == HouseMap.Door ? one.Part.Site.Part(HouseMap.Front) : one.Part, moment, who, Place(one));
    }

    /// <summary>Whether somebody throws their water from a bucket at the end of this errand, or has just done so at the beginning of it.</summary>
    private bool IsThrown(OngoingKind kind, int who, int place) => (kind == pours || kind == again) && place > 0 && !Helpers[who].Stays;

    private bool FromInside(OngoingKind kind, SitePart part) => kind == again && part.Name == HouseMap.Door;

    /// <summary>
    /// With the next water to what burns within reach. What has burnt least comes first, because it can still be saved, and of those that have burnt alike the lowest, because
    /// fire climbs. Two go to different ones. What they can't reach they leave, and while that is all of it they stand and watch.
    /// </summary>
    /// <param name="was">What they were about, for those who stay where they stood.</param>
    private void Next(int who, double moment, Ongoing? was = null)
    {
        Helper helper = Helpers[who];
        int stood = was is null ? 0 : Place(was);
        SitePart[] burning = Help ? [.. game.Sites.All.SelectMany(site => site.Parts).Where(part => part.Left != Left.Gone && game.Burns(part))] : [];
        if (burning.Length == 0)
        {
            if (stood > 0) Begin(again, was!.Part, moment, who, stood);
            else if (helper.From is not null) Begin(leaves, game.Sites.All[0].Parts[0], moment, who);
            return;
        }
        if (burning.FirstOrDefault(part => IsTooHigh(part, helper)) is SitePart roof && !IsReached(roof)) game.TooHigh(roof, helper.Name, moment);
        SitePart[] low = [.. burning.Where(part => !IsTooHigh(part, helper)).OrderBy(game.Spent).ThenBy(part => HouseMap.FloorOf(HousesGame.PartOf(part)))];
        // Those who stay where they are do it for as long as they achieve something there.
        (int here, SitePart? next) = (0, null);
        if (stood > 0)
            foreach (SitePart part in low)
                if (part.Site == was!.Part.Site && stood > Places == IsBehind(part) && Hits(who, part, stood, moment) is var its && its > here) (here, next) = (its, part);
        for (int i = 0; i < low.Length; i++)
        {
            SitePart part = low[(who + i) % low.Length];
            (int hits, int place) = (0, 0);
            for (int at = 1; at <= Places; at++) if (!IsTaken(who, part.Site, at + (IsBehind(part) ? Places : 0)) && Hits(who, part, at + (IsBehind(part) ? Places : 0), moment) is var its && its > hits) (hits, place) = (its, at + (IsBehind(part) ? Places : 0));
            if (hits <= here * Better) continue;
            if (stood > 0) Begin(again, was!.Part, moment, who, stood);
            else Begin(pours, part, moment, who, place);
            return;
        }
        if (next is not null)
        {
            Begin(sprays, next, moment, who, stood);
            return;
        }
        Begin(watches, was?.Part ?? burning[0], moment, who, stood);
    }

    /// <summary>Whether a pump is at that place or on its way there, or somebody is where a pump would go. There is no room for both.</summary>
    private bool IsTaken(int who, Site site, int place)
    {
        for (int other = 0; other < Helpers.Count; other++)
            if (other != who && (Helpers[who].Stays || Helpers[other].Stays) && Errand(other) is Ongoing one && one.Part.Site == site && Place(one) == place) return true;
        return false;
    }

    /// <summary>Whether somebody at work gets water that high.</summary>
    private bool IsReached(SitePart part)
    {
        for (int who = 0; who < Helpers.Count; who++) if (!IsTooHigh(part, Helpers[who]) && Errand(who) is Ongoing one && one.Kind != leaves) return true;
        return false;
    }

    private static bool IsTooHigh(SitePart part, Helper helper) => HouseMap.Under(HousesGame.PartOf(part), helper.High) == 0;
    private static bool IsBehind(SitePart part) => part.Name is HouseMap.Back or HouseMap.UpperBack or HouseMap.RoofBack;
    private Vector3 Throws(int who, SitePart part, int place) => WayOf(pours, part, who, place).Way[^1] + new Vector3(0, Hands, 0);
    private int Hits(int who, SitePart part, int place, double moment) => game.Hits(part, Helpers[who], Throws(who, part, place), moment);

    private void Begin(OngoingKind kind, SitePart part, double moment, int who, int place = 0)
    {
        (Vector3[] way, double waits, float fast) = WayOf(kind, part, who, place);
        double inside = kind == saves || kind == hides ? Climbs : kind == pours && IsThrown(kind, who, place) ? Pail.Swings : 0;
        game.Sites.Begin(kind, part, moment, moment + waits + Long(way) / fast + inside, who + Most * place);
    }

    // Where they go.

    private (Vector3[] Way, double Waits, float Fast) WayOf(Ongoing one) => WayOf(one.Kind, one.Part, Who(one), Place(one));

    private (Vector3[] Way, double Waits, float Fast) WayOf(OngoingKind kind, SitePart part, int who, int place)
    {
        Helper helper = Helpers[who];
        int house = HouseOf(part);
        if (kind == hurries) return ([Home(who), helper.Stands], helper.Sees ?? 0, helper.Runs);
        if (kind == leaves) return ([helper.Stands, Home(who)], 0, helper.Walks);
        if (kind == saves) return ([helper.Stands, Doorstep(house)], 0, helper.Runs);
        if (kind == hides) return ([Doorstep(1 - house), Doorstep(house)], Climbs, helper.Runs);
        bool inside = FromInside(kind, part);
        Vector3[] there = inside ? [helper.Stands, Doorstep(house)] : place == 0 ? [helper.Stands] : [helper.Stands, .. To(house, place, Helpers.Any(static other => other.Stays) && Helpers.Any(static other => !other.Stays))];
        if (kind == watches) return ([there[^1]], Looks, helper.Runs);
        if (kind == sprays) return ([there[^1]], helper.Fills, helper.Runs);
        // The time for the throw goes off what they have at their water, so that they come as often as if they threw it in no time.
        if (kind == pours) return (there, IsThrown(kind, who, place) ? Math.Max(0, helper.Fills - Pail.Swings - Pail.Follows) : helper.Fills, helper.Walks);
        Array.Reverse(there);
        // What is dragged there is dragged back.
        return (there, inside ? Climbs : IsThrown(kind, who, place) ? Pail.Follows : 0, helper.Stays ? helper.Walks : helper.Runs);
    }

    private static Vector3 Doorstep(int house) => HouseMap.Middle(house, HouseMap.Wide / 2, 0, HouseMap.Deep + 2) with { Y = 0 };

    /// <summary>To one of the places, before the house or round its outer side to the back.</summary>
    /// <param name="clear">Whether a pump and somebody with a bucket may stand beside each other there. Then the places are further apart, and they go past the front from further off, so that nobody walks through the others.</param>
    private static Vector3[] To(int house, int place, bool clear)
    {
        bool behind = place > Places;
        int which = behind ? place - Places : place, x = which switch { 2 => clear ? 1 : 4, 3 => clear ? 18 : 15, _ => HouseMap.Wide / 2 };
        Vector3 at = HouseMap.Middle(house, x, 0, behind ? -12 : HouseMap.Deep + 11) with { Y = 0 };
        float side = house == 0 ? -8.5f : 8.5f, before = HouseMap.Middle(house, 0, 0, HouseMap.Deep + 11).Z + (clear ? Around : 0);
        if (which == Places) return [new(side, 0, before), new(side, 0, HouseMap.Middle(house, 0, 0, behind ? 5 : 18).Z)];
        if (!clear || which == 1) return behind ? [new(side, 0, before), new(side, 0, at.Z), at] : [at];
        Vector3 off = at with { Z = at.Z + (behind ? -Around : Around) };
        return behind ? [new(side, 0, before), new(side, 0, off.Z), off, at] : [off, at];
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
            if (leg == 0) continue;
            if (gone < leg || i == way.Length - 1) return (Vector3.Lerp(way[i - 1], way[i], Math.Min(1, gone / leg)), Vector3.Normalize(way[i] - way[i - 1]));
            gone -= leg;
        }
        return (way[^1], new(0, 0, -1));
    }
}
