using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Causeway;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Flying;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Roads;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>
/// The road to walk about on while a wagon goes along it. Take from it, stand in its way, put a log there, shove it, shut the gate
/// before it, shoot its driver, or walk off and lie down for a while: what it has when it arrives is what was left.
/// <para>As the causeway it is the same road with a small fight beside it (docs/far-fights.md).</para>
/// </summary>
internal sealed class WagonScene : IScene
{
    private const double LiesDownFor = 30;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly Color Skin = new(.80f, .62f, .48f, 1), Drives = new(.62f, .45f, .20f, 1), Guards = new(.25f, .32f, .62f, 1), Gunner = new(.62f, .20f, .18f, 1), Clerk = new(.35f, .28f, .42f, 1), Storekeeper = new(.30f, .46f, .30f, 1), Factor = new(.16f, .17f, .22f, 1), Dead = new(.22f, .20f, .20f, 1), Arrow = new(.85f, .80f, .65f, 1);

    private readonly BoxWorld world;
    private readonly RosterThings everyone;
    private readonly double pace;
    private readonly int guards;
    private readonly CausewayStart? causeway;
    private CharacterObstacle[] solid = [];
    private (ulong Doors, Placed? Wagon) solidAt;
    private Vector3 looking = -Vector3.UnitZ;
    private Hotbar? hotbar, own;

