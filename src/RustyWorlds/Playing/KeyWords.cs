using System.Text;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace RustyWorlds.Playing;

/// <summary>
/// The player's keys by typing: which they are, and giving an action another one, as the Engine's options menu does and with the
/// same limits. A typed game has no keys of its own to press, but a player has only one set of them, however they play.
/// <para>Keys have the Engine's names here, without the word that says it is a key: "t", "1", "up", "space", "mouse-primary",
/// "wheel-up", "button-3".</para>
/// </summary>
internal static class KeyWords
{
    internal const string Name = "keys";
    private const string Reset = "reset", Others = "others", Also = "also", Not = "not", Take = "take", Swap = "swap", Hold = "hold", Switch = "switch";

    /// <summary>What the Engine puts before the name of a key, which nobody would type.</summary>
    private static readonly string[] left = ["key-", "digit-", "arrow-"];

    internal static readonly Command Command = new($"{Name} [action] [key]",
        "Tells which keys and buttons do what, or gives something another key: 'keys jump t'. 'keys jump also t' gives it a second one, 'keys jump not t' takes it away, "
        + "and 'keys jump reset' brings back what the game began with, as 'keys reset' does for everything. When something else has that key, say 'take' or 'swap' after it, or 'others' after 'reset'. "
        + "Some things can be held or switched on and off, as you like: 'keys crouch hold', 'keys crouch switch'. The buttons of a controller are button-0 to button-15.");

    /// <summary>The keys of these actions, as they are typed.</summary>
    internal static IReadOnlyList<string> Of(PlayerControls controls, IEnumerable<InputAction> actions)
    {
        string[] names = [.. actions.Select(action => action.Name)];
        return names.Length == 0 ? [] : [.. controls.All.ToArray().Where(one => names.Contains(one.Name)).SelectMany(Of)];
    }

    /// <summary>Does what a line asks that begins with "keys".</summary>
    internal static Answer Do(Answer answer, PlayerControls controls, string[] words)
    {
        PlayerActionEntry[] before = controls.All.ToArray();
        if (words.Length == 1) return answer with { Commands = [.. before.Select(Line)] };
        if (words.Length == 2 && Is(words[1], Reset))
        {
            controls.ResetAllKeys();
            return Changed("Everything has the keys the game began with.");
        }
        int at = Array.FindIndex(before, one => Is(one.Name, words[1]));
        if (at < 0) return Refuse($"There is nothing called '{words[1]}' that has a key.", [.. before.Select(one => $"{Name} {one.Name}")]);
        string action = before[at].Name, refusal = "";
        string[] rest = words[2..];
        if (rest.Length == 0) return answer with { Commands = [Line(before[at])] };
        bool others = rest.Length == 2 && Is(rest[0], Reset) && Is(rest[1], Others);
        if (others || rest.Length == 1 && Is(rest[0], Reset))
        {
            // Something else may have one of them by now, which then has to go back as well.
            if (!controls.TryResetKeys(action, out refusal, others)) return Refuse(refusal, others ? [] : [$"{Name} {action} {Reset} {Others}"]);
        }
        else if (rest.Length == 1 && (Is(rest[0], Hold) || Is(rest[0], Switch)))
        {
            if (!controls.TrySwitch(action, Is(rest[0], Switch), out refusal)) return Refuse(refusal, []);
            return Said(Is(rest[0], Switch) ? $"You press it once for {action} and once more to end that." : $"You hold it for {action}.");
        }
        else
        {
            bool also = Is(rest[0], Also), not = Is(rest[0], Not);
            if (also || not) rest = rest[1..];
            PlayerBindingClash clash = rest.Length < 2 || not ? default : Is(rest[^1], Take) ? PlayerBindingClash.Take : Is(rest[^1], Swap) ? PlayerBindingClash.Swap : default;
            if (clash != default) rest = rest[..^1];
            if (Meant(string.Join('-', rest)) is not string key) return Refuse($"There is no key '{string.Join(' ', rest)}'.", [$"{Name} {action} t", $"{Name} {action} space", $"{Name} {action} mouse-back", $"{Name} {action} button-3"]);
            if (also && IsButton(key)) return Refuse("Everything has one button of a controller, and no second.", [$"{Name} {action} {Typed(key)}"]);
            if (not)
            {
                if (!Of(before[at]).Contains(Typed(key))) return Refuse($"{action} doesn't have {Typed(key)}.", [$"{Name} {action}"]);
                if (!controls.TryUnbind(action, key, out refusal)) return Refuse(refusal, []);
            }
            else if (!controls.TryBind(action, key, clash, out refusal, also ? 1u : 0u))
            {
                string again = $"{Name} {action} {(also ? $"{Also} " : "")}{Typed(key)}";
                // Not everything can be swapped, but what can't be can still be taken.
                return Refuse(refusal, !Holds(key) || clash == PlayerBindingClash.Take ? [] : clash == PlayerBindingClash.Swap ? [$"{again} {Take}"] : [$"{again} {Take}", $"{again} {Swap}"]);
            }
        }
        return Changed($"{action} has the same keys as before.");

        Answer Refuse(string why, string[] meant) => answer with { Refused = new Refusal(RefusalKind.AgainstTheRules, why.EndsWith('.') ? why : $"{why}.") { Meant = meant } };

        bool Holds(string key) => Array.Exists(before, one => one.Name != action && Of(one).Contains(Typed(key)));

        // What another action lost by it, they are told as well.
        Answer Changed(string otherwise)
        {
            StringBuilder came = new();
            PlayerActionEntry[] after = controls.All.ToArray();
            for (int i = 0; i < after.Length; i++)
                if (after[i].Controls != before[i].Controls) came.Append(came.Length > 0 ? " " : "").Append(after[i].Name).Append(" has ").Append(Of(after[i]) is { Length: > 0 } keys ? string.Join(", ", keys) : "no key").Append(" now.");
            return Said(came.Length > 0 ? came.ToString() : otherwise);
        }

        // The world is as it was, so nothing more is said of it.
        Answer Said(string came) => answer with { Came = came, Commands = [] };
    }

