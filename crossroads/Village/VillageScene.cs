using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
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
    private static readonly Color Dead = new(.22f, .20f, .20f, 1), Striking = new(.95f, .85f, .55f, 1), Skin = new(.80f, .62f, .48f, 1), Arrow = new(.85f, .80f, .65f, 1), Health = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .18f, 1);

    private readonly BoxWorld world;
    private Vector3 looking = -Vector3.UnitZ;

    // Whether a key for an attack went down since the last step.
    private bool pressed;

    internal VillageScene(IEngineContext engine, PlayTime play, IRuleset ruleset, int raiders = 0)
    {
        world = new BoxWorld(engine, VillageMap.Boxes);
        Village = new Village(engine, Session, ruleset, play);
        if (raiders > 0) Village.Raid(raiders);
        play.Takes("your attack", () => pressed || Village.Attacking);
        play.Takes("your arrow", () => Village.ArrowFlies, canAct: true);
        play.Takes("the way to the town", () => Village.Hours.OnTheWay);
    }

    internal Village Village { get; }

    public SpatialSession Session => world.Session;
    public Vector3 PlayerFeet => VillageMap.PlayerStart;
    public float PlayerYawDegrees => 0;
    public bool Held => Village.Hours.OnTheWay || Village.Ledger.FateOf(Village.Player) != Fate.Alive || Village.Driven != Village.Player;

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
        Village.Step(seconds, playerFeet, Facing.Yaw(looking));
        pressed = false;
    }

    public void Strike() => Press("strike");
    public void Shoot() => Press("shoot");
    public void Take() => Village.Deal();
    public void Stow() => Village.Hours.Rest();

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

    public void Dispose() => world.Dispose();

    private void Press(string deed)
    {
        Village.Controls.Press(deed);
        pressed = true;
    }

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
