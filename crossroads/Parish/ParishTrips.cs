using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace Crossroads.Parish;

/// <summary>Where the player has yet to be taken. This is saved, and the trip that takes them there isn't.</summary>
/// <param name="Why">"faint" or "journey".</param>
/// <param name="To">The place, by its name in <see cref="ParishMap.Known"/>.</param>
internal sealed record Owed(string Why, string To);

/// <summary>
/// Everything in the parish that takes the player somewhere without their walking there: two doors, a ring that brings them back to a
/// spot, a journey, a faint, a saved game, a developer's command and getting unstuck. They all ask <see cref="Crossings"/>, and each says
/// only where to, whether the world is held, and what follows once they are there.
/// </summary>
/// <param name="player">Whose trips they are.</param>
/// <param name="atlas">The parish's places.</param>
/// <param name="ground">Its pieces of ground.</param>
/// <param name="roster">Who is where.</param>
/// <param name="spots">Where there is room to stand.</param>
/// <param name="played">How many seconds of the parish's own time have passed.</param>
/// <param name="stays">Told why somebody stays where they are who was to go.</param>
internal sealed class ParishTrips(ActorId player, Atlas atlas, ParishGround ground, Roster roster, ClearSpots spots, Func<double> played, Action<string> stays) : ICrossingRules
{
    /// <summary>How many updates it is before someone is taken again who couldn't be.</summary>
    private const int Again = 60;

    /// <summary>
    /// How many seconds the ring takes to bring you back and a journey to begin, if the ground at the other end isn't slower. They are
    /// of the parish's own time, so nobody leaves while the game is paused.
    /// </summary>
    private const double Leaving = 1;
    internal const string Recall = "recall", Journey = "journey", Faint = "faint", Visit = "visit", Unstick = "unstick", Saved = "a saved game";
    private int wait;
    private string? told;

    /// <summary>The one way from place to place. The scene makes it, since it needs these rules.</summary>
    internal Crossings Crossings { get; set; } = null!;

    /// <summary>Who may come through a door after the player, and what holds one shut. The scene makes them too.</summary>
    internal ParishFolk Folk { get; set; } = null!;
    internal ParishDoors Doors { get; set; } = null!;

    internal Owed? Owed { get; set; }

    /// <summary>The spot the ring brings you back to, and how often it still does.</summary>
    internal Spot Anchor { get; set; }
    internal int Charges { get; set; } = 5;

    /// <summary>How many trips have ended, wherever that was.</summary>
    internal int Ended { get; private set; }

    private Trip? begun;

    /// <summary>Whether the player is just being set down after a trip that wasn't through a door. It is for the list of what is told when they come into a place.</summary>
    internal bool SetsDownFarAway => begun is { Through: null } && Crossings.UnderWay is null;

    /// <summary>For a test: why a piece of ground can't be loaded, if it can't.</summary>
    internal Func<Part, string?> Damaged { get; set; } = _ => null;

    /// <summary>Optional crossing party filter and post-move commit hook (for example <see cref="Companions"/>).</summary>
    internal Action<Trip, List<Traveller>>? FilterParty { get; set; }
    internal Action<Trip, IReadOnlyList<Arrival>>? OnMoved { get; set; }

    private Spot Here => roster.Where(player)!.Value;

    /// <summary>One update, whether or not the world goes on.</summary>
    internal void Step()
    {
        if (Crossings.UnderWay is null && --wait <= 0) AskForWhatIsOwed();
        Crossings.Step();
    }

    /// <summary>What an action asks for, by its name, and where to.</summary>
    internal Trip To(string why, string? to = null)
    {
        // Another trip may have been written down by the time this one ends, and that one still has to be made.
        Owed? own = Owed;
        void Done()
        {
            if (ReferenceEquals(Owed, own)) Owed = null;
        }
        return why switch
        {
            Recall => new(why, Anchor) { Then = end => End(end, () => Charges--) },
            Visit => new(why, ParishMap.Marker(to!)) { HoldsWorld = true, Then = end => End(end) },
            Unstick => new(why, Here) { HoldsWorld = true, Then = end => End(end) },
            Saved => new(why, Here) { HoldsWorld = true, Then = end => End(end) },
            // Whether these are done is kept in the save, so that one made on the way knows that they aren't. A journey that comes to
            // nothing is over, and the player can set out again. Someone who fainted has to wake somewhere, so that is tried again.
            Journey => new(why, ParishMap.Marker(to!)) { Then = end => End(end, Done, over: true) },
            Faint => new(why, ParishMap.Marker(to!)) { HoldsWorld = true, Then = end => End(end, Done) },
            _ => throw new ArgumentOutOfRangeException(nameof(why), why, "Nothing in the parish asks for that."),
        };
    }

