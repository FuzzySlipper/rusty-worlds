using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using RustyWorlds.Weather;

namespace Crossroads.Causeway;

/// <summary>How the rain stands for somebody, or at a place, since the last change or the last look ahead.</summary>
/// <param name="Wet">Whether it rains there as hard as they mind, so that they have gone in.</param>
/// <param name="Since">Up to when it is known that nothing changes for them.</param>
internal readonly record struct Shelter(bool Wet, double Since);

/// <summary>What the scout found at the fork.</summary>
/// <param name="At">When.</param>
/// <param name="Way">Which cart they went after, or null when there was no mark left of any.</param>
/// <param name="Marks">How many marks there still were.</param>
internal sealed record ScoutFound(double At, string? Way, int Marks);

/// <summary>Everything a save has of the downpour's morning. Of the weather it is only what somebody has done to it.</summary>
internal sealed record RainSave
{
    public Storm Storm { get; init; }
    public PushedState? Pushed { get; init; }

    /// <summary>The rain at the depot itself, and then each who minds it, in the order of <see cref="Downpour.Minds"/>.</summary>
    public IReadOnlyList<Shelter> Shelters { get; init; } = [];

    /// <summary>When the factor looks at the sky next, when each cart sets out, and when the scout does. Null once it was, or for good.</summary>
    public double? Looks { get; init; }
    public double? Baker { get; init; }
    public double? Mason { get; init; }
    public double? Scout { get; init; }

    public TracesState? Traces { get; init; }
    public KnowledgeState? Knows { get; init; }
    public ScoutFound? Found { get; init; }

    /// <summary>When lightning split the old tree, or null while it stands.</summary>
    public double? Split { get; init; }

    /// <summary>A cart whose carter was lost on the way, by the carter's name, and where it stands.</summary>
    public IReadOnlyList<(string Carter, Spot At)> Left { get; init; } = [];
}

/// <summary>
/// A downpour over the causeway (docs/weather.md). A storm comes over the horizon, the people of the depot go in as it gets too hard for them, the road
/// gets wet, and the marks of the cart that went before it are gone when a scout looks for them in the sunshine after it.
/// <para>All of it goes by the clock and by one answer to what the weather is, so it is the same with the player in it, far away, or asleep.</para>
/// </summary>
internal sealed class Downpour
{
    internal static readonly ActorOrigin Baker = ActorOrigin.Named("baker"), Mason = ActorOrigin.Named("mason"), Scout = ActorOrigin.Named("scout"),
        Factor = ActorOrigin.Named("factor"), Cook = ActorOrigin.Named("cook"), Porter = ActorOrigin.Named("porter"), Watchman = ActorOrigin.Named("watchman");

    // What there is to know.
    internal const string Sky = "sky", Bread = "bread", WillRain = "rain", StaysDry = "dry", Smelled = "smelled";

    /// <summary>
    /// Who goes in, and from how much rain on, in millimetres an hour: the cook for her fire's sake at the first drops, the factor only when it pours. The watchman
    /// has to stay out in any weather, and isn't on this list.
    /// </summary>
    internal static readonly (ActorOrigin Who, float Minds, Road In)[] Minds = [(Cook, .5f, DownpourMap.CookIn), (Porter, 3, DownpourMap.PorterIn), (Factor, Pours, DownpourMap.FactorIn)];

    /// <summary>From how much on it pours, and puts out a fire. Below the other it is over, for whoever has gone in.</summary>
    internal const float Pours = 6, Over = .3f;

    /// <summary>So many millimetres wash a wheel mark away, and by itself it is gone after so long. Nobody finds one of which less than so much is left.</summary>
    internal const double WashesOut = 2, Lasts = 36 * DownpourSkies.Hour;
    internal const float Found = .15f;

    /// <summary>
    /// Of the lightning about the depot everybody there tells, so many metres off. The old tree is struck by what comes down so near to it, and nothing and nobody else is
    /// ever hit. That is this scene's rule: under other weather, or in another scene, lightning is only there to see and hear.
    /// </summary>
    private const double Told = 2000, Draws = 40;

    /// <summary>A shower that is over sooner sends nobody in, how far ahead the next change is looked for, and how often the factor looks at the sky, in seconds.</summary>
    private const double Shower = 5 * 60, Ahead = 60 * 60, Looks = 30 * 60, Again = 10;

