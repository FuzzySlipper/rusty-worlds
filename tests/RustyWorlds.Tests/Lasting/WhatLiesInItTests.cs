using System.Text.Json;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Tests.Handling;

namespace RustyWorlds.Tests.Lasting;

/// <summary>What lies in a house goes with the part it lies in, at that moment and wherever it is by then, and one can ask afterwards what became of it.</summary>
public sealed class WhatLiesInItTests
{
    private const string Letter = "the letter";

    /// <summary>The left house burns. The letter burns in its drawer there, or it was brought next door in time and burns when the fire has come over, or it is out of the houses altogether.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_letter_burns_where_it_is_and_its_history_says_where_and_when(bool nextDoor, bool saves)
    {
        Street street = new();
        street.Burn("left", 20);
        street.Burn("right", 50);
        street.Pass(10);
        if (nextDoor) street.Bring("left", "right", street.Game.Player);
        if (saves) street = new(street);
        street.Pass(19);
        History its = street.Game.Larder.Histories.Of(Letter)!;
        Assert.False(its.IsOver);
        for (double at = 20; at <= 60; at++) street.Pass(at);

        its = street.Game.Larder.Histories.Of(Letter)!;
        Assert.Equal((Became.Burnt, nextDoor ? "right drawer" : "left drawer", nextDoor ? 50d : 20d, true), (its.Last.What, its.Last.InName, its.Last.At, its.Last.IsEnd));
        Assert.Equal(nextDoor ? "the right house" : "the left house", its.Last.Because);
        Assert.NotNull(its.Last.Where);
        Assert.Equal(nextDoor ? ["given", "brought", Became.Burnt] : ["given", Became.Burnt], its.Lines.Select(line => line.What));
        Assert.Empty(street.Game.Warned);
    }

    /// <summary>Two rooms with a drawer in each, in a cottage whose things are followed. All that joins the two is in <see cref="Changed"/>.</summary>
    private sealed class Street : ISiteRules
    {
        private readonly OngoingKind burns;
        private readonly Sites sites;

        internal Street(Street? before = null)
        {
            Game = new(histories: before is null ? null : JsonSerializer.Deserialize<List<History>>(JsonSerializer.Serialize(before.Game.Larder.Histories.Read(), Points), Points));
            Game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
            burns = new("burns", (one, moment) => sites!.Set(one.Part, Left.Gone, moment));
            sites = new(this, [burns]);
            foreach (string house in (string[])["left", "right"]) sites.Add(new SitePlan(house, new PartPlan("room")));
            if (before is not null)
            {
                sites.Restore(JsonSerializer.Deserialize<SitesState>(JsonSerializer.Serialize(before.sites.Read()))!);
                Game.Restore([.. before.Game.Changed]);
                Game.Village.Roster.Step(before.Game.Village.Roster.Now);
            }
            Game.Add("left drawer", new(-3, 0, -1), Game.Larder.Chest());
            Game.Add("right drawer", new(3, 0, -1), Game.Larder.Chest());
            if (before is not null) return;
            Assert.True(Game.Contents.TryGet("left drawer", out HoldsThings? drawer));
            Game.Larder.Put(drawer.Container, Larder.Book, 1);
            Assert.True(Game.Contents.Follow(Letter, Game.Larder.Lot("left drawer", "book"), new("given")));
        }

        private static readonly JsonSerializerOptions Points = new() { IncludeFields = true };
        internal Cottage Game { get; }

        internal void Burn(string house, double until) => sites.Begin(burns, Of(house), 0, until);
        private SitePart Of(string house) => sites.TryGet(house, out Site? site) ? site.Part("room") : throw new ArgumentException(house);
        internal void Bring(string from, string to, RustyWorlds.Actors.ActorId who) => Assert.NotNull(Game.Contents.Do(new Deal(new Goes($"{from} drawer", $"{to} drawer", Portion.Everything)) { Cause = new("brought", who) }, out _));

        internal void Pass(double until)
        {
            Game.Village.Roster.Step(until);
            sites.SettleAt(until);
            Game.Contents.Step();
        }

        public bool Is(SitePart part, string asked) => false;
        public void Answers(SitePart part, string asked, bool now, double moment) { }
        public void Changed(SitePart part, Left was, double moment)
        {
            if (part.Left == Left.Gone) Game.Things.Remove($"{part.Site.Name} drawer", new(Became.Burnt, Because: $"the {part.Site.Name} house"));
        }
    }
}
