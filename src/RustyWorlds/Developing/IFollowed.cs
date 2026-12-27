using System.Numerics;

namespace RustyWorlds.Developing;

/// <summary>
/// Who can be followed where the player is now (<see cref="Following"/>). A game with a <see cref="Actors.Roster"/> has it from
/// <see cref="FollowedPeople"/>, and one whose people are something else says it itself. Being asked changes nothing.
/// </summary>
public interface IFollowed
{
    /// <summary>Everybody here who can be followed, by a number that stays theirs, and with what they are called.</summary>
    IEnumerable<(ulong Who, string Name)> Everybody { get; }

    /// <summary>What time it is now, as the game says it.</summary>
    string Now { get; }

    /// <summary>Whom somebody means: by name, by number, <see cref="Inspector.Nearest"/> or <see cref="Inspector.Ahead"/>. Null when it is nobody.</summary>
    ulong? Find(string said);

    /// <summary>How it is with one of them now. It is asked at every update while they are followed, also when they have gone.</summary>
    FollowedNow Of(ulong who);

    /// <summary>Has whatever they decide from now on told as they decide it, or with null no longer. Where nobody can tell it, <see cref="FollowedNow.Silent"/> says so.</summary>
    void Tells(ulong who, Action<FollowedDecision>? to);
}

/// <summary>How it is with somebody who is followed.</summary>
/// <param name="Feet">Where they stand, in the coordinates of the scene, or null when they are nowhere in it.</param>
/// <param name="Yaw">Which way they face, in radians.</param>
/// <param name="Height">How tall they stand, in metres.</param>
public readonly record struct FollowedNow(Vector3? Feet, float Yaw = 0, float Height = 1.8f)
{
    /// <summary>What has become of them, to go after their name, such as "is down" or "is away, in cellar". Null while they are up and about.</summary>
    public string? State { get; init; }

    /// <summary>Which place they are in, in a game that has places.</summary>
    public string Place { get; init; } = "";

    /// <summary>Whether they want to get somewhere and aren't there yet, so that it is odd when they stand still.</summary>
    public bool Goes { get; init; }

    /// <summary>Whether what they decide isn't told, because nobody here can, or because somebody else is listened to now.</summary>
    public bool Silent { get; init; }
}

/// <summary>Something that somebody who is followed has decided.</summary>
/// <param name="At">When, as the game says it.</param>
/// <param name="Does">What they do from now on, such as "go after guard".</param>
/// <param name="Why">Why, if that is known.</param>
public readonly record struct FollowedDecision(string At, string Does, string? Why = null)
{
    /// <summary>The same without a place that changes as they go. Two with one kind and one place are the same decision. Null is <see cref="Does"/>.</summary>
    public string? Kind { get; init; }

    /// <summary>Where they go, for one that is about a place.</summary>
    public Vector3? Toward { get; init; }

    /// <summary>Whether it is the same as another, but for up to so many metres.</summary>
    internal bool IsLike(in FollowedDecision other, float within) => (Kind ?? Does) == (other.Kind ?? other.Does)
        && (Toward is Vector3 to && other.Toward is Vector3 its ? Vector3.Distance(to, its) < within : Toward is null == other.Toward is null);
}