    /// <summary>What the factor sees coming, and what of a front they count as one.</summary>
    private const double Foresees = 3 * DownpourSkies.Hour, Counts = .5;

    /// <summary>So much of a front over a place, and the first drops fall there.</summary>
    private const double Drops = .03;

    private static readonly Spot Nowhere = new(WagonMap.Place, new(0, 0, 500));

    private readonly WagonGame game;
    private readonly PushedFronts fronts;
    private readonly (Shelter Of, int Revision, double Next)[] turns = new (Shelter, int, double)[Minds.Length + 1];
    private RainSave now;

    // The marks as they were when somebody last looked, and the weather where the player was.
    private readonly List<(Trace Trace, float Left)> marks = [];
    private (double At, int Revision) marksAt = (double.NaN, 0);
    private (Vector2 Where, double At, int Revision, Outside? Air) here;
    private (Outside? Of, (double From, double Until)? Is) rain;

    internal Downpour(WagonGame game, IWeatherService engine, Storm storm, RainSave? saved, double since)
    {
        this.game = game;
        double begins = DownpourMap.Plan.Begins;
        now = saved ?? new RainSave
        {
            Storm = storm, Shelters = [.. Enumerable.Repeat(new Shelter(false, begins), Minds.Length + 1)], Looks = CausewayMap.At(9, 15),
            Baker = CausewayMap.At(9, 29, 40), Mason = CausewayMap.At(9, 59, 38), Scout = CausewayMap.At(10, 29, 35),
        };
        fronts = new PushedFronts(DownpourSkies.Of(now.Storm), DownpourSkies.AtOnce);
        if (now.Pushed is { } pushed) fronts.Restore(pushed);
        engine.SetLand(new WeatherLandRequest(0, 0, 1, 0, 0, default));
        engine.SetFair(DownpourSkies.Fair);
        Skies = new Skies(engine, fronts, DownpourSkies.Hour, DownpourSkies.Every) { Measured = 60 };
        Lightning = new Lightning(fronts, DownpourSkies.Strikes, DownpourSkies.Hour);
        this.since = since;
        Traces = new Traces(StillThere);
        if (now.Traces is { } traces) Traces.Restore(traces);
        if (now.Knows is { } knows) Knowledge.Restore(knows);
    }

    internal Skies Skies { get; }
    internal Lightning Lightning { get; }

    // The time by the clock when this was made.
    private readonly double since;

    /// <summary>Counts how often somebody has changed what comes.</summary>
    internal int Changed => fronts.Revision;
    internal Traces Traces { get; }
    internal Knowledge Knowledge { get; } = new(new DownpourWords());
    internal Storm Storm => now.Storm;
    internal ScoutFound? Scouted => now.Found;
    internal bool TreeIsSplit => now.Split is not null;
    internal RainSave Now
    {
        get
        {
            // It holds what the rain has washed away as well, up to that age: it neither asks the weather of all the hours since, nor says who has looked.
            Traces.Forget(game.Clock.Now - Lasts);
            return now with { Pushed = fronts.Read(), Traces = Traces.Read(), Knows = Knowledge.Read(game.Clock.Now) };
        }
    }

    /// <summary>Everyone is where they begin.</summary>
    internal void Begin()
    {
        foreach ((ActorOrigin who, _, Road way) in Minds) game.Roster.Send(game.Of(who), Whereabouts.At(Stands(way.Points[0], north: false)));
        game.Roster.Send(game.Of(Watchman), Whereabouts.At(DownpourMap.WatchmanAt));
        game.Roster.Send(game.Of(Baker), Whereabouts.At(DownpourMap.LeftRoad.At(0)));
        game.Roster.Send(game.Of(Mason), Whereabouts.At(DownpourMap.RightRoad.At(0)));
        game.Roster.Send(game.Of(Scout), Whereabouts.At(DownpourMap.ScoutWay.At(0)));
    }

    // The weather, for whoever asks.

    /// <summary>What it is like where the player is.</summary>
    internal Outside Here
    {
        get
        {
            Vector3 feet = game.Roster.StandingOf(game.Player).Feet;
            // Within a few metres it is the same.
            Vector2 where = new(MathF.Round(feet.X / 8) * 8, MathF.Round(feet.Z / 8) * 8);
            double at = Skies.Moment(game.Clock.Now);
            if (here.Air is null || here.Where != where || here.At != at || here.Revision != fronts.Revision) here = (where, at, fronts.Revision, Skies.At(where.X, where.Y, at));
            return here.Air!;
        }
    }