    internal WagonScene(Making making, WagonSave? saved = null, double pace = 1, int guards = 2, GateTimes gate = default, CausewayStart? causeway = null)
    {
        (this.pace, this.guards, this.causeway) = (pace, guards, causeway);
        (IEngineContext engine, PlayTime play) = (making.Engine, making.Play);
        world = making.World(causeway?.Boxes ?? WagonMap.Boxes);
        Game = new WagonGame(engine, Session, play, saved, pace, guards, gate, causeway);
        everyone = new RosterThings(Game.Ledger, Game.Roster, Game.Player, WagonGame.Lying, (who, _) => new Thing(Game.NameOf(who), ThingKind.Someone, default, default));
        Hotbar = saved?.Hotbar ?? new([new("rest", Much: LiesDownFor), new(Game.Note is null ? "shoot" : "follow")]);
        OwnCommands = saved?.OwnCommands;
        play.Takes("your attack", () => Game.Attacking);
        play.Takes("your arrow", () => Game.ArrowFlies, canAct: true);
        play.Holds("ground that is loading", () => Loads);
        Spot start = Game.Roster.Where(Game.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal WagonGame Game { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Game.Walkable;
    public WalkGrid Grid => Game.Grid;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => Game.Overlays(engine);
    public Inspector? Inspector => Game.Inspector;
    public string PlaceAt(Vector3 feet) => PlayersPlace;
    public HourCame PassTo(double hour) => Game.PassTo(hour);
    public BodySize? BodyOf(ActorId who) => WagonGame.Person;
    public string PlayersPlace => Game.Roster.StandingOf(Game.Player).Place;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public (Uses, ActorId)? Usable => (Game.Uses, Game.Player);
    public Contents? Contents => Game.Contents;
    public void Opens(Search search) => Game.Search = search;
    public string About(in Lot lot) => $"weighs {WagonGoods.Weighs(lot.Item) * lot.Count}";
    public string Holds(bool own) => own ? Game.HowFull : "";
    public HotbarState Hotbar { get => hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (this.hotbar, own) = (hotbar, ownCommands);
    public IReadOnlyList<RingLine> OnTheRing => [new("Rest", new("rest", Much: LiesDownFor)), Game.Note is null ? new("Shoot", new("shoot")) : new("Who knows of it", new("follow"))];
    public bool Loads => Game.WaitsForGround;
    public void Meanwhile() => Game.Meanwhile();
    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => Game.MovesPlayer = to;
    public string? Held => Game.Ledger.FateOf(Game.Player) == Fate.Down ? "You are down, and can only look. Rest, and you will wake at the depot days later." : null;
    private WagonSave Save() => Game.Save() with { Hotbar = Hotbar, OwnCommands = OwnCommands };

    /// <summary>What the player's body meets beside the walls: the gate while it is shut, and the wagon.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            Placed? wagon = Game.Things.TryGet(WagonMap.Wagon, out Usable its) ? its.Placed : null;
            if (solidAt == (Game.Shut.Revision, wagon)) return solid;
            solidAt = (Game.Shut.Revision, wagon);
            List<CharacterObstacle> all = [];
            foreach (SpatialEntityCollider door in Game.Shut.Colliders.Span) Add(door.Entity, door.Min, door.Max);
            if (wagon is { } stands)
                foreach ((Vector3 min, Vector3 max) in stands.AsDoor(its.Actor.Entity.Value).Upright()) Add(its.Actor.Entity.Value, min, max);
            return solid = [.. all];

            void Add(ulong key, Vector3 min, Vector3 max) => all.Add(new CharacterObstacle(key, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), min, max, true, Vector3.Zero, Vector3.Zero));
        }
    }

    /// <summary>Nobody is set down in the wagon or in somebody else, though the ground there would carry them.</summary>
    public Landing Under(Vector3 eyes, BodySize body, float steepest) =>
        Landing.Under(Ground, body, eyes, Stage.Deepest, steepest) is var at && at.Stop == LandingStop.None && !Game.IsFree(Game.Player, at.Feet, body.Radius) ? at with { Stop = LandingStop.NoRoom } : at;

    public string Notice(Func<InputAction, string, string> key) => Game.Note is not null ? NoteWords.Notice(Game, key, Game.Happenings is [.., Happening news] ? Say(news) : "") :
        $"{(Game.Fight is null ? "" : $"{CausewayWords.Of(Game)}\n")}{WagonWords.Of(Game)} The gate is {(Game.GateShut ? "shut" : "open")}. You carry {Game.Carries}. {(Game.Happenings is [.., Happening last] ? Say(last) : "")}\n"
        + $"{key(Scenes.Keys.Use, " uses what you point at: the wagon, a log, the lever by the gate, the store. ")}{key(Scenes.Keys.Pack, " shows what you carry. ")}{key(Scenes.Keys.Rest, " lies down for half a minute. ")}{key(Scenes.Keys.Strike, " strikes. ")}{key(Scenes.Keys.Shoot, " shoots.")} {(Game.Fight is null ? "The guards don't mind anything you do." : "The guards don't mind anything you do. The gunner does.")}";

    public void Look(Vector3 forward) => looking = forward;
    public void Reshape(BodySize player) => Game.Reshape(player);
    public void Step(float seconds, Vector3 playerFeet) => Game.Step(seconds, playerFeet, looking);

    public string Place => Game.Note is null ? Scenes.Keys.Wagon : Scenes.Keys.Note;
    public IReadOnlyList<Key> Keys => Game.Note is null ? Armed : Unarmed;
    private static readonly Key[] Unarmed = [Key.Of(Scenes.Keys.Rest, new Asked("rest"))], Armed = [Key.Of(Scenes.Keys.Strike, new Asked("strike")), Key.Of(Scenes.Keys.Shoot, new Asked("shoot")), .. Unarmed];

    public void Offer(Actions actions)
    {
        // Nobody is hurt on the morning of the note.
        if (Game.Note is not null) actions.Add(new("follow", "Shows who knows what of the store, and from whom.", _ => Game.Tell("followed", Game.NameOf(Game.Player), why: string.Join('\n', Game.Note.Followed()))));
        else actions.Add(Attack("strike", "Strikes with your sword, at someone or straight ahead. Two strokes kill.", WagonGame.Sword));
        if (Game.Note is null) actions.Add(Attack("shoot", "Shoots an arrow, at someone or straight ahead. Whoever it hits dies of it a while later.", WagonGame.Bow));
        actions.Add(new("rest", "Lies down for so many seconds, which pass at once. Without a number it is half a minute.", asked => Game.Rest(asked.Much ?? LiesDownFor))
        {
            Much = new("seconds", 1, 600),
            // An arrow in the air would wait for a step of play, and the hours wouldn't.
            Refuses = _ => Game.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : Game.ArrowFlies ? new(RefusalKind.NotReady, "Your arrow is still in the air.") : StillAtIt,
        });

        PlayerAction Attack(string deed, string says, Attack with) => new(deed, says, asked => Game.Attack(deed, asked.Id is string id ? Game.Called(id) : null))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Game.Called(thing.Id) is ActorId who && Game.Ledger.FateOf(who) != Fate.Dead,
            Unfit = thing => thing.Kind == ThingKind.Someone ? $"{thing.Name} is dead already." : null,
            Reach = with.Reach,
            Takes = "your attack",
            Refuses = _ => Held is string down ? new(RefusalKind.AgainstTheRules, down) : StillAtIt ?? (Game.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : null),
        };
    }

