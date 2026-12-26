using System.Numerics;

namespace RustyWorlds.Pressing;

/// <summary>
/// Goes through what is open by a key, the cross or a stick: one further for each push, and on and on while it is held. It takes as
/// long and as much of the stick's way as in the Engine's own menus, so nobody notices which of the two a screen goes by.
/// <para>It counts the player's own time and not the world's, for a screen is gone through also while the world is held.</para>
/// </summary>
/// <param name="go">Goes one further: 1 to the right or -1 to the left, 1 down or -1 up, and whether that is because it is still held.</param>
public sealed class HeldWay(Action<int, int, bool> go)
{
    private (int Right, int Down) way;
    private bool byStick, pushed;
    private float left;

    /// <summary>After how many seconds it goes on by itself, and then how long each takes.</summary>
    public float After { get; init; } = .42f;
    public float Every { get; init; } = .11f;

    /// <summary>How far a stick is pushed to count, and how far back it comes before it can count again.</summary>
    public float Pushed { get; init; } = .6f;
    public float AtRest { get; init; } = .35f;

    /// <summary>A key or a button for that way went down.</summary>
    public void Press(int right, int down) => Begin(right, down, stick: false);

    /// <summary>It came up again. Another one that went down since goes on.</summary>
    public void Release(int right, int down)
    {
        if (!byStick && way == (right, down)) way = default;
    }

    /// <summary>
    /// How far the stick is pushed now, to the right and up. Told at every update, also while nothing is open: one that is still
    /// pushed from walking does nothing until it has come back.
    /// </summary>
    /// <param name="by">How far, up to 1 each way.</param>
    /// <param name="counts">Whether anything is open that it could go through.</param>
    public void Push(Vector2 by, bool counts)
    {
        float far = MathF.Max(MathF.Abs(by.X), MathF.Abs(by.Y));
        bool again = !pushed && far >= Pushed;
        pushed = far >= (pushed ? AtRest : Pushed);
        if (!pushed && byStick) way = default;
        if (!again || !counts) return;
        if (MathF.Abs(by.X) > MathF.Abs(by.Y)) Begin(MathF.Sign(by.X), 0, stick: true);
        else Begin(0, -MathF.Sign(by.Y), stick: true);
    }

    /// <summary>Told at every update how long that was.</summary>
    public void Step(float seconds)
    {
        if (way == default || (left -= seconds) > 0) return;
        // One for each update at most: whoever's picture stood still for a moment didn't mean to go ten further.
        left = Every;
        go(way.Right, way.Down, true);
    }

    /// <summary>Nothing goes on by itself any more, because something else is open now or nothing is. What is still held does nothing until it is pressed again.</summary>
    public void Stop() => way = default;

    private void Begin(int right, int down, bool stick)
    {
        (way, byStick, left) = ((right, down), stick, After);
        go(right, down, false);
    }
}
