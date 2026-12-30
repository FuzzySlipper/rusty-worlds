using System.Numerics;

namespace Crossroads.Battles;

/// <summary>What the player's deeds do to the battle, and what those around them can say.</summary>
internal sealed partial class Battle
{
    /// <summary>The stretch nobody gets through any more, or null.</summary>
    internal string? Closed { get; private set; }

    /// <summary>A throw for the player. Theirs are their own, so what happens to them doesn't shift what happens elsewhere.</summary>
    internal float Chance() => (Wear.Mix(seed ^ Wear.Mix(0xB0FF ^ ((ulong)yours++ << 32))) >> 40) / (float)(1 << 24);

    private int yours;

    private static bool Ours(Unit unit) => unit.Side == 0;

    private static string Many(Unit unit) => unit.Company.Strength switch { < 8 => "a handful", < 16 => "a dozen or so", < 26 => "about twenty", < 36 => "about thirty", _ => "about forty" };

    private string SeesVolley(Unit unit, Unit enemy, int falls)
    {
        bool sees = SightAt(unit.At) > .4f;
        if (Ours(unit)) return $"{Capital(unit.Name)} fire. {(!sees ? "You can't see whether anybody falls over there." : falls == 0 ? "Nobody falls over there, as far as you can see." : falls == 1 ? "Somebody goes down over there." : "Some of them go down over there.")}";
        return $"{(sees ? "They fire." : "There are flashes in the smoke.")} {(falls == 0 ? "It goes over your heads." : falls == 1 ? $"Somebody of {enemy.Name} falls." : $"{falls} of {enemy.Name} fall.")}";
    }

    /// <summary>One soldier of a company is struck down by the player.</summary>
    internal bool OneFalls(Unit unit)
    {
        unit.Company.Standing(theirs);
        if (theirs.Count == 0) return false;
        int number = theirs[Math.Min((int)(Chance() * theirs.Count), theirs.Count - 1)];
        return unit.Company.Falls(number, Chance() < .4f ? Gone.Dead : Gone.BadlyHurt, Now);
    }

    private int BadlyHurt(int side) => units.Where(unit => unit.Side == side).Sum(unit => unit.Company.Fallen.Count(one => one.How is Gone.BadlyHurt));

    private readonly Dictionary<string, int> lying = [];

    /// <summary>How many of the player's side lie badly hurt at a place, and nobody has carried them out yet. By the morning somebody has.</summary>
    internal int LyingAt(string place) => lying.GetValueOrDefault(place);

    /// <summary>What the player can make out from the others' road of who goes where.</summary>
    internal Report GoingTo(string stretch) => Looks(0, stretch, null, "somebody has seen where they go", exact: true) with
    {
        Others = units.Where(unit => unit.Side == 1 && unit.At == stretch && unit.Deployed).Sum(unit => unit.Company.Strength),
    };

    /// <summary>Something the player set about is done.</summary>
    /// <returns>What they notice of it.</returns>
    internal string Comes(Deed deed, string place)
    {
        switch (deed)
        {
            case Deed.Officer when place == "their hill":
            {
                Mind mind = minds[1];
                mind.Fell = true;
                mind.NobodyUntil = Now + 900 + 600 * Chance();
                mind.Bold *= .7f;
                foreach (Unit unit in units) if (unit.Side == 1 && unit.Deployed) unit.Company.Heartens(-.15f);
                Tell("deed", 0, "", $"The player strikes down whoever leads {Ground.Sides[1].Name}. Nobody gives orders there for {(mind.NobodyUntil - Now) / 60:0} minutes.");
                return "It is done before they understand. Then they shout for you from all sides, and you run. Nobody gives orders on that hill now.";
            }
            case Deed.Officer:
            {
                Unit unit = units.First(one => one.Side == 1 && one.At == place && one.Stage is Stage.Blows && one.Company.Leader is not null);
                if (Chance() < .5f) return "You don't get at him. There are too many between you.";
                unit.Company.Falls(unit.Company.Leader!.Value, Gone.Dead, Now);
                unit.Company.Heartens(-.1f);
                Tell("deed", 0, place, $"The player strikes down whoever leads {unit.Name}.");
                return "He goes down. Those behind him stop, and look at each other.";
            }
            case Deed.Gun:
            {
                Gun gun = guns.First(one => one.Ground.Name == place);
                gun.Silent = true;
                foreach (Unit unit in At(gun.Ground.Target, 0)) unit.Company.Heartens(.15f);
                foreach (Unit unit in At(gun.Ground.Target, 1)) unit.Company.Heartens(-.12f);
                Tell("deed", 0, "", $"The player puts {place} out of action.");
                return "You drive the nail into the touch hole. That one won't fire again today.";
            }
            case Deed.Powder:
            {
                int shots = Ground.Cart!.Shots;
                foreach (Unit unit in At(Ground.Cart.For, 0).Where(unit => unit.Deployed))
                {
                    int gets = Math.Min(shots, Math.Max(0, unit.Company.Strength * 14 - unit.Company.Powder));
                    unit.Company.Gets(gets);
                    unit.Company.Heartens(.15f);
                    unit.Asked = unit.Company.Heart > .5f && unit.Company.Strength > unit.CameWith * 2 / 3 ? null : unit.Asked;
                    shots -= gets;
                }
                store[0] += shots;
                Tell("deed", 0, Ground.Cart.For, $"The player brings the powder cart to {Ground.Cart.For}. {shots} shots are left over for the camp.");
                return $"You bring the cart up to {Ground.Cart.For}. They tear open the kegs with their hands, and somebody laughs.";
            }
            case Deed.Runner:
                Tell("deed", 0, "", "The player lies in wait on the others' road. No runner gets through there for twenty minutes.");
                return "One comes, and doesn't get past you. If you stay near, no other will for a while. What he knew, you know now: who goes where.";
            case Deed.Tell:
            {
                List<string> says = [];
                foreach (Report report in You.Seen)
                {
                    Hears(minds[0], report);
                    if (report.Barred) says.Add($"nobody gets through {report.Stretch} any more");
                    if (report.Others > 0) says.Add($"about {report.Others} of them at {report.Stretch}");
                }
                minds[0].Looks = Math.Min(minds[0].Looks, Now + 5);
                Tell("deed", 0, "", $"The player tells the town's leader what they saw: {(says.Count == 0 ? "nothing new" : string.Join(", ", says))}.");
                return says.Count == 0 ? "They nod. It is nothing they didn't know." : $"\"{Capital(string.Join(", ", says))}?\" They look at the map, and say nothing for a moment.";
            }
            case Deed.Wall:
                Closed = place;
                Tell("deed", 0, place, $"The player brings down the wall. Nobody gets through {place} any more.");
                return "It leans, and then it comes down all at once. Nobody gets through there any more.";
            default:
                lying[place]--;
                foreach (Unit unit in At(place, 0)) unit.Company.Heartens(.02f);
                Tell("deed", 0, place, "The player carries out somebody who is badly hurt.");
                return "You lay them down where the others lie. They hold on to your sleeve for a moment.";
        }
    }

