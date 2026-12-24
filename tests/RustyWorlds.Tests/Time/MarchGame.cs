using System.Globalization;
using System.Text.Json;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>Everything a save has of it, as plain values. The river and the snow each say how far they had got.</summary>
internal sealed record MarchState
{
    public Level Way { get; init; } = new(0, 0, Most: 1000);
    public double? Goal { get; init; }
    public Level Fed { get; init; } = new(100, 0, Most: 100);
    public Level Tired { get; init; } = new(0, 0, Most: 100);
    public Level Harm { get; init; } = new(0, 0, Most: 1000);
    public int Wounds { get; init; }
    public int Rations { get; init; } = 40;
    public double? Ford { get; init; }
    public double River { get; init; }
    public double RiverAt { get; init; }
    public double Snow { get; init; }
    public double SnowAt { get; init; }
}

/// <summary>
/// Stands in for Rusty Wandering. It counts hours. The weather changes smoothly, so it is read every quarter of an hour and
/// holds until the next. A march goes on before your eyes, a little each frame, until the party arrives or something stops it,
/// and then it camps, sleeps, waits or goes round. The numbers are made up.
/// </summary>
internal sealed class MarchGame : ITimeRules
{
    internal const double Quarter = .25, Morning = 6, Nightfall = 20, TooWindy = .8;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    internal MarchGame(double now, MarchState state, ClockState? saved = null)
    {
        State = state;
        River = new Backlog(1, state.RiverAt, at => State = State with { River = Math.Max(0, State.River * .9 + Storm(at)), RiverAt = at });
        Snow = new Backlog(1, state.SnowAt, at => { SnowSteps++; State = State with { Snow = State.Snow + Math.Max(0, Storm(at) - .3), SnowAt = at }; });
        Clock = new Clock(this, List(), saved ?? new ClockState(now));
    }

    internal Clock Clock { get; }
    internal MarchState State { get; set; }

    /// <summary>What is worked out on the side, when someone looks.</summary>
    internal Backlog River { get; }
    internal Backlog Snow { get; }
    internal int SnowSteps { get; private set; }
    internal List<string> Told { get; init; } = [];
    internal double Now => Clock.Now;

    /// <summary>How hard it blows, rains and snows at any time, from 0 to 1. It follows from the time alone.</summary>
    internal static double Storm(double at) => Math.Clamp(.5 + .4 * Math.Sin(at / 5) + .4 * Math.Sin(at / 17 + 1), 0, 1);

    /// <summary>The weather as it holds for this quarter of an hour.</summary>
    internal static double Sky(double at) => Storm(Math.Floor(at / Quarter) * Quarter);

