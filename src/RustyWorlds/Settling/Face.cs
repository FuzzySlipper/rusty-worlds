namespace RustyWorlds.Settling;

/// <summary>
/// What a face does by itself: it blinks, its mouth moves while somebody speaks, and its eyes are shut while they sleep. Each is a number from 0 to 1, for the game to put on
/// whatever shapes its own faces have. The game keeps one for everybody whose face can be seen, and nothing in it has to be saved.
/// </summary>
public struct Face
{
    // How long it takes to close one's eyes for sleep and to open them again, and for the mouth to begin and to end, in seconds.
    private const float FallsAsleep = 1.6f, Wakes = .9f, Begins = .15f;

    // How long the lids take down, stay down and take up again in a blink, and how long after it a second one begins, in seconds.
    private const float Down = .07f, Stays = .04f, Up = .17f, Twice = .4f;

    // Everybody blinks once in about so many seconds, and the mouth opens so many times in one.
    private const double Blinks = 3.7, Opens = 4.3;

    // After so many times it rests for a moment, as between two sentences.
    private const int Sentence = 9;

    private float sleeps, speaks;

    /// <summary>How far the eyes are shut.</summary>
    public float Shut { get; private set; }

    /// <summary>How far the mouth is open,</summary>
    public float Open { get; private set; }

    /// <summary>and how far it is round, as for an O. Never more than one of the two is large.</summary>
    public float Round { get; private set; }

    /// <summary>One more step. Whoever wasn't seen for a while gets all of that time at once, and is then as if they had been.</summary>
    /// <param name="who">Their number, so that no two do the same at once.</param>
    /// <param name="now">The game's own time, in seconds.</param>
    /// <param name="asleep">Whether they sleep.</param>
    /// <param name="speaking">Whether they speak. Whoever sleeps doesn't.</param>
    /// <param name="seconds">How long after the step before.</param>
    public void Step(ulong who, double now, bool asleep, bool speaking, float seconds)
    {
        sleeps = Math.Clamp(sleeps + (asleep ? seconds / FallsAsleep : -seconds / Wakes), 0, 1);
        speaks = Math.Clamp(speaks + (speaking && !asleep ? seconds : -seconds) / Begins, 0, 1);
        ulong own = Mix(who * 0x9E3779B97F4A7C15 + 1);
        Shut = MathF.Max(Eased(sleeps), Blink(own, now));
        (Open, Round) = speaks > 0 ? Mouth(own, now) : default;
        (Open, Round) = (Open * Eased(speaks), Round * Eased(speaks));
    }

    private static float Blink(ulong own, double now)
    {
        // In each such span of time there is one, somewhere in it, and now and then a second right after it.
        double span = Blinks * (.8 + .4 * Part(own)), at = now / span + Part(Mix(own)), which = Math.Floor(at);
        ulong its = Mix(own ^ (ulong)(long)which);
        float since = (float)((at - which - .1 - .6 * Part(its)) * span);
        return MathF.Max(Lids(since), its % 6 == 0 ? Lids(since - Twice) : 0);
    }

    private static float Lids(float since) => since <= 0 ? 0 : since < Down ? Eased(since / Down) : since < Down + Stays ? 1 : Eased(1 - (since - Down - Stays) / Up);

    private static (float Open, float Round) Mouth(ulong own, double now)
    {
        // It goes from open to nearly shut and back, each time as far as it happens to.
        double at = now * 2 * Opens * (.88 + .24 * Part(own)) + Part(Mix(own)) * 100, which = Math.Floor(at);
        ((float a, float aRound), (float b, float bRound)) = (Moment(own, (long)which), Moment(own, (long)which + 1));
        float far = Eased((float)(at - which));
        return (a + (b - a) * far, aRound + (bRound - aRound) * far);
    }

    private static (float Open, float Round) Moment(ulong own, long which)
    {
        ulong its = Mix(own ^ (ulong)which * 0xD6E8FEB86659FD93);
        (long sentence, long inIt) = Math.DivRem(which >> 1, Sentence);
        // The last of a sentence, and sometimes the one before it, is silence.
        if (inIt >= Sentence - 1 - (long)(Mix(own + (ulong)sentence) % 2)) return default;
        float much = (float)Part(its);
        if ((which & 1) != 0) return (.15f * much, 0);
        much = .35f + .65f * much;
        return its % 4 == 0 ? (.2f * much, much) : (much, 0);
    }

    private static float Eased(float far) => (far = Math.Clamp(far, 0, 1)) * far * (3 - 2 * far);

    // A part of one, from a number that is mixed already.
    private static double Part(ulong mixed) => (mixed >> 11) / (double)(1UL << 53);

    private static ulong Mix(ulong mixed)
    {
        mixed = (mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ mixed >> 27) * 0x94D049BB133111EB;
        return mixed ^ mixed >> 31;
    }
}