    private Refusal? StillAtIt => Game.Uses.Busy(Game.Player) ? new(RefusalKind.NotReady, "You are still at something else.") : null;

    public void About(List<Thing> things)
    {
        things.AddRange(WagonWords.Places);
        if (Game.Fight is not null) CausewayWords.About(Game, things);
        Game.Things.About(things);
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts)
    {
        Game.Things.Describe(id, facts);
        if (Game.Fight is SmallFight fight) CausewayWords.Describe(fight, id, facts);
    }

    public void Here(List<Fact> facts)
    {
        facts.Add(new Fact("carries", Game.Carries, $"you carry {Game.Carries}"));
        if (Game.Fight is null) facts.Add(new Fact("wagon", (int)(Game.Way?.At(Game.Clock.Now) ?? -1), WagonWords.Of(Game).TrimEnd('.')));
        // Of what is far away the player knows only what they see.
        else CausewayWords.Here(Game, facts);
        if (Held is not null) facts.Add(new Fact("down", true, "you are down"));
    }

    public void HappenedSince(long number, List<Happening> happenings)
    {
        Game.HappenedSince(number, happenings);
        // Each keeps its number, and is nothing that anybody notices.
        for (int i = 0; i < happenings.Count; i++)
            if (Game.Missed(happenings[i])) happenings[i] = new(happenings[i].Number, happenings[i].At, "missed") { Who = "" };
    }
    public string Say(Happening known) => WagonWords.Say(known);
    public long Happened => Game.Happened;

