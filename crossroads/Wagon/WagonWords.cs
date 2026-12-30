using System.Globalization;
using Crossroads.Causeway;
using RustyWorlds.Playing;
using RustyWorlds.Roads;

namespace Crossroads.Wagon;

/// <summary>What the road says of itself to whoever can't see it.</summary>
internal static class WagonWords
{
    private const string Player = "player";

    /// <summary>Where one gets to on the road, each where one stands before it.</summary>
    internal static readonly Thing[] Places =
    [
        new("bend", ThingKind.Place, new(28, 0, 0), new(.6f, 2)),
        new("yard", ThingKind.Place, new(33, 0, -28), new(.6f, 2)),
    ];

    /// <summary>How far the wagon has come, as the page has it. It says so whether or not the player could see it, because that is what is tried out here.</summary>
    internal static string Of(WagonGame game)
    {
        string holds = $"It has {game.OnTheWagon} grain, and the store {game.InTheStore}.";
        if (game.Way is not Journey one) return $"The wagon stands. {holds}";
        double now = game.Clock.Now;
        string keeps = one.Held switch
        {
            // At a gate that has just been opened it goes through in the next step.
            null => one.Next <= now || one.At(now) < one.At(now + .01 * game.Pace) ? "rolls" : "waits for whoever takes the reins",
            { Kind: Halt.Gate, By: string at } => $"waits at the {at}",
            { Kind: Halt.InTheWay, By: Player } => "waits, because you are in its way",
            { Kind: Halt.InTheWay, By: string by } => $"waits, because {The(by)} is in its way",
            _ => "waits, because it finds no way back to the road",
        };
        return string.Create(CultureInfo.InvariantCulture, $"The wagon is {Math.Max(0, one.At(now)):0} of {one.Road.Length:0} m along, {(one.InPlay ? "in view" : "out of view")}, and {keeps}. {holds}");
    }

