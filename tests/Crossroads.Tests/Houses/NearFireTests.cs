using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Crossroads.Houses;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using Xunit.Abstractions;

namespace Crossroads.Tests.Houses;

/// <summary>The two houses with the Engine's own fire, without a picture.</summary>
public sealed class NearFireTests(ITestOutputHelper writes)
{
    private static readonly Vector3 There = Blaze.There, Away = new(0, 0, 200);

    /// <summary>The left house has burnt for a while. The player goes away for some seconds and comes back, or saves and loads, and finds about as much of it on fire as they left.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_burns_on_as_it_was_after_a_short_walk_away_and_after_a_save(bool saves)
    {
        using Blaze blaze = new();
        blaze.Torch(0, HouseMap.Front);
        blaze.Play(100, There);
        int[] was = blaze.Burning(0);
        writes.WriteLine($"{blaze.Spent.Elapsed.TotalSeconds:0.0} s for {blaze.Game.Clock.Now:0} s of play. As they go {string.Join(' ', was)} burn");
        Assert.True(was.Sum() > 100);
        if (saves) blaze.SaveAndLoad(There);
        else
        {
            blaze.Play(3, Away);
            Assert.Equal([0, 0], blaze.Game.Sites.All.Select(site => site.IsNear ? 1 : 0));
        }
        blaze.Play(1, There);
        int[] now = blaze.Burning(0);
        writes.WriteLine($"and as they are back {string.Join(' ', now)}");
        Assert.InRange(now.Sum(), was.Sum() * .7, was.Sum() * 1.4);
        for (int i = 0; i < was.Length; i++) Assert.True(was[i] < 5 || now[i] > 0, $"{HouseMap.Parts[i].Name} has gone out");
    }

    /// <summary>A bomb has made a hole near the player. In the first second after it they save and load, or are gone. The hole is there, what is left of the wall burns, and it burns down.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_saves_or_is_gone_in_the_first_second_after_the_bomb_finds_what_it_did(bool saves)
    {
        using Blaze blaze = new();
        blaze.Play(1, There);
        SitePart front = blaze.Part(1, HouseMap.Front);
        blaze.Do(() => blaze.Game.Bomb(front));
        blaze.Play(HousesGame.Fuse + .5, There);
        Assert.Equal(Left.Through, front.Left);
        if (saves) blaze.SaveAndLoad(There);
        blaze.Play(1, Away);
        front = blaze.Part(1, HouseMap.Front);
        Assert.Equal((Left.Through, true), (front.Left, blaze.Burns(front)));
        blaze.Play(4, There);
        Assert.True(blaze.Burns(front));
        blaze.Do(() => blaze.Game.Pass(900));
        Assert.Equal(Left.Gone, front.Left);
    }

