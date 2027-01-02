using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Coordinates <see cref="IMeleeTurns"/> (such as <see cref="MeleeCircle"/>) with <see cref="CombatGroup"/> parts and
/// per-target <see cref="Pressure"/> turns (docs/minds-in-code.md: "An IMeleeTurns of the group stands in front of the
/// circle and names the side and who comes next").
/// <para>
/// Fighters not belonging to a registered group pass through to the underlying <see cref="IMeleeTurns"/> completely
/// unchanged. Multiple targets (for example the player and a companion) remain independent: each target has its own
/// ring in the circle and its own <see cref="Pressure"/>, so attackers focused on a companion never spend the player's
/// turns or slots.
/// </para>
/// </summary>
public sealed class GroupTurns : IMeleeTurns
{
    private readonly record struct LastPlace(ulong Target, MeleeTurn Turn);

    private readonly IMeleeTurns inner;
    private readonly Dictionary<ulong, List<CombatGroup>> groupsByTarget = [];
    private readonly Dictionary<ulong, LastPlace> lastPlaces = [];

    public GroupTurns(IMeleeTurns inner) => this.inner = inner ?? throw new ArgumentNullException(nameof(inner));

    /// <summary>Registers a <see cref="CombatGroup"/> so its members' places and turns are coordinated.</summary>
    public void Add(CombatGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!groupsByTarget.TryGetValue(group.Target, out List<CombatGroup>? list))
            groupsByTarget[group.Target] = list = [];
        if (!list.Contains(group)) list.Add(group);
    }

    /// <summary>Unregisters a <see cref="CombatGroup"/>.</summary>
    public bool Remove(CombatGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!groupsByTarget.TryGetValue(group.Target, out List<CombatGroup>? list)) return false;
        bool removed = list.Remove(group);
        if (list.Count == 0) groupsByTarget.Remove(group.Target);
        return removed;
    }

    /// <summary>The most recent <see cref="MeleeTurn"/> issued to <paramref name="attacker"/>, or null.</summary>
    public MeleeTurn? LastTurnOf(ulong attacker) => lastPlaces.TryGetValue(attacker, out LastPlace place) ? place.Turn : null;

    /// <summary>Whether <paramref name="attacker"/> currently holds a usable close melee slot on <paramref name="target"/>.</summary>
    public bool HasPlace(ulong attacker, ulong target) =>
        lastPlaces.TryGetValue(attacker, out LastPlace place) && place.Target == target && place.Turn.Kind == MeleeTurnKind.Slot;

    public MeleeTurn Claim(in MeleeClaim claim)
    {
        CombatGroup? group = FindGroup(claim.Attacker.Id, claim.Target.Id, out GroupPart part);
        if (group is null)
        {
            MeleeTurn plain = inner.Claim(claim);
            lastPlaces[claim.Attacker.Id] = new(claim.Target.Id, plain);
            return plain;
        }

        MeleeTurn result;
        switch (part)
        {
            case GroupPart.Presses:
                result = inner.Claim(claim);
                break;

            case GroupPart.Next:
                // Hold the ready/waiting ring while a non-recovering presser owns the active press;
                // otherwise claim normally so the handoff into the close slot is immediate.
                result = group.HasActivePresser()
                    ? inner.Claim(claim with { WaitOnly = true })
                    : inner.Claim(claim);
                break;

            case GroupPart.Flanks:
                result = group.TryGetFlankBearing(claim.Attacker.Id, claim.Target.Feet, claim.TargetForward, out float flankBearing)
                    ? inner.Claim(claim with { PreferredBearing = flankBearing })
                    : inner.Claim(claim);
                break;

            case GroupPart.Covers:
                if (group.TryGetCoverPoint(claim.Attacker.Id, out Vector3 coverPoint))
                {
                    Vector3 offset = (coverPoint - claim.Target.Feet) with { Y = 0f };
                    float? coverBearing = offset.LengthSquared() > 1e-6f ? MathF.Atan2(offset.Z, offset.X) : null;
                    result = inner.Claim(claim with { PreferredBearing = coverBearing, WaitOnly = !claim.InReach });
                }
                else
                {
                    result = inner.Claim(claim);
                }
                break;

            case GroupPart.Shoots:
            case GroupPart.FetchesHelp:
                inner.Release(claim.Attacker.Id);
                result = new MeleeTurn(MeleeTurnKind.OnItsWay, claim.Attacker.Feet);
                break;

            default:
                result = inner.Claim(claim);
                break;
        }

        lastPlaces[claim.Attacker.Id] = new(claim.Target.Id, result);
        return result;
    }

    public void Release(ulong attacker)
    {
        lastPlaces.Remove(attacker);
        inner.Release(attacker);
    }

    public bool NoWay(ulong attacker)
    {
        lastPlaces.Remove(attacker);
        return inner.NoWay(attacker);
    }

    /// <summary>
    /// Writes attackers registered against <paramref name="target"/> in group turn-asking priority order
    /// (in-view Presses first, then ready Next, then in-view Flanks/Covers, then out-of-view last). Zero heap allocation.
    /// </summary>
    public int TurnOrder(ulong target, Span<ulong> destination)
    {
        if (!groupsByTarget.TryGetValue(target, out List<CombatGroup>? list)) return 0;
        int total = 0;
        for (int i = 0; i < list.Count && total < destination.Length; i++)
            total += list[i].AskOrder(destination[total..]);
        return total;
    }

    /// <summary>
    /// Unified place-and-pressure turn check for one target:
    /// <list type="bullet">
    /// <item>Requires a usable close melee slot on <paramref name="target"/> (no turn without a place).</item>
    /// <item>Respects group turn priority when the attacker belongs to a group on <paramref name="target"/> (never
    /// letting an unannounced out-of-view attacker jump ahead of an in-view presser).</item>
    /// <item>Checks <paramref name="pressure"/> for <paramref name="target"/> when supplied; null means no pressure
    /// throttle (for example NPC-vs-NPC or a target without pressure).</item>
    /// </list>
    /// </summary>
    public bool TryTakeTurn(
        ulong attacker,
        ulong target,
        Pressure? pressure,
        Threat? threat,
        float hitsIn,
        float late,
        float patience,
        ReadOnlySpan<Coming> coming)
    {
        if (!HasPlace(attacker, target))
        {
            threat?.LetsGo();
            return false;
        }
        CombatGroup? group = FindGroup(attacker, target, out _);
        if (group is not null && !group.MayAskTurn(attacker, pressure, threat, late, patience))
        {
            threat?.LetsGo();
            return false;
        }
        if (pressure is null) return true;
        ArgumentNullException.ThrowIfNull(threat);
        return pressure.HasTurn(threat, hitsIn, late, patience, coming);
    }

    private CombatGroup? FindGroup(ulong attacker, ulong target, out GroupPart part)
    {
        if (groupsByTarget.TryGetValue(target, out List<CombatGroup>? list))
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].TryGetPart(attacker, out part)) return list[i];
        }
        part = GroupPart.None;
        return null;
    }
}
