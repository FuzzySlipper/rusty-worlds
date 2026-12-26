using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Street;

/// <summary>What a save has of the night: who has taken in how much, what they know, what is left to be found, and the switches.</summary>
internal sealed record NightSave(KnowledgeState Knows, IReadOnlyList<Noticer> Notices, TracesState Traces, bool Rain, bool Marks, int Caught, double AwakeUntil, double Wary, double Walked, double FreeUntil, Watch Watch, Stirred Stirred)
{
    /// <summary>Whether the player was asleep, and where they stood in the last step, by which their speed goes.</summary>
    public bool Sleeps { get; init; }
    public Vector3? Were { get; init; }
}

/// <summary>
/// The street after the bell, when nobody may be about: a watchman goes his round with a lantern, the keeper sleeps above her shop, and a dog lies by the
/// inn. The player wants a loaf from the shelf, and to be gone with it. Here it is said who minds whom, what makes somebody easy to see and to
/// hear tonight, and what they can say of it afterwards. How it adds up is Worlds' (<see cref="Noticing"/>).
/// </summary>
internal sealed class Night : INoticingRules, IKnowingRules
{
    internal const string Guard = "watchman", Dog = "dog", Keeper = "keeper", Player = "player", Gap = "gap";

    /// <summary>What they know something of: noises, somebody who is out, and the bread.</summary>
    internal const string Noise = "noise", Prowler = "prowler", Bread = "bread", Cries = "cries", Barks = "barks";

    /// <summary>The lantern is what makes him easy to get past: one sees where he is. It also shows whoever is near him.</summary>
    private const float LanternTo = 6.5f, Moonlight = .1f, Stride = .9f;

    private readonly Street street;
    private readonly StreetTime time;
    private readonly List<(Trace Trace, float Left)> left = [];
    private readonly List<string> asked = [];
    private Vector3? were;
    private float speed;
    private double walked, wary, awakeUntil, freeUntil;

    internal Night(Street street, StreetTime time, double played, NightSave? saved)
    {
        // Whoever makes up their mind before the first step goes by the time as well.
        (this.street, this.time, Now) = (street, time, played);
        Knows = new Knowledge(this);
        Notices = new Noticing(this, street.Ground.Barriers, Knows);
        // The shelf is full again in the morning, and by then she has seen it.
        Traces = new Traces(static (_, _) => 1);
        if (saved is null) return;
        Knows.Restore(saved.Knows);
        Notices.Restore(saved.Notices);
        Traces.Restore(saved.Traces);
        (Rain, Marks, Caught, awakeUntil, wary, walked, freeUntil, Watch, Stirred) = (saved.Rain, saved.Marks, saved.Caught, saved.AwakeUntil, saved.Wary, saved.Walked, saved.FreeUntil, saved.Watch, saved.Stirred);
        (Sleeps, were) = (saved.Sleeps, saved.Were);
    }

    internal NightSave Save(double played) => new(Knows.Read(played), Notices.Read(), Traces.Read(), Rain, Marks, Caught, awakeUntil, wary, walked, freeUntil, Watch, Stirred) { Sleeps = Sleeps, Were = were };

    internal Street Street => street;
    internal Knowledge Knows { get; }
    internal Noticing Notices { get; }
    internal Traces Traces { get; }

    /// <summary>The time in seconds of play, by which everything here goes.</summary>
    internal double Now { get; private set; }

    /// <summary>Whether it rains, which drowns steps and hides a little.</summary>
    internal bool Rain { get; set; }

    /// <summary>Whether the mark at the edge of the picture is shown.</summary>
    internal bool Marks { get; set; } = true;

    /// <summary>How often the watchman has got hold of the player.</summary>
    internal int Caught { get; private set; }

    /// <summary>What the watchman is at, and when the others last stirred.</summary>
    internal Watch Watch { get; set; } = new();
    internal Stirred Stirred { get; set; } = new();

    /// <summary>Whether the player sleeps until the shop is open.</summary>
    internal bool Sleeps { get; private set; }

    /// <summary>Whether the keeper is up, and at her window until it is quiet again.</summary>
    internal bool KeeperIsUp => Now < awakeUntil || street.Hours.ShopHours;

