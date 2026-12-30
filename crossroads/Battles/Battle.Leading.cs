using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Battles;

/// <summary>Who leads each side: what reaches them, and what they make of it.</summary>
internal sealed partial class Battle
{
    /// <summary>How far whoever leads can make out what goes on in the open, in metres, and how little smoke there has to be for it.</summary>
    internal const float SeesTo = 260, SeesThrough = .45f;

    /// <summary>How often a runner doesn't get there at all.</summary>
    internal const float RunnerLost = .04f;

    /// <summary>One of the things somebody who leads could do now.</summary>
    private sealed class Idea(string says, Worth worth, Command[] orders, string? then = null, string? relieves = null)
    {
        internal string Says { get; } = says;
        internal Worth Worth { get; } = worth;
        internal Command[] Orders { get; } = orders;
        internal string? Then { get; } = then;

        /// <summary>Whoever has asked to be relieved, and will be by this.</summary>
        internal string? Relieves { get; } = relieves;
    }

    /// <summary>Somebody runs to whoever leads this company's side, and tells them how it is there.</summary>
    private void Sends(Unit unit, string? wants, string says)
    {
        string where = unit.At == "" ? unit.Company.Order.Where : unit.At;
        if (where == "") return;
        Vector2 from = unit.Company.Where(Now), to = Ground.Sides[unit.Side].Lookout;
        double arrives = Now + 5 + Vector2.Distance(from, to) / RunsWithNews;
        if (Throw() < RunnerLost || unit.Side != 0 && Now < You.StopsRunnersUntil)
        {
            Tell("news", unit.Side, where, $"A runner sets out with \"{says}\", and never gets there.");
            return;
        }
        runners.Add(new(runnerIds++, unit.Side, Now, arrives, from, to, Looks(unit.Side, where, wants, says), null));
    }

    /// <summary>What somebody of a side makes out at a stretch just now. In smoke they guess how many the others are.</summary>
    internal Report Looks(int side, string where, string? wants, string says, bool exact = false)
    {
        int others = Fighting(where, 1 - side), own = 0;
        float off = exact ? 1 : 1 + (Throw() - .5f) * (1.1f - SightAt(where));
        List<(string, int)> there = [];
        foreach (Unit unit in At(where, side))
        {
            there.Add((unit.Name, unit.Company.Strength));
            if (unit.Fights) own += unit.Company.Strength;
        }
        return new(where, Now, holder[where], own, (int)MathF.Round(others * off / 5) * 5, wants, says, [.. there], where == Closed);
    }

    private void Arrives(Runner runner)
    {
        if (runner.News is Report news)
        {
            Mind mind = minds[runner.Side];
            Hears(mind, news);
            mind.Heard = Now;
            Tell("news", runner.Side, news.Stretch, $"{Capital(Ground.Sides[runner.Side].Name)}'s leader hears: {news.Says}.", $"it was so {Ago(news.Seen)} ago");
            mind.Looks = Math.Min(mind.Looks, Now + 8 + 12 * Throw());
        }
        if (runner.Order is Command order && Find(order.Unit) is Unit unit) Obeys(unit, order);
    }

    private string Ago(double at) => Now - at < 100 ? $"{Now - at:0} seconds" : $"{(Now - at) / 60:0} minutes";

    internal static void Hears(Mind mind, Report news)
    {
        // A wall that has come down stays down, however old the news of it is.
        if (news.Barred) mind.Barred.Add(news.Stretch);
        if (mind.Knows.TryGetValue(news.Stretch, out Report known) && known.Seen > news.Seen) return;
        mind.Knows[news.Stretch] = news;
        foreach ((string name, int strength) in news.Units) mind.Strong[name] = strength;
        if (news.Wants is null) return;
        if (news.Says.Contains("get through", StringComparison.Ordinal)) mind.Failed[news.Stretch] = mind.Failed.GetValueOrDefault(news.Stretch) + 1;
        else mind.Asked.Add(news.Wants);
    }