    /// <summary>The same at the very moment, in the rain and with the neighbours there: the bomb takes the drawer with the letter, and before anything else happens it is saved. All of it is as if nobody had.</summary>
    [Fact]
    public void Whoever_saves_in_the_very_step_of_the_bomb_loses_nothing_of_it()
    {
        (string[] played, string[] saved) = (Play(false), Play(true));
        writes.WriteLine(string.Join("; ", played));
        Assert.Contains(played, line => line.StartsWith("broken to pieces", StringComparison.Ordinal));
        Assert.Equal(2, played.Count(line => line.StartsWith(Neighbours.Hurries, StringComparison.Ordinal)));
        Assert.Equal(played, saved);

        static string[] Play(bool saves)
        {
            using Blaze blaze = new(helpers: Helper.Two);
            blaze.Do(() => blaze.Game.Rains = true);
            blaze.Play(1, There);
            blaze.Do(() =>
            {
                for (int i = 0; i < 2; i++) blaze.Game.Bomb(blaze.Part(0, HouseMap.Back));
            });
            while (blaze.Part(0, HouseMap.Back).Left != Left.Gone) blaze.Play(.1, There);
            if (saves) blaze.SaveAndLoad(There);
            blaze.Play(1, Away);
            HousesGame game = blaze.Game;
            return [$"rain {game.Rains}", .. game.TheLetter.History.Lines.Select(line => FormattableString.Invariant($"{line.What} {line.InName} {line.At:0.00}")),
                .. game.Sites.Ongoing.Where(one => one.What is Neighbours.Hurries or HousesGame.Burning).Select(one => FormattableString.Invariant($"{one.What} {(one.What == Neighbours.Hurries ? one.Much : one.Part)} {one.Since:0.00}")).Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>The same bomb with the same people at work ends the same to the last cube, whether each step comes by itself, or sixty at a time, or somebody saves every now and then.</summary>
    [Fact]
    public void A_bomb_ends_the_same_however_fast_the_steps_come()
    {
        string slow = Play(1), quick = Play(60), saved = Play(7, saves: true);
        writes.WriteLine(slow);
        Assert.Contains("caught", slow, StringComparison.Ordinal);
        Assert.Equal(slow, quick);
        Assert.Equal(slow, saved);

        static string Play(int atOnce, bool saves = false)
        {
            using Blaze blaze = new(helpers: Helper.Two);
            blaze.Do(() => blaze.Game.Bomb(blaze.Part(0, HouseMap.Front)));
            for (int i = 0; i < 2700; i += atOnce)
            {
                blaze.Play(Math.Min(atOnce, 2700 - i) / 60d, There, atOnce, 1f / 60);
                if (saves) blaze.Do(() => blaze.Game.Save(There, 0));
            }
            List<Happening> told = [];
            blaze.Game.Happenings.Since(0, told);
            return string.Join("; ", told.Select(one => FormattableString.Invariant($"{one.What} {one.With} {one.At:0.0}"))) + "; " + string.Join(' ', blaze.Burning(0)) + "; "
                + string.Join(' ', Enumerable.Range(0, HouseMap.Built.Length).Where(cube => blaze.Game.Houses[0][cube] != HouseMap.Built[cube].Of));
        }
    }

    /// <summary>
    /// A torch is held to a wall and whoever holds it stays, goes at once, or rests. What burns afterwards is the same. In the middle of the front
    /// wall it goes out again, and at the side there is a place where the stair behind it takes. Even that is so near to nothing that a moment more or another chance would end it.
    /// </summary>
    [Theory]
    [InlineData(3, 2, 19, false, .1f)]
    [InlineData(19, 2, 14, true, .1f)]
    [InlineData(3, 2, 19, false, 1f / 60)]
    [InlineData(19, 2, 14, true, 1f / 60)]
    public void A_torch_does_the_same_whether_you_stay_or_go(int x, int y, int z, bool takes, float step)
    {
        string[] ends = [Play(true, null), Play(false, null), Play(false, 9)];
        writes.WriteLine(string.Join("; ", ends));
        Assert.All(ends, end => Assert.Equal(takes ? HouseMap.Stair : "", end));

        string Play(bool stays, double? rests)
        {
            using Blaze blaze = new(helpers: []);
            blaze.Play(1, There);
            int part = HousesGame.PartOf(blaze.Part(0, HouseMap.Front));
            blaze.Do(() => blaze.Fire.Holds(blaze.Game.Houses[0], part, NearFire.Middle(0, HouseMap.Index(x, y, z))));
            blaze.Play(.5, There, step: step);
            if (rests is double seconds) blaze.Do(() => blaze.Game.Pass(seconds));
            else blaze.Play(9, stays ? There : Away, step: step);
            return string.Join(' ', blaze.Game.SiteOf(0).Parts.Where(blaze.Burns).Select(one => one.Name));
        }
    }

    /// <summary>A torch that doesn't take is held to the front when a bomb goes off at the back, and right then the player rests, before the fire has done anything with it.</summary>
    [Theory]
    [InlineData(.1f)]
    [InlineData(1f / 60)]
    public void What_a_bomb_has_just_lit_burns_on_beside_a_torch_that_goes_out(float step)
    {
        using Blaze blaze = new(helpers: []);
        blaze.Play(1, There, step: step);
        SitePart front = blaze.Part(0, HouseMap.Front), back = blaze.Part(0, HouseMap.Back);
        blaze.Do(() => blaze.Game.Bomb(back));
        blaze.Play(2, There, step: step);
        blaze.Do(() => blaze.Fire.Holds(blaze.Game.Houses[0], HousesGame.PartOf(front), NearFire.Middle(0, HouseMap.Index(3, 2, 19))));
        for (int i = 0; i < 2 / step && !blaze.Burns(back); i++) blaze.Play(step, There, step: step);
        Assert.True(blaze.Burns(back) && blaze.Burns(front));
        blaze.Do(() => blaze.Game.Pass(1));
        Assert.True(blaze.Burns(back));
        Assert.False(blaze.Burns(front));
    }

    /// <summary>Water comes in through a window. It doesn't go through a wall, nor higher than somebody can throw it.</summary>
    [Fact]
    public void Water_gets_to_what_a_window_shows_and_to_a_roof_only_if_it_is_thrown_high_enough()
    {
        using Blaze blaze = new();
        blaze.Play(1, There);
        foreach (string part in (string[])[HouseMap.UpperFront, HouseMap.RoofFront]) blaze.Do(() => blaze.Fire.Lights(blaze.Game.Houses[0], HousesGame.PartOf(blaze.Part(0, part)), .3));
        blaze.Play(3, There);
        Assert.True(blaze.Burns(blaze.Part(0, HouseMap.UpperFront)) && blaze.Burns(blaze.Part(0, HouseMap.RoofFront)));
        Vector3 before = HouseMap.Middle(0, 15, 5, HouseMap.Deep + 11), behind = HouseMap.Middle(0, HouseMap.Wide / 2, 5, -12);
        Assert.True(Hits(HouseMap.UpperFront, before, 4.7f) > 0);
        // The floor up there is lower than that, but so is the sill of every window.
        Assert.Equal(0, Hits(HouseMap.UpperFront, behind, 3.4f));
        Assert.Equal(0, Hits(HouseMap.UpperFront, before, 2));
        Assert.Equal(0, Hits(HouseMap.RoofFront, before, 4.7f));
        Assert.True(Hits(HouseMap.RoofFront, before, 9) > 0);

        int Hits(string part, Vector3 from, float high)
        {
            int hits = 0;
            blaze.Do(() => hits = blaze.Fire.Hits(blaze.Game.Houses[0], HousesGame.PartOf(blaze.Part(0, part)), from, high, NearFire.Splash));
            return hits;
        }
    }

    /// <summary>A torch is held to the ridge from outside. In the rain the thatch goes out again, and in the dry the roof burns off. A fire on the ground floor doesn't mind the rain.</summary>
    [Fact]
    public void Rain_puts_out_the_thatch_and_not_what_burns_indoors()
    {
        (int thatch, double roof) = Burn(HouseMap.RoofBack, rains: false);
        Assert.True(thatch > 50 && roof > .02, $"dry: {thatch} burn, {roof:0.00} is missing");
        (thatch, roof) = Burn(HouseMap.RoofBack, rains: true);
        Assert.Equal((0, 0), (thatch, roof));
        (int timber, _) = Burn(HouseMap.Back, rains: true);
        Assert.True(timber > 10, $"{timber} burn indoors");

        (int Burning, double Missing) Burn(string part, bool rains)
        {
            using Blaze blaze = new();
            blaze.Do(() => blaze.Game.Rains = rains);
            blaze.Play(20, There);
            blaze.Torch(0, part, across: HouseMap.Wide / 2 - 1);
            blaze.Play(75, There);
            int which = Array.FindIndex(HouseMap.Parts, one => one.Name == part);
            (int, double) burnt = (blaze.Burning(0)[which], blaze.Game.Houses[0].Missing(which));
            writes.WriteLine($"{part}, {(rains ? "rain" : "dry")}: {burnt}");
            return burnt;
        }
    }

    /// <summary>Where the Engine has no fire, as in some browsers, the scene begins, says so, and burns by the list with the player beside it.</summary>
    [Fact]
    public void Without_the_Engines_fire_the_list_burns_the_house_and_the_scene_says_so()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using HousesScene scene = new(new Making(engine, new()), withoutFire: true);
            Assert.Contains("There is no fire here", scene.Notice((_, _) => ""), StringComparison.Ordinal);
            SitePart front = scene.Game.SiteOf(0).Part(HouseMap.Front);
            scene.Game.Neighbours.Help = false;
            scene.Game.Light(front);
            for (int i = 0; i < 6000 && front.Left != Left.Gone; i++)
            {
                scene.Step(.1f, There);
                scene.Publish();
            }
            Assert.Equal(Left.Gone, front.Left);
        });
    }

