using System.Numerics;
using System.Text.Json.Nodes;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>
/// An arrow or a ball on its way. Whether it is meant to hit you was settled before it left. Now it flies as it flies: whoever is in its way is
/// hit, and a wall stops it.
/// </summary>
internal sealed class Shot(RingFight fight, Fighter? by, Seen seen, Vector3 from, Vector3 way, float speed)
{
    /// <summary>No shot goes further than that, in metres.</summary>
    private const float Furthest = 60;

    /// <summary>How long what is left of it is shown, in seconds.</summary>
    internal const float Stays = 5;

    private float gone;

    internal Fighter? By => by;
    internal Seen Seen => seen;
    internal bool IsBall => seen.Foe.Kind.Holds == Held.Gun;
    internal Vector3 From { get; } = from;
    internal Vector3 At { get; private set; } = from;
    internal Vector3 Way => way;
    internal bool Flies { get; private set; } = true;

    /// <summary>How long since it came to rest, in seconds.</summary>
    internal float Rested { get; private set; }

    /// <summary>In how long one that is meant to hit you will, or null.</summary>
    internal float? HurtsIn => Flies && seen.Shot!.Spared is null ? MathF.Max(0, Vector3.Dot(fight.You - At, way)) / speed : null;

    internal void Step(float seconds)
    {
        if (!Flies)
        {
            Rested += seconds;
            return;
        }
        float far = speed * seconds, clear = fight.Meets(At, way, far), floor = way.Y < 0 ? -At.Y / way.Y : float.PositiveInfinity;
        Vector3 end = At + way * far;
        float you = Lines.Near(At, end, fight.You, RingFight.Body, out Vector3 on) - RingFight.Body.Radius;
        seen.Nears(you, beyond: false);
        // The first thing in its way.
        float stops = MathF.Min(clear, floor);
        Fighter? meets = null;
        bool hurts = you <= 0 && Vector3.Distance(At, on) < stops;
        if (hurts) stops = Vector3.Distance(At, on);
        foreach (Fighter other in fight.Foes)
        {
            if (other == by || !other.Stands || Lines.Near(At, end, other.Feet, other.Kind.Body, out Vector3 there) > other.Kind.Body.Radius || Vector3.Distance(At, there) >= stops) continue;
            (stops, meets, hurts) = (Vector3.Distance(At, there), other, false);
        }
        // For the log of blows: whether it would have met you where you stood when he settled where it goes.
        if (fight.Log.IsOn && seen.YouThen is Vector3 then && Lines.Near(At, end, then, RingFight.Body, out Vector3 was) <= RingFight.Body.Radius && Vector3.Distance(At, was) < stops) seen.WouldHaveMet = true;
        bool over = stops < far;
        At += way * MathF.Min(far, stops);
        gone += far;
        by?.Follows(seen, At, way);
        if (over || gone > Furthest)
        {
            Flies = false;
            fight.Lands(this, hurts, meets);
        }
    }

    internal string Everything => $"{At} {way} {Flies} {Rested:R}";

    internal RingShotSave Save() => new(seen.By, seen.Foe.Name, seen.Values.ToJsonString(), From, At, way, speed, gone, Flies, Rested, seen.Started, seen.Shot, float.IsFinite(seen.Gap) ? seen.Gap : null, seen.Beyond);

    internal static Shot Restore(RingFight fight, Fighter? by, RingShotSave saved)
    {
        JsonObject valuesNode = JsonNode.Parse(saved.ValuesJson) as JsonObject ?? fight.Values.Write();
        RingValues snap = new();
        snap.Take(valuesNode);
        FoeValues his = snap.Read(saved.FoeKind);
        Seen seen = new(0, Blow.Shot, his, saved.By, valuesNode) { Started = saved.Started };
        seen.Restore(saved.Started, 0, saved.Gap ?? float.PositiveInfinity, saved.Beyond, saved.Shot);
        return new(fight, by, seen, saved.From, saved.Way, saved.Speed) { At = saved.At, gone = saved.Gone, Flies = saved.Flies, Rested = saved.Rested };
    }
}

/// <summary>What a save keeps of an arrow or a ball in the ring.</summary>
internal sealed record RingShotSave(int By, string FoeKind, string ValuesJson, Vector3 From, Vector3 At, Vector3 Way, float Speed, float Gone, bool Flies, float Rested, double Started, Aimed? Shot, float? Gap, bool Beyond);

/// <summary>What was settled about a shot before it left.</summary>
/// <param name="Aim">Where it is aimed.</param>
/// <param name="Spared">Why it is meant to miss you, or null if it may hit.</param>
/// <param name="Going">Where you would be then if you went on as you did.</param>
internal sealed record Aimed(Vector3 Aim, string? Spared, Vector3 Going)
{
    internal const string First = "it was his first at you";

    internal static string? Says(Spared why) => why switch
    {
        RustyWorlds.Actors.Spared.No => null,
        RustyWorlds.Actors.Spared.JustHit => "you had just been hit",
        RustyWorlds.Actors.Spared.AnotherShot => "another shot was meant to hit you",
        RustyWorlds.Actors.Spared.ABlow => "a blow was about to hit you",
        _ => First,
    };
}
