using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Settling;

/// <summary>How far two have got of whom one has something for the other.</summary>
public enum Gives { Nothing, Comes, Reaches, DrawsBack }

/// <summary>How something is given from hand to hand.</summary>
/// <param name="Reaches">How long both take to reach out, in seconds. At the end of it the thing changes hands.</param>
/// <param name="DrawsBack">How long they take to draw their hands back.</param>
/// <param name="Waits">For how long one of them stands there and waits for the other before they give it up, in seconds.</param>
/// <param name="Apart">How far apart they stand, in metres.</param>
public readonly record struct Gift(float Reaches, float DrawsBack, float Waits = 20, float Apart = 1.1f)
{
    /// <summary>Where the two stand, face to face. Whether anybody can stand there is for the game to look up.</summary>
    /// <param name="place">The game's name for the place.</param>
    /// <param name="middle">The point on the ground between them.</param>
    /// <param name="yaw">Which way the one looks who gives, in radians.</param>
    public (Spot Giver, Spot Taker) Stand(string place, Vector3 middle, float yaw)
    {
        Vector3 half = Facing.Forward(yaw) * (Apart / 2);
        return (new(place, middle - half, yaw), new(place, middle + half, MathF.IEEERemainder(yaw + MathF.PI, MathF.Tau)));
    }
}

/// <summary>
/// Two who meet, and one of them gives the other something. The game keeps one of these for both, says in every step whether each stands where they have to, and has the thing go
/// over when <see cref="Step"/> says so. Until then it is the giver's, whatever happens, and from then on the taker's, so it is never in both hands or in none. If one of them is
/// called away while they reach out, both take their hands back the way they came. If one doesn't come, the other doesn't wait for ever. It walks nobody.
/// </summary>
public struct Giving
{
    public Gives Stage { get; private set; }

    /// <summary>How far along they are in reaching out or drawing back, from 0 to 1. While they reach out it goes backwards when they are called away.</summary>
    public float Into { get; private set; }

    /// <summary>Whether they have to go to where they meet, or stay there.</summary>
    public readonly bool Meets => Stage != Gives.Nothing;

    /// <summary>Whether their hands are out. Until they aren't, neither can walk or turn away.</summary>
    public readonly bool IsBusy => Stage is Gives.Reaches or Gives.DrawsBack;

    /// <summary>For how long one of them has waited for the other, in seconds, and nothing once both are there or they leave it.</summary>
    public float Waited { get; private set; }

    /// <summary>Whether one of them waited in vain. It stays so until the game doesn't want it any more, and nothing begins before that.</summary>
    public bool GaveUp { get; private set; }

    /// <summary>They are so far at once: when a save is gone on from.</summary>
    /// <param name="stage">What they are at.</param>
    /// <param name="into">How far along, for two who reach out or draw back.</param>
    /// <param name="waited">For how long one of them has waited, for two who come.</param>
    /// <param name="gaveUp">Whether one of them had waited in vain, and the game still wanted it.</param>
    public void Put(Gives stage, float into = 0, float waited = 0, bool gaveUp = false)
    {
        this = default;
        (Stage, Into) = (stage, IsBusyAt(stage) ? Math.Clamp(into, 0, 1) : 0);
        (Waited, GaveUp) = (stage == Gives.Comes ? MathF.Max(0, waited) : 0, stage == Gives.Nothing && gaveUp);
    }

    /// <param name="gift">How it is given.</param>
    /// <param name="wants">Whether the one is to give it to the other. After it has gone over the game says no, or they begin again.</param>
    /// <param name="giver">Whether the one who has it stands where they have to, turned to the other,</param>
    /// <param name="taker">and whether the other does.</param>
    /// <param name="kept">Whether something keeps one of them from it for now, such as somebody who speaks to them.</param>
    /// <param name="seconds">How long after the time before.</param>
    /// <returns>Whether the thing changes hands in this step.</returns>
    public bool Step(in Gift gift, bool wants, bool giver, bool taker, bool kept, float seconds)
    {
        if (!wants) GaveUp = false;
        if (Stage == Gives.Nothing && wants && !GaveUp) (Stage, Waited) = (Gives.Comes, 0);
        if (Stage == Gives.Comes && !wants) (Stage, Waited) = (Gives.Nothing, 0);
        bool can = wants && giver && taker && !kept;
        switch (Stage)
        {
            case Gives.Comes when can:
                (Stage, Into, Waited) = (Gives.Reaches, 0, 0);
                break;
            case Gives.Comes when giver != taker:
                Waited += seconds;
                if (Waited >= gift.Waits) (Stage, Waited, GaveUp) = (Gives.Nothing, 0, true);
                return false;
        }
        switch (Stage)
        {
            case Gives.Reaches when can:
                Into += seconds / gift.Reaches;
                if (Into < 1) return false;
                (Stage, Into) = (Gives.DrawsBack, 0);
                return true;
            case Gives.Reaches:
                Into -= seconds / gift.Reaches;
                if (Into <= 0) (Stage, Into, Waited) = (wants ? Gives.Comes : Gives.Nothing, 0, 0);
                return false;
            case Gives.DrawsBack:
                Into += seconds / gift.DrawsBack;
                if (Into >= 1) (Stage, Into) = (Gives.Nothing, 0);
                return false;
        }
        return false;
    }

    private static bool IsBusyAt(Gives stage) => stage is Gives.Reaches or Gives.DrawsBack;
}
