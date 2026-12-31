using System.Globalization;
using System.Numerics;
using Crossroads.Houses;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Letter;

/// <summary>
/// The road of the letter: a smithy at its east end, the two houses in the middle and a farm in the west. From the smithy and from the farm nobody sees the houses, and there they
/// burn by the list. One second is one second, and the first day begins at ten.
/// </summary>
internal static class LetterMap
{
    internal const string You = TheLetter.You, Smith = "smith", Wife = "wife", Sister = "sister", Daughter = "daughter", Weaver = "weaver", Carter = "carter", Pedlar = "pedlar";
    internal const double Hour = 3600, Day = 24 * Hour;

    /// <summary>The hours at which something happens: they move, somebody comes by the old house, he waits no longer, the pedlar goes and comes, and the wind gets up.</summary>
    internal const double Begins = 10, Moves = 11, ComesBy = 12, SendsUnasked = 14, PedlarGoes = 17, PedlarComes = 9, Wind = 20;

    private const float RoadZ = 4;
    /// <summary>Where one comes in, a few steps from everybody, and which way one looks there: at the anvil and whoever stands by it.</summary>
    internal static readonly Vector3 Comes = new(60.5f, 0, 5);
    internal const float Looks = -.08f;
    /// <summary>The place that is called the smithy, from where one can talk to the smith and his wife.</summary>
    internal static readonly Vector3 AtTheSmithy = new(58.6f, 0, 1.4f);

    /// <summary>In which of the two houses the sister lives, and where one stands before it.</summary>
    internal const int HerHouse = 0;
    internal static readonly Spot AtHerHouse = new(TheLetter.Street, new(-4.8f, 0, .2f), MathF.PI), BeforeHerDoor = new(TheLetter.Street, new(-3.2f, 0, -.6f), 0), AtTheFarm = new(TheLetter.Street, new(-62, 0, -1), MathF.PI),
        BeforeTheFarm = new(TheLetter.Street, new(-60.4f, 0, .4f), -MathF.PI / 2), Away = new(TheLetter.Street, new(300, 0, 4));
    /// <summary>As far as the road goes in the east. Beyond it nobody is seen.</summary>
    internal const float RoadEnds = 131;

    /// <summary>Where everybody belongs. The weaver is one of the neighbours and has a place there.</summary>
    internal static readonly IReadOnlyDictionary<string, Spot> Places = new Dictionary<string, Spot>
    {
        [Smith] = new(TheLetter.Street, new(60, 0, -1), MathF.PI), [Wife] = new(TheLetter.Street, new(63.4f, 0, -1.4f), MathF.PI), [Carter] = new(TheLetter.Street, new(56.4f, 0, 8), 0), [Pedlar] = new(TheLetter.Street, new(54, 0, 0), MathF.PI),
        [Sister] = AtHerHouse, [Daughter] = new(TheLetter.Street, new(-65, 0, -1), MathF.PI),
    };

    /// <summary>Those who help when a house burns. The smith has a story of his own here, so his place among them is a cooper's.</summary>
    internal static readonly Helper[] Neighbours = [.. Helper.Two.Select(static one => one == Helper.Smith ? one with { Name = "cooper" } : one), Helper.Firemen];

    private static readonly Color Grass = new(.30f, .42f, .24f, 1), Dirt = new(.46f, .40f, .31f, 1), Barn = new(.40f, .25f, .20f, 1), Hedge = new(.16f, .28f, .16f, 1), Stone = new(.5f, .5f, .48f, 1), Wall = new(.62f, .56f, .46f, 1), Wood = new(.44f, .32f, .20f, 1), Iron = new(.20f, .20f, .22f, 1);

