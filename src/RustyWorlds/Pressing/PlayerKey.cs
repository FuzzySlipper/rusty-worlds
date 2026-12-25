using RustyWorlds.Playing;

namespace RustyWorlds.Pressing;

/// <summary>
/// What a key, a mouse button or a controller's button asks for, in one of the ways there are to ask. It only chooses among
/// actions that have names of their own, so whatever it does can be typed as well.
/// <para>Which keys and buttons those are is the player's to choose, and the Engine's to keep
/// (<see cref="Rusty.Engine.Input.PlayerControls"/>). It says when the first of them goes down and when the last comes up.</para>
/// <para>A stick, or the mouse that turns the view, is none. Which way and how far is read at every step, and nothing waits for it.</para>
/// </summary>
/// <example><code>
/// PlayerKey jump = PlayerKey.Once(new Asked("jump"));
/// PlayerKey run = PlayerKey.While(new Asked("run"), new Asked("walk"));
/// PlayerKey attack = PlayerKey.LetGo(new Asked("strike"), new Asked("strike-hard"), after: .35);
/// PlayerKey bow = PlayerKey.Drawn(new Asked("draw"), new Asked("shoot"), new Asked("lower"));
/// </code></example>
public sealed class PlayerKey
{
    private PlayerKey() { }

    // What it asks for as it goes down, as it comes up, and when it is lost while it is down.
    internal IReadOnlyList<Asked> Goes { get; private init; } = [];
    internal Asked? Comes { get; private init; }
    internal (Asked Asks, double After)? Long { get; private init; }
    internal Asked? Lost { get; private init; }

    /// <summary>Whether what it began lasts just as long as it is down, so that ending it can't be left undone.</summary>
    internal bool Lasts { get; private init; }

    /// <summary>Everything it may ask for, for a list of the keys.</summary>
    public IEnumerable<Asked> Asks => ((Asked?[])[.. Goes, Comes, Long?.Asks, Lost]).Where(one => one is not null).Select(one => one!.Value).Distinct();

    /// <summary>One press, one deed, however long it is held.</summary>
    /// <param name="first">What it asks for. Of several it is the first that can be done now: the lever beside you, the boat, the wall.</param>
    public static PlayerKey Once(params Asked[] first) =>
        first is { Length: > 0 } ? new() { Goes = first } : throw new ArgumentException("A key has to ask for something.", nameof(first));

    /// <summary>It goes on until they let go, or lose the keys.</summary>
    public static PlayerKey While(Asked begins, Asked ends) => new() { Goes = [begins], Comes = ends, Lost = ends, Lasts = true };

    /// <summary>How long it was held decides which of the two it is, and letting go does it. Losing the keys does neither.</summary>
    /// <param name="tap">What a tap asks for.</param>
    /// <param name="held">What it asks for once it has been held so long.</param>
    /// <param name="after">How long that is, in seconds of play.</param>
    public static PlayerKey LetGo(Asked tap, Asked held, double after) =>
        after > 0 && double.IsFinite(after) ? new() { Comes = tap, Long = (held, after) } : throw new ArgumentOutOfRangeException(nameof(after), after, "It takes some time to tell a tap from a hold.");

    /// <summary>Pressing begins it, and letting go does it. Losing the keys does something else, or a bow would shoot by itself.</summary>
    public static PlayerKey Drawn(Asked draws, Asked looses, Asked lowers) => new() { Goes = [draws], Comes = looses, Lost = lowers };
}
