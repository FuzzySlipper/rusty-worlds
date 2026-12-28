using System.Numerics;
using Crossroads.Wagon;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Causeway;

/// <summary>What is otherwise than usual when the causeway begins.</summary>
/// <param name="Gun">Whether there is a gun on the hill.</param>
/// <param name="Loads">How many updates ground takes to load that comes near. None, and it is there at once.</param>
/// <param name="Note">Whether it is the morning of the clerk's note instead, with nothing but words in the air (<see cref="ClerksNote"/>).</param>
/// <param name="Storm">How the weather comes on the morning of the downpour (<see cref="Downpour"/>), or null on a morning without any.</param>
/// <param name="From">The hour at which the player comes in, with all that happened before it, or null for the beginning of the morning.</param>
internal sealed record CausewayStart(bool Gun = true, int Loads = 0, bool Note = false, Storm? Storm = null, double? From = null)
{
    internal static readonly CausewayStart OfTheNote = new(Gun: false, Note: true);

    internal RoadPlan Plan => Note ? NoteMap.Plan : Storm is null ? CausewayMap.Plan : DownpourMap.Plan;
    internal Scenes.Box[] Boxes => Note ? NoteMap.Boxes : Storm is null ? CausewayMap.Boxes : DownpourMap.Boxes;
}

/// <summary>The gun is to fire then, at that.</summary>
internal readonly record struct Order(double At, string Target);

/// <summary>A shot in the air. It belongs to neither end: where it is follows from the time.</summary>
/// <param name="Target">What it was meant for.</param>
/// <param name="Left">When it left the gun.</param>
/// <param name="Lands">When it comes down.</param>
internal readonly record struct Shell(string Target, double Left, double Lands);

/// <summary>The store burns.</summary>
/// <param name="Next">When it takes the next grain, if there is any.</param>
/// <param name="Left">How often it still does so before it is out.</param>
internal readonly record struct Blaze(double Next, int Left);

/// <summary>
/// Everything a save has of the fight: what is so, and what comes when. It says nothing of what will come of any of it, and not
/// who decides, because that is always the clock's list.
/// </summary>
internal sealed record FightSave
{
    /// <summary>What the gun is still to do.</summary>
    public IReadOnlyList<Order> Orders { get; init; } = [];
    public bool HasGun { get; init; }

    /// <summary>Whether somebody has put the gun out of action.</summary>
    public bool Broken { get; init; }

    /// <summary>How many shots it has fired.</summary>
    public int Fired { get; init; }
    public IReadOnlyList<Shell> InTheAir { get; init; } = [];

    /// <summary>What shots have come down on, one after another.</summary>
    public IReadOnlyList<string> Hit { get; init; } = [];
    public Blaze? Fire { get; init; }
    public ulong Burned { get; init; }

    /// <summary>When the gunner's blow falls on the player, if they are still within reach then.</summary>
    public double? BlowFalls { get; init; }

    /// <summary>When the checkpoint lets everyone through, or null once it does.</summary>
    public double? CheckpointOpens { get; init; }

    /// <summary>When the clerk counts what is in the store, or null once that was.</summary>
    public double? Counts { get; init; }

    /// <summary>What the clerk has written down, and what is on the board at the depot.</summary>
    public ulong? Counted { get; init; }
    public ulong? OnTheBoard { get; init; }
}

/// <summary>
/// A gun with two shots and two orders, the man who serves it, a fire, and a clerk. All of it goes on by the clock's list, whether
/// or not the player is near, and nobody takes any of it over. What is near only gives them hands: the gun they can touch shows
/// what is written here (docs/far-fights.md).
/// </summary>
internal sealed class SmallFight(WagonGame game, CausewayStart start, FightSave? saved)
{
    internal static readonly ActorOrigin Gunner = ActorOrigin.Named("gunner"), Clerk = ActorOrigin.Named(CausewayMap.Clerk);

    /// <summary>How long a shot is in the air, how long the clerk needs to the depot, and how long the player lies who was knocked down, in seconds.</summary>
    internal const double Flies = 10, Walks = 60, Lies = 3 * 24 * 60 * 60;

    /// <summary>How long after the store was hit the fire takes the first grain, and then each, and how many it takes.</summary>
    internal const double EachGrain = 12;
    internal const int Grains = 5;

