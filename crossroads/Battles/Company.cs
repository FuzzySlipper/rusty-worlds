using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Battles;

/// <summary>What has become of a soldier who can't fight just now.</summary>
internal enum Gone { Dead, BadlyHurt, LightlyHurt, Ran }

/// <summary>Somebody of a company who is out of it.</summary>
/// <param name="Number">Which of its soldiers.</param>
/// <param name="How">What has become of them.</param>
/// <param name="At">When, on the battle's clock.</param>
internal readonly record struct Fallen(int Number, Gone How, double At);

/// <summary>What a company has been told to do, and not what whoever leads the side would like by now.</summary>
/// <param name="Does">What: hold, attack, go, go back, wait.</param>
/// <param name="Where">At which place, or "" where it stands.</param>
/// <param name="Since">When it reached them.</param>
internal readonly record struct Told(string Does, string Where, double Since);

/// <summary>A company on its way. Where it is follows from the time, so nothing has to move it.</summary>
/// <param name="To">Where its middle will be.</param>
/// <param name="Left">When it set out from <see cref="CompanyState.At"/>.</param>
/// <param name="Arrives">When it is there.</param>
internal readonly record struct March(Vector2 To, double Left, double Arrives);

/// <summary>All there is to a company, and what a save has of it.</summary>
/// <param name="Name">What people call it. No other in the battle has that name.</param>
/// <param name="Side">Whose it is.</param>
/// <param name="Kind">What it fights with: foot, guns.</param>
/// <param name="Full">How many it began with. Its soldiers are the numbers from 1 to this, and a number is always the same soldier.</param>
internal sealed record CompanyState(string Name, string Side, string Kind, int Full)
{
    /// <summary>Everybody who is out of it, in the order in which that came. The others are its strength.</summary>
    public IReadOnlyList<Fallen> Fallen { get; init; } = [];

    /// <summary>Where its middle is on the ground, or where it set out from while it marches, and which way it faces, in radians.</summary>
    public Vector2 At { get; init; }
    public float Facing { get; init; }
    public March? March { get; init; }
    public Told Order { get; init; } = new("wait", "", 0);

    /// <summary>What has gone well or badly for it, and is in none of the other reasons for its heart, and what somebody beside it gives it.</summary>
    public float Mood { get; init; }
    public float Given { get; init; }

    /// <summary>How its heart stands and what it has seen, or null for one that has seen nothing yet, and when it last looked round.</summary>
    public CourageState? Courage { get; init; }
    public double Looked { get; init; }

    /// <summary>How steady they are, from a mob at 0 over soldiers in the middle to old soldiers at 1. It is the same dial as for single soldiers (<see cref="Skirmish.SoldiersHeart"/>).</summary>
    public float Steady { get; init; } = .5f;

    /// <summary>How many single shots it has with it.</summary>
    public int Powder { get; init; }

    /// <summary>How tired it is, from 0 to 1.</summary>
    public float Tired { get; init; }

    /// <summary>The number of whoever leads it, or null while nobody does.</summary>
    public int? Leader { get; init; }
}

/// <summary>
/// A company of soldiers. Far away it is a counter whose strength is its soldiers, and near the player the same soldiers are people. Its strength is
/// never written down: it is everybody who hasn't fallen. So the counter and its people can't come to different numbers.
/// </summary>
internal sealed class Company
{
    /// <summary>How much heart it costs that a soldier is gone, for each as a share of the whole company, and that the one who leads is.</summary>
    internal const float HeartForAll = .7f, HeartForTheLeader = .12f, HeartForTheOthers = .1f;

    /// <summary>
    /// Forty people have one heart (<see cref="RustyWorlds.Actors.Courage"/>). Below .35 it wavers and below .15 it breaks. It may break at once, because a company wavers for minutes anyway. In the
    /// camp it finds itself again after five minutes, as often as it has to.
    /// </summary>
    internal static readonly CourageValues Heartened = new() { Wavers = .35f, Breaks = .15f, Clearly = .05f, WaversFor = 0, Rests = 300, Returns = int.MaxValue };

