using System.Numerics;
using System.Runtime.InteropServices;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>What a scene says of itself, for whoever plays it without seeing it. It says what is so. <see cref="Sight"/> works out what of that the player knows.</summary>
public interface ISightRules
{
    /// <summary>The player's own name in what happens.</summary>
    string Self { get; }

    /// <summary>
    /// Adds everything here that could be noticed, whether or not it can be now, but for the player. It is asked at every step
    /// while someone plays in words, so it gives plain values and works out nothing.
    /// </summary>
    void About(List<Thing> things);

    /// <summary>Whether something other than a wall or a shut door hides it from there: darkness, fog, leaves.</summary>
    bool Hides(Vector3 eyes, in Thing thing) => false;

    /// <summary>Adds what shows of one of them to whoever sees it. It is asked only of what is in view, when the player is told.</summary>
    void Describe(string name, List<Fact> facts) { }

    /// <summary>Adds what the player knows of themselves and of the scene as a whole: how they are, the hour, the weather.</summary>
    void Here(List<Fact> facts) { }

    /// <summary>Adds what has happened after the one with this number, in order.</summary>
    void HappenedSince(long number, List<Happening> happenings) { }
}

/// <summary>Something the player sees now or has seen before.</summary>
/// <param name="Thing">What it is, and where it was when they last saw it.</param>
/// <param name="InView">Whether they see it now.</param>
/// <param name="SeenAt">When they last saw it, by the time <see cref="Sight.Look"/> was given.</param>
public readonly record struct Sighting(Thing Thing, bool InView, double SeenAt);

/// <summary>What the player has seen and how much of what happened they have been told, as plain values for a save.</summary>
public sealed record SightState(IReadOnlyList<Sighting> Known, long Read, long Noticed);

/// <summary>
/// What the player can see and hear, and the only place that decides it. Whatever tells a player who doesn't see the picture
/// what is about, or stops because something came into view, asks here.
/// <para>They see all round them, since turning takes no time, and as far as nothing solid stands between. What they have
/// seen they remember, where they last saw it. It costs nothing until someone asks it to look.</para>
/// </summary>
/// <param name="rules">What the scene says of itself.</param>
/// <param name="ground">What stands between two points: the scene's walls, and its shut doors if it was given them.</param>
public sealed class Sight(ISightRules rules, WalkGround ground)
{
    private readonly List<Thing> about = [], view = [];
    private readonly HashSet<string> before = new(StringComparer.Ordinal), now = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Sighting> known = new(StringComparer.Ordinal);
    private readonly List<Happening> happened = [];
    private readonly List<Noticed> noticed = [];
    private long read, count;

    public ISightRules Rules => rules;
    public WalkGround Ground => ground;

    /// <summary>Where the player looked from last.</summary>
    public Vector3 Eyes { get; private set; }

    /// <summary>What is in view, as of the last look.</summary>
    public ReadOnlySpan<Thing> InView => CollectionsMarshal.AsSpan(view);

    /// <summary>Everything seen so far, in the order in which it was first seen.</summary>
    public IReadOnlyCollection<Sighting> Known => known.Values;

    /// <summary>How many things that happened they have noticed so far.</summary>
    public long Noticed => count;

    /// <summary>What the player noticed since the look before, in order.</summary>
    public IReadOnlyList<Noticed> News => noticed;

    /// <summary>Whether something is in view that wasn't at the look before.</summary>
    public bool Came(string name) => now.Contains(name) && !before.Contains(name);

    public bool Sees(string name) => now.Contains(name);
    public bool Knows(string name, out Sighting sighting) => known.TryGetValue(name, out sighting);

    /// <summary>Whether they see the spot where they last saw something, and it isn't there any more.</summary>
    public bool Missing(in Sighting last) => !last.InView && Clear(Eyes, last.Thing) && !rules.Hides(Eyes, last.Thing);

