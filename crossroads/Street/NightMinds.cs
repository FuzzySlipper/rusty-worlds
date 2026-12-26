using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using Doing = Crossroads.Street.Watch.Doing;

namespace Crossroads.Street;

/// <summary>What the watchman is at, for a save.</summary>
internal sealed record Watch(Watch.Doing Does = Watch.Doing.Round, int Next = 1, double Until = 0, double Heeded = -1, Vector3 Spot = default)
{
    internal enum Doing { Round, Listens, Goes, Searches, Chases }
}

/// <summary>When the dog growled last, when it may bark again, when the keeper last woke up at something, when she may cry again, and whether her day has begun.</summary>
internal sealed record Stirred(double Growled = -1, double Barks = 0, double Heeded = -1, double Cries = 0, bool Up = false);

/// <summary>
/// The watchman. He goes his round, stops and turns his head when something makes him uneasy, asks who is there and goes to look. Whoever he sees he comes
/// after, and if he loses them he looks where he last saw them.
/// </summary>
internal sealed class Watchman(Night night) : IMind
{
    /// <summary>How fast he runs, in metres a second. That is a little slower than the player, so that they can get away.</summary>
    internal const float Runs = 2.8f;

    private const float Strolls = .5f, Hurries = .72f;

    /// <summary>Where he goes on his round, and which way he looks there.</summary>
    internal static readonly (Vector3 At, Vector3 Looks)[] Round =
    [
        (new(.2f, 0, -2.6f), new(-1, 0, .4f)), (new(-2.2f, 0, -1.2f), new(-1, 0, 0)), (new(-3, 0, 3.2f), new(0, 0, 1)), (new(-2.4f, 0, 9.2f), new(1, 0, -.2f)), (new(2, 0, 7.4f), new(1, 0, .2f)), (new(3.2f, 0, 2), new(-1, 0, -1)),
    ];

    private bool listens;

    /// <summary>What he is at, in words for whoever can't see him.</summary>
    internal static string Does(Watch watch) => watch.Does switch { Doing.Listens => "stops and listens", Doing.Goes => "comes to look", Doing.Searches => "looks about", Doing.Chases => "comes after you", _ => "goes his round" };

    public override string ToString() => night.Watch.ToString();

    private void Listen(Change change)
    {
        // Somebody has told him where to look.
        if (change is { Watcher: Night.Guard, Learned: { How: How.Told, Account.Where: Spot where } }) night.Watch = night.Watch with { Does = Doing.Goes, Spot = where.Feet, Until = night.Now + 14 };
    }

    public Wish Choose(Knowing knowing)
    {
        if (!listens)
        {
            listens = true;
            night.Changed += Listen;
        }
        (Doing does, int next, double until, double heeded, Vector3 spot) = night.Watch;
        Wish wish = Choose(knowing, ref does, ref next, ref until, ref heeded, ref spot);
        night.Watch = new(does, next, until, heeded, spot);
        return wish;
    }