    /// <summary>What was put out while nobody was there stays out when you come back, and also when you go again at once. A save keeps it too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Water_that_was_thrown_while_you_were_away_still_counts_when_you_come_and_go(bool saves)
    {
        using Blaze blaze = new(3, helpers: [Helper.Firemen with { From = null, Sees = 0, High = 4 }]);
        blaze.Do(() => blaze.Game.Neighbours.Help = false);
        blaze.Torch(0, HouseMap.UpperFront);
        blaze.Play(75, There);
        SitePart room = blaze.Part(0, HouseMap.UpperFront);
        int which = Array.IndexOf([.. HouseMap.Parts.Select(one => one.Name)], HouseMap.UpperFront), built = blaze.Game.Houses[0].Built(which), before = blaze.Burning(0)[which];
        blaze.Play(1, Away);
        blaze.Do(() => blaze.Game.Neighbours.Help = true);
        for (int i = 0; i < 100 && blaze.Game.Alight(room) * built > before / 3; i++) blaze.Play(1, Away);
        blaze.Do(() => blaze.Game.Neighbours.Help = false);
        double less = blaze.Game.Alight(room);
        Assert.InRange(less * built, 1, before / 3);

        blaze.Play(.6, There);
        Assert.InRange(blaze.Burning(0)[which], 1, less * built * 1.3 + 5);
        if (saves)
        {
            blaze.SaveAndLoad(There);
            room = blaze.Part(0, HouseMap.UpperFront);
            blaze.Play(.6, There);
            Assert.InRange(blaze.Burning(0)[which], 1, less * built * 1.5 + 5);
        }
        blaze.Play(1, Away);
        Assert.InRange(blaze.Game.Alight(room) * built, 1, less * built * 1.5 + 5);
    }
}

