using System.Numerics;
using RustyWorlds.Developing;
using RustyWorlds.Places;

namespace RustyWorlds.Actors;

/// <summary>
/// Reusable, allocation-free <see cref="IMind"/> built directly on <see cref="Companions.Evaluate(ActorId, Knowing)"/>.
/// Translates <see cref="CompanionDirective"/> into ordinary <see cref="Wish"/> commands (follow, stay, guard,
/// return to post, or engage a threat with an optional attack verb) while staying completely decoupled from game-specific
/// combat actions. Games with custom <see cref="Chooser{T}"/> or <see cref="Courage"/> minds can either compose with this
/// or call <see cref="Companions.Evaluate(ActorId, Knowing)"/> directly.
/// </summary>
public sealed class CompanionMind(
    Companions companions,
    Atlas? atlas = null,
    string? attackAction = null,
    float attackReach = 2f) : IMind, IExplains
{
    private readonly Companions companions = companions ?? throw new ArgumentNullException(nameof(companions));
    private CompanionDirective last;

    /// <summary>Most recent directive computed by this mind.</summary>
    public CompanionDirective Last => last;

    /// <summary>Pace used when closing in on a threat or catching up.</summary>
    public float EngagePace { get; init; } = 1f;

    /// <summary>Pace used when walking beside the leader or returning to a post.</summary>
    public float FollowPace { get; init; } = 0.85f;

    public Wish Choose(Knowing knowing)
    {
        last = companions.Evaluate(knowing.Self, knowing);
        switch (last.Intent)
        {
            case CompanionIntent.Incapacitated:
            case CompanionIntent.HoldPosition:
                return default;

            case CompanionIntent.EngageThreat when last.TargetActor is ActorId foe:
                if (TryFindSeen(knowing.Others, foe, out Seen target))
                {
                    float dist = Vector3.Distance(knowing.Here.Feet, target.Feet);
                    Vector3 look = target.Feet - knowing.Here.Feet;
                    if (attackAction is not null && target.Clear && dist <= attackReach)
                        return new Wish(Way.Stay, Look: look, Do: attackAction, At: foe);
                    return new Wish(Way.After, Pace: EngagePace, Look: look, At: foe);
                }
                return new Wish(Way.After, Pace: EngagePace, At: foe);

            case CompanionIntent.FollowLeader:
            case CompanionIntent.ReturnToPost:
            case CompanionIntent.Regroup:
                if (last.Destination is Spot to)
                {
                    Vector3 local = atlas is not null && atlas.TryFind(knowing.Here.Place) is not null && atlas.TryFind(to.Place) is not null
                        ? atlas.In(knowing.Here.Place, to).Feet
                        : to.Feet;
                    return new Wish(Way.To, Toward: local, Pace: last.Intent == CompanionIntent.Regroup ? EngagePace : FollowPace);
                }
                return default;

            default:
                return default;
        }
    }

    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string text = last.Intent switch
        {
            CompanionIntent.EngageThreat when last.TargetActor is ActorId foe => $"engaging threat {of.Name(foe)}",
            CompanionIntent.FollowLeader => $"following {of.Name(companions.Leader)}",
            CompanionIntent.ReturnToPost => "returning to post",
            CompanionIntent.Regroup => $"regrouping toward {of.Name(companions.Leader)}",
            CompanionIntent.Incapacitated => "incapacitated",
            _ => "holding position",
        };
        of.Add(About.Why, text);
    }

    private static bool TryFindSeen(IReadOnlyList<Seen> others, ActorId who, out Seen found)
    {
        for (int i = 0; i < others.Count; i++)
        {
            if (others[i].Who == who)
            {
                found = others[i];
                return true;
            }
        }
        found = default;
        return false;
    }
}