    /// <summary>Whether nobody may be out: from the bell until the doors are opened.</summary>
    internal bool IsNight => street.Hours.Hour is < StreetLocks.HouseOpens or >= StreetLocks.HouseShuts;

    /// <summary>How light it is under the open sky, from the moon to the day.</summary>
    internal float Sky => street.Hours.Hour is >= 5 and < 21 and double hour ? Math.Clamp(Moonlight + (float)(hour - 5) * .45f, Moonlight, 1) : Moonlight;

    /// <summary>Told who has got further in noticing something, as it happens.</summary>
    internal event Action<Change>? Changed;

    /// <summary>Sets the player down somewhere else, once the scene knows how.</summary>
    internal Action? BringsHome { get; set; }

    // What there is to notice, and who does.

    public void Watchers(List<Watcher> watchers)
    {
        foreach (string who in (ReadOnlySpan<string>)[Guard, Dog, Keeper, "neighbour"])
            if (Standing(who) is { Fate: Fate.Alive } one)
                watchers.Add(new(who, new(Eyes(one), Facing.Forward(HeadOf(who, one)))) { Looks = who is Guard or Dog || who == Keeper && KeeperIsUp, Keen = who == Guard && Now < wary });
    }

    public void Subjects(List<Subject> subjects)
    {
        if (Standing(Player) is { Fate: Fate.Alive } you && !Sleeps && Now >= freeUntil)
            subjects.Add(new(new(Player, ThingKind.Someone, you.Feet, you.Body)) { Speed = speed, Crouched = you.Body.Height < 1.5f, Light = Light(you.Middle) });
        // A shutter that stands open at night, and what is missing on the shelf behind it.
        if (IsNight && !street.Opening("shutter").Shut)
            subjects.Add(new(new("shutter", ThingKind.Place, StreetMap.Shutter.Centre with { Y = 1 }, new(.6f, 1.2f))) { Light = Light(StreetMap.Shutter.Centre + new Vector3(.5f, 0, 0)) });
        left.Clear();
        Traces.Find(Now, left);
        if (left.Count > 0) subjects.Add(new(new(Gap, ThingKind.Something, StreetMap.Gap.Centre with { Y = 1.02f }, new(.25f, .3f))) { Light = Sky });
    }

    /// <summary>Nobody minds who is about by day, or stays on their own straw, unless they come after them there. A gap says something only to somebody who knows how full the shelf was. The neighbour sleeps, and only hears.</summary>
    public bool Minds(in Watcher watcher, in Subject subject) => subject.Thing.Id switch
    {
        Player => IsNight && watcher.Id != "neighbour" && (!StreetMap.IsHome(subject.Thing.Feet) || HasSeen(watcher.Id, Player)),
        Gap => watcher.Id == Keeper && !IsNight && !StreetMap.IsLoft(watcher.From.Eyes),
        _ => watcher.Id == Guard,
    };

    /// <summary>Between the first sign and knowing there is time to do something about it. That is what makes it fair.</summary>
    public Taking By(string watcher) => Unhurried;
    private static readonly Taking Unhurried = new() { Warns = 1.2f };

    public void Sees(in Watcher watcher, in Subject subject, float metres, Influences influences)
    {
        Influencing.Facing(watcher, subject, influences);
        if (influences.All == 0) return;
        Influencing.Distance(metres, influences);
        Influencing.Size(subject, influences);
        Influencing.Moving(subject, influences);
        Influencing.Open(watcher, subject, influences);
        influences.Add(subject.Light > Sky + .15f ? "lamplight" : "dark", subject.Light);
        if (Rain) influences.Add("rain", .7f);
    }

    /// <summary>The influence of this scene's own is the rain. Nothing in Worlds knows of it.</summary>
    public void Hears(in Watcher watcher, in Sound sound, float metres, Influences influences)
    {
        if (Rain) influences.Add("rain", .45f);
        if (watcher.Id == Dog) influences.Add("sharp ears", 1.4f);
        else if (!watcher.Looks) influences.Add("asleep", .7f);
    }

