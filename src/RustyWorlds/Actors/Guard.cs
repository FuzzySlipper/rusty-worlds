using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>What a guard is at. It is one thing at a time.</summary>
public enum GuardIs { Down, Rising, Up, Falling }

/// <summary>What the arms of whoever guards are at besides.</summary>
public enum GuardHands
{
    /// <summary>Nothing that keeps a guard down. The rest of a blow that has fallen is this too, in a game where a guard cuts it short.</summary>
    Free,

    /// <summary>Something that a guard breaks off, if it is asked for only now: a swing that can still be stopped, or a heavy blow that is being drawn. A guard asked for before waits.</summary>
    GiveWay,

    /// <summary>Something that a guard has to wait for. One that is up comes down for it.</summary>
    Taken,
}

/// <summary>Why a guard that is asked for stays down.</summary>
public enum KeptDown { Nothing, Forbidden, Breath, Hands }

/// <summary>What became of a blow at a guard.</summary>
public enum GuardMet
{
    /// <summary>It wasn't up, or not far enough.</summary>
    Down,

    /// <summary>It was up and doesn't cover that side.</summary>
    Aside,

    /// <summary>It stopped all of the blow.</summary>
    Stopped,

    /// <summary>It stopped all of it, and broke.</summary>
    Broke,

    /// <summary>It stopped a part. <see cref="GuardedBlow.Stops"/> says how much, and <see cref="GuardedBlow.Breaks"/> whether it broke.</summary>
    Partly,

    /// <summary>It was up and covers that side, and the game's rule let the blow through all the same.</summary>
    Through,
}

/// <summary>The numbers of a guard. They are the game's, and one who holds a shield may have others than one who holds a sword.</summary>
public readonly record struct GuardValues()
{
    /// <summary>How long the arms take to come up, and to come down, in seconds.</summary>
    public float Rises { get; init; } = .13f;
    public float Falls { get; init; } = .18f;

    /// <summary>From how far up it stops a blow, as a share of the way. It is the same on the way down, so that what is seen and what counts agree.</summary>
    public float CountsFrom { get; init; } = .8f;

    /// <summary>How long a tap keeps it up at least, from when it begins to rise, in seconds.</summary>
    public float Least { get; init; } = .3f;

    /// <summary>How far to either side of where they look a striker may stand whose blow it stops, in degrees. 180 is all round.</summary>
    public float Covers { get; init; } = 60;

    /// <summary>What holding it costs in a second once it is tired, in the game's own stamina.</summary>
    public float Holds { get; init; } = 5;

    /// <summary>How long it stays fresh and costs nothing, and how long it then takes to its whole cost, in seconds.</summary>
    public float Grace { get; init; } = .6f;
    public float Grows { get; init; } = 1.4f;

    /// <summary>How late most of that comes: 1 is evenly, and at 2 it begins gently and hurries towards the end.</summary>
    public float Bends { get; init; } = 2;

    /// <summary>How many seconds of it are forgotten in each second that it is down. Were it fresh again at once, tapping would cost nothing for ever.</summary>
    public float Rests { get; init; } = 1;

    /// <summary>What share of its whole cost it has while it is fresh. 0 is nothing, and at 1 it costs the same from the first moment.</summary>
    public float FromStart { get; init; }

    /// <summary>With so much stamina left it breaks, and once it has, so much is needed before it comes up again. That is well above, or it would flicker.</summary>
    public float BreaksAt { get; init; }
    public float Again { get; init; } = 25;

    /// <summary>When it has come to its whole cost, in seconds that it was up.</summary>
    internal float Whole => Grace + Grows;

    /// <summary>What share of its whole cost it has after so many seconds, from 0 to 1.</summary>
    public float After(float up) => FromStart >= 1 || up >= Whole ? 1 : up <= Grace ? FromStart : FromStart + (1 - FromStart) * MathF.Pow((up - Grace) / Grows, Bends);

    /// <summary>That share added up over all the time until then. By it a long step costs exactly as much as many short ones.</summary>
    internal float Until(float up)
    {
        if (FromStart >= 1) return up;
        float grown = up <= Grace ? 0 : up >= Whole ? Grows / (Bends + 1) + up - Whole : MathF.Pow((up - Grace) / Grows, Bends + 1) * Grows / (Bends + 1);
        return FromStart <= 0 ? grown : FromStart * up + (1 - FromStart) * grown;
    }

    /// <summary>After how many seconds that comes to so much: the other way round. While it costs nothing yet, that is the end of it.</summary>
    internal float When(float sum)
    {
        if (FromStart >= 1) return sum;
        if (Until(Whole) is float whole && sum >= whole) return Whole + sum - whole;
        float from = 0, to = Whole;
        for (int i = 0; i < 24; i++)
        {
            float middle = (from + to) / 2;
            if (Until(middle) < sum) from = middle;
            else to = middle;
        }
        return to;
    }
}

