using System.Globalization;
using System.Numerics;
using System.Security;
using System.Text;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>Something to be shown on a <see cref="TownDrawing"/> beside the town itself, such as the player, or somebody who lives there.</summary>
/// <param name="Name">What stands beside it.</param>
/// <param name="At">Where, in the town's own coordinates.</param>
/// <param name="Color">Its colour, as a page in the browser has it.</param>
public readonly record struct TownMark(string Name, Vector3 At, string Color = "#111");

/// <summary>
/// A town from above, as a picture (SVG): its buildings by what they are, their doors, streets, spots, walls and ways in, and in red what is wrong with it (<see cref="TownFaults"/>). It goes by what the
/// town says of itself, so it draws any town of any game, also one that nobody has ever been to. North is up.
/// </summary>
/// <example><code>
/// page.Picture("The village", new TownDrawing().Of(towns["village"]));
/// File.WriteAllText("towns.svg", new TownDrawing().Sheet(names.Select(name => towns[name])));
/// </code></example>
public sealed class TownDrawing
{
    private const float Around = 4;

    // Colours that can be told apart, one after the other for each kind of building.
    private static readonly string[] Colors = ["#d9a25f", "#7fa7c9", "#b9c97a", "#c98a9b", "#9f8cc4", "#7dbfa8", "#d6c36a", "#a99a86", "#8fb0e0", "#e0a58c", "#9ac18a", "#c4b0d8"];
    private const string Fault = "#c4161c", Ink = "#3a332b";

    /// <summary>What colour a building has, as a page in the browser has it. Otherwise each kind gets one of its own, in the order of their names.</summary>
    public Func<Building, string?>? ColorOf { get; init; }

    /// <summary>What a town is called. Otherwise it is the name of its place.</summary>
    public Func<Town, string>? NameOf { get; init; }

    /// <summary>How wide one town of a <see cref="Sheet(IEnumerable{Town}, int)"/> is on it, and how wide one is by itself.</summary>
    public int Wide { get; init; } = 640;

    /// <summary>One town.</summary>
    /// <param name="town">The town, as it is now.</param>
    /// <param name="marks">What else to show.</param>
    public string Of(Town town, params IEnumerable<TownMark> marks)
    {
        ArgumentNullException.ThrowIfNull(town);
        ArgumentNullException.ThrowIfNull(marks);
        return Sheet([town], KindsOf([town]), 1, _ => marks);
    }

    /// <summary>Many towns side by side, all to the same scale, so that a large one is larger.</summary>
    /// <param name="towns">The towns, in the order in which they are read.</param>
    /// <param name="across">How many there are beside each other, or 0 for as many as there are rows.</param>
    public string Sheet(IEnumerable<Town> towns, int across = 0)
    {
        Town[] all = [.. towns];
        return Sheet(all, KindsOf(all), across > 0 ? across : Math.Max(1, (int)Math.Ceiling(Math.Sqrt(all.Length))), static _ => []);
    }

    private static string[] KindsOf(Town[] towns) => [.. towns.SelectMany(town => town.Buildings).Where(building => building.Number != Building.OpenAir).Select(building => building.Kind).Distinct().Order(StringComparer.Ordinal)];

