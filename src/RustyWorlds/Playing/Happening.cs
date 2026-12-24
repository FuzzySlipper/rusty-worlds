using System.Numerics;

namespace RustyWorlds.Playing;

/// <summary>One thing that happened in a scene, whether or not the player could know of it.</summary>
/// <param name="Number">Counts up by one and never comes again, also after a save, so that a reader can tell new from old.</param>
/// <param name="At">When, by the game's clock.</param>
/// <param name="What">Of what kind it is, in a word: "hit", "death", "weather".</param>
/// <param name="Said">The whole of it in words, with names as <see cref="Thing.Name"/> has them.</param>
public sealed record Happening(long Number, double At, string What, string Said)
{
    /// <summary>
    /// Whom it happened to, and who did it, by name. One that names nobody, such as rain, is for anyone to know.
    /// </summary>
    public string? Who { get; init; }
    public string? By { get; init; }

    /// <summary>Whether it hurt whoever it happened to.</summary>
    public bool Hurts { get; init; }

    /// <summary>What with, or for what reason.</summary>
    public string? Why { get; init; }

    /// <summary>What someone near hears of it who doesn't see it, such as "a blow", where that was, and how far off it can be heard.</summary>
    public string? Sound { get; init; }
    public Vector3 Where { get; init; }
    public float Carries { get; init; }
}

/// <summary>Something that happened, as far as the player noticed it.</summary>
/// <param name="Happening">
/// What they know of it. Its number counts what the player has noticed, so that a gap never tells of something they missed.
/// Anyone they didn't see is "someone" in the words and left out of the rest, and of what was only heard there is just the sound.
/// </param>
/// <param name="Heard">Which way and how far off it was, for something only heard.</param>
public readonly record struct Noticed(Happening Happening, Vector3? Heard);

/// <summary>What has happened in a scene, numbered as it happens. It keeps the last of it, for whoever reads a little later.</summary>
/// <param name="kept">How many it keeps.</param>
public sealed class Happenings(int kept)
{
    private readonly List<Happening> last = [];

    /// <summary>How many things have happened so far.</summary>
    public long Count { get; private set; }

    /// <summary>The last of them, in order.</summary>
    public IReadOnlyList<Happening> Last => last;

    /// <summary>Writes down that something has happened, and gives it the next number.</summary>
    public Happening Add(Happening happening)
    {
        if (last.Count == kept) last.RemoveAt(0);
        last.Add(happening with { Number = ++Count });
        return last[^1];
    }

    /// <summary>Adds those after the one with this number.</summary>
    public void Since(long number, List<Happening> into)
    {
        for (int i = (int)Math.Max(0, last.Count - (Count - number)); i < last.Count; i++) into.Add(last[i]);
    }

    /// <summary>Goes on from a save.</summary>
    public void Restore(long count, IEnumerable<Happening> happenings)
    {
        last.Clear();
        last.AddRange(happenings);
        Count = count;
    }
}
