using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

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
internal sealed class Townsperson(string who, float braves, bool bold = false) : IMind, IExplains
{
    /// <summary>How long they stay wary, in the village's time: twenty seconds of play.</summary>
    internal const double Wary = 20 * Village.Pace;

    private bool indoors, hurt;
    private ActorId? hurtBy;
    private double calmAt;
    // Whom they fight, for whoever works on the game.
    private ActorId? fights;

    /// <summary>Whether they run for the inn from whoever hurt them.</summary>
    internal bool Flees { get; private set; }

    /// <summary>Whether they go for somebody.</summary>
    internal bool Fights => fights is not null;

    /// <summary>Whom they are fighting, if anyone.</summary>
    internal ActorId? Target => fights;

    public Wish Choose(Knowing knowing)
    {
        Flees = false;
        if (hurt) (hurt, calmAt) = (false, knowing.Now + Wary);
        bool wary = knowing.Now < calmAt;
        Seen? near = indoors ? null : Looking.Foe(knowing, braves);
        fights = near?.Who;
        if (near is Seen foe) return Looking.Fight(knowing, foe, 1.4f);
        if (wary)
            foreach (Seen other in knowing.Others)
            {
                if (other.Who != hurtBy) continue;
                // Peace has been made.
                if (other.Feeling != Attitude.Hostile) (wary, calmAt) = (false, 0);
                else if (bold && !indoors && other.Fate == Fate.Alive)
                {
                    fights = other.Who;
                    return Looking.Fight(knowing, other, 1.4f);
                }
            }
        (Spot spot, bool inside) = VillageMap.DayOf(who, knowing.Now);
        float pace = .5f;
        if (wary) (spot, inside, pace) = (VillageMap.SpotAt(VillageMap.Inn), true, 1);
        Flees = wary && !indoors;
        if (inside == indoors) return inside ? new Wish() : Looking.To(knowing, spot.Feet, pace);
        if (inside && Vector3.Distance(knowing.Here.Feet, spot.Feet) > 1.2f) return Looking.To(knowing, spot.Feet, pace);
        indoors = inside;
        return new Wish(Do: inside ? "go in" : "come out");
    }

    public void Told(in News news)
    {
        if (news is { Kind: NewsKind.Hurt, Who: ActorId by }) (hurt, hurtBy) = (true, by);
    }

    public void Explain(Inspected of)
    {
        bool wary = of.Now < calmAt;
        if (fights is ActorId foe)
        {
            of.Add(About.After, of.Name(foe));
            of.Add(About.Why, foe == hurtBy ? $"{of.Name(foe)} has hurt them" : $"{of.Name(foe)} came within {braves:0} m");
        }
        else of.Add(About.Why, wary ? $"{(hurtBy is ActorId by ? of.Name(by) : "somebody")} has hurt them, so they keep to the inn" : indoors ? "their day has them indoors" : "it is where their day has them");
        if (wary) of.Add(About.Next, $"they calm down at {of.Time(calmAt)}");
    }

    public Spot? WhereBy(in Spot last, double elapsed, double now) => VillageMap.DayOf(who, now).Spot;
}

/// <summary>Keeps by someone, and fights beside them if they are one who does.</summary>
internal sealed class Follower(ActorId leader, bool fighter = true) : IMind, IExplains
{
    private ActorId? fights;

    /// <summary>Whether they are currently fighting somebody.</summary>
    internal bool Fights => fights is not null;

    /// <summary>Whom they are fighting, if anyone.</summary>
    internal ActorId? Target => fights;

    public void Explain(Inspected of)
    {
        of.Add(About.Why, fights is ActorId foe ? $"{of.Name(foe)} came within 9 m" : $"they keep by {of.Name(leader)}");
        if (fights is ActorId other) of.Add(About.After, of.Name(other));
    }

    public Wish Choose(Knowing knowing)
    {
        Seen? near = fighter ? Looking.Foe(knowing, 9) : null;
        fights = near?.Who;
        if (near is Seen foe) return Looking.Fight(knowing, foe, 1.4f);
        foreach (Seen other in knowing.Others)
            if (other.Who == leader) return Looking.To(knowing, other.Feet, 1, 2.2f);
        return new Wish();
    }
}

/// <summary>Sits where the robbers have her, and waits.</summary>
internal sealed class Captive : IMind, IExplains
{
    public Wish Choose(Knowing knowing) => new();
    public void Explain(Inspected of) => of.Add(About.Why, "she is held here, and waits until somebody takes her along");
}

/// <summary>
/// Goes after whatever it is hostile to, and otherwise round its haunts, one after another. Hurt from further off than it sees,
/// it goes for whoever did it, or to where it last knew them.
/// </summary>
internal sealed class Hunter(float sight, params Vector3[] haunts) : IMind, IExplains
{
    private int next;
    private ActorId? hunts, hurtBy;
    private double calmAt;
    // Where it last knew whoever hurt it to be.
    private Vector3? seenAt;
    private bool wasShot;

    // In metres: a blow from further off was a shot, and one runs until one is this close.
    private const float Afar = 5, Close = 1.5f;

    /// <summary>Whether it is actively pursuing or fighting a target.</summary>
    internal bool Fights => hunts is not null;

    /// <summary>Whom it is currently pursuing or fighting, if anyone.</summary>
    internal ActorId? Target => hunts;

