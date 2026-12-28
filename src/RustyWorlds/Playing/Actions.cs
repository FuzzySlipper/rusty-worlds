using System.Numerics;
using RustyWorlds.Time;

namespace RustyWorlds.Playing;

/// <summary>
/// Everything the player can do here, in one list, and the one way to ask for any of it. Whoever asks, the same is checked,
/// and the same happens.
/// </summary>
/// <param name="sight">What the player sees, for actions done to something.</param>
/// <param name="turn">Turns the player's view to a point.</param>
/// <param name="look">
/// Has the player look about. It is called when something is asked for by name or done to whatever is at hand, and not for the
/// rest, so a game in which nobody does that never looks. Leave it out where they look after every step anyway.
/// </param>
public sealed class Actions(Sight sight, Action<Vector3> turn, Action? look = null)
{
    private readonly List<PlayerAction> all = [];
    private readonly List<Func<IEnumerable<PlayerAction>>> also = [];
    private bool once, looked;

    /// <summary>
    /// What keeps the world from going on, in a sentence, such as that it is paused, or null while it goes on or waits for the
    /// player. Everything but what is <see cref="PlayerAction.WhileHeld"/> is refused then, whoever asks and in whichever way, or
    /// it would come once the world goes on, whatever they did in the meantime. Left out, each action says for itself.
    /// </summary>
    public Func<string?>? Held { get; init; }

    /// <summary>
    /// The game's one answer to whether time passes. It is told of whatever the player begins that takes time
    /// (<see cref="PlayerAction.Takes"/>), so that this takes as long in a pause as in play. Left out, nothing passes in a pause.
    /// </summary>
    public PlayTime? Time { get; init; }

    /// <summary>Every action, in the order in which they were added.</summary>
    public IReadOnlyList<PlayerAction> All
    {
        get
        {
            foreach (Func<IEnumerable<PlayerAction>> source in also)
                foreach (PlayerAction action in source()) Add(action);
            return all;
        }
    }

    public void Add(PlayerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (NoName(action.Name) is string why) throw new ArgumentException(why, nameof(action));
        all.Add(action);
    }

    /// <summary>
    /// Why there can't be an action of this name, or null when there can. The first word of a line is the action and the rest is
    /// whom or what, so it is one word, and none that means something else already. A dot is what a developer's command has.
    /// </summary>
    internal string? NoName(string name) =>
        !IsWord(name) ? $"'{name}' can't be typed as an action: it takes one word without a dot."
        : Has(name) ? $"There is an action '{name}' already."
        : Typist.IsAside(name) ? $"'{name}' can't be an action, because it is a command for whoever types." : null;

    /// <summary>The same as a plain yes or no, for whoever asks at every step.</summary>
    internal bool IsFree(string name) => IsWord(name) && !Has(name) && !Typist.IsAside(name);

    private static bool IsWord(string name)
    {
        foreach (char letter in name) if (char.IsWhiteSpace(letter) || letter == '.') return false;
        return name.Length > 0;
    }

    /// <summary>
    /// Names a source of actions that come to be known while the scene is played, such as what can be done with a thing once it
    /// has been seen. It is asked whenever someone goes through the list, and gives each of them once.
    /// </summary>
    public void Also(Func<IEnumerable<PlayerAction>> source) => also.Add(source ?? throw new ArgumentNullException(nameof(source)));

    /// <summary>
    /// What a typed line asks for, as <see cref="Asked.Read"/> has it, or null for an empty one. A name that is made of two words can
    /// be typed as two: "strike hard wolf" is "strike-hard wolf" in a game that has such an action, unless they know of something
    /// called "hard". A number that belongs to a name isn't how much: "go shop 7" goes to "shop 7" once they know of it.
    /// </summary>
    public Asked? Read(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string[] words = Typist.Words(line);
        Asked? read = Asked.Read(Joined(words) is string name ? string.Join(' ', [name, .. words[2..]]) : line);
        return read is { To: string to, Much: >= 0 and double number } its && number == Math.Floor(number) && $"{to}-{number:0}" is string whole && IsNumbered(whole) ? its with { To = whole, Much = null } : read;
    }

    /// <summary>Whether something they know of has these words for its own name. The number that somebody without a name was given, as in wolf-1, isn't meant.</summary>
    private bool IsNumbered(string whole)
    {
        string[] own = [.. sight.Known.Select(one => one.Thing.Name).Where(name => name.Contains(' '))];
        return Sight.Meant(whole, own).Count > 0;
    }

    /// <summary>The action that the first two words of a line name together, or null when they don't.</summary>
    internal string? Joined(string[] words)
    {
        if (words.Length < 2) return null;
        string name = $"{words[0]}-{words[1]}".ToLowerInvariant();
        return Find(name) is null || Sight.Meant(words[1], sight.Known.Select(one => one.Thing.Name)).Count > 0 ? null : name;
    }

    public PlayerAction? Find(string name) => All.FirstOrDefault(action => action.Name == name);

    /// <summary>Whether there is an action of this name among those known already.</summary>
    internal bool Has(string name)
    {
        foreach (PlayerAction action in all) if (action.Name == name) return true;
        return false;
    }

