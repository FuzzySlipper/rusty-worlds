using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Street;

/// <summary>What docs/noticing.md wants to see of getting past, in the street at night.</summary>
public sealed class NightTests
{
    private const float Step = 1f / 30;
    private static readonly BodySize Upright = new(.3f, 1.8f), Low = new(.3f, 1.1f);

    /// <summary>A way to the shop and back that keeps to the far side of the street, and the straight one.</summary>
    private static readonly Vector3[] Round = [StreetMap.AtHome, new(5, 0, 7.2f), new(5, 0, -4.9f), new(-2.4f, 0, -5), StreetMap.AtCounter], Straight = [StreetMap.AtHome, new(2, 0, 3), StreetMap.AtCounter];

    /// <summary>Somebody who wants a loaf, and goes about it in one way.</summary>
    /// <param name="Way">Where they go.</param>
    /// <param name="Crouched">Whether they go crouched as long as nobody has seen them.</param>
    private sealed record Thief(Vector3[] Way, bool Crouched)
    {
        /// <summary>Whether they stand still while somebody is uneasy about them, and run home once somebody comes after them.</summary>
        public bool Heeds { get; init; }

        /// <summary>Whether they shut the shutter again.</summary>
        public bool Tidy { get; init; }
    }

    private enum Came { Unnoticed, Uneasy, Seen, Caught }

    private static (Came Came, double Took, bool Loaf) Try(StreetScene scene, Thief thief, float begins, bool rain = false)
    {
        Crossroads.Street.Street street = scene.Street;
        Night night = street.Night!;
        night.Rain = rain;
        Vector3 at = StreetMap.AtHome;
        bool home = false, loaf = false, chased = false;
        int next = 0;
        Came came = Came.Unnoticed;
        double took = 0;
        scene.MovesPlayer(_ => { }, (to, _) => (at, home) = (to, true));
        night.Changed += change =>
        {
            if (change.Of != Night.Player || change.Watcher != Night.Guard) return;
            if (change.Is > Awareness.Unaware && came == Came.Unnoticed) came = Came.Uneasy;
            if (change.Is == Awareness.Knows && came < Came.Seen) came = Came.Seen;
        };
        for (double time = 0; time < 150 && !home; time += Step)
        {
            bool uneasy = night.Upset(Night.Guard) is { Of: Night.Player };
            chased |= night.HasSeen(Night.Guard, Night.Player);
            bool low = thief.Crouched && !(thief.Heeds && chased);
            scene.Reshape(low ? Low : Upright);
            if (time >= begins && !(thief.Heeds && uneasy && !chased))
            {
                took += Step;
                if (thief.Heeds && chased && !loaf && next < thief.Way.Length) (loaf, next) = (false, Math.Max(next - 1, 0));
                bool back = loaf || thief.Heeds && chased;
                Vector3 to = thief.Way[Math.Clamp(next, 0, thief.Way.Length - 1)], left = (to - at) with { Y = 0 };
                float far = (low ? 1.5f : 3.2f) * Step;
                if (left.Length() > far) at += Vector3.Normalize(left) * far;
                else
                {
                    at = to;
                    if (!back && next == thief.Way.Length - 1)
                    {
                        if (street.Opening("shutter").Shut) _ = street.Uses.Begin(street.Player, "shutter", "open");
                        else if (street.Uses.Begin(street.Player, "shelf", "take", Loaf(street)) is null)
                        {
                            (loaf, next) = (true, next - 1);
                            if (thief.Tidy) _ = street.Uses.Begin(street.Player, "shutter", "shut");
                        }
                    }
                    else if (back) (next, home) = (next - 1, next == 0);
                    else next++;
                }
            }
            scene.Step(Step, at);
        }
        return (night.Caught > 0 ? Came.Caught : came, took, loaf);
    }