    /// <summary>What whoever stands beside the player says when asked. They believe it. It needn't be so.</summary>
    internal string Asked()
    {
        if (You.Place is not string place) return "Nobody is with you.";
        if (place == "your leader")
        {
            Mind mind = minds[0];
            return string.Join(" ", Ground.Stretches.Select(one => mind.Knows[one.Name]).Select(known =>
                $"{Capital(known.Stretch)}? {(known.Holder == 0 ? "Ours" : known.Holder < 0 ? "Nobody's" : "Theirs")}, {(known.Others == 0 ? "and nobody there that I know of" : $"with {known.Others} of them or so")}. {(Now - known.Seen < 120 ? "" : $"That was {(Now - known.Seen) / 60:0} minutes ago.")}".TrimEnd()));
        }
        Unit? beside = units.Where(unit => unit.Side == 0 && (place == "the camp" ? unit.Stage is Stage.Camp : unit.At == place && unit.Deployed)).OrderByDescending(unit => unit.Company.Strength).FirstOrDefault();
        if (beside is null) return You.IsAmongThem(place) ? "Nobody here would tell you anything." : "There is nobody here to ask.";
        Company company = beside.Company;
        string heart = company.Heart switch { > .75f => "We'll hold.", > .5f => "We've had better mornings.", > .3f => "I don't know how much longer.", _ => "I want to go home." };
        string powder = (company.Powder / Math.Max(1, company.Strength)) switch { 0 => "We have nothing left to load.", < 4 => "A few shots each, no more.", _ => "" };
        string gone = company.Strength > company.Full * .85f ? "" : company.Strength > company.Full * .6f ? "We've lost some." : "Look round. That is all of us.";
        return $"\"{string.Join(' ', ((string[])[heart, gone, powder, beside.Asked is not null ? "We've sent for others. Nobody has come." : company.Leader is null ? "Nobody tells us what to do." : ""]).Where(one => one != ""))}\" That is somebody of {beside.Name}.";
    }

    /// <summary>What becomes of those who are left when it ends. Whoever has lost is followed, and fewer are caught if somebody covers them.</summary>
    private Left[] Afterwards()
    {
        Left[] left = new Left[2];
        foreach (int side in (int[])[0, 1])
        {
            int stand = StrengthOf(side), dead = units.Where(unit => unit.Side == side).Sum(unit => unit.Company.Fallen.Count(one => one.How is Gone.Dead)), badly = BadlyHurt(side);
            bool lost = Won == 1 - side;
            float caught = !lost ? 0 : side == 1 ? .1f : .3f;
            int brought = lost ? (int)(badly * .35f) : badly;
            if (side == 0 && lost)
            {
                // Somebody who stays when the others go, and most of all where only a few get through at once.
                if (You.Fights) caught *= .5f;
                if (Closed is not null) caught *= .6f;
                if (minds[1].Fell || StoppedGuns > 0) caught *= .7f;
                brought = Math.Min(badly, brought + You.Brought);
            }
            int taken = (int)MathF.Round(stand * caught);
            left[side] = new(stand - taken, taken, dead, brought, badly - brought);
        }
        return left;
    }

    /// <summary>What whoever is there sees when it ends.</summary>
    private string SeesTheEnd(int won) => You.Place is null ? "The noise dies down." : won switch
    {
        0 => "Over there a drum begins that you haven't heard before. They go back, all of them, and somebody beside you sits down on the ground.",
        1 when StrengthOf(0) * 3 < BeganWith(0) => "Nobody gives an order. Those who are left turn round, one after another, and go.",
        1 => "\"Back! Everybody back!\" It is your own side that calls it.",
        _ => "It gets too dark to see whom one shoots at. Both go back to where they came from.",
    };

    private int StoppedGuns => guns.Count(gun => gun.Ground.Side == 1 && gun.Silent);
}
