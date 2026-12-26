using Rusty.Engine;

namespace RustyWorlds.Loading;

/// <summary>Whether the renderer's count stands still, or how that ended.</summary>
public enum Standstill
{
    /// <summary>It hasn't moved for as long as the game has patience.</summary>
    Began,

    /// <summary>It moved again by itself.</summary>
    Moved,

    /// <summary>The player went on without it, or the game called the loading off.</summary>
    Left,
}

/// <summary>That the renderer has stopped getting on with what a scene brought, or that this is over.</summary>
/// <param name="Is">Which of these it is.</param>
/// <param name="Drawn">How far the renderer's count has come (<see cref="ResourcePreparationReadout.CompletedBatch"/>).</param>
/// <param name="Wanted">How far it has to come.</param>
/// <param name="Stood">For how many seconds it hadn't moved.</param>
/// <param name="Waited">For how many seconds the player has waited in all.</param>
/// <param name="Pending">How much the renderer says it still has to prepare.</param>
/// <param name="Failed">How much it says it couldn't prepare.</param>
public sealed record PictureStands(Standstill Is, ulong Drawn, ulong Wanted, double Stood, double Waited, uint Pending, ulong Failed)
{
    /// <summary>All of it in one sentence, for a log.</summary>
    /// <param name="scene">What the scene is called.</param>
    public string InWords(string scene) => Is switch
    {
        Standstill.Began => FormattableString.Invariant($"The loading screen of '{scene}' waits for the Engine to have drawn the scene, and its count has stood at {Drawn} of {Wanted} for {Stood:0.0} s, after {Waited:0.0} s in all, with {Pending} pending and {Failed} failed."),
        Standstill.Moved => FormattableString.Invariant($"The Engine gets on with '{scene}' again: its count had stood for {Stood:0.0} s and is at {Drawn} of {Wanted} now."),
        _ => FormattableString.Invariant($"The loading screen of '{scene}' was left without the Engine's word that the scene is drawn: its count had stood at {Drawn} of {Wanted} for {Stood:0.0} s."),
    };
}

/// <summary>
/// The last step of a <see cref="LoadingScreen"/>: until the renderer has drawn everything that a scene had brought when it was entered. It waits
/// as long as the renderer gets on, however slowly, and never ends by itself before that. If the renderer's count hasn't moved for as long as the
/// game has patience, the picture has mostly stopped as well, and whoever went on would see the scene they came from. So the player isn't just let in:
/// they read what is the matter (<see cref="Trouble"/>) and can choose to go on. It is a fault too, so whoever looks after the game is told.
/// <para>The Engine numbers what is drawn by the call that brought it, and ground and plants are counted only from the call after. So the number
/// is taken at the second look, and once: a scene that brings something new every update would never be drawn otherwise.</para>
/// </summary>
/// <example><code>
/// picture = new(() => engine.Graphics.ReadResourcePreparation(), stands => Console.Error.WriteLine(stands.InWords("parish"))) { Behind = 8 };
///
/// // The last of the steps, with the seconds since the last update:
/// new("The first picture is drawn", picture.Begin, () => picture.Waits(seconds) ? LoadingShare.Unknown with { Trouble = picture.Trouble } : LoadingShare.Over)
///
/// // When the player goes on all the same:
/// if (loading.GoOn()) picture.Leave();
/// </code></example>
public sealed class FirstPicture
{
    // One update after a long halt, as when the machine slept, says little about the renderer. On a machine that is very busy an update can take
    // most of a second, and there the player must not wait many times as long as the game said.
    private const double Longest = 1;

    private readonly Func<ResourcePreparationReadout> prepared;
    private readonly Action<PictureStands> told;
    private readonly double patience = 30;
    private readonly int behind;
    private ResourcePreparationReadout now;
    private ulong? wanted;
    private ulong drawn;
    private bool looked, stands;
    private int since;
    private double stood, waited;

    /// <param name="prepared">What the renderer says, which is <see cref="IGraphicsService.ReadResourcePreparation"/>.</param>
    /// <param name="told">Told once when the count has stood still for too long, and once when that is over.</param>
    public FirstPicture(Func<ResourcePreparationReadout> prepared, Action<PictureStands> told)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(told);
        (this.prepared, this.told) = (prepared, told);
    }

    /// <summary>For how many seconds the count may stand still before it is trouble. With software drawing it has stood for 19 and gone on by itself.</summary>
    public double Patience
    {
        get => patience;
        init => patience = value > 0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "Some patience it needs, and it has to end.");
    }

    /// <summary>How many updates it stays longer once everything is drawn, because what the page says is there sooner than its picture.</summary>
    public int Behind
    {
        get => behind;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            behind = value;
        }
    }

    /// <summary>What the player reads when the count has stood for so many seconds.</summary>
    public Func<int, string> Words { get; init; } = static seconds => $"The picture has been standing still for {seconds} seconds. It can come back after some minutes. If it doesn't, start the game again.";

    /// <summary>What is the matter, for the player, or null while it gets on. The time in it goes on counting.</summary>
    public string? Trouble => stands ? Words((int)stood) : null;

    /// <summary>Said when the scene has been entered and shown.</summary>
    public void Begin()
    {
        Leave();
        (now, wanted, drawn, looked, since, stood, waited) = (default, null, 0, false, 0, 0, 0);
    }

    /// <summary>Said when the player goes on without it, or when nobody waits for it any more.</summary>
    public void Leave() => Ends(Standstill.Left);

    /// <summary>Asked once an update from <see cref="Begin"/> on. True while the picture is waited for.</summary>
    /// <param name="seconds">How long it is since the last update by the clock on the wall, for the world stands still.</param>
    public bool Waits(double seconds)
    {
        if (!looked) return looked = true;
        now = prepared();
        if (wanted is null) (wanted, drawn) = (now.LastBatch, now.CompletedBatch);
        else
        {
            double passed = Math.Clamp(seconds, 0, Longest);
            waited += passed;
            stood += passed;
        }
        if (now.CompletedBatch > drawn)
        {
            Ends(Standstill.Moved);
            (drawn, stood) = (now.CompletedBatch, 0);
        }
        if (now.CompletedBatch >= wanted) return ++since <= behind;
        if (stands || stood < patience) return true;
        stands = true;
        Tell(Standstill.Began);
        return true;
    }

    private void Ends(Standstill how)
    {
        if (!stands) return;
        stands = false;
        Tell(how);
    }

    private void Tell(Standstill what) => told(new(what, now.CompletedBatch, wanted ?? 0, stood, waited, now.PendingResources, now.FailedResources));
}
