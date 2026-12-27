using System.Globalization;
using System.Numerics;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>The enemies in the ring, to be followed by a developer. They are in no roster and have no mind to ask, so what they are at says what they have decided.</summary>
internal sealed class RingFollowed(RingFight fight, Func<int, string> name, Func<Vector3> looks) : IFollowed
{
    /// <summary>How far he may be from where he likes to stand before he wants to get there, in metres.</summary>
    private const float There = .5f;

    /// <summary>How far to the side somebody ahead may be, as the cosine of the angle: fifteen degrees, as everywhere else.</summary>
    private const float Aside = .966f;

    private Action<FollowedDecision>? tells;
    private ulong whom;
    private (Doing Does, Blow? With, bool Waits)? was;

    public IEnumerable<(ulong Who, string Name)> Everybody => fight.Foes.Select(foe => ((ulong)foe.Number, name(foe.Number)));
    public string Now => string.Create(CultureInfo.InvariantCulture, $"{fight.Clock:0.0} s");

    public ulong? Find(string said)
    {
        return (ulong?)(said switch
        {
            Inspector.Nearest => fight.Foes.MinBy(foe => Vector3.Distance(foe.Feet, fight.You)),
            Inspector.Ahead => fight.Foes.Where(foe => Toward(foe) >= Aside).MaxBy(Toward),
            _ => fight.Foes.FirstOrDefault(foe => string.Equals(name(foe.Number), said, StringComparison.OrdinalIgnoreCase) || said == $"{foe.Number}"),
        })?.Number;
    }

    /// <summary>How nearly you look at him now, as the cosine of the angle. Looking round needs no step of the fight.</summary>
    private float Toward(Fighter foe)
    {
        (Vector3 to, Vector3 way) = ((foe.Feet - fight.You) with { Y = 0 }, looks() with { Y = 0 });
        return Vector3.Dot(to, way) / MathF.Max(to.Length() * way.Length(), 1e-6f);
    }

    public FollowedNow Of(ulong who) => Called(who) is not { } foe ? new(null) { State = "isn't in the ring any more" }
        : new(foe.Feet + Vector3.UnitY * foe.Rise, foe.Yaw, foe.Stands ? foe.Kind.Body.Height : .3f)
        {
            State = foe.Stands ? null : "is down",
            Goes = foe.Does == Doing.Ready && Vector3.Distance(foe.Feet, fight.You) > foe.Values.Threatens + There,
        };

    public void Tells(ulong who, Action<FollowedDecision>? to) => (whom, tells, was) = (who, to, null);

    /// <summary>After each step. While nobody is followed it does nothing.</summary>
    internal void Step()
    {
        if (tells is null || Called(whom) is not { } foe) return;
        // The warning, the stretch at its end and the strike are one blow, and so are the parts of a guard.
        Doing does = foe.Does switch { Doing.Hold or Doing.Strike => Doing.Warning, Doing.Guarding or Doing.Lowering => Doing.Raising, var other => other };
        (Doing, Blow?, bool) now = (does, does == Doing.Warning ? foe.UnderWay?.Blow : null, foe.WantsTurn);
        if (now == was) return;
        was = now;
        tells(new(Now, Says(now), Why(now)));
    }

    private Fighter? Called(ulong who)
    {
        foreach (Fighter foe in fight.Foes) if ((ulong)foe.Number == who) return foe;
        return null;
    }

    private static string Says((Doing Does, Blow? With, bool Waits) now) => now.Does switch
    {
        Doing.Warning => now.With is Blow blow ? $"strike: {Words.Of(blow).Says.ToLowerInvariant()}" : "strike",
        Doing.Recovery => "draw back after a blow",
        Doing.Raising => "guard",
        Doing.Flinching => "flinch",
        Doing.Staggered => "stagger",
        Doing.Fallen => "lie there",
        _ => now.Waits ? "wait for a turn" : "keep the distance and look for an opening",
    };

    private static string? Why((Doing Does, Blow? With, bool Waits) now) => now.Waits ? "it is not their turn to hurt you yet" : null;
}
