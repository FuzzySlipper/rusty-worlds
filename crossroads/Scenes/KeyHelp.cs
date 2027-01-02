using Rusty.Engine;
using Rusty.Engine.Input;

namespace Crossroads.Scenes;

/// <summary>
/// What the window says of the keys, for what the player has in their hands: the keyboard and the mouse, or a controller. It names
/// the keys as the player has them now, and leaves out what has none, and what means nothing in the scene.
/// </summary>
internal static class KeyHelp
{
    /// <param name="input">The player's keys.</param>
    /// <param name="sticksSwapped">Whether they walk with the right stick.</param>
    /// <param name="hotbar">Whether the scene has a hotbar. In one without, its keys do nothing.</param>
    /// <param name="place">Where the player is (<see cref="Keys"/>). Two things can have the same key, each in a place of its own.</param>
    /// <param name="flies">Whether the view flies about without them, which has some keys of its own.</param>
    /// <param name="stays">Whether it stays by somebody meanwhile.</param>
    internal static string Of(FpsInput input, bool sticksSwapped, bool hotbar, string place, bool flies, bool stays = false)
    {
        PlayerControls controls = input.Controls;
        bool pad = controls.OnController;
        if (stays)
            return Say(
                [pad ? $"The {(sticksSwapped ? "left" : "right")} stick turns round them" : "The mouse turns round them", Does(Keys.FlyFaster, "goes nearer"), Does(Keys.FlySlower, "further off")],
                [Does(Keys.SetDown, "has you stand under the view"), Does(Keys.Fly, "lets go of them and brings the view back to you")],
                [Does(Keys.World, "has the world wait for you or run"), Does(Keys.Pause, "pauses")]);
        if (flies)
            return Say(
                [pad ? $"The {(sticksSwapped ? "right" : "left")} stick flies where you look and the other one looks" : Ways("flies where you look"), Does(input.Jump!, "goes straight up"), Does(input.Crouch!, "straight down")],
                [Does(Keys.FlyFaster, "is faster"), Does(Keys.FlySlower, "slower"), Does(Keys.FlyLevel, "keeps the height, wherever you look")],
                [Does(Keys.SetDown, "has you stand under the view"), Does(Keys.Fly, "brings it back to you")],
                [Does(Keys.World, "has the world wait for you or run"), Does(Keys.Pause, "pauses")]);
        if (pad)
            return Say(
                [$"The {(sticksSwapped ? "right" : "left")} stick walks and the other one looks"],
                [Does(input.Jump!, "jumps"), Does(input.Crouch!, "crouches"), Does(Keys.Use, "uses"), Does(Keys.Pack, "opens your pack"), Does(Keys.Map, "opens your map"), Does(Keys.Travel, "opens overland travel"), Does(Keys.Journal, "opens your journal"), Does(Keys.Strike, "strikes"), Does(Keys.Shoot, "shoots"), Does(Keys.Rest, "rests")],
                OfTheHotbar(),
                [Does(Keys.OneStep, "lets one step pass"), Does(Keys.HalfSecond, "lets half a second pass"), Does(Keys.UntilReady, "until you can act again"), Does(Keys.UntilNews, "until something happens")],
                [Does(Keys.Pause, "pauses"), Does(Keys.World, "has the world wait for you or run"), Does(Keys.Type, "lets you play by typing")],
                [Does(Keys.Fly, "lets the view fly about without you")],
                ["Menu opens the options, where you can change every button"]);
        return Say(
            ["Click to look around", Does(Keys.Choose, "then uses what you point at")],
            [Ways("walks"), Does(input.Jump!, "jumps"), Does(input.Crouch!, "crouches"), "Esc closes what is open, or opens the options where you can change every key"],
            [Does(Keys.World, "has the world wait for you or run"), Does(Keys.Pause, "pauses")],
            [.. OfTheHotbar(), Does(Keys.Map, "opens your map"), Does(Keys.Travel, "opens overland travel"), Does(Keys.Journal, "opens your journal")],
            [Does(Keys.OneStep, "lets one step pass"), Does(Keys.HalfSecond, "half a second"), Does(Keys.UntilReady, "until you can act again"), Does(Keys.UntilNews, "until something happens")],
            [controls.Label(Keys.Type, false) is { Length: > 0 } types ? $"{types}: play by typing" : null],
            [Does(Keys.Fly, "lets the view fly about without you")],
            ["With a controller, look around with its right stick, and its buttons are explained here"]);

        string?[] OfTheHotbar() => [.. hotbar ? (string?[])[Does(Keys.PreviousPlace, "and", Keys.NextPlace, "choose on the hotbar"), Does(Keys.UseChosen, "does what is chosen")] : [], Does(Keys.Commands, "opens your commands")];

        string? Does(InputAction action, string what, InputAction? other = null, string and = "")
        {
            if (action.Sets.Count > 0 && !action.Sets.Contains(flies ? Keys.InFlight : place)) return null;
            string key = controls.Label(action, pad), second = other is null ? "" : controls.Label(other, pad);
            return key.Length == 0 || other is not null && second.Length == 0 ? null : other is null ? $"{key} {what}" : $"{key} {what} {second} {and}";
        }

        string? Ways(string what)
        {
            string[] keys = [.. ((InputAction[])[input.Forward!, input.Left!, input.Back!, input.Right!]).Select(way => controls.Label(way, pad)).Where(key => key.Length > 0)];
            return keys.Length == 0 ? null : $"{string.Join(Array.TrueForAll(keys, key => key.Length == 1) ? "" : ", ", keys)} {what}";
        }
    }

