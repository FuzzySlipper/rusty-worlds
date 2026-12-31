using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Telling;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

/// <summary>
/// How word of a shot gets about in a town: who is together with whom, and what each of them says of it to whom. That they tell one another at all is Worlds' (<see cref="Talk"/>).
/// <para>To those they share a house with, and to the guard, they tell everything, and the guard hides nothing. To the others they don't say who it was. And there is one whom it shames that they ran away from somebody who lay there: they say
/// they only heard a bang. The guard puts up a notice at the well once there is no more to see to, and whoever comes to the well or passes it on the way to work reads it.</para>
/// </summary>
internal sealed class TownTalk : ITalkRules
{
    /// <summary>The company of all who sit and stand about the well, and what the notice there is called.</summary>
    internal const string Well = "the well", Notice = "notice";

    // Whoever isn't as bold as this is ashamed of having run away, or doesn't say to somebody's face that they saw them do it.
    private const double Timid = .4, Shy = .5;

    // So near to the well one reads in passing what hangs there, in metres.
    private const float InPassing = 10;

    private static readonly Verb reads = new("read", "Reads what is written there."), tears = new("tear", "Tears it down.");

    private readonly TownLife life;
    private readonly TownDay day;
    private readonly TownAnswers answers;
    private readonly Things things;
    // The place in town that each has come to last.
    private readonly Dictionary<ActorId, Seat?> cameTo = [];

    /// <param name="life">The people, and the town they live in.</param>
    /// <param name="day">Who lives where.</param>
    /// <param name="answers">What they know, and what they do about it.</param>
    /// <param name="things">Where the notice is to be found.</param>
    internal TownTalk(TownLife life, TownDay day, TownAnswers answers, Things things)
    {
        (this.life, this.day, this.answers, this.things) = (life, day, answers, things);
        Talk = new Talk(this, answers.Knows, (name, learned, at) =>
        {
            if (name == TownFolk.Farms) life.Folk.Learns(learned, at);
            else if (answers.Find(name) is ActorId who) answers.Reaches(who, learned, at);
        });
    }

    internal Talk Talk { get; }

    /// <summary>Whether a notice hangs at the well.</summary>
    internal bool Hangs => things.WhereIs(Notice) is not null;

    /// <summary>Somebody has another place to be, or has come to it.</summary>
    /// <param name="who">Who it is.</param>
    /// <param name="there">Whether they are at it, and not on the way.</param>
    internal void Stands(ActorId who, bool there)
    {
        if (!answers.TakesIn) return;
        string name = life.NameOf(who);
        string? company = CompanyOf(who);
        if (company != Talk.CompanyOf(name) && Talk.CompanyOf(name) is not null) Talk.Leaves(name);
        if (!there) return;
        if (company is not null) Talk.Joins(name, company, life.Clock.Now);
        // One passes the well when one comes to another place, and not while one stays there.
        Seat? now = life.Town?.Of(who);
        bool comes = cameTo.GetValueOrDefault(who) != now;
        cameTo[who] = now;
        if (Hangs && (company == Well || comes && PassesIt(who))) Talk.Reads(name, Notice, life.Clock.Now);
    }

    /// <summary>Somebody is no longer in the village, and nothing is kept of where they were.</summary>
    internal void Leaves(ActorId who)
    {
        Talk.Leaves(life.NameOf(who));
        cameTo.Remove(who);
    }

    /// <summary>Whether somebody's way from their home to their work leads past the well. It goes by the plan of the town and not by their legs, so that it is the same whether or not the player is near.</summary>
    private bool PassesIt(ActorId who)
    {
        if (life.Town is not Town town || town.Of(who) is not Seat { For: var what } || what != Good.Work || day.HomeOf(who) is not int home || town.Plan?.SiteOf(home) is not Site site) return false;
        Vector3 from = site.Middle, way = answers.SeatOf(who).Feet - from, well = life.Laid!.Middle;
        float along = way.LengthSquared() > 0 ? Math.Clamp(Vector3.Dot(well - from, way) / way.LengthSquared(), 0, 1) : 0;
        return Vector3.Distance(from + way * along, well) <= InPassing;
    }

    /// <summary>With whom somebody is at the place that they have: all in one house, or all about the well. Whoever sleeps, lies there, works in the open or has set out for a point of their own is with nobody.</summary>
    internal string? CompanyOf(ActorId who)
    {
        if (!answers.IsUp(who) || answers.Sleeps(who) || life.Reasons.Now(who, life.Clock.Now) is not Being { Seat: Seat seat } being || being.Stay.Where is not null) return null;
        return seat.Building != Building.OpenAir ? life.Town?.BuildingOf(seat.Building)?.Name : seat.For == Good.Work ? null : Well;
    }

