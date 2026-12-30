namespace Crossroads.Battles;

/// <summary>A battle that isn't over by the evening goes on the next day with what is left.</summary>
internal sealed partial class Battle
{
    /// <summary>Which day it is, from 1.</summary>
    internal int Day { get; private set; } = 1;

    /// <summary>When the day began, or begins if it is night.</summary>
    private double morning;

    /// <summary>
    /// Both pull back to their camps. By the morning the lightly hurt are back in the rows, and most of those who had run. Some of those who have no heart left go
    /// in the dark, and wagons have brought powder. Nobody stays out on the field, so in the morning it belongs to nobody.
    /// </summary>
    private void Night()
    {
        morning = evening - Ground.Evening + 86400 + Ground.Begin % 86400;
        Tell("end", -1, "", $"It gets dark. Both go back to their camps, {StrengthOf(0)} here and {StrengthOf(1)} there.");
        runners.Clear();
        smoke.Clear();
        apart.Clear();
        lying.Clear();
        foreach (Stretch one in Ground.Stretches) holder[one.Name] = one.Holder;
        int[] back = new int[2], gone = new int[2];
        foreach (Unit unit in units)
        {
            Company company = unit.Company;
            foreach (Fallen one in company.Fallen.ToArray())
                if ((one.How is Gone.LightlyHurt || one.How is Gone.Ran && Throw() < .7f) && company.Returns(one.Number)) back[unit.Side]++;
            company.Standing(mine);
            foreach (int number in mine)
                if (Throw() < .1f * (1 - company.Heart) && company.Falls(number, Gone.Ran, Now)) gone[unit.Side]++;
            company.Halts(Now);
            company.SetsOut(Ground.Sides[unit.Side].Camp, Now, Now);
            company.Halts(Now);
            company.Heartens(.45f);
            company.Tires(-1);
            company.Gets(Math.Max(0, company.Strength * 14 - company.Powder));
            if (company.Leader is null) Deputy(unit);
            company.Order = new("wait", "", Now);
            (unit.At, unit.Attacks, unit.Asked, unit.CameWith) = ("", false, null, company.Strength);
            (unit.Stage, unit.Next) = company.Strength == 0 ? (Stage.Away, double.PositiveInfinity) : (Stage.Camp, morning + 60);
        }
        // By the morning somebody has got the nail out of a gun, and there is powder for all of them.
        foreach (Gun gun in guns) (gun.Next, gun.Shots, gun.Silent) = (morning + 180 + 60 * Throw(), gun.Ground.Shots, false);
        foreach (Mind mind in minds)
        {
            mind.Asked.Clear();
            mind.Due.Clear();
            mind.Failed.Clear();
            (mind.Enough, mind.Tries, mind.OnlyAt, mind.KeepsBusyAgain, mind.Unheeded) = (false, 0, null, 0, 0);
            mind.AttacksAgain = 0;
            (mind.Heard, mind.NobodyUntil, mind.Looks) = (morning, 0, morning + 30 + 120 * Throw());
            foreach (Unit unit in units.Where(unit => unit.Side == mind.Side)) (mind.Told[unit.Name], mind.Strong[unit.Name]) = (new(unit.Name, "wait", ""), unit.Company.Strength);
            mind.LostBefore = LostAsKnown(mind);
            // Whoever leads knows in the morning what they knew in the evening, and that all have gone back.
            foreach (Stretch one in Ground.Stretches) mind.Knows[one.Name] = new(one.Name, morning, one.Holder, 0, 0, null, "as it was in the morning", []);
        }
        Array.Fill(store, 3000);
        Day++;
        evening += 86400;
        Tell("end", -1, "", $"In the night {back[0]} come back to {Ground.Sides[0].Name} and {gone[0]} go. {back[1]} come back to {Ground.Sides[1].Name} and {gone[1]} go.");
        You.Sleeps($"It gets dark, and it stops. In the camp they light fires. {(back[0] > gone[0] ? "Some come back whom you had given up." : "Some get up in the dark and don't come back.")} Out there somebody calls until midnight.");
    }

    /// <summary>Who has more of what matters, or -1 when it comes to about the same.</summary>
    private int HasMore()
    {
        float more = Ground.Stretches.Sum(one => holder[one.Name] switch { 0 => one.Matters, 1 => -one.Matters, _ => 0 });
        return more >= 1 ? 0 : more <= -1 ? 1 : -1;
    }
}
