using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>What a game writes down for itself, and saves, while the player has yet to be taken somewhere.</summary>
/// <param name="Why">What it is about.</param>
/// <param name="To">Where they are to be.</param>
/// <param name="HoldsWorld">Whether nothing happens until they are.</param>
internal sealed record Owed(string Why, Spot To, bool HoldsWorld);

/// <summary>
/// All that a game does so that a save made while a trip is under way loses nothing: it asks as long as what it wrote down isn't
/// done. It never saves the trip.
/// </summary>
internal sealed class Errand(TripGame game, Owed? owed = null)
{
    internal Owed? Owed { get; set; } = owed;

    internal void Update(int times = 1)
    {
        for (int i = 0; i < times; i++)
        {
            string? asked = game.Crossings.UnderWay?.Why;
            bool away = game.Roster.PresenceOf(game.Player) == Presence.Away;
            if (away && Owed is not { HoldsWorld: true })
            {
                if (asked is null) game.Crossings.Ask(game.To(game.Roster.Where(game.Player)!.Value, "a saved game", holds: true));
            }
            else if (Owed is Owed now && asked != now.Why)
                game.Crossings.Ask(new Trip(now.Why, now.To)
                {
                    HoldsWorld = now.HoldsWorld,
                    Then = end =>
                    {
                        game.Told.Add($"{now.Why}: {end.How}");
                        if (end.Arrived) Owed = null;
                    },
                });
            game.Update();
        }
    }

    /// <summary>A game on the real Engine, whose people stand where there is room on its floors.</summary>
    internal static TripGame On(Bed bed, Atlas atlas, LedgerState<Kept, string>? saved = null, double now = 0)
    {
        TripGame game = new(atlas, saved, now, origins: bed.Engine.WorldOrigin, session: bed.Session);
        ClearSpots spots = new(atlas, game.Roster, new WalkGround(new RustyWorlds.Between.Barriers(bed.Engine.Spatial, bed.Session)));
        game.Finds = (who, near, taken) => spots.Near(who.Who, near, who.Body, taken);
        game.Game.Game.FindsRoom = (who, near, body) => spots.Near(who, near, body);
        game.Settling = found => spots.OnFloor(found);
        return game;
    }

    /// <summary>Stands the player on a floor of their own at this spot, where the game begins.</summary>
    internal static void Begin(Bed bed, TripGame game, Spot at)
    {
        game.Begin(at, () => Lay(bed, game, 9, at, floor: 0));
        Assert.Equal((Presence.Awake, at), (game.Roster.PresenceOf(game.Player), game.Roster.Where(game.Player)!.Value));
    }

    /// <summary>Lays a floor at that height round a spot, and says that the place last asked for is ready.</summary>
    internal static void Build(Bed bed, TripGame game, ulong id, Spot around, float floor)
    {
        Lay(bed, game, id, around, floor);
        game.Makings[^1].Now = Readiness.Ready;
    }

    private static void Lay(Bed bed, TripGame game, ulong id, Spot around, float floor)
    {
        Spot middle = around with { Feet = new(MathF.Round(around.Feet.X), 0, MathF.Round(around.Feet.Z)) };
        bed.Add(id, game.Grounds.InScene(middle), new Solid(new(-20.5f, floor - 1, -20.25f), new(20, floor, 20)));
    }
}
