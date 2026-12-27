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
    /// How far one sees from one point toward another before something solid is in the way, in metres: all the way when nothing is. A view that
    /// stays by somebody comes nearer for it, so that no wall is between them. It is asked at every update while it does.
    /// </summary>
    float Clear(Vector3 from, Vector3 to) => Vector3.Distance(from, to);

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

    /// <summary>How near and how far off it can be from somebody it stays by, and how far off it begins, in metres.</summary>
    public float Nearest { get; init; } = 1.5f;
    public float Furthest { get; init; } = 40;
    public float Begins { get; init; } = 5;
}

/// <summary>
/// A view that leaves the player and flies about by itself, for looking a place over: where one looks, at a speed one chooses, through
/// walls, and on real time, so that it goes on flying while the world is paused. The player stays where they are and nothing in the
/// game knows of it. It can set them down under it.
/// <para>
/// It can also stay by somebody and go where they go (<see cref="StayBy"/>). Then looking turns it round them, and flying ahead and back takes
/// it nearer and further off.
/// </para>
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

    /// <summary>How soon it has caught up with somebody it stays by and with which way they face, in seconds, and how far they have to be off at once for it to be there at once too, in metres.</summary>
    private const float CatchesUp = .12f, TurnsWith = .6f, Leaps = 4;

    /// <summary>How far it keeps from a wall behind it, how much nearer one notch takes it, and how fast flying ahead does, as a share in a second.</summary>
    private const float OffWalls = .2f, Notch = 1.25f, Draws = 1.5f;

    private readonly FlyingTuning tuning = tuning ?? new();
    private int chosen;

    // Whom it stays by: where they are and which way they face, both a little behind the truth; how far it has been turned round them; and how
    // far off it is, which can be nearer than it was asked for.
    private (Vector3 At, float Yaw)? by;
    private float turned, off;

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

    /// <summary>Whether it stays by somebody and goes where they go.</summary>
    public bool Stays => by is not null;

    /// <summary>How far off it stays from whomever it stays by, in metres, where no wall has it come nearer. It is kept from one to the next.</summary>
    public float Far
    {
        get => field > 0 ? field : tuning.Begins;
        set
        {
            field = Math.Clamp(value, tuning.Nearest, tuning.Furthest);
            Stand();
        }
    }

    /// <summary>By how much the game has moved its origin since this was made, all in all.</summary>
    internal Vector3 OriginMoved { get; private set; }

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
    public void Return() => (IsUp, WhyNot, by) = (false, null, null);

    /// <summary>
    /// Leaves the player and stays behind somebody, whichever they are, until it returns or is sent elsewhere. Call <see cref="GoWith"/> at every
    /// update from then on, for the view itself knows nobody.
    /// </summary>
    /// <param name="at">The point of them to look at, such as their shoulders.</param>
    /// <param name="yaw">Which way they face, in radians.</param>
    public void StayBy(Vector3 at, float yaw)
    {
        (by, turned, Look) = ((at, yaw), 0, new LookState(yaw, -.3f));
        (IsUp, WhyNot) = (true, null);
        Stand();
    }

    /// <summary>Goes on with whomever it stays by, and turns as they turn, both without a jerk.</summary>
    /// <param name="at">Where the point of them is now.</param>
    /// <param name="yaw">Which way they face now, in radians.</param>
    /// <param name="seconds">How long the update was in real time.</param>
    public void GoWith(Vector3 at, float yaw, float seconds)
    {
        if (by is not (Vector3 was, float faced)) return;
        // Whoever is somewhere else at once isn't looked for along the whole way there.
        if (Vector3.Distance(was, at) < Leaps) at = Vector3.Lerp(was, at, Share(seconds, CatchesUp));
        yaw = faced + MathF.IEEERemainder(yaw - faced, MathF.Tau) * Share(seconds, TurnsWith);
        (by, Look) = ((at, yaw), new LookState(yaw + turned, Look.PitchRadians));
        Stand(seconds);
    }

    /// <summary>Turns it round whomever it stays by, in radians.</summary>
    public void Turn(float radians)
    {
        if (by is not (_, float yaw)) return;
        turned = MathF.IEEERemainder(turned + radians, MathF.Tau);
        Look = new LookState(yaw + turned, Look.PitchRadians);
        Stand();
    }

    /// <summary>Has it be where it looks at them from, or nearer where a wall is in between. Out from a wall it goes in its own time, and otherwise at once.</summary>
    private void Stand(float seconds = float.PositiveInfinity)
    {
        if (by is not (Vector3 at, _)) return;
        float free = over.Clear(at, at - Forward * (Far + OffWalls)) - OffWalls;
        free = Math.Clamp(free, 0, Far);
        off = free <= off ? free : float.Lerp(off, free, Share(seconds, CatchesUp));
        Eyes = at - Forward * off;
        if (over.GroundUnder(Eyes) is float ground && Eyes.Y < ground + tuning.Above) Eyes = Eyes with { Y = ground + tuning.Above };
    }

    /// <summary>How much of the way it goes in an update that would take it so long.</summary>
    private static float Share(float seconds, float takes) => 1 - MathF.Exp(-seconds / takes);

    /// <summary>Goes so many metres above the ground at a spot, looking this way, from wherever it is.</summary>
    public void GoOver(float x, float z, float above, LookState look)
    {
        Eyes = new Vector3(x, (over.GroundUnder(new(x, Highest, z)) ?? 0) + MathF.Max(above, tuning.Above), z);
        Look = look;
        (IsUp, WhyNot, by) = (true, null, null);
    }

    /// <summary>Flies so many speeds faster, or slower. One that stays by somebody goes nearer to them instead, or further off.</summary>
    public void Faster(int by)
    {
        if (Stays) Far *= MathF.Pow(Notch, -by);
        else chosen = Math.Clamp(chosen + by, 0, tuning.Speeds.Count - 1);
    }

    /// <summary>Has it fly as near to this speed as there is one, in metres a second. A game chooses it for each place, by how wide that is.</summary>
    public void Choose(float speed)
    {
        chosen = 0;
        while (chosen + 1 < tuning.Speeds.Count && MathF.Abs(tuning.Speeds[chosen + 1] - speed) < MathF.Abs(tuning.Speeds[chosen] - speed)) chosen++;
    }

    /// <summary>
    /// Turns and flies as the player asks: ahead and back the way it looks or on the <see cref="Level"/>, aside, and straight up and down
    /// with the keys for jumping and crouching. One that <see cref="Stays"/> by somebody turns round them and goes nearer or further off. Call it at every update with what <see cref="FpsInput.Consume"/> gave, and give the
    /// player's body none of it.
    /// </summary>
    /// <param name="input">Whose look speeds it turns by.</param>
    /// <param name="frame">What the player did.</param>
    /// <param name="seconds">How long the update was in real time (<see cref="ProductUpdateFacts.HostElapsedSeconds"/>).</param>
    public void Fly(FpsInput input, in FpsInputFrame frame, float seconds)
    {
        if (!IsUp) return;
        if (frame.PointerDelta != Vector2.Zero || frame.ControllerLookRadians != Vector2.Zero) Look = input.IntegrateLook(Look, frame).After;
        if (by is (_, float faced))
        {
            turned = MathF.IEEERemainder(Look.YawRadians - faced, MathF.Tau);
            if (frame.Movement.Y != 0) Far *= MathF.Exp(-frame.Movement.Y * Draws * MathF.Min(seconds, LongestUpdate));
            Stand(seconds);
            return;
        }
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
    public void MoveOrigin(Vector3 by)
    {
        Eyes += by;
        OriginMoved += by;
        if (this.by is (Vector3 at, float yaw)) this.by = (at + by, yaw);
    }
}
