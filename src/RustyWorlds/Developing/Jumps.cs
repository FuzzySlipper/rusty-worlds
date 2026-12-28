using System.Numerics;
using System.Text.Json.Nodes;
using RustyWorlds.Actors;
using RustyWorlds.Flying;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>What a game says of itself for whoever jumps about in it.</summary>
public interface IJumpRules
{
    /// <summary>Where the player stands, which way they face, and how much room they take.</summary>
    (Vector3 Feet, float Yaw, BodySize Body) Player { get; }

    /// <summary>Adds everything here that has a name, whether or not the player has seen it.</summary>
    void About(List<Thing> things);

    /// <summary>Everybody, here and away, or null where there is nobody.</summary>
    Inspector? People => null;

    /// <summary>The place a point of the scene is in, for somebody who is put there.</summary>
    string PlaceAt(Vector3 feet) => "";

    /// <summary>Where somebody comes to stand under a point, or why they can't (<see cref="Landing.Under"/>).</summary>
    Landing Under(Vector3 eyes, BodySize body);

    /// <summary>Whether a hand could reach from one point to the other, with no wall or shut door in between.</summary>
    bool Clear(Vector3 from, Vector3 to);

    /// <summary>Has the player stand there. Null when they do, or will as soon as the ground is loaded, and otherwise why they can't now.</summary>
    string? Stand(Vector3 feet, float yaw);

    /// <summary>Has the game's time pass until this hour comes next, by the game's own rules and whatever holds the world (<see cref="Time.PlayTime.Unheld"/>). </summary>
    HourCame PassTo(double hour) => HourCame.Refused("The hour can't be set here.");

    /// <summary>The kinds of weather a developer can have where the player is, by the game's names for them, and which of them it is now. None in a game or a place without any.</summary>
    IReadOnlyList<string> Weathers => [];
    string? Weather => null;

    /// <summary>Has one of these be there at once (<see cref="RustyWorlds.Weather.PushedFronts.Have"/>). Null when it is, and otherwise why it can't now.</summary>
    string? HaveWeather(string kind) => "The weather can't be set here.";

    /// <summary>
    /// How much room somebody takes who is away, as they will be made when they come. Null when nobody can say, and then they aren't put
    /// anywhere. Whoever is here is measured as they stand.
    /// </summary>
    BodySize? BodyOf(ActorId who) => null;
}

/// <summary>What came of having the time pass until an hour.</summary>
/// <param name="Not">Why it isn't that hour now, or null when it is.</param>
/// <param name="Changed">Whether some time passed, or anything else came about. Something may have broken it off on the way, and the game isn't as it was then.</param>
public readonly record struct HourCame(string? Not, bool Changed)
{
    /// <summary>It is that hour.</summary>
    public static HourCame Done => new(null, true);

    /// <summary>It was refused before anything changed.</summary>
    public static HourCame Refused(string why) => new(why, false);

    /// <summary>It was broken off on the way.</summary>
    public static HourCame BrokenOff(string why) => new(why, true);
}

/// <summary>What came of a jump: where to, or why not.</summary>
/// <param name="Done">Whether it is as was asked.</param>
/// <param name="Says">What to tell the developer.</param>
/// <param name="Changed">Whether the game has changed. That may be so although it isn't done (<see cref="HourCame.BrokenOff"/>).</param>
public readonly record struct Jumped(bool Done, string Says, bool Changed)
{
    public Jumped(bool done, string says) : this(done, says, done) { }
}

/// <summary>
/// Goes to a person, a door, a thing or a spot, finds them, and puts somebody somewhere, for a developer. Nobody is put where
/// their body doesn't fit: that is refused with the reason, and nothing changes.
/// </summary>
public sealed class Jumps(IJumpRules rules)
{
    /// <summary>How far from somebody a player is set down, in metres beyond the room both take, the nearest first, and how many ways round them are tried.</summary>
    private static readonly float[] Off = [.4f, .9f, 1.6f];
    private const int Round = 12;

