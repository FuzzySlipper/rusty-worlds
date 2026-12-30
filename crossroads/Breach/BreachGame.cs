using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Breach;

/// <summary>The gun is to fire then, at that.</summary>
internal sealed record Order(double At, string Site, string Part);

/// <summary>A shot has hit something. What goes on through a door is the same shot.</summary>
internal sealed record Hit(long Shot, string Part, double At);

/// <summary>What is otherwise than usual at the beginning.</summary>
/// <param name="Orders">What the gun is to do.</param>
/// <param name="WagonLeaves">When the wagon sets out, or null if it doesn't.</param>
internal sealed record BreachStart(IReadOnlyList<Order>? Orders = null, double? WagonLeaves = BreachGame.Begins + 5, double? MessengerLeaves = BreachGame.Begins + 5, int Stones = 24, int Shots = 6)
{
    internal static readonly Order[] Usual = [new(BreachGame.Begins + 40, BreachMap.Wall, BreachMap.Stretch), new(BreachGame.Begins + 80, BreachMap.Wall, BreachMap.Stretch)];
}

/// <summary>What a save has of all this, at one moment.</summary>
internal sealed record BreachSave(ClockState Clock, SitesState Sites, LedgerState<object, object> People, IReadOnlyList<JourneyState> Journeys, BreachStock Stock, IReadOnlyList<Order> Orders,
    IReadOnlyList<Hit> Hits, double? WagonLeaves, double? MessengerLeaves, long Happened, IReadOnlyList<Happening> Last, Vector3 Feet, float Yaw);

/// <summary>What there is so much of.</summary>
/// <param name="Stones">In the masons' heap. Each course takes one.</param>
/// <param name="Shots">By the gun.</param>
/// <param name="Grain">In the store, fourteen from each wagon.</param>
/// <param name="Sent">How many wagons have set out.</param>
/// <param name="Through">How many people and wagons have gone through the wall.</param>
/// <param name="Notes">How many messengers have arrived.</param>
internal sealed record BreachStock(int Stones, int Shots, int Grain = 0, int Sent = 0, int Through = 0, int Notes = 0);

/// <summary>
/// A gun that fires at a wall, a messenger and a wagon who wait before it, and two masons who close it again, without any picture. The wall and its porch are two of the
/// <see cref="Sites"/>. A shot in the air and the masons' next course are what goes on with them, and the road asks them whether the wagon gets through. Nothing here is
/// finer near the player, so nothing is handed over. One second of the clock is one second.
/// </summary>
internal sealed class BreachGame : ISiteRules, ITimeRules, IJourneyRules, IActorMaker<object, object>, IRosterRules, IHarmRules
{
    internal const string Shot = "shot", Mends = "mends", Player = "player", Gunner = "gunner", Driver = "driver", Messenger = "messenger", Cart = "wagon";
    internal const string Fires = "fires", Silent = "silent", Struck = "struck", Opens = "opens", Closes = "closes", Mended = "mended", Lost = "lost", Leaves = "leaves", Waits = "waits", Goes = "goes through", Arrives = "arrives", Begin = "begin", Dies = "dies";
    internal static readonly string[] Masons = ["mason-1", "mason-2"];

    internal const double Hour = 3600, Day = 24 * Hour, Begins = 8 * Hour;

    /// <summary>How long a shot is in the air, and how long it needs from the door to the wall behind it.</summary>
    internal const double Flies = 6, GoesOn = .125;

    /// <summary>How many courses there are to a stage of the work, and how long two masons need for one. They work from seven to seven.</summary>
    internal const int Courses = 9;
    internal const double Course = 2 * Hour, From = 7 * Hour, Until = 19 * Hour;
    internal const double WagonSpeed = 1.25, WalkingSpeed = 1.5;
    internal const int Load = 14;

    /// <summary>How far off the player the ground is there, and people on it with it.</summary>
    internal const float Near = 64;
    private static readonly BodySize Person = new(.3f, 1.75f);

    private readonly OngoingKind mends, shot;
    private readonly Ledger<object, object> ledger;
    private double? wagonLeaves, messengerLeaves;

