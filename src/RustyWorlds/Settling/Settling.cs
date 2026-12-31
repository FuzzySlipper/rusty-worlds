namespace RustyWorlds.Settling;

/// <summary>How far somebody has got with something that one gets into and out of again.</summary>
public enum Settles { Out, GetsIn, In, GetsOut }

/// <summary>How one gets into a seat, a bed or a place of work, and out of it again.</summary>
/// <param name="In">How long it takes to get in, in seconds,</param>
/// <param name="Out">and to get out.</param>
/// <param name="TurnsBack">The part of the way in up to which one who thinks better of it goes back the same way. Later they get in first, and then out.</param>
public readonly record struct Passage(float In, float Out, float TurnsBack = .45f);

/// <summary>
/// Somebody who sits down, stays seated and gets up, or does the same at an anvil or a bed. The game says in every step whether they are to be there,
/// and this says what they are at. It goes by the game's clock, so nobody gets up while the world waits.
/// </summary>
public struct Settled
{
    public Settles Stage { get; private set; }

    /// <summary>How far along they are in getting in or out, from 0 to 1.</summary>
    public float Into { get; private set; }

    /// <summary>Whether they are anywhere but out of it.</summary>
    public readonly bool IsAt => Stage != Settles.Out;

    /// <summary>They are so far at once: when somebody is first seen, hours have passed, or a save is gone on from.</summary>
    /// <param name="stage">What they are at.</param>
    /// <param name="into">How far along, for one who gets in or out.</param>
    public void Put(Settles stage, float into = 0) => (Stage, Into) = (stage, stage is Settles.GetsIn or Settles.GetsOut ? Math.Clamp(into, 0, 1) : 0);

    /// <param name="wants">Whether they are to be in it.</param>
    /// <param name="ready">Whether they can begin to get in: they stand where they have to, turned as they have to be.</param>
    /// <param name="passage">How long it takes.</param>
    /// <param name="seconds">How long after the time before.</param>
    public void Step(bool wants, bool ready, in Passage passage, float seconds)
    {
        // What is left over of one stage goes into the next, so that it takes as long in pictures of any length.
        while (seconds > 0)
        {
            switch (Stage)
            {
                case Settles.Out when wants && ready: (Stage, Into) = (Settles.GetsIn, 0); break;
                case Settles.In when !wants: (Stage, Into) = (Settles.GetsOut, 0); break;
                case Settles.Out or Settles.In: return;
                case Settles.GetsIn when !wants && Into <= passage.TurnsBack:
                    float back = Into * passage.In;
                    if (back > seconds)
                    {
                        Into -= seconds / passage.In;
                        return;
                    }
                    (Stage, Into, seconds) = (Settles.Out, 0, seconds - back);
                    break;
                default:
                    float lasts = Stage == Settles.GetsIn ? passage.In : passage.Out, left = (1 - Into) * lasts;
                    if (left > seconds)
                    {
                        Into += seconds / lasts;
                        return;
                    }
                    (Stage, Into, seconds) = (Stage == Settles.GetsIn ? Settles.In : Settles.Out, 0, seconds - left);
                    break;
            }
        }
    }
}