    /// <summary>Where they are is known as long as they are seen, so that a cry in the end says where they went.</summary>
    Spot? INoticingRules.SpotOf(in Thing thing) => new Spot(StreetMap.Street, thing.Feet);

    /// <summary>Whether they can tell who it is depends on how near and how light it is, and once they have they go on knowing it for as long as they have them before them.</summary>
    private bool Recognizes(in Watcher watcher, in Subject subject)
    {
        if (watcher.Id == Dog) return false;
        if (Vector3.Distance(watcher.From.Eyes, subject.Thing.Middle) < 7 && subject.Light > .3f) return true;
        if (Notices.Of(watcher.Id, subject.Thing.Id) is not { How: Awareness.Knows } aware) return false;
        foreach (Learned one in Knows.Of(watcher.Id, Now)) if (one.Account.Number == aware.Number) return one.Account.By == Player;
        return false;
    }

    /// <summary>Whoever can't tell who it was has seen somebody take it, and says no more than that.</summary>
    Account INoticingRules.Saw(in Watcher watcher, in Subject subject, Account act, bool known) =>
        known && Recognizes(watcher, subject) ? act : act with { By = null, What = "somebody took a loaf from the shelf", Sure = Sure.Fairly };

    /// <summary>By day the keeper sees only that there is a loaf too few.</summary>
    Account INoticingRules.Knows(in Watcher watcher, in Subject subject, double at)
    {
        Spot where = new(StreetMap.Street, subject.Thing.Feet);
        if (subject.Thing.Id == Gap) return new(Bread, "a loaf is missing from the shelf") { At = at, Where = where, Happening = left.Count > 0 ? left[^1].Trace.Happening : null };
        if (subject.Thing.Id != Player) return new("shutter", "the shop's shutter stands open") { At = at, Where = where };
        bool knows = Recognizes(watcher, subject);
        return new(Prowler, knows ? "you are out after the bell" : "somebody is out after the bell") { By = knows ? Player : null, At = at, Where = where, Sure = knows ? Sure.Certain : Sure.Fairly };
    }

    /// <summary>What happens above the shop and in the street goes by the window up there, which is open.</summary>
    public float Round(Vector3 from, Vector3 to, float within) =>
        StreetMap.IsLoft(from) != StreetMap.IsLoft(to) && !Indoors(StreetMap.IsLoft(from) ? to : from) ? Vector3.Distance(from, StreetMap.Window) + Vector3.Distance(StreetMap.Window, to) : float.PositiveInfinity;

    private static bool Indoors(Vector3 at)
    {
        foreach (Room room in StreetMap.Rooms) if (room.Has(at)) return true;
        return false;
    }

    // What they remember. A noise is gone after a night and a day, and so is whoever was out.

    public double Lasts(string holder, Learned learned) => 33 * time.SecondsAnHour;
    public float Weighs(string holder, Learned learned) => learned.Account.Matter == Bread ? 2 : learned.Account.What == "steps" ? 0 : 1;
    public string Name(string id) => id == Player ? "You" : $"The {id}";
    public string Time(double at) => StreetWords.Time(time.At(at) % 24);
    public string Say(Account account) => $"{char.ToUpperInvariant(account.What[0])}{account.What[1..]}";

    // What goes on.

    internal Standing? Standing(string who) => street.Roster.TryGet(street.Of(who), out _) ? street.Roster.StandingOf(street.Of(who)) : null;
    internal static Vector3 Eyes(in Standing one) => one.Feet + Vector3.UnitY * (one.Body.Height * .92f);

    /// <summary>Which way somebody looks, in radians: at whatever makes them uneasy, and otherwise straight ahead. It is what the player sees of it.</summary>
    internal float HeadOf(string who, in Standing one) =>
        who is Guard or Dog or Keeper && Upset(who) is Aware what && (what.Where - one.Feet) with { Y = 0 } is var way && way.LengthSquared() > .01f ? Facing.Yaw(way) : one.Yaw;

