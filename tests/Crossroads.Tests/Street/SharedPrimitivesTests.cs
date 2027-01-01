using System.Numerics;
using System.Text.Json.Serialization;
using Crossroads.Containers;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Footwork;
using RustyWorlds.Handling;
using RustyWorlds.Living;
using RustyWorlds.Playing;
using RustyWorlds.Saving;
using RustyWorlds.Trading;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Street;

[JsonSourceGenerationOptions(IncludeFields = true)]
[JsonSerializable(typeof(PracticeState))]
[JsonSerializable(typeof(MechanismsState))]
internal sealed partial class SharedPrimitivesJson : JsonSerializerContext;

/// <summary>
/// Minimal Crossroads end-to-end verification composing all four Wave 2 shared primitives (#13401)
/// against a live Crossroads <see cref="Crossroads.Street.Street"/> scene through the public Worlds API:
/// timed <see cref="Recipes"/> over <see cref="Uses"/>, <see cref="Practice"/> cadence + save round-trip,
/// <see cref="Mechanisms"/> secret catch + linked Crossroads doorway wired into <see cref="Doorways"/>/<see cref="WalkGrid"/>/<see cref="Barriers"/>,
/// and <see cref="Footsteps"/> surface/cadence + <see cref="Barriers.Heard"/> occlusion + zero-alloc checks.
/// </summary>
public sealed class SharedPrimitivesTests
{
    private const float Dt = 1f / 60f;
    private static readonly SurfaceTag Cobble = new("cobble", Loudness: 1.0f, CarriesScale: 1.0f);
    private static readonly Stride RunStride = Stride.Usual with { Far = 2.2f, Seconds = 0.72f };

