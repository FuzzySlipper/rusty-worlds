using System.Globalization;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

public enum Opened
{
    Shut,
    Opening,
    Open,
    Shutting,

    /// <summary>Open once and for all. Nothing shuts it again.</summary>
    ForGood,
}

/// <summary>
/// The part of a thing that opens and shuts: a door, a gate, a shutter, a lid. A hand moves it, or a lever, or a blow. What
/// holds it shut are other parts (<see cref="IHoldsShut"/>), and one that also closes a way (<see cref="ClosesWay"/>) lets
/// everything through from the moment it begins to open until it is shut again.
/// <para>It shuts on nobody: it stops while somebody stands in its way, and swings back from what is too heavy to push.</para>
/// </summary>
/// <param name="doorways">What moves it.</param>
/// <param name="open">What is done to open it, in what words, and how far off that is heard.</param>
/// <param name="shut">What is done to shut it. Left out, it opens once and for good.</param>
public sealed class Openable(Doorways doorways, Use open, Use? shut = null) : IOffersUses, IKeeps, IShows, IStands
{
    private string id = "";
    private ClosesWay? way;
    private Shape? shape;

    /// <summary>How long it takes to open or to shut, in seconds. Nothing, it is done at once.</summary>
    public float Takes { get; init; }

    /// <summary>What it is pointed at by while it is open (<see cref="Shape.Swung"/>, <see cref="Shape.Moved"/>). Left out, it stays the same.</summary>
    public Shape? WhenOpen { get; init; }

    /// <summary>Whether it stands open when its place begins.</summary>
    public bool Begins
    {
        get;
        init
        {
            field = value;
            // It is so from the first, since the way it closes may ask before this hears where it stands.
            (State, Far) = value ? (Opened.Open, 1) : (Opened.Shut, 0);
        }
    }

    /// <summary>Why no hand moves it, such as "Only the lever inside the wall moves it." Null for what a hand does move.</summary>
    public string? NoHand { get; init; }

    /// <summary>What is said while something that doesn't give lies where it would shut.</summary>
    public string Blocked { get; init; } = "Something is in the way.";

    public Opened State { get; private set; }

    /// <summary>How far open it is, from 0 to 1, for drawing it.</summary>
    public float Far { get; private set; }

    /// <summary>Whether it would shut and waits for somebody to move out of its way.</summary>
    public bool Waits { get; private set; }

    /// <summary>Whether it is shut, and nothing gets past if it closes a way.</summary>
    public bool Shut => State == Opened.Shut;

    /// <summary>Who last shut this via <see cref="Do"/>, or null while open or shut without an actor.</summary>
    public ActorId? ClosedBy { get; private set; }

    public string Part => "opens";
    public IReadOnlyList<Verb> Verbs { get; } = shut is Use other && other.Verb != open.Verb ? [open.Verb, other.Verb] : [open.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        switch (State)
        {
            case Opened.Shut or Opened.Shutting:
                // Half shut, a lock doesn't hold it yet, but it takes no hand any more than before.
                uses.Add((NoHand ?? asking.WhyShut()) is string held ? open with { WhyNot = held } : open);
                break;
            // On its way open for good, nothing shuts it any more.
            case Opened.Open or Opened.Opening when shut is Use use && !lasts:
                uses.Add((NoHand ?? (way is not null && doorways.In(way) == InTheWay.Something ? Blocked : null)) is string why ? use with { WhyNot = why } : use);
                break;
        }
    }

    public string? Do(in Asking asking, Verb verb)
    {
        // Both may go by one word, and then it does what it can.
        if (State is Opened.Shut or Opened.Shutting) Open(forGood: shut is null);
        else
        {
            Close();
            if (State is Opened.Shut or Opened.Shutting) ClosedBy = asking.Who;
        }
        return null;
    }

    /// <summary>Whether this is what opens it.</summary>
    internal bool Opens(Verb verb) => verb.Name == open.Verb.Name;

    /// <summary>Opens it, whatever holds it: for a lever, a spell or a blow that has already settled that it may.</summary>
    /// <param name="forGood">Whether it never shuts again.</param>
    public void Open(bool forGood = false)
    {
        ClosedBy = null;
        lasts |= forGood;
        if (State is Opened.Open or Opened.ForGood) State = lasts ? Opened.ForGood : State;
        else Begin(Opened.Opening);
    }

    /// <summary>Shuts it as soon as nobody is in its way. One that is open for good stays open.</summary>
    public void Close()
    {
        ClosedBy = null;
        if (State is Opened.Open || State is Opened.Opening && !lasts) Begin(Opened.Shutting);
    }

