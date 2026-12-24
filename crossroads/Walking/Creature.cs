using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace Crossroads.Walking;

/// <summary>One of the pack: on foot, or flying at a height.</summary>
internal sealed class Creature(ulong id, Vector3 feet, BodySize body, float? flies = null)
{
    internal ulong Id { get; } = id;
    internal string Name { get; } = flies is null ? $"beast-{id % 10 + 1}" : $"bat-{id % 10 + 1}";
    internal BodySize Body { get; } = body;
    internal float? Flies { get; } = flies;
    internal Vector3 Feet { get; set; } = feet;
    internal float Yaw { get; set; } = MathF.PI;
    internal PursuitMemory Memory;
    internal WalkKind Walking { get; set; }
    internal float UntilStrike { get; set; }

    /// <summary>Its turn among those striking the player, if it takes one.</summary>
    internal MeleeTurn? Turn { get; set; }

    internal Walker Walker => new(Id, Feet, Yaw, Body);
}

/// <summary>How the pack's bodies are moved where walking says: the two ways a game may.</summary>
internal interface IMover
{
    void Move(Creature creature, in WalkStep step, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles);
    void MoveOrigin(Vector3 by);

    /// <summary>What it keeps of a body, to the last digit.</summary>
    string Of(Creature creature);
}

/// <summary>Puts each creature where its step ends, but for a step nothing has checked, which only a body that collides may take.</summary>
internal sealed class Placing : IMover
{
    public void Move(Creature creature, in WalkStep step, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles) =>
        (creature.Feet, creature.Yaw) = (step.Kind == WalkKind.Straight ? creature.Feet : step.Feet, step.Yaw);

    public void MoveOrigin(Vector3 by) { }
    public string Of(Creature creature) => "";
}

/// <summary>
/// Pushes each creature toward where its step ends, as a body the Engine's controller moves: it collides with the walls
/// and a shut door, picks up speed and slides to a stop.
/// </summary>
internal sealed class Pushing(IEngineContext engine, SpatialSession session, float pace) : IMover
{
    private readonly Dictionary<ulong, (CharacterMotion Motion, Vector3 Centre)> bodies = [];

    public void Move(Creature creature, in WalkStep step, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles)
    {
        CharacterControllerConfig config = Config(creature.Body);
        Vector3 up = Vector3.UnitY * (creature.Body.Height / 2 + config.Shape.ContactSkin);
        if (step.Kind == WalkKind.SetDown || !bodies.TryGetValue(creature.Id, out (CharacterMotion Motion, Vector3 Centre) body))
        {
            if (step.Kind == WalkKind.SetDown) creature.Feet = step.Feet;
            body = (AtRest(creature.Feet + up), creature.Feet + up);
        }
        Vector3 way = step.Kind is WalkKind.Stay or WalkKind.SetDown ? Vector3.Zero : step.Feet - creature.Feet;
        float across = new Vector2(way.X, way.Z).Length(), most = pace * seconds;
        CharacterControllerCommand command = new(new Vector2(0, MathF.Min(1, across / most)), Facing.Yaw(way, step.Yaw), false, false, false,
            Vector3.Zero, Vector3.Zero, seconds, body.Motion.LastCommandSequence + 1);
        if (creature.Flies is not null)
            command = command with
            {
                Movement = new CharacterMovementRequest(CharacterMovementMode.Flying, Math.Clamp(way.Y / most, -1, 1), pace, pace / seconds, 0, Vector3.Zero, Vector3.Zero, 0, 0, 0),
            };
        CharacterStepReceipt moved = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(session, body.Centre, body.Motion, default,
            obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, config, command));
        bodies[creature.Id] = (moved.Motion, moved.Transform.Translation);
        (creature.Feet, creature.Yaw) = (moved.Transform.Translation - up, step.Yaw);
    }

    public void MoveOrigin(Vector3 by)
    {
        foreach (ulong id in bodies.Keys) bodies[id] = (bodies[id].Motion, bodies[id].Centre + by);
    }

    public string Of(Creature creature) => bodies.TryGetValue(creature.Id, out (CharacterMotion Motion, Vector3 Centre) body) ? $"{body.Centre} {body.Motion.ControlledVelocity} {body.Motion.ExternalVelocity} {body.Motion.Grounded}" : "";

    private CharacterControllerConfig Config(BodySize body)
    {
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        return standard with
        {
            Shape = standard.Shape with { StandingHeight = body.Height, CrouchedHeight = (body.Height + 2 * body.Radius) / 2, Radius = body.Radius },
            Ground = standard.Ground with { ForwardSpeed = pace, BackwardSpeed = pace, StrafeSpeed = pace, Acceleration = 40, Braking = 40 },
        };
    }

    private static CharacterMotion AtRest(Vector3 centre) => new(Vector3.Zero, Vector3.Zero, false, CharacterStance.Standing, 0, 0, 0, false, 0,
        Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, centre.Y, centre.Y, 0, 0);
}