/// <summary>The houses, the fire and the time, step by step.</summary>
internal sealed class Blaze : IDisposable
{
    internal static readonly Vector3 There = new(0, 0, 11);
    private const double Step = .1;
    private readonly EngineTestHost host = EngineTestHost.Create(new());
    private readonly SpatialSession drawn;
    private readonly FarFire? far;
    private readonly ulong seed;
    private readonly IReadOnlyList<Helper>? helpers;
    private readonly FirePace? pace;

    internal Blaze(ulong seed = 1, FarFire? far = null, IReadOnlyList<Helper>? helpers = null, FirePace? pace = null)
    {
        (this.seed, this.far, this.helpers, this.pace) = (seed, far, helpers, pace);
        drawn = host.Call(engine => engine.Spatial.CreateSession(new SpatialSessionConfig(HouseMap.Cube, 16, VoxelSurfaceMode.GreedyCubes)));
        (Fire, Game) = Begin(null);
    }

    internal NearFire Fire { get; private set; }
    internal HousesGame Game { get; private set; }

    /// <summary>What the machine has needed so far.</summary>
    internal Stopwatch Spent { get; } = Stopwatch.StartNew();

    internal SitePart Part(int house, string part) => Game.SiteOf(house).Part(part);
    internal bool Burns(SitePart part) => host.Call(_ => Game.Burns(part));
    internal void Do(Action does) => host.Call(_ => does());

