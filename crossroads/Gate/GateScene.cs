using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.WatchGate;

/// <summary>
/// Playable Crossroads scene <c>gate</c> proving <see cref="RustyWorlds.Noticing.Uniforms"/>:
/// two Watch guards at a stone gateway, a chest with coat/cap/sash round a corner out of sight,
/// and a third Watch guard behind an inner wall.
/// </summary>
internal sealed class GateScene : IScene
{
    private const ulong FirstBody = 200_000;

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly PlayTime play;
    private readonly RosterThings everyone;
    private CharacterObstacle[] shut = [];
    private ulong? shutAt;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private Vector3 feet;
    private (string To, string Says) answer;
    private Hotbar? own;

    internal GateScene(Making making, GateSave? saved = null)
    {
        play = making.Play;
        world = making.World(GateMap.StaticBoxes);
        bodies = making.Own(new Bodies(making.Engine, world, MoveTable.Read()));
        Game = new GateGame(making.Engine, Session, play, saved);
        everyone = new RosterThings(Game.Ledger, Game.Roster, Game.Player, GateGame.PersonSize, (who, _) => new Thing(Game.NameOf(who), ThingKind.Someone, default, default));
        Hotbar = saved?.Hotbar ?? new([.. new Asked?[4], new("strike")]);
        OwnCommands = saved?.OwnCommands;

        Spot start = Game.Roster.Where(Game.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180f / MathF.PI);
        feet = PlayerFeet;
        Pages = [GatePage()];
    }