    /// <summary>Whether it has been hurt since it last chose. Then it knows where that came from, also when it can't see who it was.</summary>
    internal bool IsHurt { get; private set; }

    /// <summary>Whom it looks out for, however far off they are: whoever hurt it a short while ago.</summary>
    internal ActorId? LooksFor(double now) => IsHurt || now < calmAt ? hurtBy : null;

    public void Told(in News news)
    {
        if (news is not { Kind: NewsKind.Hurt, Who: ActorId by }) return;
        // Somebody else, so what it knew of the last one is of no use.
        if (by != hurtBy) (wasShot, seenAt) = (false, null);
        (IsHurt, hurtBy) = (true, by);
    }

    public void Explain(Inspected of)
    {
        of.Add(About.Why, hunts is ActorId prey ? prey == hurtBy && of.Now < calmAt ? $"{of.Name(prey)} has hurt them" : $"{of.Name(prey)} is within {sight:0} m" : seenAt is not null && of.Now < calmAt ? $"{of.Name(hurtBy!.Value)} has hurt them, and was last seen there" : haunts.Length == 0 ? "nothing is near and there is nowhere to go" : $"nobody is within {sight:0} m, so they go round");
        if (hunts is ActorId other) of.Add(About.After, of.Name(other));
        else if (seenAt is Vector3 last && of.Now < calmAt) of.Add(About.Next, $"{last.X:0} {last.Z:0}");
        else if (haunts.Length > 0) of.Add(About.Next, $"{haunts[next].X:0} {haunts[next].Z:0}, haunt {next + 1} of {haunts.Length}, after {Rounds} rounds");
    }

    /// <summary>How fast it goes round, against a run.</summary>
    internal float Pace { get; init; } = .6f;

    /// <summary>How fast it goes for whoever shot at it, against its usual run.</summary>
    internal float Charge { get; init; } = 1;

    /// <summary>How many times it has been round and found nobody.</summary>
    internal int Rounds { get; private set; }

    public Wish Choose(Knowing knowing)
    {
        if (IsHurt) Feels(knowing);
        Seen? near = Looking.Foe(knowing, sight);
        // Whoever shoots at it comes before anybody it only sees, but not before one who is upon it already.
        Seen? hurter = Shooter(knowing);
        if (wasShot && hurter is not null && (near is not Seen other || Vector3.Distance(other.Feet, knowing.Here.Feet) > Afar)) near = hurter;
        near ??= hurter;
        hunts = near?.Who;
        if (near is Seen foe)
        {
            Rounds = 0;
            return After(knowing, foe);
        }
        if (WhereTheyWere(knowing) is Wish there) return there;
        if (haunts.Length == 0) return new Wish();
        Wish on = Looking.To(knowing, haunts[next], Pace, 1.5f);
        if (on.Way == Way.Stay && ++next == haunts.Length) (next, Rounds) = (0, Rounds + 1);
        return on;
    }

    private void Feels(Knowing knowing)
    {
        // One that is shot at goes on running when the next arrow hits it from closer.
        wasShot &= knowing.Now < calmAt;
        (IsHurt, calmAt) = (false, knowing.Now + Townsperson.Wary);
        foreach (Seen other in knowing.Others)
            if (other.Who == hurtBy) wasShot |= Vector3.Distance(other.Feet, knowing.Here.Feet) > Afar;
    }

    /// <summary>Whoever hurt it a short while ago, if it knows where they are. It keeps in mind where that was, whomever it goes for now.</summary>
    private Seen? Shooter(Knowing knowing)
    {
        if (knowing.Now >= calmAt) return null;
        foreach (Seen other in knowing.Others)
        {
            if (other.Who != hurtBy) continue;
            // They are down, or peace has been made.
            bool over = other.Feeling != Attitude.Hostile || other.Fate != Fate.Alive;
            if (over) calmAt = 0;
            seenAt = over ? null : other.Feet;
            return over ? null : other;
        }
        return null;
    }

    /// <summary>After somebody, and at a run after whoever shot at it, until it is close.</summary>
    private Wish After(Knowing knowing, in Seen foe)
    {
        Wish fight = Looking.Fight(knowing, foe, 1.4f);
        return wasShot && foe.Who == hurtBy && knowing.Now < calmAt && Vector3.Distance(foe.Feet, knowing.Here.Feet) > Close ? fight with { Pace = Charge } : fight;
    }

    /// <summary>To where it last knew whoever hurt it to be. Null once it has been there, or has calmed down.</summary>
    private Wish? WhereTheyWere(Knowing knowing)
    {
        if (knowing.Now >= calmAt || seenAt is not Vector3 last) return null;
        Wish there = Looking.To(knowing, last, wasShot ? Charge : 1, 1.5f);
        if (there.Way != Way.Stay) return there;
        seenAt = null;
        return null;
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
internal sealed class Grazer(HerdSense herd, int place) : IMind, IExplains
{
    public void Explain(Inspected of)
    {
        bool afraid = of.Now < herd.CalmAt;
        of.Add(About.Why, afraid ? $"one of the herd took fright at something by {herd.Threat.X:0} {herd.Threat.Z:0}" : "nothing has frightened the herd, so it grazes");
        if (afraid) of.Add(About.Next, $"they calm down at {of.Time(herd.CalmAt)}");
    }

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