    /// <summary>What makes somebody the most uneasy now, or what they have before them. Null while they are calm.</summary>
    internal Aware? Upset(string who)
    {
        // By day nothing is amiss.
        if (!IsNight) return null;
        Aware? most = null;
        foreach (Aware one in Notices.Of(who))
        {
            if (one.How == Awareness.Unaware || one.Of == Gap) continue;
            // Somebody they have before them comes before everything else, and otherwise whatever came last.
            if (one is { Of: Player, How: Awareness.Knows }) return one;
            if (most is null || one.Since > most.Since) most = one;
        }
        return most;
    }

    internal bool HasSeen(string who, string whom) => Notices.HowMuch(who, whom) == Awareness.Knows;

    /// <summary>How much light is on a spot: that of the sky, and of every lamp that shines on it past the walls.</summary>
    internal float Light(Vector3 at)
    {
        Span<Lamp> lamps = [new(StreetMap.InnLamp, 5), new(Lantern, LanternTo, 1.2f), new(StreetMap.Window, KeeperIsUp && !street.Hours.ShopHours ? 3.5f : 0, .7f)];
        return Lamplight.On(street.Ground.Barriers, at, Sky, lamps);
    }

    /// <summary>Where the watchman's lantern hangs, in his right hand before him.</summary>
    internal Vector3 Lantern => Standing(Guard) is Standing guard ? guard.Feet + Facing.Forward(guard.Yaw) * .7f + Facing.Forward(guard.Yaw + MathF.PI / 2) * .35f + Vector3.UnitY * 1.05f : default;

    internal void Step(float seconds, double played, Vector3 feet)
    {
        Now = played;
        float far = were is Vector3 last ? Vector2.Distance(new(last.X, last.Z), new(feet.X, feet.Z)) : 0;
        were = feet;
        // Somebody who was set down elsewhere hasn't walked there.
        if (far > 1) far = 0;
        speed = far / seconds;
        walked += far;
        Tell();
        Notices.Step(played);
        Tell();
        if (walked >= Stride && !Sleeps && played >= freeUntil && IsNight && !StreetMap.IsHome(feet) && Standing(Player) is Standing you)
        {
            walked = 0;
            float carries = you.Body.Height < 1.5f ? 3 : speed > 2.5f ? 9 : 6;
            Notices.Sounds(new(Player, feet, carries, new(Noise, "steps") { At = played, Where = new(StreetMap.Street, feet), Within = 2, Sure = Sure.Fairly }), played);
            Tell();
        }
        if (Sleeps && time.At(played) % 24 is >= 7.8 and < 12) (Sleeps, freeUntil) = (false, 0);
    }

    // What came of it since the last time it was asked, for the minds and for the player's page.
    private void Tell()
    {
        foreach (Change change in Notices.Changes)
        {
            if (told.Contains(change)) continue;
            told.Add(change);
            Changed?.Invoke(change);
            if (change is { Watcher: Keeper, Of: Gap, Learned: not null }) Misses();
            if (change.Watcher != "neighbour" && change.Of == Player && change.Is > change.Was && Notices.Of(change.Watcher, Player)?.Why is Reason why)
            {
                whys.RemoveAll(one => one.Who == change.Watcher);
                whys.Insert(0, (change.Watcher, Sentence(change.Watcher, change.Is, why)));
            }
        }
        told.RemoveAll(one => !Notices.Changes.Contains(one));
    }
    private readonly List<Change> told = [];

    /// <summary>In the morning she puts together what she has seen with what she heard in the night. That she does so is this scene's, and not Worlds'.</summary>
    private void Misses()
    {
        Says(Keeper, "\"There is a loaf missing! I counted them last night.\"", 70);
        Learned? heard = Knows.Of(Keeper, Now).Where(one => one.Account.Matter is Noise or Prowler or Barks && one.Account.What != "steps").OrderByDescending(one => one.Account.Sure).ThenBy(one => one.Account.At).FirstOrDefault();
        Says(Keeper, heard is null ? "\"And I haven't heard a thing.\"" : $"\"And I heard something in the night, at about {Time(heard.Account.At)}: {heard.Account.What}.\"", 70);
        Traces.Mend("shelf");
    }

