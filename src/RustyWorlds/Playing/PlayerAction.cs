using System.Globalization;

namespace RustyWorlds.Playing;

/// <summary>What the player asks for: what to do, to whom or what, and how much. A key, a typed word, a button on a screen and a test all ask with one.</summary>
/// <param name="Do">The action's name.</param>
/// <param name="To">Whom or what it is done to, or null for whatever it does by itself.</param>
/// <param name="Much">How much, in the action's own unit.</param>
public readonly record struct Asked(string Do, string? To = null, double? Much = null)
{
    /// <summary>
    /// Which thing <see cref="To"/> means, by <see cref="Thing.Id"/>. Whoever asks says a name, and <see cref="Actions"/> fills this
    /// in for whoever does it. The key for using things says this and no name.
    /// </summary>
    public string? Id { get; internal init; }

    /// <summary>
    /// What a typed line asks for, or null for an empty one: the action first, a number for how much, and whatever else there is
    /// for whom or what. "go inn door" means the inn-door, and "deal with the keeper" the same as "deal keeper".
    /// </summary>
    public static Asked? Read(string line)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return null;
        List<string> to = [];
        double? much = null;
        foreach (string word in Named(words))
        {
            if (much is null && double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)) much = number;
            else to.Add(word);
        }
        return new Asked(words[0].ToLowerInvariant(), to.Count == 0 ? null : string.Join('-', to), much);
    }

    /// <summary>What a line says after its first word, without the "to", "at", "with" and "the" one would say before a name.</summary>
    internal static IEnumerable<string> Named(IEnumerable<string> words) => words.Skip(1).SkipWhile(word => word.ToLowerInvariant() is "to" or "at" or "with" or "the");

    /// <summary>The line that asks for the same.</summary>
    public override string ToString() =>
        string.Join(' ', ((string?[])[Do, To, Much?.ToString("0.############", CultureInfo.InvariantCulture)]).Where(word => word is not null));
}

/// <summary>What an action can be done to.</summary>
public enum ActsOn
{
    Nothing,

    /// <summary>Something in view. The player turns to it first.</summary>
    WhatIsSeen,

    /// <summary>Something the player has seen, wherever it was then.</summary>
    WhatIsKnown,

    /// <summary>One of the words the action itself offers, such as a direction or what lies in a chest.</summary>
    AChoice,
}

/// <summary>How much of something an action takes: its unit, the least of it, and the most, if there is any.</summary>
public sealed record Amount(string Unit, double Least, double Most = double.PositiveInfinity)
{
    /// <summary>
    /// Optional current upper bound for a given choice (such as how many sacks of grain lie in an open wagon), so the radial's
    /// amount ring knows what Half and All mean right now. Null falls back to <see cref="Most"/>.
    /// </summary>
    public Func<string?, double?>? Available { get; init; }
}

/// <summary>
/// Where an action belongs on the command ring (<see cref="Commands.Ring"/>), without the scene building a ring of its own.
/// Places depend only on what is declared: an entry keeps its direction and leaves it empty when it doesn't apply.
/// </summary>
/// <param name="Heading">The heading it sits under (such as "Wagon" or "Meeting"). A heading with one declared entry shows that entry itself.</param>
/// <param name="Place">Fixed 0-based direction clockwise from top within its heading, or null for declared order.</param>
/// <param name="Words">Short label on the ring when the action's own name doesn't do, or null to format from its name.</param>
public sealed record RadialPlace(string Heading, int? Place = null, string? Words = null)
{
    /// <summary>
    /// Optional check for when an entry or choice shouldn't appear at all (leaving its declared direction empty rather than dimmed).
    /// Null means it stays in its direction, dimmed with <see cref="PlayerAction.Refuses"/> when it can't be done now.
    /// </summary>
    public Func<Asked, bool>? When { get; init; }

    /// <summary>Optional display label for one choice of an <see cref="ActsOn.AChoice"/> or portion action when the raw word doesn't do.</summary>
    public Func<string, string>? ChoiceWords { get; init; }
}

