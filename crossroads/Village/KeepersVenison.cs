using RustyWorlds.Actors;
using RustyWorlds.Questing;

namespace Crossroads.Village;

/// <summary>
/// The keeper asks for venison once the player has slept well and is about in the village by day, and takes it when they come to the
/// stall with it. By noon of the day after tomorrow it is too late. If the keeper dies it is for the cousin who keeps the stall then, and with
/// both dead nobody wants it any more.
/// </summary>
internal static class KeepersVenison
{
    internal const string Name = "the keeper's venison", Asks = "she asks", Brought = "it is brought", Noon = "noon", Kept = "kept", TooLate = "too late", NobodyWants = "nobody wants it any more", Keeper = "keeper", TakenUp = "the cousin takes it up";

    /// <summary>How many she asks for, and how many coins she pays.</summary>
    internal const int Wanted = 2, Pays = 5;

    /// <summary>A game saved before quests had parts goes on with the keeper as the one who wants it.</summary>
    internal sealed class Rules : IQuestRules
    {
        public bool Knows(string asker, Quest quest) => false;
        public QuestState? Changed(QuestState saved, string why) => saved.Kind == Name && saved.Parts.Count == 0 ? saved with { Parts = [new(Keeper, Keeper, saved.Began)] } : null;
    }

    // Both wait for daylight, which nobody tells, so they are asked at every look.
    internal static QuestKind Kind(Village village, Hours hours)
    {
        return new(Name, [Kept, TooLate, NobodyWants],
        [
            new(Asks, _ => hours.IsAbout && hours.Dealings.Nights > 0, quest => village.Tell("errand", village.Player, village.NameOf(village.Of(quest[Keeper]!)), "venison", "asked", quest.Until(Noon)))
            {
                Opens = [Brought], Starts = [Noon], Needs = "a night slept well, and to be about in the village by day",
            },
            new(Brought, _ => hours.IsAbout && hours.AtTheStall && village.CanDeliver("venison", Wanted), _ =>
            {
                if (!village.Deliver("venison", Wanted, Pays)) throw new InvalidOperationException("The venison couldn't be handed over.");
                Told("kept");
            })
            {
                AtFirst = false, Ends = Kept, Needs = $"to be at the stall by day with {Wanted} venison, and somebody there to take them", Brings = _ => village.HaveDelivery("venison", Wanted),
            },
        ])
        {
            Nothing = NobodyWants,
            // Whether somebody is dead nobody tells, so it is asked at every look too.
            Parts = [new(Keeper, static _ => [Keeper], null) { Shared = true, IsLost = (_, who) => !IsUp(who), Losses = [new(TakenUp) { Another = _ => IsUp("cousin") ? ["cousin"] : [] }, new("nobody is left at the stall", then: quest => { if (quest.Has(Asks)) Told("nobody"); }) { Ends = NobodyWants }] }],
            Limits = [new(Noon, _ => (Math.Floor(hours.Now / VillageMap.Day) + 2) * VillageMap.Day + 12 * Hours.Hour, "she cooks it then") { Ends = TooLate, Then = _ => Told("too late") }],
        };

        bool IsUp(string who) => village.Ledger.FateOf(village.Of(who)) != Fate.Dead;
        void Told(string why) => village.Tell("errand", village.Player, with: "venison", why: why);
    }
}
