using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-map.ts</c> draws of the map the player has open (<see cref="MapView"/>), and what they do there with the
/// pointer and the keyboard. The page moves the map by itself only while they pull it along.
/// <para>What is drawn on the map is sent until the page says that it has it. Of a map that draws itself the page gets the pieces that
/// are new, and only so many at once (<see cref="TilesAtOnce"/>).</para>
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.map"
/// Value="payload:worlds.map.v1" /&gt;</c>.</para>
/// </summary>
public sealed class MapPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.map", "worlds.map.v1");

    /// <summary>How many pieces of a map that draws itself go to the page at once.</summary>
    public int TilesAtOnce { get; init; } = 48;

    private readonly List<SeenTile> tiles = [];
    // Which map the page has, with which shapes on it, and up to where it has what was seen.
    private string? map;
    private IReadOnlyList<MapShape>? shapes;
    private int revision, asked;
    private int? has;
    private long seen;

    /// <summary>Writes the page's facts into the game's own projection and returns their index there. With no map open that is null, and nothing is worked out.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="view">The map, after its <see cref="MapView.Look"/>, or null in a scene without.</param>
    /// <param name="said">What has to be said to them there, such as why nothing came of the last thing they did. Nothing is "".</param>
    /// <param name="keys">What the keys do, by the names they have now.</param>
    /// <param name="types">Whether they have a keyboard before them, so that a mark's words are typed at once. With a controller they choose from those that stand ready.</param>
    public uint Write(UiValueBuilder values, MapView? view, string said = "", string keys = "", bool types = true)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (view is not { IsOpen: true })
        {
            (map, has, seen) = (null, null, 0);
            return values.Null();
        }
        MapSheet sheet = view.Sheet;
        if (map != sheet.Id) (map, seen) = (sheet.Id, 0);
        if (!ReferenceEquals(shapes, sheet.Shapes)) (shapes, revision) = (sheet.Shapes, revision + 1);
        MapPlace here = view.Book.Rules.Here;
        bool isHere = here.Map == sheet.Id;
        SeenMap? drawn = view.Book.Seen(sheet.Id);
        string? chosen = view.Chosen?.Id;
        uint[] points = new uint[view.Shown.Count];
        for (int i = 0; i < points.Length; i++)
        {
            MapPoint one = view.Shown[i];
            points[i] = values.Object(
                ("id", values.String(one.Id)),
                ("kind", values.String(one.Kind)),
                ("name", values.String(one.Name)),
                ("x", values.Number(one.At.X)),
                ("y", values.Number(one.At.Z)),
                ("first", values.Boolean(one.First)));
        }
        return values.Object(
            ("map", values.String(sheet.Id)),
            ("name", values.String(sheet.Name)),
            ("others", values.Boolean(view.Book.Rules.Maps.Count > 1)),
            ("asked", values.Number(asked)),
            ("revision", values.Number(revision)),
            ("shapes", has == revision ? values.Null() : Shapes(values, sheet.Shapes)),
            ("seen", drawn is null ? values.Null() : Seen(values, drawn, isHere ? drawn.StoreyOf(here.Feet.Y) : null)),
            ("centre", Point(values, view.Centre)),
            ("cross", Point(values, view.Cross)),
            ("across", values.Number(view.Across)),
            ("dragged", values.Boolean(view.IsDragged)),
            ("here", isHere ? values.Object(("x", values.Number(here.Feet.X)), ("y", values.Number(here.Feet.Z)), ("yaw", values.Number(here.Yaw))) : values.Null()),
            ("points", values.Array(points)),
            ("chosen", chosen is null ? values.Null() : values.String(chosen)),
            ("own", values.Boolean(view.Chosen?.Mark is not null)),
            ("asks", values.Boolean(view.Asks is not null)),
            ("writing", view.IsWriting ? Writing(values, view, types) : values.Null()),
            // The question comes before what was refused.
            ("said", values.String(said.Length > 0 && view.Asks is null ? said : view.Said)),
            ("keys", values.String(keys)));
    }

    private static uint Point(UiValueBuilder values, Vector2 at) => values.Object(("x", values.Number(at.X)), ("y", values.Number(at.Y)));

    private static uint Writing(UiValueBuilder values, MapView view, bool types)
    {
        string was = "";
        foreach (MapMark mark in view.Book.Marks) if (mark.Number == view.Writes) was = mark.Words;
        return values.Object(("ready", values.String(view.Ready)), ("was", values.String(was)), ("types", values.Boolean(types)), ("most", values.Number(MapBook.MostLetters)));
    }

    private static uint Shapes(UiValueBuilder values, IReadOnlyList<MapShape> shapes)
    {
        uint[] all = new uint[shapes.Count];
        for (int i = 0; i < all.Length; i++)
        {
            uint[] points = new uint[shapes[i].Points.Count * 2];
            for (int at = 0; at < points.Length; at++) points[at] = values.Number(at % 2 == 0 ? shapes[i].Points[at / 2].X : shapes[i].Points[at / 2].Y);
            all[i] = values.Object(("kind", values.String(shapes[i].Kind)), ("line", values.Boolean(shapes[i].IsLine)), ("points", values.Array(points)));
        }
        return values.Array(all);
    }

    private uint Seen(UiValueBuilder values, SeenMap drawn, int? storey)
    {
        tiles.Clear();
        long upTo = drawn.Since(seen, TilesAtOnce, tiles);
        uint[] all = new uint[tiles.Count];
        for (int i = 0; i < all.Length; i++)
            all[i] = values.Object(
                ("x", values.Number(tiles[i].At.X)),
                ("y", values.Number(tiles[i].At.Z)),
                ("storey", values.Number(tiles[i].At.Storey)),
                ("squares", values.String(tiles[i].Squares)));
        return values.Object(
            ("fine", values.Number(drawn.Rules.Fine)),
            ("side", values.Number(SeenMap.Side)),
            ("storey", storey is int on ? values.Number(on) : values.Null()),
            ("since", values.Number(seen)),
            ("upTo", values.Number(upTo)),
            ("tiles", values.Array(all)));
    }

    /// <summary>
    /// Does what the player asked for on the page, if the input is that. True when it was, and then why nothing came of it is in
    /// <paramref name="refused"/>. When the page only says what it has or lacks, the answer is false.
    /// </summary>
    public bool Do(MapView? view, in ProductInputEvent input, out Refusal? refused)
    {
        refused = null;
        if (!Intent.TryRead(input, MapJson.Default.MapRequest, out MapRequest? wanted)) return false;
        if (wanted.Act is "have" or "want")
        {
            if (wanted.Map == map) (has, seen) = wanted.Act == "have" ? ((int?)wanted.Revision, wanted.Seen) : (null, 0);
            return false;
        }
        asked = wanted.Number;
        // Something may have closed it since they clicked, or turned to another map.
        if (view is { IsOpen: true } && wanted.Map == view.Sheet.Id) refused = Do(view, wanted);
        return true;
    }

    private static Refusal? Do(MapView view, MapRequest wanted)
    {
        Vector2 at = new((float)wanted.X, (float)wanted.Y);
        switch (wanted.Act)
        {
            case "close": view.Close(); return null;
            case "back": view.Back(); return null;
            case "drag": view.Drag(null); return null;
            case "dropped": view.Drag(at); return null;
            case "zoom": view.Zoom(Math.Clamp(wanted.Steps, -10, 10), wanted.About ? at : null); return null;
            case "spot": view.Point(at); return null;
            case "point": return view.Point(wanted.Id ?? "", follow: false);
            case "other": return view.Other(1);
            case "word": view.Word(wanted.Steps); return null;
            // What they have typed stays, if it has to be put otherwise.
            case "mark": return view.Mark(wanted.Words);
            case "remove": return view.TakeOut();
            default: throw new JsonException($"The page of the map asked for '{wanted.Act}'.");
        }
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"spot", "point", "drag", "dropped", "zoom", "other", "mark", "word", "remove", "back" or "close". By itself the page says "have" and "want".</param>
/// <param name="Map">Which map it shows.</param>
/// <param name="Number">Counts what the page has asked for, so that it knows when that is done.</param>
/// <param name="X">A spot on the map: where they clicked, what the pointer is on, or where its middle has come to.</param>
/// <param name="Y">See there.</param>
/// <param name="About">Whether a zoom leaves that spot where it is. Otherwise it is the cross.</param>
/// <param name="Steps">How many steps nearer, or words further.</param>
/// <param name="Id">Which of what is on the map.</param>
/// <param name="Words">What they have typed on a mark, or null as they begin to write.</param>
/// <param name="Revision">For "have", the number of the shapes that the page has now.</param>
/// <param name="Seen">For "have", up to where it has what was seen.</param>
internal sealed record MapRequest(string Act, string Map, int Number = 0, double X = 0, double Y = 0, bool About = false, int Steps = 0, string? Id = null, string? Words = null, int Revision = 0, long Seen = 0);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MapRequest))]
internal sealed partial class MapJson : JsonSerializerContext;
