using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// An enemy who answers to what you do, while the ring's switch for it is on. He chooses from <see cref="ByReasons"/>, by what he has seen of you (<see cref="Sight"/>). How his blows go, how
/// long they take, how long he waits between them and whose turn it is stay as they are without it.
/// </summary>
internal sealed partial class Fighter
{
    /// <summary>How far off his facing somebody may be at whom something big can still sweep, in radians.</summary>
    private const float ReachesAside = 1.1f;

    /// <summary>From how far off his facing he doesn't see you, in radians.</summary>
    private const float Behind = 1.75f;

    /// <summary>From how fast you count as going anywhere, in metres a second.</summary>
    private const float Walks = .8f;

    /// <summary>How many of your blows he forgets in a second.</summary>
    private const float Forgets = .4f;

    private readonly Sight sight = new();
    private Chooser<Faced>? reasons, leftReasons;
    private ChooserValues? how;
    private int howOf = -1;

    // Whether he has just been at something, whether he could begin a blow at the last moment, and whether he was free or behind his guard then.
    private bool fresh, might, thought;

    // What he took from his next wait to use a moment, how often he went back from your arm since his last blow, and for how long a spell of yours has been coming at him.
    private float borrowed, coming;
    private int fooled;

    // How many blows of yours he has seen lately. It fades.
    private float blowsOfYours;

    // How many blows lately got through to him although his guard was up. It fades as well.
    private float failed;

    private void GuardFails() => failed = MathF.Min(3, failed + 1);

    /// <summary>Whether he answers to what you do. One who shoots goes by the dice as before.</summary>
    private bool Thinks => (fight.Values.Minds || Has) && !Kind.Shoots;

    /// <summary>What he does with his feet or his guard, if he chose anything of the kind.</summary>
    internal Does Moving => Thinks && reasons?.Chosen is Act act ? act.Does : Does.None;

    /// <summary>What he has seen of you.</summary>
    internal YourBody SeenOfYou => sight.Seen;

    /// <summary>Where he has seen you to be.</summary>
    internal YourPlace SeenAt => sight.At;

    /// <summary>What he chose, what it was worth and why, and what came second, for over his head.</summary>
    internal string OverHead
    {
        get
        {
            if (Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down || IsOut) return "";
            string heart = Heart is not { } his || his.Why() is null ? "" : $"{(his.FightsOn ? "nowhere to go" : his.Is.ToString().ToLowerInvariant())}\n{his.Sum}", acts = Thinks && Bout == Bout.Fights ? overHead : "";
            return heart.Length == 0 || acts.Length == 0 ? heart + acts : $"{heart}\n{acts}";
        }
    }
    private string overHead = "";

    /// <summary>In how long he looks again, or has seen something new. Never while he can do neither, or the fight would go on in the smallest of steps.</summary>
    private float ThinksIn => !Thinks || reasons is null || Bout != Bout.Fights || !(Is == DoingIs.Free || Is == DoingIs.Guard && GuardIs == GuardIs.Up) ? float.PositiveInfinity
        : MathF.Max(1e-4f, MathF.Min(reasons.Until, watches ? sight.Until(Mine.Thinks.Sees) : float.PositiveInfinity));

    // Whether he could see you at the last moment.
    private bool watches;

    private Chooser<Faced> Reasons
    {
        get
        {
            Act[] list = ByReasons.For(Mine.Kind)!;
            reasons ??= new(list, HowHeChooses, dice);
            reasons.List = list;
            reasons.Values = HowHeChooses;
            return reasons;
        }
    }

    private ChooserValues HowHeChooses
    {
        get
        {
            if (how is null || howOf != fight.Values.Revision) (how, howOf) = (new() { Nearly = 1 - Mine.Thinks.Chance, Answers = Mine.Thinks.Sees }, fight.Values.Revision);
            return how;
        }
    }

