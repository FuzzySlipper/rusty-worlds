using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using RustyWorlds.Flying;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>
/// Follows somebody for a developer: the view stays behind them (<see cref="FlyingView.StayBy"/>), the way they are on is drawn, and each time
/// they decide otherwise that is told, with why and what it was before. It also tells when they stand still though they want to get somewhere,
/// and what becomes of them. The player stays where they are, and nothing in the game knows of it. While nobody is followed it does nothing.
/// </summary>
/// <param name="view">The view that flies about without the player.</param>
/// <param name="here">Who can be followed where the player is now, or null where nobody can.</param>
/// <param name="overlays">The game's overlays, of which it switches the ways on for as long as it follows somebody. Null leaves them.</param>
public sealed class Following(FlyingView view, Func<IFollowed?> here, Overlays? overlays = null)
{
    /// <summary>How many lines are kept, and how many of them stand on the screen.</summary>
    private const int Kept = 12, Shown = 4;

    /// <summary>How long they stand before it is told, in seconds of the world, and what counts as standing, in metres.</summary>
    private const float Patience = 2, Still = .25f;

    /// <summary>How near two places are one, and how far a place may move with each decision and still be the one they went to, in metres.</summary>
    private const float Same = 1, Moves = 1.5f;

    /// <summary>How high on them the view looks, as a share of their height.</summary>
    private const float Shoulders = .85f;

    private const string Ways = "ways";

    private readonly List<Line> lines = [];
    private IFollowed? from;
    private ulong who;
    private string name = "", place = "";
    private string? state;
    private FollowedDecision? last;
    private Vector3 stood;
    private double stands;

    // Where they wanted to while they stood, for how long they have by now, and the one of these that they stood for longest.
    private FollowedDecision? wanted, longest;
    private double wants, most;
    private bool several;
    private bool silent, drew;

    /// <summary>One line of what is told. A decision that comes again and again stays in one.</summary>
    private sealed class Line
    {
        internal required string At { get; init; }

        /// <summary>What became of them, for a line that is no decision.</summary>
        internal string? Became { get; init; }
        internal FollowedDecision Now { get; set; }
        internal FollowedDecision? Before { get; set; }

        /// <summary>How many times they have gone from the one to the other, and how many times the place they go to has moved.</summary>
        internal int Times { get; set; } = 1;
        internal int Moved { get; set; }

        internal string Says(string name) => Became is not null ? $"{At}  {name} {Became}"
            : Times > 1 && Before is FollowedDecision other ? $"{At}  to and fro {Times} times: now {Now.Does}{Why(Now)}, and before {other.Does}{Why(other)}"
            : $"{At}  {Now.Does}{(Moved > 0 ? $", a place that has moved {Moved} times" : "")}{Why(Now)}{(Before is FollowedDecision before ? $" (before: {before.Does})" : "")}";

        private static string Why(in FollowedDecision of) => of.Why is null ? "" : $", because {of.Why}";
    }

    /// <summary>Whether somebody is followed.</summary>
    public bool IsOn => from is not null;

    /// <summary>What whoever is followed is called.</summary>
    public string? Name => IsOn ? name : null;

    /// <summary>For how long they have stood still though they want to get somewhere, in seconds of the world, or null while they don't.</summary>
    public double? StandsStill => IsOn && stands >= Patience ? stands : null;

    /// <summary>What has been told since they are followed, the latest last.</summary>
    public IReadOnlyList<string> Told => [.. lines.Select(line => line.Says(name))];

    /// <summary>What stands on the screen while somebody is followed: whom, how it is with them, and the last few things told of them.</summary>
    public string Says => Written(Shown);

    /// <summary>The same with everything that is kept of what was told.</summary>
    internal string Everything => Written(Kept);

    private string Written(int most) => !IsOn ? "" : string.Join('\n', [$"You follow {name}{(state is null ? "" : $", who {state}")}.", .. Stands() is string still ? (string[])[still] : [],
        .. silent ? (string[])["What they decide isn't told."] : [], .. lines.TakeLast(most).Select(line => line.Says(name))]);

    /// <summary>Who can be followed here.</summary>
    internal IFollowed? Here => here();
    internal FlyingView View => view;

    /// <summary>Follows somebody from now on, and nobody else any more.</summary>
    /// <param name="said">A name, a number, <see cref="Inspector.Nearest"/> or <see cref="Inspector.Ahead"/>.</param>
    /// <returns>Why not, in a sentence, or null.</returns>
    public string? Follow(string said)
    {
        if (here() is not IFollowed all) return "There is nobody here to follow.";
        if (all.Find(said) is not ulong found)
            return said switch { Inspector.Ahead => "There is nobody ahead of you.", Inspector.Nearest => "There is nobody near you.", _ => $"There is nobody called '{said}' here." };
        FollowedNow now = all.Of(found);
        string called = all.Everybody.FirstOrDefault(one => one.Who == found).Name ?? said;
        if (now.Feet is not Vector3 feet) return $"{called} {now.State ?? "isn't here"}, so there is nothing to see.";
        Stop();
        (from, who, name, place, state, stood) = (all, found, called, now.Place, now.State, feet - view.OriginMoved);
        all.Tells(found, Decides);
        silent = all.Of(found).Silent;
        if (overlays is not null && !drew) drew = !overlays.On.Contains(Ways) && overlays.Switch(Ways, true);
        view.StayBy(Eyes(feet, now), now.Yaw);
        return null;
    }