    internal BreachGame(BreachStart? start = null, BreachSave? saved = null)
    {
        start ??= new();
        // What is finished at the moment a shot lands is finished first.
        mends = new(Mends, LaysACourse);
        shot = new(Shot, Lands) { MeetsWhatIsThere = true };
        Sites = new Sites(this, [mends, shot]);
        foreach (SitePlan plan in BreachMap.Plans) Sites.Add(plan);
        Stock = saved?.Stock ?? new(start.Stones, start.Shots);
        Orders = [.. saved?.Orders ?? start.Orders ?? BreachStart.Usual];
        Hits = [.. saved?.Hits ?? []];
        (wagonLeaves, messengerLeaves) = saved is null ? (start.WagonLeaves, start.MessengerLeaves) : (saved.WagonLeaves, saved.MessengerLeaves);
        Feet = saved?.Feet ?? BreachMap.PlayerStart;

        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<object, object>(this);
        if (saved is not null) ledger.Restore(saved.People);
        Roster = new Roster(store, ledger, this, saved?.Clock.Now ?? Begins);
        Harm = new Harm(ledger, Roster, this);
        Journeys = new Journeys(ledger, Roster, this);
        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) Roster.Lived(stretch.To);
                else Roster.Pass(stretch.To);
            }),
            new Due("the messenger leaves", () => messengerLeaves, at =>
            {
                messengerLeaves = null;
                SetOut(Messenger, BreachMap.Path, WalkingSpeed, Messenger, at);
            }),
            new Due("the wagon leaves", () => wagonLeaves, at =>
            {
                wagonLeaves = null;
                Stock = Stock with { Sent = Stock.Sent + 1 };
                SetOut(Cart, BreachMap.Way, WagonSpeed, Driver, at);
            }),
            new Due("the gun", () => Orders is [Order next, ..] ? next.At : null, TheGun),
            new Due("sites", () => Sites.NextAt, Sites.SettleAt),
            new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
            new Every("the masons come", Day, MasonsCome, From),
            new AtAStop("everyone", _ =>
            {
                Roster.Place();
                Journeys.Step(0);
            }),
        ], saved?.Clock ?? new ClockState(Begins));
        if (saved is not null)
        {
            Sites.Restore(saved.Sites);
            Journeys.Restore(saved.Journeys, name => name == BreachMap.Path.Name ? BreachMap.Path : BreachMap.Way);
            Happenings.Restore(saved.Happened, saved.Last);
        }
        else
        {
            Roster.Send(Know(Gunner), Whereabouts.At(new(BreachMap.Place, BreachMap.GunnerAt)));
            for (int i = 0; i < Masons.Length; i++) Roster.Send(Know(Masons[i]), Whereabouts.At(new(BreachMap.Place, BreachMap.MasonsAt[i])));
        }
        Roster.Send(Know(Player), Whereabouts.At(new(BreachMap.Place, Feet, saved?.Yaw ?? 0)));
        Roster.Step(Roster.Now);
    }

    internal Sites Sites { get; }
    internal Clock Clock { get; }
    internal Ledger Ledger => ledger;
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Journeys Journeys { get; }
    internal BreachStock Stock { get; private set; }
    internal List<Order> Orders { get; }
    internal List<Hit> Hits { get; }
    internal Happenings Happenings { get; } = new(kept: 200);
    internal Vector3 Feet { get; private set; }

    /// <summary>Whether the ground by the wall is there, for a scene in which it takes a while to load.</summary>
    internal Func<bool> WallIsThere { get; set; } = () => true;

    internal SitePart Part(string name)
    {
        foreach (Site site in Sites.All)
            foreach (SitePart part in site.Parts)
                if (part.Name == name) return part;
        throw new ArgumentException($"There is no '{name}'.", nameof(name));
    }

    internal BreachSave Save(float yaw = 0) => new(Clock.Read(), Sites.Read(), ledger.Read(), Journeys.Read(), Stock, [.. Orders], [.. Hits], wagonLeaves, messengerLeaves, Happenings.Count, [.. Happenings.Last], Feet, yaw);

    // How time goes by.

    internal void Step(double seconds, Vector3 feet, float yaw = 0)
    {
        Feet = feet;
        Roster.Walk(Know(Player), feet, yaw);
        Journeys.Step(seconds);
        Clock.Step(seconds);
        Roster.Step(Clock.Now);
    }

    /// <summary>So much time passes at once.</summary>
    internal void Pass(double seconds)
    {
        Journeys.BackToTheRoad();
        Clock.Begin("rest", seconds);
        while (Clock.Pass() != Passing.Over) { }
    }

    // The gun.

    private void TheGun(double at)
    {
        Order order = Orders[0];
        Orders.RemoveAt(0);
        if (!IsUp(Gunner) || Stock.Shots == 0)
        {
            Tell(Silent, at, order.Part);
            return;
        }
        Stock = Stock with { Shots = Stock.Shots - 1 };
        Sites.Begin(shot, Part(order.Part), at, at + Flies);
        Tell(Fires, at, order.Part, sound: "a gun fire", where: BreachMap.GunAt);
    }

    /// <summary>The player has the gun fire at something, as soon as it can.</summary>
    internal void Aim(string part)
    {
        Orders.Add(new(Clock.Now, Part(part).Site.Name, part));
        Orders.Sort((one, other) => one.At.CompareTo(other.At));
    }

    internal void Bring(int stones) => Stock = Stock with { Stones = Stock.Stones + stones };
    internal bool WagonIsOut => wagonLeaves is not null || Journeys.TryGet(Cart, out _);
    internal void SendWagon(double? at = null) => wagonLeaves = at ?? Clock.Now;

    /// <summary>A shot comes down. The first number says which shot it was, when it has gone on from something else.</summary>
    private void Lands(Ongoing one, double at)
    {
        SitePart part = one.Part;
        long number = one.Much > 0 ? (long)one.Much : one.Number;
        Hits.Add(new(number, part.Name, at));
        Tell(Struck, at, part.Name, sound: "something heavy hit stone", where: BreachMap.HoleOf(part.Name));
        if (part.Name == BreachMap.Door)
        {
            // It takes the door with it, if there is one, and hits the wall behind that a moment later.
            Sites.Set(part, Left.Gone, at);
            Sites.Begin(shot, Part(BreachMap.Inner), at, at + GoesOn, number);
            return;
        }
        // Straight from the gun it goes right through. After a door it has only half its force left.
        Sites.Set(part, part.Left == Left.Whole ? one.Much > 0 ? Left.Damaged : Left.Through : part.Left == Left.Damaged ? Left.Through : Left.Gone, at);
    }

    // The masons.

    private void MasonsCome(double at)
    {
        if (Hands() == 0 || Stock.Stones == 0 || Orders.Count > 0) return;
        foreach (Ongoing one in Sites.Ongoing) if (one.Kind == mends || one.Kind == shot) return;
        foreach (Site site in Sites.All)
            foreach (SitePart part in site.Parts)
                if (part.Left != Left.Whole)
                {
                    Sites.Begin(mends, part, at, Next(at));
                    Tell(Begin, at, part.Name);
                    return;
                }
    }

    /// <summary>
    /// A course is due. If they have no stone, or something is in the gap, they wait. After so many courses the part is mended by a stage: first so far that no wagon gets
    /// through, and then all of it.
    /// </summary>
    private void LaysACourse(Ongoing one, double at)
    {
        if (Hands() == 0 || Stock.Stones == 0 || IsInTheGap(one.Part, at))
        {
            one.GoesOn(Workday(at, Hands() == 0 || Stock.Stones == 0 ? Hour : 60), one.Much);
            return;
        }
        Stock = Stock with { Stones = Stock.Stones - 1 };
        if (one.Much + 1 < Courses)
        {
            one.GoesOn(Next(at), one.Much + 1);
            return;
        }
        SitePart part = one.Part;
        Left now = part.Left == Left.Gone && part.Name != BreachMap.Door ? Left.Through : Left.Whole;
        Sites.Set(part, now, at);
        if (now != Left.Whole) Sites.Begin(mends, part, at, Next(at));
    }

    /// <summary>When the next course is laid. One of them alone needs twice as long.</summary>
    private double Next(double at) => Workday(at, Course * Masons.Length / Math.Max(1, Hands()));

    /// <summary>When something is done that takes so long. What they don't get done by the evening they begin again in the morning.</summary>
    private static double Workday(double at, double takes)
    {
        double today = Math.Floor(at / Day) * Day;
        return at < today + From ? today + From + takes : at + takes <= today + Until ? at + takes : today + Day + From + takes;
    }

    private int Hands()
    {
        int hands = 0;
        foreach (string mason in Masons) if (IsUp(mason)) hands++;
        return hands;
    }

    private bool IsInTheGap(SitePart part, double at)
    {
        Vector3 hole = BreachMap.HoleOf(part.Name);
        // Also while they rest there.
        if (MathF.Abs(Feet.X - hole.X) < 2.5f && MathF.Abs(Feet.Z - hole.Z) < 1.5f) return true;
        if (part.Name != BreachMap.Stretch) return false;
        foreach (Journey one in Journeys.All)
            if (one.Passed > 0 && one.SpotAt(one.At(at) - (one.Name == Cart ? BreachMap.Trace : 0)).Feet.Z > -1.5f) return true;
        return false;
    }

    // What the sites ask and tell.

    /// <summary>A hole as wide as a door lets a person through, and only where all of it is gone does a wagon fit.</summary>
    public bool Is(SitePart part, string asked) => asked == BreachMap.Wagon ? part.Left == Left.Gone : part.Left >= Left.Through;

    public void Changed(SitePart part, Left was, double moment)
    {
        if (part.Left == Left.Whole) Tell(Mended, moment, part.Name);
    }

    public void Answers(SitePart part, string asked, bool now, double moment)
    {
        Tell(now ? Opens : Closes, moment, part.Name, asked);
        if (now && part.Name == BreachMap.Stretch) Journeys.TryAgain(BreachMap.GateOfTheRoad);
    }

    // The road.

    private void SetOut(string name, Road road, double speed, string who, double at)
    {
        if (!IsUp(who)) return;
        Journeys.SetOut(name, road, speed, Know(who));
        Tell(Leaves, at, name);
    }

    public bool MayPass(Journey journey, Gate gate, double moment)
    {
        bool may = Is(Part(BreachMap.Stretch), journey.Name == Cart ? BreachMap.Wagon : BreachMap.Person);
        if (may) Stock = Stock with { Through = Stock.Through + 1 };
        // Whoever waits there is asked again after each shot, and has said so already.
        if (may || Happenings.Last.LastOrDefault(one => one.Who == journey.Name)?.What != Waits) Tell(may ? Goes : Waits, moment, journey.Name);
        return may;
    }

    /// <summary>Near the player it stops for them, and for nothing else.</summary>
    public Rolled Roll(Journey journey, double from, double to)
    {
        Spot next = journey.SpotAt(to);
        if (IsUnder(journey, to) && !IsUnder(journey, from)) return Rolled.StoppedBy(Player, from);
        Roster.Walk(journey.People[0], next.Feet, next.Yaw);
        return Rolled.There;
    }

    private bool IsUnder(Journey journey, double along)
    {
        Vector3 off = Feet - journey.SpotAt(along).Feet;
        if (new Vector2(off.X, off.Z).Length() < Person.Radius * 2) return true;
        if (journey.Name != Cart) return false;
        Vector3 cart = Feet - journey.SpotAt(along - BreachMap.Trace).Feet;
        return MathF.Abs(cart.X) < BreachMap.CartSize.X / 2 + Person.Radius && MathF.Abs(cart.Z) < BreachMap.CartSize.Z / 2 + Person.Radius;
    }

    public bool StaysInTheWay(Journey journey, string what) => false;
    public Takeover? TakesOver(Journey journey, double moment) => null;

    public void Arrived(Journey journey, double moment)
    {
        Stock = journey.Name == Cart ? Stock with { Grain = Stock.Grain + Load } : Stock with { Notes = Stock.Notes + 1 };
        Tell(Arrives, moment, journey.Name);
    }

    public void Ended(Journey journey, in Spot stands, double moment) => Tell(Lost, moment, journey.Name);

    // The people.

    internal ActorId Know(string who) => ledger.Know(ActorOrigin.Named(who));
    internal bool IsUp(string who) => ledger.FateOf(Know(who)) == Fate.Alive;

    /// <summary>For whoever tries it out: they fall down dead.</summary>
    internal void Kill(string who)
    {
        ActorId one = Know(who);
        using (Roster.Visit(one)) Harm.Hurt(one, Blow.Everything("a fall"));
    }

    private void Tell(string what, double at, string? who = null, string? with = null, string? sound = null, Vector3 where = default) =>
        Happenings.Add(new Happening(0, at, what) { Who = who, With = with, Sound = sound, Where = where, Carries = sound is null ? 0 : 200 });

    public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes)
    {
        StatsComponent numbers = new();
        numbers.AddTrack(Health, new Track(new Stat(10)));
        actor.Add(numbers);
        actor.Add(new Body(Person));
    }

    public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    public Ground GroundAt(in Spot spot) => Vector3.Distance(spot.Feet, Feet) > Near ? Ground.Elsewhere : WallIsThere() ? Ground.Ready : Ground.Loading;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public Spot? Directed(ActorId who, string director, double moment) => Journeys.Where(who, moment);

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => origin.Name == Player;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost) { }
    public void FateChanged(in FateChange change, Actor actor) => Tell(Dies, Clock.Now, ledger.OriginOf(change.Who).Name);
}