    /// <summary>How high above the floor a spot is looked down on from, so that it is found on a slope or a step and under a roof, and how far off that floor may be, in metres.</summary>
    private const float Above = 1, OtherLevel = 1.2f;

    /// <summary>Where before the player somebody is put: how far off, in metres, and how far to the side, in radians. The first that has room.</summary>
    private static readonly (float Off, float Side)[] Before = [(2, 0), (1.2f, 0), (2, .7f), (2, -.7f), (1.2f, .7f), (1.2f, -.7f), (1.2f, 1.5f), (1.2f, -1.5f)];

    private readonly List<Thing> things = [];

    /// <summary>Where the player is, and the five nearest things with a name.</summary>
    public string Where()
    {
        (Vector3 feet, float yaw, _) = rules.Player;
        string place = rules.PlaceAt(feet);
        IEnumerable<string> near = Named().OrderBy(one => Vector3.DistanceSquared(one.Feet, feet)).Take(5).Select(one => $"{one.Name}, {Vector3.Distance(one.Feet, feet):0.0} m");
        return $"You are at {Point(feet)}{(place.Length == 0 ? "" : $" in {place}")}, facing {(yaw * 180 / MathF.PI % 360 + 360) % 360:0}°. Nearest: {(near.Any() ? string.Join("; ", near) : "nothing with a name")}.";
    }

    /// <summary>The same as data, with everything here that has a name, the nearest first.</summary>
    public JsonObject Data()
    {
        (Vector3 feet, float yaw, BodySize body) = rules.Player;
        return new()
        {
            ["feet"] = Data(feet), ["yawDegrees"] = yaw * 180 / MathF.PI, ["place"] = rules.PlaceAt(feet), ["radius"] = body.Radius, ["height"] = body.Height,
            ["things"] = new JsonArray([.. Named().OrderBy(one => Vector3.DistanceSquared(one.Feet, feet)).Select(one => new JsonObject
            {
                ["name"] = one.Name, ["feet"] = Data(one.Feet), ["metres"] = Vector3.Distance(one.Feet, feet), ["away"] = one.Away,
            })]),
            ["weather"] = rules.Weather, ["weathers"] = new JsonArray([.. rules.Weathers.Select(one => (JsonNode)one)]),
        };
    }

    /// <summary>Whether the player's body fits at a spot, and where the floor is. Nothing is moved.</summary>
    public string Fits(Vector3 feet)
    {
        Landing at = rules.Under(feet + Vector3.UnitY * Above, rules.Player.Body);
        return at.Stop == LandingStop.None ? $"You could stand there, at {Point(at.Feet)}." : $"You can't stand at {Point(feet)}. {Why(at.Stop)}{(at.Stop == LandingStop.NoGround ? "" : $" The floor is at {at.Feet.Y:0.0}.")}";
    }

    /// <summary>The same as data.</summary>
    public JsonObject FitsData(Vector3 feet)
    {
        Landing at = rules.Under(feet + Vector3.UnitY * Above, rules.Player.Body);
        return new() { ["fits"] = at.Stop == LandingStop.None, ["why"] = at.Stop.ToString(), ["floor"] = at.Stop == LandingStop.NoGround ? null : at.Feet.Y };
    }

    /// <summary>So many of the nearest with a name, the nearest first, and how far off each is in metres.</summary>
    public IReadOnlyList<(string Name, float Off)> Near(int most)
    {
        Vector3 feet = rules.Player.Feet;
        return [.. Named().Select(one => (one.Name, Off: Vector3.Distance(one.Feet, feet))).OrderBy(one => one.Off).Take(most)];
    }

