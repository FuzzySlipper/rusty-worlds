using System.Numerics;
using System.Runtime.InteropServices;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>Where someone looks from, and which way they face.</summary>
/// <param name="Eyes">Where their eyes are.</param>
/// <param name="Forward">Which way they face. How long it is doesn't matter.</param>
public readonly record struct Gaze(Vector3 Eyes, Vector3 Forward)
{
    /// <summary>Whether a point is behind them, more than a quarter turn away across the floor.</summary>
    public bool Behind(Vector3 point) => (point.X - Eyes.X) * Forward.X + (point.Z - Eyes.Z) * Forward.Z < 0;
}

/// <summary>What a scene says of itself, for whoever plays it without seeing it. It says what is so. <see cref="Sight"/> works out what of that the player knows.</summary>
public interface ISightRules
{
    /// <summary>The player's own <see cref="Thing.Id"/> in what happens, and what they are called in it.</summary>
    string Self { get; }

    /// <summary>
    /// Adds everything here that could be noticed, whether or not it can be now, but for the player. It is asked at every step
    /// while someone plays in words, so it gives plain values and works out nothing.
    /// </summary>
    void About(List<Thing> things);

    /// <summary>
    /// Where the coordinates of a place begin in the scene, or null while it isn't on the ground that the player is on, such as the
    /// street for someone in a cellar. It is asked about the places that things are in (<see cref="Thing.Place"/>). A game that
    /// doesn't tell places apart leaves it at null for every place, and the player remembers everything by where it is in the scene.
    /// </summary>
    Vector3? BeginningOf(string place) => null;

    /// <summary>
    /// Whether the observer currently has a live resident body in the scene. Return false while travelling off-scene
    /// (for example <see cref="Places.Locations.HasLiveBody"/> during <see cref="Roads.RoadTravel"/>) so physical
    /// entities and sounds near an abandoned departure body never leak into sight or hearing while map-only items and
    /// direct player happenings still appear.
    /// </summary>
    bool HasLiveBody => true;

    /// <summary>How far the player can make anything out, in metres. A game with fog or darkness says less.</summary>
    float Farthest => float.PositiveInfinity;

    /// <summary>Whether something is hidden from the player although nothing stands before it: by darkness, leaves, or because it is behind them.</summary>
    bool Hides(in Gaze from, in Thing thing) => false;

    /// <summary>Adds what shows of one of them, by <see cref="Thing.Id"/>, to whoever sees it. It is asked only of what is in view, when the player is told.</summary>
    void Describe(string id, List<Fact> facts) { }

    /// <summary>Adds what the player knows of themselves and of the scene as a whole: how they are, the hour, the weather.</summary>
    void Here(List<Fact> facts) { }

    /// <summary>Adds what has happened after the one with this number, in order.</summary>
    void HappenedSince(long number, List<Happening> happenings) { }

    /// <summary>
    /// Puts something that happened in a sentence. It is given what the player knows of it: whoever they see by the name they have
    /// for them, whoever they don't as <see cref="Sight.Someone"/>, and themselves as <see cref="Self"/>. The sentence is made from
    /// that alone, and asks the scene for nothing more.
    /// </summary>
    string Say(Happening known) => $"{known.What}.";
}

/// <summary>Something the player sees now or has seen before.</summary>
/// <param name="Thing">What it is, and where it was when they last saw it.</param>
/// <param name="InView">Whether they see it now.</param>
/// <param name="SeenAt">When they last saw it, by the time <see cref="Sight.Look"/> was given.</param>
public readonly record struct Sighting(Thing Thing, bool InView, double SeenAt)
{
    /// <summary>Where it was in the coordinates of its place, which stay the same whatever is loaded. Null in a game that doesn't tell places apart.</summary>
    public Spot? At { get; init; }

    /// <summary>Whether it isn't on the ground that the player is on. Then where it is in the scene says nothing.</summary>
    public bool Elsewhere { get; init; }
}

/// <summary>How much of a thing can be seen from somewhere.</summary>
internal enum Showing
{
    Nothing,

    /// <summary>Its top, such as the head of somebody behind a low wall.</summary>
    Top,
    Whole,
}

/// <summary>What the player has seen, here and elsewhere, and how much of what happened they have been told, as plain values for a save.</summary>
public sealed record SightState(IReadOnlyList<Sighting> Known, long Read, long Noticed);

