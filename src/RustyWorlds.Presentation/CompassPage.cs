using Rusty.Engine;
using RustyWorlds.Maps;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-compass.ts</c> draws of the <see cref="Compass"/>: which way the player faces, and what lies where. While
/// they only turn it writes the same words again and uses no new memory.
/// </summary>
public sealed class CompassPage
{
    private uint[] marks = [];

    /// <summary>Writes the page's facts into the game's own projection and returns their index there, which is null while it isn't shown.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="compass">The compass, after its <see cref="Compass.Look"/>, or null where it isn't shown.</param>
    public uint Write(UiValueBuilder values, Compass? compass)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (compass is null) return values.Null();
        ReadOnlySpan<CompassMark> all = compass.Marks;
        if (marks.Length < all.Length) marks = new uint[all.Length * 2];
        for (int i = 0; i < all.Length; i++)
        {
            ref readonly CompassMark one = ref all[i];
            marks[i] = values.Object(
                ("id", values.String(one.MapPoint.Id)),
                ("kind", values.String(one.MapPoint.Kind)),
                ("name", values.String(one.MapPoint.Name)),
                ("says", values.String(one.Says)),
                ("bearing", values.Number(one.Bearing)),
                ("ahead", values.Boolean(one.IsAhead)),
                ("named", values.Boolean(one.IsNamed)));
        }
        return values.Object(("yaw", values.Number(compass.Yaw)), ("marks", values.Array(marks.AsSpan(0, all.Length))));
    }
}
