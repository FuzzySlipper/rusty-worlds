using Rusty.Engine;

namespace RustyWorlds.Loading;

/// <summary>That the renderer never said it had drawn a scene, and the player went on without its word.</summary>
/// <param name="Drawn">How far the renderer's count had come (<see cref="ResourcePreparationReadout.CompletedBatch"/>).</param>
/// <param name="Wanted">How far it had to come.</param>
/// <param name="Stood">For how many seconds nothing had moved.</param>
/// <param name="Waited">For how many seconds the player had waited in all.</param>
/// <param name="Pending">How much the renderer said it still had to prepare.</param>
/// <param name="Failed">How much it said it couldn't prepare.</param>
public sealed record PictureMissing(ulong Drawn, ulong Wanted, double Stood, double Waited, uint Pending, ulong Failed)
{
    /// <summary>All of it in one sentence, for a log.</summary>
    /// <param name="scene">What the scene is called.</param>
    public string InWords(string scene) => FormattableString.Invariant(
        $"The loading screen of '{scene}' went without the Engine's word that the scene is drawn: its count stood at {Drawn} of {Wanted} for {Stood:0.0} s, after {Waited:0.0} s in all, with {Pending} pending and {Failed} failed.");
}

/// <summary>
/// The last step of a <see cref="LoadingScreen"/>: until the renderer has drawn everything that a scene had brought when it was entered. It waits
/// as long as the renderer gets on, however slowly. If nothing has moved for as long as the game has patience, it is over all the same, for the
/// player is in the scene by then and must not be locked out of it. That is a fault, so the game is told, once, and says it where somebody reads it.
/// <para>The Engine numbers what is drawn by the call that brought it, and ground and plants are counted only from the call after. So the number
/// is taken at the second look, and once: a scene that brings something new every update would never be drawn otherwise.</para>
/// </summary>
/// <example><code>
/// picture = new(() => engine.Graphics.ReadResourcePreparation(), patience: 8, missing => Console.Error.WriteLine(missing.InWords("parish")), behind: 8);
///
/// // The last of the steps, with the seconds since the last update:
/// new("The first picture is drawn", picture.Begin, () => picture.Waits(seconds) ? LoadingShare.Unknown : LoadingShare.Over)
/// </code></example>
public sealed class FirstPicture
{
    // One update after a long halt, as when the machine slept, says little about the renderer. On a machine that is very busy an update can take
    // most of a second, and there the player must not wait many times as long as the game said.
    private const double Longest = 1;

    private readonly Func<ResourcePreparationReadout> prepared;
    private readonly double patience;
    private readonly Action<PictureMissing> missed;
    private readonly int behind;
    private ulong? wanted;
    private ulong drawn;
    private uint least;
    private bool looked, over;
    private int since;
    private double stood, waited;

    /// <param name="prepared">What the renderer says, which is <see cref="IGraphicsService.ReadResourcePreparation"/>.</param>
    /// <param name="patience">For how many seconds nothing may move before the player goes on without it.</param>
    /// <param name="missed">Told once when that happened.</param>
    /// <param name="behind">How many updates it stays longer once everything is drawn, because what the page says is there sooner than its picture.</param>
    public FirstPicture(Func<ResourcePreparationReadout> prepared, double patience, Action<PictureMissing> missed, int behind = 0)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (!(patience > 0 && double.IsFinite(patience))) throw new ArgumentOutOfRangeException(nameof(patience), patience, "Some patience it needs, and it has to end.");
        ArgumentNullException.ThrowIfNull(missed);
        ArgumentOutOfRangeException.ThrowIfNegative(behind);
        (this.prepared, this.patience, this.missed, this.behind) = (prepared, patience, missed, behind);
    }

    /// <summary>Said when the scene has been entered and shown.</summary>
    public void Begin() => (wanted, drawn, least, looked, over, since, stood, waited) = (null, 0, 0, false, false, 0, 0, 0);

    /// <summary>Asked once an update from <see cref="Begin"/> on. True while the picture is waited for.</summary>
    /// <param name="seconds">How long it is since the last update by the clock on the wall, for the world stands still.</param>
    public bool Waits(double seconds)
    {
        if (over) return false;
        if (!looked) return looked = true;
        ResourcePreparationReadout now = prepared();
        if (wanted is null) (wanted, drawn, least) = (now.LastBatch, now.CompletedBatch, now.PendingResources);
        else
        {
            double passed = Math.Clamp(seconds, 0, Longest);
            waited += passed;
            stood += passed;
        }
        if (now.CompletedBatch >= wanted) return ++since <= behind;
        // Much may be on its way in a single number, so that counts as getting on too. Only what is less than ever does, or it could go on for good.
        if (now.CompletedBatch > drawn || now.PendingResources < least) (drawn, least, stood) = (now.CompletedBatch, Math.Min(least, now.PendingResources), 0);
        if (stood < patience) return true;
        over = true;
        missed(new(now.CompletedBatch, wanted.Value, stood, waited, now.PendingResources, now.FailedResources));
        return false;
    }
}
