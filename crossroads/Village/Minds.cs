using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Village;

/// <summary>How the minds of the village look at who is about.</summary>
internal static class Looking
{
    /// <summary>The nearest one on their feet that this one is hostile to, within reach of whatever sense told of them.</summary>
    internal static Seen? Foe(Knowing knowing, float within)
    {
        Seen? nearest = null;
        float least = within * within;
        IReadOnlyList<Seen> others = knowing.Others;
        for (int i = 0; i < others.Count; i++)
        {
            Seen other = others[i];
            float far = Vector3.DistanceSquared(other.Feet, knowing.Here.Feet);
            // Whoever is down is left alone, so raiders move on.
            if (other.Feeling != Attitude.Hostile || other.Fate != Fate.Alive || far >= least) continue;
            (nearest, least) = (other, far);
        }
        return nearest;
    }

    /// <summary>Goes for someone, and strikes when they can be reached and nothing stands between.</summary>
    internal static Wish Fight(Knowing knowing, in Seen foe, float reach) =>
        new(Way.After, foe.Feet, Do: foe.Clear && Vector3.Distance(foe.Feet, knowing.Here.Feet) <= reach ? "strike" : null, At: foe.Who);

    internal static Wish To(Knowing knowing, Vector3 spot, float pace = 1, float near = .5f) =>
        Vector2.Distance(new(spot.X, spot.Z), new(knowing.Here.Feet.X, knowing.Here.Feet.Z)) <= near ? new Wish() : new Wish(Way.To, spot, pace);
}

/// <summary>
/// Someone of the village: they go about their day, and fight whoever comes at them or theirs. Hurt from further off than they
/// would fight, the bold go for whoever did it if they can tell who that was, and anyone else runs for the inn and keeps in
/// until it has been quiet for a while.
/// </summary>
internal sealed class Townsperson(string who, float braves, bool bold = false) : IMind
{
    /// <summary>How long they stay wary, in the village's time: twenty seconds of play.</summary>
    internal const double Wary = 20 * Village.Pace;

    private bool indoors, hurt;
    private ActorId? hurtBy;
    private double calmAt;

    public Wish Choose(Knowing knowing)
    {
        if (hurt) (hurt, calmAt) = (false, knowing.Now + Wary);
        bool wary = knowing.Now < calmAt;
        if (!indoors && Looking.Foe(knowing, braves) is Seen foe) return Looking.Fight(knowing, foe, 1.4f);
        if (wary)
            foreach (Seen other in knowing.Others)
            {
                if (other.Who != hurtBy) continue;
                // Peace has been made.
                if (other.Feeling != Attitude.Hostile) (wary, calmAt) = (false, 0);
                else if (bold && !indoors && other.Fate == Fate.Alive) return Looking.Fight(knowing, other, 1.4f);
            }
        (Spot spot, bool inside) = VillageMap.DayOf(who, knowing.Now);
        float pace = .5f;
        if (wary) (spot, inside, pace) = (VillageMap.SpotAt(VillageMap.Inn), true, 1);
        if (inside == indoors) return inside ? new Wish() : Looking.To(knowing, spot.Feet, pace);
        if (inside && Vector3.Distance(knowing.Here.Feet, spot.Feet) > 1.2f) return Looking.To(knowing, spot.Feet, pace);
        indoors = inside;
        return new Wish(Do: inside ? "go in" : "come out");
    }

    public void Told(in News news)
    {
        if (news is { Kind: NewsKind.Hurt, Who: ActorId by }) (hurt, hurtBy) = (true, by);
    }

    public Spot? WhereBy(in Spot last, double elapsed, double now) => VillageMap.DayOf(who, now).Spot;
}

/// <summary>Keeps by someone, and fights beside them.</summary>
internal sealed class Follower(ActorId leader) : IMind
{
    public Wish Choose(Knowing knowing)
    {
        if (Looking.Foe(knowing, 9) is Seen foe) return Looking.Fight(knowing, foe, 1.4f);
        foreach (Seen other in knowing.Others)
            if (other.Who == leader) return Looking.To(knowing, other.Feet, 1, 2.2f);
        return new Wish();
    }
}

/// <summary>Goes after whatever it is hostile to, and otherwise round its haunts, one after another.</summary>
internal sealed class Hunter(float sight, params Vector3[] haunts) : IMind
{
    private int next;

    /// <summary>How many times it has been round and found nobody.</summary>
    internal int Rounds { get; private set; }

    public Wish Choose(Knowing knowing)
    {
        if (Looking.Foe(knowing, sight) is Seen foe)
        {
            Rounds = 0;
            return Looking.Fight(knowing, foe, 1.4f);
        }
        if (haunts.Length == 0) return new Wish();
        Wish on = Looking.To(knowing, haunts[next], .6f, 1.5f);
        if (on.Way == Way.Stay && ++next == haunts.Length) (next, Rounds) = (0, Rounds + 1);
        return on;
    }
}

/// <summary>What a herd has in common: where it grazes, and what frightened one of it last.</summary>
internal sealed class HerdSense(Vector3 pasture)
{
    internal Vector3 Pasture { get; } = pasture;
    internal Vector3 Threat { get; private set; }
    internal double CalmAt { get; private set; }

    internal void Alarm(Vector3 threat, double now) => (Threat, CalmAt) = (threat, now + 8 * Village.Pace);
}

/// <summary>Grazes with its herd, and runs from what comes near or has hurt it. When one takes fright, all do.</summary>
internal sealed class Grazer(HerdSense herd, int place) : IMind
{
    private ActorId? hurtBy;
    private bool hurt;

    public Wish Choose(Knowing knowing)
    {
        foreach (Seen other in knowing.Others)
            if (hurt && other.Who == hurtBy || other is { Feeling: Attitude.Hostile, Fate: Fate.Alive } && Vector3.Distance(other.Feet, knowing.Here.Feet) < 8) herd.Alarm(other.Feet, knowing.Now);
        if (hurt && knowing.Now >= herd.CalmAt) herd.Alarm(knowing.Here.Feet - Vector3.UnitZ, knowing.Now);
        hurt = false;
        if (knowing.Now < herd.CalmAt) return new Wish(Way.From, herd.Threat);
        // Each drifts about a spot of its own in the pasture.
        float turn = place * 2.4f + (float)(knowing.Now / 3600);
        return Looking.To(knowing, herd.Pasture + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * (2 + place % 3 * 1.5f), .35f, .8f);
    }

    public void Told(in News news)
    {
        if (news.Kind == NewsKind.Hurt) (hurt, hurtBy) = (true, news.Who);
    }
}