    /// <summary>What your body shows to him now.</summary>
    private YourBody YouShow()
    {
        Vector3 to = (Feet - fight.You) with { Y = 0 }, going = fight.Going with { Y = 0 };
        float fast = going.Length(), along = to.LengthSquared() < 1e-6f || fast < Walks ? 0 : Vector3.Dot(Vector3.Normalize(to), going) / fast;
        YourSide yours = fight.Yours;
        return new(yours.GuardIs is GuardIs.Rising or GuardIs.Up,
            yours.IsOpen || yours.Is == DoingIs.Recovery ? YourArm.ComesBack : !yours.Strikes ? YourArm.Still : yours.Hard ? YourArm.BackHard : YourArm.Back,
            fast < Walks ? YourFeet.Still : along > .6f ? YourFeet.ComeNearer : along < -.6f ? YourFeet.GoBack : YourFeet.GoRound,
            fight.Unseen(this), fight.Casting is { } casting && (casting.Yours.IsUnderWay || Casting.KeepsUp(casting.Yours) is not null));
    }

    /// <summary>Where you are now, and which way you face.</summary>
    private YourPlace YouAre()
    {
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        float far = to.Length(), likes = Values.Threatens;
        return Is(YourPlace.FarOff, far > likes + Kind.Name switch { RingValues.Giant => 1.3f, RingValues.Mage => 1.5f, RingValues.Rat => 1.2f, _ => 1 })
            | Is(YourPlace.OutOfReach, far > likes + .4f)
            | Is(YourPlace.WellAway, far > likes - 1)
            | Is(YourPlace.TooNear, far < likes - 1.5f)
            | Is(YourPlace.AtHand, far < 4)
            | Is(YourPlace.AtHisSide, Off > .3f)
            | Is(YourPlace.LeavesYouBare, MathF.Abs(Guard.Off(fight.You, fight.Looks, Feet)) > fight.Values.Guard.Covers)
            | Is(YourPlace.FacesRight, Vector3.Dot(new(-to.Z, 0, to.X), fight.Looks) > 0)
            // As fast as his beam turns after you.
            | Is(YourPlace.WayOut, fight.Values.KeptOf(Casting.Beam).Turns * far < RingValues.Cameras[fight.Values.Camera].Speed);

        static YourPlace Is(YourPlace what, bool so) => so ? what : YourPlace.None;
    }

    /// <summary>He looks at you, whatever he is at, if nothing is between and you aren't behind him.</summary>
    private void Watches(float seconds)
    {
        reasons?.Step(seconds);
        if (Is is not (DoingIs.Free or DoingIs.Guard)) thought = false;
        blowsOfYours = MathF.Max(0, blowsOfYours - Forgets * seconds);
        failed = MathF.Max(0, failed - Forgets * seconds);
        YourArm was = sight.Seen.Arm;
        watches = Stands && !Turned(Behind) && fight.Free(Middle, fight.YourMiddle);
        if (!watches) return;
        sight.Looks(YouAre(), seconds, Mine.Thinks.Sees);
        if (!sight.Looks(YouShow(), seconds, Mine.Thinks.Sees)) return;
        if (was != YourArm.ComesBack && sight.Seen.Arm == YourArm.ComesBack) blowsOfYours = MathF.Min(3, blowsOfYours + 1);
        reasons?.Happens();
    }

    private float Off => MathF.Abs(MathF.IEEERemainder(Facing.Yaw((fight.You - Feet) with { Y = 0 }, Yaw) - Yaw, MathF.Tau));
    private bool Turned(float from) => Off > from;