    /// <summary>Everybody and everything whose name has this in it, the nearest first.</summary>
    public IReadOnlyList<string> Find(string part)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(part);
        Vector3 feet = rules.Player.Feet;
        return [.. Named().Where(one => one.Name.Contains(part, StringComparison.OrdinalIgnoreCase)).OrderBy(one => Vector3.DistanceSquared(one.Feet, feet))
            .Select(one => $"{one.Name} at {Point(one.Feet)}, {Vector3.Distance(one.Feet, feet):0.0} m{(one.Away ? ", away" : "")}")];
    }

    /// <summary>Stands the player beside somebody or something, near or far, facing it.</summary>
    public Jumped To(string name)
    {
        if (Called(name) is not { } to) return Unknown(name);
        (Vector3 own, _, BodySize body) = rules.Player;
        Landing? last = null;
        Vector3? behind = null;
        // The side they are on comes first, and whatever has a wall in between comes last.
        Vector3 way = (own - to.Feet) with { Y = 0 };
        float from = way.LengthSquared() < .01f ? 0 : Facing.Yaw(way);
        foreach (float off in Off)
            for (int i = 0; i < Round; i++)
            {
                float turn = from + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * MathF.Tau / Round;
                Vector3 side = to.Feet + Facing.Forward(turn) * to.Radius;
                Landing at = rules.Under(side + Facing.Forward(turn) * (body.Radius + off) + Vector3.UnitY * Above, body);
                if (at.Stop == LandingStop.None && MathF.Abs(at.Feet.Y - to.Feet.Y) > OtherLevel) continue;
                if (at.Stop != LandingStop.None) last ??= at;
                else if (rules.Clear(at.Feet + Vector3.UnitY * Above, side + Vector3.UnitY * Above)) return Stand(at.Feet);
                else behind ??= at.Feet;
            }
        return behind is Vector3 feet ? Stand(feet) : new(false, $"There is no room beside {to.Name}. {Why(last?.Stop ?? LandingStop.NoGround)}");

        Jumped Stand(Vector3 feet)
        {
            Vector3 look = to.Feet - feet;
            return rules.Stand(feet, Facing.Yaw(look)) is string not ? new(false, not) : new(true, $"You stand by {to.Name}, at {Point(feet)}.");
        }
    }

    /// <summary>Stands the player at a spot, on the floor under it.</summary>
    public Jumped At(Vector3 feet)
    {
        (_, float yaw, BodySize body) = rules.Player;
        Landing at = rules.Under(feet + Vector3.UnitY * Above, body);
        if (at.Stop != LandingStop.None) return new(false, $"You can't stand at {Point(feet)}. {Why(at.Stop)}");
        return rules.Stand(at.Feet, yaw) is string not ? new(false, not) : new(true, $"You stand at {Point(at.Feet)}.");
    }

    /// <summary>Stands the player so many metres further on, through whatever is in between.</summary>
    public Jumped On(float metres) => At(rules.Player.Feet + Facing.Forward(rules.Player.Yaw) * metres);

    /// <summary>Puts somebody before the player, facing them, or at a spot. They go on from there as they would.</summary>
    public Jumped Put(string name, Vector3? spot = null)
    {
        if (rules.People is not Inspector people) return new(false, "There is nobody here who could be put anywhere.");
        if (people.Find(name) is not ActorId who) return new(false, $"There is nobody called '{name}'.");
        if (who == people.Player) return new(false, "That is the player. Jump there yourself.");
        (Vector3 own, float yaw, _) = rules.Player;
        if ((people.Roster.PresenceOf(who) == Presence.Away ? rules.BodyOf(who) : people.Roster.StandingOf(who).Body) is not BodySize body)
            return new(false, $"{people.NameOf(who)} is away, and nobody can say how much room they take.");
        Landing at = spot is Vector3 said ? rules.Under(said + Vector3.UnitY * Above, body) : InSight();
        if (at.Stop != LandingStop.None) return new(false, $"{people.NameOf(who)} can't stand {(spot is Vector3 there ? $"at {Point(there)}" : "before you")}. {Why(at.Stop)}");
        string place = rules.PlaceAt(at.Feet);
        people.Roster.Send(who, Whereabouts.At(new Spot(place, people.Roster.InPlace(place, at.Feet), Facing.Yaw((own - at.Feet) with { Y = 0 }))));
        return new(true, $"{people.NameOf(who)} is at {Point(at.Feet)} from the next step on.");

        Landing InSight()
        {
            Landing? first = null;
            foreach ((float off, float side) in Before)
            {
                Vector3 eyes = own + Facing.Forward(yaw + side) * off + Vector3.UnitY * Above;
                Landing found = rules.Under(eyes, body);
                if (found.Stop == LandingStop.None && !rules.Clear(own + Vector3.UnitY * Above, eyes)) found = found with { Stop = LandingStop.NoRoom };
                if (found.Stop == LandingStop.None) return found;
                first ??= found;
            }
            return first!.Value;
        }
    }

    public Jumped Hour(double hour)
    {
        if (!(hour is >= 0 and < 24)) return new(false, "An hour is from 0 to 24.");
        HourCame came = rules.PassTo(hour);
        return came.Not is string not ? new(false, not, came.Changed) : new(true, $"It is {(int)hour}:{(int)(hour % 1 * 60):00}.");
    }

    /// <summary>The kinds of weather there are where the player is, and which it is now (<see cref="IJumpRules.Weathers"/>).</summary>
    public IReadOnlyList<string> Weathers => rules.Weathers;
    public string? WeatherNow => rules.Weather;

    /// <summary>Has the weather where the player is be of this kind at once.</summary>
    public Jumped Weather(string kind)
    {
        IReadOnlyList<string> all = rules.Weathers;
        if (all.Count == 0) return new(false, "There is no weather here.");
        if (all.FirstOrDefault(one => string.Equals(one, kind, StringComparison.OrdinalIgnoreCase)) is not string known) return new(false, $"There is no weather called '{kind}' here. There is {string.Join(", ", all)}.");
        return rules.HaveWeather(known) is string not ? new(false, not) : new(true, $"The weather is {known}.");
    }

    private readonly record struct Target(string Name, Vector3 Feet, float Radius, bool Away);

    /// <summary>What there is, with everybody away of whom anything is known to say where they are, on ground that is joined to this.</summary>
    private List<Target> Named()
    {
        things.Clear();
        rules.About(things);
        List<Target> all = [.. things.Select(one => new Target(one.Name == one.Sort ? one.Id : one.Name, one.Feet, one.Body.Radius, false))];
        if (rules.People is not Inspector people) return all;
        foreach (ActorId who in people.Everybody)
        {
            string name = people.NameOf(who);
            if (who == people.Player || all.Exists(one => one.Name == name) || people.Roster.Where(who) is not Spot spot || !people.Roster.SameGround(spot.Place, rules.PlaceAt(rules.Player.Feet))) continue;
            all.Add(new(name, people.Roster.InScene(spot.Place, spot.Feet), .35f, people.Roster.PresenceOf(who) == Presence.Away));
        }
        return all;
    }

    private Target? Called(string name)
    {
        Target[] all = [.. Named()];
        foreach (Target one in all) if (string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase)) return one;
        // "bakery" for the bakery, as a player types it.
        return Sight.Meant(name, all.Select(one => one.Name).Distinct(StringComparer.OrdinalIgnoreCase)) is [string only] ? Array.Find(all, one => one.Name == only) : null;
    }

    private Jumped Unknown(string name)
    {
        if (rules.People is { } people && people.Find(name) is ActorId who && who != people.Player)
            return new(false, people.Roster.Where(who) is Spot spot ? $"{people.NameOf(who)} is in {spot.Place}, and there is no way there from here." : $"Nobody can say where {people.NameOf(who)} is.");
        string[] like = [.. Named().Where(one => one.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).Select(one => one.Name).Take(5)];
        return new(false, $"There is nothing called '{name}' here.{(like.Length == 0 ? "" : $" There is {string.Join(", ", like)}.")}");
    }

    private static string Why(LandingStop stop) => stop switch
    {
        LandingStop.TooSteep => "It is too steep there.",
        LandingStop.NoRoom => "Something solid is in the way.",
        LandingStop.TooDeep => "The water is too deep there.",
        _ => "There is no ground there, or it isn't loaded.",
    };

    private static JsonArray Data(Vector3 at) => new(at.X, at.Y, at.Z);
    private static string Point(Vector3 at) => $"{at.X:0.0} {at.Y:0.0} {at.Z:0.0}";
}
