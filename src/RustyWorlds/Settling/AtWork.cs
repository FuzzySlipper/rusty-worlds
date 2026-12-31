namespace RustyWorlds.Settling;

/// <summary>What there is to do at a place of work, and how one gets into it and out of it.</summary>
/// <param name="Does">What is done there by turns.</param>
/// <param name="Passage">How long it takes to get in and out. Nothing for a place where one just begins.</param>
/// <param name="Rests">For how long somebody who was kept from it waits before they go on, in seconds, so that they don't begin between two sentences.</param>
public sealed record Work(Repertoire Does, Passage Passage = default, float Rests = 1.5f);

/// <summary>
/// Somebody at an anvil, behind a counter or on watch. The game says in every step whether they are to be there and whether something keeps them from it, such as
/// somebody who speaks to them, and this says what they are at. They stop only where the move allows it, and go on by themselves afterwards. It is the game's to
/// keep, and nothing in it has to be saved.
/// </summary>
public struct AtWork
{
    private Settled place;
    private Repertoire.At at;
    private float waits, free;

    public readonly Settles Stage => place.Stage;

    /// <summary>How far along they are in getting in or out, or else in what they do, from 0 to 1.</summary>
    public readonly float Into => place.Stage == Settles.In ? at.Into : place.Into;

    /// <summary>Whether they are anywhere but out of it.</summary>
    public readonly bool IsAt => place.IsAt;

    /// <summary>Whether they have stopped for as long as something keeps them from it. They are still at their place, with their things in their hands.</summary>
    public bool Pauses { get; private set; }

    /// <summary>Which of the game's own moves it is. It counts while they are in and don't pause.</summary>
    public readonly int Does => at.Does;

    /// <summary>They are at it at once: when somebody is first seen, hours have passed, or a save is gone on from.</summary>
    public void Put(bool isThere)
    {
        this = default;
        if (isThere) place.Put(Settles.In);
    }

    /// <param name="work">What there is to do.</param>
    /// <param name="wants">Whether they are to be there.</param>
    /// <param name="ready">Whether they can begin, or go on after they were kept from it: they stand where they have to, turned as they have to be.</param>
    /// <param name="kept">Whether something keeps them from it, though they stay.</param>
    /// <param name="who">A number of their own.</param>
    /// <param name="seconds">How long after the time before.</param>
    public void Step(Work work, bool wants, bool ready, bool kept, ulong who, float seconds)
    {
        bool goesOn = place.Stage == Settles.In;
        if (goesOn && !Pauses)
        {
            if (wants && !kept)
            {
                waits = 0;
                work.Does.Step(ref at, who, seconds);
            }
            // Somebody who never comes to a moment at which they could stop isn't waited for longer than two rounds.
            else if (work.Does.StepToAStop(ref at, who, seconds) || (waits += seconds) > 2 * work.Does.Lasts(at)) (Pauses, waits, free) = (true, 0, 0);
        }
        else if (goesOn && wants)
        {
            // It counts from when they are left alone and stand as they have to.
            bool can = !kept && ready;
            free = can ? free + seconds : 0;
            if (can && free >= work.Rests)
            {
                Pauses = false;
                work.Does.Begin(ref at, who);
            }
        }
        // Whoever is to go does so from the pause, and so never out of the middle of a blow.
        place.Step(wants || goesOn && !Pauses, ready, work.Passage, seconds);
        if (place.Stage != Settles.In) Pauses = false;
        else if (!goesOn)
        {
            work.Does.Begin(ref at, who);
            // Whoever is spoken to while they get in doesn't begin first.
            (Pauses, free) = (kept, 0);
        }
    }
}
