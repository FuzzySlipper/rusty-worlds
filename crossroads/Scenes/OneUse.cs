using RustyWorlds.Handling;

namespace Crossroads.Scenes;

/// <summary>A part with a single use that a scene puts to something it has already, such as hiring a room at the inn's door.</summary>
/// <param name="use">The use, as it is while nothing speaks against it.</param>
/// <param name="does">Does it for whoever asked. Null when it is done, or why it came to nothing.</param>
internal sealed class OneUse(Use use, Func<Asking, string?> does) : IOffersUses
{
    /// <summary>Why it can't be done now, in a sentence that is ready made, or null when it can.</summary>
    internal Func<string?>? WhyNot { get; init; }

    /// <summary>Whether there is such a use at all now, or null when there always is.</summary>
    internal Func<bool>? When { get; init; }

    public IReadOnlyList<Verb> Verbs { get; } = [use.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (When?.Invoke() != false) uses.Add(WhyNot is null ? use : use with { WhyNot = WhyNot() });
    }

    public string? Do(in Asking asking, Verb verb) => does(asking);
}
