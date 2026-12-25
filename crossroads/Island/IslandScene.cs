using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// An island made from a number, to walk all over. Its land is made while the world waits, which takes a second or two, and the ground
/// loads about the player as they go. One wades through a river and swims in a lake or the sea. A dog comes along, and another
/// number is another island.
/// </summary>
internal sealed class IslandScene : IScene
{
    /// <summary>The first island, unless another is asked for, and the largest number there is.</summary>
    internal const ulong First = 1, Last = 999_999;

    private const float WideAs = 1;

    /// <summary>The grid keeps so much ground about the player, and is derived again after so many metres. Hills rise a good deal within that.</summary>
    private static readonly GridReach Reach = new(Across: 32, Below: 22, Above: 24, Slack: 16, MoveDistance: 8);

    /// <summary>A place has to be this much nearer than the one they know of before it is the nearest to them, so that a walk there ends.</summary>
    private const float MuchNearer = .6f, LooksAgainAfter = 2;

    private static readonly Color Fur = Color.FromSrgb(.55f, .40f, .24f), Muzzle = Color.FromSrgb(.30f, .22f, .15f);

    private readonly IEngineContext engine;
    private readonly PlayTime play;
    private readonly BoxWorld world;
    private readonly DeepWater deep = new();
    // The next island while it is made, with how long that took, and the one there is.
    private Task<(IslandLand Land, TimeSpan Took)>? making;
    private IslandGround? ground;
    private WalkGrid? grid;
    private IslandDog? dog;
    private Action<Vector3, float>? setDown;
    private Vector3 feet, lookedFrom;
    private float yaw;
    // Whether they are still on their way to an island, and whether they swam in the last step.
    private bool arriving, swims;
    private ulong step;
    private (string Name, Vector3 At)[] nearest = [];

    internal IslandScene(IEngineContext engine, PlayTime play, ulong seed = First)
    {
        (this.engine, this.play) = (engine, play);
        world = new BoxWorld(engine, [], sky: new DaySky(engine));
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        play.Holds("the ground that is loading", () => Loads);
        Make(seed);
    }

    /// <summary>The island one is on or on the way to, by its number, and how long it took to make.</summary>
    internal ulong Seed { get; private set; }
    internal TimeSpan MadeIn { get; private set; }

    /// <summary>The island one stands on, or null while it is made.</summary>
    internal IslandLand? Land => arriving ? null : ground?.Land;
    internal IslandDog? Dog => dog;
    internal bool IsDrawn => ground is { IsDrawn: true };

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid? Grid => arriving ? null : grid;
    public Vector3 PlayerFeet => feet;
    public float PlayerYawDegrees => 0;
    public float DrawnTo => 9000;
    public IFarWay? FarWay => Land?.Ways;
    public bool Loads { get; private set; }

    /// <summary>Nobody sees further by words than the ground is sure to have loaded, whatever machine it is played on.</summary>
    public float Farthest => 42;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => setDown = to;

    private void Make(ulong seed)
    {
        Seed = seed;
        (Loads, arriving) = (true, true);
        making = Task.Run(() =>
        {
            Stopwatch watch = Stopwatch.StartNew();
            return (IslandLand.Make(seed), watch.Elapsed);
        });
    }

    public void Meanwhile()
    {
        if (making is not null)
        {
            if (!making.IsCompleted) return;
            (IslandLand land, MadeIn) = making.GetAwaiter().GetResult();
            making = null;
            Leave();
            ground = new IslandGround(engine, Session, land);
            feet = land.Start;
        }
        ground!.Follow(feet);
        // Whoever comes here sees the whole of it at once. As they walk on, it is enough that the ground carries.
        Loads = !ground.Carries(feet) || arriving && !ground.IsDrawn;
        if (arriving && !Loads) Arrive(ground.Land);
    }

