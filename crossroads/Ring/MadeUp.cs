using System.Numerics;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// A made-up player who goes through the exercises a hundred times over, with the values as they are now. It sees that he commits himself, and
/// moves a quarter of a second later. Whether a blow can be escaped at all it can say, and whether it feels right it can't.
/// </summary>
internal static class MadeUp
{
    /// <summary>How long it takes from seeing something to moving, in seconds.</summary>
    internal const float Reacts = .25f;

    /// <summary>What it does, and what share of the blows hit it.</summary>
    internal readonly record struct Result(string Who, Blow Blow, string Does, float Hit);

    /// <summary>What it can do: stand, step to the enemy's right, to his left or back in time, or only in the last tenth of a second, and
    /// raise its guard in time, or a twentieth of a second before the hit point, which is too late.</summary>
    internal static readonly string[] Deeds = ["stand", "right", "left", "back", "right late", "left late", "back late", "guard", "guard late"];

    /// <summary>Every kind of blow of the enemy that is chosen, against each deed.</summary>
    internal static List<Result> All(RingValues values, int times = 100)
    {
        List<Result> all = [];
        foreach (Blow blow in values.Foe.Blows)
            foreach (string deed in Deeds)
                all.Add(new(values.Who, blow, deed, Enumerable.Range(0, times).Count(i => Hit(values, blow, deed, (uint)i)) / (float)times));
        return all;
    }

    /// <summary>One blow in open ground, and whether it hits.</summary>
    private static bool Hit(RingValues values, Blow blow, string deed, uint nth)
    {
        RingValues alone = new();
        alone.Take(values.Write());
        alone.Joined(RingValues.Alone);
        alone.Thirds(RingValues.Alone);
        RingFight fight = new(alone, null, nth * 7919 + 1) { Only = blow, Rules = EmptyHands.Rules };
        float speed = RingValues.Cameras[alone.Camera].Speed;
        const float step = 1f / 60;
        // They don't all begin alike: a little nearer or further, and he strikes after a different wait.
        Vector3 you = default;
        fight.Begin(new(0, 0, -alone.Foe.Threatens - ((int)(nth % 5) - 2) * .05f), you);
        Fighter he = fight.Foes[0];
        for (float passed = 0; passed < 30; passed += step)
        {
            Vector3 away = Vector3.Normalize((you - he.Feet) with { Y = 0 });
            if (deed.StartsWith("guard", StringComparison.Ordinal) && !fight.Yours.Holds && he.UnderWay is { Committed: double saw } coming && he.BlowInto >= (deed == "guard" ? saw + Reacts : coming.Foe.HitsAt - .05)) fight.Yours.Asks(true);
            if (he.UnderWay is { } now)
            {
                double at = he.BlowInto;
                bool goes = deed switch
                {
                    "right" or "left" or "back" => now.Committed is double seen && at >= seen + Reacts,
                    "right late" or "left late" or "back late" => at >= now.Foe.HitsAt - .1,
                    _ => false,
                };
                // His right is where a swing from the right comes from, so that one goes into it and the other with it.
                Vector3 right = Vector3.Cross(away, Vector3.UnitY);
                if (goes) you += (deed[0] switch { 'r' => right, 'l' => -right, _ => away }) * (speed * step);
            }
            fight.Step(step, you, you + Vector3.UnitY * 1.6f, -away);
            if (fight.Struck + fight.Missed + fight.Stopped > 0) return fight.Struck > 0;
        }
        throw new InvalidOperationException($"No {blow} came in half a minute.");
    }

    /// <summary>How a guard fares that is raised in some way against every blow for a while.</summary>
    /// <param name="Foes">How many enemies there were.</param>
    /// <param name="Broke">How often it broke, or fell for want of breath.</param>
    /// <param name="First">When that was for the first time, in seconds, or null.</param>
    /// <param name="Least">How little breath there ever was.</param>
    internal readonly record struct Guarding(int Foes, string Does, int Stopped, int Struck, int Broke, float? First, float Least);

    /// <summary>The ways to guard: just in time before each blow, as soon as he draws back, without an end, and by tapping again and again.</summary>
    internal static readonly string[] Ways = ["timed", "early", "held", "tapped"];