    internal GateGame Game { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Game.Ground;
    public WalkGrid Grid => Game.Grid;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.Gate;
    public string PlayersPlace => GateMap.Place;
    public string PlaceAt(Vector3 at) => GateMap.Place;
    public Inspector? Inspector => Game.Inspector;
    public (Uses, ActorId)? Usable => (Game.Uses, Game.Player);
    public Contents? Contents => Game.Contents;
    public Gear? Gear => Game.Gear;
    public IReadOnlyList<string> Wears => Game.WearingLines;
    public bool PackHasPlaces => true;
    public int OfThePack => 4;
    public HotbarState Hotbar { get => Game.Hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Search search) => Game.Search = search;
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (Game.Hotbar, own) = (hotbar, ownCommands);
    public IReadOnlyList<DeveloperPage> Pages { get; }

    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Strike, new Asked("strike"))];
    public IReadOnlyList<RingLine> OnTheRing => [new("Strike", new("strike"))];

    public string Say(in Lot lot) => $"{GateGoods.DisplayName(lot.Item)}{Game.Goods.WearingTag(lot)}";
    public string Call(in Lot lot) => GateGoods.DisplayName(lot.Item);
    public string About(in Lot lot) => GateGoods.DescribeLot(lot);

    public string Notice(Func<InputAction, string, string> key) => Game.ClothesHudLine;

    public string Help(Func<InputAction, string, string> key) =>
        $"A chest with Watch clothes lies round the corner to the west. {key(Scenes.Keys.Use, " searches the chest or talks to a guard. ")}{key(Scenes.Keys.Pack, " opens your pack and worn clothes. ")}{key(Scenes.Keys.Strike, " strikes a guard.")}".Trim();

    public string? CameOf(string action) => action == answer.To ? answer.Says : null;
    public void Look(Vector3 forward) => looking = forward;
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public long Happened => Game.Happened;
    public void HappenedSince(long number, List<Happening> into) => Game.HappenedSince(number, into);
    public string Say(Happening known) => known.Why ?? known.What;

    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (shutAt == Game.Shut.Revision) return shut;
            shutAt = Game.Shut.Revision;
            return shut = Array.ConvertAll(Game.Shut.Colliders.ToArray(),
                door => new CharacterObstacle(door.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), door.Min, door.Max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        feet = playerFeet;
        Game.Step(seconds, playerFeet, Facing.Yaw(looking));
    }

    public void Offer(Actions actions)
    {
        actions.Add(new("strike", "Strikes a guard within reach.", asked => answer = ("strike", Game.Strike(asked.Id, looking)))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Game.ActorByName(thing.Id) is ActorId who && who != Game.Player,
            Reach = 3.2f,
            Refuses = _ => play.HeldBy is string why ? new(RefusalKind.QuestionWaiting, $"The world is held by {why}.") : null,
        });

        actions.Add(new("gate", "Developer commands for the gate: knows, face, clothes-line, tell.", asked =>
        {
            string said = asked.To switch
            {
                "knows" => Game.AllGuardsSummary(),
                "face" => Game.ToggleFace(),
                "clothes-line" => Game.ToggleClothesLine(),
                "tell" => Game.TellInnerGuardNow(),
                _ => "Say 'gate knows', 'gate face', 'gate clothes-line', or 'gate tell'.",
            };
            answer = ("gate", said);
        })
        {
            Plain = true,
            WhileHeld = true,
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = static () => ["knows", "face", "clothes-line", "tell"],
        });
    }

    public void About(List<Thing> things)
    {
        Game.Things.About(things);
        everyone.About(things);
        things.Add(new Thing(GateGame.CornerName, ThingKind.Place, GateMap.CornerSpot, new(1.2f, 1.8f)));
        things.Add(new Thing(GateGame.GatewayName, ThingKind.Place, GateMap.GateFrontSpot, new(1.2f, 1.8f)));
        things.Add(new Thing(GateGame.InnerYardName, ThingKind.Place, GateMap.InnerYardSpot, new(1f, 1.8f)));
        things.Add(new Thing(GateGame.ArchwayName, ThingKind.Place, GateMap.ArchwaySpot, new(1.2f, 1.8f)));
    }

    public void Describe(string id, List<Fact> facts)
    {
        if (id == GateGame.ChestName)
        {
            facts.Add(new("place", "alcove", "stands round the corner out of the guards' sight"));
            return;
        }
        if (id == GateGame.CornerName)
        {
            facts.Add(new("place", "corner", "leads round the side wall out of the guards' sight"));
            return;
        }
        if (id == GateGame.ArchwayName)
        {
            facts.Add(new("place", "archway", "leads past the inner wall to the inner post"));
            return;
        }
        if (id is GateGame.GatewayName or GateGame.InnerYardName)
        {
            facts.Add(new("gate", Game.GateOpen ? "open" : "shut", Game.GateOpen ? "the gate stands open" : "the gate is shut"));
            return;
        }
        if (Game.ActorByName(id) is ActorId guard && guard != Game.Player)
        {
            Attitude attitude = Game.Sides.Of(guard, Game.Player);
            facts.Add(new("attitude", attitude.ToString().ToLowerInvariant(), attitude == Attitude.Hostile ? "is hostile" : attitude == Attitude.Friendly ? "is friendly" : "watches closely"));
        }
    }

    public void Here(List<Fact> facts)
    {
        string wearing = Game.Uniforms.WearingAsLine(GateGame.PlayerName) ?? "nothing of any side";
        facts.Add(new("wearing", wearing, $"your clothes show {wearing}"));
        facts.Add(new("gate", Game.GateOpen ? "open" : "shut", Game.GateOpen ? "the gate is open" : "the gate is shut"));
    }

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? feet;

        // Gate portcullis (rises cleanly when open)
        Box gateBox = Game.GateOpen
            ? GateMap.GateLeafBox with { Centre = GateMap.GateLeafBox.Centre + GateMap.GateRaised }
            : GateMap.GateLeafBox;
        world.Draw(id++, gateBox);

        // Chest round the corner
        world.Draw(id++, GateMap.ChestBox);
        world.Draw(id++, GateMap.ChestTrim);

        // Three Watch guards drawn with real animated guard bodies + subtle badge / hostile cue
        foreach (ActorId guard in Game.Guards)
        {
            Standing one = Game.Roster.StandingOf(guard);
            float headYaw = Game.HeadYawOf(guard);
            Move move = Game.IsFlinching(guard) ? Move.Flinch
                : Game.IsRunningMessenger(guard) ? Move.Walk
                : Game.IsHostileToPlayer(guard) ? Move.Ready
                : Move.Stand;
            if (!bodies.Show(FirstBody + guard.Value, "guard", move, one.Feet, one.Yaw, Game.Played, headYaw))
            {
                world.Draw(id++, new Box(one.Middle, new(.55f, 1.75f, .55f), GateMap.WatchBlue), one.Yaw);
            }
            // Subtle red alert marker above head only when openly hostile
            if (Game.IsHostileToPlayer(guard))
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * 2.05f, new(.24f, .24f, .24f), GateMap.HostileRed), one.Yaw);
        }

        world.Publish();
    }

    public JsonObject Observe() => Game.Observe();
    public string Everything() => $"{Game.Played:R} {Observe().ToJsonString()}";

    public string Written() => JsonSerializer.Serialize(Game.Save(Hotbar, OwnCommands), AsJson.Whole);

    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return making => new GateScene(making, JsonSerializer.Deserialize<GateSave>(text, AsJson.Whole));
    }

    internal static Func<Making, IScene> From(string text)
    {
        GateSave saved = JsonSerializer.Deserialize<GateSave>(text, AsJson.Whole)
            ?? throw new JsonException("The gate save was empty.");
        return making => new GateScene(making, saved);
    }

    public void Dispose() { }

    private DeveloperPage GatePage() => new("gate", "The gate", page =>
    {
        string clothes = PageLines.Command("words.do", "gate clothes-line");
        string face = PageLines.Command("words.do", "gate face");
        page.Switch("Show clothes line", Game.ShowClothesLine, clothes, clothes,
            "Shows one short line on screen saying what your clothes show (never what guards believe).");
        page.Switch("Guards know your face", Game.GuardsKnowFace, face, face,
            "Whoever knows your face knows you in any coat.");
        page.Button("Guard Two tells Guard Three", PageLines.Command("words.do", "gate tell"),
            "Passes what the outer guard knows to the inner guard right away.",
            Game.ToldInner ? "Guard Three has already been told." : null);
        page.Under("What your clothes show");
        page.Says(Game.Uniforms.WearingAsLine(GateGame.PlayerName) ?? "Nothing of any side");
        page.Says($"Gate: {(Game.GateOpen ? "open" : "shut")}");
        page.Under("What each guard knows");
        foreach (string guard in GateGame.GuardNames) page.Says(Game.GuardSummary(guard));
    });
}
