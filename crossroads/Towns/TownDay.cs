using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Towns;

namespace Crossroads.Towns;

/// <summary>What there is to do in a part of the day.</summary>
internal enum DayPart { Morning, Work, Noon, Evening, Night }

/// <summary>
/// The day of whoever lives in a town, by the clock in hours. It asks only what any town says of itself, and it doesn't know which one it is in: there is no name of a house or a town here, and no kind.
/// Homes and work are dealt out in the order in which the town names its houses.
/// </summary>
internal sealed class TownDay(Func<Town?> town)
{
    internal const double Hours = 24, NoonFrom = 12;

    private static readonly (double From, DayPart Part)[] parts = [(6, DayPart.Morning), (8, DayPart.Work), (NoonFrom, DayPart.Noon), (13, DayPart.Work), (17, DayPart.Evening), (21.5, DayPart.Night)];

    // Where each has their bed and their work, or null for whoever has none.
    private readonly Dictionary<ActorId, (int? Home, int? Post)> lives = [];

    internal int? HomeOf(ActorId who) => lives.GetValueOrDefault(who).Home;
    internal int? PostOf(ActorId who) => lives.GetValueOrDefault(who).Post;

    /// <summary>The part of the day it is, and when the next begins.</summary>
    internal static (DayPart Part, double Until) At(double now)
    {
        double day = Math.Floor(now / Hours) * Hours, hour = now - day;
        // It is asked in every step while something is going on.
        int next = -1;
        for (int i = parts.Length - 1; i >= 0 && parts[i].From > hour; i--) next = i;
        return next < 0 ? (parts[^1].Part, day + Hours + parts[0].From) : (next == 0 ? parts[^1].Part : parts[next - 1].Part, day + parts[next].From);
    }

    /// <summary>When the part of the day began that it is now.</summary>
    internal static double Began(double now)
    {
        double day = Math.Floor(now / Hours) * Hours, hour = now - day;
        int at = Array.FindLastIndex(parts, part => part.From <= hour);
        return at < 0 ? day - Hours + parts[^1].From : day + parts[at].From;
    }

    /// <summary>These people live there from now on. Whoever lives in a house where there is work does it, and the others go where hands are wanted.</summary>
    internal void MoveIn(IReadOnlyList<ActorId> people, IReadOnlyList<Building> buildings)
    {
        lives.Clear();
        Queue<int> beds = new(buildings.SelectMany(house => Enumerable.Repeat(house.Number, house.RoomFor(Good.Bed))));
        Dictionary<int, int> work = buildings.ToDictionary(house => house.Number, house => house.RoomFor(Good.Work));
        foreach (ActorId who in people) lives[who] = (beds.TryDequeue(out int home) ? home : null, null);
        foreach (ActorId who in people)
            if (lives[who].Home is int home && work[home] > 0) Hire(who, home);
        // Houses come before the fields.
        int[] order = [.. buildings.Select(house => house.Number).OrderBy(number => number == Building.OpenAir).ThenBy(number => number)];
        foreach (ActorId who in people)
            if (lives[who].Post is null && Array.Find(order, number => work[number] > 0) is var post && work.GetValueOrDefault(post) > 0) Hire(who, post);

        void Hire(ActorId who, int post)
        {
            lives[who] = lives[who] with { Post = post };
            work[post]--;
        }
    }

    /// <summary>The first house that is nothing but a home and that so many people leave empty, or null when they need them all.</summary>
    internal static int? Empty(IReadOnlyList<Building> buildings, int people)
    {
        foreach (Building house in buildings)
        {
            int beds = house.RoomFor(Good.Bed);
            if (people <= 0 && beds > 0 && house.RoomFor(Good.Work) == 0) return house.Number;
            people -= beds;
        }
        return null;
    }

    /// <summary>The list of reasons to be somewhere.</summary>
    internal Reason[] Lines(Ledger ledger, SetOut setOut, Func<ActorId, double, Stay?> visits, Func<ActorId, double, Stay?> brings) =>
    [
        Reason.WhatBecame(ledger),
        Reason.WithSomebody(ledger),
        setOut.AsReason(),
        new("something for somebody", brings),
        new("no home any more", Homeless),
        new("from the farms", visits) { IsUsual = true },
        new("their day", Usual) { IsUsual = true },
    ];

    private Stay? Homeless(ActorId who, double at)
    {
        (DayPart part, double until) = At(at);
        if (town() is not Town here || part != DayPart.Night || !lives.TryGetValue(who, out var its) || its.Home is int home && here.BuildingOf(home)?.RoomFor(Good.Bed) > 0) return null;
        return new("sleeps wherever there is room", Ends.When("they have a bed again", until)) { InTown = new(here.Name, [new(Good.GuestBed, Near: Near(here, its.Home)), new(Good.Seat), new(Good.Stand)]) };
    }

    private Stay? Usual(ActorId who, double at)
    {
        if (town() is not Town here || !lives.TryGetValue(who, out var its)) return null;
        (DayPart part, double until) = At(at);
        Vector3 near = Near(here, its.Home);
        List<Choice> wishes = [];
        // Half of them spend their free hours at home.
        bool stays = who.Value % 2 == 0;
        switch (part)
        {
            case DayPart.Night:
                if (its.Home is int bed) wishes.Add(new(Good.Bed, bed));
                break;
            case DayPart.Work:
                if (its.Post is int post) wishes.Add(new(Good.Work, post));
                wishes.Add(new(Good.Work, Near: near));
                break;
            case DayPart.Morning:
                AtHome();
                break;
            default:
                if (stays) AtHome();
                wishes.Add(new(Good.Seat, Near: near));
                if (!stays) AtHome();
                break;
        }
        // There is always the open air.
        if (part != DayPart.Night) wishes.Add(new(Good.Stand));
        string does = part switch { DayPart.Night => "sleeps", DayPart.Work => "is at work", DayPart.Morning => "begins the day", DayPart.Noon => "rests at noon", _ => "has done with work" };
        return new(does, Ends.On(until)) { InTown = new(here.Name, wishes) };

        void AtHome()
        {
            if (its.Home is int home) wishes.Add(new(Good.HomeSeat, home));
        }
    }

    private static Vector3 Near(Town here, int? home) => home is int number && here.Plan?.SiteOf(number) is Site site ? site.Middle : default;
}