    internal int[] Burning(int house)
    {
        int[] cubes = new int[HouseMap.Parts.Length];
        foreach (int cube in Fire.Burning(Game.Houses[house])) cubes[HouseMap.Built[cube].Part]++;
        return cubes;
    }

    /// <summary>A torch is held to a part from outside, at the height of a chest.</summary>
    /// <param name="across">How far from the left the roof is lit. Left out, anywhere.</param>
    internal void Torch(int house, string part, int? across = null)
    {
        Play(Step, new(0, 0, 11));
        if (part is HouseMap.RoofFront or HouseMap.RoofBack)
        {
            TorchToThatch(house, part, across);
            return;
        }
        Vector3 from = HouseMap.Middle(house, HouseMap.Wide / 2 + 3, 0, part.EndsWith("back", StringComparison.Ordinal) ? -4 : HouseMap.Deep + 3) with { Y = part.StartsWith("upper", StringComparison.Ordinal) ? 4.6f : 1.6f };
        int which = Array.FindIndex(HouseMap.Parts, one => one.Name == part);
        int cube = Enumerable.Range(0, HouseMap.Built.Length).Where(cube => HouseMap.Built[cube] is var (of, its) && of != Of.Nothing && its == which).MinBy(cube => Vector3.Distance(NearFire.Middle(house, cube), from));
        host.Call(_ => Fire.Holds(Game.Houses[house], which, NearFire.Middle(house, cube)));
    }

    /// <summary>A torch is held to the roof from outside, somewhere between the eaves and the ridge.</summary>
    private void TorchToThatch(int house, string part, int? across)
    {
        int which = Array.FindIndex(HouseMap.Parts, one => one.Name == part), x = across ?? (int)(Dice.Of(seed, 5) * HouseMap.Wide), z = part == HouseMap.RoofBack ? 5 : HouseMap.Deep - 6;
        int top = Enumerable.Range(0, HouseMap.High).Last(y => HouseMap.Built[HouseMap.Index(x, y, z)].Of == Of.Thatch);
        host.Call(_ => Fire.Holds(Game.Houses[house], which, HouseMap.Middle(house, x, top, z) + new Vector3(0, HouseMap.Cube / 2, 0)));
    }

    /// <param name="atOnce">How many steps come without a pause.</param>
    /// <param name="step">How long each of them is. The scene's are a sixtieth of a second.</param>
    internal void Play(double seconds, Vector3 feet, int atOnce = 1, double step = Step)
    {
        for (int left = (int)Math.Round(seconds / step); left > 0; left -= atOnce)
        {
            host.Call(_ =>
            {
                for (int i = 0; i < Math.Min(atOnce, left); i++)
                {
                    Fire.Tells(step);
                    Game.Step(step, feet);
                    Fire.Follows();
                    Fire.Goes(step);
                }
            });
        }
    }

    internal void SaveAndLoad(Vector3 feet)
    {
        string text = host.Call(_ => JsonSerializer.Serialize(Game.Save(feet, 0), AsJson.Whole));
        host.Call(_ => Fire.Dispose());
        (Fire, Game) = Begin(JsonSerializer.Deserialize<HousesSave>(text, AsJson.Whole));
    }

    private (NearFire, HousesGame) Begin(HousesSave? saved) => host.Call(engine =>
    {
        NearFire fire = new(engine, drawn, seed, pace);
        HousesGame game = new(fire, far, seed, saved, helpers, pace);
        game.Shows = (house, cube, now) => fire.Changes(house.Number, cube, now);
        fire.Became = (house, cube, now) => game.Became(game.Houses[house], cube, now);
        return (fire, game);
    });

    public void Dispose()
    {
        host.Call(_ =>
        {
            Fire.Dispose();
            drawn.Dispose();
        });
        host.Dispose();
    }
}
