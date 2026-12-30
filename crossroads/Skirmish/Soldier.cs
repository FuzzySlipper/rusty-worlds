using Crossroads.Battles;
using Crossroads.Ring;
using RustyWorlds.Actors;

namespace Crossroads.Skirmish;

/// <summary>What one soldier who is a person near you has in mind and what they have left. It is a part of theirs, beside their <see cref="Doing"/>.</summary>
internal sealed class Soldier(Company of, int number, uint dice)
{
    internal Company Of => of;
    internal int Number => number;
    internal Dice Dice { get; } = new(dice);
    internal Breath Breath { get; } = new();

    /// <summary>Whom they go for, and in how long they look round again.</summary>
    internal ActorId? At { get; set; }
    internal float Looks { get; set; }

    /// <summary>In how long they may strike again, and whether a blow of theirs is still to be waited after.</summary>
    internal float Waits { get; set; }
    internal bool Struck { get; set; }

    /// <summary>At what is left of the wait they raise their guard, and in how long they answer a blow with it, or below 0 for neither. And how long they keep it up.</summary>
    internal float RaisesAt { get; set; } = -1;
    internal float AnswersIn { get; set; } = -1;
    internal float KeepsUp { get; set; }
}