    /// <summary>An order has reached a company, and it does what it is told if it still can.</summary>
    private void Obeys(Unit unit, Command order)
    {
        if (unit.Stage is Stage.Runs or Stage.Away or Stage.Back or Stage.Blows or Stage.Charges || unit.Company.Strength == 0)
        {
            Tell("order", unit.Side, order.Where, $"The order for {unit.Name} finds them in no state for it.");
            minds[unit.Side].Told.Remove(unit.Name);
            return;
        }
        unit.Company.Order = new(order.Does, order.Where, Now);
        unit.Attacks = order.Does == "attack";
        if (order.Does == "go back")
        {
            if (unit.Stage is Stage.Camp || holder[unit.At] == unit.Side) return;
            Tell("order", unit.Side, unit.At, $"{Capital(unit.Name)} go back from {unit.At}, as they were told.", seen: Ours(unit) ? $"{Capital(unit.Name)} are called back." : "They go back over there, in good order.");
            GoesBack(unit);
            return;
        }
        if (unit.At == order.Where) return;
        Stretch stretch = Ground.Of(order.Where);
        Vector2 from = unit.Company.Where(Now), to = SpotOf(stretch, unit.Side);
        (unit.At, unit.Stage, unit.Asked) = (order.Where, Stage.Comes, null);
        unit.Next = Now + 15 + Vector2.Distance(from, to) / (Marches * (1 - .25 * unit.Company.Tired));
        unit.Company.SetsOut(to, Now, unit.Next);
        Tell("order", unit.Side, order.Where, $"{Capital(unit.Name)} set out for {order.Where}{(unit.Attacks ? " to take it" : "")}, {unit.Company.Strength} strong.", seen: unit.Side == 0 ? $"{Capital(unit.Name)} get up and march off, towards {order.Where}." : null);
    }

    private void Decide(Mind mind)
    {
        int side = mind.Side;
        // In the night nobody sends anybody out, whatever they are told.
        if (Now < morning)
        {
            mind.Looks = morning + 30 + 120 * Throw();
            return;
        }
        mind.Looks = Now + (55 + 35 * Throw()) * Ground.Pace;
        if (Now < mind.NobodyUntil)
        {
            mind.Looks = mind.NobodyUntil;
            return;
        }
        SeesForThemselves(mind);
        // One look may bring more than one order, but nobody sends out everybody in one breath.
        for (int orders = 0; orders < 3 && Won is null; orders++)
        {
            List<Idea> ideas = Ideas(mind);
            Idea? chosen = Best(ideas);
            if (chosen is not { } idea) break;
            string why = string.Join("; ", ideas.Where(other => other != idea && other.Worth.IsPossible).OrderByDescending(other => other.Worth.Number).Take(2).Select(other => $"{other.Says} {other.Worth}"));
            Tell("decides", side, "", $"{Capital(Ground.Sides[side].Name)}'s leader decides to {idea.Says}.", $"{idea.Worth}{(why == "" ? "" : $" (before {why})")}. They know: {Knowledge(mind)}");
            if (idea.Then == "other idea") mind.OtherIdea = true;
            if (idea.Then == "enough") mind.Enough = true;
            if (idea.Then == "go home") { Ends(1 - side, $"{Capital(Ground.Sides[side].Name)} gives up and goes."); mind.GivesUp = true; return; }
            foreach (Command order in idea.Orders) Orders(mind, order);
            if (idea.Relieves is not null) mind.Asked.Remove(idea.Relieves);
            if (idea.Then == "attack") mind.AttacksAgain = Now + Ground.Between;
        }
    }

    private Idea? Best(List<Idea> ideas)
    {
        const float least = 50;
        float best = 0;
        foreach (Idea idea in ideas) if (idea.Worth.IsPossible) best = Math.Max(best, idea.Worth.Number);
        if (best < least) return null;
        List<Idea> near = ideas.FindAll(idea => idea.Worth.IsPossible && idea.Worth.Number >= Math.Max(least, best * .85f));
        float at = Throw() * near.Sum(idea => idea.Worth.Number);
        foreach (Idea idea in near) if ((at -= idea.Worth.Number) < 0) return idea;
        return near[^1];
    }

