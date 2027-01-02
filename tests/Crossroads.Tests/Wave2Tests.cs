using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Crossroads.Tests;

/// <summary>
/// Wave 2 proof tests (#13488):
/// - Working Quit Game intent (`crossroads.quit`) while running and while paused.
/// - Player Sprint (`ShiftLeft`) + `SprintStamina` drain, recovery delay, exhaustion hysteresis, and idle non-drain.
/// - Live Vitals HUD projection across Street, Village, and Water scenes.
/// - Trimmed 10-scene `SceneList.All` with default `street`, plus inline `street` night/day and `village` mortal/robber toggles.
/// </summary>
public sealed class Wave2Tests
{
    private const float Step = 1f / 60f;

    private static ProductInputEvent QuitPayload() => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("crossroads.quit"),
        PayloadContract = Encoding.UTF8.GetBytes("crossroads.quit.v1"),
        PayloadData = "{}"u8.ToArray(),
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Quit_intent_saves_and_requests_host_exit_while_running_and_while_paused(bool paused)
    {
        string saveFolder = Directory.CreateTempSubdirectory("crossroads-quit-").FullName;
        try
        {
            using EngineTestHost host = Loaded.Host(saveFolder);
            host.Call(engine =>
            {
                ExitSpyHost spyHost = new(engine.Host);
                IEngineContext wrapped = ExitSpyEngine.Wrap(engine, spyHost);
                using CrossroadsProduct product = new(wrapped);
                product.Start();
                Window window = new(engine, product, atOnce: 1);
                window.Update(30);

                if (paused)
                {
                    product.Pause();
                    product.HandlePausedIntents([QuitPayload()]);
                }
                else
                {
                    window.Send(QuitPayload());
                }

                Assert.Equal(1, spyHost.ExitRequests);
                Assert.Contains(product.Stage.Saves.Kept, saved => saved.Scene == "street");
            });
        }
        finally
        {
            Directory.Delete(saveFolder, recursive: true);
        }
    }

    [Fact]
    public void Holding_shift_sprints_drains_stamina_exhausts_and_recovers_after_delay_while_standing_still_never_drains()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            PlayerTuning tuning = new();
            Assert.Equal(7.2f, tuning.SprintSpeed);

            using TestRoom room = new(engine);
            // Wide open floor so we can sprint uninterrupted past full exhaustion (~4.6 s at 7.2 m/s = ~33 m).
            Vector3[] verts = [new(-60, 0, 60), new(60, 0, 60), new(60, 0, -60), new(-60, 0, -60)];
            Triangle[] tris = [new(0, 1, 2), new(0, 2, 3)];
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(room.Session,
                new[] { new StaticMeshAsset(1, 0, (uint)verts.Length, 0, (uint)tris.Length) },
                verts, tris, new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            using FpsInput input = new(engine, PlayerBody.Reads(tuning, []));
            using PlayerBody player = new(engine, room.Session, tuning, input);
            player.Place(new(0, 0, 50), 0, onFloor: true);

            // 1. Standing still with ShiftLeft held must NOT drain stamina.
            FpsInputFrame shiftOnly = player.ReadInput([new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.ShiftLeft, Edge = InputEdge.Pressed }], Step);
            Assert.True(shiftOnly.SprintHeld);
            for (int i = 0; i < 60; i++) player.Step(shiftOnly, Step);
            Assert.Equal(100f, player.Stamina.Current, 2);
            Assert.False(player.LastStep.Sprinting);
            Assert.False(player.Stamina.IsDraining);