    /// <summary>What can be done to one thing, whether or not it is near enough now.</summary>
    public IEnumerable<PlayerAction> For(Thing thing) => All.Where(action => action.On is ActsOn.WhatIsSeen or ActsOn.WhatIsKnown && action.Fits?.Invoke(thing) != false);

    /// <summary>
    /// The nearest thing in view and within reach that this can be done to now, or else the nearest of its kind, or null. It is what an action with
    /// <see cref="PlayerAction.Nearest"/> means when it isn't told, so that nothing can be done through a wall.
    /// </summary>
    public string? AtHand(PlayerAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Look();
        string? nearest = null, refused = null;
        float least = action.Reach ?? float.MaxValue, leastRefused = float.MaxValue;
        foreach (ref readonly Thing thing in sight.InView)
        {
            if (Off(thing) is float off && off > least || nearest is not null && off == least || action.Fits?.Invoke(thing) == false) continue;
            // An action that says for itself how near is near enough also says to what it can be done now. What it can't be done to
            // is meant only when there is nothing else, so that they hear why.
            if (action.Reach is null && action.Refuses?.Invoke(new Asked(action.Name, thing.Name) { Id = thing.Id }) is Refusal no)
            {
                if (no.Kind != RefusalKind.TooFar && off < leastRefused) (refused, leastRefused) = (thing.Name, off);
                continue;
            }
            (nearest, least) = (thing.Name, off);
        }
        return nearest ?? refused;
    }

    /// <summary>Does what is asked for, or begins it, and answers null. Or says why not, and then nothing has changed.</summary>
    public Refusal? Ask(Asked asked)
    {
        if (Refuses(ref asked, out PlayerAction? action, out Vector3? at) is Refusal refusal) return refusal;
        if (at is Vector3 point) turn(point);
        action!.Begin(asked);
        if (action.Takes is string takes) Time?.Begins(takes);
        return null;
    }

    /// <summary>Why something asked for wouldn't be done, or null. It asks for nothing.</summary>
    public Refusal? WouldRefuse(Asked asked) => Refuses(ref asked, out _, out _);

    /// <summary>
    /// Asks many things about one moment, such as why each place of a hotbar can't be used, and the player looks about once for all
    /// of them, or not at all. Looking about is by far the dearest part of <see cref="WouldRefuse"/>. Nothing may change meanwhile.
    /// </summary>
    /// <example><code>HotbarPlace[] shown = actions.AtOneLook(() => Enumerable.Range(1, hotbar.Count).Select(hotbar.Look).ToArray());</code></example>
    public T AtOneLook<T>(Func<T> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (once) return ask();
        (once, looked) = (true, false);
        try { return ask(); }
        finally { once = false; }
    }

    private void Look()
    {
        if (once && looked) return;
        look?.Invoke();
        looked = true;
    }