    private void Orders(Mind mind, Command order)
    {
        if (Find(order.Unit) is not Unit unit) return;
        mind.Told[order.Unit] = order;
        mind.Asked.Remove(order.Unit);
        Vector2 from = Ground.Sides[mind.Side].Lookout, to = unit.Company.Where(Now);
        if (Throw() < RunnerLost || mind.Side != 0 && Now < You.StopsRunnersUntil)
        {
            Tell("news", mind.Side, order.Where, $"The runner with the order for {order.Unit} never gets there.");
            return;
        }
        runners.Add(new(runnerIds++, mind.Side, Now, Now + 5 + Vector2.Distance(from, to) / RunsWithNews, from, to, null, order));
    }

    private void SeesForThemselves(Mind mind)
    {
        Vector2 stands = Ground.Sides[mind.Side].Lookout;
        foreach (Stretch one in Ground.Stretches)
            if (!one.Hidden && Vector2.Distance(stands, one.Spot) <= SeesTo && SightAt(one.Name) >= SeesThrough) Hears(mind, Looks(mind.Side, one.Name, null, "seen with their own eyes"));
        foreach (Unit unit in units)
        {
            if (unit.Side != mind.Side || unit.Stage is not Stage.Camp) continue;
            mind.Strong[unit.Name] = unit.Company.Strength;
            // Somebody who never got their order is still standing there.
            if (mind.Told.TryGetValue(unit.Name, out Command told) && told.Where != "" && !runners.Exists(runner => runner.Order is Command order && order.Unit == unit.Name)) mind.Told[unit.Name] = new(unit.Name, "wait", "");
        }
    }

    /// <summary>How many of their own they take to be gone, as a share.</summary>
    internal float LostAsKnown(Mind mind) => 1 - mind.Strong.Values.Sum() / (float)BeganWith(mind.Side);

    private string Knowledge(Mind mind) => string.Join(", ", Ground.Stretches.Select(one =>
    {
        Report known = mind.Knows[one.Name];
        string who = known.Holder == mind.Side ? "ours" : known.Holder < 0 ? "nobody's" : "theirs";
        string age = known.Seen >= Now - 1 ? "now" : $"{Ago(known.Seen)} old";
        return $"{one.Name} {who}, about {known.Others} of them, {age}";
    })) + $", and {LostAsKnown(mind) * 100:0} in 100 of ours gone.";

    /// <summary>Whether a company is in the camp and fit to go out.</summary>
    private static bool Fit(Unit unit) => unit.Stage is Stage.Camp && unit.Company.Heart > .5f && unit.Company.Strength >= 8 && unit.Company.Strength >= unit.Company.Full * .3f && unit.Company.Powder >= unit.Company.Strength * 3;

