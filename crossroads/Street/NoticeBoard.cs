using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Reading;

namespace Crossroads.Street;

/// <summary>
/// The street's own kind of thing, which nothing in Worlds and nothing else here knows of: a board with notices to read one
/// after another. This file and the line that hangs it on the wall are all there is to it.
/// </summary>
/// <param name="says">Has whoever reads it hear the words.</param>
/// <param name="reads">Told who read which.</param>
/// <param name="notices">What hangs there.</param>
internal sealed class NoticeBoard(Action<Asking, string> says, Action<ActorId, Text> reads, params Text[] notices) : IOffersUses, IKeeps, IShows
{
    internal static readonly Verb Reads = new("read", "Reads what is written there. On a board that is the next notice.");
    private int read;

    public IReadOnlyList<Verb> Verbs { get; } = [Reads];
    public string Part => "notices";

    public void Offer(in Asking asking, List<Use> uses) => uses.Add(new(Reads, read < notices.Length ? "Read the board" : "Read the board again"));

    public string? Do(in Asking asking, Verb verb)
    {
        Text notice = notices[read++ % notices.Length];
        says(asking, $"The board says: \"{notice.Words}\"");
        reads(asking.Who, notice);
        return null;
    }

    public void Show(List<Fact> facts) => facts.Add(new Fact("notices", notices.Length, $"{notices.Length} notices hang there"));
    public string? Read() => read == 0 ? null : $"{read}";
    public void Restore(string kept) => read = int.Parse(kept, System.Globalization.CultureInfo.InvariantCulture);
}