/// <summary>How things are with whoever guards, for one step.</summary>
public readonly record struct GuardNow
{
    public required GuardValues Values { get; init; }

    /// <summary>How much stamina they have left. The guard has none of its own.</summary>
    public required float Breath { get; init; }
    public GuardHands Hands { get; init; }

    /// <summary>Whether they can't guard at all now, such as with a bow. One that is up comes down.</summary>
    public bool Forbidden { get; init; }
}

/// <summary>What a step of a guard did.</summary>
/// <param name="Spends">What it cost, which the game takes off their stamina.</param>
/// <param name="Rose">Whether it began to rise. What gave way for it is over then, and so is the rest of a blow that has fallen.</param>
/// <param name="Broke">Whether holding it took the last of their stamina, and it fell.</param>
/// <param name="Kept">What kept it down meanwhile although it was asked for, for a game that says so. A tap that comes to nothing for want of stamina is forgotten, and only told here.</param>
public readonly record struct GuardStep(float Spends, bool Rose, bool Broke, KeptDown Kept);

/// <summary>
/// A blow that meets a guard. It comes with Worlds' answer already in it, and the game changes what it wants before <see cref="Guard.Takes"/> settles it.
/// Each blow asks for itself, so two that come at the same moment can get two answers from the same guard.
/// </summary>
public record struct GuardedBlow
{
    /// <summary>How far to the right of where they look the striker stands, in degrees, and below 0 to the left.</summary>
    public required float Off { get; init; }

    /// <summary>What it comes to if nobody says anything else: down, aside or stopped.</summary>
    public required GuardMet Usual { get; init; }

    /// <summary>How long it has been since the guard was raised, in seconds, and how tired it is, from 0 to 1.</summary>
    public required float Up { get; init; }
    public required float Tired { get; init; }

    /// <summary>Whether it is still in the time in which it costs nothing. Whoever taps again and again has soon used that up.</summary>
    public required bool Fresh { get; init; }

    /// <summary>What share of the blow it stops: 1 is all of it, and 0 nothing.</summary>
    public float Stops { get; set; }

    /// <summary>What that costs, and whether the guard breaks. One that breaks takes all the stamina there is, and one that doesn't always leaves a little.</summary>
    public float Costs { get; set; }
    public bool Breaks { get; set; }

    /// <summary>What it really cost in the end, which the game takes off their stamina.</summary>
    public float Spends { get; internal set; }
}

/// <summary>Everything a guard keeps, for a game to write in a save of its own.</summary>
/// <param name="Does">What it is at.</param>
/// <param name="Into">For how long, in seconds.</param>
/// <param name="Height">How far up it is, from 0 to 1.</param>
/// <param name="Since">How long ago it began to rise, for a tap, in seconds.</param>
/// <param name="Up">How long it has been up since it was raised last, in seconds.</param>
/// <param name="Counted">For how long it has counted without a break, in seconds.</param>
/// <param name="WasDown">How long it had been down before it was raised last, in seconds.</param>
/// <param name="Tires">How many seconds of being up it still feels.</param>
/// <param name="Out">Whether it broke, and there hasn't been enough stamina since.</param>
/// <param name="Held">Whether it is held.</param>
/// <param name="Asked">Whether it is asked for and has yet to rise.</param>
/// <param name="Anew">Whether it was asked for since their last own blow began.</param>
public readonly record struct GuardState(GuardIs Does, float Into, float Height, float Since, float Up, float Counted, float WasDown, float Tires, bool Out, bool Held, bool Asked, bool Anew);

/// <summary>
/// The guard of one person or creature. It is certain from the front, costs nothing at first and then more and more, and breaks when their stamina
/// is gone. What is seen of it and what counts are one number, <see cref="Height"/>. The game calls it and it calls nobody: it has no stamina of
/// its own, no weapons and no dice.
/// </summary>
public sealed class Guard
{
    // How little stamina is as good as none, and how far below where it counts a broken guard falls at once.
    private const float Last = 1e-4f, Below = .05f;

    // As little as time is ever cut into, and how long at most a guard that was let go is still held within a long step.
    private const float Shortest = 1e-6f, LetGo = .05f;

    // Longer than any tap.
    private const float Long = 1000;

    private float into, since, tires;
    private bool held, asked, anew;

    public GuardIs Does { get; private set; }

