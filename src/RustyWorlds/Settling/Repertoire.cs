namespace RustyWorlds.Settling;

/// <summary>One of the things somebody does by turns while they are at one activity: they wipe the counter, look at the goods, wipe again.</summary>
/// <param name="Does">Which of the game's own moves it is.</param>
/// <param name="Lasts">How long it takes once, in seconds.</param>
/// <param name="Often">How often it comes, against the others.</param>
/// <param name="Least">How many times it is done in a row at the least,</param>
/// <param name="Most">and at the most.</param>
public readonly record struct Piece(int Does, float Lasts, float Often = 1, int Least = 1, int Most = 1)
{
    /// <summary>
    /// The parts of it in which it can be broken off, or null if that can be at any moment. Nobody stops with a hammer on its way down. A motion that comes with
    /// marks says it there (<see cref="InterruptWindow.StopsOf"/>). With none in it, it has to be gone through to its end.
    /// </summary>
    public Part[]? Stops { get; init; }

    /// <summary>The next moment from here on at which it can be broken off: how far that is, as a part of the piece, and where in it. Its end, if there is none.</summary>
    internal (float Far, float Into) NextStop(float into)
    {
        if (Stops is null) return (0, into);
        if (Stops.Length == 0) return (1 - into, 1);
        (float Far, float Into) next = (float.PositiveInfinity, into);
        foreach (Part part in Stops)
        {
            if (into >= part.From && into <= part.To) return (0, into);
            float far = part.From > into ? part.From - into : part.From + 1 - into;
            if (far < next.Far) next = (far, part.From);
        }
        return next;
    }
}

/// <summary>A part of something that is done once, from 0 to 1.</summary>
public readonly record struct Part(float From, float To);

/// <summary>
/// What somebody does by turns at one activity. Each piece is played to its end before the next, and none follows itself if there is another. The same
/// person does the same each time the same moment is played, and two beside each other don't do it in step.
/// </summary>
/// <param name="pieces">What there is to do. The game knows what each number means.</param>
public sealed class Repertoire(params Piece[] pieces)
{
    /// <summary>What somebody is at, and for how long still. It is the game's to keep, and nothing in it has to be saved.</summary>
    public struct At
    {
        internal int Piece, Turn;
        internal bool Began;
        internal float Left;
        public int Does { get; internal set; }

        /// <summary>How far along they are in it, from 0 to 1.</summary>
        public float Into { get; internal set; }
    }

    // So many seconds are nothing.
    private const float Hair = 1e-4f;

    public IReadOnlyList<Piece> Pieces => pieces;

    /// <summary>Whether what they are at can be broken off now.</summary>
    public bool CanStop(in At at) => !at.Began || pieces[at.Piece].NextStop(at.Into) is { Far: 0 };

    /// <summary>They go on for so many seconds, but no further than to the next moment at which they can stop. So nobody misses one, however seldom they are looked at.</summary>
    /// <returns>Whether they are at such a moment.</returns>
    internal bool StepToAStop(ref At at, ulong who, float seconds)
    {
        for (int i = 0; i < 8; i++)
        {
            if (!at.Began) return true;
            (float part, float into) = pieces[at.Piece].NextStop(at.Into);
            float far = part * pieces[at.Piece].Lasts;
            // The end of the last round may be a hair further than what is left of it, but the beginning of another round is never in it.
            if (far <= seconds + Hair && far <= at.Left + (into < at.Into ? -Hair : Hair))
            {
                (at.Left, at.Into) = (MathF.Max(0, at.Left - far), into);
                return true;
            }
            // Something else may come before that, and that has moments of its own.
            float goes = MathF.Min(seconds, at.Left);
            Step(ref at, who, goes);
            if ((seconds -= goes) <= 0) break;
        }
        return CanStop(at);
    }

    /// <summary>They begin at the beginning with what they do most often, as whoever has just come does, or was kept from it. Nobody takes up their work with a pause.</summary>
    /// <param name="at">What they were at.</param>
    /// <param name="who">A number of their own.</param>
    public void Begin(ref At at, ulong who)
    {
        if (!at.Began) at = new() { Piece = -1, Began = true };
        (at.Piece, at.Left) = (-1, 0);
        Next(ref at, who, most: true);
        (at.Does, at.Into) = (pieces[at.Piece].Does, 0);
    }

    /// <summary>They go on for so many seconds.</summary>
    /// <param name="at">What they are at.</param>
    /// <param name="who">A number of their own.</param>
    /// <param name="seconds">How long after the time before.</param>
    public void Step(ref At at, ulong who, float seconds)
    {
        if (!at.Began)
        {
            at = new() { Piece = -1, Began = true };
            Next(ref at, who);
            // Not everybody begins at the beginning.
            at.Left *= 1 - (float)Chance(who, 0, 2) * .8f;
        }
        at.Left -= MathF.Max(0, seconds);
        // Whoever wasn't looked at for hours doesn't make up for all of it.
        for (int i = 0; at.Left <= 0 && i < 8; i++) Next(ref at, who);
        at.Left = MathF.Max(0, at.Left);
        float lasts = pieces[at.Piece].Lasts, once = at.Left / lasts;
        (at.Does, at.Into) = (pieces[at.Piece].Does, Math.Clamp(MathF.Ceiling(once) - once, 0, 1));
    }

    /// <summary>They go on to the next thing. It may have to be one of those that come most often.</summary>
    private void Next(ref At at, ulong who, bool most = false)
    {
        float all = 0, least = 0;
        if (most) foreach (Piece one in pieces) least = MathF.Max(least, one.Often);
        for (int i = 0; i < pieces.Length; i++) if ((i != at.Piece || pieces.Length == 1) && pieces[i].Often >= least) all += pieces[i].Often;
        float picks = (float)Chance(who, at.Turn, 0) * all;
        int next = -1;
        for (int i = 0; i < pieces.Length; i++)
        {
            if (i == at.Piece && pieces.Length > 1 || pieces[i].Often < least) continue;
            next = i;
            if ((picks -= pieces[i].Often) < 0) break;
        }
        Piece piece = pieces[next];
        int times = piece.Least + (int)(Chance(who, at.Turn, 1) * (piece.Most - piece.Least + 1));
        (at.Piece, at.Turn, at.Left) = (next, at.Turn + 1, at.Left + piece.Lasts * times);
    }

    /// <summary>A number from 0 up to 1 that is always the same for the same person, turn and question.</summary>
    private static double Chance(ulong who, int turn, int asks)
    {
        ulong mixed = who * 0x9E3779B97F4A7C15 + (ulong)turn * 0xBF58476D1CE4E5B9 + (ulong)asks * 0x94D049BB133111EB;
        mixed = (mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ mixed >> 27) * 0x94D049BB133111EB;
        return ((mixed ^ mixed >> 31) >> 11) / (double)(1UL << 53);
    }
}
