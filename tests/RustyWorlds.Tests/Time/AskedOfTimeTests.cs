using System.Text.RegularExpressions;

namespace RustyWorlds.Tests.Time;

/// <summary>
/// Whether time passes is for <see cref="RustyWorlds.Time.PlayTime"/> alone to say (docs/time.md). Whoever else asks what holds the
/// world may refuse something or say why. If they did something in another way instead, the same deed would be another behind a
/// screen than in play.
/// </summary>
public sealed partial class AskedOfTimeTests
{
    /// <summary>Every line in Worlds and Crossroads that asks, by its file, and what it asks for.</summary>
    private static readonly (string File, string Line, string For)[] Asks =
    [
        ("src/RustyWorlds/Handling/Uses.cs", "private Refusal? NoTime(in Use use) =>", "refuses what takes time while none can pass"),
        ("src/RustyWorlds/Playing/Typist.cs", "if (goes && time.HeldBy is string by)", "says why what was typed has ended"),
        ("src/RustyWorlds/Playing/Typist.cs", "Busy = game.Time.BusyWith, HeldBy = game.Time.HeldBy,", "shows it"),
        ("src/RustyWorlds/Playing/PlayConsole.cs", "HeldBy = Inside(() => game.Time.HeldBy)", "shows it"),
        ("src/RustyWorlds/Playing/ConsoleEntry.cs", "public string? HeldBy { get; init; }", "shows it"),
        ("src/RustyWorlds/Playing/Answer.cs", "public string? HeldBy { get; init; }", "shows it"),
        ("src/RustyWorlds/Playing/AnswerWords.cs", "if (now.HeldBy is string held) text.Append(", "shows it"),
        ("src/RustyWorlds/Playing/Observation.cs", "public sealed record ActiveHolds(string? BusyWith, string? HeldBy, IReadOnlyList<string> UnderWay)", "shows it"),
        ("src/RustyWorlds/Playing/Observation.cs", "public bool Any => BusyWith is not null || HeldBy is not null || UnderWay.Count > 0;", "shows it"),
        ("src/RustyWorlds/Playing/AgentSession.cs", "ActiveHolds holds = new(now.Busy, now.HeldBy, [.. game.Time.UnderWay]);", "shows it"),
        ("src/RustyWorlds/Playing/AgentSession.cs", "if (now.HeldBy is string held) return FocusState.Modal(held);", "shows it"),
        ("src/RustyWorlds/Playing/AgentSession.cs", "bool held = now.HeldBy is not null || focus.Mode == InputFocusMode.Modal;", "shows it"),
        ("src/RustyWorlds/Playing/QaOracles.cs", "bool inScreenOrModal = (obs.Focus.Mode is InputFocusMode.Screen or InputFocusMode.Modal || obs.Holds.HeldBy is not null)", "reports a focus softlock"),
        ("src/RustyWorlds/Playing/QaOracles.cs", "string owner = obs.Focus.Screen ?? obs.Holds.HeldBy ?? \"unnamed\";", "reports a focus softlock"),
        ("src/RustyWorlds/Playing/QaOracles.cs", "new[] { obs.Holds.BusyWith, obs.Holds.HeldBy }", "reports a focus softlock"),
        ("src/RustyWorlds.Presentation/WordsPage.cs", "(\"heldBy\", state?.HeldBy is string held ? values.String(held) : values.Null()),", "shows it"),
        ("src/RustyWorlds/Developing/Pace.cs", "return play.HeldFast ?? play.HeldBy;", "shows it"),
        ("src/RustyWorlds/Questing/Quest.cs", "public string? HeldBy { get; internal set; }", "quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quest.cs", "public bool IsHeld => HeldBy is not null;", "quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quest.cs", "internal void ClearHold() => (HeldBy, HeldAt, HeldPlayAt) = (null, null, null);", "quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quest.cs", "public string? HeldBy { get; init; }", "saves quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quests.cs", "if (quest.IsHeld) throw new InvalidOperationException($\"'{quest.Name}' is already held by '{quest.HeldBy}'.\");", "quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quests.cs", "quest.HeldBy = reason;", "quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quests.cs", "if (quest.HeldBy is string heldBy) yield return $\"  held: {heldBy}{(quest.HeldAt is double heldAt ? $\" since {when(heldAt)}\" : \"\")}\";", "shows quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quests.cs", "HeldBy = quest.HeldBy,", "saves quest-scoped prompt hold, not PlayTime"),
        ("src/RustyWorlds/Questing/Quests.cs", "HeldBy = state.HeldBy, HeldAt = state.HeldAt, HeldPlayAt = state.HeldPlayAt,", "restores quest-scoped prompt hold, not PlayTime"),
        ("crossroads/Scenes/Hands.cs", "Held = () => HeldBy(Looking, null), HeldFromPack = () => HeldBy(Looking, Stage.PauseKey)", "refuses"),
        ("crossroads/Scenes/Hands.cs", "string? HeldBy(string but, string? orBut) =>", "refuses"),
        ("crossroads/Scenes/Stage.cs", "string ITypedGame.Everything() =>", "is the mark of how things are"),
        ("crossroads/Scenes/Stage.cs", "{ HeldBy: string by } => $\"The world is held by {by}.\",", "shows it"),
        ("crossroads/Scenes/Stage.cs", "{ PassesFor: string by } =>", "shows it"),
        ("crossroads/Scenes/Stage.cs", "{ Waits: false, WaitsBehind: null } => \"The world runs.\",", "shows it"),
        ("crossroads/Scenes/Stage.cs", "[\"waitsBehind\"] = Play.WaitsBehind,", "shows it"),
        ("crossroads/Scenes/Stage.cs", "[\"heldBy\"] = Play.HeldBy,", "shows it"),
        ("crossroads/Scenes/Stage.cs", "[\"passesFor\"] = Play.PassesFor,", "shows it"),
        ("crossroads/Scenes/Stage.cs", ": Play.HeldFast is string by ? new(RefusalKind.QuestionWaiting,", "refuses to let time pass by hand"),
        ("crossroads/Scenes/Stage.cs", "private string? HeldFrom(IScene scene, PlayTime play) =>", "refuses"),
        ("crossroads/Scenes/Stage.cs", ": Play.HeldBy is string by ? new(RefusalKind.QuestionWaiting,", "refuses to walk"),
        ("crossroads/Village/Hours.cs", "string? ITimeRules.HeldBy => village.Play.HeldBy;", "hands it to the clock"),
        ("crossroads/Village/Hours.cs", "if (village.Play.HeldBy is string held) return $\"Not while {held} holds the world.\";", "refuses a rest"),
        ("crossroads/Wagon/WagonGame.cs", "string? ITimeRules.HeldBy => Play.HeldBy;", "hands it to the clock"),
        ("crossroads/Wagon/WagonScene.cs", "if (Game.Play.HeldBy is string why && why != \"travelling\") return new(RefusalKind.QuestionWaiting,", "refuses road travel while something else holds the world"),
        ("crossroads/Field/FieldGame.cs", "string? ITimeRules.HeldBy => play?.HeldBy;", "hands it to the clock"),
        ("crossroads/Field/FieldScene.cs", "private Refusal? RefuseWhenPaused() => play.HeldBy is string why && why != \"travelling\" ? new Refusal(RefusalKind.QuestionWaiting,", "refuses open-ground travel while something else holds the world"),
        ("crossroads/Towns/TownLife.cs", "string? ITimeRules.HeldBy => play?.HeldBy;", "hands it to the clock"),
        ("crossroads/Border/BorderFight.cs", "string? ITimeRules.HeldBy", "tells the clock that the ground isn't ready, in a trial without play time of its own"),
        ("crossroads/Skirmish/Skirmish.cs", "string? ITimeRules.HeldBy", "tells the clock that the ground isn't ready, in a trial without play time of its own"),
    ];