    /// <summary>Whether it is up or on its way there.</summary>
    public bool IsUp => Does is GuardIs.Rising or GuardIs.Up;

    /// <summary>How far up it is, from 0 to 1. This is what is drawn, and it is what counts.</summary>
    public float Height { get; private set; }

    /// <summary>How long it has been up since it was raised last, in seconds. It stays after it has come down.</summary>
    public float Up { get; private set; }

    /// <summary>Whether it broke, or <see cref="RunsOut"/> was called, and there hasn't been enough stamina since.</summary>
    public bool Out { get; private set; }

    /// <summary>Whether somebody holds it. One that was only tapped stays up for a while without.</summary>
    public bool Held => held;

    /// <summary>Whether it is up, held, or asked for and yet to come.</summary>
    public bool Wanted => held || asked || IsUp;

    /// <summary>For how long it has counted without a break, in seconds, or 0 while it doesn't. One that turns round while it still counts goes on with that.</summary>
    public float Counted { get; private set; }

    /// <summary>
    /// How long it had been down before it was raised last, in seconds from when it began to come down, and while it is down how long that is by now.
    /// One that was never raised says 1000, and nothing is longer. One that was asked for again before it had come down at all says 0. With this and <see cref="Counted"/>
    /// a game can have something of its own for a guard that comes up at the right moment, and not for one that is tapped all the time.
    /// </summary>
    public float WasDown { get; private set; } = Long;

    /// <summary>What keeps it down although it is asked for.</summary>
    public KeptDown KeptDown { get; private set; }

    /// <summary>Whether time should pass for it, in a world that waits: it is up or coming down, or it is asked for and nothing but their hands keeps it down.</summary>
    public bool WantsTime => Does != GuardIs.Down || (held || asked) && KeptDown is KeptDown.Nothing or KeptDown.Hands;

    /// <summary>Whether it would stop a blow now. A broken one doesn't, however far up it still is.</summary>
    public bool Counts(in GuardValues values) => Does != GuardIs.Down && !(Out && Does == GuardIs.Falling) && Height >= values.CountsFrom - 1e-4f;

    /// <summary>What share of its whole cost it has come to, from 0 to 1.</summary>
    public float Tired(in GuardValues values) => values.After(tires);

    /// <summary>Whether it is still in the time in which it costs nothing.</summary>
    public bool Fresh(in GuardValues values) => tires <= values.Grace + 1e-5f;

    /// <summary>All of it as plain values. Setting it goes on from there. A game that forgets on loading which keys are down calls <see cref="Drops"/> afterwards.</summary>
    public GuardState State
    {
        get => new(Does, into, Height, since, Up, Counted, WasDown, tires, Out, held, asked, anew);
        set
        {
            (Does, into, Height, since, Up, Counted, WasDown, tires, Out, held, asked, anew) = value;
            KeptDown = KeptDown.Nothing;
        }
    }

    /// <summary>It is asked for. It waits until the next step, however much later that is, and comes up as soon as nothing keeps it down.</summary>
    public void Press() => (held, asked, anew, KeptDown) = (true, true, true, KeptDown.Nothing);

    /// <summary>It is let go. A tap still shows a whole short guard, also if both came before the next step.</summary>
    public void Release() => held = false;

    /// <summary>
    /// Their arms do something else from now on, such as a swing that has begun, or a stagger. The guard is gone at once. If it is still held, it comes
    /// up again afterwards, and doesn't break that off.
    /// </summary>
    public void Swings()
    {
        if (IsUp) WasDown = 0;
        (Does, into, Height, Counted, asked, anew) = (GuardIs.Down, 0, 0, 0, false, false);
    }

    /// <summary>Everything that was asked for is forgotten, as when the window loses the keys. One that is up comes down. How tired it is, and whether it broke, stays.</summary>
    public void Drops() => (held, asked, since) = (false, false, Long);

    /// <summary>Something else took the last of their stamina, in a game where a guard then waits as if it had broken. A game that doesn't want that never calls it.</summary>
    public void RunsOut() => Out = true;

    /// <summary>
    /// How long until something about it changes by itself, in seconds: it begins or ceases to count, is all the way up or down, is no longer fresh, or
    /// breaks because holding it takes the last of their stamina. Only a game that wants those very moments asks for it. One with steps of its own length
    /// needn't.
    /// </summary>
    public float Until(in GuardNow now)
    {
        GuardValues values = now.Values;
        float left = Ends(values), counts = Does switch
        {
            GuardIs.Rising => values.CountsFrom * Rising(values) - into,
            GuardIs.Falling => (1 - values.CountsFrom) * Falling(values) - into,
            _ => 0,
        };
        if (counts > 1e-5f) left = MathF.Min(left, counts);
        if (IsUp && values.FromStart < 1 && values.Grace - tires is > 1e-5f and float fresh) left = MathF.Min(left, fresh);
        return IsUp ? MathF.Min(left, Lasts(values, now.Breath)) : left;
    }