    /// <summary>Follows nobody any more, and the player looks with their own eyes again. A game calls it when another scene begins.</summary>
    public void LetGo()
    {
        if (!IsOn) return;
        Stop();
        if (drew) overlays!.Switch(Ways, false);
        drew = false;
        if (view.Stays) view.Return();
    }

    /// <summary>
    /// Goes on with them. Call it at every update, once everybody has moved and before the camera is placed, also while the world is held. It does
    /// nothing while nobody is followed.
    /// </summary>
    /// <param name="passed">How much time of the world has passed in this update, in seconds.</param>
    /// <param name="seconds">How long the update was in real time.</param>
    public void Look(double passed, float seconds)
    {
        if (from is null) return;
        // The view was taken elsewhere, or brought back by its key.
        if (!view.Stays)
        {
            LetGo();
            return;
        }
        FollowedNow now = from.Of(who);
        silent = now.Silent;
        // What they decide without its being heard here isn't known.
        if (silent) last = null;
        if (now.Feet is Vector3 feet) view.GoWith(Eyes(feet, now), now.Yaw, seconds);
        if (now.State != state) Tell(now.State ?? "is up and about again");
        state = now.State;
        if (now.Place != place && place.Length > 0 && now.Place.Length > 0 && now.State is null) Tell($"has gone from {place} to {now.Place}");
        if (now.Place.Length > 0) place = now.Place;
        Stands(now, passed);
    }

    private static Vector3 Eyes(Vector3 feet, in FollowedNow now) => feet + Vector3.UnitY * (now.Height * Shoulders);

    private void Stop()
    {
        from?.Tells(who, null);
        lines.Clear();
        (from, last, stands, state) = (null, null, 0, null);
        (wanted, longest, wants, most, several) = (null, null, 0, 0, false);
    }

    /// <summary>
    /// They have decided otherwise. When that is what they did before the last time, they swing between the two, and it counts on the line there is.
    /// When they go to the same place as before and only that has moved, the line there is says so.
    /// </summary>
    private void Decides(FollowedDecision now)
    {
        Line? line = lines.LastOrDefault(one => one.Became is null);
        if (line is not null && line.Before is FollowedDecision before && now.IsLike(before, Same))
        {
            (line.Before, line.Now, last) = (line.Now, now, now);
            line.Times++;
            return;
        }
        if (line is not null && now.IsLike(line.Now, Moves))
        {
            (line.Now, last) = (now, now);
            line.Moved++;
            return;
        }
        Add(new() { At = now.At, Now = now, Before = last });
        last = now;
    }

    private void Tell(string became) => Add(new() { At = from!.Now, Became = became });

    private void Add(Line line)
    {
        if (lines.Count == Kept) lines.RemoveAt(0);
        lines.Add(line);
    }

    /// <summary>Counts how long they stand still, and tells it once they go on, or don't want to any more.</summary>
    private void Stands(in FollowedNow now, double passed)
    {
        Vector3? feet = now.Feet - view.OriginMoved;
        if (now.Goes && feet is Vector3 at && Vector3.Distance(at, stood) < Still)
        {
            // It is told when they have decided otherwise already, and that was not what they stood there for.
            if (last is FollowedDecision goal && !(wanted is FollowedDecision before && goal.IsLike(before, Moves)))
            {
                several |= wanted is not null;
                wants = 0;
            }
            wanted = last;
            wants += passed;
            if (wants > most || longest is null) (longest, most) = (wanted, wants);
            stands += passed;
            return;
        }
        if (stands >= Patience) Tell(string.Create(CultureInfo.InvariantCulture, $"stood still for {stands:0} s, though they wanted to {(several ? "get somewhere, and longest to " : "")}{Wanted(longest)}"));
        (stands, stood) = (0, feet ?? stood);
        (wanted, longest, wants, most, several) = (null, null, 0, 0, false);
    }

    private string? Stands() => StandsStill is double still ? string.Create(CultureInfo.InvariantCulture, $"Stands still for {still:0} s now, though they want to {Wanted(last)}.") : null;
    private static string Wanted(in FollowedDecision? goal) => goal?.Does ?? "get somewhere";

    /// <summary>All of it as data, for a tool.</summary>
    public JsonObject Data() => !IsOn ? new() { ["follows"] = false } : new()
    {
        // A number of this size doesn't survive as a number in every language.
        ["follows"] = true, ["name"] = name, ["number"] = $"{who}", ["state"] = state, ["standsStillFor"] = StandsStill, ["tellsDecisions"] = !silent, ["far"] = view.Far,
        ["lines"] = new JsonArray([.. lines.Select(line => line.Became is not null
            ? new JsonObject { ["at"] = line.At, ["became"] = line.Became }
            : new JsonObject { ["at"] = line.At, ["does"] = line.Now.Does, ["why"] = line.Now.Why, ["before"] = line.Before?.Does, ["times"] = line.Times, ["moved"] = line.Moved })]),
        ["view"] = FlyingDebugModule.Facts(view),
    };
}
