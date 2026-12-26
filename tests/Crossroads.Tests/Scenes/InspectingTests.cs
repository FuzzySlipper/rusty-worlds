using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Debugging;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>A developer asks about anybody, near or far, and nothing goes otherwise for that.</summary>
public sealed class InspectingTests
{
    [Theory]
    [InlineData("raid")]
    [InlineData("street")]
    [InlineData("night")]
    [InlineData("parish")]
    [InlineData("wagon")]
    [InlineData("note")]
    public void The_world_goes_on_as_if_nobody_had_asked(string scene)
    {
        Assert.Equal(Lived(asks: false), Lived(asks: true));

        string Lived(bool asks)
        {
            string lived = "";
            Loaded.InTheWindow(scene, (product, window) =>
            {
                window.Tap(KeyboardControl.KeyT);
                for (int i = 0; i < 40; i++)
                {
                    window.Update(15);
                    if (!asks) continue;
                    Inspector inspector = product.Stage.Scene.Inspector!;
                    product.Stage.Scene.Minds?.Follow(inspector.Everybody[i % inspector.Everybody.Count], inspector.NameOf);
                    window.Update(0);
                    foreach (ActorId who in inspector.Everybody) Assert.Contains(inspector.Of(who).Lines, one => one.About == About.Where);
                }
                lived = $"{All(product.Stage)}\n{product.Stage.Scene.Written()}\n";
            });
            return lived;
        }
    }

    [Theory]
    [InlineData("village")]
    [InlineData("street")]
    [InlineData("night")]
    [InlineData("parish")]
    [InlineData("wagon")]
    [InlineData("note")]
    public void Asking_about_everybody_adds_nobody_also_right_after_a_save(string scene) => Loaded.InTheWindow(scene, (product, window) =>
    {
        Same();
        window.Tap(KeyboardControl.KeyT);
        window.Update(30);
        product.Stage.Reload();
        Same();

        void Same()
        {
            Inspector inspector = product.Stage.Scene.Inspector!;
            ActorId[] before = [.. inspector.Everybody];
            foreach (ActorId who in before) Assert.NotEmpty(inspector.Of(who).Lines);
            // A tool can read of everybody, near or far.
            foreach (ActorId who in before) Assert.Equal(inspector.NameOf(who), (string?)System.Text.Json.Nodes.JsonNode.Parse(inspector.Data(who).ToJsonString())!["name"]);
            Assert.Equal(before, inspector.Everybody);
        }
    });

    [Fact]
    public void At_night_the_watchman_says_what_he_has_taken_in_what_he_knows_and_at_what_time() => Loaded.InTheWindow("night", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        Crossroads.Street.Street street = ((Crossroads.Street.StreetScene)product.Stage.Scene).Street;
        InspectDebugModule people = new(() => product.Stage.Scene.Inspector, () => product.Stage.Scene.Minds);
        // On their own straw the player may be. Out in the street he would mind them.
        Assert.Contains("senses player as things are now: nothing that they mind", people.Inspect("watchman").Message);
        Assert.Equal(DebugCommandStatus.Success, new JumpDebugModule(() => new Jumps(new Jumping(product.Stage)), product.Stage.Meddling).At(5, 0, 5).Status);
        window.Update(1);
        Assert.Contains(" a second and 0.05 fades, so ", people.Inspect("watchman").Message);
        Crossroads.Street.Night night = street.Night!;
        for (int i = 0; i < 8; i++) night.Notices.Sounds(new("player", street.Roster.StandingOf(street.Of("watchman")).Feet + new Vector3(2, 0, 0), 6, new("noise", "steps") { At = night.Now }), night.Now);
        window.Update(1);
        string told = people.Inspect("watchman").Message;
        Assert.Contains($"senses player: uneasy, 100 % since {Crossroads.Street.StreetWords.Time(street.Hours.Hour)}, last at ", told);
        Assert.Contains("It was heard from 3 m", told);
        window.Update(120);
        Assert.Contains("\nknows  ", people.Inspect("watchman").Message);
    });

    [Fact]
    public void In_the_raid_a_raider_says_whom_they_are_after_and_the_guard_why_they_fight() => Loaded.InTheWindow("raid", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        Inspector inspector = product.Stage.Scene.Inspector!;
        for (int i = 0; i < 40 && !Told("raider-1", About.After).Any(); i++) window.Update(15);
        string prey = Assert.Single(Told("raider-1", About.After).Distinct());
        Assert.Contains($"{prey} is within 16 m", Told("raider-1", About.Why));

        IEnumerable<string> Told(string who, About about) => inspector.Find(who) is ActorId found ? inspector.Of(found).Lines.Where(one => one.About == about).Select(one => one.Line) : [];
    });

    [Fact]
    public void Whatever_is_at_work_in_somebody_is_told_with_by_whom_and_until_when() => Loaded.InTheWindow("village", (product, _) =>
    {
        Crossroads.Village.Village village = ((Crossroads.Village.VillageScene)product.Stage.Scene).Village;
        ActorId guard = village.Of("guard"), keeper = village.Of("keeper");
        Assert.NotNull(village.Bodies.Give(guard, Crossroads.Village.Ailments.Venom, lasts: 3600, by: keeper));
        (About About, string Line)[] told = [.. village.Inspector.Of(guard).Lines];
        Assert.Contains(told, one => one.About == About.Is && one.Line.StartsWith("venom, ") && one.Line.Contains("by keeper"));
        Assert.Contains((About.Next, "venom is over at day 1, 10:00"), told);
        Assert.Contains(village.Inspector.Of(keeper).Lines, one => one is { About: About.Does, Line: "holds the post 'stall'" });
        Assert.Contains(village.Inspector.Of(keeper).Lines, one => one.About == About.Next && one.Line.StartsWith("at day 1, ") && one.Line.EndsWith("indoors"));
    });

    [Fact]
    public void On_the_mornings_note_the_factor_says_what_they_know_and_when_they_decide_from_far_away() => Loaded.InTheWindow("note", (product, _) =>
    {
        Inspector inspector = product.Stage.Scene.Inspector!;
        Inspected factor = inspector.Of(inspector.Find("factor")!.Value);
        Assert.Contains(factor.Lines, one => one.About == About.Next && one.Line.StartsWith("they decide at 09:29"));
        Inspected driver = inspector.Of(inspector.Find("driver")!.Value);
        Assert.Contains(driver.Lines, one => one.About == About.Does && one.Line.StartsWith("has the reins of wagon"));
        WagonScene scene = (WagonScene)product.Stage.Scene;
        double now = scene.Game.Clock.Now;
        scene.Game.Note!.Knowledge.Learns("factor", new(ClerksNote.Store, ClerksNote.Empty) { At = now }, How.Saw, now);
        Assert.Contains(inspector.Of(factor.Who).Lines, one => one.About == About.Knows && one.Line.Contains("Saw it"));
        Assert.DoesNotContain(inspector.Of(driver.Who).Lines, one => one.About == About.Knows);
    });
}
