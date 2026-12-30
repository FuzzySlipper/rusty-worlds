using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.WatchGate;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Gate;

/// <summary>
/// End-to-end Crossroads tests for the <c>gate</c> scene (#13237):
/// nothing -> asked who you are, partial -> called out, full (dressed round the corner) -> pass through,
/// plain-sight change -> caught, close-up face -> caught, known face toggle -> caught,
/// strike in Watch coat -> eyewitnesses hostile while Guard Three behind inner wall stays Watch-friendly until told,
/// WearingAs in pack + switchable HUD clothes line (never leaking guard beliefs), TextLog, and save/reload preservation.
/// </summary>
public sealed class GateUniformTests
{
    private static void PlayGate(Action<Stage, Action<string>> run)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "gate");
            stage.Play.Waits = true;
            stage.Typist = new Typist(stage);
            void Must(string line) => Assert.Null(stage.Typist.Do(line, () => stage.Step(1f / 60)).Refused);
            run(stage, Must);
        });
    }

    private static void Must(Action<string> run, string line) => run(line);

    [Fact]
    public void Nothing_partial_and_full_uniform_dressed_round_corner_progresses_cleanly() => PlayGate((stage, run) =>
    {
        GateScene scene = Assert.IsType<GateScene>(stage.Scene);

        // 1. Plain clothes at gateway: guards ask who you are, gate stays shut, HUD shows clothes only (no guard belief leak).
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.False(scene.Game.GateOpen);
        Assert.Equal(TakenKind.Nobody, scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played).Kind);
        Assert.Contains("You wear nothing of any side.", stage.Notice);
        Assert.DoesNotContain("Guard", stage.Notice);

        // Switchable HUD clothes line can be toggled off and back on
        Must(run, "gate clothes-line");
        Assert.Equal("", stage.Notice);
        Must(run, "gate clothes-line");
        Assert.Contains("You wear nothing of any side.", stage.Notice);

        // 2. Round the corner to the chest (out of sight of outer guards)
        Must(run, "go corner");
        Must(run, "go chest");
        Must(run, "search chest");
        Must(run, "take coat");
        Must(run, "take cap");
        Must(run, "take sash");

        // One piece (coat only): pack Wears & HUD show partial Watch clothes; guards call out and keep gate shut
        Must(run, "wear coat");
        Assert.Contains("Partly The Watch: coat", scene.Wears[0]);
        Assert.Contains("You wear a coat of the Watch.", stage.Notice);
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.False(scene.Game.GateOpen);
        Assert.Equal(TakenReason.PartialClothes, scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played).Reason);

        // 3. Back round the corner, put on cap and sash too: WearingAs shows full uniform, guards open gate, player walks through!
        Must(run, "go chest");
        Must(run, "wear cap");
        Must(run, "wear sash");
        Assert.Equal("Wearing as: The Watch: coat, cap and sash", scene.Wears[0]);
        Assert.Contains("You wear the uniform of the Watch.", stage.Notice);
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.True(scene.Game.GateOpen);
        Assert.Equal(TakenKind.Side, scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played).Kind);
        Assert.Equal(Attitude.Friendly, scene.Game.Sides.Of(scene.Game.Guard1, scene.Game.Player));

        // Walk through the open gate into the inner yard
        Must(run, "go inner-yard");
        Assert.True(scene.Game.Roster.StandingOf(scene.Game.Player).Feet.Z < -1f);
    });

    [Fact]
    public void Changing_in_plain_sight_does_not_fool_the_guards() => PlayGate((stage, run) =>
    {
        GateScene scene = Assert.IsType<GateScene>(stage.Scene);

        // Grab the pieces from the chest first, without wearing them yet
        Must(run, "go corner");
        Must(run, "go chest");
        Must(run, "search chest");
        Must(run, "take coat");
        Must(run, "take cap");
        Must(run, "take sash");

        // Stand right in front of the outer guards at the gateway in plain clothes
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.False(scene.Game.GateOpen);

        // Put on all three pieces in plain sight of the guards!
        Must(run, "wear coat");
        Must(run, "wear cap");
        Must(run, "wear sash");
        Must(run, "wait 1");

        // Guards saw you change and are NOT fooled!
        Assert.False(scene.Game.GateOpen);
        TakenAs g1 = scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played);
        Assert.Equal((TakenKind.Unsure, TakenReason.SawChange), (g1.Kind, g1.Reason));
        Assert.NotEqual(Attitude.Friendly, scene.Game.Sides.Of(scene.Game.Guard1, scene.Game.Player));
    });

    [Fact]
    public void Seen_close_up_without_uniform_remembers_and_blocks_immediate_return() => PlayGate((stage, run) =>
    {
        GateScene scene = Assert.IsType<GateScene>(stage.Scene);

        // Walk right into Guard One's face (<= CloseFaceMetres = 2.0 m) in plain clothes
        Must(run, "go guard-1");
        Must(run, "wait 0.5");
        Assert.True(Vector3.Distance(stage.Player.Feet, scene.Game.Roster.StandingOf(scene.Game.Guard1).Feet) <= 2.0f);

        // Dress behind the corner and return immediately (within RemembersCloseFor = 12 s)
        Must(run, "go corner");
        Must(run, "go chest");
        Must(run, "search chest");
        Must(run, "take coat");
        Must(run, "take cap");
        Must(run, "take sash");
        Must(run, "wear coat");
        Must(run, "wear cap");
        Must(run, "wear sash");
        Must(run, "go guard-1");
        Must(run, "wait 0.5");

        TakenAs g1 = scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played);
        Assert.Equal((TakenKind.Unsure, TakenReason.SeenCloseBefore), (g1.Kind, g1.Reason));
    });

    [Fact]
    public void Known_face_toggle_sees_through_full_uniform() => PlayGate((stage, run) =>
    {
        GateScene scene = Assert.IsType<GateScene>(stage.Scene);

        Must(run, "go corner");
        Must(run, "go chest");
        Must(run, "search chest");
        Must(run, "take coat");
        Must(run, "take cap");
        Must(run, "take sash");
        Must(run, "wear coat");
        Must(run, "wear cap");
        Must(run, "wear sash");
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.True(scene.Game.GateOpen);

        // Toggle "Guards know your face" on: Guard One now sees through the Watch uniform and closes the gate
        Must(run, "gate face");
        Must(run, "wait 0.5");
        Assert.False(scene.Game.GateOpen);
        TakenAs g1 = scene.Game.Uniforms.TakenFor(GateGame.Guard1Name, GateGame.PlayerName, scene.Game.Played);
        Assert.Equal(TakenReason.KnownFace, g1.Reason);
    });

    [Fact]
    public void Striking_in_their_own_coat_turns_eyewitnesses_hostile_while_guard_three_learns_only_when_told_and_survives_save() => PlayGate((stage, run) =>
    {
        GateScene scene = Assert.IsType<GateScene>(stage.Scene);

        // Dress round the corner in full Watch uniform and walk through the gate
        Must(run, "go corner");
        Must(run, "go chest");
        Must(run, "search chest");
        Must(run, "take coat");
        Must(run, "take cap");
        Must(run, "take sash");
        Must(run, "wear coat");
        Must(run, "wear cap");
        Must(run, "wear sash");
        Must(run, "go gateway");
        Must(run, "wait 1");
        Assert.True(scene.Game.GateOpen);

        // First visit Guard Three behind the inner wall so Guard Three sees us in Watch uniform (Friendly)
        Must(run, "go inner-yard");
        Must(run, "go archway");
        Must(run, "go guard-3");
        Must(run, "wait 1");
        Assert.Equal(Attitude.Friendly, scene.Game.Sides.Of(scene.Game.Guard3, scene.Game.Player));

        // Walk back to Guard One and strike him while wearing the Watch coat!
        Must(run, "go guard-1");
        Must(run, "strike guard-1");

        // Guard One and Guard Two (eyewitnesses) turn Hostile immediately; Guard Three behind inner wall STILL thinks we're Watch!
        Assert.Equal(Attitude.Hostile, scene.Game.Sides.Of(scene.Game.Guard1, scene.Game.Player));
        Assert.Equal(Attitude.Hostile, scene.Game.Sides.Of(scene.Game.Guard2, scene.Game.Player));
        Assert.Equal(Attitude.Friendly, scene.Game.Sides.Of(scene.Game.Guard3, scene.Game.Player));

        // Save & reload mid-alarm while Guard Two is running round the inner wall to tell Guard Three
        Must(run, "reload");
        GateScene reloaded = Assert.IsType<GateScene>(stage.Scene);
        Assert.Equal("The Watch: coat, cap and sash", reloaded.Game.Uniforms.WearingAsLine(GateGame.PlayerName));
        Assert.Equal(Attitude.Hostile, reloaded.Game.Sides.Of(reloaded.Game.Guard1, reloaded.Game.Player));
        Assert.Equal(Attitude.Hostile, reloaded.Game.Sides.Of(reloaded.Game.Guard2, reloaded.Game.Player));
        Assert.Equal(Attitude.Friendly, reloaded.Game.Sides.Of(reloaded.Game.Guard3, reloaded.Game.Player));

        // Wait for Guard Two to walk round the inner wall and tell Guard Three via Talk
        Must(run, "wait 12");
        Assert.True(reloaded.Game.ToldInner);
        Assert.Equal(Attitude.Hostile, reloaded.Game.Sides.Of(reloaded.Game.Guard3, reloaded.Game.Player));
        TakenAs g3 = reloaded.Game.Uniforms.TakenFor(GateGame.Guard3Name, GateGame.PlayerName, reloaded.Game.Played);
        Assert.Equal((TakenKind.Deed, TakenReason.Deed, How.Told, GateGame.Guard2Name),
            (g3.Kind, g3.Reason, g3.Learned!.How, g3.Learned.From));

        // Observe() reports structured state cleanly
        JsonObject observed = reloaded.Observe();
        Assert.Equal("The Watch: coat, cap and sash", observed["wearingAs"]?.GetValue<string>());
        Assert.Equal("Hostile", observed["guards"]?["guard-3"]?["attitude"]?.GetValue<string>());
    });

    [Fact]
    public void Guard_dialogue_reaches_player_text_log_with_console_closed() => Loaded.InTheWindow("gate", (product, window) =>
    {
        window.Update(30);
        // Walk forward toward the gateway with real W key for 1.5 s (console closed!)
        window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Pressed));
        window.Update(90);
        window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Released));
        window.Update(30);
        // Only the nearer outer guard hails (no duplicate chorus).
        Assert.Single(product.TextLog.Read(), line => line.Text.Contains("Who are you", StringComparison.Ordinal));
    });
}
