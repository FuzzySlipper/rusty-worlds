using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Questing;

namespace Crossroads.Village;

/// <summary>
/// The part of everyone here that says what the player can do with them as they are now: help someone up, make
/// peace with them, ask them along, part from them, give yourself up to the guard, or talk with him about the robber. Nobody else here deals with anyone.
/// A body is searched like any other thing that holds something (<see cref="HoldsThings"/>).
/// </summary>
/// <param name="village">Where they are.</param>
/// <param name="who">Who they are.</param>
/// <param name="person">Whether they are somebody to talk to. With an animal or a raider there is nothing to be done.</param>
internal sealed class Folk(Village village, ActorId who, bool person) : IOffersUses
{
    // "help" is what the player types to see the list of commands.
    private static readonly Verb Aid = new("aid", "Gives someone who is down a hand up."),
        Peace = new("peace", "Makes peace with someone who has something against you."), Invite = new("invite", "Asks someone along."), Part = new("part", "Parts from someone who is with you."),
        Surrender = new("surrender", "Gives yourself up to the guard, who locks you up for 30 days. After that nobody has anything against you.") { Takes = Village.Imprisoned };
    private static readonly Verb Yes = new("yes", "Tells the guard that you will see to the robber."), No = new("no", "Tells the guard that the robber is nothing for you."), Report = new("report", "Tells the guard how it stands with the robber."),
        Escort = new("escort", "Says that you will take the trader to the stall.");
    private static readonly Verb[] OfPeople = [Aid, Peace, Invite, Part], OfTheGuard = [.. OfPeople, Surrender], WithRobbers = [.. OfTheGuard, Yes, No, Report], OfTheHeld = [.. OfPeople, Escort];

    public IReadOnlyList<Verb> Verbs => who == village.Guard ? village.HasRobbers ? WithRobbers : OfTheGuard : !person ? [] : village.HasRobbers && village.IsHeld(who) ? OfTheHeld : OfPeople;

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.Who != village.Player || !person) return;
        Fate fate = village.Ledger.FateOf(who);
        // Whoever is held has only one thing to ask of anybody.
        if (village.HasRobbers && village.IsHeld(who))
        {
            if (fate == Fate.Alive) uses.Add(new(Escort, "Take her to the stall"));
            return;
        }
        Quest? robbery = who == village.Guard && fate == Fate.Alive && village.Ledger.Holds(who, village.Player) != Attitude.Hostile && village.Hours.Robbery is { IsOpen: true, Asker: not null } open && !open.IsKnown ? open : null;
        bool done = robbery?.Has(RobberOnTheMoor.IsDead) is true;
        if (done) uses.Add(new(Report, "Tell him the robber is dead"));
        else if (robbery?.Answer is QuestAnswer.None or QuestAnswer.No)
        {
            uses.Add(new(Yes, "\"I'll see to the robber\""));
            if (robbery.Answer == QuestAnswer.None) uses.Add(new(No, "\"Not me\""));
        }
        if (fate == Fate.Down) uses.Add(new(Aid, "Help up"));
        else if (village.Ledger.Holds(who, village.Player) == Attitude.Hostile) uses.Add(new(Peace, "Make peace"));
        else if (village.Ledger.WhereaboutsOf(who)?.With == village.Player) uses.Add(new(Part, "Part"));
        else uses.Add(new(Invite, "Ask along"));
        if (who == village.Guard && fate == Fate.Alive && village.Wanted) uses.Add(new(Surrender, "Give yourself up"));
        if (robbery is not null && !done) uses.Add(new(Report, "Tell him how it stands"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (verb == Surrender)
        {
            village.Hours.LockUp();
            return null;
        }
        if (verb == Yes || verb == No || verb == Report || verb == Escort)
        {
            village.Hours.Deals(verb == Yes ? QuestAnswer.Yes : verb == No ? QuestAnswer.No : null, verb == Escort ? who : null);
            return null;
        }
        (string what, string? why) = ("", (string?)null);
        if (verb == Aid) (what, why) = ("help", village.Help(who) ? "up" : "down");
        else if (verb == Peace) what = Did(village.MakePeace, "peace");
        else if (verb == Invite) what = Did(village.Join, "company");
        else what = Did(village.Part, "parting");
        village.Tell(what, who, village.NameOf(asking.Who), why: why);
        return null;
    }

    private string Did(Action<ActorId> deal, string kind)
    {
        deal(who);
        return kind;
    }
}