    // How long they can hold it before it breaks.
    private float Lasts(in GuardValues values, float left)
    {
        if (values.Holds <= 0) return float.PositiveInfinity;
        float over = left - values.BreaksAt, before = MathF.Min(tires, values.Whole);
        // With nothing left it breaks as soon as it costs anything.
        float then = over > Last ? values.When(values.Until(before) + (over - Last / 2) / values.Holds) : values.FromStart > 0 ? before : MathF.Max(before, values.Grace) + 1e-5f;
        return MathF.Max(Shortest, then - before);
    }

    // When it is all the way up or down, or comes down because nobody holds it.
    private float Ends(in GuardValues values)
    {
        float left = Does switch { GuardIs.Rising => Rising(values) - into, GuardIs.Falling => Falling(values) - into, _ => float.PositiveInfinity };
        if (IsUp && !held) left = MathF.Min(left, since < values.Least ? values.Least - since : LetGo);
        return MathF.Max(Shortest, left);
    }

    /// <summary>
    /// A piece of time passes, of any length. It is cut wherever something changes, so that long steps come to the same as short ones. With 0 seconds
    /// what was just asked for happens now.
    /// </summary>
    public GuardStep Step(float seconds, in GuardNow now)
    {
        float spends = 0;
        bool rose = false, broke = false;
        // There may be enough again since the last step.
        if (now.Breath >= now.Values.Again) Out = false;
        if (seconds <= 0 || since >= Long || now.Hands == GuardHands.Taken || now.Forbidden) Comes(now);
        Raises(now, now.Breath, ref rose);
        KeptDown kept = KeptDown;
        while (seconds > 0)
        {
            float piece = MathF.Min(seconds, Ends(now.Values)), left = now.Breath - spends;
            // It never costs more than its whole, so mostly there is nothing to work out.
            if (IsUp && left - now.Values.Holds * piece <= now.Values.BreaksAt + Last) piece = MathF.Min(piece, Lasts(now.Values, left));
            seconds -= piece;
            Goes(piece, now, ref spends, ref broke);
            Comes(now);
            Raises(now, now.Breath - spends, ref rose);
            if (KeptDown != KeptDown.Nothing) kept = KeptDown;
        }
        return new(spends, rose, broke, kept);
    }

    private void Goes(float seconds, in GuardNow now, ref float spends, ref bool broke)
    {
        GuardValues values = now.Values;
        float cost = 0;
        if (IsUp)
        {
            Up += seconds;
            // The values may have changed since, and the whole be shorter now.
            float before = MathF.Min(tires, values.Whole);
            cost = values.Holds * (values.Until(before + seconds) - values.Until(before));
            tires = MathF.Min(before + seconds, values.Whole);
        }
        else (tires, WasDown) = (MathF.Max(0, tires - values.Rests * seconds), MathF.Min(Long, WasDown + seconds));
        float left = now.Breath - spends;
        if (cost > 0 && left - cost <= values.BreaksAt + Last) (Out, cost) = (true, MathF.Max(0, left - values.BreaksAt));
        spends += cost;
        if (Out) Out = left - cost < values.Again;
        // On its way up it counts for a part of this piece only.
        float counts = Does == GuardIs.Rising ? into + seconds - values.CountsFrom * Rising(values) : seconds;
        into += seconds;
        if (IsUp) since += seconds;
        if (Does == GuardIs.Rising && into >= Rising(values) - 1e-6f) (Does, into) = (GuardIs.Up, 0);
        else if (Does == GuardIs.Falling && into >= Falling(values) - 1e-6f) (Does, into) = (GuardIs.Down, 0);
        Stands(values);
        Counted = Counts(values) ? Counted + Math.Clamp(counts, 0, seconds) : 0;
        if (!Out || !IsUp) return;
        Breaks(values);
        broke = true;
    }

    // Down again, if nobody holds it any more and a tap has had its time, or something else needs their arms.
    private void Comes(in GuardNow now)
    {
        if (IsUp && (!held && since >= now.Values.Least - 1e-5f || now.Hands == GuardHands.Taken || now.Forbidden)) Falls(Height, now.Values);
    }