/// <summary>One thing the player can do, once for everything that can ask for it.</summary>
/// <param name="name">Its name in one word, as the game's screens have it.</param>
/// <param name="says">What it does, in a line for whoever looks through the list.</param>
/// <param name="does">Begins it. It is called only when nothing speaks against it.</param>
public sealed class PlayerAction(string name, string says, Action<Asked> does)
{
    public string Name => name;
    public string Says => says;

    /// <summary>What it can be done to, and whether it has to be told. Left out, the action itself knows whom or what it means.</summary>
    public ActsOn On { get; init; }
    public bool NeedsOne { get; init; }

    /// <summary>
    /// Whether it means the nearest thing it can be done to when it isn't told: one in view and within <see cref="Reach"/>. The
    /// action is then asked for with that one's name, but the player's view stays where it is.
    /// </summary>
    public bool Nearest { get; init; }

    /// <summary>Whether it is meant for such a thing. Null means anything.</summary>
    public Func<Thing, bool>? Fits { get; init; }

    /// <summary>Why it can't be done to a thing it isn't meant for, in words that say what can be done instead. Null, or a null answer, leaves a plain no.</summary>
    public Func<Thing, string?>? Unfit { get; init; }

    /// <summary>What to say to a name that is none of a thing here, such as of something that can't be picked out by itself. Null, or a null answer, says only that.</summary>
    public Func<string, string?>? Unknown { get; init; }

    /// <summary>The words it offers now, for <see cref="ActsOn.AChoice"/>. An action done to things may offer some besides, such as "north".</summary>
    public Func<IEnumerable<string>>? Choices { get; init; }

    /// <summary>Whether it is one of the plain controls, which are there all the time and needn't be offered again and again.</summary>
    public bool Plain { get; init; }

    /// <summary>How near the player has to be to what it is done to, in metres from its body.</summary>
    public float? Reach { get; init; }

    /// <summary>How much of what it takes, or null for an action that has no amount, and whether it has to be told.</summary>
    public Amount? Much { get; init; }
    public bool NeedsMuch { get; init; }

    /// <summary>
    /// What it takes time for: the line in <see cref="Time.PlayTime"/> that goes on until the player can do something else. Null
    /// when it takes no time in play.
    /// </summary>
    public string? Takes { get; init; }

    /// <summary>
    /// Whether it can be asked for while <see cref="Actions.Held"/> says that nothing can: it takes no part in the world, such as
    /// turning the view or ending the pause, or it says for itself what can be done then.
    /// </summary>
    public bool WhileHeld { get; init; }

    /// <summary>Why it can't be done now, or null. It changes nothing.</summary>
    public Func<Asked, Refusal?>? Refuses { get; init; }

    /// <summary>Whether somebody would mind doing this (requiring a hold on the radial). Null means nobody minds.</summary>
    public Func<Asked, bool>? Minded { get; init; }

    /// <summary>Where this action belongs on the command ring, or null when it doesn't appear there by itself.</summary>
    public RadialPlace? Radial { get; init; }

    /// <summary>How it is asked for: "strike [who]", "rest [hours]", "hold &lt;forward|back&gt; &lt;seconds&gt;".</summary>
    public string Form
    {
        get
        {
            string? one = On switch
            {
                ActsOn.Nothing => null,
                ActsOn.AChoice => Choices is null ? "which" : string.Join('|', Choices()) is { Length: > 0 } words ? words : "which",
                _ => Choices is null ? "who or what" : $"who or what|{string.Join('|', Choices())}",
            };
            return string.Join(' ', ((string?[])[name, Put(one, NeedsOne), Put(Much?.Unit, NeedsMuch)]).Where(part => part is not null));

            static string? Put(string? part, bool needed) => part is null ? null : needed ? $"<{part}>" : $"[{part}]";
        }
    }

    internal void Begin(in Asked asked) => does(asked);
}