    internal static readonly Vector3 West = new(-70, -1, -14), East = new(66, 8, 24);
    internal static readonly Box[] Boxes =
    [
        // The road goes on past the hedge in the east, and so does whoever leaves by it.
        new(new(29, -.5f, 5), new(206, 1, 46), Grass),
        new(new(29, .005f, RoadZ), new(206, .03f, 3.2f), Dirt),
        new(new(29, 3, -6.5f), new(5, 6, 17), Barn),
        new(new(38, 2.5f, 15.5f), new(1.5f, 5, 20), Hedge),
        new(new(-2, 1.5f, -16), new(144, 3, 1), Hedge),
        new(new(-2, 1.5f, 26), new(144, 3, 1), Hedge),
        new(new(-73, 1.5f, 5), new(1, 3, 43), Hedge),
        new(new(68, 1.5f, -7.25f), new(1, 3, 18.5f), Hedge),
        new(new(68, 1.5f, 16), new(1, 3, 20), Hedge),
        // Nobody but the player is kept in by this one.
        new(new(68, 1.5f, RoadZ), new(1, 3, 4), Hedge) { IsHidden = true },
        // The two beside the road in the west leave it free, and one doesn't see far through between them.
        new(new(-26, 2.5f, -7), new(1.5f, 5, 18), Hedge),
        new(new(-34, 2.5f, 15.5f), new(1.5f, 5, 20), Hedge),
        new(new(4, .45f, 8.5f), new(1.2f, .9f, 1.2f), Stone),
        // The smithy with its anvil, the carter's cart, and the farm.
        new(new(62, 2, -7), new(8, 4, 7), Wall),
        new(new(60.9f, .45f, -.3f), new(.8f, .9f, .4f), Iron),
        new(new(54.4f, .7f, 9), new(2.4f, 1.4f, 1.5f), Wood),
        new(new(-63.5f, 2.5f, -7.5f), new(9, 5, 8), Wall),
        new(new(-57, .5f, -4), new(2, 1, 2), Wood),
    ];

    internal static readonly IReadOnlyDictionary<string, Color> Coats = new Dictionary<string, Color>
    {
        [Smith] = new(.30f, .28f, .30f, 1), [Wife] = new(.52f, .24f, .34f, 1), [Sister] = new(.24f, .40f, .56f, 1), [Daughter] = new(.52f, .64f, .74f, 1), [Carter] = new(.62f, .45f, .20f, 1), [Pedlar] = new(.42f, .30f, .54f, 1),
    };

    internal static double HourOf(double at) => (Begins + at / Hour) % 24;

    /// <summary>How long after the beginning of the first day an hour comes for the first time.</summary>
    internal static double At(double hour) => (hour - Begins + 24) % 24 * Hour;

    /// <summary>Such as "day 2, 08:30".</summary>
    internal static string When(double at) => string.Create(CultureInfo.InvariantCulture, $"day {(int)((at + Begins * Hour) / Day) + 1}, {Clock(at)}");
    internal static string Clock(double at) => TimeSpan.FromSeconds((Begins * Hour + at) % Day).ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    /// <summary>The way from one place to another: to the road, along it, and from the road. Its name says where it goes, so that a save needs nothing else.</summary>
    internal static Road Way(Vector3 from, Vector3 to) => Named(string.Create(CultureInfo.InvariantCulture, $"{from.X:0.##} {from.Z:0.##} {to.X:0.##} {to.Z:0.##}"));

    internal static Road Named(string way)
    {
        float[] at = [.. way.Split(' ').Select(one => float.Parse(one, CultureInfo.InvariantCulture))];
        List<Vector3> line = [new(at[0], 0, at[1])];
        // Whoever only goes a few steps doesn't go round by the road.
        if (Math.Abs(at[0] - at[2]) > 8)
        {
            Add(new(at[0], 0, RoadZ));
            Add(new(at[2], 0, RoadZ));
        }
        Add(new(at[2], 0, at[3]));
        if (line.Count == 1) line.Add(line[0] + new Vector3(.1f, 0, 0));
        return new Road(way, TheLetter.Street, line);

        void Add(Vector3 next)
        {
            if (Vector3.Distance(line[^1], next) > .05f) line.Add(next);
        }
    }

    internal static float Flat(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));
}
