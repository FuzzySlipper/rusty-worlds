using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>The sliders of the ring for the Engine's own panel, and what is saved under a name. All of it can be asked for from a tool as well.</summary>
internal sealed class RingDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    private const string None = "none", Own = "own", Off = "off", On = "on", Adventurous = "adventurous", Tactical = "tactical", Open = "open", Shut = "shut";

    private RingScene? Ring => stage().Scene as RingScene;
    private static DebugCommandResult NotThere => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "This is for the scene ring: scene.start ring.");

    /// <summary>What the enemies can be drawn as. The fight is the same with either, so one can be held against the other.</summary>
    private const string People = "people", Boxes = "boxes";

    /// <summary>The sliders as they are now.</summary>
    internal TunablesPage Sliders()
    {
        if (Ring is not { Values: var values } ring) return new("The ring", []) { Notice = "Start the scene ring first." };
        IEnumerable<Dial> now = RingValues.All.Where(dial => (dial.Owner == values.Who || !RingValues.Everybody.Contains(dial.Owner)) && !RingValues.Chosen(dial));
        FoeValues foe = values.Foe;
        return new("The ring",
            [.. now.GroupBy(dial => dial.Group).Select((group, i) => new TunableGroup($"group-{i}", group.Key, [.. group.Select(dial =>
                new Tunable(new TunableControl(dial.Id, dial.Says, dial.Switch ? TunableKind.Toggle : TunableKind.Slider, dial.Least, dial.Most, dial.Step, values[dial]), value => values.Set(dial, value)))]))])
        {
            Choosers =
            [
                // These four belong together, for whoever tries out enemies that answer.
                new(RingValues.Answering, "They answer to what you do", values.Minds ? On : Off, [Off, On]),
                new(RingValues.OverHeads, "Reasons over his head", values.Reasons ? On : Off, [Off, On]),
                new(RingValues.WithHearts, "They can lose heart", values.Courage ? On : Off, [Off, On]),
                new(RingValues.OpenGate, "The gate behind them", values.GateIsOpen ? Open : Shut, [Open, Shut]),
                new("enemy", "Enemy", values.Who, RingValues.Everybody),
                new("fights", "He fights", values.Tactical ? Tactical : Adventurous, [Adventurous, Tactical]),
                new("second", "A second one", values.Second, RingValues.Seconds),
                new("other", "That one is", values.Other, RingValues.Others),
                new("third", "A third one", values.Third, RingValues.Seconds),
                new("thirdIs", "He is", values.ThirdIs, RingValues.Others),
                new("looks", "They are drawn as", ring.InBoxes ? Boxes : People, [People, Boxes]),
                new("pressure", "How much comes at you", values.PressureLike, [.. RingValues.Pressures.Keys, Own]),
                new("hands", "Your hands", values.Hands, RingValues.InHand),
                new("exercise", "Ten blows", ring.Doing is { Over: false } now10 ? now10.Name : Exercise.None, [Exercise.None, .. Exercise.All.Keys]),
                new("counts", "What counts", values.Way, [.. RingValues.Ways.Keys]),
                new("turning", "He turns", values.TurnsLike, [.. RingValues.Turnings.Keys, Own]),
                new("guard", "Your guard", values.GuardsLike, [RingValues.AsThePage, RingValues.AsBefore, RingValues.AsDagger, Own]),
                new("camera", "Eyes and pace", values.Camera, [.. RingValues.Cameras.Keys]),
                new("values", "Load values", None, [None, "first guesses", .. ring.Store.Named.Select(one => one.Key)]),
            ],
            Notice = string.Join(' ', ((string[])[values.Minds ? LookFor(foe) : "", values.Courage ? LookForHeart(foe, values) : "", foe.Holds > foe.Hold + .001f ? $"His arm stays back for {foe.Holds:0.00} s, and not {foe.Hold:0.00}, or you would have less than {foe.Leaves:0.00} s to get away." : ""]).Where(static one => one.Length > 0)),
        };
    }

    /// <summary>What to look for in an enemy who answers to what you do.</summary>
    private static string LookFor(FoeValues foe) => foe.Kind.Shoots ? "One who shoots doesn't answer to you yet." : foe.Kind.Name switch
    {
        RingValues.Rat => "Look for: it goes back when you draw back your arm, but not every time, and bites while your arm comes back.",
        RingValues.Mage => "Look for: a beam against your guard, which you can step out of, a quick bolt when you come nearer, and a fireball when you stand still far away.",
        RingValues.Giant => "It stands in for a big animal. Look for: it stamps when you stand in front of it, sweeps when you are at its side, and runs at you from afar. Your arm means nothing to it.",
        _ => "Look for: he goes round your guard, meets a hard blow with his guard or a step back, thrusts when you step in, and strikes while your arm comes back.",
    } + $" He needs {foe.Thinks.Sees:0.00} s to see what you do.";

    /// <summary>What to look for in an enemy who can lose heart.</summary>
    private static string LookForHeart(FoeValues foe, RingValues values) => foe.Kind.Name switch
    {
        RingValues.Giant => "It has no fear at all.",
        RingValues.Rat => "Look for: a rat that wavers crouches and keeps further off. Then it runs, and in a corner it bites. No animal yields.",
        _ => "Look for: once he wavers his weight is on the foot behind him, his blade shakes, and he keeps further off and strikes less often. Only then does he run"
            + (foe.Heart.Yields > 0 ? values.GateIsOpen ? ", or yield if he can't get to the gate. " : " from you, and yield once he can't get any further. " : ". ")
            + "One who kneels gets up and leaves when you go away. Your blow goes past him, unless you aim at him.",
    } + " Nobody gets up again once he is down. The next fight begins when nobody is left.";

    /// <summary>One of the choices above the sliders. Returns why not, or null.</summary>
    internal string? Choose(string what, string value)
    {
        if (Ring is not { Values: var values } ring) return "This is for the scene ring.";
        switch (what)
        {
            case RingValues.Answering or RingValues.OverHeads or RingValues.WithHearts:
                if (value is not (On or Off)) return $"It is {On} or {Off}, and not '{value}'.";
                values.Switch(what, value == On);
                return null;
            case RingValues.OpenGate:
                if (value is not (Open or Shut)) return $"It is {Open} or {Shut}, and not '{value}'.";
                values.Switch(what, value == Open);
                return null;
            case "fights":
                if (value is not (Adventurous or Tactical)) return $"Nobody fights in the way '{value}'.";
                values.Switch(RingValues.InATacticalWay, value == Tactical);
                return null;
            case "enemy": return values.Choose(value) ? null : $"There is no enemy '{value}'.";
            case "second": return values.Joined(value) ? null : $"There is no place '{value}'.";
            case "other": return values.JoinedBy(value) ? null : $"There is no enemy '{value}'.";
            case "third": return values.Thirds(value) ? null : $"There is no place '{value}'.";
            case "thirdIs": return values.ThirdBy(value) ? null : $"There is no enemy '{value}'.";
            case "looks":
                if (value is not (People or Boxes)) return $"Nobody is drawn as '{value}'.";
                ring.InBoxes = value == Boxes;
                return null;
            case "pressure":
                if (RingValues.Pressures.TryGetValue(value, out PressureValues? much)) values.Press(much);
                else if (value != Own) return $"There is no set '{value}'.";
                return null;
            case "hands": return values.Takes(value) ? null : $"You can't have '{value}' in your hands.";
            case "counts": return values.Count(value) ? null : $"There is no way '{value}'.";
            case "exercise":
                if (value != Exercise.None && !Exercise.All.ContainsKey(value)) return $"There is no exercise '{value}'.";
                ring.Doing = value == Exercise.None ? null : new(value);
                return null;
            case "turning":
                if (RingValues.Turnings.TryGetValue(value, out TurnValues like)) values.Turn(like);
                else if (value != Own) return $"There is no turning '{value}'.";
                return null;
            case "guard":
                if (value is RingValues.AsThePage or RingValues.AsBefore or RingValues.AsDagger) values.Guards(value);
                else if (value != Own) return $"There is no guard '{value}'.";
                return null;
            case "camera":
                if (value == values.Camera) return null;
                if (!values.Look(value)) return $"There is no camera '{value}'.";
                // Another body is only given to somebody who begins anew. The values are kept.
                stage().Reset();
                return null;
            case "values":
                if (value == "first guesses") values.Reset();
                else if (ring.Store.Named[value] is JsonObject all) Take(ring, all);
                else if (value != None) return $"No values are saved as '{value}'.";
                return null;
            default: return $"There is no choice '{what}'.";
        }
    }

    private void Take(RingScene ring, JsonObject all)
    {
        string camera = ring.Values.Camera;
        ring.Values.Take(all);
        if (ring.Values.Camera != camera) stage().Reset();
    }

    [DebugCommand("ring.save", Description = "Save all the ring's values under a name, in one word. What had that name before is replaced.")]
    public DebugCommandResult Save(string name)
    {
        if (Ring is not { } ring) return NotThere;
        if (name is None or "" || name.Length > 40) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give them a name of up to 40 letters.");
        ring.Store.SaveAs(name, ring.Values.Write());
        return DebugCommandResult.Success($"Saved as {name}{(ring.Store.Lasts ? "" : ", but only until the scene ends: this game has nowhere to save in")}.");
    }

    [DebugCommand("ring.sliders", Description = "Says that the mouse is with the sliders now, 'on', or in the game again, 'off'. The world waits meanwhile if the values have it so.")]
    public DebugCommandResult AtSliders(string on)
    {
        if (Ring is not { } ring) return NotThere;
        ring.AtSliders = on == "on";
        return DebugCommandResult.Success(ring.AtSliders ? "The mouse is with the sliders." : "The mouse is in the game.");
    }

    [DebugCommand("ring.values", Description = "All values as they are now, as JSON for a game to take over.")]
    public DebugCommandResult Values() => Ring is { } ring ? DebugCommandResult.Success(ring.Values.Write().ToJsonString(RingStore.Readable)) : NotThere;

    [DebugCommand("ring.saved", Description = "Everything that was saved under a name, as JSON.")]
    public DebugCommandResult Saved() => Ring is { } ring ? DebugCommandResult.Success(ring.Store.Named.ToJsonString(RingStore.Readable)) : NotThere;

    [DebugCommand("ring.made-up", Description = "Has a made-up player go through a hundred of each blow of the enemy that is chosen, with the values as they are now, and says how many hit it.")]
    public DebugCommandResult MadeUpPlayer()
    {
        if (Ring is not { Values: var values }) return NotThere;
        // From a shot there is nothing to learn by its reach, and no guard stops it.
        string blows = values.Foe.Kind.Shoots ? "" : $"{MadeUp.Say(MadeUp.All(values))}\n{MadeUp.Say(MadeUp.Guards(values))}\n";
        return DebugCommandResult.Success($"{blows}{MadeUp.Say([.. MadeUp.Does.SelectMany(moves => MadeUp.Looking(values, moves))])}");
    }

    [DebugCommand("ring.exercises", Description = "Every blow of the exercises done so far, with what you were asked to do, what came of it, and whether you said it was wrong, as JSON.")]
    public DebugCommandResult Exercises() => Ring is { } ring ? DebugCommandResult.Success(ring.Store.Done.ToJsonString(RingStore.Readable)) : NotThere;

    [DebugCommand("ring.wrong", Description = "Every blow that somebody said was wrong, with what counted and all the values, as JSON.")]
    public DebugCommandResult Wrong() => Ring is { } ring ? DebugCommandResult.Success(ring.Store.WrongOnes.ToJsonString(RingStore.Readable)) : NotThere;

    [DebugCommand("ring.pose", Description = "Deterministically step the live Ring to a first-person combat pose and pause for visual inspection (idle, slash-rl-windup, slash-rl-strike, slash-rl-finish, slash-lr-strike, overhead-windup, overhead-strike, guard, guard-jolt, open, boxes, empty, or resume).")]
    public DebugCommandResult Pose(string state)
    {
        if (Ring is not { } ring) return NotThere;
        Stage current = stage();
        if (state == "resume")
        {
            current.Paused = false;
            return DebugCommandResult.Success("Resumed the ring.");
        }

        // Start from a clean idle sword state so every pose is reproducible independent of prior frames.
        ring.InBoxes = state == "boxes";
        ring.Values.Takes(state == "empty" ? RingValues.Empty : RingValues.WithSword);
        ring.Fight.Yours.Asks(false);
        void Advance(int steps, float dt = 1f / 60f)
        {
            for (int i = 0; i < steps; i++)
            {
                ring.Step(dt, current.Player.Feet);
                ring.Publish();
            }
        }

        // Let any prior strike/open/guard finish cleanly before posing.
        for (int i = 0; i < 120 && (ring.Fight.Yours.Strikes || ring.Fight.Yours.IsOpen || ring.Fight.Yours.Height > 0f); i++)
            Advance(1);

        switch (state)
        {
            case "idle" or "boxes" or "empty":
                Advance(2);
                break;
            case "slash-rl-windup":
                EnsureBlow(ring, Blow.FromRight, hard: false, Advance);
                Advance(5);
                break;
            case "slash-rl-strike":
                EnsureBlow(ring, Blow.FromRight, hard: false, Advance);
                while (ring.Fight.Yours.DrawsBack && ring.Fight.Yours.Over < 0.92f) Advance(1);
                break;
            case "slash-rl-finish":
                EnsureBlow(ring, Blow.FromRight, hard: false, Advance);
                while (ring.Fight.Yours.DrawsBack) Advance(1);
                Advance(6);
                break;
            case "slash-lr-strike":
                EnsureBlow(ring, Blow.FromLeft, hard: false, Advance);
                while (ring.Fight.Yours.DrawsBack && ring.Fight.Yours.Over < 0.92f) Advance(1);
                break;
            case "overhead-windup":
                EnsureBlow(ring, Blow.Above, hard: true, Advance);
                Advance(10);
                break;
            case "overhead-strike":
                EnsureBlow(ring, Blow.Above, hard: true, Advance);
                while (ring.Fight.Yours.DrawsBack && ring.Fight.Yours.Over < 0.95f) Advance(1);
                break;
            case "guard":
                ring.Fight.Yours.Asks(true);
                Advance(25);
                break;
            case "guard-jolt":
                ring.Fight.Yours.Asks(true);
                Advance(25);
                ring.Fight.Yours.SeemsCaught();
                Advance(3);
                break;
            case "open":
                ring.Fight.Yours.TurnedAside(0.6f);
                Advance(4);
                break;
            default:
                return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments,
                    $"Unknown pose '{state}'. Use idle, slash-rl-windup, slash-rl-strike, slash-rl-finish, slash-lr-strike, overhead-windup, overhead-strike, guard, guard-jolt, open, boxes, empty, or resume.");
        }

        current.Paused = true;
        return DebugCommandResult.Success(new JsonObject
        {
            ["pose"] = state,
            ["shown"] = ring.FirstPersonHand.WasShown,
            ["clip"] = ring.FirstPersonHand.LastFrame.Clip,
            ["time"] = Math.Round(ring.FirstPersonHand.LastFrame.Time, 3),
            ["youDo"] = $"{ring.Fight.Yours.Is}",
            ["blow"] = $"{ring.Fight.Yours.Blow}",
            ["guard"] = $"{ring.Fight.Yours.GuardIs}",
            ["guardHeight"] = Math.Round(ring.Fight.Yours.Height, 3),
            ["isOpen"] = ring.Fight.Yours.IsOpen,
        }.ToJsonString());

        static void EnsureBlow(RingScene ring, Blow target, bool hard, Action<int, float> advance)
        {
            if (!hard && ring.Fight.Yours.Blow == target)
            {
                // Alternating light blows flip FromRight <-> FromLeft; advance one throwaway strike to land on target.
                ring.Fight.Strike(hard: false);
                while (ring.Fight.Yours.Strikes) advance(1, 1f / 60f);
            }
            ring.Fight.Strike(hard);
        }
    }

    [DebugCommand("ring.foe-pose", Description = "Pose the Ring foe in a named cast/body frame at a deterministic third-person combat state (above-apex, from-right, thrust, guard, ready, or resume).")]
    public DebugCommandResult FoePose(string who, string state = "above-apex")
    {
        if (Ring is not { } ring) return NotThere;
        Stage current = stage();
        if (string.Equals(who, "resume", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "resume", StringComparison.OrdinalIgnoreCase))
        {
            ring.FoeBody = null;
            ring.Fight.Only = null;
            current.Paused = false;
            return DebugCommandResult.Success("Resumed the ring.");
        }

        string? resolved = ResolveCast(who);
        if (resolved is null)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown body or cast '{who}'. Use default, man/Finn, keeper/Bram, woman/Cora, maid/Ada, or another cast name.");

        ring.InBoxes = false;
        ring.Values.Choose(RingValues.Sword);
        ring.FoeBody = resolved.Length == 0 ? null : resolved;
        ring.Fight.Only = state switch
        {
            "above-apex" => Blow.Above,
            "from-right" => Blow.FromRight,
            "thrust" => Blow.Thrust,
            _ => null,
        };
        if (state == "guard")
        {
            Dial? guardOften = RingValues.All.FirstOrDefault(d => d.Id == $"{RingValues.Sword}.guard.often");
            if (guardOften is not null) ring.Values.Set(guardOften, 1f);
        }
        ring.Fight.Begin(new(0, 0, -ring.Values.Foe.Threatens), current.Player.Feet);
        Fighter foe = ring.Fight.Foes[0];

        bool Reached() => state switch
        {
            "above-apex" => foe.UnderWay is { Blow: Blow.Above } && foe.Holds,
            "from-right" => foe.UnderWay is { Blow: Blow.FromRight } && foe.Holds,
            "thrust" => foe.UnderWay is { Blow: Blow.Thrust } && foe.Holds,
            "guard" => foe.Is == DoingIs.Guard && foe.GuardUp > 0.95f,
            "ready" => foe.Is == DoingIs.Free,
            _ => false,
        };

        if (state is not ("above-apex" or "from-right" or "thrust" or "guard" or "ready"))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown foe pose '{state}'. Use above-apex, from-right, thrust, guard, ready, or resume.");

        const float dt = 1f / 60f;
        for (int step = 0; step < 60 * 12 && !Reached(); step++)
        {
            ring.Step(dt, current.Player.Feet);
            ring.Publish();
        }
        // Publish once more at the target pose so animation layers/IK reflect the settled frame.
        ring.Publish();
        if (!Reached())
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Could not reach foe pose '{state}' for '{who}'.");

        current.Paused = true;
        string activeWho = ring.FoeBody ?? $"enemy-{foe.Kind.Name}";
        float reach = ring.Bodies.ReachOf(activeWho) ?? 0f;
        float scale = ring.Bodies.ReachScaleOf(activeWho);
        Vector3 hand = foe.ArmDrawn().Hand * scale;
        Vector3 gripWorld = foe.Feet + Vector3.Transform(new Vector3(hand.X, hand.Y, -hand.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -foe.Yaw));
        return DebugCommandResult.Success(new JsonObject
        {
            ["who"] = activeWho,
            ["pose"] = state,
            ["reachM"] = Math.Round(reach, 3),
            ["reachScale"] = Math.Round(scale, 4),
            ["feet"] = new JsonArray(Math.Round(foe.Feet.X, 3), Math.Round(foe.Feet.Y, 3), Math.Round(foe.Feet.Z, 3)),
            ["yaw"] = Math.Round(foe.Yaw, 4),
            ["handLocal"] = new JsonArray(Math.Round(hand.X, 3), Math.Round(hand.Y, 3), Math.Round(hand.Z, 3)),
            ["gripWorld"] = new JsonArray(Math.Round(gripWorld.X, 3), Math.Round(gripWorld.Y, 3), Math.Round(gripWorld.Z, 3)),
        }.ToJsonString());

        string? ResolveCast(string name)
        {
            if (string.Equals(name, "default", StringComparison.OrdinalIgnoreCase)) return "";
            // Prefer exact motion-bank body IDs (e.g. "woman", "maid", "keeper", "man") over cast aliases like "keeper" -> "weaver".
            foreach ((string cast, string body) in ring.Bodies.Table.People)
                if (string.Equals(body, name, StringComparison.OrdinalIgnoreCase)) return cast;
            if (ring.Bodies.ReachOf(name) is not null) return name;
            return null;
        }
    }
}