    /// <summary>Which scene this is, and how to begin it again or another.</summary>
    internal static string OfScenes(PlayerControls controls, string now)
    {
        string again = Name(controls, Keys.Restart);
        return Say(
            [$"This is the scene {now}"],
            [Where(controls) is { Length: > 0 } menu ? $"{menu} opens the developer menu, where you can begin another" : null],
            [again.Length == 0 ? null : $"{again} starts this one again"]);
    }

    /// <summary>One short opening line so someone new finds the help and the line to type in.</summary>
    internal static string OpeningLine(PlayerControls controls)
    {
        string menu = Where(controls);
        string types = controls.Label(Keys.Type, false);
        return Say(
            [menu.Length > 0 ? $"{menu} opens the developer menu (help and scenes)" : null],
            [types.Length > 0 ? $"{types} opens the line to type in" : null]);
    }

    /// <summary>The key for the developer menu. The one left of the 1 looks different on every keyboard.</summary>
    private static string Where(PlayerControls controls) => controls.Label(Keys.Developer, false) switch { "`" => "The key left of the 1", string key => key };

    /// <summary>
    /// What the player calls the key for it on what they have in their hands. One that is only on the other says where it is, for a
    /// controller has an X and a Y too. Nothing when they have taken every key from it.
    /// </summary>
    internal static string Name(PlayerControls controls, InputAction action)
    {
        bool pad = controls.OnController;
        if (controls.Label(action, pad) is { Length: > 0 } here) return here;
        if (controls.Label(action, !pad) is not { Length: > 0 } there) return "";
        if (!pad) return $"{there} on the controller";
        // Of the mouse its own name says so.
        return Array.Find(Of(controls, action.Name), key => !key.StartsWith("button-")) is string first && (first.StartsWith("mouse-") || first.StartsWith("wheel-")) ? there : $"{there} on the keyboard";
    }

    /// <summary>The keys an action has now in the words in which a browser names them, without the mouse and the controller.</summary>
    internal static string[] Codes(PlayerControls controls, string action) =>
        [.. Of(controls, action).Where(key => !key.StartsWith("mouse-") && !key.StartsWith("wheel-") && !key.StartsWith("button-"))
            .Select(key => string.Concat(key.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..])))];

    /// <summary>The buttons of the mouse that an action has now.</summary>
    internal static IEnumerable<PointerButton> Buttons(PlayerControls controls, InputAction action) =>
        Of(controls, action.Name).Where(key => key.StartsWith("mouse-")).Select(key => Enum.Parse<PointerButton>(key["mouse-".Length..], ignoreCase: true));

    /// <summary>All the keys an action has now, as the Engine writes them.</summary>
    private static string[] Of(PlayerControls controls, string action)
    {
        foreach (PlayerActionEntry one in controls.All.Span)
            if (one.Name == action) return one.Controls.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [];
    }

    private static string Say(params string?[][] sentences) =>
        string.Join(" ", sentences.Select(parts => string.Join(", ", parts.OfType<string>())).Where(sentence => sentence.Length > 0).Select(sentence => $"{sentence}."));
}