    /// <summary>The guard has seen to what has happened, and says so at the well.</summary>
    internal void Posts(ActorId guard, string matter)
    {
        if (!answers.TakesIn || life.Laid is not LaidTown town) return;
        Talk.Tell(life.NameOf(guard), Notice, life.Clock.Now, matter);
        if (!Hangs && answers.Knows.Of(Notice, Moment(life.Clock.Now)).Count > 0) Hang(town);
    }

    private void Hang(LaidTown town) => things.Add(Notice, new Spot(town.Name, Paper.Centre), Paper.Shape(reach: 3), sheet => sheet.Give(new Sheet(this)));

    /// <summary>The place that each has come to last, for a save.</summary>
    internal IReadOnlyList<CameTo> CameTo => [.. cameTo.OrderBy(one => one.Key).Select(one => new CameTo(one.Key, one.Value))];

    /// <summary>Goes on from a save.</summary>
    internal void GoOn(AnswersSave saved)
    {
        Talk.Restore(saved.Talk);
        foreach (CameTo one in saved.CameTo) cameTo[one.Who] = one.Seat;
        if (saved.Hangs) Hang(life.Laid!);
    }

    /// <summary>Whoever has read it knows it. Nobody else learns it from there.</summary>
    internal void TearDown()
    {
        answers.Knows.Forget(Notice);
        // Another may hang there one day.
        if (Hangs) things.Leave(Notice);
    }

    /// <summary>Nobody is with anybody any more, for they live somewhere else from now on.</summary>
    internal void MoveOut()
    {
        foreach (ActorId who in life.People) Talk.Leaves(life.NameOf(who));
        cameTo.Clear();
        TearDown();
    }

    /// <summary>What one can do with the notice.</summary>
    private sealed class Sheet(TownTalk talk) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [reads, tears];

        public void Offer(in Asking asking, List<Use> uses)
        {
            uses.Add(new(reads, "Read the notice"));
            uses.Add(new(tears, "Tear it down"));
        }

