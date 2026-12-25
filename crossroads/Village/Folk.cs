using RustyWorlds.Actors;
using RustyWorlds.Handling;

namespace Crossroads.Village;

/// <summary>
/// The part of everyone here that says what the player can do with them as they are now: search a body, help someone up, make
/// peace with them, ask them along, part from them, or give yourself up to the guard. Nobody else here deals with anyone.
/// </summary>
/// <param name="village">Where they are.</param>
/// <param name="who">Who they are.</param>
/// <param name="person">Whether they are somebody to talk to. Of an animal or a raider only the body is of any use.</param>
internal sealed class Folk(Village village, ActorId who, bool person) : IOffersUses
{
    // "help" is what the player types to see the list of commands.
    private static readonly Verb Search = new("search", "Searches a body, and takes everything it has."), Aid = new("aid", "Gives someone who is down a hand up."),
        Peace = new("peace", "Makes peace with someone who has something against you."), Invite = new("invite", "Asks someone along."), Part = new("part", "Parts from someone who is with you."),
        Surrender = new("surrender", "Gives yourself up to the guard, who locks you up for 30 days. After that nobody has anything against you.") { Takes = Village.Imprisoned };
    private static readonly Verb[] OfPeople = [Search, Aid, Peace, Invite, Part], OfTheGuard = [.. OfPeople, Surrender], OfAnyBody = [Search];

    public IReadOnlyList<Verb> Verbs => who == village.Guard ? OfTheGuard : person ? OfPeople : OfAnyBody;

    /// <summary>The dead can be searched, and what else there is it leaves out for them itself.</summary>
    public bool ForTheDead => true;

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (asking.Who != village.Player) return;
        Fate fate = village.Ledger.FateOf(who);
        if (fate == Fate.Dead) uses.Add(new(Search, "Search"));
        else if (!person) return;
        else if (fate == Fate.Down) uses.Add(new(Aid, "Help up"));
        else if (village.Ledger.Holds(who, village.Player) == Attitude.Hostile) uses.Add(new(Peace, "Make peace"));
        else if (village.Ledger.WhereaboutsOf(who)?.With == village.Player) uses.Add(new(Part, "Part"));
        else uses.Add(new(Invite, "Ask along"));
        if (who == village.Guard && fate == Fate.Alive && village.Wanted) uses.Add(new(Surrender, "Give yourself up"));
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (verb == Surrender)
        {
            village.Hours.LockUp();
            return null;
        }
        (string what, string? with, string? why) = ("", (string?)null, (string?)null);
        if (verb == Search) (what, with) = ("search", $"{village.Search(who)}");
        else if (verb == Aid) (what, why) = ("help", village.Help(who) ? "up" : "down");
        else if (verb == Peace) what = Did(village.MakePeace, "peace");
        else if (verb == Invite) what = Did(village.Join, "company");
        else what = Did(village.Part, "parting");
        village.Tell(what, who, village.NameOf(asking.Who), with, why);
        return null;
    }

    private string Did(Action<ActorId> deal, string kind)
    {
        deal(who);
        return kind;
    }
}