    public void Publish()
    {
        ulong id = 1;
        (Box leaf, float swung) = WagonMap.LeafAt(Game.GateFar);
        world.Draw(id++, leaf, swung);
        world.Draw(id++, WagonMap.Bracket);
        world.Draw(id++, WagonMap.HandleAt(Game.GateShut));
        Load(WagonMap.Bin.Centre with { Y = WagonMap.Bin.Centre.Y + WagonMap.Bin.Size.Y / 2 }, 0, WagonMap.Bin.Size, Game.InTheStore);
        if (Game.Fight is not null) CausewayLook.Draw(Game, (box, turned) => world.Draw(id++, box, turned));
        if (Game.Things.TryGet(WagonMap.Wagon, out Usable wagon)) DrawWagon(wagon.Placed.At, wagon.Placed.Turn);
        // From the ridge the wagon is seen far away too, where it is only on its road.
        else if (Game.Fight is not null && Game.WagonFarAway is { } far) DrawWagon(far.Feet with { Y = 0 }, far.Yaw);

        void DrawWagon(Vector3 at, float yaw)
        {
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X), size = WagonMap.CartSize;
            Draw(new Vector3(0, .65f, 0), new(size.X, .5f, size.Z), WagonMap.Timber);
            Draw(new Vector3(0, .55f, size.Z / 2 + .4f), new(.08f, .08f, .8f), WagonMap.Pale);
            foreach (float side in (ReadOnlySpan<float>)[-1, 1])
                foreach (float end in (ReadOnlySpan<float>)[-1, 1]) Draw(new Vector3(side * .55f, .3f, end * .55f), new(.1f, .6f, .6f), WagonMap.Iron);
            Load(at + Vector3.UnitY * .9f, yaw, size, Game.OnTheWagon);

            void Draw(Vector3 off, Vector3 box, Color color) => world.Draw(id++, new Box(at + aside * off.X + ahead * off.Z + Vector3.UnitY * off.Y, box, color), yaw);
        }
        foreach (string lying in Game.Things.Lying)
            if (Game.Things.TryGet(lying, out Usable one))
            {
                bool log = one.Placed.Shape == WagonMap.LogShape;
                Vector3 size = log ? WagonMap.LogSize : WagonMap.SackSize;
                world.Draw(id++, new Box(one.Placed.At + Vector3.UnitY * (size.Y / 2), size, log ? WagonMap.Pale : WagonMap.Cloth), one.Placed.Turn);
            }
        foreach (ActorId who in Game.Roster.Here)
        {
            if (who == Game.Player) continue;
            Standing one = Game.Roster.StandingOf(who);
            string name = Game.NameOf(who);
            Color color = name == WagonGame.Driver.Name ? Drives : name == SmallFight.Gunner.Name ? Gunner : name == CausewayMap.Clerk ? Clerk : name == ClerksNote.Storekeeper.Name ? Storekeeper : name == ClerksNote.Factor.Name ? Factor : Guards;
            (float wide, float tall) = (one.Body.Radius * 1.5f, one.Body.Height);
            if (one.Fate != Fate.Alive)
            {
                world.Draw(id++, new Box(one.Feet + Vector3.UnitY * .15f, new(wide, .3f, tall), Dead), one.Yaw);
                continue;
            }
            world.Draw(id++, new Box(one.Middle, new(wide, tall, wide), color), one.Yaw);
            // A face, so that it can be seen which way they look.
            world.Draw(id++, new Box(one.Feet + Facing.Forward(one.Yaw) * wide * .5f + Vector3.UnitY * (tall - .15f), new(wide * .6f, .18f, .12f), Skin), one.Yaw);
        }
        foreach (Shot shot in Game.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.05f, .05f, .7f), Arrow), Facing.Yaw(shot.Way));
        world.Publish();

        // A sack for each, in rows of four with room for the next.
        void Load(Vector3 top, float yaw, Vector3 on, ulong many)
        {
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X);
            float step = MathF.Min(on.X, on.Z) / 3;
            for (ulong i = 0; i < many; i++)
                world.Draw(id++, new Box(top + aside * ((i % 3 - 1f) * step) + ahead * ((i / 3 % 4 - 1.5f) * step) + Vector3.UnitY * (.1f + i / 12 * .22f), new(step * .8f, .2f, step * .8f), WagonMap.Grain), yaw);
        }
    }

    public JsonObject Observe()
    {
        Journey? way = Game.Way;
        return new()
        {
            ["now"] = Math.Round(Game.Clock.Now, 3),
            ["wagon"] = way is null ? null : new JsonObject
            {
                ["metres"] = Math.Round(way.At(Game.Clock.Now), 3), ["inPlay"] = way.InPlay, ["held"] = way.Held is { } held ? $"{held.Kind} {held.By}" : null, ["next"] = way.Next,
                ["people"] = new JsonArray([.. way.People.Select(who => (JsonNode)Game.NameOf(who))]),
            },
            ["fight"] = Game.Fight is null ? null : JsonSerializer.SerializeToNode(Game.Fight.Now),
            ["note"] = Game.Note is null ? null : JsonSerializer.SerializeToNode(Game.Note.Now, Plain),
            ["onTheWagon"] = Game.OnTheWagon,
            ["inTheStore"] = Game.InTheStore,
            ["gate"] = Game.GateShut ? "shut" : "open",
            // What lies in each place of the pack.
            ["pack"] = Game.InPlaces,
            ["things"] = JsonSerializer.SerializeToNode(Game.Things.Read()),
            ["people"] = new JsonArray([.. Game.Now().Select(one => (JsonNode)one)]),
            ["happened"] = Game.Happened,
            ["outcome"] = Game.Happenings is [.., Happening last] ? Say(last) : "",
            ["warned"] = new JsonArray([.. Game.Warned.Select(one => (JsonNode)one)]),
        };
    }

    public string Everything() => $"{Observe().ToJsonString()} {JsonSerializer.Serialize(Save(), Plain)}";

    /// <summary>The road from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return making => new WagonScene(making, JsonSerializer.Deserialize<WagonSave>(text, Plain), pace, guards, causeway: causeway);
    }

    public string Written() => JsonSerializer.Serialize(Save(), Plain);

    /// <summary>The gunner's blow comes by the clock and not by an attack, so nothing else tells of it.</summary>
    public void SavesItself(Autosave autosave, Action<string> before) => autosave.NotWhile("a blow", () => Game.Fight?.Now.BlowFalls is not null);

    internal static Func<Making, IScene> From(string text, CausewayStart? causeway = null)
    {
        WagonSave saved = JsonSerializer.Deserialize<WagonSave>(text, Plain)!;
        return making => new WagonScene(making, saved, causeway: causeway);
    }

    public void Dispose() => world.Dispose();
}
