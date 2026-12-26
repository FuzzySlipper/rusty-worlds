using System.Globalization;
using Crossroads.Wagon;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Causeway;

/// <summary>What the causeway says of itself to whoever can't see it, and the page to whoever works on it.</summary>
internal static class CausewayWords
{
    /// <summary>What can be seen from far away, whether or not its ground is there. What is there itself is told of with the other things.</summary>
    internal static void About(WagonGame game, List<Thing> things)
    {
        things.Add(new("ridge", ThingKind.Place, CausewayMap.Ridge, new(.6f, 2)));
        things.Add(new("hill", ThingKind.Place, CausewayMap.Hill, new(.6f, 2)));
        things.Add(new("depot", ThingKind.Place, CausewayMap.Depot.Feet, new(.6f, 2)));
        things.Add(new(CausewayMap.Checkpoint, ThingKind.Place, new(28, 0, -12), new(.6f, 2)));
        things.Add(new(CausewayMap.Gatehouse, ThingKind.Something, CausewayMap.Parapet.Centre, new(.9f, .8f)));
        Far(CausewayMap.Gun, CausewayMap.GunBox, game.Fight!.Now.HasGun);
        Far(WagonMap.Store, WagonMap.Bin, true);
        Far(CausewayMap.Board, CausewayMap.BoardBox, true);
        Far(NoteMap.Bell, NoteMap.Post, game.Note is not null);
        if (game.Rain is not null) DownpourWords.About(game, things);
        if (game.WagonFarAway is { } wagon) things.Add(new(WagonMap.Wagon, ThingKind.Something, wagon.Feet with { Y = 0 }, new(WagonMap.CartSize.X, WagonMap.CartSize.Y)));

        void Far(string name, Scenes.Box box, bool exists)
        {
            if (exists && !game.Things.TryGet(name, out Usable _)) things.Add(new(name, ThingKind.Something, box.Centre with { Y = box.Centre.Y - box.Size.Y / 2 }, new BodySize(MathF.Max(box.Size.X, box.Size.Z) / 2, box.Size.Y)));
        }
    }

    /// <summary>How the big things look from wherever the player sees them.</summary>
    internal static void Describe(SmallFight fight, string id, List<Fact> facts)
    {
        switch (id)
        {
            case CausewayMap.Gun when fight.Now.Broken:
                facts.Add(new("state", "broken", "out of action"));
                break;
            case CausewayMap.Gatehouse:
                int holes = fight.Now.Hit.Count(on => on == CausewayMap.Gatehouse);
                facts.Add(new("holes", holes, holes == 0 ? "whole" : "with a piece broken out of its parapet"));
                break;
            case WagonMap.Store:
                string burns = fight.Now.Fire is not null ? "burning" : fight.Now.Hit.Contains(WagonMap.Store) ? "burnt" : "whole";
                facts.Add(new("state", burns, burns));
                break;
            case CausewayMap.Board:
                facts.Add(fight.Now.OnTheBoard is null ? new("state", "empty", "empty") : new("state", "written", "with a note on it"));
                break;
            case CausewayMap.Checkpoint:
                string bar = fight.MayPassCheckpoint ? "open" : "shut";
                facts.Add(new("state", bar, bar));
                break;
        }
    }

    /// <summary>What anyone knows of the time.</summary>
    internal static void Here(WagonGame game, List<Fact> facts)
    {
        TimeSpan time = TimeSpan.FromSeconds(Math.Round(game.Clock.Now));
        string hour = time.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture);
        facts.Add(new("hour", hour, $"it is {hour}"));
        if (time.Days > 0) facts.Add(new("day", time.Days + 1, $"it is day {time.Days + 1}"));
    }

    /// <summary>What the page has for whoever works on the scene, whether or not the player could know it.</summary>
    internal static string Of(WagonGame game)
    {
        SmallFight fight = game.Fight!;
        FightSave now = fight.Now;
        List<string> next = [];
        if (now.BlowFalls is double blow) next.Add($"{Hour(blow)} the gunner's blow");
        if (now.CheckpointOpens is double opens) next.Add($"{Hour(opens)} the checkpoint opens");
        next.AddRange(now.InTheAir.Select(shot => $"{Hour(shot.Lands)} the shot from {Hour(shot.Left)} comes down on the {shot.Target}"));
        next.AddRange(now.Orders.Select(order => $"{Hour(order.At)} the gun at the {order.Target}"));
        if (now.Fire is { } fire) next.Add($"{Hour(fire.Next)} the fire, {fire.Left} left");
        if (now.Counts is double counts) next.Add($"{Hour(counts)} the count");
        string you = game.Ledger.FateOf(game.Player) == RustyWorlds.Actors.Fate.Down ? " You are down." : "";
        return $"It is {Hour(game.Clock.Now)}.{you} Burned: {now.Burned}. In the gun: {fight.InTheGun}{(now.Broken ? ", out of action" : "")}. Counted: {now.Counted?.ToString(CultureInfo.InvariantCulture) ?? "not yet"}, on the board: {now.OnTheBoard?.ToString(CultureInfo.InvariantCulture) ?? "nothing"}. Next: {(next.Count == 0 ? "nothing" : string.Join("; ", next))}.";
    }

    /// <summary>What the player reads on the board.</summary>
    internal static string Note(FightSave now) => now.OnTheBoard is ulong many ? $"\"In the store: {(many == 0 ? "nothing" : $"{many} grain")}. The clerk.\"" : "There is nothing on it.";

    internal static string Hour(double at)
    {
        TimeSpan time = TimeSpan.FromSeconds(Math.Round(at));
        return time.Days > 0 ? $"{time:hh\\:mm\\:ss} on day {time.Days + 1}" : time.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture);
    }

    internal static string? Say(Happening one) => one.What switch
    {
        "fires" => "The gun on the hill flashes, and its shot goes up very high.",
        "struck" => one.Who == CausewayMap.Gatehouse ? "A shot comes down on the gatehouse and breaks a piece out of its parapet." : "A shot comes down on the store, and it burns.",
        "burns" => "The fire takes a sack of grain.",
        "burnt out" => "The fire in the store is out.",
        "lets through" => "The checkpoint opens.",
        "counts" => $"{(one.By == Sight.Someone ? "Someone" : "The clerk")} counts what is in the store: {one.Much}.",
        _ when NoteWords.Say(one) is string said => said,
        _ when DownpourWords.Say(one) is string said => said,
        "on the board" => $"{(one.By == Sight.Someone ? "Someone" : "The clerk")} puts a note on the board.",
        _ => null,
    };
}
