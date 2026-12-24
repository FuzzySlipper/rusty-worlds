using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>
/// The village to walk about in. The mouse strikes and shoots, E deals with whoever is at hand (searches a body, helps
/// someone up, makes peace, asks along, parts), and F rests: until morning at night, six hours by day, and the rest of it once
/// something has broken it off. With nobody at hand, E hires a room at the inn's door for a coin, and at the gateway it sets out
/// for the town and back. With a raid, raiders are at the gate from the start.
/// </summary>
internal sealed class VillageScene : IScene
{
    private const float LabelHeight = .06f;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly Color Dead = new(.22f, .20f, .20f, 1), Striking = new(.95f, .85f, .55f, 1), Skin = new(.80f, .62f, .48f, 1), Arrow = new(.85f, .80f, .65f, 1), Health = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .18f, 1);

    private readonly BoxWorld world;
    private readonly RosterThings everyone;
    private Vector3 looking = -Vector3.UnitZ;

    // Whether a key for an attack went down since the last step.
    private bool pressed;

    // The attack asked for in this step, and whom it was meant for when they were named.
    private (string Deed, Attack With)? asks;
    private (ActorId Who, string Name)? meant;

    // What the player can do here, for the key that asks for whichever of three things there is to do.
    private Actions? offered;

    internal VillageScene(IEngineContext engine, PlayTime play, IRuleset ruleset, int raiders = 0, VillageSave? saved = null)
    {
        world = new BoxWorld(engine, VillageMap.Boxes);
        Village = new Village(engine, Session, ruleset, play, saved);
        everyone = VillageWords.Everyone(Village);
        if (saved is null && raiders > 0) Village.Raid(raiders);
        play.Takes("your attack", () => pressed || Village.Attacking);
        play.Takes("your arrow", () => Village.ArrowFlies, canAct: true);
        play.Takes("the way to the town", () => Village.Hours.OnTheWay);
        Spot start = Village.Roster.Where(Village.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal Village Village { get; }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Village.Walkable;
    public WalkGrid Grid => Village.WalkedOn;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string? Held => Village.Hours.OnTheWay ? "You are on the way to the town." : Village.Ledger.FateOf(Village.Player) switch
    {
        Fate.Alive => Village.Driven == Village.Player ? null : "Someone else has the controls.",
        Fate.Down => "You are down. Rest until you can get up.",
        _ => "You are dead.",
    };

    public string? CameOf(string action) => action is "strike" or "shoot" && meant is { } one && Village.Met is ActorId met && met != one.Who ? $"You meant {one.Name}, but someone else was in the way." : null;

    public string Notice
    {
        get
        {
            string player = Village.Ledger.FateOf(Village.Player) switch { Fate.Alive => $"{Village.HealthOf(Village.Player):0%}", Fate.Down => "down", _ => "dead: R starts again" };
            Hours hours = Village.Hours;
            string state = string.Concat(hours.PoisonedUntil is null ? "" : ", poisoned", hours.Cold ? ", cold" : "", hours.Wet.At(hours.Now) > .3 ? ", wet" : "", hours.Hungry ? ", starving" : "");
            string rest = hours.Clock.Passage is { } waits ? $"go on with your {waits.Doing}{(waits.Left is double left ? $", {left / Hours.Hour:0.#} hours left" : "")}" : VillageMap.Night(hours.Now) ? "sleep until morning" : "rest six hours";
            if (hours.OnTheWay) state += $". {hours.Dealings.Road!.Value.At(hours.Now):0.#} of {2 * Dealings.ToTown} km";
            return $"{VillageFacts.TimeOf(hours.Now)}{(Sky.Raining(hours.Now) ? ", rain" : "")}, {Village.Rules.Name} rules. You: {player}{state}. {Village.Outcome}\nLeft mouse strikes, right shoots. E: deal with whoever is at hand. F: {rest}.";
        }
    }

    public void Look(Vector3 forward)
    {
        looking = forward;
        Village.Controls.Hold(Vector3.Zero, forward);
    }

    public void Step(float seconds, Vector3 playerFeet)
    {
        // A key names nobody, so it is meant for whoever the view points at. Whoever is named, the view has turned to them.
        if (asks is { } one) Village.Controls.Press(one.Deed, meant?.Who ?? Village.Strikes.Ahead(Village.Driven, one.With, looking));
        asks = null;
        Village.Step(seconds, playerFeet, Facing.Yaw(looking));
        pressed = false;
    }

    public IReadOnlyList<Key> Keys =>
    [
        Key.Of(PointerButton.Primary, new Asked("strike")),
        Key.Of(KeyboardControl.KeyJ, new Asked("strike")),
        Key.Of(PointerButton.Secondary, new Asked("shoot")),
        Key.Of(KeyboardControl.KeyK, new Asked("shoot")),
        Key.Of(KeyboardControl.KeyE, ["deal", "room", "travel"], () => new Asked(offered!.AtHand(offered.Find("deal")!) is not null ? "deal" : AtTheInn ? "room" : AtTheGateway ? "travel" : "deal")),
        Key.Of(KeyboardControl.KeyF, new Asked("rest")),
    ];

    public void Offer(Actions actions)
    {
        offered = actions;
        Hours hours = Village.Hours;
        actions.Add(Attack("strike", "Strikes with your sword, at someone or straight ahead. It meets whoever you name, if they are still within reach when it falls.", Village.Sword));
        actions.Add(Attack("shoot", "Shoots an arrow, at someone or straight ahead. It meets whoever is first in its way.", Village.Bow));
        actions.Add(new("deal", "Deals with whoever is at hand: searches a body, helps someone up, makes peace, asks them along, or parts from them.", asked => Village.Deal(Village.Called(asked.Id!)!.Value))
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Village.Called(thing.Id) is ActorId who && Village.DealsWith(who),
            Unfit = thing => VillageWords.NoDealing(Village, thing),
            Reach = Village.ArmsLength,
            Nearest = true,
            Refuses = _ => Cant,
        });
        actions.Add(new("room", "Hires a room at the inn for a day, for a coin, at its door.", _ => hours.HireRoom())
        {
            Refuses = _ => Cant ?? (AtTheInn ? Rules(hours.WhyNoRoom) : new(RefusalKind.TooFar, "You have to be at the inn's door.")),
        });
        actions.Add(new("travel", "Sets out for the town and back from the gateway. It takes about a day.", _ => hours.SetOut(0))
        {
            Takes = "the way to the town",
            Refuses = _ => Cant ?? (AtTheGateway ? Rules(hours.WhyNoRest(Hours.Journey)) : new(RefusalKind.TooFar, "You have to be at the gateway.")),
        });
        actions.Add(new("rest", "Rests so many hours. Without hours it goes back to a rest that was broken off, or else lasts six hours by day and until morning at night. When you are down, it lasts until you can get up.",
            asked => _ = asked.Much is double many ? hours.Rest(many) : hours.Rest())
        {
            Much = new("hours", 1, 24),
            Refuses = asked => asked.Much is not null && Village.Ledger.FateOf(Village.Player) == Fate.Down ? new(RefusalKind.AgainstTheRules, "You are down, and lie there until you can get up. Nobody can say beforehand how many hours that is.") { Meant = ["rest"] }
                : Rules(hours.WhyNoRest(asked.Much is null && Village.Ledger.FateOf(Village.Player) == Fate.Down ? Hours.Lies : Hours.Sleep)),
        });

        PlayerAction Attack(string deed, string says, Attack with) => new(deed, says, asked =>
        {
            asks = (deed, with);
            meant = asked.Id is string id && Village.Called(id) is ActorId who ? (who, asked.To!) : null;
            pressed = true;
        })
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Village.Called(thing.Id) is ActorId who && Village.Ledger.FateOf(who) != Fate.Dead,
            Unfit = thing => thing.Kind == ThingKind.Someone ? $"{thing.Name} is dead already." : null,
            Reach = with.Reach,
            Takes = "your attack",
            Refuses = _ => Cant ?? (pressed || Village.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : null),
        };
    }

    private bool AtTheInn => VillageMap.AtTheInn(Feet);
    private bool AtTheGateway => VillageMap.AtTheGateway(Feet);
    private Vector3 Feet => Village.Roster.StandingOf(Village.Player).Feet;
    private Refusal? Cant => Rules(Held);
    private static Refusal? Rules(string? why) => why is null ? null : new(RefusalKind.AgainstTheRules, why);

    public void About(List<Thing> things)
    {
        things.AddRange(VillageWords.Places);
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts) => VillageWords.Describe(Village, id, facts);
    public void Here(List<Fact> facts) => VillageWords.Here(Village, facts);
    public bool Strikes(string id) => Village.Called(id) is ActorId who && Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) && actor.Get<Doing>().Attack is not null;
    public void HappenedSince(long number, List<Happening> happenings) => Village.HappenedSince(number, happenings);
    public string Say(Happening known) => VillageWords.Say(known);

    public void Publish()
    {
        ulong id = 1;
        foreach (ActorId who in Village.Roster.Here)
        {
            if (who == Village.Player || !Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) || actor.Has<OutOfSight>()) continue;
            Standing standing = Village.Roster.StandingOf(who);
            Color color = ColorOf(actor.Get<Side>().Name, actor.Get<Trade>().Kind);
            (float wide, float tall) = (standing.Body.Radius * 1.5f, standing.Body.Height);
            if (standing.Fate != Fate.Alive)
            {
                // Down or dead they lie along the way they faced, and the dead have lost their colour.
                world.Draw(id++, new Box(standing.Feet + Vector3.UnitY * .15f, new(wide, .3f, tall), standing.Fate == Fate.Dead ? Dead : color), standing.Yaw);
                continue;
            }
            bool striking = actor.Get<Doing>() is { Now: Stance.Striking, Attack: Attack attack } doing && doing.Into >= attack.WindUp;
            world.Draw(id++, new Box(standing.Middle, new(wide, tall, wide), striking ? Striking : color), standing.Yaw);
            // A face, so that it can be seen which way they look.
            world.Draw(id++, new Box(standing.Feet + Facing.Forward(standing.Yaw) * wide * .5f + Vector3.UnitY * (tall - .2f), new(wide * .6f, .22f, .12f), Skin), standing.Yaw);
            float health = (float)Village.HealthOf(who);
            if (health < 1) world.Draw(id++, new Box(standing.Feet + Vector3.UnitY * (tall + .2f), new(.7f * health, LabelHeight, LabelHeight), health < .35f ? Low : Health), Facing.Yaw(looking));
        }
        foreach (Shot shot in Village.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.05f, .05f, .7f), Arrow), Facing.Yaw(shot.Way));
        world.Publish();
    }

    public long Happened => Village.Happened;
    public JsonObject Observe() => VillageFacts.Of(Village);
    public string Everything() => $"{Village.Hours.Clock.Played:R} {string.Join('\n', Village.Now())} {JsonSerializer.Serialize(Village.Save(), Plain)}";

    /// <summary>The village from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<IEngineContext, PlayTime, IScene> Kept()
    {
        string text = JsonSerializer.Serialize(Village.Save(), Plain);
        IRuleset ruleset = Village.Rules;
        return (engine, play) => new VillageScene(engine, play, ruleset, saved: JsonSerializer.Deserialize<VillageSave>(text, Plain));
    }

    public void Dispose() => world.Dispose();

    private static Color ColorOf(string side, string kind) => (side, kind) switch
    {
        ("party", _) => new(.25f, .55f, .60f, 1),
        (_, "guard") => new(.25f, .32f, .62f, 1),
        (_, "keeper") => new(.60f, .28f, .50f, 1),
        (_, "cousin") => new(.72f, .50f, .62f, 1),
        (_, "raider") => new(.62f, .16f, .12f, 1),
        (_, "wolf") => new(.38f, .38f, .42f, 1),
        (_, "deer") => new(.58f, .40f, .22f, 1),
        _ => new(.50f, .52f, .34f, 1),
    };
}