    private Refusal? Refuses(ref Asked asked, out PlayerAction? action, out Vector3? at)
    {
        at = null;
        string name = asked.Do;
        // What they see now may have an action that they didn't know of.
        if (asked.To is not null || asked.Id is not null || !Has(name)) Look();
        action = Find(name);
        if (action is null) return new(RefusalKind.NoSuchCommand, $"There is no command '{name}' here.") { Meant = [.. all.Select(one => one.Name)] };
        if (Misput(action, asked) is string form) return new(RefusalKind.NoSuchCommand, form) { Meant = [action.Form] };
        if (asked is { To: null, Id: string pointed })
        {
            // The key asks for the very thing they point at, if only at a corner of it, and their view stays where it is.
            foreach (Sighting one in sight.Known) if (one.Thing.Id == pointed) asked = asked with { To = one.Thing.Name };
        }
        else if (asked.To is string word)
        {
            string? id = null, meant = action.Choices?.Invoke().FirstOrDefault(choice => choice.Equals(word, StringComparison.OrdinalIgnoreCase));
            Refusal? unclear = meant is not null ? null : action.On == ActsOn.AChoice ? Choose(action, word, out meant) : Point(action, word, out meant, out id, out at);
            if (unclear is not null) return unclear;
            asked = asked with { To = meant, Id = id };
        }
        else if (action.Nearest)
        {
            if (AtHand(action) is not string nearest) return Speaks(action, asked) ?? new(RefusalKind.TooFar, $"To {action.Name} you have to {(action.Reach is float near ? $"be within {near:0.#} m of" : "see")} someone or something.") { Meant = Names(action) };
            sight.Knows(nearest, out Sighting beside);
            asked = asked with { To = nearest, Id = beside.Thing.Id };
        }
        return Speaks(action, asked);
    }

    /// <summary>What speaks against it now, once it is clear what was asked for.</summary>
    private Refusal? Speaks(PlayerAction action, in Asked asked) =>
        !action.WhileHeld && Held?.Invoke() is string held ? new(RefusalKind.QuestionWaiting, held) : action.Refuses?.Invoke(asked);

    /// <summary>What is wrong with the way it is asked for, if anything.</summary>
    private static string? Misput(PlayerAction action, in Asked asked) => asked switch
    {
        { To: not null } when action.On == ActsOn.Nothing => $"You can't say to whom or what: {action.Form}.",
        { To: null, Id: null } when action.NeedsOne => $"Say to whom or what: {action.Form}.",
        { Much: not null } when action.Much is null => $"You can't say how much: {action.Form}.",
        { Much: null } when action.NeedsMuch => $"Say how many {action.Much!.Unit}: {action.Form}.",
        { Much: double much } when !(much >= action.Much!.Least && much <= action.Much.Most) => double.IsInfinity(action.Much.Most) ? $"It takes at least {action.Much.Least:0.##}." : $"It takes from {action.Much.Least:0.##} to {action.Much.Most:0.##} {action.Much.Unit}.",
        _ => null,
    };

    /// <summary>What the player means by a word that fits none of an action's choices exactly.</summary>
    private static Refusal? Choose(PlayerAction action, string word, out string? meant)
    {
        IReadOnlyList<string> all = [.. action.Choices?.Invoke() ?? []], found = Sight.Meant(word, all);
        meant = found.Count == 1 ? found[0] : null;
        return found.Count switch
        {
            0 => new(RefusalKind.NothingByThatName, all.Count == 0 ? $"There is nothing here to {action.Name}." : $"There is no '{word}' to {action.Name}.") { Meant = all },
            1 => null,
            _ => new(RefusalKind.WhichOne, $"Which one do you mean by '{word}'?") { Meant = found },
        };
    }

    /// <summary>What the player means by a word among what they see or know, and whether this can be done to it from here.</summary>
    private Refusal? Point(PlayerAction action, string word, out string? meant, out string? id, out Vector3? at)
    {
        (meant, id, at) = (null, null, null);
        IReadOnlyList<string> known = Sight.Meant(word, sight.Known.Select(one => one.Thing.Name));
        // Of several of a kind, the one in view is meant.
        IReadOnlyList<string> found = known.Count > 1 && known.Where(sight.Sees).ToArray() is { Length: > 0 } seen ? seen : known;
        if (found.Count == 0) return new(RefusalKind.NothingByThatName, action.Unknown?.Invoke(word) ?? $"You know of no '{word}' here.") { Meant = Names(action) };
        if (found.Count > 1)
        {
            // Of several in view, the one that it can be done to from here is meant.
            string[] near = [.. found.Where(name => IsNear(action, name))];
            // And where that is so of more than one, as with a walk, the one that they stand beside.
            if (near.Length > 1) near = [.. near.Where(name => sight.Knows(name, out Sighting its) && Off(its.Thing) <= Beside)];
            if (near.Length != 1) return new(RefusalKind.WhichOne, $"Which one do you mean by '{word}'?") { Meant = found };
            found = near;
        }
        sight.Knows(found[0], out Sighting one);
        if (action.On == ActsOn.WhatIsSeen && !one.InView) return new(RefusalKind.NothingByThatName, $"You don't see {found[0]} now.") { Meant = Names(action) };
        if (action.Fits?.Invoke(one.Thing) == false) return new(RefusalKind.AgainstTheRules, action.Unfit?.Invoke(one.Thing) ?? $"'{action.Name}' can't be done to {found[0]}.") { Meant = Instead(action, one.Thing) };
        if (action.Reach is float reach && Off(one.Thing) is float off && off > reach)
            return new(RefusalKind.TooFar, $"{found[0]} is {off:0.#} m away, and to {action.Name} you have to be within {reach:0.#} m.");
        (meant, id) = (found[0], one.Thing.Id);
        if (action.On == ActsOn.WhatIsSeen) at = one.Thing.Middle;
        return null;
    }

    /// <summary>As far off as what somebody stands beside is at most, in metres.</summary>
    private const float Beside = 2.5f;

    /// <summary>Whether an action is meant for something and that isn't too far away for it.</summary>
    private bool IsNear(PlayerAction action, string name) =>
        sight.Knows(name, out Sighting one) && action.Fits?.Invoke(one.Thing) != false && !(action.Reach < Off(one.Thing))
        && action.Refuses?.Invoke(new Asked(action.Name, name) { Id = one.Thing.Id })?.Kind != RefusalKind.TooFar;

    /// <summary>What else could be done to a thing from here, as it is typed.</summary>
    internal string[] Instead(PlayerAction action, Thing thing) =>
        [.. For(thing).Where(other => other != action && WouldRefuse(new(other.Name, thing.Name)) is null).Select(other => $"{other.Name} {thing.Name}")];

    /// <summary>How far off a thing's body is across the floor.</summary>
    private float Off(in Thing thing)
    {
        Vector3 way = thing.Feet - sight.Eyes;
        return MathF.Max(0, new Vector2(way.X, way.Z).Length() - thing.Body.Radius);
    }

    private string[] Names(PlayerAction action) =>
        [.. sight.Known.Where(one => (one.InView || action.On == ActsOn.WhatIsKnown) && action.Fits?.Invoke(one.Thing) != false).Select(one => one.Thing.Name), .. action.Choices?.Invoke() ?? []];
}