    private List<Idea> Ideas(Mind mind)
    {
        int side = mind.Side;
        BattlePlan plan = Ground.Plans[side];
        List<Idea> ideas = [];
        List<Unit> fit = units.FindAll(unit => unit.Side == side && Fit(unit) && mind.Told.GetValueOrDefault(unit.Name).Where is null or "" && !runners.Exists(runner => runner.Order is Command order && order.Unit == unit.Name));
        fit.Sort((a, b) => b.Company.Strength.CompareTo(a.Company.Strength));
        Unit? next = fit.Count > 0 ? fit[0] : null;
        float lost = LostAsKnown(mind);
        // On the last day nobody leaves it at that who would go home without what they came for, and the later it gets, the more they dare.
        bool lastChance = Day == Ground.Days && Ground.Stretches.Sum(one => mind.Knows[one.Name].Holder == side ? one.Matters : mind.Knows[one.Name].Holder == 1 - side ? -one.Matters : 0) < 1;

        foreach (Stretch one in Ground.Stretches)
        {
            if (mind.OtherIdea && one.Name == plan.Leaves) continue;
            Report known = mind.Knows[one.Name];
            List<string> told = [.. mind.Told.Values.Where(order => order.Where == one.Name).Select(order => order.Unit)];
            int coming = told.Where(name => !mind.Asked.Contains(name)).Sum(name => mind.Strong.GetValueOrDefault(name));
            bool ours = known.Holder == side, wanted = plan.Attacks.Contains(one.Name) || mind.OtherIdea && (one.Name == plan.OtherIdea || one.Behind is not null && plan.Attacks.Contains(one.Behind));
            bool had = one.Holder == side && !ours;
            string? tired = told.Find(mind.Asked.Contains);

            if (tired is not null)
            {
                string says = $"send {next?.Name ?? "somebody"} to {one.Name} in place of {tired}";
                ideas.Add(new(says, next is null ? Worth.Cannot("nobody is fit to go") : mind.Enough && !ours ? Worth.Cannot("it is enough for today") : told.Count - 1 > mind.Asked.Count(told.Contains) + one.Room ? Worth.Cannot("enough are there") : ours || wanted || had
                    ? Worth.Of(60, "they have asked for it").And(12 * one.Matters, "the place matters").And(ours ? 10 : 0, "it is ours")
                    : Worth.Cannot("it isn't worth it any more"), next is null ? [] : [new(next.Name, ours ? "hold" : "attack", one.Name)], relieves: tired));
            }
            if (ours)
            {
                float short_ = known.Others - coming;
                ideas.Add(new($"send {next?.Name ?? "somebody"} to help at {one.Name}", next is null ? Worth.Cannot("nobody is fit to go")
                    : mind.Barred.Contains(one.Name) ? Worth.Cannot("nobody gets through there any more")
                    : known.Others == 0 && (coming > 0 || one.After[1 - side] is string first && mind.Knows[first].Holder == side) ? Worth.Cannot("nobody comes at it")
                    : told.Count >= one.Room + 1 ? Worth.Cannot("enough are there")
                    : Worth.Of(20 * one.Matters, "the place matters").And(Math.Clamp(short_ / 2, -40, 45), "how many more they are").And(coming == 0 ? 40 : 0, "nobody of ours is there").And(fit.Count == 1 ? -14 : 0, "they are the last who are rested"),
                    next is null ? [] : [new(next.Name, "hold", one.Name)]));
            }
            else if (wanted || had)
            {
                string? after = one.After[side];
                int need = Math.Max(known.Others, 20);
                List<Unit> go = fit.GetRange(0, Math.Min(fit.Count, Math.Max(0, one.Room - told.Count + 1)));
                int with = go.Sum(unit => unit.Company.Strength) + coming;
                ideas.Add(new($"{(had ? "take back" : "take")} {one.Name} with {string.Join(" and ", go.Select(unit => unit.Name))}", mind.Barred.Contains(one.Name) ? Worth.Cannot("nobody gets through there any more") : mind.Enough && !had ? Worth.Cannot("it is enough for today") : !had && Now < mind.AttacksAgain ? Worth.Cannot("one thing after another") : after is not null && mind.Knows[after].Holder != side ? Worth.Cannot($"{after} comes first")
                    : go.Count == 0 ? Worth.Cannot(told.Count > one.Room ? "enough are there" : "nobody is fit to go")
                    : with < need * .6f ? Worth.Cannot("they are too few for it")
                    : Worth.Of(40 * mind.Bold, "how bold they are").And(16 * one.Matters, "the place matters").And(Math.Clamp((with - need) / 3f, -20, 20), "how many more we would be")
                        .And(-10 * Math.Min(3, mind.Failed.GetValueOrDefault(one.Name)), "it has failed before").And(had ? 12 : 0, "it was ours").And(-40 * lost, "what it has cost us")
                        .And(Now - mind.Heard > 720 * Ground.Pace ? -30 : 0, "nobody has told them anything for so long").And((float)Math.Clamp((Now - mind.Heard) / 60 - 25, 0, 40), "the day is going by")
                        .And(lastChance ? (float)Math.Clamp((Now - evening + Ground.Evening - Ground.Begin) / 600 - 12, 0, 30) : 0, "there is no other day"),
                    [.. go.Select(unit => new Command(unit.Name, "attack", one.Name))], had ? null : "attack"));
            }
        }
        if (plan is { OtherIdea: string narrow, Leaves: string wide } && !mind.OtherIdea)
        {
            Report there = mind.Knows[wide];
            Command[] all = [.. mind.Told.Values.Where(order => order.Where == wide)];
            int own = all.Sum(order => mind.Strong.GetValueOrDefault(order.Unit));
            ideas.Add(new($"leave {wide} and hold {narrow} behind it", there.Holder != side ? Worth.Cannot($"{wide} is lost already") : all.Length == 0 ? Worth.Cannot("nobody is there")
                : there.Others <= own ? Worth.Cannot("they can keep it") : Worth.Of(10, "fewer can hold it").And(Math.Min((there.Others - own) / 2f, 30), "how many more they are")
                    .And(all.Any(order => mind.Asked.Contains(order.Unit)) ? 20 : 0, "they have asked for help").And(fit.Count == 0 ? 15 : 0, "nobody is fit to go"),
                [.. all.Select(order => new Command(order.Unit, "hold", narrow))], "other idea"));
        }
        else if (plan.OtherIdea is string other && !mind.OtherIdea)
        {
            int failed = plan.Attacks.Sum(name => mind.Failed.GetValueOrDefault(name));
            double begun = (Now - Ground.Begin) / 60;
            ideas.Add(new($"try it another way as well, by {other}", mind.Barred.Contains(other) ? Worth.Cannot("nobody gets through there any more") : fit.Count == 0 ? Worth.Cannot("nobody is fit to go") : failed == 0 && begun < 15 ? Worth.Cannot("the first way hasn't failed yet")
                : Worth.Of(30 * mind.Bold, "how bold they are").And(25 * Math.Min(failed, 3), "the first way has failed").And((float)Math.Min(40, begun), "how long it has gone on"), [], "other idea"));
        }
        if (!mind.Enough && plan.Day < 1)
        {
            // Those who stand before something that isn't theirs come back, and whoever has something stays there until the evening.
            Command[] back = [.. mind.Told.Values.Where(order => order.Where != "" && mind.Knows[order.Where].Holder != side).Select(order => new Command(order.Unit, "go back", order.Where))];
            float today = lost - mind.LostBefore;
            ideas.Add(new("leave it at that for today, and only keep what they have", today < plan.Day ? Worth.Cannot("the day hasn't cost enough for that") : lastChance ? Worth.Cannot("there is no other day") : Worth.Of(70, "it is enough for one day").And(200 * (today - plan.Day), "even more than that"), back, "enough"));
        }
        int thrownBack = mind.Failed.Values.Sum();
        // Nobody goes home from what they came for while they have it.
        string? has = plan.Attacks.FirstOrDefault(name => mind.Knows[name].Holder == side);
        bool silent = Now - mind.Heard > 720 * Ground.Pace && Ground.Stretches.Any(one => mind.Told.Values.Any(order => order.Where == one.Name));
        float most = plan.GivesUpAt * (mind.Fell ? plan.Second : 1) * (silent ? .6f : 1) * (has is null ? 1 : 1.4f);
        ideas.Add(new("give it up and go home", lost < most && (has is not null || lost < most / 2 || thrownBack < 5 || fit.Count > 1) ? Worth.Cannot(has is null ? "it hasn't cost enough for that" : $"they have {has}")
            : Worth.Of(30, "it has cost a lot").And(150 * lost, "how many are gone").And(6 * Math.Min(thrownBack, 8), "how often we were thrown back").And(fit.Count == 0 ? 15 : 0, "nobody is fit to go any more"), [], "go home"));
        return ideas;
    }
}