    /// <summary>What fits a line that begins with "keys", as somebody types it.</summary>
    internal static IEnumerable<Offer> For(PlayerControls controls, string[] words) =>
        words.Length > 2 ? [new Offer(string.Join(' ', words), $"{Command.Form}: {Command.Says}")]
            : controls.All.ToArray().Where(one => words.Length == 1 || one.Name.StartsWith(words[1], StringComparison.OrdinalIgnoreCase)).Select(one => new Offer($"{Name} {one.Name} ", $"{one.Label}: {(Of(one) is { Length: > 0 } keys ? string.Join(", ", keys) : "no key")}"));

    private static Command Line(PlayerActionEntry one) =>
        new($"{Name} {one.Name}", one.FixedBecause.Length == 0 ? one.Label : $"{one.Label}. It can't be changed: {one.FixedBecause}") { Keys = Of(one) };

    private static string[] Of(PlayerActionEntry one) => [.. one.Controls.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Typed)];

    private static string Typed(string key) => Array.Find(left, before => key.StartsWith(before, StringComparison.Ordinal)) is string word ? key[word.Length..] : key;

    /// <summary>The Engine's name of the key that somebody typed, or null when there is none.</summary>
    private static string? Meant(string typed)
    {
        typed = typed.ToLowerInvariant();
        return Array.Find([typed, .. left.Select(before => before + typed)], Exists);
    }

    private static bool Exists(string key)
    {
        if (key.Length == 0 || !char.IsAsciiLetter(key[0])) return false;
        string name = string.Concat(key.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return key.StartsWith("mouse-", StringComparison.Ordinal) ? Named<PointerButton>(name["Mouse".Length..])
            : key.StartsWith("wheel-", StringComparison.Ordinal) ? Named<WheelDirection>(name["Wheel".Length..])
            : IsButton(key) ? Named<ControllerButton>(name) : Named<KeyboardControl>(name);
    }

    private static bool Named<T>(string name) where T : struct, Enum => name != "None" && Enum.GetNames<T>().Contains(name);
    private static bool IsButton(string key) => key.StartsWith("button-", StringComparison.Ordinal);
    private static bool Is(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
}