    /// <summary>Somebody has used something. What of it can be heard is heard by whoever is near, and what the player takes is seen by whoever has them in view.</summary>
    internal void Used(in Used used, bool heard, Happening happened)
    {
        string who = street.NameOf(used.Who);
        Spot where = new(StreetMap.Street, used.Where);
        if (heard && IsNight) Notices.Sounds(new(who, used.Where, used.Carries, new(Noise, StreetWords.SoundOf(used.Verb.Name)) { At = Now, Happening = happened.Number, Where = where, Within = 3 }), Now);
        if (used is { Thing: "shelf", How: UsedHow.Done, Hands: not null } && street.ShelfIsFull) Traces.Mend("shelf");
        if (who == Player && used is { Thing: "shelf", How: UsedHow.Done, Hands: Handover hands, Verb.Name: "take" } && hands.Went.Any(one => one.Item == StreetGoods.Bread.Id))
        {
            Traces.Leaves(Gap, Now, where, happened.Number, "shelf");
            Knows.Learns(Player, new(Bread, "you took a loaf from the shelf") { By = Player, At = Now, Happening = happened.Number, Where = where }, How.Felt, Now);
            Notices.Shows(Player, new(Bread, "you took a loaf from the shelf") { By = Player, At = Now, Happening = happened.Number, Where = where }, 1.5f, Now);
        }
        Tell();
    }

    /// <summary>Somebody says something. Whoever doesn't see them hears the words all the same, but not whose they are.</summary>
    internal void Says(string who, string words, float carries = 30) => street.Happens("said", who, $"somebody say {words}", carries, Standing(who) is Standing one ? Eyes(one) : default, $"The {who}: {words}");

    internal void Growls(Vector3 at) => street.Happens("said", Dog, "a dog growling", 12, at, "The dog growls.");

    internal void Barks_(Vector3 at)
    {
        Happening bark = street.Happens("barks", Dog, "a dog barking", 25, at);
        Notices.Sounds(new(Dog, at, 25, new(Barks, "the dog barking") { At = Now, Happening = bark.Number, Where = new(StreetMap.Street, at) }), Now);
        Tell();
    }

    /// <summary>The keeper cries out, and whoever hears it knows from her where she saw somebody.</summary>
    internal void Cry(Aware about)
    {
        Says(Keeper, "\"Thief! Thief! There, in the street!\"");
        Happening cry = street.Happens("cries", Keeper, "a woman crying out", 40, StreetMap.Window);
        Account known = Knows.GoesBy(Keeper, Prowler, Now).Goes?.Account ?? Knows.Learns(Keeper, new(Prowler, "somebody is at the shop") { At = Now, Happening = cry.Number, Where = new(StreetMap.Street, about.Where) }, How.Reasoned, Now).Account;
        Notices.Sounds(new(Keeper, StreetMap.Window, 40, known) { Tells = true }, Now);
        Tell();
    }

    /// <summary>The keeper gets up, or stays up a little longer.</summary>
    internal void GetsUp(double until) => awakeUntil = Math.Max(awakeUntil, until);

    /// <summary>From now on the watchman looks out for somebody, for so long.</summary>
    internal void IsWary(double until) => wary = Math.Max(wary, until);

    /// <summary>Whether the watchman could take the player by the arm: they really are within his reach, wherever he thinks they are, and nothing stands in between.</summary>
    internal bool CanCatch() => Standing(Guard) is Standing guard && Standing(Player) is Standing you && Vector3.Distance(guard.Feet, you.Feet) <= 1.1f
        && !street.Ground.Barriers.Stops(Reaching.Hand, guard.Middle, you.Middle);

    /// <summary>The watchman has the player by the arm.</summary>
    internal void Catches()
    {
        Notices.Touches(Guard, Player, Now);
        Tell();
        string? back = street.GivesBack();
        // An apple he takes back doesn't fill the gap.
        if (street.ShelfIsFull) Traces.Mend("shelf");
        Caught++;
        street.Tell("said", Player, $"The {Guard} takes you by the arm{(back is null ? "" : $", takes {back} from you")} and brings you back to your straw. \"Stay there until morning!\"");
        foreach (string who in (ReadOnlySpan<string>)[Guard, Dog, Keeper]) Notices.Forget(who);
        freeUntil = Now + 6;
        BringsHome?.Invoke();
    }

