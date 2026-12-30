using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Saving;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>
/// The keeper's venison through days made up at random: rests, journeys, a cell, deer shot and venison given away, wherever the
/// player happens to be. Each of them passes in one go, and is then cut at random moments, saved and loaded on the way.
/// </summary>
public sealed class ErrandTests
{
    private const double Hour = Hours.Hour;

    // Where nobody else ever stands, or whoever is loaded there is set down a little to the side.
    private static readonly Vector3 AtTheStall = new(9, 0, 13), AtTheInn = new(-7.5f, 0, 11.2f);

    /// <summary>Whatever happens in the village happens at the same moments and in the same order, however the days were cut.</summary>
    [Fact]
    public void However_the_days_are_cut_the_errand_goes_the_same_way()
    {
        string? folder = Environment.GetEnvironmentVariable("ERRAND_RECORD");
        int seeds = folder is null ? 12 : 150;
        Dictionary<string, int> ends = [];
        for (int seed = 0; seed < seeds; seed++)
        {
            List<string>? whole = null;
            for (int cut = 0; cut < 4; cut++)
            {
                Days days = Days.Live(seed, cut);
                if (folder is not null) File.WriteAllText(Path.Combine(folder, $"{seed:000}-{cut}.txt"), days.Whole.ToString());
                if (whole is null)
                {
                    whole = days.Happened;
                    foreach (string end in days.Ends) ends[end] = ends.GetValueOrDefault(end) + 1;
                    continue;
                }
                if (AnythingGoes(seed)) continue;
                int first = Enumerable.Range(0, Math.Max(whole.Count, days.Happened.Count)).FirstOrDefault(i => whole.ElementAtOrDefault(i) != days.Happened.ElementAtOrDefault(i), -1);
                Assert.True(first < 0, $"Seed {seed}, cut {cut}, first differs at {first}: '{days.Happened.ElementAtOrDefault(first)}', and it should be '{whole.ElementAtOrDefault(first)}'.");
            }
        }
        if (folder is not null) File.WriteAllText(Path.Combine(folder, "ends.txt"), string.Join('\n', ends.OrderBy(end => end.Key).Select(end => $"{end.Key}: {end.Value}")));
        foreach (string end in (string[])["asked", "kept", "too late", "still open"]) Assert.True(ends.ContainsKey(end), $"None of them was {end}.");
    }

