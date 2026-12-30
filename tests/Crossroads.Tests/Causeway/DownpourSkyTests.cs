using System.Reflection;
using Crossroads.Causeway;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Causeway;

/// <summary>
/// The downpour in a window, with its keys: the picture is told of the rain that the rules have, whatever was pressed, and the page says when it comes and
/// that it has gone. What the Engine draws of that no test sees.
/// </summary>
public sealed class DownpourSkyTests
{
    private static double At(int hour, int minute, double second = 0) => CausewayMap.At(hour, minute, second);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Whatever_was_pressed_the_rain_is_back_after_a_new_start(int seed) => InTheWindow("downpour", (product, window, told) =>
    {
        // What has no key is done as the menu does it.
        string[] words = ["hurry", "push"];
        KeyboardControl[] keys = [KeyboardControl.KeyF, KeyboardControl.KeyF, KeyboardControl.KeyF, KeyboardControl.KeyR, KeyboardControl.KeyP, KeyboardControl.KeyT, KeyboardControl.KeyB, KeyboardControl.Tab];
        Random random = new(seed);
        List<string> did = [];
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 12; i++)
            {
                int which = random.Next(words.Length + keys.Length + 3) - words.Length;
                did.Add(which < 0 ? words[^-which] : which < keys.Length ? $"{keys[which]}" : which == keys.Length ? "another scene and back" : which == keys.Length + 1 ? "a save and back to it" : "saved, begun again and loaded");
                if (which < 0) product.Console.Do(words[^-which]);
                else if (which < keys.Length) window.Tap(keys[which]);
                else if (which == keys.Length)
                {
                    window.Start("wagon");
                    window.Update(3);
                    window.Start("downpour");
                }
                else if (which == keys.Length + 1) product.Stage.Ask(new("reload"));
                else
                {
                    product.Stage.Ask(new("save"));
                    window.Tap(KeyboardControl.KeyR);
                    Arrive(product, window);
                    product.Stage.Ask(new("load", Crossroads.Saving.Saves.ByHand));
                }
                Arrive(product, window);
                window.Update(random.Next(40));
                Agree(product, told, did);
            }
            // The ways to begin again, and none of them depends on what was before it.
            did.Add($"begins again, way {round % 3}");
            if (round % 3 == 0) window.Tap(KeyboardControl.KeyR);
            else window.Start(round % 3 == 1 ? "downpour" : "downpour-near");
            Arrive(product, window);
            Assert.Equal(round % 3 == 2 || round % 3 == 0 && product.Stage.Name == "downpour-near" ? At(9, 34) : At(9, 14), RainOf(product).Clock.Now, .1);
            Agree(product, told, did);
            while (RainOf(product).Clock.Now < At(9, 37))
            {
                window.Tap(KeyboardControl.KeyF);
                window.Update(3);
                Agree(product, told, did);
            }
            Assert.True(told.Drops > 10_000, Say(product, told, did));
        }
    });

    [Fact]
    public void The_page_says_when_the_rain_comes_and_that_it_has_gone() => InTheWindow("downpour", (product, window, _) =>
    {
        WagonGame game = RainOf(product);
        Dictionary<string, (double First, double Last)> said = [];
        while (game.Clock.Now < At(10, 5))
        {
            (string due, string says) = DownpourWords.Due(game.Rain!, game.Clock.Now);
            Assert.Contains(says, product.Stage.Scene.Notice((_, text) => text));
            said[due] = (said.TryGetValue(due, out var was) ? was.First : game.Clock.Now, game.Clock.Now);
            // What it says is what falls, but for the first and the last drops.
            Assert.True(due == "here" ? game.Rain!.Here.Air.Rain > 0 : game.Rain!.Here.Air.Rain < Downpour.Over, $"{CausewayWords.Hour(game.Clock.Now)} {says} {game.Rain.Here.Air.Rain}");
            game.Rest(10);
        }
        Assert.Equal(["coming", "here", "over"], said.Keys);
        Assert.Equal((At(9, 35), At(9, 54)), (Math.Floor(said["here"].First / 60) * 60, Math.Floor(said["here"].Last / 60) * 60));
        Assert.Contains("begin again", DownpourWords.Due(game.Rain!, game.Clock.Now).Says);
    });

    [Fact]
    public void Pushed_away_it_says_that_no_rain_comes_and_a_new_start_has_it_come_again() => InTheWindow("downpour", (product, window, _) =>
    {
        Assert.StartsWith("The rain gets here at 09:35, in 21 minutes.", Due());
        Assert.True(product.Console.Do("push").Done);
        window.Update(2);
        Assert.Equal("No rain comes here while somebody pushes the storm away.", Due());
        // Let go soon it still comes, and let go late it doesn't.
        Assert.True(product.Console.Do("push").Done);
        window.Update(2);
        Assert.StartsWith("The rain gets here at 09:3", Due());
        Assert.True(product.Console.Do("push").Done);
        RainOf(product).Rest(900);
        Assert.Equal("No rain comes here while somebody pushes the storm away.", Due());
        Assert.True(product.Console.Do("push").Done);
        window.Update(2);
        Assert.Equal("The storm passes by. No rain comes here unless you begin again.", Due());
        window.Tap(KeyboardControl.KeyR);
        Arrive(product, window);
        Assert.StartsWith("The rain gets here at 09:35", Due());
        Assert.DoesNotContain("The clock stands", product.Stage.Notice);
        // Whoever has the world wait has it wait in a new start as well, where no rain ever comes. So that is said.
        window.Tap(KeyboardControl.KeyT);
        window.Tap(KeyboardControl.KeyR);
        Arrive(product, window);
        window.Update(30);
        Assert.Equal(At(9, 14), RainOf(product).Clock.Now, .1);
        Assert.StartsWith("The clock stands, because the world waits for you.", product.Stage.Notice);
        Assert.Contains("T has the world go on.", product.Stage.SceneHelp);

        string Due() => DownpourWords.Due(RainOf(product).Rain!, RainOf(product).Clock.Now).Says;
    });

    [Fact]
    public void Weather_that_a_developer_has_is_drawn_at_once_also_while_the_time_stands() => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        Assert.True(product.Console.Do("pause").Done);
        window.Update(3);
        double stands = RainOf(product).Clock.Now;
        foreach ((string kind, bool rains) in new[] { ("cloudburst", true), ("fine", false), ("rain", true) })
        {
            int before = told.AtOnce;
            Assert.Null(product.Stage.Scene.HaveWeather(kind));
            window.Update(1);
            Assert.Equal((stands, rains, before + 1), (RainOf(product).Clock.Now, told.Drops > 1000, told.AtOnce));
            window.Update(3);
            Assert.Equal(before + 1, told.AtOnce);
        }
    });

    /// <summary>Lightning lights the land at once, and its thunder is heard as much later as it is far off. Lying down one hears none of it.</summary>
    [Fact]
    public void Thunder_comes_after_the_flash_by_how_far_off_it_was() => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        Assert.Equal((0, 0), (told.Sounds, Flash()));
        (bool done, string says) = product.Console.Do("lightning 1700");
        Assert.True(done);
        Assert.Contains("1.7 km to the west. The thunder comes 5 seconds later.", says);
        window.Update(2);
        Assert.InRange(Flash(), .2f, 1);
        window.Update(60);
        Assert.Equal(0, Flash());
        window.Update(4 * 60 - 10);
        Assert.Equal(0, told.Sounds);
        window.Update(20);
        Assert.Equal(1, told.Sounds);
        Assert.True(product.Console.Do("lightning 1700").Done);
        window.Update(60);
        RainOf(product).Rest(600);
        window.Update(5 * 60);
        Assert.Equal(1, told.Sounds);

        float Flash() => ((WagonScene)product.Stage.Scene).Flash;
    });

    /// <summary>Lightning lights the cloud over the place where it strikes, twice at the most, and the other clouds and the air stay as they are.</summary>
    [Fact]
    public void A_flash_lights_its_own_cloud_and_no_other() => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        Assert.Empty(told.InClouds);
        System.Numerics.Vector3 feet = RainOf(product).Roster.StandingOf(RainOf(product).Player).Feet;
        System.Numerics.Vector3 calm = told.Clouds[^1];
        int airs = told.Airs.Count;
        Assert.True(product.Console.Do("lightning 9000").Done);
        List<float> bright = [];
        for (int i = 0; i < 60; i++)
        {
            window.Update(1);
            if (told.InClouds.Count == 0)
            {
                bright.Add(0);
                continue;
            }
            CloudLightRequest one = Assert.Single(told.InClouds.Values);
            Assert.Equal(9000, (one.Center - new System.Numerics.Vector2(feet.X, feet.Z)).Length(), 1f);
            Assert.InRange(one.Reach, 3000, 6000);
            bright.Add(one.Color.Z);
        }
        // As bright as one close by, for the picture shows by itself how far off it is.
        Assert.True(bright.Max() > 4, $"{bright.Max()}");
        Assert.InRange(Enumerable.Range(1, bright.Count - 1).Count(i => bright[i] > bright[i - 1]), 1, 2);
        Assert.Equal(0, bright[^1]);
        Assert.All(told.Clouds, one => Assert.InRange((one - calm).Length(), 0, .05f));
        Assert.All(told.Airs[airs..], one => Assert.InRange(one.Colour.X - told.Airs[airs - 1].Colour.X, -.02f, .02f));
    });

    /// <summary>
    /// In the rain the air takes the light of a strike close by, and afterwards it is as it was. And the sun stays where it is in the sky, though for a moment the
    /// lightning is the brightest light there is.
    /// </summary>
    [Fact]
    public void The_rain_lights_up_with_a_strike_close_by_and_the_sun_stays_where_it_is() => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        RainOf(product).Rest(At(9, 41) - RainOf(product).Clock.Now);
        window.Update(3);
        float dark = told.Airs[^1].Colour.X;
        int before = told.Airs.Count;
        Assert.True(product.Console.Do("lightning 600").Done);
        window.Update(2);
        Assert.True(told.Airs[^1].Colour.X > dark + .2f, $"{dark} {told.Airs[^1].Colour.X}");
        window.Update(60);
        Assert.InRange(told.Airs[^1].Colour.X - dark, -.02f, .02f);
        System.Numerics.Vector3 sun = Assert.Single(told.Airs[before..].Select(one => one.Sun).Distinct());
        Assert.NotEqual(default, sun);
    });

    /// <summary>Nothing of a flash stays behind in the clouds while the world waits, or in the scene after this one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_cloud_stays_lit_when_the_world_waits_or_the_player_goes(bool goes) => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        Assert.True(product.Console.Do("lightning 9000").Done);
        window.Update(2);
        Assert.Single(told.InClouds);
        if (goes) window.Start("wagon");
        else Assert.True(product.Console.Do("pause").Done);
        window.Update(3);
        Assert.Empty(told.InClouds);
    });

    /// <summary>Whoever is told how long the thunder takes also hears it, from as far off as they can ask for.</summary>
    [Fact]
    public void The_farthest_lightning_to_be_had_is_still_heard() => InTheWindow("downpour", (product, window, told) =>
    {
        window.Update(3);
        Assert.False(product.Console.Do($"lightning {DownpourThunder.TrialsTo + 50}").Done);
        (bool done, string says) = product.Console.Do($"lightning {DownpourThunder.TrialsTo}");
        Assert.True(done);
        Assert.Contains("The thunder comes 35 seconds later.", says);
        window.Update(34 * 60);
        // The storm has some of its own.
        int before = told.Loud.Count;
        window.Update(3 * 60);
        Assert.Contains(told.Loud.Skip(before), loud => loud > .15f && Math.Abs(loud - DownpourThunder.Loud(DownpourThunder.TrialsTo)) < .001f);
    });

    [Fact]
    public void Whoever_stands_by_sees_the_old_tree_struck_and_hears_it_at_once() => InTheWindow("downpour-near", (product, window, told) =>
    {
        WagonGame game = RainOf(product);
        game.PassTo(game.Rain!.BeforeTheTree.At!.Value / 3600);
        int sounds = told.Sounds;
        for (int i = 0; !game.Rain.TreeIsSplit; i++)
        {
            Assert.True(i < 12 * 60);
            window.Update(1);
        }
        window.Update(20);
        Assert.True(told.Sounds > sounds);
        Assert.DoesNotContain("splits it", product.Stage.Notice);
        Assert.Contains(product.TextLog.Read(), one => one.Text.Contains("splits it", StringComparison.Ordinal));
    });

    /// <summary>What happened before is as if one had been there from the beginning.</summary>
    [Fact]
    public void Shortly_before_the_rain_the_morning_is_as_it_would_be_by_then()
    {
        string[] mornings = new string[2];
        foreach ((int i, string scene) in new[] { "downpour", "downpour-near" }.Index())
            InTheWindow(scene, (product, _, _) =>
            {
                WagonGame game = RainOf(product);
                if (i == 0) game.PassTo(9 + 34 / 60d);
                Assert.Equal(At(9, 34), game.Clock.Now, .02);
                mornings[i] = string.Join('\n', game.Happenings.Select(one => $"{one.At:0.0} {one.What} {one.By} {one.With} {one.Much}")) + $"\n{game.Fight!.Now.Burned} {game.Fight.Now.Counted} {game.Rain!.Marks.Count}";
            });
        Assert.Equal(mornings[0], mornings[1]);
    }

    private static WagonGame RainOf(CrossroadsProduct product) => ((WagonScene)product.Stage.Scene).Game;

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window, Told> play)
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window, Told told) = host.Call(engine =>
        {
            Told told = Told.Of(engine);
            CrossroadsProduct product = new(told.Engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            window.Send();
            product.Stage.Start(scene);
            window.Send();
            return (product, window, told);
        });
        host.Call(_ =>
        {
            window.GoOn();
            using (product) play(product, window, told);
        });
    }

    private static void Arrive(CrossroadsProduct product, Window window)
    {
        for (int i = 0; product.Stage.Loading!.IsOpen; i++)
        {
            Assert.True(i < 200, "It never arrived.");
            window.Send();
        }
    }

    /// <summary>The picture follows within half a second, so at the edge of the rain the two needn't be the same.</summary>
    private static void Agree(CrossroadsProduct product, Told told, List<string> did)
    {
        WagonGame game = RainOf(product);
        float falls = game.Rain!.Here.Air.Rain;
        if (falls >= 11) Assert.True(told.Drops > 10_000, Say(product, told, did));
        if (falls == 0) Assert.True(told.Drops < 1_500, Say(product, told, did));
        Assert.True(game.Clock.Now - told.Hour * 3600 is > -.01 and < 61, Say(product, told, did));
    }

    private static string Say(CrossroadsProduct product, Told told, List<string> did) =>
        $"{told.Drops} drops, told {told.Hour:0.000} h. {product.Stage.Notice} {product.Stage.TimeInWords} After {string.Join(", ", did.TakeLast(20))}.";

    /// <summary>The real Engine, with a note kept of what the picture was last told of the rain and of the hour.</summary>
    public class Told : DispatchProxy
    {
        private object real = null!;
        private Told notes = null!;
        private ICameraViewService? view;
        private IWeatherService? weather;
        private IAudioService? audio;

        internal IEngineContext Engine { get; private set; } = null!;
        internal uint Drops { get; private set; }
        internal double Hour { get; private set; }

        /// <summary>How often the clouds were to be drawn at once.</summary>
        internal int AtOnce { get; private set; }

        /// <summary>How many sounds there have been, and how loud each was.</summary>
        internal int Sounds => Loud.Count;
        internal List<float> Loud { get; } = [];

        /// <summary>Which places in the clouds are lit from within now, by their numbers, and every colour that all the clouds have had.</summary>
        internal Dictionary<uint, CloudLightRequest> InClouds { get; } = [];
        internal List<System.Numerics.Vector3> Clouds { get; } = [];

        /// <summary>Every colour that the air has had, and where the sky's sun was with it.</summary>
        internal List<(System.Numerics.Vector3 Colour, System.Numerics.Vector3 Sun)> Airs { get; } = [];

        internal static Told Of(IEngineContext engine)
        {
            Told told = For<IEngineContext>(engine, null, out IEngineContext context);
            told.Engine = context;
            For(engine.CameraView, told, out ICameraViewService view);
            For(engine.Weather, told, out IWeatherService weather);
            For(engine.Audio, told, out IAudioService audio);
            (told.view, told.weather, told.audio) = (view, weather, audio);
            return told;
        }

        private static Told For<T>(T real, Told? notes, out T service) where T : class
        {
            service = Create<T, Told>();
            Told its = (Told)(object)service;
            (its.real, its.notes) = (real, notes ?? its);
            return its;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            if (view is not null && method!.ReturnType == typeof(ICameraViewService)) return view;
            if (weather is not null && method!.ReturnType == typeof(IWeatherService)) return weather;
            if (audio is not null && method!.ReturnType == typeof(IAudioService)) return audio;
            if (method!.Name == nameof(IWeatherService.DrawAtOnce)) notes.AtOnce++;
            if (arguments is [AudioEmitRequest sound]) notes.Loud.Add(sound.Descriptor.Volume);
            if (arguments is [CloudLightRequest inCloud]) notes.InClouds[inCloud.Id] = inCloud;
            if (arguments is [CloudLightRemoval gone]) notes.InClouds.Remove(gone.Id);
            if (arguments is [CloudsRequest clouds]) notes.Clouds.Add(clouds.Color);
            if (arguments is [AtmosphereRequest air] && air != default) notes.Airs.Add((new(air.HazeColor.R, air.HazeColor.G, air.HazeColor.B), air.SkySunDirection));
            if (arguments is [PrecipitationRequest rain]) notes.Drops = rain.Drops;
            if (arguments is [WeatherClock clock]) notes.Hour = clock.Hours;
            return method.Invoke(real, arguments);
        }
    }
}