        public string? Do(in Asking asking, Verb verb)
        {
            if (verb == reads) talk.life.ReadsNotice(talk.Reads());
            else talk.TearDown();
            return null;
        }
    }

    // The sheet hangs on a stake beside the well, on the side of the road, and is nothing to run into.
    private Vector3 Side => life.Laid!.WaysIn is [var gate, ..] ? Vector3.Normalize((gate.At.Feet - life.Laid.Middle) with { Y = 0 }) : Vector3.UnitZ;
    private float Turned => Facing.Yaw(Side);
    private Box Paper => new(life.Laid!.Middle + Side * 2.3f + Vector3.UnitY * 1.45f, new(.42f, .55f, .42f), Color.FromSrgb(.92f, .89f, .78f));

    internal void Draw(BoxWorld world, ulong id)
    {
        if (!Hangs) return;
        Box paper = Paper;
        world.Draw(id, paper with { Size = new(.42f, .55f, .03f), Centre = paper.Centre + Side * .05f }, Turned);
        world.Draw(id + 1, new Box(paper.Centre with { Y = life.Laid!.Middle.Y + .9f }, new(.1f, 1.8f, .06f), Color.FromSrgb(.40f, .29f, .18f)), Turned);
    }

    // What they say.

    Saying ITalkRules.Says(string teller, string to, Learned known, double at)
    {
        Account all = known.Account;
        if (!TownAnswers.IsOfShot(all) || answers.Find(teller) is not ActorId who) return Saying.Nothing;
        // Of one shot they say one thing: nobody talks of a bang who knows what it was.
        if (Best(teller, all.Matter, at)?.Account.Number != all.Number) return Saying.Nothing;
        if (to == all.Who && all.By is null) return Saying.Nothing;
        if (to is Notice or TownFolk.Farms || who == answers.Guard || Find(to) is ActorId other && (other == answers.Guard || day.HomeOf(who) is int home && day.HomeOf(other) == home)) return all;
        if (known.Own && all.Who is not null && all.Who != teller && answers.BoldnessOf(who) < Timid && (Lied(teller, known) || answers.Responses.Of(who, all.Matter, at)?.Response == TownAnswers.Home))
            return all with { What = TownAnswers.ABang, Who = null, By = null, Where = new Spot(life.Laid!.Name, life.Laid.Middle), Within = 10, Sure = Sure.Fairly };
        if (all.By is null) return all;
        // To whoever did it only the bold say that they know.
        return to == all.By && answers.BoldnessOf(who) >= Shy ? all : new Saying(all with { By = null }, KeepsBack: true);
    }

    /// <summary>What is most worth telling of all that somebody knows of a shot. Who fired is worth more than whom it hit, that more than the bang, and what they saw themselves more than what they were told.</summary>
    private Learned? Best(string name, string matter, double at) => answers.Knows.Of(name, Moment(at)).Where(one => one.Account.Matter == matter)
        .OrderByDescending(one => (one.Account.By is not null, one.Account.Who is not null, one.Own)).ThenBy(one => one.Account.At).FirstOrDefault();

    private bool Lied(string teller, Learned known) => Talk.Lies.Any(one => one.Teller == teller && one.Instead == known.Account.Number);
    private ActorId? Find(string name) => answers.Find(name);

    // At home it comes up within minutes, and among neighbours later.
    (double Least, double Most) ITalkRules.Until(string teller, string company) => company == Well ? (.15, .6) : (.05, .3);

    public double Moment(double at) => TownAnswers.Seconds(at);

    /// <summary>What somebody tells the player of the last shot who asks them, with what they took in themselves of it, or null when they know of none. The player knows it from then on.</summary>
    internal (Learned Known, Account Said, bool KeepsBack, Learned? Own)? Tells(ActorId who)
    {
        if (answers.Shots is not [.., var shot]) return null;
        (string name, double at) = (life.NameOf(who), life.Clock.Now);
        if (Best(name, shot.Matter, at) is not Learned known || ((ITalkRules)this).Says(name, "player", known, at) is not { Account: Account said } saying) return null;
        Talk.Tell(name, "player", at, shot.Matter);
        return (known, said, saying.KeepsBack, answers.Knows.Of(name, Moment(at)).FirstOrDefault(one => one.Own && one.Account.Matter == shot.Matter));
    }

    /// <summary>What somebody says of the last shot to the player who talks to them, or nothing if they know of none. The player knows it from then on.</summary>
    internal string Says(ActorId who)
    {
        if (answers.Shots is not [.., var shot] || !answers.IsUp(who)) return "";
        (string name, double at) = (life.NameOf(who), life.Clock.Now);
        if (Best(name, shot.Matter, at) is not Learned known || ((ITalkRules)this).Says(name, "player", known, at) is not { Account: Account said } saying) return "";
        Talk.Tell(name, "player", at, shot.Matter);
        string what = said.Who == name ? "I was shot" : said.What == TownAnswers.ABang ? "there was a bang at the well" : said.What, by = said.By switch { null => "", "player" => " It was you.", var one => $" It was {one}." };
        string from = known.Own && said.What == TownAnswers.ABang ? "I heard a bang at the well." : known.How switch
        {
            How.Told => $"{known.From} says that {what}.",
            How.Read => $"It says at the well that {what}.",
            How.Saw => $"I saw it. {char.ToUpperInvariant(what[0])}{what[1..]}.",
            _ => $"{what}.",
        };
        return $"\"{from}{by}\"{(saying.KeepsBack ? $" {name} looks away. There is something they aren't saying." : "")}";
    }

    /// <summary>What stands on the notice. Whoever reads it aloud is the player.</summary>
    internal string Reads()
    {
        double at = life.Clock.Now;
        Learned[] all = [.. answers.Knows.Of(Notice, Moment(at)).OrderByDescending(one => (one.Account.At, one.Account.By is not null))];
        if (all.Length == 0) return "Nothing stands there.";
        Talk.Reads("player", Notice, at);
        return $"The notice says: \"{string.Join(' ', all.GroupBy(one => one.Account.Matter).Select(some => (Said: some.First(), By: some.FirstOrDefault(one => one.Account.By is not null)?.Account.By))
            .Select(one => $"At {((IKnowingRules)answers).Time(one.Said.Account.At)}: {one.Said.Account.What}. {(one.By is null ? "Who knows who it was?" : one.By == "player" ? "It was the stranger who walks about here." : $"It was {one.By}.")}"))}\"";
    }

    /// <summary>Everybody whom the last shot has reached, each below whoever they have it from.</summary>
    internal IReadOnlyList<string> Went() => answers.Shots is [.., var shot] ? answers.Knows.TellFollowed(shot.Number, Moment(life.Clock.Now)) : [];
}