    /// <summary>
    /// How much more a mob takes everything to heart than soldiers do, and how much less old soldiers do. With these a company runs when about as many of it are down as there are of ten
    /// single soldiers when the last of them has run (docs/far-fights.md, "With hearts"): two of ten in a mob, half of the soldiers, and seven of ten old ones.
    /// </summary>
    internal const float MobTakes = 2.4f, OldTakes = .6f;

    private readonly Courage courage = new(Heartened);
    private float mood, given;
    private double looked;

    private readonly List<Fallen> fallen;
    private readonly bool[] stands;

    internal Company(CompanyState state)
    {
        if (state.Full < 1) throw new ArgumentOutOfRangeException(nameof(state), "A company begins with somebody.");
        (Name, Side, Kind, Full) = (state.Name, state.Side, state.Kind, state.Full);
        stands = new bool[Full + 1];
        Array.Fill(stands, true, 1, Full);
        fallen = [.. state.Fallen];
        foreach (Fallen one in fallen)
        {
            if (!Stands(one.Number)) throw new ArgumentException($"{one.Number} of {Name} isn't there to fall, or has fallen twice.", nameof(state));
            stands[one.Number] = false;
        }
        (At, Facing, March, Order) = (state.At, state.Facing, state.March, state.Order);
        Steady = Math.Clamp(state.Steady, 0, 1);
        (mood, given, looked, Powder, Tired) = (state.Mood, state.Given, state.Looked, state.Powder, state.Tired);
        if (state.Courage is not null) courage.State = state.Courage;
        if (state.Leader is int leads) Follows(leads);
    }

    internal string Name { get; }
    internal string Side { get; }
    internal string Kind { get; }
    internal int Full { get; }

    /// <summary>How many of them can fight.</summary>
    internal int Strength => Full - fallen.Count;
    internal IReadOnlyList<Fallen> Fallen => fallen;

    internal Vector2 At { get; private set; }
    internal float Facing { get; set; }
    internal March? March { get; private set; }
    internal Told Order { get; set; }

    /// <summary>How steady they are, from 0 to 1, and how much they take to heart whatever goes badly, against soldiers.</summary>
    internal float Steady { get; }
    internal float Takes => Steady <= .5f ? float.Lerp(MobTakes, 1, Steady * 2) : float.Lerp(1, OldTakes, Steady * 2 - 1);

    /// <summary>How much heart it has, from 0 to 1.</summary>
    internal float Heart => Math.Clamp(Unbound, 0, 1);
    private float Unbound => 1 - Takes * (HeartForAll * fallen.Count / Full + HeartForTheLeader * courage.Of(Loss.Leader) + HeartForTheOthers * courage.Of(Loss.Ran)) + given + mood;
    internal int Powder { get; private set; }
    internal float Tired { get; private set; }
    internal int? Leader { get; private set; }

    /// <summary>Whether this soldier can fight.</summary>
    internal bool Stands(int number) => number >= 1 && number <= Full && stands[number];

    /// <summary>Everybody who can fight, by number.</summary>
    internal void Standing(List<int> into)
    {
        into.Clear();
        for (int number = 1; number <= Full; number++) if (stands[number]) into.Add(number);
    }

    /// <summary>
    /// A soldier is out of it. This is the only way in which a company gets weaker, whoever brought it about: the rule for far away, or somebody near the
    /// player. Those who are left lose heart by it.
    /// </summary>
    /// <returns>False if they were out of it already, and then nothing changes.</returns>
    internal bool Falls(int number, Gone how, double at)
    {
        if (number < 1 || number > Full) throw new ArgumentOutOfRangeException(nameof(number), $"{Name} has no {number}.");
        if (!stands[number]) return false;
        stands[number] = false;
        fallen.Add(new(number, how, at));
        bool led = Leader == number;
        if (led)
        {
            Leader = null;
            courage.Sees(Loss.Leader);
        }
        Bounds();
        return true;
    }

