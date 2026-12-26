using System.Numerics;
using Rusty.Engine.Input;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Reading;

namespace Crossroads.Scenes;

/// <summary>
/// The journal in the player's hands, in a scene that has one: what the keys and the stick do with it while it is open, also with a book on a
/// table, which opens in the same way.
/// </summary>
internal sealed class Notebook
{
    /// <summary>The journal as time has it (<see cref="Stage.BehindJournal"/>), and as the player is told what has the keys. The action opens it, or puts it away.</summary>
    internal const string TheJournal = "your journal", OpenAction = "open-journal";

    private readonly PlayerControls controls;
    private readonly HeldWay way;
    // Why they came no further in the direction they went, until it is told.
    private Refusal? stopped;

    internal Notebook(Journal journal, PlayerControls controls)
    {
        this.controls = controls;
        View = new(journal);
        way = new HeldWay(Go);
    }

    internal JournalView View { get; }
    internal bool IsOpen => View.IsOpen;

    /// <summary>Whether they write without a keyboard before them, and choose one letter after another.</summary>
    private bool Letters => View.IsWriting && controls.OnController;

    /// <summary>What they have open, of the places that have keys of their own, or null when it is shut.</summary>
    internal string? Place => !IsOpen ? null : Letters ? Keys.Lettering : Keys.OnJournal;

    /// <summary>One of the player's actions began or ended. True when it is for the journal, and then for nothing else.</summary>
    internal bool Press(ActionEvent one, out Refusal? refused)
    {
        refused = null;
        bool down = one.Edge == ActionEdge.Pressed;
        if (Hands.WayOf(one.Action) is (int right, int below))
        {
            if (!down) way.Release(right, below);
            else if (IsOpen) way.Press(right, below);
            (refused, stopped) = (stopped, null);
            return down && IsOpen;
        }
        if (!IsOpen || !down) return false;
        if (one.Action == Keys.Close) View.Back();
        else if (Letters)
        {
            if (one.Action == Keys.PickUp) View.Press();
            else if (one.Action == Keys.LetterBack) View.Type(LetterPad.Back(View.Draft));
            else if (one.Action == Keys.LetterSpace) View.Type(View.Draft + " ");
            else if (one.Action == Keys.KeepNote) refused = View.Keep();
            else return false;
        }
        // Whoever has a keyboard types on the page, and what they type is no key here.
        else if (View.IsWriting) return true;
        else if (one.Action == Keys.PickUp) refused = View.Text is null ? View.Enter() : View.Turn(1);
        else if (one.Action == Keys.NewNote) refused = View.Write();
        else if (one.Action == Keys.ChangeNote) refused = View.Change();
        else if (one.Action == Keys.Fewer) refused = View.Shift(-1);
        else if (one.Action == Keys.More) refused = View.Shift(1);
        else if (one.Action == Keys.TakeOff) refused = View.TakeOut();
        else if (one.Action == Keys.JournalAway) View.Close();
        else return false;
        return true;
    }

    /// <summary>The stick for walking does with what is open what the cross does at first.</summary>
    internal void Push(Vector2 by) => way.Push(by, IsOpen);

    /// <summary>Told at every update, since a direction that is held goes on.</summary>
    internal Refusal? Hold(float seconds)
    {
        if (IsOpen) way.Step(seconds);
        else way.Stop();
        Refusal? why = stopped;
        stopped = null;
        return why;
    }

    /// <summary>Forgets what is held, because the keys belong to something else.</summary>
    internal void LetGo() => way.Stop();

    /// <summary>One line or letter further, or a page. Whoever holds the key stops at the last page and isn't told.</summary>
    private void Go(int right, int down, bool goesOn)
    {
        if (Letters) View.Letters.Move(right, down);
        else if (View.IsWriting) return;
        else if (View.Text is null) View.Go(down);
        else if (View.Turn(right + down) is Refusal last && !goesOn) stopped = last;
    }

    /// <summary>What the keys do with it, by the names they have now.</summary>
    internal string KeysHelp
    {
        get
        {
            if (Letters) return $"The stick: another letter. {Key(Keys.PickUp)}: take it. {Key(Keys.LetterSpace)}: a space. {Key(Keys.LetterBack)}: take one back. {Key(Keys.KeepNote)}: keep the note. {Key(Keys.Close)}: never mind.";
            // They type it on the page, and there those two keys are always the same.
            if (View.IsWriting) return "Type your note. Ctrl and Enter: keep it. Esc: never mind, and what you have written stays here until you go on with it.";
            string close = $"{Key(Keys.Close)}: ";
            if (View.Text is not null)
                return $"{(View.PageCount > 1 ? $"{Key(Keys.ToLeft)}, {Key(Keys.ToRight)}: another page. " : "")}{(View.IsOwn ? $"{Key(Keys.ChangeNote)}: write in it. " : "")}{close}{(View.IsFromList ? "back to your journal." : "put it away.")}";
            string note = View.Line?.Note is null ? "" : $"{Key(Keys.ChangeNote)}: write in it. {Key(Keys.Fewer)}, {Key(Keys.More)}: put it further up, down. ";
            string goes = View.Line is { Note: null, Mark: null } or null ? "" : $"{Key(Keys.TakeOff)}: take it out. ";
            return $"{(View.Lines.Count > 1 ? $"{Key(Keys.LineUp)}, {Key(Keys.LineDown)}: another. " : "")}{(View.Line is { Mark: null } ? $"{Key(Keys.PickUp)}: read it. " : "")}{note}{goes}{Key(Keys.NewNote)}: a new note. {close}put it away.";

            string Key(InputAction action) => KeyHelp.Name(controls, action) is { Length: > 0 } key ? key : "no key";
        }
    }
}
