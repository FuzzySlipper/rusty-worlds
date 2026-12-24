using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// Whether Rusty Wandering's places fit: one land, walked for hundreds of kilometres, with a town, a cave and a tower that are
/// part of its ground, and an older ruin with a space of its own.
/// </summary>
public sealed class WanderingPlacesFitTests
{
    private const string Land = "the land", Town = "Harrow", Cave = "cave 17", Vault = "cave 17: the vault", Tower = "tower 4", Ruin = "ruin 9";
    private const int Square = 256;

    private static readonly Question<bool> Roof = new("a roof", false), Camp = new("whether you may camp", true);
    private static readonly Question<float> Dark = new("how dark it is", 0);

    /// <summary>Three hundred kilometres out, where a number that counts from the middle of the land is right to three centimetres.</summary>
    private static readonly Vector3 Far = new(300_000, 0, -240_000);

    private readonly Atlas atlas = new();

    public WanderingPlacesFitTests()
    {
        Place land = atlas.Outermost(Land, Square);
        // A town's outline is round, and a cave's is whichever cells of its box are hollow.
        atlas.Joined(Town, land, new Bounds(new(-90, -4, -90), new(90, 40, 90), point => point.X * point.X + point.Z * point.Z <= 90 * 90), Far).Says(Camp, false);
        Place cave = atlas.Joined(Cave, land, new Bounds(new(0, 0, 0), new(80, 30, 40), Hollow), Far + new Vector3(120, -28, 0)).Says(Roof, true).Varies(Dark, (at, outside) => float.Lerp(outside, 1, Math.Clamp((26 - at.Feet.Y) / 10, 0, 1)));
        atlas.Joined(Vault, cave, new Bounds(new(60, 0, 10), new(80, 8, 30))).Says(Camp, false);
        atlas.Joined(Tower, land, new Bounds(new(0, 0, 0), new(12, 30, 12)), Far + new Vector3(0, 0, 200)).Says(Roof, true);
        atlas.Apart(Ruin, atlas.At(new(Land, Far + new Vector3(500, 0, 0))), new(10, 0, 10)).Says(Roof, true).Says(Dark, .9f).Says(Camp, false);
    }

    /// <summary>A passage that falls a metre in two, three metres high, and the hall at its end.</summary>
    private static bool Hollow(Vector3 point) => point.X < 56 ? point.Y >= 28 - point.X / 2 - .1f && point.Y <= 31 - point.X / 2 && point.Z is > 18 and < 22 : point.Y < 8;

    /// <summary>#10889: into the cave, down, into its vault and out again, on foot, and exact to the last digit at every step.</summary>
    [Fact]
    public void A_cave_three_hundred_kilometres_out_is_walked_into_with_no_wait_and_nothing_rounded()
    {
        List<string> told = [];
        ParishGame game = new(atlas, told: [new Leaves("the page", edge => told.Add($"-{edge.Place}")), new Enters("the page", edge => told.Add($"+{edge.Place}"))]);
        string outside = atlas.At(atlas.In(Land, new(Cave, new(-1, 28, 20)))).Name;
        ActorId player = game.Put("captain", atlas.In(outside, new(Cave, new(-1, 28, 20))));
        float last = 0;
        for (int i = 0; i < 280; i++) Walk(i < 4 ? 0 : i < 228 ? -.125f : 0, forward: true);
        Assert.Equal((Vault, 1f, false), (game.PlaceOf(player), last, atlas.Ask(Camp, game.Roster.Where(player)!.Value)));
        for (int i = 279; i >= 0; i--) Walk(i < 4 ? 0 : i < 228 ? .125f : 0, forward: false);
        Assert.Equal((outside, atlas.In(outside, new(Cave, new(-1, 28, 20))).Feet), (game.PlaceOf(player), game.Roster.Where(player)!.Value.Feet));
        Assert.Equal([$"-{outside}", $"+{Cave}", $"+{Vault}", $"-{Vault}", $"-{Cave}", $"+{outside}"], told);

        void Walk(float up, bool forward)
        {
            game.Go(player, new(forward ? .25f : -.25f, up, 0));
            Assert.Equal(Presence.Awake, game.Roster.PresenceOf(player));
            float dark = atlas.Ask(Dark, game.Roster.Where(player)!.Value);
            Assert.InRange(MathF.Abs(dark - last), 0, .02f);
            last = dark;
        }
    }

    /// <summary>Its code asks sixty times whether you are in "a separate space". What it wants to know has an answer of its own each time.</summary>
    [Fact]
    public void What_a_separate_space_stood_for_is_asked_for_by_itself()
    {
        Spot street = new(Town, new(5, 0, 5)), ruin = new(Ruin, new(5, 0, 5)), hall = new(Cave, new(60, 1, 5)), tower = new(Tower, new(6, 0, 6));
        Assert.Equal([false, true, true, true], new[] { street, ruin, hall, tower }.Select(at => atlas.Ask(Roof, at)));
        Assert.Equal([0, .9f, 1, 0], new[] { street, ruin, hall, tower }.Select(at => atlas.Ask(Dark, at)));
        // Whether the land's own creatures can come at you, and whether its map has you on it.
        Assert.Equal([true, false, true, true], new[] { street, ruin, hall, tower }.Select(at => atlas.Together(at.Place, Land)));
        Assert.All(new[] { street, ruin, hall, tower }, at => Assert.True(atlas.Within(at.Place, Land)));
    }

    /// <summary>The ground between the tower's storeys and beside the town is the land's, a square at a time.</summary>
    [Fact]
    public void The_open_land_is_a_place_too_and_its_name_says_where()
    {
        Assert.Equal(Town, At(Far + new Vector3(63, 0, 63)));
        // In the corner of the town's box, and out of its round.
        Assert.Equal($"{Land} 1172,-938", At(Far + new Vector3(64, 0, 64)));
        Assert.Equal(Tower, At(Far + new Vector3(6, 12, 206)));
        // Over the passage of the cave.
        Assert.Equal($"{Land} 1172,-938", At(Far + new Vector3(140, 0, 20)));

        string At(Vector3 feet) => atlas.At(new Spot(Land, feet)).Name;
    }
}
