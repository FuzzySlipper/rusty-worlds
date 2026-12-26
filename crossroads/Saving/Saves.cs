using System.Text.Json;
using Crossroads.Scenes;
using RustyWorlds.Playing;
using RustyWorlds.Saving;

namespace Crossroads.Saving;

/// <summary>One saved game.</summary>
/// <param name="Slot">Which slot it is in.</param>
/// <param name="Scene">The scene, by its name in <see cref="SceneList"/>.</param>
/// <param name="Where">Where in it the player was, if the scene has places.</param>
/// <param name="Reasons">What it was made for.</param>
/// <param name="Played">How long the scene had been played.</param>
/// <param name="Number">Goes up by one with every save, so that the oldest is known also when somebody has set the clock.</param>
/// <param name="At">When it was made, or null where that means nothing.</param>
/// <param name="Seen">What the player had seen.</param>
/// <param name="Text">What the scene has written of itself.</param>
internal sealed record SavedGame(string Slot, string Scene, string? Where, IReadOnlyList<string> Reasons, double Played, long Number, DateTime? At, SightState Seen, string Text)
{
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    internal byte[] Bytes => JsonSerializer.SerializeToUtf8Bytes(this, Plain);

    /// <summary>Null when it is damaged, or from a version that wrote it in another way. Nobody converts those.</summary>
    internal static SavedGame? Of(byte[]? bytes)
    {
        try
        {
            return bytes is null ? null : JsonSerializer.Deserialize<SavedGame>(bytes, Plain);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal string InWords => $"{Slot}: {Scene}{(Where is null ? "" : $", {Where}")}, {string.Join(", ", Reasons)}, after {(int)Played / 60}:{(int)Played % 60:00} of play{(At is DateTime at ? $", {at.ToLocalTime():d MMM HH:mm}" : "")}";
}

/// <summary>
/// Crossroads' saves: one made by hand, and those it makes by itself. When one of those is due is <see cref="Autosave"/>'s to say. What is
/// in it, and where it goes, is said here (docs/saving.md).
/// </summary>
internal sealed class Saves : IDisposable
{
    internal const string ByHand = "mine";

    /// <summary>What it saves for. A scene adds its own bad moments, and asks for the first four where it has them.</summary>
    internal const string Arriving = "arriving", InOrOut = "going in or out", Resting = "before a rest", SettingOut = "before a journey", Playing = "every two minutes", Quitting = "quitting";

    /// <summary>A game would save every ten minutes. Here somebody wants to see it.</summary>
    internal const double Often = 120, LeastApart = 20;

    private const string Failed = "The game couldn't be saved. What was saved before is still there.";
    // Whether a game that can be saved was begun here and not saved as it was closed. It is written while that still works, and taken back by a save on
    // quitting: on a full disk nobody could write that the last save failed.
    private const string Open = "open";
    private static readonly byte[] yes = [1], no = [0];
    private bool noted;

    private const double ShownFor = 3, FailureShownFor = 10;
    private static readonly AutosaveSlots slots = new("auto", 3);

    private readonly Stage stage;
    private readonly ISaveStore store;
    private readonly List<SavedGame> kept;
    // What is being written, and for whom: another scene may have begun since.
    private (SavedGame Game, Autosave For)? writing;
    private long number;
    private readonly HashSet<string> tried = [];
    private (string Text, double Left) sign = ("", 0);

    internal Saves(Stage stage, ISaveStore store)
    {
        (this.stage, this.store) = (stage, store);
        kept = [.. slots.Names.Append(ByHand).Select(slot => SavedGame.Of(store.Read(slot))).OfType<SavedGame>().OrderBy(game => game.Number)];
        number = kept is [.., SavedGame last] ? last.Number : 0;
        if (store.Read(Open) is [1])
        {
            Lost = $"The game wasn't saved when it was last closed. {(kept is [.., SavedGame newest] ? $"The newest save is {newest.InWords}" : "There is no saved game")}.";
            // Until they go on with a game, for they may not look at once.
            sign = (Lost, double.PositiveInfinity);
        }
        Autosave = Make();
    }

    /// <summary>When the scene now playing saves itself.</summary>
    internal Autosave Autosave { get; private set; }

    /// <summary>The player's switch.</summary>
    internal bool IsOn { get; set; } = true;

    /// <summary>For trying it out: nothing can be written, as on a full disk.</summary>
    internal bool Fails { get; set; }

    /// <summary>That the game wasn't saved when it was closed the last time, by a full disk, a crash or a bad moment, and what there is instead. Null when it was.</summary>
    internal string? Lost { get; }

    /// <summary>Every saved game, the oldest first.</summary>
    internal IReadOnlyList<SavedGame> Kept => kept;

    /// <summary>What the page says of it: that it saves, what for, or that it couldn't.</summary>
    internal string Sign => sign.Text;

    /// <summary>Another scene has begun, or the same one anew or from a save. That counts as saved.</summary>
    internal void Begin() => Autosave = Make();

    /// <summary>It hasn't after all, and the one before goes on.</summary>
    internal void GoBack(Autosave before) => Autosave = before;

    private Autosave Make()
    {
        string scene = stage.Name;
        Autosave autosave = new(LeastApart, () => IsOn && !stage.Meddling.Happened && SceneList.IsSaved(scene));
        foreach (string reason in new[] { Arriving, InOrOut, Resting, SettingOut, Quitting }) autosave.For(reason);
        autosave.Every(Playing, () => Often);
        autosave.NotWhile("a jump or a fall", () => stage.Player.InTheAir);
        // Also what leaves the player free to act, such as their arrow in the air. A walk is lost too, and nobody misses it.
        autosave.NotWhile("something a save would lose", () => stage.Play.UnderWay.Any(line => line != Stage.Walking && !stage.Scene.Keeps(line)));
        // Not whatever holds the world: a pause, a menu and the console do that too, and somebody may well quit from there.
        autosave.NotWhile("ground that is loading", () => stage.Scene.Loads);
        autosave.NotWhile("being beaten", () => stage.Scene.Held is not null);
        stage.Scene.SavesItself(autosave, Before);
        // The first save of a scene takes up to a fifth of a second, and later ones a ten-thousandth. So the first is made here, where a scene begins and
        // nobody walks yet, and thrown away.
        if (SceneList.IsSaved(scene))
        {
            if (tried.Add(scene)) _ = Take(ByHand, []).Bytes;
            if (sign.Text == Lost) sign = ("", 0);
            if (!noted && !Fails)
            {
                store.Note(Open, yes);
                noted = true;
            }
        }
        return autosave;
    }

    /// <summary>Said once an update between two steps. It makes one if one is due, and hears of the one being written. Why that failed, if it is news.</summary>
    internal string? Look()
    {
        string? news = null;
        if (writing is not null && (Fails ? false : store.Written) is bool done) news = Ended(done);
        if (writing is null && Autosave.Look() is { } reasons) Write(reasons);
        return news;
    }

    /// <summary>So many seconds of the player's own time have passed, for the sign that they are shown.</summary>
    internal void Shown(double seconds)
    {
        if (writing is null && sign.Left > 0 && (sign.Left -= seconds) <= 0) sign = ("", 0);
    }

    /// <summary>One is wanted before something that is about to happen, or not at all.</summary>
    private void Before(string reason)
    {
        if (writing is null && Autosave.Now(reason) is { } reasons) Write(reasons);
    }

    /// <summary>The game is about to close. It comes back once everything is written. If the last save can't be made, the player is told when they next begin (<see cref="Lost"/>).</summary>
    internal void Quit()
    {
        // The Engine writes what is under way before it writes this.
        if (writing is { } before) Ended(!Fails && store.Write(before.Game.Slot, before.Game.Bytes));
        // Whoever has switched it off, or ends in a scene that is never saved, misses nothing.
        if (IsOn && !stage.Meddling.Happened && SceneList.IsSaved(stage.Name))
        {
            if (Autosave.Now(Quitting, evenSoSoon: true) is not { } reasons) return;
            SavedGame game = Take(slots.Next(Used), reasons) with { Number = ++number };
            writing = (game, Autosave);
            bool done = !Fails && store.Write(game.Slot, game.Bytes);
            Ended(done);
            if (!done) return;
        }
        if (noted) store.Write(Open, no);
    }

    /// <summary>Saves by hand. Whether it was written.</summary>
    internal bool Save()
    {
        SavedGame game = Take(ByHand, ["by hand"]) with { Number = ++number };
        if (Fails || !store.Write(game.Slot, game.Bytes)) return false;
        Keep(game);
        Autosave.SavedByHand();
        return true;
    }

    internal SavedGame? In(string slot) => kept.Find(game => game.Slot == slot);

    private string[] Used => [.. kept.Select(game => game.Slot)];

    private void Write(IReadOnlyList<string> reasons)
    {
        SavedGame game = Take(slots.Next(Used), reasons) with { Number = ++number };
        writing = (game, Autosave);
        sign = ("Saving", ShownFor);
        if (!Fails) store.Begin(game.Slot, game.Bytes);
    }

    private SavedGame Take(string slot, IReadOnlyList<string> reasons) =>
        new(slot, stage.Name, stage.Scene.Where, reasons, stage.Played, number, store.Lasts ? DateTime.UtcNow : null, stage.Sight.Read(), stage.Scene.Written()!);

    private string? Ended(bool done)
    {
        (SavedGame game, Autosave made) = writing!.Value;
        writing = null;
        if (done)
        {
            Keep(game);
            made.Written();
            sign = ($"Saved: {string.Join(", ", game.Reasons)}", ShownFor);
            return null;
        }
        if (!made.NotWritten())
        {
            sign = ("", 0);
            return null;
        }
        sign = (Failed, FailureShownFor);
        return Failed;
    }

    private void Keep(SavedGame game)
    {
        kept.RemoveAll(one => one.Slot == game.Slot);
        kept.Add(game);
    }

    public void Dispose() => store.Dispose();
}
