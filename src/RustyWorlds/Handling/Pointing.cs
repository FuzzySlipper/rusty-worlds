using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>How exactly someone has to point, in metres and radians.</summary>
public sealed record PointingTuning
{
    /// <summary>How far off a thing is pointed at. Further than a hand reaches, so that the words can say it is too far.</summary>
    public float Far { get; init; } = 3.5f;

    /// <summary>How far beside a thing they may point to begin with, and how far the view may slip before they lose it.</summary>
    public float Beside { get; init; } = MathF.PI / 30;
    public float Slip { get; init; } = MathF.PI / 18;

    /// <summary>Two things whose distance from the view's line differs by less than this are about equally in sight.</summary>
    public float Equal { get; init; } = MathF.PI / 180;
}

/// <summary>
/// What someone points at, and what they can do with it. What the view's line goes through comes first, and the nearest of
/// several in one line. Only when it goes through nothing does the nearest thing beside it count, and then a tremble doesn't
/// lose it again. Walls and shut doors hide what is behind them, and so does somebody who stands before it.
/// <para>The Engine's own picking (<see cref="InteractionFocus"/>) chooses among what is beside the line and holds on to it.</para>
/// </summary>
/// <param name="uses">Where usable things are found.</param>
/// <param name="who">Who points.</param>
/// <param name="tuning">How exactly they have to.</param>
public sealed class Pointing(Uses uses, ActorId who, PointingTuning? tuning = null)
{
    private readonly InteractionFocus focus = new();
    private readonly List<Usable> near = [];
    private readonly List<Use> offered = [], asked = [];
    private readonly List<InteractionCandidate> candidates = [];
    private readonly List<int> which = [];

    public PointingTuning Tuning { get; } = tuning ?? new();

    /// <summary>What they point at, as of the last look, or null. It may be someone or something there is nothing to do with.</summary>
    public Usable? At { get; private set; }

    /// <summary>What they can do with it, the first use first. The same list is filled again at every look.</summary>
    public IReadOnlyList<Use> Offered => offered;

    /// <summary>Whether they can lay a hand on it from where they are.</summary>
    public InHand InHand { get; private set; }

    /// <summary>One of its uses as they were told of it, for asking for that one and nothing else.</summary>
    public Named Named(int use) => At is Usable at ? new(at.Id, at.Actor.Entity, offered[use].Verb, offered[use].Words, offered[use].Minded) : throw new InvalidOperationException("They point at nothing.");

    /// <summary>Looks where they point now. Called after every step, and whenever they turn. It changes nothing.</summary>
    public void Look(in Gaze from)
    {
        At = null;
        offered.Clear();
        candidates.Clear();
        which.Clear();
        if (from.Forward.LengthSquared() < .000001f) return;
        Vector3 eyes = from.Eyes, way = Vector3.Normalize(from.Forward);
        uses.Near(who, eyes, Tuning.Far, near);
        (int through, float first, float best) = (-1, float.PositiveInfinity, float.PositiveInfinity);
        SpatialHit met = default;
        float open = near.Count == 0 ? 0 : uses.Barriers.Clear(Reaching.Look, eyes, eyes + way * Tuning.Far, out met);
        for (int i = 0; i < near.Count; i++)
        {
            Placed placed = near[i].Placed;
            if (!placed.Faces(eyes)) continue;
            Vector3 point;
            if (placed.Meets(eyes, way, Tuning.Far) is float along)
            {
                if (along > open + placed.Slack && !placed.Is(met)) continue;
                point = eyes + way * along;
                if (along < first) (first, through, best) = (along, candidates.Count, 0);
            }
            else
            {
                point = placed.NearestTo(eyes, way, Tuning.Far);
                float beside = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(point - eyes), way), -1, 1));
                // What is beside the line counts only within reach, or it would come before something nearer that they mean.
                if (beside > Tuning.Slip || !uses.IsNear(who, near[i]) || !placed.OpenAt(uses.Barriers, Reaching.Look, eyes, point)) continue;
                // Only what there is something to do with is worth holding on to.
                uses.Of(who, near[i], asked);
                if (asked.Count == 0) continue;
                best = MathF.Min(best, beside);
            }
            which.Add(i);
            candidates.Add(new(new(near[i].Actor.Entity.Value, 0), "", point, float.MaxValue, InteractionVisibility.Visible, InteractionAvailability.Available));
        }
        if (Choose(eyes, way, through, best) is not int chosen) return;
        Usable at = near[which[chosen]];
        At = at;
        uses.Of(who, at, offered);
        InHand = uses.Reaches(who, at);
    }

    /// <summary>They point at nothing any more, as after they were moved elsewhere.</summary>
    public void Forget()
    {
        focus.Clear();
        At = null;
        offered.Clear();
    }

    /// <summary>
    /// Which of the candidates it is. The Engine puts its priority before aim and keeps what it has while that is about in
    /// sight, so what the line goes through is given to it alone, and the game's order only for those about equally in sight.
    /// </summary>
    private int? Choose(Vector3 eyes, Vector3 way, int through, float best)
    {
        if (candidates.Count == 0)
        {
            focus.Clear();
            return null;
        }
        Span<InteractionCandidate> all = CollectionsMarshal.AsSpan(candidates);
        if (through >= 0)
        {
            // It would keep this one, so there is nothing to ask.
            if (focus.Selected == all[through].Target) return through;
            focus.Clear();
            all[through] = all[through] with { Priority = 1 };
        }
        else
            for (int i = 0; i < all.Length; i++)
            {
                float beside = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(all[i].Point - eyes), way), -1, 1));
                all[i] = all[i] with { Priority = beside <= best + Tuning.Equal ? uses.Rules.Order(near[which[i]]) : float.NegativeInfinity };
            }
        // Of two things as far beside the line the nearer one comes first.
        focus.Update(all, new InteractionQuery(eyes, way, Tuning.Beside, Tuning.Slip, Tuning.Far + 1, Tuning.Far + 1, AngularWeight: 1, DistanceWeight: .001f));
        for (int i = 0; i < all.Length; i++) if (all[i].Target == focus.Selected) return i;
        return null;
    }
}