    /// <summary>The ground carries now, so whoever comes here can be set down on it.</summary>
    private void Arrive(IslandLand land)
    {
        arriving = swims = false;
        // Whatever they looked at while they waited, this is the view from here.
        yaw = land.StartYaw;
        deep.Land = land;
        // Another island is other ground, and a grid of its own tells the player's map so.
        grid = world.WaysOf(1, WideAs, deep);
        grid.Derive(Reach, feet);
        dog = new IslandDog(Ground, grid);
        dog.Place(feet, yaw);
        LookRound(always: true);
        setDown?.Invoke(feet, yaw);
    }

    private void Leave()
    {
        grid?.Clear();
        ground?.Dispose();
        (grid, dog, ground, nearest) = (null, null, null, []);
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        step++;
        feet = playerFeet;
        // Whoever plays in words gets the same game each time, and so never a grid that is a little late.
        if (grid!.Left(Reach, feet)) grid.Derive(Reach, feet, deferred: !play.Waits);
        grid.Update();
        dog!.Step(seconds, feet, yaw, swims, step);
        LookRound();
    }

    public void Look(Vector3 forward) => yaw = Facing.Yaw(forward, yaw);

    /// <summary>
    /// One wades as deep as to the chest and swims from there on, with the head above the water. The Engine floats the body in a box
    /// of water, and one that has sunk no deeper than that stands on the bottom again.
    /// </summary>
    public CharacterMovementRequest Water(Vector3 feet)
    {
        const float speed = 2.6f, pickUp = 9, drag = 2.5f, sinksTo = .8f, wide = 2;
        if (Land is not IslandLand land) return default;
        double level = land.Level(feet.X, feet.Z);
        swims = level - land.Height(feet.X, feet.Z) > IslandLand.Wades && feet.Y < level;
        return !swims ? default : new CharacterMovementRequest(CharacterMovementMode.Swimming, 0, speed, pickUp, drag,
            new(feet.X - wide, feet.Y - 50, feet.Z - wide), new(feet.X + wide, (float)level, feet.Z + wide), GravityScale: 1, Buoyancy: 1 / sinksTo, ClimbReach: 0);
    }

    /// <summary>Finds the nearest coast, lake and river again once they have walked a little.</summary>
    private void LookRound(bool always = false)
    {
        if (Land is not IslandLand land || !always && Vector3.Distance(feet, lookedFrom) < LooksAgainAfter) return;
        lookedFrom = feet;
        List<(string, Vector3)> found = [];
        foreach ((string name, Vector3[] spots) in ((string, Vector3[])[])[("river", land.Places.Rivers), ("lake", land.Places.Lakes), ("coast", land.Places.Coast)])
        {
            if (IslandPlaces.Nearest(spots, feet) is not Vector3 spot) continue;
            int known = Array.FindIndex(nearest, one => one.Name == name);
            if (known >= 0 && Off(spot) > Off(nearest[known].At) * MuchNearer) spot = nearest[known].At;
            found.Add((name, spot));
        }
        nearest = [.. found];
    }

    private float Off(Vector3 at) => Vector2.Distance(new(at.X, at.Z), new(feet.X, feet.Z));

    public void Offer(Actions actions) =>
        actions.Add(new("island", $"Takes you to another island, by its number up to {Last}. Each number is another one, and always the same. Without a number it is the next.", asked => Make(Meant(asked)))
        {
            Plain = true, Much = new("number", 1, Last),
            Refuses = asked => Loads ? new(RefusalKind.NotReady, "You are still on your way to one.")
                : asked.Much is double much && much != Math.Floor(much) ? new(RefusalKind.AgainstTheRules, "The islands have whole numbers.") : null,
        });

    private ulong Meant(Asked asked) => asked.Much is double much ? (ulong)much : Seed % Last + 1;

