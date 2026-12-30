using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Battles;

/// <summary>What the companies do by themselves, once they have been told where to go.</summary>
internal sealed partial class Battle
{
    /// <summary>How long loading takes a rested company, and what a tired one needs besides, in seconds.</summary>
    internal const double Loads = 52, LoadsTired = 40;

    /// <summary>How long they fight man against man at most before those who came go back, and how long both then stand apart before anybody tries again, in seconds.</summary>
    internal const double BlowsAtMost = 45, Apart = 200;

    private void Act(Unit unit)
    {
        switch (unit.Stage)
        {
            case Stage.Camp: Rests(unit); break;
            case Stage.Comes: GetsThere(unit); break;
            case Stage.Behind: StandsBehind(unit); break;
            case Stage.Front: FightsAtTheFront(unit); break;
            case Stage.Charges: ReachesThem(unit); break;
            case Stage.Blows: Strikes(unit); break;
            case Stage.Back or Stage.Runs: IsBack(unit); break;
            default: unit.Next = double.PositiveInfinity; break;
        }
    }

    private void Rests(Unit unit)
    {
        Company company = unit.Company;
        company.Heartens(.035f);
        company.Tires(-.06f);
        // Whoever ran finds the others again, a few a minute.
        if (company.Fallen.FirstOrDefault(one => one.How is Gone.Ran && one.At < Now - 240) is { Number: > 0 } ran) company.Returns(ran.Number);
        int wants = Math.Min(Math.Max(0, company.Strength * 14 - company.Powder), Math.Min(store[unit.Side], company.Strength * 4));
        store[unit.Side] -= wants;
        company.Gets(wants);
        if (company.Leader is null) Deputy(unit);
        HeartOf(unit);
        unit.Next = Now + 60;
    }

    private void Deputy(Unit unit)
    {
        unit.Company.Standing(mine);
        if (mine.Count > 0) unit.Company.Follows(mine[0]);
    }