    [Fact]
    public void Wave_2_primitives_compose_cleanly_in_Crossroads_street()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "street");
            stage.Start("street");
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            // Move neighbour away from test area so nobody interferes with uses or doors.
            street.Roster.Walk(street.Of("neighbour"), new(9, 0, 8), 0);

            // 1. Timed Recipes through Crossroads Uses (no early output, single atomic completion when CraftTime elapses).
            Recipes recipes = new(street.Contents);
            Recipe bakeLoaf = new(
                "apple-loaf",
                Inputs: [new RecipeInput(Goods.Apple.Id, 2, "Need 2 apples.")],
                Outputs: [new RecipeOutput(StreetGoods.Bread.Id, 1)])
            {
                Fuel = [new RecipeInput(Goods.Coin.Id, 1, "Need 1 coin for hearth fuel.")],
                Station = "hearth-bench",
                CraftTime = 1.5f,
            };

            Verb craftVerb = new("craft", "Crafts at the bench.") { Takes = Verb.AtIt };
            Vector3 benchAt = new(0f, 0f, -2.5f);
            Shape benchShape = new(new Extent(new(-0.4f, 0f, -0.4f), new(0.4f, 1.0f, 0.4f)));
            Assert.True(street.Things.Add("craft-bench", new Spot(StreetMap.Street, benchAt), benchShape,
                actor => actor.Give(new TimedBenchPart(recipes, bakeLoaf, craftVerb,
                    who => new RecipeContext(who) { Crafter = who, Station = "hearth-bench" }))));

            // Stand beside the bench; missing apples refuses via Uses.
            stage.Player.Place(benchAt + new Vector3(0f, 0.02f, 1.0f), 0f);
            stage.Step(default, Dt);
            Assert.NotNull(street.Uses.WouldRefuse(street.Player, "craft-bench", "craft"));

            // Grant 2 apples + 1 coin via public Deal API.
            ulong breadBefore = recipes.CountAvailable(street.Player, StreetGoods.Bread.Id);
            ulong applesBefore = recipes.CountAvailable(street.Player, Goods.Apple.Id);
            ulong coinsBefore = recipes.CountAvailable(street.Player, Goods.Coin.Id);
            Assert.NotNull(street.Contents.Do(new Deal(
                new Goes(Party.Nobody, street.Player, Goods.Apple.Id, 2),
                new Goes(Party.Nobody, street.Player, Goods.Coin.Id, 1)), out _));

            Assert.Null(street.Uses.WouldRefuse(street.Player, "craft-bench", "craft"));
            Assert.Null(street.Uses.Begin(street.Player, "craft-bench", "craft"));
            Assert.True(street.Uses.Busy(street.Player));

            // Halfway through CraftTime: still busy, no early bread produced, apples & coin still intact.
            StepStage(stage, 0.75f);
            Assert.True(street.Uses.Busy(street.Player));
            Assert.Equal(breadBefore, recipes.CountAvailable(street.Player, StreetGoods.Bread.Id));
            Assert.Equal(applesBefore + 2, recipes.CountAvailable(street.Player, Goods.Apple.Id));
            Assert.Equal(coinsBefore + 1, recipes.CountAvailable(street.Player, Goods.Coin.Id));

            // Past CraftTime: finishes once atomically; apples & coin consumed, bread created.
            StepStage(stage, 0.9f);
            Assert.False(street.Uses.Busy(street.Player));
            Assert.Equal(breadBefore + 1, recipes.CountAvailable(street.Player, StreetGoods.Bread.Id));
            Assert.Equal(applesBefore, recipes.CountAvailable(street.Player, Goods.Apple.Id));
            Assert.Equal(coinsBefore, recipes.CountAvailable(street.Player, Goods.Coin.Id));

            // 2. Practice counting with attempt/success, overlapping cooldown + window deadline, and AOT JSON round-trip.
            PracticeRule craftRule = new(MinInterval: 5.0, MaxPerWindow: 2, WindowSeconds: 60.0, AttemptWeight: 0.5, SuccessWeight: 1.0);
            Practice practice = new(craftRule);
            Assert.True(practice.Record(street.Player, "baking", PracticeOutcome.Attempt, 10.0).Counted);
            Assert.True(practice.Record(street.Player, "baking", PracticeOutcome.Success, 20.0).Counted);
            PracticeResult capped = practice.Record(street.Player, "baking", PracticeOutcome.Success, 21.0);
            Assert.False(capped.Counted);
            Assert.Equal(PracticeRefusal.RateLimited, capped.Refusal);
            Assert.Equal(70.0, capped.NextAllowedAt, 6);

            PracticeState savedPractice = StateSnapshot.RoundTrip(practice.Read(), SharedPrimitivesJson.Default.PracticeState);
            Practice restoredPractice = new(craftRule);
            restoredPractice.Restore(savedPractice);
            Assert.Equal(1.5, restoredPractice.Of(street.Player, "baking").EffectiveUses, 6);
            Assert.True(restoredPractice.Record(street.Player, "baking", PracticeOutcome.Success, 70.0).Counted);

            // 3. Mechanisms secret catch driving Crossroads' real postern doorway through Uses, Doorways, Barriers & WalkGrid.
            Vector3 posternFront = new(3.5f, 0f, -5.1f);
            Vector3 posternBack = new(3.5f, 0f, -7.0f);
            Openable postern = street.Opening("postern");
            Assert.True(postern.Shut);

            Mechanisms mechanisms = new();
            mechanisms.AddTrigger(new MechanismTriggerSpec("secret-catch", TriggerMode.TimedReset, ResetAfter: 3.0f, Hidden: true));
            mechanisms.AddTarget(new MechanismTargetSpec("secret-postern", TargetKind.HiddenDoor, TravelSeconds: 1.0f, Hidden: true, PassableAt: 0.5f) { Door = postern });
            mechanisms.Link("secret-catch", "secret-postern");

            Verb pullVerb = new("pull", "Pulls a hidden catch.");
            Assert.True(street.Things.Add("secret-catch", new Spot(StreetMap.Street, new(2.7f, 0f, -5.5f)),
                new Shape(new Extent(new(-0.15f, 0.8f, -0.15f), new(0.15f, 1.2f, 0.15f))),
                actor => actor.Give(new MechanismTriggerPart(mechanisms, "secret-catch", new Use(pullVerb, "Pull catch")))));

            // Before discovery: hidden catch refuses without leaking; postern remains shut blocking barriers & Crossroads nav grid.
            stage.Player.Place(posternFront with { Y = 0.02f }, 0f);
            stage.Step(default, Dt);
            Assert.NotNull(street.Uses.WouldRefuse(street.Player, "secret-catch", "pull"));
            Assert.True(street.Ground.Barriers.Stops(Reaching.Body, posternFront + Vector3.UnitY, posternBack + Vector3.UnitY));
            Assert.False(street.Grid.Joined(posternFront, posternBack, 8192));

            // Discover & pull through Crossroads Uses -> opens postern and unblocks navigation + barriers.
            Assert.True(mechanisms.Discover("secret-catch"));
            Assert.Null(street.Uses.Begin(street.Player, "secret-catch", "pull"));
            mechanisms.Step(0.6f);
            StepStage(stage, 1.5f);
            Assert.False(postern.Shut);
            Assert.False(street.Ground.Barriers.Stops(Reaching.Body, posternFront + Vector3.UnitY, posternBack + Vector3.UnitY));
            Assert.True(street.Grid.Joined(posternFront, posternBack, 8192));

            // Round-trip MechanismsState via source-generated JSON.
            MechanismsState savedMech = StateSnapshot.RoundTrip(mechanisms.Read(), SharedPrimitivesJson.Default.MechanismsState);
            Assert.Equal("secret-catch", Assert.Single(savedMech.Triggers).Id);
            Assert.True(Assert.Single(savedMech.Targets).Discovered);

            // 4. Footsteps over Steps + Crossroads street.Ground.Barriers door occlusion + zero-alloc hot path.
            Steps steps = new(Stride.Usual, new StepsTuning(), RunStride);
            Vector3 outsideShop = StreetMap.Rooms[0].Out;
            Vector3 insideShop = StreetMap.Rooms[0].In;
            steps.Appear(outsideShop, 0f);
            Footsteps footsteps = new(static (_, _) => Cobble);
            footsteps.Reset(steps);

            Footfall[] buffer = new Footfall[4];
            FootstepPosture walkPosture = new();
            int emitted = 0;
            Footfall sample = default;
            for (int i = 1; i <= 120; i++)
            {
                steps.Step(outsideShop + new Vector3(0f, 0f, -1.4f * i * Dt), 0f, Dt);
                int n = footsteps.Update(steps, Dt, walkPosture, buffer);
                if (n > 0)
                {
                    sample = buffer[0];
                    emitted += n;
                }
            }
            Assert.True(emitted >= 2);
            Assert.Equal("cobble", sample.Surface.Name);

            // Real Crossroads shop-door occlusion: shut door deadens footstep sound vs open door.
            street.Opening("shop-door").Close();
            StepStage(stage, 1.5f);
            Footfall atDoor = sample with { At = outsideShop, Carries = 18f };
            float shutHeard = Footsteps.HeardAt(street.Ground.Barriers, atDoor, insideShop + Vector3.UnitY * 1.5f);

            street.Opening("shop-door").Open();
            StepStage(stage, 1.5f);
            float openHeard = Footsteps.HeardAt(street.Ground.Barriers, atDoor, insideShop + Vector3.UnitY * 1.5f);
            Assert.True(openHeard > shutHeard, $"Expected open door ({openHeard}) > shut door ({shutHeard})");

            // Zero-alloc steady-state verification inside Crossroads.
            Vector3[] listeners = [insideShop + Vector3.UnitY * 1.5f];
            float[] heard = new float[1];
            float z = outsideShop.Z;
            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++)
                {
                    z -= 1.4f * Dt;
                    steps.Step(new Vector3(outsideShop.X, 0f, z), 0f, Dt);
                    int n = footsteps.Update(steps, Dt, walkPosture, buffer);
                    for (int j = 0; j < n; j++) Footsteps.Propagate(street.Ground.Barriers, buffer[j], listeners, heard);
                }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });

            Assert.Empty(street.Warned);
        });
    }

    private static void StepStage(Stage stage, float seconds)
    {
        for (float t = 0f; t < seconds; t += Dt) stage.Step(default, Dt);
    }

    private sealed class TimedBenchPart(Recipes recipes, Recipe recipe, Verb verb, Func<ActorId, RecipeContext> contextOf) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [verb];

        public void Offer(in Asking asking, List<Use> uses)
        {
            RecipeRefusal? why = recipes.Check(recipe, contextOf(asking.Who));
            uses.Add(new Use(verb, $"Bake {recipe.Id}") { Takes = recipe.CraftTime, WhyNot = why?.Said });
        }

        public string? Do(in Asking asking, Verb verb)
        {
            RecipeResult result = recipes.Craft(recipe, contextOf(asking.Who));
            return result.Succeeded ? null : result.Refusal?.Said ?? "Could not craft.";
        }
    }
}