    private string Sheet(Town[] towns, string[] kinds, int across, Func<Town, IEnumerable<TownMark>> marks)
    {
        const int line = 18, gap = 12;
        (Town Town, Vector2 Least, Vector2 Size, IReadOnlyList<TownFault> Faults, TownMark[] Marks)[] all = [.. towns.Select(town =>
        {
            TownMark[] its = [.. marks(town)];
            IReadOnlyList<TownFault> faults = TownFaults.Of(town);
            (Vector2 least, Vector2 most) = Reach(town, its, faults);
            return (town, least, most - least, faults, its);
        })];
        float scale = all.Length == 0 ? 1 : Wide / MathF.Max(1, all.Max(one => MathF.Max(one.Size.X, one.Size.Y)));
        StringBuilder into = new();
        float top = gap;
        for (int row = 0; row * across < all.Length; row++)
        {
            float tall = 0;
            for (int i = row * across; i < Math.Min(all.Length, (row + 1) * across); i++)
            {
                (Town town, Vector2 least, Vector2 size, IReadOnlyList<TownFault> faults, TownMark[] its) = all[i];
                float left = gap + i % across * (Wide + gap), below = top + line * 1.5f;
                Text(into, left, top + line * .9f, line, "#111", $"{NameOf?.Invoke(town) ?? town.Name}, {town.Buildings.Count(one => one.Number != Building.OpenAir)} buildings", "font-weight=\"bold\"");
                into.Append($"<svg x=\"{N(left)}\" y=\"{N(below)}\" width=\"{N(size.X * scale)}\" height=\"{N(size.Y * scale)}\" viewBox=\"{N(least.X)} {N(least.Y)} {N(size.X)} {N(size.Y)}\">");
                Draw(into, town, kinds, faults, its, 1 / scale, least, size);
                into.Append("</svg>");
                below += size.Y * scale + line;
                foreach (string says in Says(town, faults))
                {
                    Text(into, left, below, line * .8f, faults.Count > 0 ? Fault : Ink, says);
                    below += line;
                }
                tall = MathF.Max(tall, below - top);
            }
            top += tall + gap;
        }
        float right = gap + Math.Min(across, Math.Max(1, all.Length)) * (Wide + gap), at = gap;
        // What the colours mean.
        foreach (string kind in kinds)
        {
            float wide = line * 1.6f + kind.Length * line * .5f;
            if (at + wide > right && at > gap) (at, top) = (gap, top + line * 1.3f);
            into.Append($"<rect x=\"{N(at)}\" y=\"{N(top)}\" width=\"{N(line * .8f)}\" height=\"{N(line * .8f)}\" fill=\"{Safe(ColorOf?.Invoke(new Building(1, "", kind, [])) ?? Colors[Array.IndexOf(kinds, kind) % Colors.Length])}\" stroke=\"{Ink}\"/>");
            Text(into, at + line * 1.1f, top + line * .7f, line * .8f, Ink, kind);
            at += wide;
        }
        if (kinds.Length > 0) top += line * 1.3f;
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(right)}\" height=\"{N(top + gap)}\" viewBox=\"0 0 {N(right)} {N(top + gap)}\" font-family=\"sans-serif\"><rect width=\"100%\" height=\"100%\" fill=\"#f3efe4\"/>{into}</svg>";
    }

    /// <summary>What stands under a town: what is wrong, or that nothing is.</summary>
    private static IEnumerable<string> Says(Town town, IReadOnlyList<TownFault> faults)
    {
        const int most = 6;
        if (town.Plan is null) return ["It isn't laid out yet."];
        if (faults.Count == 0) return ["Nothing is wrong with it."];
        return faults.Count <= most ? faults.Select(one => one.Says) : [.. faults.Take(most - 1).Select(one => one.Says), $"and {faults.Count - most + 1} more"];
    }

    /// <summary>How far everything that is drawn reaches.</summary>
    private static (Vector2 Least, Vector2 Most) Reach(Town town, TownMark[] marks, IReadOnlyList<TownFault> faults)
    {
        TownPlan plan = town.Plan ?? TownPlan.Empty;
        Vector2[] all =
        [
            .. plan.Sites.SelectMany(site => site.Outline), .. plan.Walls.SelectMany(wall => wall.Line).Select(Flat), .. plan.Streets.SelectMany(street => street.Line).Select(Flat),
            .. plan.WaysIn.Select(way => Flat(way.At.Feet)), .. marks.Select(mark => Flat(mark.At)), .. plan.Sites.SelectMany(site => site.Doors).Select(door => Flat(door.Step.Feet)),
            .. town.Buildings.SelectMany(building => town.StandsAt(building.Number)).Select(spot => Flat(spot.Feet)), .. faults.Select(fault => Flat(fault.At)),
        ];
        return all.Length == 0 ? (default, new(1)) : (all.Aggregate(Vector2.Min) - new Vector2(Around), all.Aggregate(Vector2.Max) + new Vector2(Around));
    }

    /// <summary>One town in its own coordinates, where one dot of the picture is so many metres.</summary>
    private void Draw(StringBuilder into, Town town, string[] kinds, IReadOnlyList<TownFault> faults, TownMark[] marks, float dot, Vector2 least, Vector2 size)
    {
        into.Append($"<rect x=\"{N(least.X)}\" y=\"{N(least.Y)}\" width=\"{N(size.X)}\" height=\"{N(size.Y)}\" fill=\"#dfe6c8\"/>");
        if (town.Plan is not TownPlan plan) return;
        foreach (Street street in plan.Streets)
        {
            into.Append($"<polyline points=\"{Points(street.Line.Select(Flat))}\" fill=\"none\" stroke=\"#cdbb95\" stroke-width=\"{N(street.Width)}\" stroke-linejoin=\"round\" stroke-linecap=\"round\"><title>{Safe(street.Name)}</title></polyline>");
            foreach (Narrow narrow in street.Narrows) Line(into, street.Line, narrow.From, narrow.To, "#8d6f4a", MathF.Max(dot * 2, (street.Width - narrow.Width) / 2));
        }
        foreach (TownWall wall in plan.Walls)
            into.Append($"<polyline points=\"{Points(wall.Line.Select(Flat))}\" fill=\"none\" stroke=\"{Ink}\" stroke-width=\"{N(MathF.Max(wall.Thick, dot * 2))}\" stroke-linejoin=\"round\"{(wall.Line[0] == wall.Line[^1] ? " stroke-linecap=\"round\"" : "")}><title>{Safe(wall.Name)}</title></polyline>");
        foreach (Building building in town.Buildings)
        {
            if (plan.SiteOf(building.Number) is not Site site) continue;
            string color = ColorOf?.Invoke(building) ?? Colors[Array.IndexOf(kinds, building.Kind) % Colors.Length];
            string says = $"{building.Number} {building.Name}, {building.Kind}: {string.Join(", ", building.Rooms.Select(room => $"{room.Many} {room.For}"))}";
            into.Append($"<polygon points=\"{Points(site.Outline)}\" fill=\"{Safe(color)}\" stroke=\"{Ink}\" stroke-width=\"{N(dot * 1.5f)}\"><title>{Safe(says)}</title></polygon>");
            foreach (TownDoor door in site.Doors)
            {
                // From the doorstep back to the door.
                (Vector2 step, Vector2 back) = (Flat(door.Step.Feet), -Way(door.Step.Yaw));
                Stroke(into, step, step + back * .9f, Ink, MathF.Max(.5f, dot * 3), door.Name);
            }
        }
        // Over the walls, which they lead through.
        foreach (WayIn way in plan.WaysIn)
        {
            Vector2 at = Flat(way.At.Feet), inward = Way(way.At.Yaw), aside = new Vector2(-inward.Y, inward.X) * way.Width / 2;
            Stroke(into, at - aside, at + aside, way.Open ? "#4f9d3a" : "#8a4b1f", MathF.Max(.8f, dot * 5), $"{way.Name}, {(way.Open ? "open" : "shut")}, {N(way.Width)} m wide");
        }
        foreach (Building building in town.Buildings)
        {
            foreach (Spot spot in town.StandsAt(building.Number))
            {
                Vector2 at = Flat(spot.Feet);
                into.Append($"<circle cx=\"{N(at.X)}\" cy=\"{N(at.Y)}\" r=\"{N(MathF.Max(.22f, dot * 1.5f))}\" fill=\"#fff\" stroke=\"{Ink}\" stroke-width=\"{N(dot)}\"/>");
                Stroke(into, at, at + Way(spot.Yaw) * MathF.Max(.6f, dot * 4), Ink, dot);
            }
            // Under the house, where it hides nothing of what is in it.
            if (plan.SiteOf(building.Number) is Site site) Text(into, site.Middle.X, site.Outline.Max(corner => corner.Y) + dot * 13, dot * 12, "#111", building.Name, $"text-anchor=\"middle\" {Halo(dot)}");
        }
        List<Vector2> written = [];
        foreach (TownMark mark in marks)
        {
            Vector2 at = Flat(mark.At);
            into.Append($"<circle cx=\"{N(at.X)}\" cy=\"{N(at.Y)}\" r=\"{N(dot * 4)}\" fill=\"{Safe(mark.Color)}\"/>");
            // Those who stand together have their names one under the other.
            Vector2 name = at + new Vector2(6, 3) * dot;
            while (written.Exists(one => MathF.Abs(one.X - name.X) < dot * 40 && MathF.Abs(one.Y - name.Y) < dot * 9.9f)) name.Y += dot * 10;
            written.Add(name);
            Text(into, name.X, name.Y, dot * 10, mark.Color, mark.Name, Halo(dot));
        }
        foreach (TownFault fault in faults)
            into.Append($"<circle cx=\"{N(fault.At.X)}\" cy=\"{N(fault.At.Z)}\" r=\"{N(MathF.Max(1, dot * 9))}\" fill=\"none\" stroke=\"{Fault}\" stroke-width=\"{N(dot * 3)}\"><title>{Safe(fault.Says)}</title></circle>");
    }

    /// <summary>The part of a line from so many metres along it to so many.</summary>
    private static void Line(StringBuilder into, IReadOnlyList<Vector3> line, double from, double to, string color, float wide)
    {
        double along = 0;
        for (int i = 1; i < line.Count; i++)
        {
            (Vector2 one, Vector2 other) = (Flat(line[i - 1]), Flat(line[i]));
            double length = Vector2.Distance(one, other), begins = Math.Clamp((from - along) / length, 0, 1), ends = Math.Clamp((to - along) / length, 0, 1);
            if (ends > begins) Stroke(into, Vector2.Lerp(one, other, (float)begins), Vector2.Lerp(one, other, (float)ends), color, wide);
            along += length;
        }
    }

    private static void Stroke(StringBuilder into, Vector2 from, Vector2 to, string color, float wide, string? says = null) =>
        into.Append($"<line x1=\"{N(from.X)}\" y1=\"{N(from.Y)}\" x2=\"{N(to.X)}\" y2=\"{N(to.Y)}\" stroke=\"{color}\" stroke-width=\"{N(wide)}\">{(says is null ? "" : $"<title>{Safe(says)}</title>")}</line>");

    private static void Text(StringBuilder into, float x, float y, float size, string color, string text, string more = "") =>
        into.Append($"<text x=\"{N(x)}\" y=\"{N(y)}\" font-size=\"{N(size)}\" fill=\"{Safe(color)}\" {more}>{Safe(text)}</text>");

    private static string Halo(float dot) => $"stroke=\"#f3efe4\" stroke-width=\"{N(dot * 2.5f)}\" stroke-linejoin=\"round\" paint-order=\"stroke\"";
    private static string Points(IEnumerable<Vector2> points) => string.Join(' ', points.Select(at => $"{N(at.X)},{N(at.Y)}"));
    private static Vector2 Way(float yaw) => new(MathF.Sin(yaw), -MathF.Cos(yaw));
    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
    private static string N(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Safe(string text) => SecurityElement.Escape(text);
}

file static class Stands
{
    /// <summary>Where one can stand in a building or in the open, of those spots that lie in the town's own coordinates.</summary>
    internal static IEnumerable<Spot> StandsAt(this Town town, int building) =>
        (town.BuildingOf(building) is null ? null : town.LookUpClose(building))?.Where(spot => !spot.Checked || spot.At is not null).Select(spot => spot.At ?? spot.Named.At).Where(at => at.Place == town.Name) ?? [];
}