    /// <summary>How long it takes to put the gun out of action, and how long until the gunner's blow falls after that. How far he reaches, in metres.</summary>
    internal const float Disabling = 2, Swings = 2, Reaches = 3.2f;
    internal const ulong Shots = 2;

    private static readonly Verb Disables = new("disable", "Puts it out of action for good.") { Takes = Verb.AtIt }, Looks = new("search", "Looks what is in it."), Reads = new("read", "Reads what is written on it.");

    internal FightSave Now { get; private set; } = saved ?? new FightSave
    {
        HasGun = start.Gun,
        Orders = start.Gun ? [new(CausewayMap.At(9, 14, 58), CausewayMap.Gatehouse), new(CausewayMap.At(9, 22, 50), WagonMap.Store)] : [],
        CheckpointOpens = start.Note ? null : CausewayMap.At(9, 19, 30),
        Counts = CausewayMap.At(9, 25),
    };

    /// <summary>Everyone is where they begin, and the gun is loaded.</summary>
    internal void Begin()
    {
        if (Now.HasGun)
        {
            game.Contents.Change(CausewayMap.Gun, (edit, its) => edit.Add(its, WagonGoods.Shot.Id, Shots, RustyWorlds.Containers.WhenFull.RefuseAll));
            game.Roster.Send(game.Of(Gunner), Whereabouts.At(CausewayMap.GunnerAt));
        }
        game.Roster.Send(game.Of(Clerk), Whereabouts.At(CausewayMap.ClerkAt));
    }

    // What follows the clock. The game puts each at its place on the list.

    internal Timed Blow => new Due("the gunner's blow", () => Now.BlowFalls, at =>
    {
        Now = Now with { BlowFalls = null };
        if (IsUp(Gunner) && game.Ledger.FateOf(game.Player) == Fate.Alive && FromGunner() <= Reaches) game.Harm.Hurt(game.Player, new Blow(double.PositiveInfinity, "rammer", game.Of(Gunner)));
    });

    internal Timed Checkpoint => new Due("the checkpoint opens", () => Now.CheckpointOpens, at =>
    {
        Now = Now with { CheckpointOpens = null };
        game.Tell("lets through", CausewayMap.Checkpoint, at: at);
        game.Journeys.TryAgain(CausewayMap.Checkpoint);
    });

    internal Timed Gun => new Due("the gun", () => Now.Orders is [Order next, ..] ? next.At : null, at =>
    {
        Order order = Now.Orders[0];
        Now = Now with { Orders = [.. Now.Orders.Skip(1)] };
        // Whether he is alive is asked first: he may have died of something meanwhile that nobody has looked at.
        if (!IsUp(Gunner) || Now.Broken || InTheGun == 0) return;
        game.Contents.Change(CausewayMap.Gun, (edit, its) => edit.Use(its, WagonGoods.Shot.Id, 1));
        Now = Now with { Fired = Now.Fired + 1, InTheAir = [.. Now.InTheAir, new(order.Target, at, at + Flies)] };
        game.Tell("fires", CausewayMap.Gun, at: at, heard: ("a gun fire", CausewayMap.Muzzle));
    });

    internal Timed Shells => new Due("a shot comes down", () => Now.InTheAir is [Shell first, ..] ? first.Lands : null, at =>
    {
        // They all fly equally long, so the first that left is the first to land.
        string on = Now.InTheAir[0].Target;
        Now = Now with { InTheAir = [.. Now.InTheAir.Skip(1)], Hit = [.. Now.Hit, on] };
        game.Tell("struck", on, at: at, heard: ("something heavy come down and break", CausewayMap.AimedAt(on)));
        if (on == WagonMap.Store) Now = Now with { Fire = new(at + EachGrain, Grains) };
    });

    internal Timed Fire => new Due("the fire", () => Now.Fire?.Next, at =>
    {
        ulong took = 0;
        game.Contents.Change(WagonMap.Store, (edit, its) => took = edit.Use(its, WagonGoods.Grain.Id, 1) ? 1ul : 0);
        int left = Now.Fire!.Value.Left - 1;
        Now = Now with { Burned = Now.Burned + took, Fire = left > 0 ? new(at + EachGrain, left) : null };
        if (took > 0) game.Tell("burns", WagonMap.Store, at: at);
        if (left == 0) game.Tell("burnt out", WagonMap.Store, at: at);
    });

