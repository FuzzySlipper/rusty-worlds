using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Cubes;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Walking;
using Bodies = Crossroads.Bodily.Bodies;
using Standing = RustyWorlds.Actors.Standing;

namespace Crossroads.Market;

/// <summary>
/// The street on market day, with two rows of stalls and a lane between them in which a lamp falls over. One watches how people get past the burning oil, shuts their way round
/// with handcarts, throws a jar of oil of one's own, or walks in a ring of fire, and may save in the middle of it.
/// </summary>
internal sealed class MarketScene : IScene
{
    private const ulong FirstBody = 100_000, FirstFlame = 200_000;
    private const string Attack = "your throw";
    private static readonly Color Timber = new(.42f, .30f, .19f, 1), Red = new(.62f, .20f, .16f, 1), Blue = new(.20f, .32f, .50f, 1), Straw = new(.78f, .66f, .36f, 1), Clay = new(.55f, .30f, .20f, 1),
        Pool = new(.07f, .06f, .05f, 1), Flame = new(.95f, .20f, .02f, 1), Spark = new(1, .52f, .08f, 1), Whole = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .15f, 1);

    /// <summary>Two rows of three stalls. Between them is the lane, four metres wide, and behind each row is a way between it and the houses.</summary>
    private static readonly Box[] Stalls = [.. new[] { -1.75f, .8f, 3.35f }.SelectMany(z => new[] { -2.45f, 2.45f }.Select(x => new Box(new(x, .45f, z), new(.9f, .9f, 2.55f), Timber)))];

    /// <summary>Bales piled up at both ends of the alley along the town's wall, or one would walk round behind the houses.</summary>
    private static readonly Box[] Bales = [new(new(-6.1f, .7f, -5.1f), new(1, 1.4f, 1.2f), Straw), new(new(6.1f, .7f, -5.1f), new(1, 1.4f, 1.2f), Straw)];

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly Manners manners = new();
    private readonly RosterThings people;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private CharacterObstacle[] solid = [];
    private ulong solidAt;

    internal MarketScene(Making making, MarketSave? saved = null)
    {
        world = making.World([.. StreetMap.Boxes.Where(static box => box != StreetMap.Barrel && box != StreetMap.Well), .. Shut.Select(static box => box with { HasModel = false }), .. Stalls, .. Bales],
            cubes: new CubeScene(making.Engine, making.Drawn, [.. StreetMap.InCubes.Where(static one => one.Model != "well")], StreetMap.AlsoInCubes));
        bodies = making.Own(new Bodies(making.Engine, world, MoveTable.Read()));
        Game = making.Own(new MarketGame(making.Engine.Spatial, making.Engine.Crowd, Session, (id, parts) =>
        {
            WalkGrid grid = world.WaysOf(id, .25f, parts);
            grid.Derive(new(StreetMap.West, -1, StreetMap.WallZ), new(StreetMap.East, 3, StreetMap.South));
            return grid;
        }, saved));
        PlayerFeet = Game.Roster.StandingOf(Game.Player).Feet;
        PlayerYawDegrees = float.RadiansToDegrees(Game.Roster.StandingOf(Game.Player).Yaw);
        PlayerCrouches = saved?.Crouched ?? false;
        people = new RosterThings(Game.Ledger, Game.Roster, Game.Player, new BodySize(.85f, .3f), (who, _) => new Thing(Game.NameOf(who), ThingKind.Someone, default, default));
        making.Play.Takes(Attack, () => Game.Throwing, canAct: true);
    }

    // Every door of the street is shut.
    private static IEnumerable<Box> Shut => [StreetMap.Gate, StreetMap.Shutter, StreetMap.HouseDoor.Box, StreetMap.ShopDoor.Box, StreetMap.InnDoor.Box, StreetMap.Postern.Box];

    internal MarketGame Game { get; }
    public SpatialSession Session => world.Session;
    public WalkGround Ground => Game.Ground;
    public WalkGrid Grid => Game.Grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public bool PlayerCrouches { get; private set; }
    public string Place => Scenes.Keys.Market;
    public string PlayersPlace => MarketGame.Street;
    public string PlaceAt(Vector3 feet) => MarketGame.Street;
    public BodySize? BodyOf(ActorId who) => Game.Roster.StandingOf(who).Body;
    public Inspector? Inspector => field ??= new(Game.Roster, Game.Ledger, Game.NameOf, static at => $"{at:0} s", () => Game.Player);
    public string? Held => Game.IsUp ? null : "You are down. Start again.";
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
    [
        new PeopleOverlay(Game.Roster, Game.NameOf), new BodiesOverlay(Game.Roster, Game.Strikes), new ZonesOverlay(Game.Zones, Game.Roster, static time => $"{time:0} s"),
        new DoorsOverlay(Game, () => Grid), new GridOverlay(() => Grid, Ground.Barriers), new WaysOverlay(() => [(Game.Ways, Grid)], engine.Spatial, who => Game.NameOf(new(who))),
    ];

    /// <summary>What the player's body meets beside the walls: the handcarts.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (solidAt == Game.Revision) return solid;
            solidAt = Game.Revision;
            return solid = Array.ConvertAll(Game.Shut.Colliders.ToArray(), static one => new CharacterObstacle(one.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), one.Min, one.Max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    public void Look(Vector3 forward) => looking = forward;
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public void Reshape(BodySize player)
    {
        PlayerCrouches = player.Height < new Player.PlayerTuning().Height;
        Game.Roster.Reshape(Game.Player, new Body(player));
    }

    public void Step(float seconds, Vector3 playerFeet) => Game.Step(seconds, playerFeet, looking);

    // A save has everything, including a jar that flies.

    public bool Keeps(string underWay) => underWay == Attack;
    public string Written() => JsonSerializer.Serialize(Game.Save() with { Crouched = PlayerCrouches }, AsJson.Whole);
    public Func<Making, IScene> Kept() => From(Written());
    internal static Func<Making, IScene> From(string text)
    {
        MarketSave saved = JsonSerializer.Deserialize<MarketSave>(text, AsJson.Whole)!;
        return making => new MarketScene(making, saved);
    }

    // What there is to do.

    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Throw, new Asked(MarketGame.Throws))];

    public void Offer(Actions actions)
    {
        actions.Add(new(MarketGame.Throws, "Throws a jar of lamp oil that burns, at something or straight ahead. It breaks where it lands, and the oil burns there for a while.", _ => Game.Throw())
        {
            On = ActsOn.WhatIsSeen, Takes = Attack, Refuses = _ => Game.Throwing ? new(RefusalKind.NotReady, "You are still at your last one.") : null,
        });
        actions.Add(new("carts", "Handcarts shut the way round behind the stalls, or go away again.", _ => Game.HasCarts = !Game.HasCarts));
        actions.Add(new("patient", "People wait until it has burnt out, or have had enough after a few seconds and run through.", _ => Game.Patient = !Game.Patient));
        actions.Add(new("fireproof", "Fire does nothing to you, or hurts you like everybody.", _ => Game.Spared = !Game.Spared));
        actions.Add(new("ring-of-fire", "A ring of fire goes with you for a while. It does nothing to you, and people get out of its way.", _ => Game.GoesWithYou())
        {
            Refuses = _ => Game.HasRing ? new(RefusalKind.NotReady, "You have one about you.") : null,
        });
        actions.Add(new(MarketGame.Waits, "A minute passes at once.", _ => Game.PassAMinute()) { Refuses = _ => Game.NoTime is string why ? new(RefusalKind.NotReady, why) : null });
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("market", "Market day", page =>
    {
        page.Under("Have it burn");
        page.Button("A ring of fire about you", "words.do ring-of-fire", "It goes with you. People get out of its way, and it does nothing to you.", Game.HasRing ? "You have one about you." : null);
        page.Button("A minute passes", $"words.do {MarketGame.Waits}", "All at once. What had less left has burnt out.", Game.NoTime);
        page.Button("All as it was", "words.do restart", "The lamp falls over again after a few seconds.");
        page.Under("How they get past");
        page.Switch("Handcarts shut the way round", Game.HasCarts, "words.do carts", "words.do carts", "There is only the lane left.");
        page.Switch("They wait until it has burnt out", Game.Patient, "words.do patient", "words.do patient", $"Otherwise they have had enough after {MarketGame.Patience:0} seconds and run through.");
        page.Switch("Fire does nothing to you", Game.Spared, "words.do fireproof", "words.do fireproof");
        page.Under("What burns");
        if (Game.Zones.All.IsEmpty) page.Says("Nothing.");
        foreach (Zone zone in Game.Zones.All) page.Says(Says(zone));
        page.Says(Going);
        page.Says("The overlay \"zones\" draws it in the street, with who is in it and who waits. A save in the middle of it goes on with the same fire.");
    })];
    private IReadOnlyList<DeveloperPage>? pages;

    private string Says(Zone zone) => $"The {zone.Kind.Name}{(zone.With is null ? "" : " about you")}{(zone.By is null ? "" : zone.With is null ? " that you threw" : "")} goes on for {zone.Left(Game.Now):0} s.";

    /// <summary>How many of the twelve do what about it.</summary>
    private string Going
    {
        get
        {
            int burn = Game.Goers.Count(Game.IsBurning), wait = Game.Goers.Count(Game.IsWaiting), dare = Game.Goers.Count(Game.Dares);
            return $"Of the twelve, {Number(burn, "is", "are")} burning, {Number(wait, "is", "are")} waiting before it, and {Number(dare, "has", "have")} had enough of waiting.";
            static string Number(int count, string one, string more) => count switch { 0 => $"none {one}", 1 => $"one {one}", _ => $"{count} {more}" };
        }
    }

    public string Notice(Func<InputAction, string, string> key)
    {
        string you = Game.IsUp ? $"{Health(Game.HealthOf(Game.Player))} of {MarketGame.Whole} health{(Game.IsBurning(Game.Player) ? ", and you are burning" : "")}" : "down";
        string fire = Game.Zones.All.IsEmpty ? Game.Now < MarketGame.SpillsAt ? "A lamp stands in the lane." : "Nothing burns." : $"{string.Join(" ", Game.Zones.All.ToArray().Select(Says))} {Going}";
        return $"You: {you}.\n{fire}";
    }

    public string Help(Func<InputAction, string, string> key) =>
        Game.IsUp ? key(Scenes.Keys.Throw, " throws a jar of burning oil.") : key(Scenes.Keys.Restart, " starts again.");

    private static string Health(double health) => Math.Ceiling(health).ToString("0", CultureInfo.InvariantCulture);

    // What is to be seen.

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? Game.Roster.StandingOf(Game.Player).Feet;
        for (int i = 0; i < Stalls.Length; i++)
        {
            // A roof of cloth on two posts, which nobody runs into, and something for sale.
            Vector3 at = Stalls[i].Centre with { Y = 0 };
            float out_ = MathF.Sign(at.X);
            foreach (float z in new[] { -1.1f, 1.1f }) world.Draw(id++, new Box(at + new Vector3(out_ * .38f, 1.1f, z), new(.08f, 2.2f, .08f), Timber));
            world.Draw(id++, new Box(at + new Vector3(0, 2.2f, 0), new(1.2f, .06f, 2.5f), i % 3 == 0 ? Blue : Red));
            for (int n = 0; n < 4; n++) world.Draw(id++, new Box(at + new Vector3(-out_ * .1f, .98f, -.9f + n * .6f), new(.4f, .16f, .36f), (n + i) % 2 == 0 ? Straw : Clay));
        }
        foreach (Door cart in Game.All)
        {
            Vector3 middle = (cart.Min + cart.Max) / 2, size = cart.Max - cart.Min;
            world.Draw(id++, new Box(middle with { Y = .75f }, new(size.X - .1f, .45f, size.Z - .2f), Timber));
            world.Draw(id++, new Box(middle with { Y = 1.02f }, new(size.X - .4f, .2f, size.Z - .4f), Straw));
            foreach (float x in new[] { -.8f, .8f }) world.Draw(id++, new Box(middle + new Vector3(x, .3f - middle.Y, 0), new(.6f, .6f, size.Z), Clay));
        }
        // The lamp, until it falls.
        if (Game.Now < MarketGame.SpillsAt)
        {
            world.Draw(id++, new Box(MarketGame.LampFalls + Vector3.UnitY * .6f, new(.08f, 1.2f, .08f), Timber));
            world.Draw(id++, new Box(MarketGame.LampFalls + Vector3.UnitY * 1.3f, new(.2f, .25f, .2f), Spark) { Shines = true });
        }
        manners.Begin();
        foreach (ActorId who in Game.Roster.Here)
            if (who != Game.Player && Game.Roster.StandingOf(who) is { Fate: Fate.Alive } its) manners.Sees(who.Value, its.Feet, its.Yaw, Game.IsAtEase(who) ? "market" : null, Game.Now);
        foreach (ActorId who in Game.Roster.Here)
        {
            if (who == Game.Player) continue;
            Standing one = Game.Roster.StandingOf(who);
            bool lies = one.Fate != Fate.Alive;
            (Move does, float? looks) = lies ? (Move.Lie, null) : manners.Of(who.Value, WithPlayer.Nothing, Game.Now);
            if (!bodies.Show(FirstBody + who.Value, Game.NameOf(who), does, one.Feet, lies ? one.Yaw + MathF.PI : one.Yaw, Game.Now, looks, Game.ToGo(who)))
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * (lies ? .15f : .87f), lies ? new(.45f, .3f, 1.75f) : new(.45f, 1.75f, .45f), Clay), one.Yaw);
            if (Game.IsBurning(who)) for (int i = 0; i < 3; i++) Burns(ref id, one.Feet + new Vector3(MathF.Cos(i * 2.1f) * .25f, .3f + i * .35f, MathF.Sin(i * 2.1f) * .25f), (int)who.Value + i, .3f);
            float health = (float)(Game.HealthOf(who) / MarketGame.Whole);
            if (health is > 0 and < 1) world.Draw(id++, new Box(one.Feet + Vector3.UnitY * (one.Body.Height + .2f), new(.7f * health, .06f, .06f), health < .35f ? Low : Whole), Facing.Yaw(looking));
        }
        foreach (ref readonly Shot shot in Game.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.16f, .2f, .16f), Flame) { Shines = true }, (float)Game.Now * 9);
        ulong flame = FirstFlame;
        foreach (Zone zone in Game.Zones.All) Draws(ref flame, zone);
        world.Publish();
    }

    /// <summary>A dark pool with flames all over it, or a ring of them about whoever carries it. They get lower in its last seconds.</summary>
    private void Draws(ref ulong id, Zone zone)
    {
        float radius = zone.Kind.Shape.Radius, high = (float)Math.Clamp((zone.Left(Game.Now) ?? 9) / 4, .25, 1);
        bool ring = zone.With is not null;
        if (!ring) for (int i = 0; i < 4; i++) world.Draw(id++, new Box(zone.At + Vector3.UnitY * .01f, new(radius * 1.8f, .02f, radius * .8f), Pool), i * MathF.PI / 4);
        for (int i = 0; i < (ring ? 22 : 40); i++)
        {
            // Spread evenly over a circle, each always at the same spot.
            float away = ring ? radius : radius * .95f * MathF.Sqrt((i + .5f) / 40), turn = ring ? i * MathF.Tau / 22 : i * 2.4f;
            Burns(ref id, zone.At + new Vector3(MathF.Cos(turn) * away, 0, MathF.Sin(turn) * away), i, (ring ? .5f : .75f) * high);
        }
    }

    private void Burns(ref ulong id, Vector3 foot, int which, float high)
    {
        float now = (float)Game.Now, up = high * (.65f + .35f * MathF.Sin(now * (7 + which % 5) + which * 1.7f));
        world.Draw(id++, new Box(foot + Vector3.UnitY * up / 2, new(.2f, up, .2f), Flame) { Shines = true }, which + now * .7f);
        world.Draw(id++, new Box(foot + Vector3.UnitY * up * .3f, new(.11f, up * .6f, .22f), Spark) { Shines = true }, which + .8f);
    }

    public void Dispose()
    {
        Game.Dispose();
        world.Dispose();
    }

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["now"] = Game.Now };
        foreach (ActorId who in Game.Roster.Here) seen[Game.NameOf(who)] = $"{Game.Roster.StandingOf(who).Feet} {Game.HealthOf(who):0.##} {Game.Ledger.FateOf(who)}{(Game.IsBurning(who) ? " burning" : "")}{(Game.IsWaiting(who) ? " waiting" : "")}{(Game.Dares(who) ? " daring" : "")}";
        seen["jars"] = new JsonArray([.. Game.Strikes.Shots.ToArray().Select(static shot => JsonValue.Create($"{shot.At}"))]);
        seen["burns"] = new JsonArray([.. Game.Zones.All.ToArray().Select(static zone => JsonValue.Create($"{zone.Kind.Name} {zone.At} until {zone.Until:0.###}"))]);
        seen["carts"] = Game.All.Count;
        seen["tried"] = $"{Game.HasCarts} {Game.Patient} {Game.Spared}";
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things)
    {
        for (int i = 0; i < Game.Zones.All.Length; i++)
            if (Game.Zones.All[i] is { With: null } zone) things.Add(new Thing($"fire-{zone.Number}", ThingKind.Something, zone.At, new(.6f, .5f)));
        people.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        foreach (ActorId who in Game.Roster.Here)
        {
            if (Game.NameOf(who) != id) continue;
            double health = Math.Ceiling(Game.HealthOf(who));
            facts.Add(new Fact("health", health, Game.Ledger.FateOf(who) == Fate.Down ? "down" : $"{health} of {MarketGame.Whole} health"));
            if (Game.IsBurning(who)) facts.Add(new Fact("burning", 1, "burning"));
            if (Game.IsWaiting(who)) facts.Add(new Fact("waiting", 1, "waiting before the fire"));
        }
        foreach (Zone zone in Game.Zones.All)
            if (id == $"fire-{zone.Number}") facts.Add(new Fact("left", Math.Round(zone.Left(Game.Now) ?? 0), $"{zone.Kind.Name}, for another {zone.Left(Game.Now):0} s"));
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("health", Math.Ceiling(Game.HealthOf(Game.Player)), $"you have {Health(Game.HealthOf(Game.Player))} of {MarketGame.Whole} health"));
        if (Game.IsBurning(Game.Player)) facts.Add(new Fact("burning", 1, "you are burning"));
    }

    public long Happened => Game.Happenings.Count;
    public void HappenedSince(long number, List<Happening> into) => Game.Happenings.Since(number, into);
    public string Say(Happening known) => known.What switch
    {
        "lamp" => "The lamp falls over, and its oil burns in the lane.",
        "jar" => "A jar breaks, and the oil burns.",
        "burns" => $"{Named(known.Who)} {(known.Who == "player" ? "catch" : "catches")} fire.",
        "dares" => $"{known.Who} has had enough of waiting and runs through.",
        "burnt-out" => "A fire has burnt out.",
        _ => known.What,
    };

    private static string Named(string? who) => who == "player" ? "You" : who ?? "Somebody";
}