/// <summary>
/// What the player can see and hear, and the only place that decides it. Whatever tells a player who doesn't see the picture
/// what is about, or stops because something came into view, asks here.
/// <para>Unless the scene says otherwise they see all round them, since turning takes no time, and as far as nothing solid
/// stands between. What they have seen they remember, where they last saw it, and by the name it was given then. Only a thing
/// that goes before their eyes, such as a bag they pick up, they don't look for again. It costs nothing until someone asks it
/// to look.</para>
/// <para>In a game with places they know only of what is on the ground they are on. What they saw on other ground they know again
/// once they are back there, until the game has them forget that place (<see cref="Forget(string)"/>).</para>
/// </summary>
/// <param name="rules">What the scene says of itself.</param>
/// <param name="ground">The ground they walk on, whose <see cref="Barriers"/> says what a look and a sound get past.</param>
public sealed class Sight(ISightRules rules, WalkGround ground)
{
    private static readonly Part timedAs = new("what the player sees");

    /// <summary>What anyone is called in what the player is told, when they don't see who it is.</summary>
    public const string Someone = "someone";

    private const float OffFloor = .3f;

    private readonly List<Thing> about = [], view = [];
    // Of what was in view before, stood has the things. People and animals only walk off.
    private readonly HashSet<string> before = new(StringComparer.Ordinal), now = new(StringComparer.Ordinal), stood = new(StringComparer.Ordinal);
    // What they know, by the name they have for it, and those names by what it is.
    private readonly Dictionary<string, Sighting> known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> names = new(StringComparer.Ordinal);
    private readonly List<Happening> happened = [];
    private readonly List<Noticed> noticed = [];
    private long read, count;
    private double when;

    public ISightRules Rules => rules;
    public WalkGround Ground => ground;

    /// <summary>Where the player looked from last, and which way they faced.</summary>
    public Gaze From { get; private set; }
    public Vector3 Eyes => From.Eyes;

    /// <summary>What is in view, as of the last look.</summary>
    public ReadOnlySpan<Thing> InView => CollectionsMarshal.AsSpan(view);

    /// <summary>Everything seen so far on this ground, and what the player knows from a map (<see cref="Thing.OnMap"/>), in the order in which they came to know of it.</summary>
    public IEnumerable<Sighting> Known => known.Values.Where(one => !one.Elsewhere);

    /// <summary>How many things that happened they have noticed so far.</summary>
    public long Noticed => count;

    /// <summary>What the player noticed since the look before, in order.</summary>
    public IReadOnlyList<Noticed> News => noticed;

    /// <summary>Whether something is in view that wasn't at the look before.</summary>
    public bool Came(string name) => now.Contains(name) && !before.Contains(name);

    public bool Sees(string name) => now.Contains(name);
    public bool Knows(string name, out Sighting sighting) => known.TryGetValue(name, out sighting) && !sighting.Elsewhere;

    /// <summary>Whether they see the spot where they last saw something, and it isn't there any more.</summary>
    public bool Missing(in Sighting last) => last is { InView: false, Elsewhere: false, Thing.OnMapOnly: false } && Shows(last.Thing);

    /// <summary>
    /// Looks about and listens. While someone plays in words it is called after every step, because what is behind a wall in the
    /// next one may have been seen in this one. It changes nothing in the game.
    /// </summary>
    /// <param name="from">Where the player's eyes are, and which way they face.</param>
    /// <param name="at">The time, however the caller counts it, that what is seen now is marked with.</param>
    public void Look(in Gaze from, double at)
    {
        using Timing timing = timedAs.Time();
        (From, when) = (from, at);
        about.Clear();
        stood.Clear();
        foreach (ref readonly Thing one in CollectionsMarshal.AsSpan(view)) if (one.Stands is not null) stood.Add(one.Name);
        view.Clear();
        noticed.Clear();
        before.Clear();
        // One by one, since taking over the whole set would allocate at every look.
        foreach (string name in now) before.Add(name);
        now.Clear();
        bool liveBody = rules.HasLiveBody;
        Arrange(liveBody);
        rules.About(about);
        foreach (ref readonly Thing one in CollectionsMarshal.AsSpan(about))
        {
            bool shows = liveBody && !one.OnMapOnly && Shows(one);
            if (!shows && !one.OnMap) continue;
            Thing thing = one with { Name = NameFor(one) };
            if (shows)
            {
                if (!now.Add(thing.Name)) throw new InvalidOperationException($"Two things here are '{thing.Id}' or called '{thing.Name}'. Each needs an identity and a name of its own.");
                view.Add(thing);
            }
            Know(thing, shows);
        }
        TakeOffMap();
        foreach (string gone in before)
            if (!now.Contains(gone) && known.TryGetValue(gone, out Sighting last)) known[gone] = last with { InView = false };
        Listen(liveBody);
        // What happened to it was still told by its name.
        if (liveBody)
            foreach (string gone in stood)
                if (!now.Contains(gone) && known.TryGetValue(gone, out Sighting last) && Missing(last) && !IsAbout(last.Thing.Id)) Forget(last.Thing);
    }

