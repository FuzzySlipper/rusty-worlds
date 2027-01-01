using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>How much someone is helped to mean one kind of thing, in radians, down to nothing (<see cref="None"/>).</summary>
public sealed record PointingHelp
{
    /// <summary>No help: only what the view's line goes through counts, and the view goes where they turn it.</summary>
    public static PointingHelp None { get; } = new() { Beside = 0, Slip = 0 };

    /// <summary>How far beside a thing they may point to begin with, and how far the view may slip before they lose it.</summary>
    public float Beside { get; init; } = MathF.PI / 30;
    public float Slip { get; init; } = MathF.PI / 18;

    /// <summary>
    /// How the view is held on to it (<see cref="ViewHelp"/>), or null when the view is left alone. Of the Engine's numbers those
    /// for shots do nothing here: no blow and no arrow is ever bent.
    /// </summary>
    public AimAssistConfig? View { get; init; }
}

/// <summary>
/// How exactly someone has to point, in metres and radians, and how much they are helped with people, with things and with those
/// they fight. A game has one for each device, or one for everybody, and can change it at any time (<see cref="Pointing.Tuning"/>).
/// </summary>
public sealed record PointingTuning
{
    /// <summary>How far off a thing is pointed at. Further than a hand reaches, so that the words can say it is too far.</summary>
    public float Far { get; init; } = 3.5f;

    /// <summary>The help with things, and with people they could talk to or search.</summary>
    public PointingHelp Things { get; init; } = new();
    public PointingHelp People { get; init; } = new();

    /// <summary>The help with whoever they fight, at any distance they could strike or shoot at. It helps only the view, for the use key means none of them.</summary>
    public PointingHelp Foes { get; init; } = PointingHelp.None;

    internal PointingHelp For(in Usable thing) => thing.Person is null ? Things : People;

    /// <summary>Two things whose distance from the view's line differs by less than this are about equally in sight.</summary>
    public float Equal { get; init; } = MathF.PI / 180;
}

/// <summary>
/// What someone points at, and what they can do with it. What the view's line goes through comes first, and the nearest of
/// several in one line. Only when it goes through nothing does the nearest thing beside it count, and then a tremble doesn't
/// lose it again. Walls and shut doors hide what is behind them, and so does somebody who stands before it.
/// <para>How far beside the line still counts is said for people and for things apart, down to nothing.</para>
/// <para>The Engine's own picking (<see cref="InteractionFocus"/>) chooses among what is beside the line and holds on to it.</para>
/// </summary>
/// <param name="uses">Where usable things are found.</param>
/// <param name="who">Who points.</param>
/// <param name="tuning">How exactly they have to.</param>
public sealed class Pointing(Uses uses, ActorId who, PointingTuning? tuning = null)
{
    private static readonly Part timedAs = new("pointing");

    private readonly InteractionFocus focus = new();
    private readonly List<Usable> near = [];
    private readonly List<Use> offered = [], asked = [];
    private readonly List<InteractionCandidate> candidates = [];
    private readonly List<int> which = [];
    private readonly List<InteractionObservation> seen = [];

    /// <summary>How exactly they have to point from the next look on. A game sets it when they take up another device, or change it in its settings.</summary>
    public PointingTuning Tuning
    {
        get;
        set => field = Checked(value);
    } = Checked(tuning ?? new());

    private static PointingTuning Checked(PointingTuning tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        foreach (PointingHelp help in (ReadOnlySpan<PointingHelp>)[tuning.Things, tuning.People, tuning.Foes])
            if (!(help.Beside >= 0 && help.Slip >= help.Beside)) throw new ArgumentException("The view may slip at least as far beside a thing as they may point beside it to begin with.", nameof(tuning));
        return tuning;
    }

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
        using Timing timing = timedAs.Time();
        At = null;
        offered.Clear();
        candidates.Clear();
        which.Clear();
        if (from.Forward.LengthSquared() < .000001f) return;
        Vector3 eyes = from.Eyes, way = Vector3.Normalize(from.Forward);
        uses.Near(who, eyes, Tuning.Far, near);
        (int through, float first, float best) = (-1, float.PositiveInfinity, float.PositiveInfinity);
        EndpointCollider ignoreFrom = uses.ColliderFor(who);
        SpatialHit met = default;
        float open = near.Count == 0 ? 0 : uses.Barriers.Clear(Reaching.Look, eyes, eyes + way * Tuning.Far, ignoreFrom, default, out met);
        for (int i = 0; i < near.Count; i++)
        {
            Placed placed = near[i].Placed;
            if (!placed.Faces(eyes)) continue;
            EndpointCollider ignoreTo = uses.ColliderFor(near[i]);
            Vector3 point;
            if (placed.Meets(eyes, way, Tuning.Far) is float along)
            {
                if (along > open + placed.Slack && !placed.Is(met) && !ignoreTo.Matches(met)) continue;
                point = eyes + way * along;
                if (along < first) (first, through, best) = (along, candidates.Count, 0);
            }
            else
            {
                point = placed.NearestTo(eyes, way, Tuning.Far);
                float beside = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(point - eyes), way), -1, 1));
                // What is beside the line counts only within reach, or it would come before something nearer that they mean.
                PointingHelp help = Tuning.For(near[i]);
                if (beside > (focus.Selected?.Id == near[i].Actor.Entity.Value ? help.Slip : help.Beside) || !uses.IsNear(who, near[i]) || !placed.OpenAt(uses.Barriers, Reaching.Look, eyes, point, ignoreFrom, ignoreTo)) continue;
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
        // How far beside the line each may be was asked before. Of two things as far beside it the nearer one comes first.
        focus.Update(all, new InteractionQuery(eyes, way, MathF.PI, MathF.PI, Tuning.Far + 1, Tuning.Far + 1, AngularWeight: 1, DistanceWeight: .001f), seen);
        for (int i = 0; i < all.Length; i++) if (all[i].Target == focus.Selected) return i;
        return null;
    }
}