    private void Raises(in GuardNow now, float left, ref bool rose)
    {
        KeptDown = KeptDown.Nothing;
        if (!held && !asked || IsUp) return;
        GuardValues values = now.Values;
        KeptDown = now.Forbidden ? KeptDown.Forbidden
            // One that costs something at once would only twitch.
            : Out || left <= values.BreaksAt + Last && (values.FromStart > 0 || !Fresh(values)) ? KeptDown.Breath
            : now.Hands == GuardHands.Taken || now.Hands == GuardHands.GiveWay && !anew ? KeptDown.Hands
            : KeptDown.Nothing;
        // Whoever can't has to ask again, unless they go on holding it.
        if (KeptDown is KeptDown.Forbidden or KeptDown.Breath) asked = false;
        if (KeptDown != KeptDown.Nothing) return;
        // From wherever it is. Coming down already, it turns round there.
        (Does, into, since, asked) = (GuardIs.Rising, Height * Rising(values), Height * Rising(values), false);
        // One that was asked for again before it had come down at all is no new one.
        if (WasDown > 0) Up = 0;
        Stands(values);
        rose = true;
    }

    /// <summary>What becomes of a blow that comes now, if the game has nothing to say about it. Nothing has happened yet.</summary>
    /// <param name="now">How things are.</param>
    /// <param name="off">Where the striker stands, from <see cref="Off(Vector3, Vector3, Vector3)"/>.</param>
    /// <param name="costs">What it costs to stop this blow once the guard is tired.</param>
    public GuardedBlow Meets(in GuardNow now, float off, float costs)
    {
        GuardValues values = now.Values;
        GuardedBlow blow = new()
        {
            Off = off, Usual = !Counts(values) ? GuardMet.Down : MathF.Abs(off) > values.Covers ? GuardMet.Aside : GuardMet.Stopped, Up = Up, Tired = Tired(values), Fresh = Fresh(values),
        };
        if (blow.Usual != GuardMet.Stopped) return blow;
        (blow.Stops, blow.Costs) = (1, costs * blow.Tired);
        blow.Breaks = Out || blow.Costs > 0 && now.Breath - blow.Costs <= values.BreaksAt + Last;
        return blow;
    }

    /// <summary>The blow has met the guard, which pays for it and may break. Each blow is settled once.</summary>
    /// <param name="now">How things are.</param>
    /// <param name="blow">What <see cref="Meets"/> said, with what the game changed. It gets what it cost.</param>
    public GuardMet Takes(in GuardNow now, ref GuardedBlow blow)
    {
        float over = MathF.Max(0, now.Breath - now.Values.BreaksAt);
        blow.Spends = blow.Breaks ? over : blow.Costs > 0 ? MathF.Min(blow.Costs, MathF.Max(0, over - 2 * Last)) : 0;
        if (blow.Breaks)
        {
            Out = true;
            if (Does != GuardIs.Down) Breaks(now.Values);
        }
        return blow.Stops >= 1 ? blow.Breaks ? GuardMet.Broke : GuardMet.Stopped : blow.Stops > 0 ? GuardMet.Partly : blow.Usual == GuardMet.Stopped ? GuardMet.Through : blow.Usual;
    }

    /// <summary>How far to the right of where somebody looks a spot is, in degrees, and below 0 to the left. Up and down don't count.</summary>
    /// <param name="at">Where they stand.</param>
    /// <param name="looks">Which way they look.</param>
    /// <param name="spot">Where the striker stands, or for a shot any spot on the way it comes.</param>
    public static float Off(Vector3 at, Vector3 looks, Vector3 spot) => MathF.IEEERemainder(Facing.Yaw(spot - at) - Facing.Yaw(looks), MathF.Tau) * 180 / MathF.PI;

    private static float Rising(in GuardValues values) => MathF.Max(.001f, values.Rises);
    private static float Falling(in GuardValues values) => MathF.Max(.001f, values.Falls);

    // It stops nothing any more at once, and is seen to: it is down to where it doesn't count.
    private void Breaks(in GuardValues values) => Falls(values.CountsFrom >= Below ? MathF.Min(Height, values.CountsFrom - Below) : Height, values);

    private void Falls(float from, in GuardValues values)
    {
        if (IsUp) WasDown = 0;
        (Does, into) = (GuardIs.Falling, (1 - from) * Falling(values));
        Stands(values);
        if (!Counts(values)) Counted = 0;
    }

    private void Stands(in GuardValues values) => Height = Does switch
    {
        GuardIs.Rising => Math.Clamp(into / Rising(values), 0, 1),
        GuardIs.Up => 1,
        GuardIs.Falling => 1 - Math.Clamp(into / Falling(values), 0, 1),
        _ => 0,
    };
}