            // 2. Holding W + ShiftLeft accelerates to sprint speed (~7.2 m/s) and drains stamina.
            FpsInputFrame shiftForward = player.ReadInput([new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed }], Step);
            Assert.True(shiftForward.SprintHeld);
            Assert.True(shiftForward.Movement.Y > 0.5f);

            for (int i = 0; i < 60; i++) player.Step(shiftForward, Step);
            Assert.True(player.LastStep.Sprinting, "Expected LastStep.Sprinting while holding Shift+W.");
            Assert.True(player.LastStep.Speed > tuning.Speed + 1.5f, $"Expected sprint speed > {tuning.Speed + 1.5f}, got {player.LastStep.Speed:F2}.");
            Assert.True(player.Stamina.Current < 85f, $"Expected stamina drained below 85 after 1s sprint, got {player.Stamina.Current:F2}.");
            Assert.True(player.Stamina.IsDraining);

            // 3. Releasing Shift pauses recovery during RecoveryDelaySeconds, then recovers smoothly.
            float afterSprint = player.Stamina.Current;
            FpsInputFrame walkOnly = player.ReadInput([new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.ShiftLeft, Edge = InputEdge.Released }], Step);
            Assert.False(walkOnly.SprintHeld);
            for (int i = 0; i < 20; i++) player.Step(walkOnly, Step); // ~0.33s < 0.65s delay
            Assert.Equal(afterSprint, player.Stamina.Current, 1);
            for (int i = 0; i < 90; i++) player.Step(walkOnly, Step); // +1.5s -> well past recovery delay
            Assert.True(player.Stamina.Current > afterSprint + 10f, $"Expected stamina recovery above {afterSprint + 10f:F1}, got {player.Stamina.Current:F1}.");

            // 4. Exhaust stamina completely by sprinting until Exhausted -> speed drops back to walk until ResumeShare (0.20).
            player.Place(new(0, 0, 50), 0, onFloor: true);
            FpsInputFrame sprintAgain = player.ReadInput(
            [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.ShiftLeft, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed },
            ], Step);
            for (int i = 0; i < 360 && !player.Stamina.Exhausted; i++) player.Step(sprintAgain, Step);
            Assert.True(player.Stamina.Exhausted, "Expected stamina to reach Exhausted after sustained sprint.");
            Assert.False(player.Stamina.CanSprint);

            // Even with Shift still held, exhausted player drops back to walk speed and recovers once past delay.
            for (int i = 0; i < 30; i++) player.Step(sprintAgain, Step);
            Assert.False(player.LastStep.Sprinting);
            Assert.True(player.LastStep.Speed <= tuning.Speed + 0.35f, $"Expected exhausted speed <= walk speed, got {player.LastStep.Speed:F2}.");

            // Advance until stamina recovers past ResumeShare (0.20) -> CanSprint returns true!
            for (int i = 0; i < 180 && !player.Stamina.CanSprint; i++) player.Step(sprintAgain, Step);
            Assert.True(player.Stamina.CanSprint, $"Expected CanSprint to resume past ResumeShare; current={player.Stamina.Current:F1}, exhausted={player.Stamina.Exhausted}.");
            Assert.True(player.Stamina.Share >= tuning.SprintStaminaTuning.ResumeShare - 0.01f);
        });
    }

    [Fact]
    public void Projection_publishes_live_vitals_for_street_village_and_water()
    {
        Loaded.InTheWindow("street", (product, window) =>
        {
            product.Stage.Play.Waits = false;
            window.Update(3);
            Assert.Contains("portrait-wayfarer.png", product.Sent);
            Assert.Contains("Vitality", product.Sent);
            Assert.Contains("Stamina", product.Sent);
            Assert.Contains("100 / 100", product.Sent);
        });

        Loaded.InTheWindow("village", (product, window) =>
        {
            window.Update(3);
            Assert.Contains("Vitality", product.Sent);
            Assert.Contains("Stamina", product.Sent);
            Assert.Contains("Sustenance", product.Sent);
            Assert.Contains("Warmth", product.Sent);
            SceneVitals? vitals = product.Stage.Scene.Vitals;
            Assert.NotNull(vitals);
            Assert.Equal(100d, vitals!.MaxHealth);
            Assert.Contains(vitals.ExtraGauges!, g => g.Id == "sustenance");
            Assert.Contains(vitals.ExtraGauges!, g => g.Id == "warmth");
        });

        Loaded.InTheWindow("water", (product, window) =>
        {
            window.Update(3);
            SceneVitals? vitals = product.Stage.Scene.Vitals;
            Assert.NotNull(vitals);
            Assert.Equal(100d, vitals!.MaxHealth);
        });
    }

    [Fact]
    public void Scene_list_contains_exact_ten_flagship_scenes_with_street_default_and_inline_toggles()
    {
        string[] expected = ["street", "island", "village", "raid", "yard", "ring", "hands", "parish", "water", "field-of-war"];
        Assert.Equal(expected, SceneList.All.Select(s => s.Name).ToArray());

        Loaded.Play("street", stage =>
        {
            Assert.Null(((StreetScene)stage.Scene).Street.Night);
            Assert.Null(stage.Ask(new("night")));
            Assert.Equal("street", stage.Name);
            Assert.NotNull(((StreetScene)stage.Scene).Street.Night);
            Assert.Null(stage.Ask(new("day")));
            Assert.Null(((StreetScene)stage.Scene).Street.Night);
        });

        Loaded.Play("village", stage =>
        {
            Assert.IsType<HomelyRules>(((VillageScene)stage.Scene).Village.Rules);
            Assert.False(((VillageScene)stage.Scene).Village.HasRobbers);
            Assert.Null(stage.Ask(new("mortal", "on")));
            Assert.IsType<MortalRules>(((VillageScene)stage.Scene).Village.Rules);
            Assert.Null(stage.Ask(new("robber", "on")));
            Assert.True(((VillageScene)stage.Scene).Village.HasRobbers);
            Assert.IsType<MortalRules>(((VillageScene)stage.Scene).Village.Rules);
        });
    }

    private sealed class ExitSpyHost(IHostService inner) : IHostService
    {
        public int ExitRequests { get; private set; }
        public HostReadout Read() => new(ExitAvailable: true);
        public void RequestExit(HostExitRequest request) => ExitRequests++;
        public ReadOnlyMemory<byte> ReadInstalledContent(InstalledContentRequest request) => inner.ReadInstalledContent(request);
        public FolderChoice ChooseFolder(FolderChoiceRequest request) => inner.ChooseFolder(request);
        public FolderChoiceReadout ReadFolderChoice(FolderChoice choice) => inner.ReadFolderChoice(choice);
        public ReadOnlyMemory<byte> ReadFolderChoicePath(FolderChoice choice) => inner.ReadFolderChoicePath(choice);
        public ReadOnlyMemory<byte> ReadFolderChoiceDiagnostic(FolderChoice choice) => inner.ReadFolderChoiceDiagnostic(choice);
        public ToolRun RunTool(ToolRunRequest request) => inner.RunTool(request);
        public ToolRunReadout ReadToolRun(ToolRun run) => inner.ReadToolRun(run);
        public ReadOnlyMemory<byte> ReadToolRunOutput(ToolRun run) => inner.ReadToolRunOutput(run);
        public void CancelToolRun(ToolRun run) => inner.CancelToolRun(run);
    }

    private class ExitSpyEngine : System.Reflection.DispatchProxy
    {
        private IEngineContext inner = null!;
        private IHostService host = null!;

        internal static IEngineContext Wrap(IEngineContext inner, IHostService host)
        {
            IEngineContext proxy = Create<IEngineContext, ExitSpyEngine>();
            ExitSpyEngine state = (ExitSpyEngine)(object)proxy;
            state.inner = inner;
            state.host = host;
            return proxy;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == "get_Host" ? host : targetMethod?.Invoke(inner, args);
    }
}