    /// <summary>Where the travelling player stands on the road and what the trip is doing.</summary>
    internal static string TravelOf(WagonGame game)
    {
        if (!game.Travel.IsActive) return "You are on foot.";
        RoadCourse course = game.Travel.Course!.Value;
        double metres = Math.Round(game.Travel.Metres!.Value, 2);
        string way = course.Direction == RoadDirection.Forward ? "forward" : "back";
        string state = game.Travel.Phase switch
        {
            TravelPhase.Moving => "moving",
            TravelPhase.Paused => "halted",
            TravelPhase.Waiting => "waiting",
            TravelPhase.Blocked => $"stopped at the {game.Travel.Held?.By ?? "gate"}",
            TravelPhase.Arrived => "arrived",
            _ => "halted",
        };
        string head = string.Create(CultureInfo.InvariantCulture, $"You are {metres:0.##} of {course.Road.Length:0} m along {course.Road.Name}, facing {way}, {state}, at {Math.Round(game.Clock.Now, 3):0.###} s.");
        if (!game.TravelSetup.Enabled && game.Travel.Legs.Count <= 1 && game.Travel.Destination is null) return head;
        string goal = game.Travel.Destination is string dest ? $" bound for {dest}" : "";
        string elapsed = string.Create(CultureInfo.InvariantCulture, $" elapsed {Math.Round(game.Travel.Elapsed, 3):0.###} s");
        IReadOnlyList<TravelCost> costs = game.Travel.IncurredCosts;
        string costText = costs.Count > 0 ? " [" + string.Join(", ", costs.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Kind}={Math.Round(one.Amount, 3):0.###}"))) + "]" : "";
        return $"{head}{goal},{elapsed}{costText}.";
    }

    internal static string RoutesOf(string destination, RouteChoices choices)
    {
        if (!choices.HasRoute) return $"No route to {destination}: {choices.WhyNot}";
        return $"Routes to {destination}: " + string.Join(" | ", choices.Options.Select((opt, idx) => $"{idx + 1}) {opt.Describe()}"));
    }

    internal static string MeetingOf(WagonGame game) => game.Meetings.Offer is not { } offer
        ? "No meeting offer is open."
        : string.Create(CultureInfo.InvariantCulture, $"{offer.Why} ({game.Meetings.Phase.ToString().ToLowerInvariant()} at {Math.Round(offer.At, 3):0.###} s).");

    /// <summary>Player-safe wagon summary: never reveals hidden live metres when out of sight or travelling.</summary>
    internal static string KnownOf(WagonGame game) => game.Sighting.PlayerWagonLine(game.Clock.Now);

    private static string The(string who) => $"the {who.Split('#')[0]}";

    internal static string Say(Happening one)
    {
        (string by, string s, string es) = one.By switch { Player => ("You", "", ""), null or Sight.Someone => ("Someone", "s", "es"), string name => ($"The {name}", "s", "es") };
        string whom = one.Who switch { Player => "you", null or Sight.Someone => "someone", string name => The(name) }, who = char.ToUpperInvariant(whom[0]) + whom[1..];
        return one.What switch
        {
            "stops" => $"The wagon stops: {(one.By == Player ? "you are in its way" : one.By == WagonMap.Gate ? "the gate is shut" : one.By == CausewayMap.Checkpoint ? "it isn't let through at the checkpoint" : one.By is null or Sight.Someone ? "something is in its way" : $"{The(one.By)} is in its way")}.",
            "goes on" => "The wagon goes on.",
            "asks to pass" => $"{who}: \"Let me by, would you?\"",
            "travel-set-out" => string.Create(CultureInfo.InvariantCulture, $"You set out {one.Why} from {one.Much:0.##} m along {one.Who}."),
            "travel-blocked" => $"You stop on the road: the {one.Who} is shut.",
            "travel-leg" => $"You turn onto {one.Who}{(one.Why is null ? "" : $" at the {one.Why}")}.",
            "travel-condition" => $"Conditions change on {one.Who}: {one.Why}.",
            "travel-arrived" => string.Create(CultureInfo.InvariantCulture, $"You arrive at {one.Much:0.##} m on {one.Who}."),
            "travel-stepped-down" => "You step down onto the road.",
            "travel-landing-failed" => $"You cannot step down here: {one.Why}.",
            "meeting-offered" => one.Why ?? $"You meet the {one.Who} on the road.",
            "meeting-passed" => $"You pass the {one.Who} on the road.",
            "meeting-met" => $"You step down to meet the {one.Who}.",
            "meeting-failed" => $"You cannot meet the {one.Who} here: {one.Why}.",
            "sighting-spotted" or "sighting-lost" or "sighting-tracks" or "sighting-report" or "sighting-uneasy" => one.Why ?? $"Sighting update for {one.Who}.",
            "arrived" => one.Much < one.Of ? $"The wagon is at the store. {one.Much} of its {one.Of} grain fit in, and the rest stays on it." : $"The wagon is at the store, and its {one.Of} grain is in there.",
            "ended" => "Nobody leads the wagon any more. It stays where it is.",
            "reins" => $"{who} takes over the reins.",
            "shuts" => "The gate shuts.",
            "opens" => "The gate opens.",
            "hit" => $"{by} hit{s} {whom} with {(one.With == WagonGame.Bow.Name ? "an arrow. They won't live long with that" : $"a {one.With}")}.",
            "miss" => $"{by} hit{s} nobody.",
            "death" => one.By is null ? $"{who} dies of {one.With}." : $"{by} kill{s} {whom}.",
            "down" => $"{(one.Who == Player ? "You are" : $"{who} is")} knocked down{(one.By is null ? "" : $" by {(one.By == Sight.Someone ? "someone" : The(one.By))}")}.",
            "up" => $"{(one.Who == Player ? "You wake at the depot, three days later" : $"{who} gets up")}.",
            "done" when one.With == ClerksNote.Asks.Name => $"{by} ask{s} {whom}. {one.Why}",
            "done" when one.With == "read" => $"{by} read{s} {whom}. {one.Why}",
            _ when CausewayWords.Say(one) is string said => said,
            "failed" => $"Nothing comes of it: {one.Why}",
            _ => $"{by} {Does()}.",
        };

        string Does() => one.With switch
        {
            "take" => $"take{s} {one.Why} from {whom}",
            "put" => $"put{s} {one.Why} into {whom}",
            "drop" => $"put{s} down {one.Why}",
            "search" => $"look{s} into {whom}",
            "shove" => $"shove{s} the wagon off its road",
            "shut" => $"shut{s} the gate",
            "open" => $"open{s} the gate",
            "disable" => $"put{s} the gun out of action",
            "cut" => $"cut{s} the rope of the {one.Who}",
            _ => $"{one.With}{es} {whom}",
        };
    }
}
