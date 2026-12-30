using System.Globalization;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Weather;

namespace Crossroads.Causeway;

/// <summary>What the people of the depot remember of the weather, and what they, the page and the console say of it.</summary>
internal sealed class DownpourWords : IKnowingRules
{
    public double Lasts(string holder, Learned learned) => 7 * 24 * 60 * 60;
    public string Name(string id) => id == "player" ? "you" : $"the {id}";
    public string Time(double at) => CausewayWords.Hour(at);
    public string Say(Account account) => account.What switch
    {
        Downpour.WillRain => $"it rains from {CausewayWords.Hour(account.At)}",
        Downpour.StaysDry => "it stays dry",
        _ => "a cart with bread went by",
    };

    private static readonly string[] Hours = ["twelve", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven"];

    /// <summary>A time of day as somebody without a watch says it: "soon after half past nine".</summary>
    internal static string About(double at)
    {
        int minutes = (int)Math.Round(at / 60), quarter = (int)Math.Floor((minutes + 7) / 15.0), off = minutes - quarter * 15;
        string hour = Hours[quarter / 4 % 12], next = Hours[(quarter / 4 + 1) % 12];
        string clock = (quarter % 4) switch { 0 => hour, 1 => $"a quarter past {hour}", 2 => $"half past {hour}", _ => $"a quarter to {next}" };
        return off switch { < -1 => $"shortly before {clock}", > 1 => $"soon after {clock}", _ => $"at {clock}" };
    }

    /// <summary>What the factor says who has just looked at the sky.</summary>
    internal static string Foretold(Learned sees)
    {
        (double from, double until) = (sees.Account.At, sees.Account.Much!.Value);
        if (sees.Account.What == Downpour.StaysDry) return "It stays dry this morning.";
        string ends = until - from > 4 * 60 * 60 ? "It will rain all day" : $"It will be over {About(until)}";
        return from <= sees.Fresh ? $"{ends}." : $"Rain will be here {About(from)}. {ends}.";
    }

    internal static string Answer(string who, IReadOnlyList<Learned> knows, in WeatherAir air, double now, ScoutFound? found)
    {
        bool rains = air.Rain >= Downpour.Over;
        string says = who switch
        {
            "factor" when knows.MaxBy(one => one.Fresh) is Learned seen => $"I looked at the sky at {CausewayWords.Hour(seen.Fresh)}, and this is what I said: {Foretold(seen)}{(rains && seen.Account.What == Downpour.StaysDry ? " I was wrong, or somebody has meddled with it." : !rains && seen.Account.What == Downpour.WillRain && now > seen.Account.At + 120 && now < seen.Account.Much ? " It hasn't come. Look how the clouds have turned." : "")}",
            "factor" => "I haven't looked at the sky yet.",
            "cook" => rains ? "My fire is out, and I'm not cooking in that." : "At the first drops I go in. A fire doesn't like them.",
            "porter" => rains ? "I go out again when it stops." : "A drizzle doesn't bother me. If it gets worse, I go in.",
            "watchman" => rains ? "Somebody has to stay out here." : "I stay out in any weather. Somebody has to.",
            "baker" => "Bread and cheese, for the south. I take the left road at the fork.",
            "mason" => "Stones, for the north. I take the right road at the fork.",
            "scout" when found is not null => found.Way is null ? "I find no marks here, of anybody. The rain has taken them." : $"There {(found.Marks == 1 ? "is one cart's track" : "are two carts' tracks")} here. I follow the one on the {found.Way}.",
            "scout" => knows.Count > 0 ? $"I smelled bread at {CausewayWords.Hour(knows[0].Account.At)}. A cart went by. Its marks will tell me where." : "I am waiting for something to eat to come by.",
            _ => "I have nothing to say about the weather.",
        };
        return $"\"{says}\"";
    }

    /// <summary>What the player could notice of it.</summary>
    internal static string? Say(Happening one) => one.What switch
    {
        "foretells" => $"{Who(one.By)} looks at the sky and says: \"{one.Why}\"",
        "pours" => "It pours at the depot.",
        "dry again" => "The rain is over at the depot.",
        "goes in" => $"{Who(one.By)} goes into the shed.",
        "comes out" => $"{Who(one.By)} comes out of the shed.",
        "takes" => $"{Who(one.By)}'s cart takes the road on the {one.With}.",
        "put out" => "The rain puts the fire out in the store.",
        "reads" => $"{Who(one.By)} looks for marks at the fork, {(one.With is null ? "and finds none that the rain has left." : $"finds {(one.Much == 1 ? "only those on one road" : "those of two carts")}, and goes {one.With}, {(one.With == DownpourMap.Left ? "after the bread" : "after a cart full of stones")}.")}",
        "lightning" => Flash(one.With, one.Much ?? 0),
        "splits" => "Lightning strikes the old tree in the field and splits it, and the thunder comes with it.",
        "pushes" => "Somebody has begun to push the storm away to the north.",
        "lets go" => "Nobody pushes the storm any more.",
        _ => null,
    };

    /// <summary>Lightning as it is told: which way, how far off, and how long the thunder takes.</summary>
    internal static string Flash(string? way, double metres)
    {
        int seconds = (int)Math.Round(metres / Thunder.Speed);
        return $"Lightning strikes {OffTo(metres)} to the {way}. The thunder comes {(seconds < 1 ? "with it" : seconds == 1 ? "a second later" : $"{seconds} seconds later")}.";
    }

    private static string OffTo(double metres) => metres < 950 ? string.Create(CultureInfo.InvariantCulture, $"{Math.Max(10, Math.Round(metres / 50) * 50):0} metres") : string.Create(CultureInfo.InvariantCulture, $"{metres / 1000:0.0} km");

    private static string Who(string? by) => by is null or Sight.Someone ? "Someone" : $"The {by}";

    /// <summary>The weather in a word or two, from what it is where the player stands.</summary>
    internal static string Of(in WeatherAir air) => air.Rain switch
    {
        >= Downpour.Pours => "it pours",
        >= 2 => "it rains",
        >= Downpour.Over => "it drizzles",
        _ when air.Wet > .5f => "it is dry, and the ground is wet",
        _ => "it is dry",
    };

    /// <summary>When the rain comes or how long it lasts where the player is, or that there is none any more: whoever begins again begins long before it.</summary>
    internal static (string Is, string Says) Due(Downpour rain, double now)
    {
        if (rain.TheRain is not { } falls)
        {
            // Whoever lets go soon enough still gets it.
            return ("none", rain.TheStorm is null ? "No rain comes here any more." : rain.Pushed ? "No rain comes here while somebody pushes the storm away." : "The storm passes by. No rain comes here unless you begin again.");
        }
        if (falls.Until <= now) return ("over", $"The rain is over. It was here from {Minute(falls.From)} to {Minute(falls.Until)}, and comes again when you begin again.");
        if (falls.From <= now) return ("here", falls.Until - now > 3 * 60 * 60 ? "It rains all day." : $"The rain lasts until {Minute(falls.Until)}.");
        int minutes = Math.Max(1, (int)Math.Round((falls.From - now) / 60));
        return ("coming", $"The rain gets here at {Minute(falls.From)}, in {(minutes == 1 ? "a minute" : $"{minutes} minutes")}.{(minutes > 5 ? " The scene downpour-near begins just before it." : "")}");
    }

    private static string Minute(double at) => CausewayWords.Hour(Math.Floor(at / 60) * 60)[..5];

    /// <summary>What the page says all the time: how things stand and what happened last.</summary>
    internal static string Notice(Wagon.WagonGame game, string last) =>
        last.Length > 0 ? $"{Stands(game)}\n{last}" : Stands(game);

    /// <summary>What one can do on the morning of the downpour, shown in the developer menu.</summary>
    internal static string Help(Wagon.WagonGame game, Func<InputAction, string, string> key) =>
        $"{(game.Play.Waits && !game.Play.Goes ? key(Scenes.Keys.World, " has the world go on. ") : "")}{key(Scenes.Keys.Rest, " lets five minutes pass at once. ")}{key(Scenes.Keys.Use, " uses what you point at: ask somebody, read the board.")}".Trim();

    /// <summary>The hour, the weather here, when the rain comes or goes, where the storm is, and what is left of the marks.</summary>
    private static string Stands(Wagon.WagonGame game)
    {
        Downpour rain = game.Rain!;
        WeatherAir air = rain.Here.Air;
        string where = rain.TheStorm is not { } storm ? rain.Storm == Storm.ByTheDay ? "The day has one kind of weather, from a table." : "The storm is over."
            : string.Create(CultureInfo.InvariantCulture, $"The storm's middle is {Math.Sqrt(storm.X * storm.X + storm.Z * storm.Z) / 1000:0.0} km to the {Way(storm.X, storm.Z)}{(rain.Pushed ? ", and somebody pushes it north" : "")}.");
        string marks = rain.Marks.Count == 0 ? "no marks at the fork" : string.Join(" and ", rain.Marks.Select(one => $"{Math.Ceiling(one.Left * 100):0} % of the marks on the {one.Trace.What}"));
        // A new start goes on waiting too, and then the rain never comes however often one begins again.
        string stands = game.Play.Waits && !game.Play.Goes ? "The clock stands, because the world waits for you.\n" : "";
        return $"{stands}It is {CausewayWords.Hour(Math.Floor(game.Clock.Now))}, and {Of(air)}{(air.Rain >= .05f ? string.Create(CultureInfo.InvariantCulture, $" ({air.Rain:0.0} mm an hour, one sees {DownpourSkies.Hides.Sees(air):0} m)") : "")}. {Due(rain, game.Clock.Now).Says} {where} There are {marks}. {CausewayWords.Of(game).Split(" Next:")[0].Split(". ", 2)[1]}";
    }

    /// <summary>How the weather is where the player is, and what comes.</summary>
    internal static string Weather(Downpour rain, double now) => $"{char.ToUpperInvariant(Of(rain.Here.Air)[0])}{Of(rain.Here.Air)[1..]}. {Due(rain, now).Says}";

    /// <summary>What there is to try out with the weather, in the developer menu.</summary>
    internal static DeveloperPage Page(Wagon.WagonGame game, Func<bool> hurries) => new("downpour", "The downpour", page =>
    {
        Downpour rain = game.Rain!;
        page.Says(Stands(game));
        (double? before, string? whyNot) = rain.BeforeTheRain;
        page.Button("Just before the rain", PageLines.Command("jump.hour", Math.Round((before ?? 0) / 3600 % 24, 4)), "Has the time pass until five minutes before it gets to you.", whyNot);
        (double? tree, string? whyNoTree) = rain.BeforeTheTree;
        page.Button("Just before lightning strikes the tree", PageLines.Command("jump.hour", Math.Round((tree ?? 0) / 3600 % 24, 4)), "Has the time pass until ten seconds before it. The old tree stands in the field to the north-west of the depot.", whyNoTree);
        page.Slider("Lightning now, this far off", $"words.do \"lightning {PageLines.Value}\"", 1000, 50, DownpourThunder.TrialsTo, 50, "m");
        page.Button("Five minutes on", "words.do rest", "You lie down for them, and they pass at once.");
        double hour = Math.Ceiling(game.Clock.Now / 3600 % 24 * 4) / 4;
        if (hour < 23.5) page.Slider("Until the hour", $"jump.hour {PageLines.Value}", hour, hour, 23.75, .25, "h");
        page.Switch($"Time goes {Wagon.WagonScene.Hurries} times as fast", hurries(), "words.do hurry", "words.do hurry", "For everybody but you.");
        if (rain.CantPush is string cant) page.Says(cant);
        else page.Switch("Somebody pushes the storm away", rain.Pushed, "words.do push", "words.do push", "To the north, for as long as this is on. It goes on from where it is by then.");
    });

    internal static string Way(double x, double z)
    {
        int eighth = ((int)Math.Round(Math.Atan2(x, -z) / (Math.PI / 4)) + 8) % 8;
        return ((string[])["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"])[eighth];
    }

    internal static void About(Wagon.WagonGame game, List<Thing> things)
    {
        Downpour rain = game.Rain!;
        things.Add(new(DownpourMap.Fork, ThingKind.Place, DownpourMap.ForkAt, new(.6f, 2)));
        things.Add(new("tree", ThingKind.Something, DownpourMap.TreeAt, new(.8f, rain.TreeIsSplit ? 5 : DownpourMap.TreeTall)));
        things.Add(new(DownpourMap.Shed, ThingKind.Place, new(6, 0, 6.2f), new(.6f, 2)));
        foreach (string carter in (ReadOnlySpan<string>)[Downpour.Baker.Name, Downpour.Mason.Name])
            if (rain.CartOf(carter) is Spot at) things.Add(new($"{carter}'s-cart", ThingKind.Something, at.Feet with { Y = 0 }, new(Wagon.WagonMap.CartSize.X, Wagon.WagonMap.CartSize.Y)));
        foreach ((Trace mark, _) in rain.Marks) things.Add(new($"marks-{mark.What}", ThingKind.Something, mark.Where.Feet, new(1, .1f)));
    }

    internal static void Describe(Downpour rain, string id, List<Fact> facts)
    {
        if (id == "tree") facts.Add(rain.TreeIsSplit ? new("state", "split", "split by lightning, and black") : new("state", "whole", "old and tall"));
        if (rain.Marks.FirstOrDefault(one => $"marks-{one.Trace.What}" == id) is not { Trace: not null } mark) return;
        string state = mark.Left > .7f ? "clear" : mark.Left > Downpour.Found ? "blurred" : "faint";
        facts.Add(new("state", state, state));
    }

    internal static void Here(Downpour rain, double now, List<Fact> facts)
    {
        WeatherAir air = rain.Here.Air;
        facts.Add(new("weather", Of(air), Of(air)));
        (string due, string says) = Due(rain, now);
        facts.Add(new("rain", due, char.ToLowerInvariant(says[0]) + says[1..].TrimEnd('.')));
        // What stands on the horizon anybody can see who isn't in it.
        if (air.Rain < Downpour.Over && rain.TheStorm is { } storm) facts.Add(new("horizon", Way(storm.X, storm.Z), $"rain stands on the horizon to the {Way(storm.X, storm.Z)}"));
        System.Numerics.Vector3 at = rain.PlayerAt;
        if (rain.LastSeen(at.X, at.Z, DownpourThunder.Heard) is { } last)
            facts.Add(new("lightning", (int)Math.Round(last.From(at.X, at.Z)), $"the last lightning was {OffTo(last.From(at.X, at.Z))} to the {Way(last.X - at.X, last.Z - at.Z)}, {(int)Math.Round(now - last.At)} seconds ago"));
    }
}