    /// <summary>Somebody who was only lightly hurt, or had run, is back in the row. This is the only way in which it gets stronger.</summary>
    /// <returns>False if they are dead, badly hurt or haven't gone, and then nothing changes.</returns>
    internal bool Returns(int number)
    {
        int at = fallen.FindIndex(one => one.Number == number);
        if (at < 0 || fallen[at].How is Gone.Dead or Gone.BadlyHurt) return false;
        fallen.RemoveAt(at);
        stands[number] = true;
        Bounds();
        return true;
    }

    /// <summary>They follow this one of them from now on.</summary>
    internal void Follows(int number)
    {
        if (!Stands(number)) throw new ArgumentException($"{number} of {Name} can't lead: they have fallen, or there is no such soldier.", nameof(number));
        Leader = number;
    }

    internal void Heartens(float by)
    {
        mood += by < 0 ? by * Takes : by;
        Bounds();
    }

    /// <summary>Somebody beside them doesn't run, and so they keep some of the heart that they would have lost.</summary>
    internal void Keeps(float by)
    {
        given += by;
        Bounds();
    }

    /// <summary>They saw another company of theirs run.</summary>
    internal void SeesThemRun()
    {
        courage.Sees(Loss.Ran);
        Bounds();
    }

    /// <summary>Nobody has more heart than all of it, or less than none, whatever happens. What is too much or too little is forgotten.</summary>
    private void Bounds() => mood += Heart - Unbound;

    /// <summary>They look round, and their heart is what it comes to now.</summary>
    /// <param name="holds">What somebody beside them gives them just by standing there.</param>
    /// <param name="isSafe">Whether they are in the camp.</param>
    internal Heart Looks(double now, float holds = 0, bool isSafe = false)
    {
        courage.Step((float)Math.Max(0, now - looked), isSafe);
        looked = now;
        courage.Look(Worth.Of(1, "they came to stand").And(-Takes * HeartForAll * fallen.Count / Full, "how many are gone").And(-Takes * HeartForTheLeader * courage.Of(Loss.Leader), "whoever led them has fallen")
            .And(-Takes * HeartForTheOthers * courage.Of(Loss.Ran), "they saw others run").And(mood, mood < 0 ? "what they went through" : "it went well, or they had a rest").And(given + holds, "somebody beside them doesn't run"));
        return courage.Is;
    }

    /// <summary>Why its heart stands as it did at the last look.</summary>
    internal string? WhyHeart => courage.Why();
    internal void Tires(float by) => Tired = Math.Clamp(Tired + by, 0, 1);
    internal void Gets(int shots) => Powder += shots >= 0 ? shots : throw new ArgumentOutOfRangeException(nameof(shots));

    /// <summary>They fire so many shots, or as many as they have.</summary>
    internal int Fires(int shots)
    {
        int fired = Math.Clamp(shots, 0, Powder);
        Powder -= fired;
        return fired;
    }

    /// <summary>Where its middle is at that moment.</summary>
    internal Vector2 Where(double now) => March is not { } march ? At
        : Vector2.Lerp(At, march.To, march.Arrives <= march.Left ? 1 : (float)Math.Clamp((now - march.Left) / (march.Arrives - march.Left), 0, 1));

    /// <summary>It sets out, from wherever it is by now.</summary>
    internal void SetsOut(Vector2 to, double now, double arrives)
    {
        if (arrives < now) throw new ArgumentOutOfRangeException(nameof(arrives));
        At = Where(now);
        March = new(to, now, arrives);
        if (to != At) Facing = MathF.Atan2(to.X - At.X, -(to.Y - At.Y));
    }

    /// <summary>It stands still, there if it has arrived and otherwise where it is by now.</summary>
    internal void Halts(double now)
    {
        At = Where(now);
        March = null;
    }

    internal CompanyState Read() => new(Name, Side, Kind, Full)
    {
        Fallen = [.. fallen], At = At, Facing = Facing, March = March, Order = Order, Mood = mood, Given = given, Courage = courage.State, Looked = looked, Steady = Steady, Powder = Powder, Tired = Tired, Leader = Leader,
    };
}
