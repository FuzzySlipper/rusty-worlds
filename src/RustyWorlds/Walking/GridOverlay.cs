using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// The grid that people walk by about the player: a green mark in every cell that can be stood in, and a larger red one where something
/// that the game has said closes it, such as deep water. A shut door mostly closes no cell and only parts two, which <see cref="DoorsOverlay"/> shows. A red line between two cells that the grid joins goes through something solid, and whoever
/// walks there goes through a wall.
/// <para>The cells are read again only when the grid changes or the player has gone on by half a metre.</para>
/// </summary>
/// <param name="grid">The grid where the player is, or null while there is none.</param>
/// <param name="barriers">What stands in the way of a body.</param>
/// <param name="cells">How many cells are drawn each way.</param>
public sealed class GridOverlay(Func<WalkGrid?> grid, Barriers barriers, int cells = 24) : IOverlay
{
    /// <summary>How far above and below the player a floor is drawn, in metres, and how far they go before all is read again.</summary>
    private const float Level = 3, Further = .5f;

    /// <summary>How high above the floor a line between two cells is tried, in metres: at the shins and the chest.</summary>
    private static readonly float[] Heights = [.3f, 1.2f];

    private readonly Drawing kept = new();
    private (WalkGrid Grid, ulong Revision, Vector3 At)? read;
    private string says = "";
    private bool wrong;

    public string Name => "grid";
    public string Shows => "Where walkers can stand about you, what is closed to them, and where the grid leads through a wall.";

    public void Draw(Drawing on)
    {
        if (grid() is not WalkGrid { Usable: true } walked)
        {
            read = null;
            on.Note("grid: there is none here", Ink.Refused);
            return;
        }
        if (read is not { } last || last.Grid != walked || last.Revision != walked.Revision || Vector3.Distance(last.At, on.At) > Further)
        {
            Read(walked, on.At);
            read = (walked, walked.Revision, on.At);
        }
        on.Add(kept);
        on.Note(says, wrong ? Ink.Refused : Ink.Asked);
    }

    public void Off() => read = null;

    private void Read(WalkGrid walked, Vector3 at)
    {
        kept.Begin("", at, 0);
        (int open, int closed, int through) = (0, 0, 0);
        (long X, long Z) middle = walked.ColumnAt(at);
        for (long z = middle.Z - cells; z <= middle.Z + cells; z++)
            for (long x = middle.X - cells; x <= middle.X + cells; x++)
                foreach (GridSupport one in walked.Column(x, z))
                {
                    if (MathF.Abs(one.StandingY - at.Y) > Level) continue;
                    if (walked.Blocks(one.Cell))
                    {
                        closed++;
                        kept.Mark(one.Stand, .2f, Ink.Refused);
                        continue;
                    }
                    open++;
                    kept.Mark(one.Stand, .08f, Ink.Fine, onTop: false);
                    through += Through(walked, one, walked.Column(x + 1, z)) + Through(walked, one, walked.Column(x, z + 1));
                }
        (says, wrong) = ($"grid {walked.Id}: {open} cells open, {closed} closed, {through} ways through a wall", through > 0);
    }

    /// <summary>Draws where the grid leads from a cell straight into the next one with something solid between them, and says in how many places.</summary>
    private int Through(WalkGrid walked, in GridSupport one, ReadOnlySpan<GridSupport> next)
    {
        int found = 0;
        foreach (ref readonly GridSupport other in next)
        {
            if (MathF.Abs(other.StandingY - one.StandingY) > walked.Config.Character.Surface.MaximumStepHeight || walked.Blocks(other.Cell) || !Walled(one.Stand, other.Stand)
                || !walked.Leads(one.Stand, other.Stand, 2, 8)) continue;
            found++;
            kept.Line(one.Stand + Vector3.UnitY * .15f, other.Stand + Vector3.UnitY * .15f, Ink.Refused);
        }
        return found;
    }

    private bool Walled(Vector3 one, Vector3 other)
    {
        float floor = MathF.Max(one.Y, other.Y);
        foreach (float height in Heights)
            if (barriers.Stops(Reaching.Body, one with { Y = floor + height }, other with { Y = floor + height })) return true;
        return false;
    }
}
