using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Answering;
using RustyWorlds.Conversing;
using RustyWorlds.Days;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Settling;
using RustyWorlds.Telling;
using RustyWorlds.Time;
using RustyWorlds.Towns;

namespace Crossroads.Towns;

/// <summary>What a save has of the people and of the town they live in. What a town looks like is made up again.</summary>
/// <param name="Clock">The hour.</param>
/// <param name="Happened">How many things have happened, and the last of them.</param>
/// <param name="Happenings">The last of them.</param>
/// <param name="Life">Their life in the town, or null while they live in none.</param>
/// <param name="Wild">What has become of the animals of the land while they live in none. Otherwise that is among <see cref="TownLifeSave.People"/>.</param>
internal sealed record TownSave(ClockState Clock, long Happened, IReadOnlyList<Happening> Happenings, TownLifeSave? Life, LedgerState<object, object>? Wild = null);

/// <summary>The life of a town in the middle of it.</summary>
/// <param name="In">The town they live in.</param>
/// <param name="People">What has become of them.</param>
/// <param name="Towns">What has been burnt, shut or opened in each town, and who has which place.</param>
/// <param name="IsNear">Whether the player was near enough to see them. Whoever walks away sees them for longer than whoever comes, so where the player stands doesn't say it.</param>
/// <param name="Stand">Where each of them stands and until when they talk to the player, or nobody while the player is away.</param>
/// <param name="Heard">Who has just answered the player, and what.</param>
/// <param name="Answers">What they know of what has happened, and what they do about it.</param>
/// <param name="Folk">Who has come from the farms, and what is said there. Null in a save from before anybody did.</param>
/// <param name="Yards">What there is to carry, and where it lies. Null in a save from before anybody carried anything; then it lies where it would at that hour.</param>
/// <param name="Loaf">What one of them brings another at noon, or null in a save from before anybody did.</param>
internal sealed record TownLifeSave(string In, LedgerState<object, object> People, IReadOnlyList<TownState> Towns, bool IsNear, IReadOnlyList<StandsThere> Stand, HasSaid? Heard, AnswersSave Answers, FolkSave? Folk, IReadOnlyList<YardSave>? Yards = null, BringingSave? Loaf = null);

/// <summary>Where somebody stands, and until when by the seconds played they talk to the player.</summary>
/// <param name="Who">Their name.</param>
/// <param name="At">Their feet, and which way they face.</param>
/// <param name="TalksUntil">Until when, or 0.</param>
/// <param name="Sits">How far they have got with sitting down or getting up, or null for one who does neither. In a save from before anybody took time for it nobody has it, and then whoever has a seat sits.</param>
/// <param name="Hauls">What they carry, or null.</param>
internal sealed record StandsThere(string Who, Spot At, double TalksUntil, SitsThere? Sits = null, HaulsThere? Hauls = null);

/// <param name="On">The seat they are on, or about to be, or getting up from.</param>
/// <param name="Stage">What they are at with it.</param>
/// <param name="Into">How far along they are in that.</param>
/// <param name="Stood">For how long they have stood before it, turned as one sits there, in seconds.</param>
internal sealed record SitsThere(Rest On, Settles Stage, float Into, float Stood);

/// <summary>What somebody carries, or is about to.</summary>
/// <param name="Place">The place it belongs to.</param>
/// <param name="Stage">What they are at with it.</param>
/// <param name="Into">How far along they are in that.</param>
/// <param name="Which">Which one of those at their place it is.</param>
/// <param name="GoesThere">Whether it goes to the far side, or comes back.</param>
/// <param name="PutsBy">Whether they put it down where they stand, because they are wanted.</param>
internal sealed record HaulsThere(string Place, Hauls Stage, float Into, int Which, bool GoesThere, bool PutsBy);

/// <summary>What there is to carry at a place.</summary>
/// <param name="Place">The name of the place.</param>
/// <param name="There">How many are on the far side.</param>
/// <param name="By">One that lies somewhere else, because whoever had it was called away or fell, or null.</param>
internal sealed record YardSave(string Place, int There, LiesBy? By);

internal sealed record LiesBy(int Which, Spot At);

/// <summary>What somebody has said to the player.</summary>
internal sealed record HasSaid(string Who, string Words);

/// <param name="Shots">The shots that anybody still does something about.</param>
/// <param name="Errands">Who is on the way to what.</param>
/// <param name="SetOut">What they have set out to do.</param>
/// <param name="Knows">What they know, and what the notice says.</param>
/// <param name="Notices">What they have half taken in.</param>
/// <param name="Responses">What they have decided, and who still has to.</param>
/// <param name="Talk">Who is with whom, and when they next say something.</param>
/// <param name="CameTo">The place that each has come to last.</param>
/// <param name="Hangs">Whether the notice hangs.</param>
/// <param name="Said">What the player has asked them, and what they said. Null in a save from before one could ask.</param>
/// <param name="Feels">What they feel about whom, and why. Null in a save from before they felt anything.</param>
internal sealed record AnswersSave(IReadOnlyList<Shot> Shots, IReadOnlyList<ErrandSave> Errands, IReadOnlyList<SetOutEntry> SetOut, KnowledgeState Knows, IReadOnlyList<Noticer> Notices, ResponsesState Responses,
    TalkState Talk, IReadOnlyList<CameTo> CameTo, bool Hangs, IReadOnlyList<Relation>? Feels, IReadOnlyList<Said>? Said);

/// <summary>Somebody on the way, or there already. While the player is near, it has them where their legs have brought them.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Matter">What it is about.</param>
/// <param name="Does">What they have set out to do.</param>
/// <param name="To">Where to.</param>
/// <param name="From">From where.</param>
/// <param name="At">When they are there by the rule.</param>
/// <param name="IsDone">Whether they have arrived.</param>
internal sealed record ErrandSave(ActorId Who, string Matter, string Does, Vector3 To, Vector3 From, double? At, bool IsDone);

/// <summary>The place in town that somebody has come to last.</summary>
internal sealed record CameTo(ActorId Who, Seat? Seat);