    /// <summary>
    /// Between two blows, when he answers to what you do. He looks again when he has seen something new, when he may strike, when he is over with something, and otherwise three times a second.
    /// </summary>
    private void Answers(float seconds)
    {
        wait -= seconds;
        if (!thought)
        {
            // Whatever he was at is over, or was taken from him.
            Reasons.Ends();
            (thought, might, raisesAt, answersIn, spell) = (true, false, -1, -1, null);
        }
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        float far = to.Length();
        Turns(seconds);
        if (far < .01f) return;
        Vector3 way = to / far, beside = new(-way.Z, 0, way.X);
        bool sees = fight.Free(Middle, fight.YourMiddle);
        Goes(way, beside, far, sees, seconds);
        Threat.LetsGo();
        Faced now = LooksAtYou(far, sees);
        if (now.WhyNot is null != might)
        {
            might = !might;
            if (might) Reasons.Happens();
        }
        if (!Reasons.IsDue) return;
        Reasons.Look(now);
        fresh = false;
        Says();
        if (Reasons.Chosen is not Act act) return;
        if (act.Does == Does.Back && Reasons.For == 0 && (Kind.Casts || now.You.Arm is YourArm.Back or YourArm.BackHard)) fooled++;
        if (act.Does == Does.Guard) RaisesGuard(Values.Guard.Lasts);
        else if (act.Spell is string casts) Begins(casts);
        else if (act.Blow is Blow blow) Begins(blow);
    }

    /// <summary>Behind his guard. He keeps it up for as long as it is good for something, and no longer than he always did.</summary>
    private void AnswersGuarding()
    {
        if (!Reasons.IsDue) return;
        Vector3 to = (fight.You - Feet) with { Y = 0 };
        Faced now = LooksAtYou(to.Length(), fight.Free(Middle, fight.YourMiddle)) with { Guarding = true, WhyNot = "his guard is up" };
        Reasons.Look(now);
        Says();
        // One that is up stays up for the blow that he sees coming.
        if (now.You.Arm is YourArm.Back or YourArm.BackHard) keepsUp = MathF.Max(keepsUp, Into + .4f);
        if (Reasons.Chosen is not Act { Does: Does.Lower }) return;
        OwnGuard.Release();
        Guards(0);
    }

    /// <summary>His feet, by what he has chosen. He goes at his own pace, and only a dart, a charge and a step back are quicker.</summary>
    private void Goes(Vector3 way, Vector3 beside, float far, bool sees, float seconds)
    {
        Does moves = Moving;
        float wants = far - Values.Threatens - Shies - (moves == Does.Back ? Kind.Name == RingValues.Rat ? 1.6f : 1 : 0), pace = Kind.Pace * seconds;
        float quick = moves switch { Does.Back => Kind.Name == RingValues.Rat ? 1.8f : 1.25f, Does.Charge => 2.2f, _ => 1 };
        Vector3 at = Feet;
        if (MathF.Abs(wants) > Near) Move(way * Math.Clamp(wants, -pace * quick, pace * quick));
        // Round what is in his way he goes to the side, and so he does to come to where your guard doesn't cover you, and away from another of them.
        if (!sees && Vector3.DistanceSquared(at, Feet) < 1e-8f) Move(beside * pace);
        else if (Aside(way, beside) is not 0 and float side) Move(beside * (side * pace));
        else if (moves == Does.Round) Move(beside * ((sight.At & YourPlace.FacesRight) != 0 ? -pace : pace));
    }

