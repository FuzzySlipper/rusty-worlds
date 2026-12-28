using RustyWorlds.Noticing;

namespace RustyWorlds.Telling;

/// <summary>What somebody says of something they know: all of it, some of it, something else, or nothing.</summary>
/// <param name="Account">
/// What they say. For all of it that is the account they have. Whatever they leave out is null in it. If it says anything that they don't know, it is a lie, and <see cref="Talk"/> gives it a number of its own.
/// Null when they say nothing.
/// </param>
/// <param name="KeepsBack">Whether they say nothing, or less, on purpose. Whoever stands before them can tell that they do.</param>
public readonly record struct Saying(Account? Account, bool KeepsBack = false)
{
    /// <summary>It isn't worth telling, or the other knows it anyway.</summary>
    public static Saying Nothing => default;

    /// <summary>They don't want to talk about it.</summary>
    public static Saying Keeps => new(null, true);

    /// <summary>What they say when they hide nothing.</summary>
    public static implicit operator Saying(Account account) => new(account);
}

/// <summary>What a game decides about what people tell each other.</summary>
public interface ITalkRules
{
    /// <summary>
    /// What somebody says of something they know to somebody else, who may also be a board or a letter that they write on. It has to be the same whenever it is asked with the same knowledge, or a night in
    /// one go would come out differently from a night in pieces.
    /// </summary>
    /// <param name="teller">Who tells it.</param>
    /// <param name="to">Whom.</param>
    /// <param name="known">What the teller knows of it by now, as far as it hasn't faded.</param>
    /// <param name="at">The moment, by the game's clock.</param>
    Saying Says(string teller, string to, Learned known, double at);

    /// <summary>How long somebody has been in company, or has known something there, before it comes up. Their own dice say when within that, and always the same in the same company.</summary>
    (double Least, double Most) Until(string teller, string company);

    /// <summary>What the record of what people know calls a moment of the clock, for a game whose record counts in seconds and its clock in hours.</summary>
    double Moment(double at) => at;
}
