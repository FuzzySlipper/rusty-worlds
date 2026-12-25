using System.Numerics;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// Helps somebody keep the view on what they mean. It turns more slowly the nearer it comes, and follows gently, by as much as
/// the game says for each kind (<see cref="PointingHelp.View"/>), down to nothing. First comes whoever they fight, and else what
/// they point at, if they could do something with it from where they are.
/// <para>It holds on to the middle from side to side, and at any height between the middle and the top. So whoever looks somebody in the
/// face isn't drawn down to their belt.</para>
/// <para>What is behind a wall or out of reach gets no hold on the view. And only the view is helped: a blow or an arrow goes
/// where they look, and nothing here bends it.</para>
/// <para>The slowing and the following are the Engine's (<see cref="AimAssist"/>). This finds what it may hold on to.</para>
/// </summary>
/// <param name="pointing">What they point at, and how much each kind of thing helps them (<see cref="Pointing.Tuning"/>).</param>
public sealed class ViewHelp(Pointing pointing)
{
    private readonly AimAssist assist = new();
    private readonly List<InteractionCandidate> about = [];

    /// <summary>
    /// Adds whoever they fight and could meet from where they are, no further beside the way they look than so many radians
    /// (<see cref="Actors.Strikes.InReach"/>). It is asked only while <see cref="PointingTuning.Foes"/> help with the view. Left
    /// out, they fight nobody.
    /// </summary>
    public Action<Gaze, float, List<InteractionCandidate>>? Foes { get; init; }

    /// <summary>How far the view turns in this update, to the right and up in radians, when they turned it so far themselves. Without any help that is the same.</summary>
    /// <param name="from">Where they look from, and which way before they turned.</param>
    /// <param name="turned">How far they turned the view, to the right and up, in radians.</param>
    /// <param name="seconds">How long the update is.</param>
    /// <param name="active">
    /// Whether to help now. A game says no while they neither turn nor walk, or the view would wander off by itself, and while the
    /// world stands still or a list has the keys.
    /// </param>
    public Vector2 Turn(in Gaze from, Vector2 turned, float seconds, bool active)
    {
        PointingTuning tuning = pointing.Tuning;
        about.Clear();
        if (active && seconds > 0)
        {
            if (tuning.Foes.View is not null && Foes is not null)
            {
                Foes(from, tuning.Foes.Slip, about);
                if (Held(from, ref turned, seconds, tuning.Foes, tuning.Foes.Beside)) return turned;
                about.Clear();
            }
            if (pointing is { At: Usable at, InHand: InHand.Yes, Offered.Count: > 0 } && tuning.For(at) is { View: not null } help)
            {
                Extent bounds = at.Placed.Bounds;
                Vector3 held = Standing.HeldOn(bounds.Middle, bounds.Max.Y - bounds.Middle.Y, from.Eyes, from.Forward);
                about.Add(new(new(at.Actor.Entity.Value, 0), "", held, float.MaxValue, InteractionVisibility.Visible, InteractionAvailability.Available));
                // They have it already, so its middle may be as far off as they may slip.
                if (Held(from, ref turned, seconds, help, help.Slip)) return turned;
            }
        }
        assist.Focus.Clear();
        return turned;
    }

    private bool Held(in Gaze from, ref Vector2 turned, float seconds, PointingHelp help, float beside)
    {
        if (about.Count == 0) return false;
        AimAssistReadout helped = assist.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(about),
            new InteractionQuery(from.Eyes, from.Forward, beside, help.Slip, float.MaxValue, float.MaxValue), turned, seconds, help.View!, active: true);
        if (helped.Focus.Selected is null) return false;
        turned = helped.LookDeltaRadians;
        return true;
    }
}