    private void GetsThere(Unit unit)
    {
        unit.Company.Halts(Now);
        unit.Company.Tires(.05f);
        Stretch stretch = Ground.Of(unit.At);
        bool full = At(unit.At, unit.Side).Count(other => other.Fights) >= stretch.Room, relieved = full && TakesOver(unit);
        if (full && !relieved)
        {
            unit.Stage = Stage.Behind;
            unit.Next = Now + 30;
            foreach (Unit other in At(unit.At, unit.Side)) if (other.Fights) other.Company.Heartens(.05f);
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} stand ready behind {Behind(unit.At)}.", seen: Ours(unit) ? $"{Capital(unit.Name)} come up behind you and wait. It does the others good." : You.Ways("they wait", "More of them come up over there, and wait.", "Behind those over there you see others now."));
            return;
        }
        ToTheFront(unit, quietly: relieved);
    }

    private static string Behind(string stretch) => $"those at {stretch}";

    /// <summary>Whoever has asked for it longest goes back, and this one takes their place.</summary>
    private bool TakesOver(Unit unit)
    {
        Unit? worst = At(unit.At, unit.Side).Where(other => other.Stage is Stage.Front && other.Asked is not null).MinBy(other => other.Asked);
        if (worst is null) return false;
        Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} take the place of {worst.Name} at {unit.At}, who go back with {worst.Company.Strength} of {worst.Company.Full}.", seen: Ours(unit) ? $"{Capital(unit.Name)} come up in your row, and {worst.Name} go back." : "Over there others come forward, and those who were there go back.");
        GoesBack(worst);
        return true;
    }

    private void ToTheFront(Unit unit, bool quietly = false)
    {
        Stretch stretch = Ground.Of(unit.At);
        bool first = Fighting(unit.At, unit.Side) == 0;
        unit.Company.SetsOut(SpotOf(stretch, unit.Side), Now, Now);
        unit.Company.Halts(Now);
        (unit.Stage, unit.CameAt, unit.CameWith, unit.Asked) = (Stage.Front, Now, unit.Company.Strength, null);
        unit.Next = Now + 8 + 10 * Throw();
        Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)}, {unit.Company.Strength} strong, come up at {unit.At}.", seen: quietly ? null : Ours(unit) ? $"{Capital(unit.Name)} take their place in the row." : You.Ways("they come up", $"They come up over there, {Many(unit)}.", $"Over there another row forms, {Many(unit)}.", $"{Capital(Many(unit))} of them come up over there."));
        if (first) foreach (Unit other in At(unit.At, 1 - unit.Side)) if (other.Fights) { Sends(other, null, $"{unit.Name} stand before us at {unit.At}"); break; }
    }

    private void StandsBehind(Unit unit)
    {
        Stretch stretch = Ground.Of(unit.At);
        unit.Company.Heartens(.01f);
        bool room = At(unit.At, unit.Side).Count(other => other.Fights) < stretch.Room;
        if (room || TakesOver(unit)) ToTheFront(unit, quietly: !room);
        else unit.Next = Now + 30;
    }

    private void FightsAtTheFront(Unit unit)
    {
        Company company = unit.Company;
        Stretch stretch = Ground.Of(unit.At);
        if (company.Leader is null) Deputy(unit);
        Unit? enemy = At(unit.At, 1 - unit.Side).Where(other => other.Fights && other.Stage is not Stage.Blows).OrderByDescending(other => other.Company.Strength).FirstOrDefault();
        bool holds = holder[unit.At] == unit.Side;
        if (unit.At == Closed && !holds)
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} find no way through at {unit.At}, and go back.");
            Sends(unit, null, $"a wall lies across {unit.At}, and nobody comes past it");
            GoesBack(unit);
            return;
        }
        if (BreaksOrGoes(unit, enemy)) return;

        // Nobody is on the spot: whoever is to take it walks in.
        if (!holds && unit.Attacks && (enemy is null || holder[unit.At] < 0) && holder[unit.At] != unit.Side && Fighting(unit.At, holder[unit.At] < 0 ? 1 - unit.Side : holder[unit.At]) == 0)
        {
            Charge(unit, stretch);
            return;
        }
        if (enemy is null)
        {
            unit.Next = Now + 20;
            return;
        }
        if (!holds && unit.Attacks && !At(unit.At, unit.Side).Any(other => other.Stage is Stage.Charges or Stage.Blows) && Now >= apart.GetValueOrDefault(unit.At) && company.Heart > .5f && (holder[unit.At] < 0 ? Now - unit.CameAt > 60 + 120 * Throw() : Now - unit.CameAt > 150 * Ground.Pace && Shaken(unit, enemy)))
        {
            Charge(unit, stretch);
            return;
        }
        if (company.Powder >= company.Strength / 2 && company.Strength > 0)
        {
            Volley(unit, enemy, holds ? stretch.Metres(1 - unit.Side) : holder[unit.At] == enemy.Side ? stretch.Metres(unit.Side) : stretch.Metres(0) + stretch.Metres(1));
        }
        else if (unit.Asked is null)
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} have no powder left at {unit.At}.", seen: Ours(unit) ? $"\"No powder!\" somebody of {unit.Name} calls. They shoulder their muskets and stay." : null);
            Asks(unit, "we have no powder left");
        }
        if (HasThemBehind(unit)) company.Heartens(-.05f);
        unit.Next = Now + (IsLoose(unit) ? 3 : 1) * (Loads + LoadsTired * company.Tired + 10 * Throw() + (company.Leader is null ? 10 : 0)) * Ground.Pace;
    }

    /// <summary>What somebody is told who goes out only to shoot, and how long they stay, in seconds.</summary>
    internal const string KeepsBusy = "keep busy";
    private const double Busy = 2700;

    /// <summary>Whether they only shoot now and then, each for themselves: those who are out for nothing else, and whoever has nobody but them before them.</summary>
    private bool IsLoose(Unit unit) => unit.OnlyShoots || holder[unit.At] == unit.Side && At(unit.At, 1 - unit.Side).Any(other => other.OnlyShoots) && !At(unit.At, 1 - unit.Side).Any(other => other.Fights && !other.OnlyShoots);

    /// <summary>Whether this is the moment to run at them: they have lost heart or people, or can't shoot, or it has gone on long enough.</summary>
    private bool Shaken(Unit unit, Unit enemy) => enemy.Company.Heart < .55f || enemy.Company.Powder < enemy.Company.Strength || HasThemBehind(enemy) || Now - unit.CameAt > (420 + 240 * Throw()) * Ground.Pace;

    /// <summary>Whether the others have got round behind them.</summary>
    private bool HasThemBehind(Unit unit) => Array.Exists(Ground.Stretches, one => one.Behind == unit.At && one.Holder == unit.Side && holder[one.Name] == 1 - unit.Side);

    /// <summary>A company looks round, and this is how its heart stands. Somebody beside it who doesn't run holds it a little below where it would break.</summary>
    private Heart HeartOf(Unit unit) => unit.Company.Looks(Now, Company.Heartened.Breaks * (1 - You.Holds(unit)), unit.Stage is Stage.Camp);

    /// <summary>So few are left of them that they are no company any more, whoever stands with them.</summary>
    private static bool IsSpent(Company company) => company.Strength * 5 <= company.Full;

    /// <returns>True if they don't stay where they are.</returns>
    private bool BreaksOrGoes(Unit unit, Unit? enemy)
    {
        Company company = unit.Company;
        if (company.Strength == 0 || HeartOf(unit) is Heart.Broken)
        {
            Runs(unit);
            return true;
        }
        if (IsSpent(company))
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} leave {unit.At}: {company.Strength} of {company.Full} are left, and they can't hold anything.", seen: Ours(unit) ? $"There are too few of {unit.Name} left. They go back." : "The last of them go back.");
            GoesBack(unit);
            return true;
        }
        if (unit.Asked is null && enemy is not null && (company.Strength <= unit.CameWith * 2 / 3 || company.Heart < .4f))
            Asks(unit, company.Heart < .4f ? "they are losing heart" : "a third of us are down");
        if (unit.OnlyShoots && Now - unit.CameAt > Busy)
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} have kept them busy long enough at {unit.At}, and go back with {company.Strength} of {company.Full}.", seen: Ours(unit) ? $"{Capital(unit.Name)} go back." : "Some of them go back.");
            GoesBack(unit);
            return true;
        }
        // Those who came for something go back by themselves when they have had enough. Whoever holds something stays until somebody comes for them.
        if (unit.Asked is double asked && holder[unit.At] != unit.Side && Now - asked > 120 * Ground.Pace)
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} go back from {unit.At} with {company.Strength} of {company.Full}.", seen: Ours(unit) ? $"{Capital(unit.Name)} go back." : "Some of them go back.");
            GoesBack(unit);
            return true;
        }
        return false;
    }

    private void Asks(Unit unit, string says)
    {
        unit.Asked = Now;
        Sends(unit, unit.Name, $"{unit.Name} at {unit.At} ask to be relieved: {says}");
    }

    private void Volley(Unit unit, Unit enemy, float metres)
    {
        Company company = unit.Company;
        int fired = company.Fires(IsLoose(unit) ? (company.Strength + 3) / 4 : company.Strength);
        company.Standing(mine);
        enemy.Company.Standing(theirs);
        if (mine.Count > fired) mine.RemoveRange(fired, mine.Count - fired);
        float ragged = (company.Leader is null ? .3f : 0) + (HeartOf(unit) is Heart.Steady ? 0 : .4f);
        Between between = new(Fight.Volley, metres, IsLoose(enemy) ? .6f : holder[unit.At] == enemy.Side ? Ground.Of(unit.At).Cover : .1f, SightAt(unit.At), Ragged: ragged);
        Wear.WhoFalls(seed, (company, mine), (enemy.Company, theirs), between, unit.Turn++, hits);
        You.InTheVolley(unit, enemy);
        Smokes(unit.At, fired / 45d);
        company.Tires(.012f);
        Fall(enemy, hits);
        Tell("volley", unit.Side, unit.At, $"{Capital(unit.Name)} fire at {unit.At}: {fired} shots, {hits.Count} of {enemy.Name} fall.", shot: new(unit.Name, unit.Side, enemy.Name, hits.Count, SightAt(unit.At) > .4f));
    }

    private void Fall(Unit unit, List<Hit> who)
    {
        int? led = unit.Company.Leader;
        float heart = unit.Company.Heart;
        foreach (Hit hit in who)
            if (unit.Company.Falls(hit.Number, hit.How, Now) && unit.Side == 0 && hit.How is Gone.BadlyHurt) lying[unit.At] = LyingAt(unit.At) + 1;
        You.StandsWith(unit, heart - unit.Company.Heart);
        if (led is not null && unit.Company.Leader is null) Tell("fight", unit.Side, unit.At, $"Whoever leads {unit.Name} falls.", seen: Ours(unit) ? $"Whoever leads {unit.Name} is down." : SightAt(unit.At) > .5f ? "Over there somebody with a sash goes down, and they look round for orders." : null);
    }

    private void Charge(Unit unit, Stretch stretch)
    {
        unit.Stage = Stage.Charges;
        unit.Since = Now;
        unit.Next = Now + stretch.Metres(unit.Side) / Charges;
        unit.Company.SetsOut(stretch.Spot, Now, unit.Next);
        Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)}, {unit.Company.Strength} strong, go for {unit.At}.", seen: Ours(unit) ? $"{Capital(unit.Name)} get up and run at them." : You.Ways("they run", $"They come! {Capital(Many(unit))} of them, at a run.", $"Somebody shouts, and there they are, {Many(unit)}, at a run."));
        foreach (Unit other in At(unit.At, 1 - unit.Side)) if (other.Fights) { Sends(other, null, $"{unit.Name} come at us at {unit.At}"); break; }
    }

    private void ReachesThem(Unit unit)
    {
        Stretch stretch = Ground.Of(unit.At);
        unit.Company.Halts(Now);
        Unit? meets = At(unit.At, 1 - unit.Side).Where(other => other.Stage is Stage.Front && holder[unit.At] == other.Side).OrderByDescending(other => other.Company.Heart).FirstOrDefault();
        if (meets is null)
        {
            // Somebody is still at it with others there: they join in when that is over.
            if (At(unit.At, 1 - unit.Side).Any(other => other.Stage is Stage.Blows && holder[unit.At] == other.Side)) { unit.Next = Now + 5; return; }
            Takes(unit, stretch);
            return;
        }
        // Whoever still has a shot has kept it for this.
        if (meets.Company.Powder >= meets.Company.Strength) Volley(meets, unit, 20);
        unit.Company.Heartens(-.03f);
        meets.Company.Heartens(-.06f);
        if (HeartOf(unit) is Heart.Broken || unit.Company.Strength == 0) { Runs(unit); return; }
        (unit.Stage, meets.Stage, unit.Since, meets.Since) = (Stage.Blows, Stage.Blows, Now, Now);
        (unit.Began, meets.Began) = (unit.Company.Strength, meets.Company.Strength);
        unit.Next = Now + Wear.Round;
        meets.Next = double.PositiveInfinity;
        Tell("fight", unit.Side, unit.At, $"{Capital(unit.Name)} and {meets.Name} come to blows at {unit.At}.", seen: $"They are upon {(Ours(unit) ? "each other" : meets.Name)}. {You.Ways("blows", "It goes man against man.", "Nobody shoots any more.", "Now it is butts and blades.")}");
    }

    /// <summary>A round, which whoever came keeps the time of. Both strike in it, and whoever falls has struck.</summary>
    private void Strikes(Unit unit)
    {
        Unit? other = At(unit.At, 1 - unit.Side).FirstOrDefault(one => one.Stage is Stage.Blows);
        if (other is null) { unit.Stage = Stage.Front; unit.Next = Now + 5; return; }
        int abreast = Ground.Of(unit.At).Abreast;
        unit.Company.Standing(mine);
        other.Company.Standing(theirs);
        Between between = new(Fight.Close, Abreast: abreast), behind = between with { Cover = Ground.Of(unit.At).Cover };
        List<Hit> onThem = [];
        Wear.WhoFalls(seed, (unit.Company, mine), (other.Company, theirs), behind, unit.Turn++, onThem, wornBy: unit.Company.Tired, wornOn: other.Company.Tired);
        Wear.WhoFalls(seed, (other.Company, theirs), (unit.Company, mine), between, other.Turn++, hits, wornBy: other.Company.Tired, wornOn: unit.Company.Tired);
        Fall(other, onThem);
        Fall(unit, hits);
        unit.Company.Tires(.02f);
        other.Company.Tires(.02f);
        unit.Company.Heartens(-.01f);
        You.InTheRound(unit.At);
        other.Company.Heartens(-.01f);
        int worse = unit.Began - unit.Company.Strength - (other.Began - other.Company.Strength);
        bool goes = worse >= Stands(unit) || HeartOf(unit) is Heart.Broken || Now - unit.Since > BlowsAtMost || IsSpent(unit.Company),
            breaks = -worse >= Stands(other) || HeartOf(other) is Heart.Broken || IsSpent(other.Company);
        if (goes || breaks) apart[unit.At] = Now + Apart * Ground.Pace * (.8 + .4 * Throw());
        if (breaks)
        {
            Tell("fight", unit.Side, unit.At, $"{Capital(other.Name)} give way before {unit.Name}, with {other.Company.Strength} left.", seen: Ours(other) ? $"{Capital(other.Name)} can't stand it any longer. They give way." : "They give way!");
            // Those who still have heart go back in good order, and the others run.
            if (HeartOf(other) is not Heart.Steady || other.Company.Strength == 0) Runs(other);
            else
            {
                Sends(other, null, $"{other.Name} had to give way at {other.At}");
                foreach (Unit friend in At(unit.At, other.Side)) if (friend != other && friend.Deployed) friend.Company.Heartens(-.05f);
                GoesBack(other);
            }
            unit.Stage = Stage.Charges;
            unit.Next = Now + 2;
        }
        else if (goes)
        {
            Tell("fight", other.Side, unit.At, $"{Capital(unit.Name)} are thrown back from {unit.At}, with {unit.Company.Strength} left.", seen: Ours(other) ? You.Ways("they turn", $"They turn round and go back. {Capital(other.Name)} still stand.", $"They have had enough of it, and go. {Capital(other.Name)} still stand.") : $"{Capital(unit.Name)} don't get through and come back.");
            other.Stage = Stage.Front;
            other.Next = Now + 15;
            other.Company.Heartens(.12f);
            foreach (Unit friend in At(unit.At, other.Side)) if (friend != other && friend.Deployed) friend.Company.Heartens(.06f);
            Sends(unit, unit.Name, $"{unit.Name} didn't get through at {unit.At}");
            Sends(other, null, $"we have thrown {unit.Name} back at {unit.At}");
            if (HeartOf(unit) is Heart.Broken || unit.Company.Strength == 0) Runs(unit); else GoesBack(unit);
        }
        else unit.Next = Now + Wear.Round;
    }

    /// <summary>
    /// How many more of them than of the others may fall in a clash before they give way: one to three or so, and more when somebody of theirs is near, when they stand behind
    /// something, and when the player is with them and doesn't run.
    /// </summary>
    private float Stands(Unit unit)
    {
        int near = At(unit.At, unit.Side).Count(other => other != unit && (other.Stage is Stage.Front or Stage.Behind));
        return (.5f + 2.5f * unit.Company.Heart) / unit.Company.Takes + .6f * Math.Min(near, 2) + (holder[unit.At] == unit.Side ? Ground.Of(unit.At).Cover : 0) + 4 * (1 - You.Holds(unit)) - (minds[unit.Side].Fell ? 1 : 0);
    }

    private void Takes(Unit unit, Stretch stretch)
    {
        int had = holder[stretch.Name];
        holder[stretch.Name] = unit.Side;
        if (Ground.Decides is { } decides && decides.Stretch == stretch.Name) heldSince = Now;
        (unit.Stage, unit.Attacks) = (Stage.Front, false);
        unit.Company.Heartens(.15f);
        unit.Company.Order = new("hold", stretch.Name, Now);
        unit.Next = Now + 25;
        Tell("fight", unit.Side, stretch.Name, $"{Capital(unit.Name)} have {stretch.Name}, with {unit.Company.Strength} of {unit.Company.Full}.", seen: had == unit.Side ? null : Ours(unit) ? $"{Capital(unit.Name)} have {stretch.Name}!" : $"They have {stretch.Name}.");
        if (had == 1 - unit.Side)
        {
            // Those of the others who see it take it to heart, and most of all the ones who have them behind them now.
            foreach (Unit other in units) if (other.Side == had && other.Deployed && (other.At == stretch.Behind || other.At == stretch.Name)) other.Company.Heartens(other.At == stretch.Behind ? -.2f : -.06f);
            foreach (Unit other in At(stretch.Name, had)) if (other.Stage is Stage.Behind or Stage.Front) { other.Company.SetsOut(stretch.From[had], Now, Now + 20); other.Stage = Stage.Comes; other.Next = Now + 20; }
        }
        Sends(unit, null, $"{unit.Name} have {stretch.Name}");
    }

    private void GoesBack(Unit unit) => Leaves(unit, Stage.Back, Marches);

    private void Runs(Unit unit)
    {
        Company company = unit.Company;
        string at = unit.At;
        company.Standing(mine);
        // Some don't stop at the camp.
        int gone = 0;
        foreach (int number in mine) if (number != company.Leader && Throw() < .2f && company.Falls(number, Gone.Ran, Now)) gone++;
        if (company.Strength > 0) Tell("fight", unit.Side, at, $"{Capital(unit.Name)} run from {at}: {company.Strength} of {company.Full}, and {gone} more {(gone == 1 ? "is" : "are")} nowhere to be seen.", unit.Company.WhyHeart, seen: Ours(unit) ? $"{Capital(unit.Name)} run. Somebody throws away his musket." : "They run!");
        foreach (Unit other in units) if (other != unit && other.Side == unit.Side && other.At == at && other.Deployed) other.Company.SeesThemRun();
        foreach (Unit other in At(at, 1 - unit.Side)) if (other.Fights) other.Company.Heartens(.06f);
        Sends(unit, null, $"{unit.Name} have run from {at}");
        Leaves(unit, Stage.Runs, Flees);
    }

    private void Leaves(Unit unit, Stage how, double fast)
    {
        Vector2 from = unit.Company.Where(Now), camp = Ground.Sides[unit.Side].Camp;
        unit.Next = Now + Vector2.Distance(from, camp) / fast;
        unit.Company.SetsOut(camp, Now, unit.Next);
        (unit.Stage, unit.At, unit.Attacks, unit.Asked) = (how, "", false, null);
        unit.Company.Order = new("go back", "", Now);
        if (unit.Company.Strength == 0) (unit.Stage, unit.Next) = (Stage.Away, double.PositiveInfinity);
    }

    private void IsBack(Unit unit)
    {
        unit.Company.Halts(Now);
        // They are safe from now on, and not before.
        HeartOf(unit);
        unit.Stage = Stage.Camp;
        unit.Company.Order = new("wait", "", Now);
        unit.Next = Now + 60;
        // In its camp whoever leads the side sees it with their own eyes, or hears of it soon.
        minds[unit.Side].Asked.Remove(unit.Name);
        minds[unit.Side].Told[unit.Name] = new(unit.Name, "wait", "");
        Tell("fight", unit.Side, "", $"{Capital(unit.Name)} are back in the camp, {unit.Company.Strength} of {unit.Company.Full}.", seen: Ours(unit) ? $"{Capital(unit.Name)} come back, {Many(unit)}. They sit down where they stand." : null);
    }

    private void Fires(Gun gun)
    {
        string at = gun.Ground.Target;
        int against = 1 - gun.Ground.Side;
        // Where nobody is after anything just now, a gun fires only once in a while.
        gun.Next = Now + (75 + 40 * Throw()) * (Ground.Pace == 1 ? 1 : units.Exists(unit => unit.At == at && unit.Attacks && unit.Deployed) ? 4 : 18);
        Unit? target = At(at, against).Where(unit => unit.Stage is Stage.Front or Stage.Behind).OrderByDescending(unit => unit.Company.Strength).FirstOrDefault();
        if (target is null) return;
        gun.Shots--;
        // A ball that finds them takes one or two with it. In smoke it is aimed at where they were.
        int falls = Throw() < .25f + .25f * SightAt(at) ? Throw() < .35f ? 2 : 1 : 0;
        if (holder[at] == against && Throw() < Ground.Of(at).Cover * .6f) falls = 0;
        target.Company.Standing(theirs);
        hits.Clear();
        for (int i = 0; i < falls && theirs.Count > 0; i++)
        {
            int one = Math.Min((int)(Throw() * theirs.Count), theirs.Count - 1);
            hits.Add(new(theirs[one], Throw() < .5f ? Gone.Dead : Gone.BadlyHurt));
            theirs.RemoveAt(one);
        }
        Fall(target, hits);
        target.Company.Heartens(-.015f);
        Tell("volley", gun.Ground.Side, at, $"{Capital(gun.Ground.Name)} fires at {at}: {falls} of {target.Name} fall.", shot: new(null, gun.Ground.Side, target.Name, falls, SightAt(at) > .4f));
    }
}