    public string Place => Scenes.Keys.Island;
    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.AnotherIsland, new Asked("island"))];
    public string? CameOf(string action) => action == "island" ? $"You are on island {Seed} now." : null;

    /// <summary>The player has a map in their head: they know where the nearest water of each kind is, and what they have seen on another island they don't see here.</summary>
    public void About(List<Thing> things)
    {
        if (Land is null) return;
        things.Add(new Thing("dog", ThingKind.Someone, dog!.Feet, IslandDog.Body) { Place = Called, InCompany = true });
        foreach ((string name, Vector3 at) in nearest) things.Add(new Thing(name, ThingKind.Place, at, new(.5f, .5f)) { Place = Called, OnMap = true });
    }

    private string Called => $"island {Seed}";
    public Vector3? BeginningOf(string place) => Land is not null && place == Called ? Vector3.Zero : null;

    public void Here(List<Fact> facts)
    {
        if (Land is not IslandLand land) return;
        string country = land.Country(feet.X, feet.Z);
        facts.Add(new("island", Seed, $"you are on island {Seed}"));
        facts.Add(new("country", country, $"you are {country}"));
        double deep = land.Depth(feet.X, feet.Z);
        facts.Add(new("water", swims ? "swimming" : deep > .05 ? "wading" : "none", swims ? "you swim" : deep > .05 ? $"you wade, {deep:0.0} m deep" : ""));
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        if (Land is null) return $"Island {Seed} is being made.";
        List<Fact> facts = [];
        Here(facts);
        string about = string.Join(", ", facts.Where(fact => fact.Words.Length > 0).Select(fact => fact.Words));
        string near = string.Join(", ", nearest.Select(one => $"{one.Name} {Far(Off(one.At))} {Bearing.WindOf(Facing.Yaw(one.At - feet))}"));
        return $"{char.ToUpperInvariant(about[0])}{about[1..]}. {near}. {key(Scenes.Keys.AnotherIsland, ": another island.")}".TrimEnd();
    }

    private static string Far(float metres) => metres < 1000 ? FormattableString.Invariant($"{metres:0} m") : FormattableString.Invariant($"{metres / 1000:0.0} km");

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["island"] = Seed, ["loads"] = Loads };
        if (Land is not IslandLand land) return seen;
        seen["country"] = land.Country(feet.X, feet.Z);
        seen["deep"] = Math.Round(land.Depth(feet.X, feet.Z), 2);
        seen["swims"] = swims;
        seen["dog"] = $"{dog!.Feet}";
        foreach ((string name, Vector3 at) in nearest) seen[name] = $"{at}";
        return seen;
    }

    public string Everything() => $"{Seed} {step} {feet} {swims} {dog?.Feet} {dog?.Yaw:R} {grid?.Min} {lookedFrom} {string.Join(' ', nearest)}";

    public void Publish()
    {
        if (Land is not null)
        {
            Vector3 forward = Facing.Forward(dog!.Yaw), at = dog.Feet;
            world.Draw(1, new Box(at + new Vector3(0, .42f, 0), new(.26f, .28f, .72f), Fur), dog.Yaw);
            world.Draw(2, new Box(at + new Vector3(0, .64f, 0) + forward * .42f, new(.2f, .22f, .26f), Fur), dog.Yaw);
            world.Draw(3, new Box(at + new Vector3(0, .60f, 0) + forward * .6f, new(.11f, .11f, .16f), Muzzle), dog.Yaw);
            world.Draw(4, new Box(at + new Vector3(0, .58f, 0) - forward * .42f, new(.06f, .22f, .06f), Fur), dog.Yaw);
            world.Draw(5, new Box(at + new Vector3(0, .14f, 0) + forward * .27f, new(.24f, .28f, .09f), Muzzle), dog.Yaw);
            world.Draw(6, new Box(at + new Vector3(0, .14f, 0) - forward * .27f, new(.24f, .28f, .09f), Muzzle), dog.Yaw);
        }
        world.Publish();
    }

    public void Dispose()
    {
        ground?.Dispose();
        world.Dispose();
    }
}