    /// <summary>
    /// How it goes for somebody who runs and for somebody who creeps along behind the wall, setting out at every third second of the
    /// watchman's round. With <c>NIGHT_FIGURES</c> naming a file all of it is written there, and in the check only a few are tried.
    /// </summary>
    [Fact]
    public void Creeping_along_behind_the_wall_goes_well_far_more_often_than_running_there()
    {
        string? file = Environment.GetEnvironmentVariable("NIGHT_FIGURES");
        StringBuilder all = new();
        int runs = 0, creeps = 0;
        foreach ((string name, Thief thief) in ((string, Thief)[])[("runs straight there", new(Straight, false)), ("creeps straight there", new(Straight, true)), ("creeps round behind the wall", new(Round, true)), ("creeps round, and runs once seen", new(Round, true) { Heeds = true })])
            foreach (bool rain in (bool[])[false, true])
            {
                if (file is null && (rain || name is not ("runs straight there" or "creeps round behind the wall"))) continue;
                List<string> came = [];
                int unnoticed = 0;
                for (int begins = 0; begins < 42; begins += file is null ? 7 : 3)
                    OnANight(scene =>
                    {
                        (Came how, _, bool loaf) = Try(scene, thief, begins, rain);
                        came.Add(loaf ? $"{how}" : $"{how} without");
                        if (loaf && how == Came.Unnoticed) unnoticed++;
                    });
                if (!rain && name == "runs straight there") runs = unnoticed;
                if (!rain && name == "creeps round behind the wall") creeps = unnoticed;
                all.AppendLine($"{name,-34}{(rain ? "rain" : "dry"),-6}{unnoticed,2} of {came.Count} unnoticed: {string.Join(", ", came)}");
            }
        if (file is not null) File.WriteAllText(file, all.ToString());
        Assert.True(runs == 0 && creeps >= 3, all.ToString());
    }