    private Wish Choose(Knowing knowing, ref Doing does, ref int next, ref double until, ref double heeded, ref Vector3 spot)
    {
        Vector3 here = knowing.Here.Feet;
        double now = night.Now;
        // By day he is off duty, and stands about where he began.
        if (!night.IsNight)
        {
            (does, next) = (Doing.Round, 1);
            return Going.To(knowing, Round[0].At, .3f) is Wish off ? off with { Pace = Strolls } : new Wish(Look: Vector3.UnitZ);
        }
        Aware? upset = night.Upset(Night.Guard);
        if (upset is { Of: Night.Player, How: Awareness.Knows })
        {
            if (does != Doing.Chases) night.Says(Night.Guard, "\"Stop! Stand where you are!\"");
            (does, spot) = (Doing.Chases, upset.Where);
            night.IsWary(now + 60);
            if (!night.CanCatch())
            {
                // He runs to where he sees them, or saw them last, and there he looks on the way he came until he isn't sure any more.
                return Across(here, spot) > .3f ? new Wish(Way.To, spot, Look: spot - here) : new Wish();
            }
            night.Catches();
            (does, next) = (Doing.Round, Nearest(here));
            return new Wish();
        }
        if (does == Doing.Chases) (does, until) = (Doing.Goes, now + 12);
        if (upset is not null && upset.Since > heeded)
        {
            heeded = upset.Since;
            // Something new. While he is on his way already he only goes to the other place.
            if (does is Doing.Round or Doing.Searches)
            {
                (does, until) = (Doing.Listens, now + 1.6);
                night.Says(Night.Guard, upset.Of switch { Night.Dog => "\"What has the dog got?\"", "shutter" => "\"The shutter is open. That isn't right.\"", _ => "\"Who's there?\"" });
            }
        }
        if (upset is not null && does != Doing.Round) spot = upset.Where;
        Vector3 way = (spot - here) with { Y = 0 };
        switch (does)
        {
            case Doing.Listens:
                if (now >= until) (does, until) = (Doing.Goes, now + 12);
                return new Wish(Look: Some(way));
            case Doing.Goes:
                if (way.Length() > 1.3f && now < until) return new Wish(Way.To, spot, Hurries);
                (does, until) = (Doing.Searches, now + 5);
                return new Wish();
            case Doing.Searches when now < until:
                // To one side and to the other.
                return new Wish(Look: Vector3.Transform(Some(way) ?? Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Sin((float)(until - now) * 1.9f) * 1.6f)));
            case Doing.Searches:
                night.Says(Night.Guard, "\"Nothing. Must have been a cat.\"");
                (does, next, until) = (Doing.Round, Nearest(here), 0);
                break;
        }
        (Vector3 to, Vector3 looks) = Round[next];
        if (Going.To(knowing, to, .3f) is Wish on)
        {
            until = now + 2.5;
            return on with { Pace = Strolls };
        }
        if (now >= until) next = (next + 1) % Round.Length;
        return new Wish(Look: looks);
    }

    public void Told(in News news) { }

    private static Vector3? Some(Vector3 way) => way.LengthSquared() > .01f ? way : null;
    private static float Across(Vector3 from, Vector3 to) => Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z));
    private static int Nearest(Vector3 here) => Enumerable.Range(0, Round.Length).MinBy(i => Vector3.Distance(Round[i].At, here));
}

/// <summary>The dog by the inn lies where it is. It growls when something is about, and barks at whoever is near.</summary>
internal sealed class Watchdog(Night night) : IMind
{
    private const float Minds = 9;

    public Wish Choose(Knowing knowing)
    {
        Aware? upset = night.Notices.Of(Night.Dog, Night.Player);
        if (upset is null or { How: Awareness.Unaware }) return new Wish(Look: Vector3.UnitX);
        Vector3 way = (upset.Where - knowing.Here.Feet) with { Y = 0 };
        if (upset.How == Awareness.Uneasy && upset.Since > night.Stirred.Growled)
        {
            night.Stirred = night.Stirred with { Growled = night.Now };
            night.Growls(knowing.Here.Feet);
        }
        else if (upset.How == Awareness.Knows && way.Length() < Minds && night.Now >= night.Stirred.Barks)
        {
            night.Stirred = night.Stirred with { Barks = night.Now + 2.5 };
            night.Barks_(knowing.Here.Feet);
        }
        return new Wish(Look: way.LengthSquared() > .01f ? way : null);
    }

    public void Told(in News news) { }
}

/// <summary>The keeper asleep above her shop. What she hears wakes her, and then she lights a candle and stands at her window for a while. In the morning she does as every day.</summary>
internal sealed class Sleeper(Night night, Rounds day) : IMind
{
    /// <summary>What she is taking from somewhere, as by day.</summary>
    internal Rounds Day => day;

    public override string ToString() => $"{day}";

    public Wish Choose(Knowing knowing)
    {
        if (night.Stirred.Up || night.Street.Hours.ShopHours)
        {
            night.Stirred = night.Stirred with { Up = true };
            return day.Choose(knowing);
        }
        Aware? upset = night.Upset(Night.Keeper);
        if (upset is not null && upset.Since > night.Stirred.Heeded)
        {
            night.Stirred = night.Stirred with { Heeded = upset.Since };
            if (!night.KeeperIsUp) night.Says(Night.Keeper, "\"Is somebody down there?\"");
            night.GetsUp(night.Now + 25);
        }
        if (!night.KeeperIsUp) return Going.To(knowing, StreetMap.InLoft, .3f) ?? new Wish();
        if (Going.To(knowing, StreetMap.AtWindow, .25f) is Wish on) return on;
        if (upset is { Of: Night.Player, How: Awareness.Knows } && night.Now >= night.Stirred.Cries)
        {
            night.Stirred = night.Stirred with { Cries = night.Now + 8 };
            night.GetsUp(night.Now + 25);
            night.Cry(upset);
        }
        Vector3 way = upset is null ? Vector3.UnitX : (upset.Where - knowing.Here.Feet) with { Y = 0 };
        return new Wish(Look: way.LengthSquared() > .01f ? way : Vector3.UnitX);
    }

    public void Told(in News news) => day.Told(news);
}
