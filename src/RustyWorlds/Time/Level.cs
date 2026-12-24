namespace RustyWorlds.Time;

/// <summary>
/// An amount that grows or fades evenly between two limits, such as hunger or wet ground, as plain values that can be saved. It
/// is worked out from when its rate last changed and not added up piece by piece, so how the time was cut can't change it, not
/// even in the last digit.
/// </summary>
/// <param name="Amount">How much there was then.</param>
/// <param name="Since">When its rate last changed.</param>
/// <param name="Least">It never falls below this.</param>
/// <param name="Most">It never rises above this.</param>
/// <param name="Rate">How much it has grown since, for each unit of time. Less than nothing when it fades.</param>
public readonly record struct Level(double Amount, double Since, double Least = 0, double Most = 1, double Rate = 0)
{
    public double At(double now) => Math.Clamp(Amount + Rate * (now - Since), Least, Most);

    /// <summary>The same amount, and from this stretch on it changes at this rate.</summary>
    public Level Pass(in Stretch stretch, double rate) => rate == Rate ? this : this with { Amount = At(stretch.From), Since = stretch.From, Rate = rate };

    /// <summary>Another amount from now on: something was eaten, the ground was dried.</summary>
    public Level Set(double now, double amount) => this with { Amount = Math.Clamp(amount, Least, Most), Since = now };

    /// <summary>
    /// When it comes to this amount if it goes on at this rate from now, or null when it never does. It is now, or was already,
    /// if it is there: whoever makes it due says itself that it has happened.
    /// </summary>
    public double? Reaches(double amount, double now, double rate)
    {
        (double from, double had) = rate == Rate ? (Since, Amount) : (now, At(now));
        if (had == amount) return from;
        return rate != 0 && amount >= Least && amount <= Most && (amount - had) / rate is double far and > 0 ? from + far : null;
    }
}
