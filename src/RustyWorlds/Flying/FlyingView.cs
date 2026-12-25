using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace RustyWorlds.Flying;

/// <summary>What a view that flies about in a game asks of it.</summary>
public interface IFlownOver
{
    /// <summary>Where the player's eyes are and which way they look, for that is where the view lifts off.</summary>
    (Vector3 Eyes, LookState Look) Player { get; }

    /// <summary>
    /// How high the ground lies under a point, however far down that is, or null where there is none. The view stays above it. It is
    /// asked at every update while the view flies.
    /// </summary>
    float? GroundUnder(Vector3 eyes);

    /// <summary>
    /// Sets the player down on the ground under a point, looking this way, at once or as soon as the ground there has loaded. The game
    /// calls <see cref="FlyingView.Return"/> when they stand there.
    /// </summary>
    /// <returns>Why they can't stand there, in a sentence for the player, or null.</returns>
    string? SetDown(Vector3 eyes, LookState look);
}

/// <summary>How a view flies.</summary>
public sealed record FlyingTuning
{
    /// <summary>The speeds to choose from, in metres a second, from the slowest to the fastest.</summary>
    public IReadOnlyList<float> Speeds { get; init; } = [4, 7, 12, 20, 35, 60, 100, 170, 300, 500];

    /// <summary>How far above the ground it stays, in metres.</summary>
    public float Above { get; init; } = .4f;
}

/// <summary>
/// A view that leaves the player and flies about by itself, for looking a place over: where one looks, at a speed one chooses, through
/// walls, and on real time, so that it goes on flying while the world is paused. The player stays where they are and nothing in the
/// game knows of it. It can set them down under it.
/// <para>
/// The game draws from <see cref="Pose"/> while <see cref="IsUp"/>, and has ground that is only drawn load about <see cref="Eyes"/>.
/// What is solid stays about the player.
/// </para>
/// </summary>
/// <param name="over">The game it flies in.</param>
/// <param name="tuning">How it flies. Null is as <see cref="FlyingTuning"/> has it.</param>
public sealed class FlyingView(IFlownOver over, FlyingTuning? tuning = null)
{
    /// <summary>An update that took longer counts as this long, in seconds, so that a moment's halt throws nobody across the land.</summary>
    private const float LongestUpdate = .1f;

    /// <summary>From how high up the ground is looked for under a spot that is given without a height, in metres.</summary>
    private const float Highest = 5000;

    private readonly FlyingTuning tuning = tuning ?? new();
    private int chosen;

    /// <summary>Whether it has left the player.</summary>
    public bool IsUp { get; private set; }

    public Vector3 Eyes { get; private set; }
    public LookState Look { get; private set; }

    /// <summary>How fast it flies, in metres a second. It is kept from one flight to the next.</summary>
    public float Speed => tuning.Speeds[chosen];

    /// <summary>
    /// Whether it keeps its height as it flies ahead and back, wherever it looks, for looking down on the land from one height. It rises
    /// only where the ground does. It is kept from one flight to the next too.
    /// </summary>
    public bool Level { get; set; }

    /// <summary>How far it is above the ground, or null where there is none.</summary>
    public float? Above => over.GroundUnder(Eyes) is float ground ? Eyes.Y - ground : null;

    /// <summary>Why the player couldn't be set down when that was last asked for, or null. It goes once the view moves on.</summary>
    public string? WhyNot { get; private set; }

    /// <summary>Which way it looks, one metre long.</summary>
    public Vector3 Forward
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(Look.PitchRadians);
            return new Vector3(MathF.Sin(Look.YawRadians) * cos, sin, -MathF.Cos(Look.YawRadians) * cos);
        }
    }

    /// <summary>Where the camera is.</summary>
    public CameraPose Pose => new(Eyes, float.RadiansToDegrees(Look.PitchRadians), float.RadiansToDegrees(Look.YawRadians));

    /// <summary>
    /// Leaves the player from where their eyes are. One that is up stays where it is. When the game takes the player to another place
    /// meanwhile, have it <see cref="Return"/> and lift again there.
    /// </summary>
    public void Lift()
    {
        if (IsUp) return;
        (Eyes, Look) = over.Player;
        (IsUp, WhyNot) = (true, null);
    }

    /// <summary>The player looks with their own eyes again, from where they stand.</summary>
    public void Return() => (IsUp, WhyNot) = (false, null);

    /// <summary>Goes so many metres above the ground at a spot, looking this way, from wherever it is.</summary>
    public void GoOver(float x, float z, float above, LookState look)
    {
        Eyes = new Vector3(x, (over.GroundUnder(new(x, Highest, z)) ?? 0) + MathF.Max(above, tuning.Above), z);
        Look = look;
        (IsUp, WhyNot) = (true, null);
    }

    /// <summary>Flies so many speeds faster, or slower.</summary>
    public void Faster(int by) => chosen = Math.Clamp(chosen + by, 0, tuning.Speeds.Count - 1);

    /// <summary>Has it fly as near to this speed as there is one, in metres a second. A game chooses it for each place, by how wide that is.</summary>
    public void Choose(float speed)
    {
        chosen = 0;
        while (chosen + 1 < tuning.Speeds.Count && MathF.Abs(tuning.Speeds[chosen + 1] - speed) < MathF.Abs(tuning.Speeds[chosen] - speed)) chosen++;
    }

    /// <summary>
    /// Turns and flies as the player asks: ahead and back the way it looks or on the <see cref="Level"/>, aside, and straight up and down
    /// with the keys for jumping and crouching. Call it at every update with what <see cref="FpsInput.Consume"/> gave, and give the
    /// player's body none of it.
    /// </summary>
    /// <param name="input">Whose look speeds it turns by.</param>
    /// <param name="frame">What the player did.</param>
    /// <param name="seconds">How long the update was in real time (<see cref="ProductUpdateFacts.HostElapsedSeconds"/>).</param>
    public void Fly(FpsInput input, in FpsInputFrame frame, float seconds)
    {
        if (!IsUp) return;
        if (frame.PointerDelta != Vector2.Zero || frame.ControllerLookRadians != Vector2.Zero) Look = input.IntegrateLook(Look, frame).After;
        (float sin, float cos) = MathF.SinCos(Look.YawRadians);
        Vector3 way = (Level ? new Vector3(sin, 0, -cos) : Forward) * frame.Movement.Y + new Vector3(cos, 0, sin) * frame.Movement.X;
        if (frame.JumpHeld) way += Vector3.UnitY;
        if (frame.CrouchHeld) way -= Vector3.UnitY;
        // A stick that is pushed halfway flies at half the speed, and two keys at once no faster than one.
        if (way.LengthSquared() > 1) way = Vector3.Normalize(way);
        if (way == Vector3.Zero || seconds <= 0) return;
        WhyNot = null;
        Eyes += way * (Speed * MathF.Min(seconds, LongestUpdate));
        if (over.GroundUnder(Eyes) is float ground && Eyes.Y < ground + tuning.Above) Eyes = Eyes with { Y = ground + tuning.Above };
    }

    /// <summary>Has the player set down on the ground under it. True when they are, or will be once it has loaded; otherwise <see cref="WhyNot"/> says why.</summary>
    public bool SetDown() => IsUp && (WhyNot = over.SetDown(Eyes, Look)) is null;

    /// <summary>The game has moved the origin of its world, and the view stays over the same ground.</summary>
    public void MoveOrigin(Vector3 by) => Eyes += by;
}