    /// <summary>
    /// The rain where the player is, as it will come if nobody meddles any further: the one that falls there now, or else the next, or else the last that there
    /// was. Null when none comes there at all.
    /// </summary>
    internal (double From, double Until)? TheRain
    {
        get
        {
            Outside where = Here;
            if (ReferenceEquals(rain.Of, where)) return rain.Is;
            double now = Skies.Moment(game.Clock.Now);
            Stay[] all = [.. Skies.Coming(here.Where.X, here.Where.Y, DownpourMap.Plan.Begins, now + Foresees, Drops).Where(one => one.Front.Kind.Brings.Rain > 0)];
            Stay? next = all.Where(one => one.Until > now).Cast<Stay?>().FirstOrDefault() ?? all.Cast<Stay?>().LastOrDefault();
            rain = (where, next is { } comes ? (comes.From, comes.Until) : null);
            return rain.Is;
        }
    }

    internal Outside AtTheDepot => Skies.At(CausewayMap.Depot.Feet.X, CausewayMap.Depot.Feet.Z, game.Clock.Now);

    /// <summary>Where the storm's middle is, how strong it still is, and which way it goes, or null when there is none.</summary>
    internal (double X, double Z, double Strength, Vector2 Goes)? TheStorm
    {
        get
        {
            double hours = game.Clock.Now / DownpourSkies.Hour;
            if (fronts.Find(DownpourSkies.TheStorm) is not Front storm || storm.Strength(hours) <= 0) return null;
            (double x, double z) = storm.Middle(hours);
            return (x, z, storm.Strength(hours), storm.Goes(hours));
        }
    }

    /// <summary>Somebody at a mast pushes the storm away to the north, from now on and for as long as they do.</summary>
    internal bool Pushed => fronts.Pushes.Any(one => one.Until is null);

    /// <summary>Begins to push, or lets go of it. The storm goes on from where it is by then.</summary>
    internal string Push()
    {
        double hours = game.Clock.Now / DownpourSkies.Hour;
        if (Pushed)
        {
            fronts.Stop("mast", hours);
            game.Tell("lets go");
            return "Nobody pushes the storm any more. It goes on from where it is.";
        }
        foreach (string front in (string[])[DownpourSkies.TheStorm, DownpourSkies.ItsClouds]) fronts.Push(front, hours, DownpourSkies.Away, by: "mast");
        game.Tell("pushes");
        return "Somebody pushes the storm away to the north. Watch it turn.";
    }

    /// <summary>When it is five minutes until the rain gets to the player, or why there is no such time to come.</summary>
    internal (double? At, string? WhyNot) BeforeTheRain
    {
        get
        {
            const double Before = 300;
            double now = game.Clock.Now;
            return TheRain is not { } falls ? (null, "No rain comes here.") : falls.Until <= now ? (null, "The rain is over.") : falls.From <= now ? (null, "It rains already.")
                : falls.From - Before <= now ? (null, "It is about to rain.") : (falls.From - Before, null);
        }
    }

    /// <summary>Why it can't be pushed now, or null.</summary>
    internal string? CantPush => TheStorm is null ? "There is no storm to push." : null;

    /// <summary>What kind of weather it is where the player is. The clouds about the storm bring nothing, and are fine weather.</summary>
    internal string Weather => Here.Fronts.Select(one => one.Front.Kind.Name).FirstOrDefault(name => DownpourSkies.Names.Contains(name)) ?? DownpourSkies.Fine.Name;

    /// <summary>A developer has the weather be of a kind at once. The storm and whatever else was to come is gone by that.</summary>
    internal string? HaveWeather(string kind)
    {
        Vector3 feet = game.Roster.StandingOf(game.Player).Feet;
        fronts.Have(DownpourSkies.AtOnce.Single(one => one.Name == kind), feet.X, feet.Z, game.Clock.Now / DownpourSkies.Hour, DownpourSkies.Stays, DownpourSkies.StaysAbout, "developer");
        return null;
    }

    // What follows the clock.