    /// <summary>The rain is too hard for it.</summary>
    internal void PutOut(double at)
    {
        Now = Now with { Fire = null };
        game.Tell("put out", WagonMap.Store, at: at);
    }

    internal Timed Count => new Due("the count", () => Now.Counts, at =>
    {
        Now = Now with { Counts = null };
        if (!IsUp(Clerk)) return;
        Now = Now with { Counted = game.InTheStore };
        Happening count = game.Tell("counts", WagonMap.Store, CausewayMap.Clerk, much: Now.Counted, at: at);
        game.Note?.Counted(count);
        game.Journeys.SetOut(CausewayMap.Clerk, CausewayMap.Walk, CausewayMap.Walk.Length / Walks, game.Of(Clerk));
    });

    /// <summary>Whether they live, once whatever time has done to them has happened.</summary>
    internal bool IsUp(ActorOrigin who)
    {
        ActorId one = game.Of(who);
        if (game.Ledger.FateOf(one) == Fate.Alive) game.Roster.Visit(one).Dispose();
        return game.Ledger.FateOf(one) == Fate.Alive;
    }

    private float FromGunner() => Vector2.Distance(Flat(CausewayMap.GunnerAt.Feet), Flat(game.Roster.StandingOf(game.Player).Feet));
    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);

    /// <summary>How many shots are in the gun, wherever that is.</summary>
    internal ulong InTheGun => Now.HasGun ? game.Holds(CausewayMap.Gun, WagonGoods.Shot) : 0;

    // What the player can lay hands on. The gun comes and goes with the ground of the hill, and has nothing of its own but its place.

    internal void SeeToThings()
    {
        if (Now.HasGun) game.ComesWithItsGround(CausewayMap.Gun, CausewayMap.GunBox, gun => gun
            .Give(new Scenes.OneUse(new(Disables, "Put it out of action") { Takes = Disabling }, _ =>
            {
                Now = Now with { Broken = true };
                return null;
            }) { WhyNot = () => Now.Broken ? "It is out of action already." : null })
            .Give(new HoldsThings(game.Contents) { Look = new(Looks, "Look what is in it"), LookEmpty = new(Looks, "Look what is in it (nothing)"), TakesIn = false }));
        game.ComesWithItsGround(CausewayMap.Board, CausewayMap.BoardBox, board => board.Give(new Scenes.OneUse(new(Reads, "Read what is on it"), _ => null)));
    }

    /// <summary>Whether somebody holds something up that is about to come down. Only the gunner does, with his rammer.</summary>
    internal bool IsLifting(string who) => Now.BlowFalls is not null && who == Gunner.Name;

    /// <summary>The player has used something. Whoever lays hands on the gun has its gunner after them, if they don't get away.</summary>
    internal void Told(in Used used)
    {
        if (used is { Thing: CausewayMap.Gun, How: UsedHow.Done, Verb.Name: not "search" } && IsUp(Gunner)) Now = Now with { BlowFalls = Now.BlowFalls ?? game.Clock.Now + Swings };
    }

    // The clerk on the way to the depot.

    /// <summary>Whether the clerk may pass the checkpoint or the gate, which is asked for the wagon in the same way.</summary>
    internal bool MayPassCheckpoint => Now.CheckpointOpens is null;

    /// <summary>The clerk, or anybody else on a way of their own, is stopped by the player in the way and by nothing else, and goes on when they have gone.</summary>
    internal Rolled Walk(Journey walks, double from, double to)
    {
        Spot next = walks.SpotAt(to);
        Standing you = game.Roster.StandingOf(game.Player);
        if (Vector2.Distance(Flat(next.Feet), Flat(you.Feet)) < you.Body.Radius * 2 && Vector2.Distance(Flat(next.Feet), Flat(you.Feet)) < Vector2.Distance(Flat(walks.SpotAt(from).Feet), Flat(you.Feet)))
            return Rolled.StoppedBy(game.NameOf(game.Player), from);
        game.Roster.Walk(walks.People[0], game.OnTheFloor(next.Feet), next.Yaw);
        return Rolled.There;
    }

    internal void Arrived(double at)
    {
        Now = Now with { OnTheBoard = Now.Counted };
        game.Tell("on the board", CausewayMap.Board, CausewayMap.Clerk, much: Now.Counted, at: at);
        game.Note?.OnTheBoard(at);
    }
}
