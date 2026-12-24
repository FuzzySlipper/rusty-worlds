using System.Globalization;
using System.Text.Json;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>Everything a save has of the camp.</summary>
internal sealed record CampSave(ClockState Clock, double? PoisonUntil, Level Wounds, Level Wet, Level Food, bool Starving, double? VisitorAt, int Mornings, double WoundsAt, string[] Told);

/// <summary>
/// The smallest game with time: one person asleep in the open, in hours. A poison keeps their wounds from healing until it
/// ends, rain wets the ground from two to four, food runs down, and someone may come for them. The whole of what follows the
/// clock is in <see cref="List"/>.
/// </summary>
internal sealed class Camp : ITimeRules
{
    internal const double Evening = 22, RainFrom = 26, RainUntil = 28;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    internal Camp(CampSave? saved = null)
    {
        if (saved is not null)
            (PoisonUntil, Wounds, Wet, Food, starving, VisitorAt, Mornings) = (saved.PoisonUntil, saved.Wounds, saved.Wet, saved.Food, saved.Starving, saved.VisitorAt, saved.Mornings);
        Told = [.. saved?.Told ?? []];
        Clock = new Clock(this, List(saved?.WoundsAt), saved?.Clock ?? new ClockState(Evening));
    }

    internal Clock Clock { get; }
    internal double? PoisonUntil { get; set; }
    internal Level Wounds { get; private set; } = new(10, Evening, Most: 20);
    internal Level Wet { get; private set; } = new(0, Evening);
    internal Level Food { get; private set; } = new(5, Evening, Most: 10);
    internal double? VisitorAt { get; set; }
    internal int Mornings { get; private set; }
    internal string? HeldBy { get; set; }
    internal Func<Interruption, Passage, bool> MayStop { get; set; } = (_, _) => true;

    /// <summary>What a test has happen at a moment besides, and what waits for more than time.</summary>
    internal Action<double>? OnVisit { get; set; }
    internal Func<double, bool> Looks { get; set; } = _ => false;
    internal Action<Passage>? OnEnd { get; set; }

    /// <summary>How often the player was about to see the camp again.</summary>
    internal int Stops { get; private set; }

    /// <summary>Everything that happened, with the time on the clock.</summary>
    internal List<string> Told { get; }
    private bool starving;

    string? ITimeRules.HeldBy => HeldBy;
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) => MayStop(asks, passage);

    /// <summary>What follows the clock, in the order in which it happens at one moment.</summary>
    private Follower[] List(double? woundsAt) =>
    [
        new Due("poison", () => PoisonUntil, _ => { PoisonUntil = null; Tell("the poison ends"); }),
        new Turns("rain", time => time < RainFrom ? RainFrom : time < RainUntil ? RainUntil : null),
        new Steady("food", stretch => Food = Food.Pass(stretch, FoodRate)),
        new Steady("wounds", stretch => Wounds = Wounds.Pass(stretch, WoundsRate)) { From = woundsAt ?? double.NaN },
        new Steady("ground", stretch => Wet = Wet.Pass(stretch, stretch.From is >= RainFrom and < RainUntil ? .2 : -.1)),
        new Due("empty stomach", () => starving ? null : Food.Reaches(0, Clock.Now, FoodRate), _ => { starving = true; Tell("hungry"); Clock.Interrupt("hunger", "You wake hungry."); }),
        new Due("visitor", () => VisitorAt, at =>
        {
            VisitorAt = null;
            Tell("someone comes");
            Clock.Interrupt("visitor", "Someone comes.");
            OnVisit?.Invoke(at);
        }),
        new Every("hour", 1, _ => Tell("an hour strikes")),
        new LooksAgain("errand", at => Looks(at)),
        new AtAStop("camp", _ => Stops++),
        new AtTheEnd("morning", passage =>
        {
            if (passage is { Doing: "sleep", GivenUp: false }) Mornings++;
            Tell($"{passage.Doing} ends after {passage.Passed:0.######}");
            OnEnd?.Invoke(passage);
        }),
    ];

    private double FoodRate => Clock.Doing == "sleep" ? -.5 : -1;

    /// <summary>A poison keeps wounds from healing, and so does an empty stomach.</summary>
    private double WoundsRate => PoisonUntil is null && !starving ? -1 : 0;

    internal void Tell(string what) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"{Math.Round(Clock.Now, 6)}: {what}"));

    /// <summary>Saves as text and goes on in a new camp. The wounds may have been written down at another moment than the rest.</summary>
    internal Camp SaveAndLoad((Level Wounds, double At)? apart = null)
    {
        CampSave save = new(Clock.Read(), PoisonUntil, apart?.Wounds ?? Wounds, Wet, Food, starving, VisitorAt, Mornings, apart?.At ?? Clock.Now, [.. Told]);
        return new Camp(JsonSerializer.Deserialize<CampSave>(JsonSerializer.Serialize(save, Plain), Plain)) { Looks = Looks, OnVisit = OnVisit, OnEnd = OnEnd, MayStop = MayStop };
    }

    /// <summary>The world as it is, to the last digit, for one run to be held against another.</summary>
    internal string World() => string.Create(CultureInfo.InvariantCulture,
        $"now {Clock.Now:R}, wounds {Wounds.At(Clock.Now):R}, wet {Wet.At(Clock.Now):R}, food {Food.At(Clock.Now):R}, poison {PoisonUntil}, mornings {Mornings}");
}