    /// <summary>Each way of guarding for some minutes, against one enemy of the kind that is chosen and against two.</summary>
    internal static List<Guarding> Guards(RingValues values, float seconds = 180) =>
        [.. from second in (string[])[RingValues.Alone, RingValues.InFront] from way in Ways select Guards(values, second, way, seconds)];

    private static Guarding Guards(RingValues values, string second, string way, float seconds)
    {
        RingValues own = new();
        own.Take(values.Write());
        own.Joined(second);
        own.Thirds(RingValues.Alone);
        RingFight fight = new(own, null, 1) { Rules = EmptyHands.Rules };
        const float step = 1f / 60;
        fight.Begin(new(0, 0, -own.Foe.Threatens), default);
        int broke = 0;
        float? first = null;
        float least = float.PositiveInfinity;
        bool was = false;
        // Empty hands turn a weapon only in their first moments, so it has to wait longer.
        float intime = own.Hands == RingValues.Empty ? EmptyHands.Turns - .03f : .45f;
        for (int i = 0; i * step < seconds; i++)
        {
            float at = i * step;
            bool wants = way switch
            {
                "timed" => fight.Foes.Any(foe => foe.HitsIn <= intime),
                "early" => fight.Foes.Any(foe => foe.HitsIn is not null),
                "tapped" => at % .5f < .35f,
                _ => true,
            };
            if (wants != fight.Yours.Holds) fight.Yours.Asks(wants);
            // It looks between them, so that both are in front.
            Vector3 between = fight.Foes.Aggregate(default(Vector3), (sum, foe) => sum + Vector3.Normalize(foe.Feet with { Y = 0 }));
            fight.Step(step, default, Vector3.UnitY * 1.6f, Vector3.Normalize(between));
            least = MathF.Min(least, fight.Yours.Breath);
            if (fight.Yours.Winded && !was)
            {
                broke++;
                first ??= at;
            }
            was = fight.Yours.Winded;
        }
        return new(fight.Foes.Count, way, fight.Stopped, fight.Struck, broke, first, least);
    }

    /// <summary>How somebody fares who looks somewhere for a while.</summary>
    /// <param name="Looks">Where it looks.</param>
    /// <param name="Moves">How it moves, which is the same wherever it looks.</param>
    /// <param name="Came">How many blows and shots came to their end.</param>
    /// <param name="Took">How much of its health they took a minute, in percent.</param>
    /// <param name="Dealt">How many blows of its own met somebody.</param>
    internal readonly record struct Faring(string Looks, string Moves, int Came, int Struck, float Took, int Dealt);

    /// <summary>Where it can look: at whoever strikes, away from all of them, at the floor before whoever strikes, or round and round.</summary>
    internal static readonly string[] Eyes = ["facing", "away", "floor", "spinning"];

    /// <summary>
    /// What it can do: only stand, take one step out of a blow a quarter of a second after it has noticed it, raise its guard then and strike
    /// back in between, or run from everybody who draws back. It notices a blow when it sees that he commits himself, or else when it hears him draw back.
    /// </summary>
    internal static readonly string[] Does = ["stand", "step", "fight", "run"];

    /// <summary>One step, in metres.</summary>
    private const float AStep = 1;

    /// <summary>The same enemies, once for each way to look, and how much they take.</summary>
    internal static List<Faring> Looking(RingValues values, string moves, float seconds = 180) => [.. Eyes.Select(eyes => Looking(values, eyes, moves, seconds))];