    // Whether he can begin a blow now goes by where you really are. What it is worth goes by what he has seen.
    private Faced LooksAtYou(float far, bool sees)
    {
        float off = Off, late = -wait;
        YourBody you = sight.Seen;
        // A moment in which you leave yourself open he may take a little early. What he takes comes off nothing: his next wait is longer by it.
        bool opening = you.Arm == YourArm.ComesBack || you.Away, big = Kind.Name == RingValues.Giant;
        bool charges = Moving == Does.Charge;
        string? why = wait > (opening ? Mine.Waits / 2 : 0) ? "he has just struck, and waits" : !sees ? "something is between" : far - Values.Threatens > .3f ? "you are too far away" : off > (big ? ReachesAside : Faces) ? "he doesn't face you"
            : (Kind.Casts || Kind.Shoots) && fight.InLine(this) is not null ? "another of them is in the way" : IsSpellsword && !fight.Values.TwoHands && SpellDoing.IsActing ? "his other hand is at a spell" : null;
        bool bolt = false, fireball = false, beam = false;
        if (why is null)
        {
            if (Kind.Casts)
            {
                (bolt, fireball, beam) = (HasTurn(Casting.Bolt), HasTurn(Casting.Fireball), HasTurn(Casting.Beam));
                if (bolt || fireball || beam) Threat.LetsGo();
                else why = "it is not his turn";
            }
            else if (!fight.Pressure.HasTurn(Threat, HisTimes().HitsAt, -wait, Values.Waits + Values.WaitsLonger / 2, fight.Coming())) why = "it is not his turn";
        }
        return new(Mine, you, sight.At, why, late, fresh, false, !Kind.Guards ? "he has none" : OwnGuard.IsUp ? "it is on its way" : OwnGuard.Out && breath.Left(HisBreath) < As.Values.Again ? "he is out of breath" : As.Forbids,
            fooled, Math.Clamp(blowsOfYours - 1, 0, 1), failed, fight.Values.Tactical, bolt, fireball, beam) { Wavers = Wavers };

        bool HasTurn(string casts) => fight.Casting is Casting casting && fight.Pressure.HasTurn(Threat, casting.WouldHurtIn(this, casts), -wait, Values.Waits + Values.WaitsLonger / 2, fight.Coming());
    }

    /// <summary>He begins the spell that he has chosen just now, so he has the turn.</summary>
    private void Begins(string casts)
    {
        bool unseen = fight.Unseen(this);
        float early = MathF.Max(0, wait);
        if (fight.Casting is not Casting casting || !casting.Begins(this, casts)) return;
        (borrowed, fooled, whyHeActs) = (early, 0, Because());
        fight.Tell(unseen ? "casts behind" : "casts", this);
    }

    private void Says()
    {
        if (!Explains && !fight.Values.Reasons) return;
        whyHeWaits = whyHeActs = Because();
        overHead = Reasons.Chosen is not Act act ? "" : Short(act);
    }

    private string? Because() => Explains ? Reasons.Why() : null;

    // Over his head there is no room for all of it: what he does, with its worth and reasons, and what came second.
    private string Short(Act act)
    {
        IReadOnlyList<Choice<Faced>> list = Reasons.List;
        (int own, int second) = (-1, -1);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == act) own = i;
            else if (Reasons.WorthOf(i) is { IsPossible: true, Number: > 0 } worth && (second < 0 || worth.Number > Reasons.WorthOf(second).Number)) second = i;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{act.Name}\n{Reasons.WorthOf(own)}{(second < 0 ? "" : $"\nor: {list[second].Name}, {Reasons.WorthOf(second).Number:0}")}");
    }

    /// <summary>What a save keeps of how he thinks, or null if the switch was never on.</summary>
    private ThinksSave? Thought => reasons is null ? null : new(sight.Save(), reasons.State, leftReasons?.State, fresh, might, thought, borrowed, coming, fooled, blowsOfYours, watches, failed);

    private void Restore(ThinksSave saved)
    {
        sight.Restore(saved.Sight);
        Reasons.State = saved.Reasons;
        if (saved.LeftHand is not null) LeftReasons.State = saved.LeftHand;
        (fresh, might, thought, borrowed, coming, fooled, blowsOfYours, watches, failed) = (saved.Fresh, saved.Might, saved.Thought, saved.Borrowed, saved.Coming, saved.Fooled, saved.BlowsOfYours, saved.Watches, saved.Failed);
    }

    private Chooser<Faced> LeftReasons => leftReasons ??= new(ByReasons.LeftHand, HowHeChooses, dice);
}

/// <summary>What a save keeps of how an enemy thinks who answers to what you do.</summary>
internal sealed record ThinksSave(SightSave Sight, ChoosingState Reasons, ChoosingState? LeftHand, bool Fresh, bool Might, bool Thought, float Borrowed, float Coming, int Fooled, float BlowsOfYours, bool Watches, float Failed);
