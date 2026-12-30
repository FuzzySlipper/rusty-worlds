using System.Numerics;
using Crossroads.Battles;
using Crossroads.Ring;
using RustyWorlds.Actors;

namespace Crossroads.Skirmish;

/// <summary>What a save has of one soldier beside their company's own record.</summary>
/// <param name="Off">Where they stand, counted from their company's middle.</param>
/// <param name="Borne">How many hits they have borne.</param>
/// <param name="At">Whom they are at while they are only counted, by that one's place in the list of all, or -1.</param>
/// <param name="Lies">Where they fell, once they have.</param>
/// <param name="Ready">When they may strike again, on the battle's clock.</param>
/// <param name="Fled">Where they are, once they have run.</param>
/// <param name="Heart">Their heart, also while they can't lose it.</param>
/// <param name="Since">Since when they are a number again, on the battle's clock.</param>
internal readonly record struct OneState(Vector2 Off, float Yaw, int Borne, int At, Vector2? Lies, double Ready, Vector2? Fled, CourageState Heart, double Since);

/// <summary>
/// One soldier of a company, wherever they are. They are a number, or a person near the player, or they have fallen, and always exactly one of the three. Whoever has run is a number
/// or a person too, but doesn't count for their company until they come back. While they are a
/// person, where they stand and what they have borne is in the roster, and here is only what they came with. Everything else about them is here and nowhere else.
/// </summary>
internal sealed class One(Company of, int number, int index, CourageValues lines)
{
    internal Company Of => of;
    internal int Number => number;
    internal int Index => index;
    internal Vector2 Off { get; set; }
    internal float Yaw { get; set; }
    internal int Borne { get; set; }
    internal int At { get; set; } = -1;
    internal Vector2? Lies { get; set; }

    /// <summary>Where they are, once they have run, and null while they are with their company. A company that marches doesn't take them along.</summary>
    internal Vector2? Fled { get; set; }
    internal Courage Heart { get; } = new(lines);

    /// <summary>Whether they can lose heart now. While they can't, it stays as it was, and they fight as if they had never wavered.</summary>
    internal bool HasHeart { get; set; }
    internal bool Wavers => HasHeart && Heart.Is == RustyWorlds.Actors.Heart.Wavering;

    /// <summary>When they may strike again, on the battle's clock. A person has that in mind (<see cref="Soldier.Waits"/>), and it goes along both ways.</summary>
    internal double Ready { get; set; }

    /// <summary>Since when they are a number again. They go only for the rest of the round in which that was.</summary>
    internal double Since { get; set; }

    /// <summary>Whether they are a person now, and whether they are to be only a number as soon as no blow of theirs or at them is under way.</summary>
    internal bool IsNear { get; set; }
    internal bool Leaves { get; set; }
    /// <summary>Whether they can fight, and whether they are on the field at all and on their feet.</summary>
    internal bool Stands => of.Stands(number);
    internal bool IsHere => Stands || Fled is not null;
    internal string Name { get; } = $"{of.Name} {number}";
}

/// <summary>What a save has of a person near the player that no other part of it has. The player is -1.</summary>
/// <param name="Stands">Where they are, with the turn as it is kept and not as an angle, which would lose its last digit each time.</param>
/// <param name="Turns">How fast they are turning just then between two blows. A blow under way has that in its own part.</param>
internal sealed record NearState(int One, Spot Stands, double Health, DoingState Doing, LungeState Turns, GuardState Guard)
{
    public MindState? Mind { get; init; }

    /// <summary>Whether they are to be only a number once no blow is under way. Until then they begin none, and so they mustn't after loading.</summary>
    public bool Leaves { get; init; }
}

internal readonly record struct MindState(uint Dice, BreathSave Breath, ActorId? At, float Looks, float Waits, bool Struck, float RaisesAt, float AnswersIn, float KeepsUp, int Toward);

/// <summary>What one soldier who is a person has in mind and what they have left. It is a part of theirs, beside their <see cref="Doing"/>.</summary>
internal sealed class Soldier(One one, uint dice)
{
    internal One One => one;
    internal Dice Dice { get; } = new(dice);
    internal Breath Breath { get; } = new();

    /// <summary>Whom they go for, and in how long they look round again.</summary>
    internal ActorId? At { get; set; }
    internal float Looks { get; set; }

    /// <summary>The number they walk up to while nobody who is a person is nearer, by their place in the list of all, or -1.</summary>
    internal int Toward { get; set; } = -1;

    /// <summary>In how long they may strike again, and whether a blow of theirs is still to be waited after.</summary>
    internal float Waits { get; set; }
    internal bool Struck { get; set; }

    /// <summary>At what is left of the wait they raise their guard, and in how long they answer a blow with it, or below 0 for neither. And how long they keep it up.</summary>
    internal float RaisesAt { get; set; } = -1;
    internal float AnswersIn { get; set; } = -1;
    internal float KeepsUp { get; set; }

    internal MindState State
    {
        get => new(Dice.State, Breath.Save(), At, Looks, Waits, Struck, RaisesAt, AnswersIn, KeepsUp, Toward);
        set
        {
            (Dice.State, At, Looks, Waits, Struck, RaisesAt, AnswersIn, KeepsUp, Toward) = (value.Dice, value.At, value.Looks, value.Waits, value.Struck, value.RaisesAt, value.AnswersIn, value.KeepsUp, value.Toward);
            Breath.Restore(value.Breath);
        }
    }
}