    private static Faring Looking(RingValues values, string eyes, string moves, float seconds)
    {
        RingValues own = new();
        own.Take(values.Write());
        RingFight fight = new(own, null, 1) { Rules = EmptyHands.Rules };
        const float step = 1f / 60;
        // How fast it turns to somebody, in radians a second.
        const float turns = 2 * MathF.PI;
        float speed = RingValues.Cameras[own.Camera].Speed, took = 0;
        Vector3 you = default;
        fight.Begin(new(0, 0, -own.Foe.Threatens), you);
        float yaw = 0;
        // What it has noticed of each blow, and when: that he commits himself, if it sees that, and else that he draws back, which it hears.
        Dictionary<int, (double At, bool Saw, float Went)> noticed = [];
        for (int i = 0; i * step < seconds; i++)
        {
            // It turns to the next blow, and to a shot only if there is none. Between them it turns to whoever is nearest.
            Fighter next = fight.Foes.OrderBy(foe => foe.UnderWay is null ? 2 : foe.Kind.Shoots ? 1 : 0).ThenBy(foe => foe.HitsIn ?? Vector3.Distance(foe.Feet, you)).First();
            Vector3 middle = fight.Foes.Aggregate(default(Vector3), (sum, foe) => sum + Vector3.Normalize((foe.Feet - you) with { Y = 0 }));
            if (middle.LengthSquared() < 1e-4f) middle = -Vector3.UnitZ;
            float to = eyes switch { "spinning" => yaw + 1, "away" => Facing.Yaw(-middle), _ => Facing.Yaw(next.Feet - you) };
            yaw += Math.Clamp(MathF.IEEERemainder(to - yaw, MathF.Tau), -turns * step, turns * step);
            Vector3 way = Facing.Forward(yaw), goes = default;
            bool guards = false;
            foreach (Fighter foe in fight.Foes)
            {
                if (foe.UnderWay is not { } blow) continue;
                // At the floor it sees nobody, although he counts as being in its picture.
                bool sees = eyes != "floor" && !fight.Pressure.Unseen(foe, way);
                bool commits = sees && blow.Committed is not null;
                // One that it only heard it can still see, and then it steps again.
                if (!noticed.TryGetValue(blow.Number, out var it) ? commits || !sees || moves == "run" : commits && !it.Saw && moves == "step") noticed[blow.Number] = it = (fight.Clock, commits, 0);
                if (moves == "stand" || it.At == 0 || fight.Clock < it.At + Reacts || moves == "step" && it.Went >= AStep) continue;
                if (moves == "fight")
                {
                    guards = true;
                    continue;
                }
                Vector3 away = Vector3.Normalize((you - foe.Feet) with { Y = 0 }), right = Vector3.Cross(away, Vector3.UnitY);
                noticed[blow.Number] = it with { Went = it.Went + speed * step };
                goes += moves == "run" ? away : blow.Blow == Blow.FromRight ? -right : right;
            }
            if (goes.LengthSquared() > 1e-4f) you += Vector3.Normalize(goes) * (speed * step);
            Vector3 from = you + Vector3.UnitY * 1.6f, looks = eyes == "floor" ? Vector3.Normalize(way - Vector3.UnitY * 6) : way;
            if (guards != fight.Yours.Holds) fight.Yours.Asks(guards);
            if (moves == "fight" && !fight.Foes.Any(foe => foe.UnderWay is not null && !foe.Kind.Shoots) && fight.Reached(from, looks).Count > 0) fight.Strike(hard: false);
            fight.Step(step, you, from, looks);
            foreach (Told told in fight.Happened) if (told.What == "hit") took += own.FoeOf(told.Foe).Takes;
        }
        return new(eyes, moves, fight.Struck + fight.Missed + fight.Stopped, fight.Struck, took * 100 * 60 / seconds, fight.YouStruck);
    }

    internal static string Say(IReadOnlyList<Faring> all) => string.Join('\n', all.GroupBy(one => one.Moves).Select(some =>
        $"{some.Key switch { "stand" => "Standing still", "step" => "Stepping out of a blow", "fight" => "Guarding and striking back", _ => "Running away" }}: {string.Join(", ", some.Select(one => $"{one.Looks} {one.Took:0} percent a minute ({one.Struck} of {one.Came} hit{(one.Dealt > 0 ? $", and it hit {one.Dealt} times" : "")})"))}"));

    internal static string Say(IReadOnlyList<Guarding> all) => string.Join('\n', all.Select(one =>
        $"Guard {one.Does}, {(one.Foes == 1 ? "one enemy" : "two enemies")}: stopped {one.Stopped}, hit {one.Struck} times, broke {one.Broke} times{(one.First is float first ? $", first after {first:0} s" : "")}, never less than {one.Least:0} breath"));

    /// <summary>All of it as lines to read.</summary>
    internal static string Say(IReadOnlyList<Result> all) => string.Join('\n', all.GroupBy(one => one.Blow).Select(blow =>
        $"{Words.Of(blow.Key).Says}: {string.Join(", ", blow.Select(one => $"{one.Does} {one.Hit:0%}"))}{(blow.Any(one => one.Does is "right" or "left" or "back" && one.Hit < .05f) ? "" : ". NOTHING gets you out of it")}"));
}