    private void Know(in Thing thing, bool shows) =>
        known[thing.Name] = new Sighting(thing with { Stands = null }, shows, when) { At = thing.Place is string place && rules.BeginningOf(place) is Vector3 begins ? new Spot(place, thing.Feet - begins) : null };

    /// <summary>
    /// The player has changed their map. They know at once what is on it and what no longer is, also while no time passes. They neither
    /// look about nor listen by that.
    /// </summary>
    public void TakeMap()
    {
        about.Clear();
        rules.About(about);
        foreach (ref readonly Thing one in CollectionsMarshal.AsSpan(about)) if (one.OnMapOnly) Know(one with { Name = NameFor(one) }, false);
        TakeOffMap();
    }

    /// <summary>They no longer know of what was only on their map and has been taken off it.</summary>
    private void TakeOffMap()
    {
        taken.Clear();
        foreach (Sighting one in known.Values) if (one is { Elsewhere: false, Thing.OnMapOnly: true } && !IsAbout(one.Thing.Id)) taken.Add(one.Thing);
        foreach (Thing thing in taken) Forget(thing);
    }

    private readonly List<Thing> taken = [];

    /// <summary>Whether it is still somewhere here, such as behind the player's back in a scene where they don't see all round them.</summary>
    private bool IsAbout(string id)
    {
        foreach (ref readonly Thing one in CollectionsMarshal.AsSpan(about)) if (one.Id == id) return true;
        return false;
    }

    private void Forget(in Thing thing)
    {
        known.Remove(thing.Name);
        names.Remove(thing.Id);
    }

    /// <summary>What they know of by its place lies where that place lies now, or isn't on this ground any more.</summary>
    private void Arrange(bool liveBody)
    {
        string? place = null;
        Vector3? begins = null;
        foreach (string name in known.Keys)
        {
            ref Sighting one = ref CollectionsMarshal.GetValueRefOrNullRef(known, name);
            if (!liveBody && !one.Thing.OnMapOnly)
            {
                one = one with { Elsewhere = true, InView = false };
                continue;
            }
            if (one.At is not Spot at) continue;
            // One after the other they are mostly in the same place.
            if (at.Place != place) (place, begins) = (at.Place, rules.BeginningOf(at.Place));
            one = begins is Vector3 from ? one with { Elsewhere = false, Thing = one.Thing with { Feet = from + at.Feet } } : one with { Elsewhere = true, InView = false };
        }
    }

    /// <summary>
    /// The player forgets what they saw in a place, for the game has that place begin anew. What they see now they still know. When
    /// they see something of it again, it is new to them, and may be given another name.
    /// </summary>
    /// <param name="place">The place by its very name. What they saw in a place that lies in it, they still know.</param>
    public void Forget(string place)
    {
        ArgumentException.ThrowIfNullOrEmpty(place);
        foreach (Sighting one in known.Values.ToArray())
            if (!one.InView && one.At?.Place == place) Forget(one.Thing);
    }

    /// <summary>What the player calls something: by its own name, or else by its sort and the next number, for good.</summary>
    private string NameFor(in Thing thing)
    {
        if (names.TryGetValue(thing.Id, out string? name)) return name;
        name = thing.Name;
        if (!thing.HasName)
        {
            int number = 1;
            foreach (Sighting other in known.Values) if (other.Thing.Sort == thing.Sort) number++;
            while (known.ContainsKey(name = $"{thing.Sort}-{number}")) number++;
        }
        return names[thing.Id] = name;
    }