    /// <summary>It is fair: his head turns and he asks who is there, and only a while later does he know.</summary>
    [Fact]
    public void The_watchman_turns_his_head_and_asks_before_he_knows() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        double? uneasy = null, knows = null, asks = null;
        night.Changed += change =>
        {
            if (change is not { Watcher: Night.Guard, Of: Night.Player }) return;
            if (change.Is == Awareness.Uneasy) uneasy ??= change.At;
            if (change.Is == Awareness.Knows) knows ??= change.At;
        };
        // He comes along between the well and the cart, and they stand in his way.
        Vector3 at = new(3, 0, 4.5f);
        for (int i = 0; i < 1500 && knows is null; i++)
        {
            scene.Step(Step, at);
            if (uneasy is null || asks is not null) continue;
            if (street.LastSaid != "The watchman: \"Who's there?\"") continue;
            asks = night.Now;
            Standing he = street.Roster.StandingOf(street.Of(Night.Guard));
            Assert.InRange(Vector3.Dot(Facing.Forward(night.HeadOf(Night.Guard, he)), Vector3.Normalize((at - he.Feet) with { Y = 0 })), .98f, 1.01f);
        }
        Assert.True(uneasy is not null && asks is not null && knows is not null, $"{uneasy} {asks} {knows}");
        Assert.InRange(asks.Value - uneasy.Value, 0, .2);
        Assert.InRange(knows.Value - uneasy.Value, 1.19, 6);
        Assert.Contains("The watchman has seen you: ", night.LastWhy);
    });

    /// <summary>He takes back what they took, there is no gap any more, and they are at home again.</summary>
    [Fact]
    public void Whoever_is_caught_loses_the_loaf_and_is_brought_home() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        Vector3 at = StreetMap.AtCounter;
        bool home = false;
        scene.MovesPlayer(_ => { }, (to, _) => (at, home) = (to, true));
        scene.Step(Step, at);
        Assert.Null(street.Uses.Begin(street.Player, "shutter", "open"));
        Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", Loaf(street)));
        Assert.Equal(("1 bread", 4ul, 1), (street.Carries(street.Player), Loaves(street), night.Traces.Read().Each.Count));
        for (int i = 0; i < 1500 && !home; i++) scene.Step(Step, at);
        Assert.Equal((StreetMap.AtHome, 1, "nothing", 5ul, 0), (at, night.Caught, street.Carries(street.Player), Loaves(street), night.Traces.Read().Each.Count));
        Assert.Contains("takes 1 bread from you", street.LastSaid);
        // For a moment nobody comes after them again.
        for (int i = 0; i < 90; i++) scene.Step(Step, at);
        Assert.Equal(1, night.Caught);
    });

    /// <summary>The influence that is the scene's own: in the rain the dog hears nobody walk whom it would hear in a dry night.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rain_drowns_steps(bool rain) => OnANight(scene =>
    {
        Night night = scene.Street.Night!;
        night.Rain = rain;
        bool heard = false;
        night.Changed += change => heard |= change is { Watcher: Night.Dog, Of: Night.Player, Is: not Awareness.Unaware } && night.Notices.Of(Night.Dog, Night.Player)?.Why?.How == How.Heard;
        // Up and down across the street from it, nine metres off.
        for (int i = 0; i < 240; i++) scene.Step(Step, new Vector3(4, 0, 8) + Vector3.UnitZ * (1.2f * MathF.Sin(i * .1f)));
        Assert.Equal(!rain, heard);
    });

    /// <summary>In the morning the keeper comes down, misses it, and puts it together with what she heard. Nobody else knows of it.</summary>
    [Fact]
    public void In_the_morning_the_keeper_finds_the_gap_and_says_what_she_heard() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        Assert.Equal((Came.Unnoticed, true), Try(scene, new(Round, true) { Tidy = true }, 7) is var (came, _, loaf) ? (came, loaf) : default);
        Assert.DoesNotContain(night.Knows.Of(Night.Keeper, night.Now), one => one.Account.Matter == Night.Bread);
        Assert.Null(night.Sleep());
        List<Happening> said = [];
        long before = street.Happened;
        for (int i = 0; i < 1800; i++) scene.Step(Step, StreetMap.AtHome);
        street.HappenedSince(before, said);
        Assert.Contains(said, one => one.Why?.Contains("There is a loaf missing!") == true);
        Assert.Contains(said, one => one.Why?.Contains("And I heard something in the night, at about 23:") == true);
        Learned missing = Assert.Single(night.Knows.Of(Night.Keeper, night.Now), one => one.Account.Matter == Night.Bread);
        Assert.Equal((How.Saw, null), (missing.How, missing.Account.By));
        Assert.DoesNotContain(night.Knows.Of(Night.Guard, night.Now), one => one.Account.Matter == Night.Bread);
        // What was done and who found it is one and the same happening.
        Assert.Contains("The keeper: 8:", night.Followed());
        // Who only slept heard nothing of what the others did meanwhile.
        List<Happening> told = [];
        scene.HappenedSince(before, told);
        Assert.All(told, one => Assert.InRange(one.At, 0, double.MaxValue));
        Assert.True(told.Count < said.Count);
    });

    /// <summary>Whoever takes an apple leaves all the bread, and nobody misses any.</summary>
    [Fact]
    public void Only_a_loaf_leaves_a_gap_and_none_once_it_is_back() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        scene.Step(Step, StreetMap.AtCounter);
        Assert.Null(street.Uses.Begin(street.Player, "shutter", "open"));
        Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", new(street.Shelf.Lots.First(lot => lot.Item.Value.EndsWith("apple")), 1)));
        Assert.Equal(("1 apple", 5ul, 0), (street.Carries(street.Player), Loaves(street), night.Traces.Read().Each.Count));
        Assert.All(Night.People.Append(Night.Player), who => Assert.DoesNotContain(night.Knows.Of(who, night.Now), one => one.Account.Matter == Night.Bread));
        Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", Loaf(street)));
        Assert.Single(night.Traces.Read().Each);
        Assert.NotNull(street.GivesBack());
        Assert.True(street.ShelfIsFull);
    });

    /// <summary>The dog sees who takes it, and can't tell who that is. What is told of it says so.</summary>
    [Fact]
    public void Who_cannot_tell_who_it_was_knows_only_that_somebody_took_it() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        scene.Step(Step, StreetMap.AtCounter);
        Assert.Null(street.Uses.Begin(street.Player, "shutter", "open"));
        for (int i = 0; i < 900 && !night.HasSeen(Night.Dog, Night.Player); i++) scene.Step(Step, StreetMap.AtCounter + new Vector3(.4f * MathF.Sin(i * .2f), 0, 0));
        Assert.True(night.HasSeen(Night.Dog, Night.Player));
        Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", Loaf(street)));
        Learned saw = Assert.Single(night.Knows.Of(Night.Dog, night.Now), one => one.Account.Matter == Night.Bread);
        Assert.Equal((How.Saw, null, "somebody took a loaf from the shelf"), (saw.How, saw.Account.By, saw.Account.What));
        Assert.DoesNotContain(night.TellKnown(Night.Dog).Split('\n'), line => line.Contains("you took", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("ou took a loaf from the shelf", night.TellKnown(Night.Player));
    });

    /// <summary>Her place at night is beside the bed, so the picture has to lay her down, and only while she sleeps.</summary>
    [Fact]
    public void The_keeper_lies_in_her_bed_until_something_wakes_her_and_again_when_it_is_quiet() => OnANight(scene =>
    {
        Night night = scene.Street.Night!;
        bool InBed() => night.IsInBed(Night.Keeper, scene.Street.Roster.StandingOf(scene.Street.Of(Night.Keeper)));
        void Pass(float seconds)
        {
            for (float gone = 0; gone < seconds; gone += Step) scene.Step(Step, scene.PlayerFeet);
        }
        Pass(1);
        Assert.True(InBed());
        Assert.False(night.IsInBed(Night.Guard, scene.Street.Roster.StandingOf(scene.Street.Of(Night.Keeper))));
        night.GetsUp(night.Now + 10);
        Assert.False(InBed());
        Pass(8);
        Assert.True(Vector3.Distance(scene.Street.Roster.StandingOf(scene.Street.Of(Night.Keeper)).Feet, StreetMap.AtWindow) < .5f);
        Pass(12);
        Assert.False(night.KeeperIsUp);
        Assert.True(InBed());
    });

    /// <summary>The keeper sees somebody go from one place to another, and whoever hears her cry knows the place where they are, and not where they were.</summary>
    [Fact]
    public void A_cry_tells_where_somebody_is_now() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        Vector3 first = new(-2.4f, 0, -2.4f), then = new(-2.6f, 0, .2f);
        // The watchman is at the far end of his round, or he would have them first.
        for (int i = 0; i < 2000 && night.Watch.Next != 4; i++) scene.Step(Step, StreetMap.AtHome);
        night.GetsUp(night.Now + 60);
        List<Learned> told = [];
        night.Changed += change => { if (change is { Watcher: Night.Guard, Learned: { From: Night.Keeper } its }) told.Add(its); };
        for (int i = 0; i < 1200 && !night.HasSeen(Night.Keeper, Night.Player); i++) scene.Step(Step, first + new Vector3(0, 0, .3f * MathF.Sin(i * .2f)));
        Assert.True(night.HasSeen(Night.Keeper, Night.Player), $"{night.Caught} {night.Watch} {night.WhyNot(Night.Keeper)}");
        double moved = night.Now;
        // What she cried before they moved reaches him a moment later, and eight seconds after that she cries again.
        for (int i = 0; i < 600 && !told.Exists(one => one.Account.At > moved + 1) && night.Caught == 0; i++) scene.Step(Step, then);
        Assert.True(told.Count > 1, $"{night.Caught} {night.Watch} {night.TellKnown(Night.Guard)}");
        Assert.Equal((first.X, then), (told[0].Account.Where!.Value.Feet.X, told[^1].Account.Where!.Value.Feet));
    });

    /// <summary>He runs to where he saw them last, and there he has nobody by the arm: they have slipped through a door. Then he looks about.</summary>
    [Fact]
    public void Whoever_slips_away_unseen_is_looked_for_where_they_were_and_not_caught_there() => OnANight(scene =>
    {
        (Crossroads.Street.Street street, Night night) = (scene.Street, scene.Street.Night!);
        Vector3 first = new(2.8f, 0, 4.5f), indoors = new(8, 0, -2);
        for (int i = 0; i < 3000 && !night.HasSeen(Night.Guard, Night.Player); i++) scene.Step(Step, first);
        Assert.True(night.HasSeen(Night.Guard, Night.Player));
        bool came = false, searched = false;
        for (int i = 0; i < 600 && !searched; i++)
        {
            scene.Step(Step, indoors);
            if (night.Notices.Of(Night.Guard, Night.Player) is Aware aware) Assert.Equal(first, aware.Where);
            Assert.Equal(first, night.Knows.GoesBy(Night.Guard, Night.Prowler, night.Now).Goes!.Account.Where!.Value.Feet);
            came |= Vector3.Distance(street.Roster.StandingOf(street.Of(Night.Guard)).Feet, first) < 1.4f;
            searched = night.Watch.Does == Watch.Doing.Searches;
        }
        Assert.True(came && searched, $"{came} {night.Watch}");
        Assert.Equal(0, night.Caught);
    });

    /// <summary>A game that is saved in the middle of it goes on as if it hadn't been: with a watchman who is on his way to look.</summary>
    [Fact]
    public void It_goes_on_from_a_save_to_the_same_end()
    {
        string? whole = null, parts = null, save = null;
        Watch? listens = null;
        double saved = 0;
        Vector3 stood = default, ended = default;
        // Ten centimetres to the side two people take something in during the same step, and whose turn is first within one isn't in a save.
        Vector3 at = new(2.7f, 0, 4.5f);
        OnANight(scene =>
        {
            for (int i = 0; i < 2000; i++)
            {
                scene.Step(Step, at);
                if (save is null && scene.Street.Night!.Watch.Does == Watch.Doing.Listens) (save, listens, saved, stood) = (JsonSerializer.Serialize(scene.Street.Save(), AsJson.Whole), scene.Street.Night.Watch, scene.Street.Night.Now, Where(scene));
                if (save is not null && scene.Street.Night!.Caught > 0) break;
            }
            (whole, ended) = (Of(scene), Where(scene));
        });
        Assert.NotNull(save);
        Assert.True(saved > 1);
        OnANight(scene =>
        {
            // He listens still, and the clock stands where it stood, before anybody makes up their mind.
            Assert.Equal((listens, saved, stood), (scene.Street.Night!.Watch, scene.Street.Night.Now, Where(scene)));
            Assert.True(Vector3.Distance(StreetMap.AtHome, stood) > 1 && Vector3.Distance(Watchman.Round[0].At, stood) > 1);
            for (int i = 0; i < 2000 && scene.Street.Night!.Caught == 0; i++) scene.Step(Step, at);
            parts = Of(scene);
            // For the same reason he may stand a step's breadth apart.
            Assert.InRange(Vector3.Distance(ended, Where(scene)), 0, .05);
        }, JsonSerializer.Deserialize<StreetSave>(save, AsJson.Whole));
        Assert.Equal(whole, parts);

        static Vector3 Where(StreetScene scene) => scene.Street.Roster.StandingOf(scene.Street.Of(Night.Guard)).Feet;
        static string Of(StreetScene scene) => $"{scene.Street.Night!.Now:0.000} {scene.Street.Night.Watch} {JsonSerializer.Serialize(scene.Street.Night.Knows.Read(scene.Street.Night.Now), AsJson.Whole)}";
    }

    private static Portion Loaf(Crossroads.Street.Street street) => new(street.Shelf.Lots.First(lot => lot.Item.Value.EndsWith("bread")), 1);
    private static ulong Loaves(Crossroads.Street.Street street) => street.Shelf.Lots.Where(lot => lot.Item.Value.EndsWith("bread")).Aggregate(0ul, (sum, lot) => sum + lot.Count);

    private static void OnANight(Action<StreetScene> play, StreetSave? save = null)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using StreetScene scene = new(new Making(engine, new()), save, night: true);
            play(scene);
        });
    }
}