    /// <summary>
    /// The player waits at the stall with the venison while nobody keeps it, and then the keeper is back. Nothing says so, and the
    /// first moment that has anybody look is the noon by which it was wanted. What is due comes first, so it is too late.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_comes_at_the_noon_itself_comes_too_late(bool loaded) => VillagePlay.Run(homely: true, play =>
    {
        Hours hours = play.Village.Hours;
        foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("a fall"));
        play.Go(AtTheStall);
        play.Rest(9);
        play.Step();
        Assert.Contains(play.Village.Happenings, one => one.What == "errand" && one.Why == "asked");
        play.Rest(84 - hours.Now / Hour - .1);
        play.Go(AtTheStall);
        foreach (string who in (string[])["keeper", "cousin"]) play.Village.TakeAway(play.Village.Of(who), "a visit");
        play.Until(() => play.Village.Posts.Holder(Crossroads.Village.Village.StallPost) is null, 60, "nobody keeps the stall");
        ActorId deer = play.Village.Roster.Here.First(who => play.Village.Ledger.OriginOf(who).Kind == OriginKind.Born);
        Assert.True(play.Village.Take(deer, "venison", 2));
        play.Step();
        play.Village.LetGo(play.Village.Keeper);
        play.Until(() => play.Village.Posts.Holder(Crossroads.Village.Village.StallPost) is not null, 60, "she is back");
        Assert.True(hours.Now < 84 * Hour - 60);
        if (loaded) play.SaveAndLoad();
        play.Until(() => play.Village.Hours.Now >= 84 * Hour, 1200, "noon");
        Assert.Equal(["asked", "too late"], play.Village.Happenings.Where(one => one.What == "errand").Select(one => one.Why));
        Assert.Equal(84 * Hour, play.Village.Happenings.Last(one => one.What == "errand").At);
    }, hour: 22);

    /// <summary>
    /// Whether the keeper may fall in these days, and wolves are about. Her cousin takes the stall over when the village is next looked
    /// at, and a wolf hunts from where it stands then, so a save makes a difference. These are only for holding one build against another.
    /// </summary>
    private static bool AnythingGoes(int seed) => seed % 4 == 3;

    /// <summary>One run of days.</summary>
    private sealed class Days
    {
        private readonly VillagePlay play;
        private readonly Random cuts;
        private readonly int seed, cut;
        private long told;

        private Days(VillagePlay play, int seed, int cut) => (this.play, this.seed, this.cut, cuts) = (play, seed, cut, new Random(seed * 1000 + cut));

        /// <summary>Everything, to the last digit, for holding one build against another on the same machine.</summary>
        internal StringBuilder Whole { get; } = new();

        /// <summary>What happened and when, to the thousandth of a second.</summary>
        internal List<string> Happened { get; } = [];
        internal List<string> Ends { get; } = [];

        internal static Days Live(int seed, int cut)
        {
            Days? days = null;
            VillagePlay.Run(homely: seed % 5 != 0, play =>
            {
                Random dice = new(seed);
                days = new Days(play, seed, cut);
                if (!AnythingGoes(seed)) foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("a fall"));
                if (dice.Next(5) > 0) days.Do(100, 9, dice.NextDouble());
                for (int i = 0; i < 22 && play.Village.Ledger.FateOf(play.Village.Player) != Fate.Dead; i++) days.Do(dice.Next(100), dice.Next(1, 13), dice.NextDouble());
                (bool asked, double? until, _) = days.Errand;
                if (!asked) days.Ends.Add("never asked");
                if (until is not null) days.Ends.Add("still open");
            }, hour: new Random(seed).Next(24));
            return days!;
        }

        /// <summary>How the errand stands: whether it was asked for, by when it is wanted, and whether it was kept.</summary>
        private (bool Asked, double? Until, bool? Kept) Errand => play.Village.Hours.Venison is Quest quest ? (quest.Has(KeepersVenison.Asks), quest.Until(KeepersVenison.Noon), quest.End is string end ? end == KeepersVenison.Kept : null) : default;

        private void Do(int what, int many, double share)
        {
            Crossroads.Village.Village village = play.Village;
            Hours hours = village.Hours;
            string deed;
            if (village.Ledger.FateOf(village.Player) == Fate.Down) (deed, _) = ("lie", Pass(hours.WhyNoRest(Hours.Lies) is null, () => { hours.Clock.Begin(Hours.Lies); return Passing.GoesOn; }));
            else if (what >= 100) (deed, _) = ("sleep", Pass(() => hours.Rest(many, 0)));
            else if (what < 22) (deed, _) = ("to the stall", Go(AtTheStall));
            else if (what < 28) (deed, _) = ("to the street", Go(VillagePlay.Street));
            else if (what < 33) (deed, _) = ("to the moor", Go(VillagePlay.FarMoor));
            else if (what < 37) (deed, _) = ("to the gateway", Go(VillageMap.Gateway));
            else if (what < 43) (deed, _) = ("to the inn", Go(AtTheInn));
            else if (what < 53) (deed, _) = ("rest", Pass(() => hours.Rest(many, 0)));
            else if (what < 57) (deed, _) = ("until morning", Pass(() => hours.SleepUntilMorning(0)));
            // What comes at the deadline itself.
            else if (what < 61) (deed, _) = ("until noon", Pass(() => hours.Rest(Errand.Until is double until ? Math.Max((until - hours.Now) / Hour, .5) : 3, 0)));
            else if (what < 66) (deed, _) = ("set out", Pass(() => hours.SetOut(0)));
            else if (what < 80) (deed, _) = ("venison", Shoot((ulong)(many % 2 + 1)));
            else if (what < 83) (deed, _) = ("give one away", Give());
            else if (what < 90) (deed, _) = ("stand about", Steps(many * 15));
            else if (what < 92) (deed, _) = ("the keeper falls", AnythingGoes(seed) && Falls());
            else if (what < 94) (deed, _) = ("a room", Room());
            else if (what < 95) (deed, _) = ("a cell", Pass(() => hours.LockUp(many * Hour * 6, 0)));
            // Something comes while they lie there, and nobody looks for it before they get up.
            else (deed, _) = ("venison in a rest", Pass(() => hours.Rest(many, 0), share));
            Note(deed);

            bool Go(Vector3 to)
            {
                play.Go(to);
                return true;
            }

            bool Steps(int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    play.Step();
                    if (cut > 0 && cuts.Next(60) == 0) play.SaveAndLoad();
                }
                return true;
            }

            bool Give()
            {
                if (village.PackOf(village.Player).Stacks.Any(stack => stack.Item == "venison")) village.Leave(village.Keeper, "venison");
                return true;
            }

            bool Falls()
            {
                if (village.Ledger.FateOf(village.Keeper) == Fate.Alive) village.Harm.Hurt(village.Keeper, Blow.Everything("a fall"));
                return true;
            }

            bool Room()
            {
                village.Take(village.Keeper, "coin", 1);
                hours.HireRoom();
                return true;
            }
        }

        private bool Shoot(ulong many)
        {
            Crossroads.Village.Village village = play.Village;
            // Further in the moor may still be around or not, by where they were before.
            if (play.Feet.Z >= VillageMap.Beyond) return false;
            foreach (ActorId deer in village.Roster.Here.Where(who => village.Ledger.OriginOf(who).Kind == OriginKind.Born).OrderBy(who => who.Value).ToArray())
                if (village.Take(deer, "venison", many)) return true;
            return false;
        }

        private bool Pass(Func<Passing> begins, double venisonAfter = 2) => Pass(true, begins, venisonAfter);

        /// <summary>Has all of it pass, and goes back to it whenever something breaks it off. A wolf that comes is killed.</summary>
        private bool Pass(bool may, Func<Passing> begins, double venisonAfter = 2)
        {
            if (!may || begins() == Passing.Held) return false;
            double most = Hour * Math.Pow(10, 1 - cuts.NextDouble() * 1.5);
            double? venison = venisonAfter <= 1 && play.Village.Hours.Clock.Passage?.Length is double length ? play.Village.Hours.Now + length * venisonAfter : null;
            for (int i = 0; ; i++)
            {
                Assert.True(i < 5000, "It never ends.");
                if (cut > 0 && cuts.Next(5) == 0) play.SaveAndLoad();
                Hours hours = play.Village.Hours;
                if (hours.Clock.Passage is null) return true;
                double piece = cut == 0 ? double.PositiveInfinity : cuts.NextDouble() * most;
                bool shoots = venison is double at && at - hours.Now <= piece;
                Passing came = hours.GoOn(shoots ? Math.Max(venison!.Value - hours.Now, 0) : piece);
                Note("");
                if (came == Passing.Over || came == Passing.Held) return came == Passing.Over;
                if (shoots && Math.Abs(hours.Now - venison!.Value) < 1e-3)
                {
                    Shoot(2);
                    venison = null;
                    Note("venison");
                }
                if (hours.Clock.StoppedBy?.By == "wolf") foreach (string wolf in (string[])["wolf-1", "wolf-2"])
                    if (play.Village.Ledger.FateOf(play.Village.Of(wolf)) != Fate.Dead && play.Village.EnemyWithin(Hours.TooNear)) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("sword", play.Village.Player));
            }
        }

        private void Note(string deed)
        {
            Crossroads.Village.Village village = play.Village;
            bool errand = false;
            foreach (Happening one in village.Happenings.Where(one => one.Number > told))
            {
                Whole.Append(CultureInfo.InvariantCulture, $"  {one.At:R} {one.What} {one.Who} {one.By} {one.With} {one.Why} {one.Much:R} {one.Of:R}\n");
                // What a body comes to is worked out as an amount, and the last digit decides on which side of the same moment it falls.
                if (one.What is not ("tired" or "cold" or "hunger")) Happened.Add(string.Create(CultureInfo.InvariantCulture, $"{Math.Round(one.At, 2):0.00} {VillageWords.Say(one)}"));
                if (one.What != "errand") continue;
                errand = true;
                Ends.Add(one.Why!);
            }
            if (village.Happenings.Count > 0) told = village.Happenings[^1].Number;
            (bool asked, double? until, bool? kept) = Errand;
            string save = Save();
            Whole.Append(CultureInfo.InvariantCulture, $"{deed} {village.Hours.Now:R} asked={asked} until={until:R} kept={kept} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(save)))[..16]}\n");
            if (errand || Environment.GetEnvironmentVariable("ERRAND_ALL") is not null) Whole.Append(save).Append('\n');
        }

        /// <summary>All of the save but the errand, which stands beside it.</summary>
        private string Save()
        {
            JsonNode save = JsonNode.Parse(JsonSerializer.Serialize(play.Village.Save(), AsJson.Whole))!;
            save["People"]!["Hours"]!.AsObject().Remove("Quests");
            return save.ToJsonString();
        }
    }
}
