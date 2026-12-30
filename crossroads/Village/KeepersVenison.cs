using RustyWorlds.Questing;

namespace Crossroads.Village;

/// <summary>
/// The keeper asks for venison once the player has slept well and is about in the village by day, and takes it when they come to the
/// stall with it. By noon of the day after tomorrow it is too late.
/// </summary>
internal static class KeepersVenison
{
    internal const string Name = "the keeper's venison", Asks = "she asks", Brought = "it is brought", Noon = "noon", Kept = "kept", TooLate = "too late";

    /// <summary>How many she asks for, and how many coins she pays.</summary>
    internal const int Wanted = 2, Pays = 5;

    // Both wait for daylight, which nobody tells, so they are asked at every look.
    internal static QuestKind Kind(Village village, Hours hours)
    {
        return new(Name, [Kept, TooLate],
        [
            new(Asks, _ => hours.IsAbout && hours.Dealings.Nights > 0, quest => village.Tell("errand", village.Player, village.NameOf(village.Keeper), "venison", "asked", quest.Until(Noon)))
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
            Limits = [new(Noon, _ => (Math.Floor(hours.Now / VillageMap.Day) + 2) * VillageMap.Day + 12 * Hours.Hour, "she cooks it then") { Ends = TooLate, Then = _ => Told("too late") }],
        };

        void Told(string why) => village.Tell("errand", village.Player, with: "venison", why: why);
    }
}
