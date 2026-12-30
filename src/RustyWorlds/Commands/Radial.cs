using System.Globalization;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Commands;

/// <summary>A declared slot entry for <see cref="Radial.Paged"/>: fixed optional place plus a builder evaluated when shown.</summary>
/// <param name="Place">Fixed 0-based slot index, or null for declared order.</param>
/// <param name="Build">Builds the line as it stands now, or null when this direction is currently empty.</param>
public readonly record struct RadialSlot(int? Place, Func<RingLine?> Build);

/// <summary>
/// Builds rings from declared <see cref="Actions"/>, from <see cref="UseKey"/> uses (with a game-supplied verb table), and
/// for <see cref="Amount"/> choices (1, Half, All, Number…) without scenes hand-building rings.
/// <para>Places depend only on what is declared: an inapplicable entry leaves its direction empty rather than moving neighbours,
/// a heading with one declared entry promotes that entry directly, and more than eight declared entries overflow to "More" at
/// the eighth place.</para>
/// </summary>
public static class Radial
{
    /// <summary>
    /// Lays out declared entries into fixed directions. Up to eight declared slots fit on one ring; more than eight keep
    /// slots 0–6 fixed and place "More" at slot 7 (recursively). Empty slots stay null and never shift neighbours.
    /// </summary>
    public static Ring Paged(string title, IReadOnlyList<RadialSlot> declared, int minPlaces = 0, string moreTitle = "More", string isEmpty = "There is nothing on it yet.")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(declared);
        Func<RingLine?>?[] slots = Assign(declared, minPlaces);
        return PageOf(title, slots, 0, moreTitle, isEmpty);
    }

    /// <summary>
    /// Collects every action in <paramref name="actions"/> with a <see cref="PlayerAction.Radial"/> into fixed heading slots in
    /// declaration order. A heading with one declared action promotes that entry directly (leaving its slot empty while
    /// <see cref="RadialPlace.When"/> is false); one with several opens a sub-ring.
    /// </summary>
    public static IReadOnlyList<RadialSlot> Headings(Actions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        List<string> order = [];
        Dictionary<string, List<PlayerAction>> byHeading = new(StringComparer.Ordinal);
        foreach (PlayerAction action in actions.All)
        {
            if (action.Radial is not { } place) continue;
            if (!byHeading.TryGetValue(place.Heading, out List<PlayerAction>? list))
            {
                order.Add(place.Heading);
                byHeading[place.Heading] = list = [];
            }
            list.Add(action);
        }
        List<RadialSlot> result = [];
        foreach (string heading in order)
        {
            List<PlayerAction> list = byHeading[heading];
            if (list.Count == 1)
            {
                PlayerAction single = list[0];
                result.Add(new RadialSlot(null, () => EntryFor(single, heading)));
            }
            else
            {
                RingLine subLine = RingLine.To(HeadingRing(heading, actions, list));
                result.Add(new RadialSlot(null, () => subLine));
            }
        }
        return result;
    }

    /// <summary>
    /// Builds a root ring directly from declared headings in <paramref name="actions"/> (for games without separate base slots).
    /// </summary>
    public static Ring OfActions(string title, Actions actions, int minPlaces = 0, string moreTitle = "More")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(actions);
        return Paged(title, Headings(actions), minPlaces, moreTitle);
    }

    /// <summary>
    /// Builds a heading ring whose entries come from <paramref name="actions"/> under <paramref name="heading"/>,
    /// including any action declared later (such as a container verb learned via <see cref="UseActions"/>) at its declared Place
    /// without moving existing entries.
    /// </summary>
    public static Ring HeadingFrom(string heading, Actions actions, IReadOnlyList<string>? declaredNames = null, int minPlaces = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);
        ArgumentNullException.ThrowIfNull(actions);
        // Collect actions already declared under this heading, plus any expected names so their slots stay reserved from the start.
        List<(string Name, int? Place)> declared = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (PlayerAction action in actions.All)
        {
            if (action.Radial is not { } place || !string.Equals(place.Heading, heading, StringComparison.Ordinal)) continue;
            if (seen.Add(action.Name)) declared.Add((action.Name, place.Place));
        }
        if (declaredNames is not null)
        {
            foreach (string name in declaredNames)
                if (seen.Add(name)) declared.Add((name, null));
        }
        // Check dynamically for actions added later with explicit Place under this heading.
        return new Ring(heading, () =>
        {
            List<RadialSlot> slots = [];
            HashSet<string> included = new(StringComparer.Ordinal);
            foreach ((string name, int? fixedPlace) in declared)
            {
                included.Add(name);
                PlayerAction? action = actions.Find(name);
                slots.Add(new RadialSlot(action?.Radial?.Place ?? fixedPlace, () => action is null ? null : ActionLine(action)));
            }
            foreach (PlayerAction action in actions.All)
            {
                if (action.Radial is not { } place || !string.Equals(place.Heading, heading, StringComparison.Ordinal)) continue;
                if (included.Add(action.Name)) slots.Add(new RadialSlot(place.Place, () => ActionLine(action)));
            }
            return Paged(heading, slots, minPlaces).Lines;
        })
        { IsEmpty = $"There is nothing under {heading} right now." };
    }

    /// <summary>
    /// Builds the unified radial for a thing or person (<see cref="UseKey.Showing"/>).
    /// Places go by verb according to <paramref name="verbPlaces"/> (so talk, search, open, take, etc. always sit in the same
    /// direction across everything); unlisted verbs fill free slots in declared order, and > 8 uses overflow to "More" at slot 7.
    /// When <paramref name="search"/> is supplied and the thing is an open container with items, a "Take" sub-ring with
    /// 1 / Half / All / Number… amounts is also placed in the "take" verb slot automatically.
    /// When <paramref name="include"/> is supplied, uses for which it returns false (such as conversation topics kept in a
    /// dedicated topic list) are omitted from the radial.
    /// </summary>
    public static Ring OfUses(
        string title,
        UseKey key,
        out int? defaultSlot,
        IReadOnlyDictionary<string, int>? verbPlaces = null,
        Func<string, string, Refusal?>? wouldRefuse = null,
        Search? search = null,
        Func<Use, bool>? include = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(key);
        int places = verbPlaces is { Count: > 0 } ? Ring.Places : Math.Max(1, Math.Min(Ring.Places, key.Shown.Count));
        defaultSlot = SlotOfFirstUse(key, verbPlaces, places, search, include);
        return BuildUsePage(title, key, verbPlaces, wouldRefuse, search, include, places, pageOffset: 0);
    }

    /// <summary>
    /// Builds the 4-direction Amount sub-ring for an action with <see cref="Amount"/>:
    /// Up (0) = Least (1), Right (1) = Half, Down (2) = All, Left (3) = Number… (starting at half).
    /// Any place that would duplicate another (such as Half of 2 = 1) stays null/empty.
    /// </summary>
    public static Ring OfAmounts(string title, PlayerAction action, string? choice = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(action);
        Amount amount = action.Much ?? throw new ArgumentException($"Action '{action.Name}' has no Amount.", nameof(action));
        return new Ring(title, () => BuildAmountLines(title, action, amount, choice));
    }

    /// <summary>Builds a single ring line for a declared action (direct ask, choices sub-ring, or amount sub-ring).</summary>
    public static RingLine? ActionLine(PlayerAction action, string? fallbackWords = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        RadialPlace? place = action.Radial;
        string words = place?.Words ?? fallbackWords ?? Humanize(action.Name);
        if (action.Choices is not null)
        {
            if (place?.When is { } when && !when(new Asked(action.Name))) return null;
            Ring choicesRing = ChoicesRing(words, action);
            return RingLine.To(choicesRing);
        }
        Asked baseAsked = new(action.Name);
        if (place?.When is { } actionWhen && !actionWhen(baseAsked)) return null;
        if (ShouldAskAmount(action, null, out double least, out double most, out bool whole, out double? available))
            return RingLine.To(OfAmounts(words, action, choice: null));
        Asked finalAsked = available is double exact && exact == least ? baseAsked with { Much = exact } : baseAsked;
        return new RingLine(words, finalAsked) { Minded = action.Minded?.Invoke(finalAsked) == true };
    }

    /// <summary>Turns a lowercase hyphenated identifier (such as "halt-wagon") into readable title text ("Halt wagon").</summary>
    public static string Humanize(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string spaced = raw.Replace('-', ' ');
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    private static RingLine? EntryFor(PlayerAction action, string heading)
    {
        // A heading with one declared entry promotes the entry itself: if the action has choices, title it by the heading
        // (or custom Words) so opening the heading lands directly on those choices without a double sub-ring.
        string? fallback = action.Choices is not null ? heading : null;
        return ActionLine(action, fallback);
    }

    private static Ring HeadingRing(string heading, Actions actions, List<PlayerAction> initial)
    {
        string[] initialNames = [.. initial.Select(static a => a.Name)];
        return new Ring(heading, () =>
        {
            List<RadialSlot> slots = [];
            HashSet<string> included = new(StringComparer.Ordinal);
            foreach (string name in initialNames)
            {
                included.Add(name);
                PlayerAction? action = actions.Find(name);
                slots.Add(new RadialSlot(action?.Radial?.Place, () => action is null ? null : ActionLine(action)));
            }
            // Any action learned later under this same heading (such as "take" with a reserved Place) slots in without moving others.
            foreach (PlayerAction action in actions.All)
            {
                if (action.Radial is not { } place || !string.Equals(place.Heading, heading, StringComparison.Ordinal)) continue;
                if (included.Add(action.Name)) slots.Add(new RadialSlot(place.Place, () => ActionLine(action)));
            }
            return Paged(heading, slots).Lines;
        })
        { IsEmpty = $"There is nothing under {heading} right now." };
    }

    private static Ring ChoicesRing(string title, PlayerAction action)
    {
        return BuildChoicePage(title, action, pageOffset: 0);
    }

    private static Ring BuildChoicePage(string title, PlayerAction action, int pageOffset)
    {
        return new Ring(title, () =>
        {
            string[] choices = [.. action.Choices!()];
            if (choices.Length == 0) return [null];
            int remaining = choices.Length - pageOffset;
            if (remaining <= 0) return [null];
            bool hasMore = remaining > Ring.Places;
            int take = hasMore ? Ring.Places - 1 : remaining;
            RingLine?[] lines = new RingLine?[hasMore ? Ring.Places : take];
            for (int i = 0; i < take; i++)
            {
                string choice = choices[pageOffset + i];
                lines[i] = ChoiceLine(action, choice);
            }
            if (hasMore)
                lines[Ring.Places - 1] = RingLine.To(BuildChoicePage("More", action, pageOffset + take));
            return lines;
        })
        { IsEmpty = $"There is nothing here to {action.Name}." };
    }

    private static RingLine? ChoiceLine(PlayerAction action, string choice)
    {
        Asked asked = new(action.Name, choice);
        if (action.Radial?.When is { } when && !when(asked)) return null;
        string words = action.Radial?.ChoiceWords?.Invoke(choice) ?? Humanize(choice);
        if (ShouldAskAmount(action, choice, out double least, out _, out _, out double? available))
        {
            string amountTitle = $"{Humanize(action.Name)} {words.ToLowerInvariant()}";
            return RingLine.To(OfAmounts(amountTitle, action, choice), words);
        }
        Asked finalAsked = available is double exact && exact == least ? asked with { Much = exact } : asked;
        return new RingLine(words, finalAsked) { Minded = action.Minded?.Invoke(finalAsked) == true };
    }

    private static bool ShouldAskAmount(PlayerAction action, string? choice, out double least, out double most, out bool whole, out double? available)
    {
        (least, most, whole, available) = (0, 0, true, null);
        if (action.Much is not Amount amount) return false;
        available = amount.Available?.Invoke(choice);
        least = amount.Least;
        most = available is double a ? Math.Min(a, amount.Most) : amount.Most;
        whole = amount.Unit == "how many" || (Math.Floor(least) == least && (!double.IsFinite(most) || Math.Floor(most) == most));
        if (action.NeedsMuch) return true;
        return available is double count && count > least;
    }

    private static RingLine?[] BuildAmountLines(string title, PlayerAction action, Amount amount, string? choice)
    {
        double? available = amount.Available?.Invoke(choice);
        double least = amount.Least;
        double most = available is double a ? Math.Min(a, amount.Most) : amount.Most;
        bool whole = amount.Unit == "how many" || (Math.Floor(least) == least && (!double.IsFinite(most) || Math.Floor(most) == most));
        double? finiteMost = double.IsFinite(most) && most >= least ? most : null;

        // Up (0) = Least (1), Right (1) = Half, Down (2) = All, Left (3) = Number…
        // Any place that would say the same number as another (such as half of 2 = 1) stays empty (null).
        RingLine?[] lines = new RingLine?[4];

        Asked oneAsked = new(action.Name, choice, least);
        lines[0] = new RingLine(FormatNumber(least), oneAsked) { Minded = action.Minded?.Invoke(oneAsked) == true };

        if (finiteMost is double m)
        {
            double half = whole ? Math.Floor(m / 2) : Math.Round((least + m) / 2, 2);
            if (half > least && half < m)
            {
                Asked halfAsked = new(action.Name, choice, half);
                lines[1] = new RingLine($"Half ({FormatNumber(half)})", halfAsked) { Minded = action.Minded?.Invoke(halfAsked) == true };
            }
            if (m > least)
            {
                Asked allAsked = new(action.Name, choice, m);
                lines[2] = new RingLine($"All ({FormatNumber(m)})", allAsked) { Minded = action.Minded?.Invoke(allAsked) == true };
            }
        }

        double start = finiteMost is double cap
            ? Math.Clamp(whole ? Math.Floor(cap / 2) : Math.Round((least + cap) / 2, 2), least, cap)
            : least;
        lines[3] = RingLine.PickNumber("Number…", new NumberPrompt(title, action.Name, choice, amount.Unit, least, most, start, whole, action.Minded));
        return lines;
    }

    private static Ring BuildUsePage(
        string title,
        UseKey key,
        IReadOnlyDictionary<string, int>? verbPlaces,
        Func<string, string, Refusal?>? wouldRefuse,
        Search? search,
        Func<Use, bool>? include,
        int places,
        int pageOffset)
    {
        return new Ring(title, () =>
        {
            if (key.Showing is not string thing || key.Shown.Count == 0) return [null];
            List<RingLine?> mapped = MapUses(thing, key, verbPlaces, wouldRefuse, search, include, places);
            int remaining = mapped.Count - pageOffset;
            if (remaining <= 0) return [null];
            bool hasMore = remaining > Ring.Places;
            int take = hasMore ? Ring.Places - 1 : remaining;
            RingLine?[] page = new RingLine?[hasMore ? Ring.Places : Math.Max(places, take)];
            for (int i = 0; i < take; i++) page[i] = mapped[pageOffset + i];
            if (hasMore)
                page[Ring.Places - 1] = RingLine.To(BuildUsePage("More", key, verbPlaces, wouldRefuse, search, include, Math.Min(Ring.Places, remaining - take), pageOffset + take));
            return page;
        })
        { IsEmpty = "There is nothing you can do with it." };
    }

    private static int? SlotOfFirstUse(UseKey key, IReadOnlyDictionary<string, int>? verbPlaces, int places, Search? search, Func<Use, bool>? include)
    {
        if (key.Showing is not string thing || key.Shown.Count == 0) return null;
        List<RingLine?> mapped = MapUses(thing, key, verbPlaces, null, search, include, places);
        int limit = mapped.Count > Ring.Places ? Ring.Places - 1 : mapped.Count;
        for (int i = 0; i < limit; i++) if (mapped[i]?.Tag == 0) return i;
        for (int i = 0; i < limit; i++) if (mapped[i] is not null) return i;
        return null;
    }

    private static List<RingLine?> MapUses(
        string thing,
        UseKey key,
        IReadOnlyDictionary<string, int>? verbPlaces,
        Func<string, string, Refusal?>? wouldRefuse,
        Search? search,
        Func<Use, bool>? include,
        int minPlaces)
    {
        IReadOnlyList<Use> shown = key.Shown;
        List<int> kept = new(shown.Count);
        bool hasDirectTake = false;
        for (int i = 0; i < shown.Count; i++)
        {
            if (include is not null && !include(shown[i])) continue;
            kept.Add(i);
            if (shown[i].Verb.Name == "take") hasDirectTake = true;
        }
        List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)>? takeItems = !hasDirectTake && search is not null ? search.TakeOptions(thing, out _, out _, out _) : null;
        string takeSubLabel = takeItems is { Count: > 0 } && takeItems.TrueForAll(static i => i.VerbLabel != "Take") ? takeItems[0].VerbLabel : "Take";
        RingLine? takeSub = takeItems is { Count: > 0 }
            ? RingLine.To(BuildContainerTakeRing(thing, key, search!, wouldRefuse, pageOffset: 0, takeSubLabel), takeSubLabel)
            : null;

        int total = kept.Count + (takeSub is not null ? 1 : 0);
        bool overflow = total > Ring.Places;
        int firstPageLimit = overflow ? Ring.Places - 1 : Ring.Places;
        List<RingLine?> slots = new(Math.Max(minPlaces, total));
        while (slots.Count < minPlaces) slots.Add(null);

        bool[] placed = new bool[kept.Count];
        bool takePlaced = false;
        // Pass 1: verbs listed in the game's table take their fixed clock direction (never shifted by other verbs).
        if (verbPlaces is not null)
        {
            for (int k = 0; k < kept.Count; k++)
            {
                int i = kept[k];
                if (!verbPlaces.TryGetValue(shown[i].Verb.Name, out int slot) || slot < 0) continue;
                int target = overflow && slot >= firstPageLimit ? firstPageLimit : slot;
                if (target < slots.Count && slots[target] is null && (!overflow || target < firstPageLimit))
                {
                    slots[target] = UseLine(thing, key, i, shown[i], wouldRefuse);
                    placed[k] = true;
                }
            }
            if (takeSub is not null && verbPlaces.TryGetValue("take", out int takeSlot) && takeSlot >= 0)
            {
                int target = overflow && takeSlot >= firstPageLimit ? firstPageLimit : takeSlot;
                if (target < slots.Count && slots[target] is null && (!overflow || target < firstPageLimit))
                {
                    slots[target] = takeSub;
                    takePlaced = true;
                }
            }
        }
        // Pass 2: unlisted verbs (or colliding ones) fill the remaining free slots in declared order.
        int cursor = 0;
        for (int k = 0; k < kept.Count; k++)
        {
            if (placed[k]) continue;
            int i = kept[k];
            while (cursor < slots.Count && slots[cursor] is not null) cursor++;
            if (cursor == slots.Count) slots.Add(null);
            slots[cursor] = UseLine(thing, key, i, shown[i], wouldRefuse);
            cursor++;
        }
        if (takeSub is not null && !takePlaced)
        {
            while (cursor < slots.Count && slots[cursor] is not null) cursor++;
            if (cursor == slots.Count) slots.Add(null);
            slots[cursor] = takeSub;
        }
        return slots;
    }

    private static Ring BuildContainerTakeRing(string thing, UseKey key, Search search, Func<string, string, Refusal?>? wouldRefuse, int pageOffset, string heading = "Take")
    {
        return new Ring(pageOffset == 0 ? heading : "More", () =>
        {
            List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)> items = search.TakeOptions(thing, out bool canTakeAll, out bool takeAllMinded, out string takeAllVerbLabel);
            if (items.Count == 0) return [null];
            List<RingLine> all = new(items.Count + (canTakeAll ? 1 : 0));
            foreach ((string name, string label, Lot lot, bool minded, string verbLabel) in items)
            {
                if (lot.Count <= 1)
                {
                    Lot captured = lot;
                    string capturedName = name;
                    string lineLabel = verbLabel != "Take" && !string.Equals(verbLabel, heading, StringComparison.Ordinal)
                        ? $"{verbLabel} {LowerFirst(label)}"
                        : label;
                    all.Add(new RingLine(lineLabel, new Asked("take", capturedName, 1))
                    {
                        Minded = minded,
                        WhyNot = () => TakeWhyNot(thing, search, wouldRefuse, captured, 1),
                        Run = () => search.TakeFrom(thing, capturedName, captured, 1),
                    });
                }
                else
                {
                    string[] targetKeys = new string[lot.Stacks];
                    for (int i = 0; i < lot.Stacks; i++) targetKeys[i] = lot.At(i).Key;
                    string sliceLabel = verbLabel != "Take" && !string.Equals(verbLabel, heading, StringComparison.Ordinal)
                        ? $"{verbLabel} {LowerFirst(label)}"
                        : label;
                    all.Add(RingLine.To(BuildContainerAmountRing($"{verbLabel} {LowerFirst(label)}", thing, key, targetKeys, search, wouldRefuse), sliceLabel));
                }
            }
            if (canTakeAll)
            {
                string allLabel = takeAllVerbLabel != "Take" && !string.Equals(takeAllVerbLabel, heading, StringComparison.Ordinal)
                    ? $"{takeAllVerbLabel} all"
                    : "All";
                all.Add(new RingLine(allLabel, new Asked("take", Search.All))
                {
                    Minded = takeAllMinded,
                    WhyNot = () => TakeWhyNot(thing, search, wouldRefuse, null, null),
                    Run = () => search.TakeFrom(thing, Search.All, null, null),
                });
            }
            int remaining = all.Count - pageOffset;
            if (remaining <= 0) return [null];
            bool hasMore = remaining > Ring.Places;
            int take = hasMore ? Ring.Places - 1 : remaining;
            RingLine?[] page = new RingLine?[hasMore ? Ring.Places : take];
            for (int i = 0; i < take; i++) page[i] = all[pageOffset + i];
            if (hasMore) page[Ring.Places - 1] = RingLine.To(BuildContainerTakeRing(thing, key, search, wouldRefuse, pageOffset + take, heading));
            return page;
        })
        {
            IsEmpty = "There is nothing here to take.",
            WhyGone = () =>
            {
                if (search.WhyCannotTake(thing) is string shut)
                {
                    key.Refresh();
                    return shut;
                }
                List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)> current = search.TakeOptions(thing, out bool canAll, out _, out _);
                int total = current.Count + (canAll ? 1 : 0);
                if (total <= pageOffset)
                {
                    key.Refresh();
                    return pageOffset > 0 ? "There is less here now." : "There is nothing left in it.";
                }
                return null;
            },
        };
    }

    private static Ring BuildContainerAmountRing(string title, string thing, UseKey key, string[] targetKeys, Search search, Func<string, string, Refusal?>? wouldRefuse)
    {
        return new Ring(title, () =>
        {
            List<(string Name, string Label, Lot Lot, bool Minded, string VerbLabel)> items = search.TakeOptions(thing, out _, out _, out _);
            int idx = items.FindIndex(one => MatchesTarget(one.Lot, targetKeys));
            if (idx < 0) return [null, null, null, null];
            (string currentName, _, Lot lot, bool minded, _) = items[idx];
            ulong count = lot.Count;
            RingLine?[] lines = new RingLine?[4];

            lines[0] = MakeAmount("1", 1);
            ulong half = count / 2;
            if (half > 1 && half < count) lines[1] = MakeAmount($"Half ({half})", half);
            if (count > 1) lines[2] = MakeAmount($"All ({count})", count);
            double start = Math.Max(1, (double)half);
            lines[3] = RingLine.PickNumber("Number…", new NumberPrompt(
                title, "take", currentName, "how many", 1, count, start, Whole: true,
                Minded: _ => minded,
                Run: value => search.TakeFrom(thing, currentName, lot, (ulong)Math.Round(value))));
            return lines;

            RingLine MakeAmount(string words, ulong many) => new(words, new Asked("take", currentName, many))
            {
                Minded = minded,
                WhyNot = () => TakeWhyNot(thing, search, wouldRefuse, lot, many),
                Run = () => search.TakeFrom(thing, currentName, lot, many),
            };
        })
        {
            IsEmpty = "It isn't there any more.",
            WhyGone = () =>
            {
                if (search.WhyCannotTake(thing) is string shut)
                {
                    key.Refresh();
                    return shut;
                }
                return search.TakeOptions(thing, out _, out _, out _).Exists(one => MatchesTarget(one.Lot, targetKeys)) ? null : "It isn't there any more.";
            },
        };
    }

    private static bool MatchesTarget(in Lot now, string[] targetKeys)
    {
        for (int i = 0; i < now.Stacks; i++)
        {
            string key = now.At(i).Key;
            for (int j = 0; j < targetKeys.Length; j++)
                if (key == targetKeys[j]) return true;
        }
        return false;
    }

    private static string LowerFirst(string text) => text.Length > 0 && char.IsUpper(text[0]) ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    private static Refusal? TakeWhyNot(string thing, Search search, Func<string, string, Refusal?>? wouldRefuse, Lot? lot, ulong? many) =>
        wouldRefuse?.Invoke(thing, "search") is { Kind: RefusalKind.QuestionWaiting } held ? held : search.WouldRefuseTake(thing, lot, many);

    private static RingLine UseLine(string thing, UseKey key, int index, Use use, Func<string, string, Refusal?>? wouldRefuse)
    {
        return new RingLine(use.Words, new Asked(use.Verb.Name, thing) { Id = thing })
        {
            Minded = use.Minded,
            Tag = index,
            WhyNot = () => use.WhyNot is string why ? new Refusal(RefusalKind.AgainstTheRules, why) : wouldRefuse?.Invoke(thing, use.Verb.Name),
            Run = () => key.Choose(index),
        };
    }

    private static Func<RingLine?>?[] Assign(IReadOnlyList<RadialSlot> declared, int minPlaces)
    {
        Dictionary<int, Func<RingLine?>> placed = [];
        List<Func<RingLine?>> unplaced = [];
        foreach (RadialSlot slot in declared)
        {
            if (slot.Place is >= 0 and int fixedPlace && !placed.ContainsKey(fixedPlace))
                placed[fixedPlace] = slot.Build;
            else
                unplaced.Add(slot.Build);
        }
        int cursor = 0;
        foreach (Func<RingLine?> build in unplaced)
        {
            while (placed.ContainsKey(cursor)) cursor++;
            placed[cursor] = build;
            cursor++;
        }
        int maxSlot = placed.Count == 0 ? -1 : placed.Keys.Max();
        int count = Math.Max(Math.Max(1, minPlaces), maxSlot + 1);
        Func<RingLine?>?[] result = new Func<RingLine?>?[count];
        foreach ((int index, Func<RingLine?> build) in placed) result[index] = build;
        return result;
    }

    private static Ring PageOf(string title, Func<RingLine?>?[] slots, int offset, string moreTitle, string isEmpty)
    {
        int remaining = slots.Length - offset;
        if (remaining <= Ring.Places)
        {
            Func<RingLine?>?[] slice = slots[offset..];
            return new Ring(title, () => [.. slice.Select(build => build?.Invoke())]) { IsEmpty = isEmpty };
        }
        int take = Ring.Places - 1;
        Func<RingLine?>?[] head = slots[offset..(offset + take)];
        Ring more = PageOf(moreTitle, slots, offset + take, moreTitle, isEmpty);
        RingLine moreLine = RingLine.To(more);
        return new Ring(title, () =>
        {
            RingLine?[] lines = new RingLine?[Ring.Places];
            for (int i = 0; i < take; i++) lines[i] = head[i]?.Invoke();
            lines[Ring.Places - 1] = moreLine;
            return lines;
        })
        { IsEmpty = isEmpty };
    }

    internal static string FormatNumber(double value) => value.ToString("0.############", CultureInfo.InvariantCulture);
}
