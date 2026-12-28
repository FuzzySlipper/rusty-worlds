using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>One place on the screen for something that is worn.</summary>
/// <param name="Id">Which of the places that <see cref="IWearRules.PlacesOf"/> has for the player.</param>
/// <param name="Name">What the player calls it: "Left hand".</param>
/// <param name="Column">Where it stands beside the pack, counted from 0. No two stand in the same spot.</param>
/// <param name="Row">See there.</param>
public sealed record GearPlace(EquipmentSlotId Id, string Name, int Column, int Row);

/// <summary>What a game decides about the places for what the player wears, beside their pack.</summary>
public interface IGearRules
{
    /// <summary>The places, in the order in which they are read out. It stays the same list.</summary>
    IReadOnlyList<GearPlace> Places { get; }

    /// <summary>
    /// With which of the things that can be done with it (<see cref="IPackUseRules"/>) something gets on, or null for what isn't worn. For a coat that is "wear", and for a
    /// torch out of a pile "light". Which place was meant is in <see cref="Portion.Worn"/>, for <see cref="Wearing.PutOn(in Lot, EquipmentSlotId?)"/> and
    /// <see cref="Wearing.Light"/>.
    /// </summary>
    Verb? PutsOn(in Lot lot);

    /// <summary>With which of them it comes off.</summary>
    Verb TakesOff { get; }
}

/// <summary>
/// The places for what the player wears, beside their pack in <see cref="Search"/>. What is put there goes on, and what is taken from there
/// comes off, by the same uses as from the pack: they take as long, and are refused in the same words.
/// <para>What is worn lies apart in such a pack (<see cref="Containers.Container.WearsApart"/>), so that it is in one place and not in two.</para>
/// </summary>
/// <param name="wearing">What everybody wears.</param>
/// <param name="rules">What the game decides.</param>
public sealed class Gear(Wearing wearing, IGearRules rules)
{
    /// <summary>What is said of a place that something doesn't belong in.</summary>
    public string DoesNotGo { get; init; } = "That doesn't go there.";

    /// <summary>What is said to whoever carries something there straight out of a chest.</summary>
    public string TakeItFirst { get; init; } = "Take it first.";

    /// <summary>What is said of another place for what is worn already.</summary>
    public string IsWornAlready { get; init; } = "You are wearing it already.";

    public IReadOnlyList<GearPlace> Places => rules.Places;
    internal Verb TakesOff => rules.TakesOff;
    internal Lot? In(HoldsThings pack, int place) => wearing.In(pack, rules.Places[place].Id);
    internal bool IsWorn(in Lot lot) => wearing.IsWorn(lot);

    /// <summary>With what somebody puts one of their own things on, or null for what isn't worn.</summary>
    internal Verb? PutsOn(in Lot lot) => rules.PutsOn(lot);

    /// <summary>With what somebody puts one of their own things in a place, or null when it doesn't go there.</summary>
    internal Verb? PutsOn(in Lot lot, int place) => rules.PutsOn(lot) is Verb verb && wearing.Goes(lot, rules.Places[place].Id) ? verb : null;
}

/// <summary>A place for something that is worn, and what is in it now, or null for nothing. What takes two places is in both.</summary>
public readonly record struct WornPlace(GearPlace Place, SearchLine? Line);
