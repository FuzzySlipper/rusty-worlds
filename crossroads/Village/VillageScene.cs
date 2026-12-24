using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>
/// The village to walk about in. The mouse strikes and shoots, E deals with whoever is at hand (searches a body, helps
/// someone up, makes peace, asks along, parts), and F rests for six hours. With a raid, raiders are at the gate from the start.
/// </summary>
internal sealed class VillageScene : IScene
{
    private const float LabelHeight = .06f;
    private static readonly Color Dead = new(.22f, .20f, .20f, 1), Striking = new(.95f, .85f, .55f, 1), Skin = new(.80f, .62f, .48f, 1), Arrow = new(.85f, .80f, .65f, 1), Health = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .18f, 1);

    private readonly BoxWorld world;
    private Vector3 looking = -Vector3.UnitZ;

    internal VillageScene(IEngineContext engine, IRuleset ruleset, int raiders = 0)
    {
        world = new BoxWorld(engine, VillageMap.Boxes, new Vector3(0, 9, 12));
        Village = new Village(engine, Session, ruleset);
        if (raiders > 0) Village.Raid(raiders);
    }

    internal Village Village { get; }

    public SpatialSession Session => world.Session;
    public Vector3 PlayerFeet => VillageMap.PlayerStart;
    public float PlayerYawDegrees => 0;
    public bool Held => Village.Ledger.FateOf(Village.Player) != Fate.Alive || Village.Driven != Village.Player;

    public string Notice
    {
        get
        {
            double hour = VillageMap.HourOf(Village.Roster.Now);
            string player = Village.Ledger.FateOf(Village.Player) switch { Fate.Alive => $"{Village.HealthOf(Village.Player):0%}", Fate.Down => "down", _ => "dead: R starts again" };
            return $"{(int)hour:00}:{(int)(hour % 1 * 60):00}, {Village.Rules.Name} rules. You: {player}. {Village.Outcome}\nLeft mouse strikes, right shoots. E: deal with whoever is at hand. F: rest six hours.";
        }
    }

    public void Look(Vector3 forward)
    {
        looking = forward;
        Village.Controls.Hold(Vector3.Zero, forward);
    }

    public void Step(float seconds, Vector3 playerFeet) => Village.Step(seconds, playerFeet, Facing.Yaw(looking));
    public void Strike() => Village.Controls.Press("strike");
    public void Shoot() => Village.Controls.Press("shoot");
    public void Take() => Village.Deal();
    public void Stow() => Village.Rest(6);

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

    public JsonObject Observe() => new()
    {
        ["rules"] = Village.Rules.Name,
        ["hour"] = Math.Round(VillageMap.HourOf(Village.Roster.Now), 2),
        ["said"] = Village.Outcome,
        ["raiders"] = Village.Raiders.Count,
        ["shots"] = Village.Strikes.Shots.Length,
        ["who"] = new JsonArray([.. Village.Roster.Here.Select(who => (who, standing: Village.Roster.StandingOf(who))).Select(one => new JsonObject
        {
            ["name"] = Village.NameOf(one.who),
            ["fate"] = one.standing.Fate.ToString(),
            ["health"] = Math.Round(Village.HealthOf(one.who), 3),
            ["feet"] = new JsonArray(one.standing.Feet.X, one.standing.Feet.Y, one.standing.Feet.Z),
        })]),
    };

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