    /// <summary>Why the player can't lie down to sleep now, or null when they do.</summary>
    internal string? Sleep()
    {
        if (!IsNight) return "It is day.";
        foreach (string who in (ReadOnlySpan<string>)[Guard, Dog, Keeper]) if (HasSeen(who, Player)) return "Somebody has just seen you.";
        Sleeps = true;
        return null;
    }

    // What the player and whoever works on it are told.

    /// <summary>Why each of them last got uneasy about the player or saw them, in a sentence each, and the last one first.</summary>
    internal string LastWhy => whys.Count == 0 ? "Nobody has noticed anything of you yet." : string.Join('\n', whys.Select(one => one.Why));
    private readonly List<(string Who, string Why)> whys = [];

    /// <summary>One sentence: how far off, what gave the player away and what hid them.</summary>
    private static string Sentence(string who, Awareness how, Reason why)
    {
        string did = (why.How, how) switch
        {
            (How.Heard, Awareness.Knows) => "knows by a sound that you are there",
            (How.Heard, _) => "has heard something of you",
            (How.Felt, _) => "has hold of you",
            (_, Awareness.Knows) => "has seen you",
            _ => "has glimpsed something",
        };
        return $"The {who} {did}: {why.Metres.ToString("0", CultureInfo.InvariantCulture)} m off. {Counts(why)}";
    }

    private static string Counts(Reason why)
    {
        string gave = Join(why.Each.Where(one => one.Factor > 1.05f && one.Name != Influencing.Far)), hid = Join(why.Each.Where(one => one.Factor < .95f && one.Name != Influencing.Far));
        return $"{(gave.Length > 0 ? $"Against you: {gave}. " : "")}{(hid.Length > 0 ? $"For you: {hid}." : "")}".TrimEnd();

        static string Join(IEnumerable<Influence> all) => string.Join(", ", all);
    }

    /// <summary>How it stands between somebody and the player now, and how long it would take if everything stayed as it is.</summary>
    internal string WhyNot(string who)
    {
        if (Notices.Explain(who, Player) is not Reason why) return $"You are nothing to the {who} now.";
        Taking by = By(who);
        Aware? aware = Notices.Of(who, Player);
        string so = $"The {who} is {why.Metres.ToString("0.#", CultureInfo.InvariantCulture)} m off and {(aware?.How ?? Awareness.Unaware) switch { Awareness.Knows => "knows about you", Awareness.Uneasy => "is uneasy", _ => "unaware of you" }}. {Counts(why)}";
        if (aware?.How == Awareness.Knows) return so;
        double sum = aware?.Sum ?? 0;
        return why.Comes <= by.Fades ? string.Create(CultureInfo.InvariantCulture, $"{so} That is {why.Comes:0.###} a second, and {by.Fades:0.##} fades: never, as you are now.")
            : string.Create(CultureInfo.InvariantCulture, $"{so} That is {why.Comes:0.###} a second, and {by.Fades:0.##} fades. With {sum:0.##} of {why.Enough:0.##} already there they know in {Math.Max(by.Warns, (why.Enough - sum) / (why.Comes - by.Fades)):0.#} s.");
    }

    internal static readonly string[] People = [Guard, Dog, Keeper, "neighbour"];

    /// <summary>What somebody knows, a line for each.</summary>
    internal string TellKnown(string who) => Knows.Tell(who, Now) is { Count: > 0 } lines ? $"The {who}:\n{string.Join('\n', lines)}" : $"The {who} knows of nothing tonight.";

    /// <summary>Whom everything that happened tonight has reached.</summary>
    internal string Followed()
    {
        asked.Clear();
        foreach (long happening in People.Append(Player).SelectMany(who => Knows.Of(who, Now)).Select(one => one.Account.Happening).OfType<long>().Distinct().Order())
            asked.AddRange(Knows.TellFollowed(happening, Now));
        return asked.Count == 0 ? "Nothing that happened tonight has reached anybody." : string.Join('\n', asked);
    }
}