    internal IEnumerable<Timed> Lines =>
    [
        new Due("the factor looks at the sky", () => now.Looks, Looked),
        new Due("the baker sets out", () => now.Baker, _ => SetsOut(Baker, DownpourMap.LeftRoad, now with { Baker = null })),
        new Due("the mason sets out", () => now.Mason, _ => SetsOut(Mason, DownpourMap.RightRoad, now with { Mason = null })),
        new Due("the scout sets out", () => now.Scout, _ => SetsOut(Scout, DownpourMap.ScoutWay, now with { Scout = null })),
        .. Enumerable.Range(0, Minds.Length + 1).Select(i => new Due(i == 0 ? "the rain" : $"the {Minds[i - 1].Who.Name} and the rain", () => Turns(i), at => Turned(i, at))),
        new Due("rain on the fire", RainsOnTheFire, at => game.Fight!.PutOut(at)),
        Lightning.Line("lightning", Depot.X, Depot.Z, Told, since, Struck),
    ];

    private static Vector3 Depot => CausewayMap.Depot.Feet;

    private void Struck(Strike strike)
    {
        if (HitsTheTree(strike))
        {
            now = now with { Split = strike.At };
            game.Tell("splits", at: strike.At);
        }
        else game.Tell("lightning", with: DownpourWords.Way(strike.X - Depot.X, strike.Z - Depot.Z), much: Math.Round(strike.From(Depot.X, Depot.Z)), at: strike.At);
    }

    private bool HitsTheTree(in Strike strike) => now.Split is null && strike.From(DownpourMap.TreeAt.X, DownpourMap.TreeAt.Z) <= Draws;

    /// <summary>Where a strike comes down for the eye: in the old tree if it is the one that split it, and else where it is.</summary>
    internal Vector3 Meets(in Strike strike) => strike.At == now.Split ? DownpourMap.TreeAt with { Y = 1.5f } : new((float)strike.X, 0, (float)strike.Z);

    /// <summary>Where the player stands.</summary>
    internal Vector3 PlayerAt => game.Roster.StandingOf(game.Player).Feet;

    /// <summary>The last lightning that somebody at a place could see or hear, in the last two minutes, or null.</summary>
    internal Strike? LastSeen(double x, double z, double within)
    {
        List<Strike> all = [];
        Lightning.Between(x, z, within, Math.Max(game.Clock.Now - 120, 0), game.Clock.Now, all);
        return all.Count > 0 ? all[^1] : null;
    }

    /// <summary>When it is some seconds until the old tree is struck, or why there is no such time to come.</summary>
    internal (double? At, string? WhyNot) BeforeTheTree
    {
        get
        {
            const double Before = 10;
            double at = game.Clock.Now;
            if (now.Split is not null) return (null, "The tree is split already.");
            if (tree.Revision != fronts.Revision || !(at >= tree.Since) || at > (tree.Strike?.At ?? tree.Since + Ahead))
                tree = (at, fronts.Revision, Lightning.Next(DownpourMap.TreeAt.X, DownpourMap.TreeAt.Z, Draws, at, at + 6 * DownpourSkies.Hour));
            return tree.Strike is not { } strikes ? (null, "No lightning strikes it any more.") : strikes.At - Before <= at ? (null, "It is about to be struck.") : (strikes.At - Before, null);
        }
    }

    private (double Since, int Revision, Strike? Strike) tree = (double.NaN, 0, null);

    private void SetsOut(ActorOrigin who, Road way, RainSave after)
    {
        now = after;
        if (game.Fight!.IsUp(who)) game.Journeys.SetOut(who.Name, way, WagonGame.Speed / game.Pace, game.Of(who));
    }

    /// <summary>The factor looks west, and says what is coming. It is right as long as nobody meddles, and stays what they said if somebody does.</summary>
    private void Looked(double at)
    {
        now = now with { Looks = at + Looks };
        if (!game.Fight!.IsUp(Factor)) return;
        Vector3 depot = CausewayMap.Depot.Feet;
        Stay? comes = Skies.Coming(depot.X, depot.Z, at, at + Foresees, Counts).Where(one => one.Front.Kind.Brings.Rain > 0).Cast<Stay?>().FirstOrDefault();
        // An answer for "it is raining already" too: then it is until when.
        Account sees = comes is { } rain ? new(Sky, WillRain) { At = Math.Max(rain.From, at), Much = rain.Until } : new(Sky, StaysDry) { At = at, Much = at + Foresees };
        Learned said = Knowledge.Learns(Factor.Name, sees, How.Saw, at);
        game.Tell("foretells", by: Factor.Name, at: at, why: DownpourWords.Foretold(said));
    }

