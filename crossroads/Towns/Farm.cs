using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Towns;

namespace Crossroads.Towns;

/// <summary>
/// A lonely farm: two cottages and a barn on open ground, with no street and no wall. It has beds for four and work for three, so most of those who move into it have to make do with the yard.
/// </summary>
internal static class Farm
{
    internal const string Name = "the farm";
    internal const float Radius = 26;

    internal static LaidTown Lay(Vector3 middle, float turn = 0)
    {
        Vector3 At(float degrees, float far) => middle + new Vector3(MathF.Sin(LaidTown.Turned(turn, degrees)), 0, -MathF.Cos(LaidTown.Turned(turn, degrees))) * far;
        LaidHouse House(int number, string name, string kind, float degrees, float looks) => new(number, name, kind, At(degrees, 15), LaidTown.Turned(turn, looks));
        // One sits on the log, with one's back to the open land.
        Spot log = new(Name, At(300, 8), LaidTown.Turned(turn, 120));
        Rest sits = LaidTown.Behind(log.Feet, log.Yaw);
        return new(Name, middle, Radius, [House(3, "the barn", "barn", 10, 170), House(7, "the farmhouse", "cottage", 125, -40), House(8, "the hands' cottage", "cottage", 235, 71)])
        {
            InTheOpen =
            [
                new("trough", Good.Work, new Spot(Name, At(80, 9), LaidTown.Turned(turn, 60))), new("log", Good.Seat, log) { Rest = sits },
                .. Enumerable.Range(0, 12).Select(i => new TownSpot($"yard {i + 1}", Good.Stand, new Spot(Name, At(i * 30, 5), LaidTown.Turned(turn, i * 30)))),
            ],
            Outside = [new(sits.At - Vector3.UnitY * (HouseKind.Seat / 2), new(1.9f, HouseKind.Seat, .42f), Color.FromSrgb(.34f, .27f, .20f)) { Turned = -sits.Yaw }],
        };
    }
}