    /// <summary>Begins a trip that an action asks for. Whether it may be is asked before.</summary>
    internal void Begin(string why, string? to = null)
    {
        Owed? before = Owed;
        if (why is Journey or Faint) Owed = new(why, to!);
        if (Crossings.Ask(To(why, to)) is not string refused) return;
        Owed = before;
        stays(refused);
    }

    private void AskForWhatIsOwed()
    {
        bool away = roster.PresenceOf(player) == Presence.Away;
        // Someone who fainted wakes where they were being taken. Anybody else is first where the save has them.
        if (away && Owed is not { Why: Faint }) Crossings.Ask(To(Saved));
        else if (Owed is Owed now && Crossings.Ask(To(now.Why, now.To)) is string refused)
        {
            Owed = null;
            stays(refused);
        }
    }

    /// <summary>A trip through a door has ended. Nothing depended on it.</summary>
    internal void Ends(in TripEnd end) => End(end, over: true);

    private void End(in TripEnd end, Action? done = null, bool over = false)
    {
        Ended++;
        // The one that replaces it has begun by now.
        if (end.How != TripOutcome.Replaced) begun = null;
        if (end.Arrived || over) done?.Invoke();
        if (end.Arrived) told = null;
        if (end.Arrived || end.How == TripOutcome.Replaced) return;
        wait = Again;
        string why = end.How == TripOutcome.NoRoom ? "There is no room to stand there." : end.Why ?? "";
        // What is tried again and again is told once.
        if (over || why != told) stays(why);
        told = why;
    }

    public string? Refuses(Trip trip) => trip.Why switch
    {
        Recall when Charges == 0 => "The ring is spent.",
        Journey when roster.PresenceOf(player) != Presence.Away && atlas.Ask(ParishMap.Roof, Here) => "You can't set out on a journey from under a roof.",
        _ => null,
    };

    public IGetsReady MakeReady(Trip trip)
    {
        begun = trip;
        double leaves = played() + (trip.HoldsWorld ? 0 : Leaving);
        return new Making(ground, roster, ground.Need(ParishMap.PartOf(atlas, trip.To!.Value)), Damaged, () => played() >= leaves, trip.Through is not null);
    }

    public double? Follows(Trip trip, ActorId who, float far) => Folk.Comes(trip.Through!.Value, who, far);
    public bool GivesUp(ActorId who, double waited) => Folk.GivesUp(who, waited, door => Doors.Bolted && (door == ParishMap.RuinDoor.At || door == ParishMap.WayOut.At));

    public void Party(Trip trip, List<Traveller> along) => FilterParty?.Invoke(trip, along);
    public void Moved(Trip trip, IReadOnlyList<Arrival> arrivals) => OnMoved?.Invoke(trip, arrivals);

    public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => spots.Near(who.Who, near, who.Body, taken);
    public Spot Settles(in Traveller who, in Spot found) => spots.OnFloor(found);

    private sealed class Making(ParishGround ground, Roster roster, ParishGround.Piece piece, Func<Part, string?> damaged, Func<bool> leaves, bool throughDoor) : IGetsReady
    {
        public Readiness Look() => damaged(piece.Part) is string why ? Readiness.Never(why) : ground.GoOn(piece) && leaves() ? Readiness.Ready : Readiness.NotYet;
        public void Arrived()
        {
            ground.Stand(piece, roster, throughDoor);
            // Those who live there, and whoever was left there.
            string place = piece.Part.Zero.Place;
            roster.Belong(place, place == ParishMap.Heath ? ParishFolk.Living : []);
        }

        public void LetGo() => ground.LetGo(piece, roster);
    }
}