    /// <summary>When the rain next sends somebody in or lets them out again, or the time up to which it is known that it doesn't.</summary>
    private double? Turns(int i)
    {
        Shelter of = now.Shelters[i];
        if (turns[i].Next > 0 && turns[i].Of == of && turns[i].Revision == fronts.Revision) return turns[i].Next;
        Vector3 at = CausewayMap.Depot.Feet;
        double next = Skies.When(at.X, at.Z, of.Since, of.Since + Ahead, air => IsWetFor(i, air) != of.Wet) ?? of.Since + Ahead;
        turns[i] = (of, fronts.Revision, next);
        return next;
    }

    private bool IsWetFor(int i, Outside air) => now.Shelters[i].Wet ? air.Air.Rain >= Over
        : air.Air.Rain >= (i == 0 ? Pours : Minds[i - 1].Minds) && (i == 0 || Skies.Strongest(CausewayMap.Depot.Feet.X, CausewayMap.Depot.Feet.Z, air.At, least: Shower) is not null);

    private void Turned(int i, double at)
    {
        Shelter was = now.Shelters[i];
        bool wet = IsWetFor(i, AtTheDepot);
        // Whoever is still on their way, because somebody kept them, looks again a little later.
        if (i > 0 && wet != was.Wet && game.Journeys.TryGet(Minds[i - 1].Who.Name, out _)) wet = was.Wet;
        now = now with { Shelters = [.. now.Shelters.Select((one, k) => k == i ? new Shelter(wet, at) : one)] };
        if (wet == was.Wet) return;
        if (i == 0)
        {
            game.Tell(wet ? "pours" : "dry again", at: at);
            return;
        }
        (ActorOrigin who, _, Road way) = Minds[i - 1];
        if (!game.Fight!.IsUp(who)) return;
        game.Tell(wet ? "goes in" : "comes out", DownpourMap.Shed, who.Name, at: at);
        game.Journeys.SetOut(who.Name, wet ? way : DownpourMap.Back(way), Hurries, game.Of(who));
    }

    /// <summary>How fast people go in and out, in metres a second.</summary>
    private const double Hurries = 1.8;

    private (double Began, int Revision, double? At) fire = (double.NaN, 0, null);

    private double? RainsOnTheFire()
    {
        if (game.Fight!.Now.Fire is not Blaze blaze) return null;
        double began = blaze.Next - (SmallFight.Grains - blaze.Left + 1) * SmallFight.EachGrain;
        if (fire.Began == began && fire.Revision == fronts.Revision) return fire.At;
        Vector3 at = WagonMap.Bin.Centre;
        fire = (began, fronts.Revision, Skies.When(at.X, at.Z, began, began + (SmallFight.Grains + 1) * SmallFight.EachGrain, air => air.Air.Rain >= Pours));
        return fire.At;
    }

    // The carts, and what they leave on the road.

    /// <summary>What is left of a mark: what has fallen on it since it was made has washed it away, and time wears it down.</summary>
    private float StillThere(Trace trace, double at)
    {
        double? fell = Skies.Fell(trace.Where.Feet.X, trace.Where.Feet.Z, trace.At, at, enough: WashesOut);
        return (float)(Math.Max(0, 1 - (fell ?? WashesOut) / WashesOut) * Math.Max(0, 1 - (at - trace.At) / Lasts));
    }

    /// <summary>The marks there are now, and how much of each.</summary>
    internal IReadOnlyList<(Trace Trace, float Left)> Marks
    {
        get
        {
            double at = Skies.Moment(game.Clock.Now);
            if (marksAt == (at, fronts.Revision)) return marks;
            marksAt = (at, fronts.Revision);
            marks.Clear();
            Traces.Find(game.Clock.Now, marks);
            return marks;
        }
    }

