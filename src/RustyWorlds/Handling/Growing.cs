using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>What grows on something, such as berries on a bush.</summary>
/// <param name="Item">What it is.</param>
/// <param name="Many">How many there are when nobody has picked any.</param>
/// <param name="Each">How long it takes until another one has grown, on the game's clock (<see cref="Roster.Now"/>).</param>
public readonly record struct Crop(ItemDefinitionId Item, ulong Many, double Each);

/// <summary>Something that has been picked, and hasn't grown back yet.</summary>
/// <param name="What">What it was picked from, by the name the game has for it.</param>
/// <param name="Left">How many were left.</param>
/// <param name="Since">Since when the next one grows.</param>
public sealed record Picked(string What, ulong Left, double Since);

/// <summary>
/// What the land gives, and what has been picked of it. Only that is remembered, and once all of it has grown back it is forgotten: a
/// thousand bushes nobody has touched cost nothing and are in no save.
/// <para>How many there are follows from when they were picked and what time it is. So it is the same whether somebody watches, sleeps
/// or is far away, and what grows needs nothing done in a step. What is picked is new in the world and comes from nobody, in one
/// <see cref="Deal"/>. If less fits, less is picked, and the rest stays where it grows.</para>
/// </summary>
/// <param name="contents">What everybody carries, and the clock.</param>
/// <param name="of">What grows on something by its name, or null for nothing, as in winter. It may say something else tomorrow.</param>
public sealed class Growing(Contents contents, Func<string, Crop?> of)
{
    private readonly Dictionary<string, (ulong Left, double Since)> picked = [];

    /// <summary>What the game knows about new ones that lie in stacks (<see cref="ContainerEdit.Add"/>), such as until when they are good.</summary>
    public Func<ItemDefinitionId, object?>? Given { get; init; }

    /// <summary>How many there are on something now.</summary>
    public ulong On(string what) => of(what) is Crop crop ? Now(what, crop).Left : 0;

    /// <summary>When the next one will have grown, or null where nothing is missing.</summary>
    public double? NextAt(string what) => of(what) is Crop crop && Now(what, crop) is var now && now.Left < crop.Many ? now.Since + crop.Each : null;

    /// <summary>Why nothing could be picked, or null if something could. It is <see cref="ContainerStop.SourceShort"/> while there is none.</summary>
    public Refused? WhyNot(string what, Party to) => Part(what, to, ulong.MaxValue) is Goes part ? contents.WhyNot(new Deal(part)) : new(ContainerStop.SourceShort);

    /// <summary>Somebody picks what there is, or so many of it, and gets as many as fit. Null when that is none.</summary>
    /// <param name="what">What it grows on.</param>
    /// <param name="to">Who gets them.</param>
    /// <param name="why">Why there are none.</param>
    /// <param name="most">How many they want at the most.</param>
    public Handover? Pick(string what, Party to, out Refused? why, ulong most = ulong.MaxValue)
    {
        if (Part(what, to, most) is not Goes part)
        {
            why = new(ContainerStop.SourceShort);
            return null;
        }
        if (contents.Do(new Deal(part), out why) is not Handover done) return null;
        (ulong left, double since) = Now(what, of(what)!.Value);
        // Whatever else has grown back by now needn't be remembered either.
        foreach (string one in picked.Keys.ToArray()) if (IsWhole(one)) picked.Remove(one);
        if (done.Count(part) is > 0 and ulong went) picked[what] = (left - went, since);
        return done;
    }

    private Goes? Part(string what, Party to, ulong most) =>
        most > 0 && of(what) is Crop crop && Now(what, crop).Left is > 0 and ulong there ? new Goes(Party.Nobody, to, crop.Item, Math.Min(there, most)) { AsFarAsItFits = true, Given = Given?.Invoke(crop.Item) } : null;

    /// <summary>How many there are now, and since when the next one grows. Where nothing is missing it begins now.</summary>
    private (ulong Left, double Since) Now(string what, in Crop crop)
    {
        double now = contents.Now;
        if (!picked.TryGetValue(what, out (ulong Left, double Since) had) || had.Left >= crop.Many) return (crop.Many, now);
        double grown = crop.Each > 0 ? Math.Max(0, Math.Floor((now - had.Since) / crop.Each)) : double.PositiveInfinity;
        return grown >= crop.Many - had.Left ? (crop.Many, now) : (had.Left + (ulong)grown, had.Since + grown * crop.Each);
    }

    private bool IsWhole(string what) => of(what) is Crop crop && Now(what, crop).Left >= crop.Many;

    /// <summary>What has been picked and hasn't grown back, for a save. Nothing changes by it.</summary>
    public IReadOnlyList<Picked> Read() => [.. picked.Where(one => !IsWhole(one.Key)).OrderBy(one => one.Key, StringComparer.Ordinal).Select(one => new Picked(one.Key, one.Value.Left, one.Value.Since))];

    public void Restore(IEnumerable<Picked> had)
    {
        ArgumentNullException.ThrowIfNull(had);
        picked.Clear();
        foreach (Picked one in had) picked[one.What] = (one.Left, one.Since);
    }
}