    /// <summary>
    /// Looks about and listens. While someone plays in words it is called after every step, because what is behind a wall in the
    /// next one may have been seen in this one. It changes nothing in the game.
    /// </summary>
    /// <param name="eyes">Where the player's eyes are.</param>
    /// <param name="at">The time, however the caller counts it, that what is seen now is marked with.</param>
    public void Look(Vector3 eyes, double at)
    {
        Eyes = eyes;
        about.Clear();
        view.Clear();
        noticed.Clear();
        before.Clear();
        before.UnionWith(now);
        now.Clear();
        rules.About(about);
        foreach (ref readonly Thing thing in CollectionsMarshal.AsSpan(about))
        {
            if (!Clear(eyes, thing) || rules.Hides(eyes, thing)) continue;
            if (!now.Add(thing.Name)) throw new InvalidOperationException($"Two things here are called '{thing.Name}'. Each needs a name of its own.");
            view.Add(thing);
            known[thing.Name] = new Sighting(thing, true, at);
        }
        foreach (string gone in before)
            if (!now.Contains(gone) && known.TryGetValue(gone, out Sighting last)) known[gone] = last with { InView = false };
        Listen(eyes);
    }

    /// <summary>
    /// The names among these that someone may mean by a word: that very name, or else every name that begins with it, so that
    /// "wolf" means wolf-1 as long as there is no other.
    /// </summary>
    public static IReadOnlyList<string> Meant(string word, IEnumerable<string> names)
    {
        List<string> meant = [];
        foreach (string name in names)
        {
            if (name.Equals(word, StringComparison.OrdinalIgnoreCase)) return [name];
            if (name.StartsWith(word, StringComparison.OrdinalIgnoreCase) && name[word.Length] == '-') meant.Add(name);
        }
        return meant;
    }

    public SightState Read() => new([.. known.Values], read, count);

    /// <summary>Goes on from what was seen before a save. Look before asking it anything.</summary>
    public void Restore(SightState state)
    {
        known.Clear();
        now.Clear();
        foreach (Sighting sighting in state.Known)
        {
            known.Add(sighting.Thing.Name, sighting);
            if (sighting.InView) now.Add(sighting.Thing.Name);
        }
        (read, count) = (state.Read, state.Noticed);
    }

    /// <summary>Whether nothing solid stands before a thing's middle, or before its top, for one who looks over a low wall.</summary>
    private bool Clear(Vector3 eyes, in Thing thing) =>
        Reaches(eyes, thing.Middle, thing.Body.Radius) || Reaches(eyes, thing.Feet + Vector3.UnitY * (thing.Body.Height * .95f), thing.Body.Radius);

    /// <summary>A look ends at the outside of a thing: what is solid itself, or stands in a wall, would otherwise hide itself.</summary>
    private bool Reaches(Vector3 eyes, Vector3 point, float radius)
    {
        Vector3 way = point - eyes;
        float far = way.Length();
        return far <= radius || !ground.Blocked(eyes, point - way * (radius / far));
    }

    private void Listen(Vector3 eyes)
    {
        happened.Clear();
        rules.HappenedSince(read, happened);
        foreach (Happening one in happened)
        {
            read = one.Number;
            bool who = Aware(one.Who), by = Aware(one.By);
            if (one.Who is null && one.By is null || who || by)
                noticed.Add(new Noticed(one with { Number = ++count, Said = Unnamed(Unnamed(one.Said, one.Who, who), one.By, by), Who = who ? one.Who : null, By = by ? one.By : null }, null));
            else if (one.Sound is string sound && Vector3.Distance(eyes, one.Where) <= one.Carries)
                noticed.Add(new Noticed(new Happening(++count, one.At, "sound", $"You hear {sound}."), one.Where - eyes));
        }

        // Whoever was in view a moment ago may have left by what happened.
        bool Aware(string? name) => name is not null && (name == rules.Self || now.Contains(name) || before.Contains(name));
    }

    /// <summary>Puts "someone" for a name wherever it stands as a word, unless the player knows who it is.</summary>
    private static string Unnamed(string said, string? name, bool known)
    {
        if (name is null || known) return said;
        for (int at = said.IndexOf(name, StringComparison.Ordinal); at >= 0; at = said.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            int end = at + name.Length;
            if (at > 0 && InName(said[at - 1]) || end < said.Length && InName(said[end])) continue;
            said = string.Concat(said.AsSpan(0, at), at == 0 ? "Someone" : "someone", said.AsSpan(end));
        }
        return said;

        static bool InName(char letter) => char.IsLetterOrDigit(letter) || letter == '-';
    }
}
