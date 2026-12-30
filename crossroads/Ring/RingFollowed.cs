using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>The enemies in the ring, to be followed by a developer. They are in no roster, so what they are at says what they have decided, and their choosers say why.</summary>
internal sealed class RingFollowed(RingFight fight, Func<int, string> name, Func<Vector3> looks) : IFollowed
{
    /// <summary>How far he may be from where he likes to stand before he wants to get there, in metres.</summary>
    private const float There = .5f;

    /// <summary>How far to the side somebody ahead may be, as the cosine of the angle: fifteen degrees, as everywhere else.</summary>
    private const float Aside = .966f;

    private Action<FollowedDecision>? tells;
    private ulong whom;
    private (DoingIs Does, Blow? With, bool Waits, string? Spell)? was;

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
            Goes = foe.Is == DoingIs.Free && Vector3.Distance(foe.Feet, fight.You) > foe.Values.Threatens + There,
        };

    public void Tells(ulong who, Action<FollowedDecision>? to) => (whom, tells, was) = (who, to, null);

    /// <summary>After each step. While nobody is followed it does nothing.</summary>
    internal void Step()
    {
        if (tells is null || Called(whom) is not { } foe) return;
        // The warning, the time after he has committed himself and the strike are one blow.
        DoingIs does = foe.Is is DoingIs.Committed or DoingIs.Strike ? DoingIs.Warning : foe.Is;
        string? leftSpell = foe.IsSpellsword ? foe.Spell?.Name ?? foe.KeptUp?.With.Name : null;
        (DoingIs, Blow?, bool, string?) now = (does, does == DoingIs.Warning ? foe.UnderWay?.Blow : null, foe.Threat.WantsTurn, leftSpell);
        if (now == was) return;
        was = now;
        tells(new(Now, Says(now), Why(now, foe)));
    }

    private Fighter? Called(ulong who)
    {
        foreach (Fighter foe in fight.Foes) if ((ulong)foe.Number == who) return foe;
        return null;
    }

    private static string Says((DoingIs Does, Blow? With, bool Waits, string? Spell) now)
    {
        string main = now.Does switch
        {
            DoingIs.Warning => now.With is Blow blow ? $"strike: {Words.Of(blow).Says.ToLowerInvariant()}" : "strike",
            DoingIs.Recovery => "draw back after a blow",
            DoingIs.Guard => "guard",
            DoingIs.Flinch => "flinch",
            DoingIs.Stagger => "stagger",
            DoingIs.Down => "lie there",
            _ => now.Waits ? "wait for a turn" : "keep the distance and look for an opening",
        };
        return now.Spell is string spell ? $"{main} (left: {spell})" : main;
    }

    private static string? Why((DoingIs Does, Blow? With, bool Waits, string? Spell) now, Fighter foe)
    {
        if (now.Waits) return "it is not their turn to hurt you yet";
        // Nobody chooses to flinch.
        string? why = now.Does is DoingIs.Free or DoingIs.Warning or DoingIs.Guard or DoingIs.Keeping ? foe.Why : null;
        return now.Spell is not null && foe.WhyWithHisLeftHand is string left ? $"{(why is null ? "" : $"{why}; ")}left hand: {left}" : why;
    }
}