    /// <summary>A cart is at the fork, and takes its road. It is asked once for each, at the moment it comes there, because nobody is ever kept there.</summary>
    internal void Passes(Journey cart, double at)
    {
        string way = cart.Name == Baker.Name ? DownpourMap.Left : DownpourMap.Right;
        Happening took = game.Tell("takes", DownpourMap.Fork, cart.Name, way, at: at);
        Traces.Leaves(way, at, new Spot(WagonMap.Place, DownpourMap.MarksAt(way)), took.Number);
        marksAt = (double.NaN, 0);
        // The wind is from the west, and the scout lies downwind.
        if (cart.Name == Baker.Name) Knowledge.Learns(Scout.Name, new(Bread, Smelled) { At = at, Happening = took.Number }, How.Smelled, at);
    }

    /// <summary>The scout is at the fork. Of the marks that are left they follow those that were made nearest to when they smelled the bread.</summary>
    private void Reads(double at)
    {
        List<(Trace Trace, float Left)> there = [];
        Traces.Find(at, there);
        there.RemoveAll(one => one.Left < Found);
        double? bread = Knowledge.GoesBy(Scout.Name, Bread, at).Goes?.Account.At;
        string? way = there.Count == 0 || bread is null ? null : there.MinBy(one => Math.Abs(one.Trace.At - bread.Value)).Trace.What;
        now = now with { Found = new(at, way, there.Count) };
        game.Tell("reads", DownpourMap.Fork, Scout.Name, way, much: there.Count, at: at);
        if (way is not null) game.Journeys.SetOut(Scout.Name, way == DownpourMap.Left ? DownpourMap.ScoutLeft : DownpourMap.ScoutRight, WagonGame.Speed / game.Pace, game.Of(Scout));
    }

    // Everybody who goes anywhere here goes a way of their own.

    internal static bool IsCart(string who) => who == Baker.Name || who == Mason.Name;
    internal static Road? RoadOf(string name) => Array.Find(DownpourMap.Roads, one => one.Name == name);

    internal void Arrived(Journey journey, double at)
    {
        ActorId who = journey.People[0];
        if (journey.Road.Name == DownpourMap.ScoutWay.Name) Reads(at);
        // They have gone out of the land there is.
        else if (IsCart(journey.Name) || journey.Name == Scout.Name) game.Roster.Send(who, Whereabouts.At(Nowhere));
        else game.Roster.Send(who, Whereabouts.At(Stands(journey.Road.Points[^1], north: now.Shelters[Array.FindIndex(Minds, one => one.Who.Name == journey.Name) + 1].Wet)));
    }

    /// <summary>In the shed they look out at the rain, and out of doors at their work.</summary>
    private static Spot Stands(Vector3 at, bool north) => new(WagonMap.Place, at, north ? 0 : MathF.PI);

    internal void Ended(Journey journey, in Spot stands)
    {
        if (IsCart(journey.Name)) now = now with { Left = [.. now.Left, (journey.Name, stands)] };
    }

    /// <summary>Where somebody's cart is, or null once it has gone out of sight.</summary>
    internal Spot? CartOf(string carter)
    {
        foreach ((string whose, Spot at) in now.Left) if (whose == carter) return at;
        if (game.Journeys.TryGet(carter, out Journey? one)) return WagonGame.Behind(one, one.InPlay ? one.Body : one.At(game.Clock.Now), WagonGame.Trace);
        if ((carter == Baker.Name ? now.Baker : now.Mason) is null && game.Ledger.FateOf(game.Of(ActorOrigin.Named(carter))) == Fate.Alive) return null;
        Spot waits = (carter == Baker.Name ? DownpourMap.LeftRoad : DownpourMap.RightRoad).At(0);
        return waits with { Feet = waits.Feet - Facing.Forward(waits.Yaw) * WagonGame.Trace };
    }

    /// <summary>Everybody here can be asked what they know, and the player knows it from then on.</summary>
    internal void Give(Actor actor, string who)
    {
        if (who == Scout.Name || who == Watchman.Name || IsCart(who) || Array.Exists(Minds, one => one.Who.Name == who)) actor.Give(new OneUse(new(ClerksNote.Asks, $"Ask the {who} about the weather"), _ => null));
    }

    internal string Answer(string who)
    {
        double at = game.Clock.Now;
        foreach (Learned one in Knowledge.Of(who, at)) Knowledge.Hears(game.NameOf(game.Player), who, one.Account, How.Told, at);
        return DownpourWords.Answer(who, Knowledge.Of(who, at), AtTheDepot.Air, at, now.Found);
    }
}