    /// <summary>Shuts it immediately if nothing is in the way, otherwise begins shutting and waits until clear. One that is open for good stays open.</summary>
    internal void CloseNow()
    {
        ClosedBy = null;
        if (State is Opened.Shut or Opened.ForGood || lasts) return;
        if (way is null || doorways.TryClose(way))
        {
            State = Opened.Shut;
            Far = 0;
            Waits = false;
            doorways.Leave(this);
            Look();
            return;
        }
        Begin(Opened.Shutting);
    }

    /// <summary>Opens it immediately, for schedule transitions across time jumps.</summary>
    internal void OpenNow()
    {
        ClosedBy = null;
        if (State is Opened.Open or Opened.ForGood) return;
        way?.Set(false);
        State = lasts ? Opened.ForGood : Opened.Open;
        Far = 1;
        Waits = false;
        doorways.Leave(this);
        Look();
    }

    // Whether it stays open once it is.
    private bool lasts;

    private void Begin(Opened state)
    {
        State = state;
        Waits = false;
        if (state == Opened.Opening) way?.Set(false);
        doorways.Move(this);
        if (Takes <= 0) Step(0);
    }

    /// <summary>One step. False once it stands still.</summary>
    internal bool Step(float seconds)
    {
        float far = Takes <= 0 ? 1 : seconds / Takes;
        if (State == Opened.Shutting)
        {
            InTheWay inTheWay = way is null ? InTheWay.Nothing : doorways.In(way);
            if (inTheWay == InTheWay.Something)
            {
                ClosedBy = null;
                State = Opened.Opening;
            }
            else if (Waits = inTheWay == InTheWay.Somebody) return true;
        }
        if (State == Opened.Opening)
        {
            Far = MathF.Min(1, Far + far);
            if (Far >= 1) State = lasts ? Opened.ForGood : Opened.Open;
        }
        else if (State == Opened.Shutting)
        {
            Far = MathF.Max(0, Far - far);
            if (Far <= 0)
            {
                if (way is null || doorways.TryClose(way)) State = Opened.Shut;
                else Waits = true;
            }
        }
        Look();
        return State is Opened.Opening or Opened.Shutting;
    }

    private void Look()
    {
        if (shape is not null && WhenOpen is not null) doorways.Reshape(id, Far >= .5f ? WhenOpen : shape);
    }

    void IStands.Stood(in Usable thing)
    {
        id = thing.Id;
        shape ??= thing.Placed.Shape;
        if (State is Opened.Opening or Opened.Shutting) doorways.Move(this);
        Look();
    }

    void IStands.Gone() => doorways.Leave(this);

    /// <summary>The way it closes stands somewhere now. It is closed if this is shut and nobody is in it.</summary>
    internal void Settle(ClosesWay closes)
    {
        way = closes;
        if (State != Opened.Shut) way.Set(false);
        else if (!way.Shut && !doorways.TryClose(way))
        {
            (State, Waits) = (Opened.Shutting, true);
            doorways.Move(this);
        }
    }

    public string? Read() => (State, Begins) switch
    {
        (Opened.Shut, false) or (Opened.Open, true) => null,
        (Opened.Opening or Opened.Shutting, _) => $"{Word}{(lasts ? " for good" : "")} {Far.ToString("R", CultureInfo.InvariantCulture)}",
        _ => Word,
    };

    public void Restore(string kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        ClosedBy = null;
        string[] words = kept.Split(' ');
        lasts = kept.Contains("for good", StringComparison.Ordinal);
        (State, Far) = words[0] switch
        {
            "shut" => (Opened.Shut, 0),
            "opening" => (Opened.Opening, float.Parse(words[^1], CultureInfo.InvariantCulture)),
            "shutting" => (Opened.Shutting, float.Parse(words[^1], CultureInfo.InvariantCulture)),
            "open" => (lasts ? Opened.ForGood : Opened.Open, 1f),
            _ => throw new FormatException($"nothing stands \"{kept}\""),
        };
        // It is here already, and changes at once.
        if (shape is null) return;
        if (way is not null) Settle(way);
        if (State is Opened.Opening or Opened.Shutting) doorways.Move(this);
        Look();
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.Add(new Fact("stands", State == Opened.ForGood ? "open" : Word, Waits ? "shutting, with somebody in the way" : Word));
    }

    private string Word => State switch { Opened.Shut => "shut", Opened.Opening => "opening", Opened.Open => "open", Opened.Shutting => "shutting", _ => "open for good" };
}