    [Fact]
    public void Nobody_else_asks_what_holds_the_world_but_to_refuse_something_or_to_say_so()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "docs", "time.md"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("The repository isn't here.");
        HashSet<(string, string, string)> found = [];
        List<string> others = [];
        foreach (string folder in (string[])["src", "crossroads", "words"])
            foreach (string path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                string file = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (file.Contains("/obj/") || file.Contains("/bin/") || file.StartsWith("src/RustyWorlds/Time/", StringComparison.Ordinal)) continue;
                int number = 0;
                foreach (string line in File.ReadLines(path))
                {
                    number++;
                    if (line.TrimStart().StartsWith("//", StringComparison.Ordinal) || !WhatHoldsIt().IsMatch(line)) continue;
                    if (Asks.FirstOrDefault(ask => ask.File == file && line.Contains(ask.Line, StringComparison.Ordinal)) is { File: not null } known) found.Add(known);
                    else others.Add($"{file}:{number}: {line.Trim()}");
                }
            }
        Assert.True(others.Count == 0, "These ask what holds the world. If they only refuse something or say so, add them to the list here. "
            + $"If they do something in another way, that belongs in PlayTime (docs/time.md).\n{string.Join('\n', others)}");
        Assert.Empty(Asks.Except(found));
    }

    [GeneratedRegex(@"\b(HeldBy|HeldFast|PassesFor|WaitsBehind)\b")]
    private static partial Regex WhatHoldsIt();
}