    /// <summary>
    /// The names among these that someone may mean by a word: that very name, or else every name that begins with it, so that
    /// "wolf" means wolf-1 as long as there is no other. A name may have spaces in it, and "the" before it: "the old inn" is meant by
    /// "old-inn", which is what typed words come to.
    /// </summary>
    public static IReadOnlyList<string> Meant(string word, IEnumerable<string> names)
    {
        List<string> meant = [];
        ReadOnlySpan<char> asked = Bare(word);
        foreach (string name in names)
        {
            if (name.Equals(word, StringComparison.OrdinalIgnoreCase)) return [name];
            ReadOnlySpan<char> its = Bare(name);
            if (asked.Length > its.Length || !Begins(its, asked)) continue;
            if (its.Length == asked.Length) return [name];
            if (its[asked.Length] is '-' or ' ') meant.Add(name);
        }
        return meant;

        static ReadOnlySpan<char> Bare(ReadOnlySpan<char> name) => name.StartsWith("the ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("the-", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;

        static bool Begins(ReadOnlySpan<char> name, ReadOnlySpan<char> word)
        {
            for (int i = 0; i < word.Length; i++)
                if (char.ToUpperInvariant(name[i] == ' ' ? '-' : name[i]) != char.ToUpperInvariant(word[i] == ' ' ? '-' : word[i])) return false;
            return true;
        }
    }

    /// <summary>The scene's origin has moved, so everything they saw or remember lies this much further on.</summary>
    public void MoveOrigin(Vector3 by)
    {
        From = From with { Eyes = From.Eyes + by };
        foreach (ref Thing thing in CollectionsMarshal.AsSpan(view)) thing = Moved(thing, by);
        foreach (string name in known.Keys.ToArray()) known[name] = known[name] with { Thing = Moved(known[name].Thing, by) };

        static Thing Moved(in Thing thing, Vector3 by) =>
            thing with { Feet = thing.Feet + by, Stands = thing.Stands is Handling.Placed stands ? stands with { At = stands.At + by } : null };
    }

    /// <summary>For a save, once they have looked where they are now. What was seen in a place is kept by where it was in that place.</summary>
    public SightState Read() => new([.. known.Values], read, count);

    /// <summary>Goes on from what was seen before a save, wherever the scene's origin is by now. Look before asking it anything.</summary>
    public void Restore(SightState state)
    {
        known.Clear();
        names.Clear();
        now.Clear();
        foreach (Sighting sighting in state.Known)
        {
            known.Add(sighting.Thing.Name, sighting);
            names.Add(sighting.Thing.Id, sighting.Thing.Name);
            if (sighting.InView) now.Add(sighting.Thing.Name);
        }
        (read, count) = (state.Read, state.Noticed);
    }

    /// <summary>Whether the player sees a thing from where they are: its middle, or its top for one who looks over a low wall.</summary>
    private bool Shows(in Thing thing) => Vector3.Distance(Eyes, thing.Middle) - thing.Body.Radius <= rules.Farthest
        && Shown(ground.Barriers, Eyes, thing) != Showing.Nothing && !rules.Hides(From, thing);

    /// <summary>How much of a thing somebody could see from a point with nothing but walls and shut doors in the way. It is the same for the player and for anybody else.</summary>
    internal static Showing Shown(Barriers barriers, Vector3 eyes, in Thing thing)
    {
        if (thing.Stands is Placed stands) return stands.OpenTo(barriers, Reaching.Look, eyes) ? Showing.Whole : Showing.Nothing;
        float radius = thing.Body.Radius;
        return Reaches(thing.Middle) ? Showing.Whole : Reaches(thing.Feet + Vector3.UnitY * (thing.Body.Height * .95f)) ? Showing.Top : Showing.Nothing;

        // A look ends at the outside of a thing: what is solid itself, or stands in a wall, would otherwise hide itself.
        bool Reaches(Vector3 point)
        {
            Vector3 way = point - eyes;
            float length = way.Length(), far = length - radius;
            return far <= 0 || barriers.Clear(Reaching.Look, eyes, eyes + way * (far / length)) >= far - 1e-4f;
        }
    }

    /// <summary>What stands between deadens it, so it isn't heard as far. What is told of at someone's feet is heard from a little above the floor.</summary>
    private bool Hears(Happening one)
    {
        float far = Vector3.Distance(Eyes, one.Where);
        return far <= one.Carries && far <= one.Carries * ground.Barriers.Heard(one.Where + Vector3.UnitY * OffFloor, Eyes);
    }

    private void Listen(bool liveBody)
    {
        happened.Clear();
        rules.HappenedSince(read, happened);
        foreach (Happening one in happened)
        {
            read = one.Number;
            string? who = Called(one.Who), by = Called(one.By);
            if (who is null && by is null || who is not (null or Someone) || by is not (null or Someone))
            {
                Happening told = one with { Number = ++count, Who = who, By = by };
                string said = rules.Say(told);
                noticed.Add(new Noticed(told, said.StartsWith(Someone, StringComparison.Ordinal) ? $"S{said.AsSpan(1)}" : said, null));
            }
            else if (liveBody && one.Sound is string sound && Hears(one))
                noticed.Add(new Noticed(new Happening(++count, one.At, "sound") { Sound = sound }, $"You hear {sound}.", one.Where - Eyes));
        }

        // Whoever was in view a moment ago may have left by what happened, except when the observer has left live play.
        string? Called(string? id) => id is null || id == rules.Self ? id
            : liveBody && names.TryGetValue(id, out string? name) && (now.Contains(name) || before.Contains(name)) ? name : Someone;
    }
}