    private Timed[] List() =>
    [
        new Turns("weather", static at => (Math.Floor(at / Quarter) + 1) * Quarter),
        new Turns("night", static at => Math.Floor(at / 24) * 24 + (at % 24 < Morning ? Morning : at % 24 < Nightfall ? Nightfall : 24 + Morning)),
        new Steady("way", stretch => State = State with { Way = State.Way.Pass(stretch, Pace(stretch.Doing, stretch.From)) }),
        new Steady("food", stretch => State = State with { Fed = State.Fed.Pass(stretch, Hunger(stretch.Doing, stretch.From)) }),
        new Steady("tiredness", stretch => State = State with { Tired = State.Tired.Pass(stretch, Tiring(stretch.Doing)) }),
        new Steady("harm", stretch => State = State with { Harm = State.Harm.Pass(stretch, stretch.Doing == "march" ? Math.Max(0, Sky(stretch.From) - .6) * 5 : 0) }),
        new Due("a meal", () => State.Rations == 0 ? null : State.Fed.At(Now) <= 60 ? Now : State.Fed.Reaches(60, Now, Hunger(Clock.Doing, Now)), _ =>
        {
            State = State with { Rations = State.Rations - 1, Fed = State.Fed.Set(Now, State.Fed.At(Now) + 40) };
            Tell($"eats at the {Clock.Doing}");
        }),
        new Due("a wound", () => State.Harm.Reaches(State.Wounds + 1, Now, Clock.Doing == "march" ? Math.Max(0, Sky(Now) - .6) * 5 : 0), _ => State = State with { Wounds = State.Wounds + 1 }),
        new Due("the ford", () => State.Ford is double ford ? State.Way.Reaches(ford, Now, Pace(Clock.Doing, Now)) : null, _ =>
        {
            // Whoever decides by the river has it catch up first.
            State = State with { Ford = null };
            River.CatchUp(Now);
            if (State.River > 2) Clock.Interrupt("flood", "The ford is under water.");
        }),
        new Due("arrival", () => State.Goal is double goal ? State.Way.Reaches(goal, Now, Pace(Clock.Doing, Now)) : null, _ =>
        {
            State = State with { Goal = null };
            Clock.Passage!.Finish();
        }),
        // Every hour on the hour, by that hour, so it can't matter how often the map was drawn.
        new Every("an event on the way", 1, at => { if (Clock.Doing == "march" && (int)at * 7 % 11 == 3) Clock.Interrupt("event", "Someone is on the road."); }),
        new Every("the wind", Quarter, at => { if (Clock.Doing == "march" && Sky(at) > TooWindy) Clock.Interrupt("wind", "The wind is too strong."); }),
        new Every("nightfall", 24, _ => { if (Clock.Doing == "march") Clock.Interrupt("night", "It gets dark."); }, Nightfall),
        new Every("morning", 24, _ => { if (Clock.Passage is { Doing: "sleep" or "inn" } sleep) sleep.Finish(); }, Morning),
        new AtTheEnd("what comes of it", passage => Tell($"{passage.Doing} is over after {Math.Round(passage.Passed, 6)}")),
    ];

    /// <summary>Kilometres in an hour: half as fast in the dark, and slower the harder it storms.</summary>
    internal static double Pace(string? doing, double at) => doing != "march" ? 0 : (at % 24 is < Morning or >= Nightfall ? 2 : 4) / (1 + Sky(at));
    private static double Hunger(string? doing, double at) => doing == "march" ? -3 * (1 + Sky(at)) : -1.5;

    /// <summary>Marching tires, a halt or walking about doesn't, and every way of resting rests.</summary>
    private static double Tiring(string? doing) => doing switch { "march" => 4, "camp" or "wait" => -6, "sleep" or "inn" => -12, _ => 0 };

    internal void SetOut(double kilometres)
    {
        State = State with { Goal = State.Way.At(Now) + kilometres };
        Clock.Begin("march");
    }

    /// <summary>A piece of the march, unless the wind is too strong now. That is judged each time anew.</summary>
    internal Passing March(double piece) => Sky(Now) > TooWindy ? Passing.Held : Clock.Pass(piece);

    /// <summary>When a march of so far that sets out then would arrive, going by all the weather that comes on the way.</summary>
    internal static double Forecast(double from, double kilometres)
    {
        for (double at = from; ; at = (Math.Floor(at / Quarter) + 1) * Quarter)
        {
            double pace = Pace("march", at), next = (Math.Floor(at / Quarter) + 1) * Quarter;
            if (pace * (next - at) >= kilometres) return at + kilometres / pace;
            kilometres -= pace * (next - at);
        }
    }

    internal void Tell(string what) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"{Math.Round(Now, 6)}: {what}"));

    internal MarchGame SaveAndLoad()
    {
        (MarchState state, ClockState clock) = JsonSerializer.Deserialize<(MarchState, ClockState)>(JsonSerializer.Serialize((State, Clock.Read()), Plain), Plain);
        return new MarchGame(0, state, clock) { Told = Told };
    }

    /// <summary>Everything there is once all has caught up, to the last digit but for how the amounts are written down.</summary>
    internal string World()
    {
        River.CatchUp(Now);
        Snow.CatchUp(Now);
        MarchState s = State;
        return string.Create(CultureInfo.InvariantCulture, $"now {Now:R}, way {s.Way.At(Now):R}, fed {s.Fed.At(Now):R}, tired {s.Tired.At(Now):R}, harm {s.Harm.At(Now):R}, wounds {s.Wounds}, rations {s.Rations}, river {s.River:R}, snow {s.Snow:R}\n{string.Join('\n', Told)}");
    }
}
