using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Saving;
using RustyWorlds.Pressing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>
/// The village to walk about in. The mouse strikes, hard when its button is held a moment, and shoots, E uses whoever or whatever the player points at (searches a
/// body, helps someone up, makes peace, asks along, parts, gives themselves up to the guard, hires a room at the inn's door for a coin, sets out for the town and
/// back by the signpost in the gateway), I shows what they carry, with bandages to put on and venison to eat raw, and F rests: until morning at night, six hours by day, and the rest of it once
/// something has broken it off. With a raid, raiders are at the gate from the start.
/// </summary>
internal sealed class VillageScene : IScene
{
    private const float LabelHeight = .06f;
    private const ulong FirstBody = 100_000;
    private static readonly Color Dead = new(.22f, .20f, .20f, 1), Striking = new(.95f, .85f, .55f, 1), Skin = new(.80f, .62f, .48f, 1), Arrow = new(.85f, .80f, .65f, 1), Health = new(.35f, .72f, .30f, 1), Low = new(.80f, .25f, .18f, 1);

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly VillageCombat combat;
    private readonly Action<Func<Making, IScene>, string>? switchScene;
    private readonly int raidersCount;
    private readonly Manners manners = new();
    private readonly RosterThings everyone;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private (string To, string Says) answer;

    // The attack asked for in this step, and whom it was meant for when they were named.
    private (string Deed, Attack With)? asks;
    private (ActorId Who, string Name)? meant;

    internal VillageScene(Making making, IRuleset ruleset, int raiders = 0, VillageSave? saved = null, bool robbers = false)
    {
        switchScene = making.Switch;
        raidersCount = raiders;
        (IEngineContext engine, PlayTime play) = (making.Engine, making.Play);
        world = making.World(VillageMap.Boxes);
        bodies = new Bodies(engine, world, MoveTable.Read());
        Village = new Village(engine, Session, ruleset, play, saved, robbers: robbers);
        combat = new VillageCombat(engine, world, bodies, Village);
        if (robbers) fire = making.Own(new Flames(engine));
        Hotbar = saved?.Hotbar ?? new([new("strike-hard"), new("shoot"), new("rest", Much: 6), new("apply", "bandage")]);
        OwnCommands = saved?.OwnCommands;
        everyone = VillageWords.Everyone(Village);
        if (saved is null && raiders > 0) Village.Raid(raiders);
        play.Takes("your attack", () => Village.Pressed || Village.Attacking);
        play.Takes("your arrow", () => Village.ArrowFlies, canAct: true);
        play.Takes(Village.OnTheRoad, () => Village.Hours.OnTheWay);
        play.Takes(Village.Imprisoned, () => Village.Hours.LockedUp);
        Spot start = Village.Roster.Where(Village.Player)!.Value;
        (PlayerFeet, PlayerYawDegrees) = (start.Feet, start.Yaw * 180 / MathF.PI);
    }

    internal Village Village { get; }
    internal VillageCombat Combat => combat;
    internal BoxWorld World => world;
    internal Bodies Bodies => bodies;

    // The robber's fire, in a village that has one.
    private readonly Flames? fire;
    private readonly List<Vector3> burns = [];

    public IReadOnlyList<DeveloperPage> Pages => pages ??= Village.HasRobbers
        ? [VillageRulesPage(), RobberOnTheMoor.Page(Village)]
        : [VillageRulesPage()];
    private DeveloperPage[]? pages;
    private Func<ActorId, bool>? enemy;

    private DeveloperPage VillageRulesPage() => new("village-rules", "Village rules & quests", page =>
    {
        bool isMortal = Village.Rules is MortalRules;
        page.Switch("Mortal rules (anyone can die, blows can miss)", isMortal, "words.do \"mortal on\"", "words.do \"mortal off\"", "Switches between homely rules and mortal rules (seed 7).");
        page.Switch("Robber on the moor quest", Village.HasRobbers, "words.do \"robber on\"", "words.do \"robber off\"", "Enables or disables the moor robber camp, guard bounty, and captive trader.");
    });

    public SceneVitals Vitals
    {
        get
        {
            ActorId player = Village.Player;
            Fate fate = Village.Ledger.FateOf(player);
            double health = fate == Fate.Dead ? 0d : Math.Clamp(Village.HealthOf(player) * 100d, 0d, 100d);
            double combatStamina = Math.Clamp(Village.AmountOf(player, Needs.Stamina), 0d, 1d);
            double food = Math.Clamp(Village.AmountOf(player, Needs.Food) * 100d, 0d, 100d);
            double chill = Math.Clamp(Village.AmountOf(player, Needs.Chill), 0d, 1d);
            double warmth = Math.Clamp((1d - chill) * 100d, 0d, 100d);

            List<SceneVital> extra =
            [
                new("sustenance", "Sustenance", Math.Round(food, 1), 100d, "sustenance", $"{Math.Round(food)} / 100",
                    Low: Village.Is(player, Needs.Starving) || food <= 25d,
                    Tooltip: "Eat bread, apples, or cooked meat from your pack or hotbar."),
                new("warmth", "Warmth", Math.Round(warmth, 1), 100d, "warmth", $"{Math.Round(warmth)} / 100",
                    Low: Village.Is(player, Needs.Cold) || warmth <= 30d,
                    Tooltip: "Rain and wet clothes chill you until sheltered or warmed."),
            ];

            List<SceneVitalEffect> effects = [];
            if (Village.Is(player, Needs.Winded)) effects.Add(new("winded", "Winded", "ailment", Tooltip: "Out of breath — wait a moment before striking."));
            if (Village.Is(player, Needs.Cold)) effects.Add(new("cold", "Cold", "need", Tooltip: "Chilled by wet clothes or cold weather."));
            if (Village.Is(player, Needs.Soaked)) effects.Add(new("soaked", "Soaked", "need", Tooltip: "Drenched clothes drain warmth faster."));
            if (Village.PoisonedFor(player) is not null) effects.Add(new("poisoned", "Poisoned", "ailment", Tooltip: "Venom slows recovery and harms health."));
            if (Village.Is(player, Needs.Starving)) effects.Add(new("starving", "Starving", "ailment", Tooltip: "Eat food soon to regain strength."));
            if (Village.Is(player, Needs.Weary)) effects.Add(new("weary", "Weary", "need", Tooltip: "Rest to recover from long travel."));
            if (Village.Has(player, Ailments.Pallor)) effects.Add(new("pallor", "Pale", "ailment", Tooltip: "Blood loss or illness."));

            return new SceneVitals(
                Health: Math.Round(health, 1),
                MaxHealth: 100d,
                StaminaShare: combatStamina,
                StaminaExhausted: Village.Is(player, Needs.Winded),
                ExtraGauges: extra,
                Effects: effects);
        }
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground => Village.Walkable;
    public WalkGrid Grid => Village.WalkedOn;
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => Village.Overlays(engine);
    public Inspector? Inspector => Village.Inspector;
    public StrikeLog? Blows => Village.Strikes.Log;
    public Minds? Minds => Village.Minds;
    public (Quests, Clock)? Wanted => (Village.Hours.Quests, Village.Hours.Clock);
    public string PlaceAt(Vector3 feet) => VillageMap.PlaceAt(feet);
    public HourCame PassTo(double hour) => Village.Hours.PassTo(hour);
    public BodySize? BodyOf(ActorId who) => Village.BodyOf(Village.Ledger.OriginOf(who));
    public string PlayersPlace => Village.Roster.StandingOf(Village.Player).Place;
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string? Held => Village.WhyNot;
    public (Uses, ActorId)? Usable => (Village.Uses, Village.Player);
    public Contents? Contents => Village.Contents;
    public void Opens(Search search) => Village.Opened = search;

    public string? CameOf(string action) => action == answer.To
        ? answer.Says
        : action is "strike" or "strike-hard" or "shoot" && meant is { } one && Village.Met is ActorId met && met != one.Who ? $"You meant {one.Name}, but someone else was in the way." : null;

    public string Notice(Func<InputAction, string, string> key)
    {
        string player = Village.Ledger.FateOf(Village.Player) switch { Fate.Alive => $"{Village.HealthOf(Village.Player):0%}", Fate.Down => "down", _ => "dead" };
        Hours hours = Village.Hours;
        string state = string.Concat(Village.PoisonedFor(Village.Player) is null ? "" : ", poisoned", Village.Is(Village.Player, Needs.Cold) ? ", cold" : "", Village.Is(Village.Player, Needs.Soaked) ? ", wet" : "", Village.Is(Village.Player, Needs.Starving) ? ", starving" : "", Village.Has(Village.Player, Ailments.Pallor) ? ", pale" : "", Village.Is(Village.Player, Needs.Weary) ? ", tired" : "",
            Village.Is(Village.Player, Needs.Winded) ? ", out of breath" : Village.AmountOf(Village.Player, Needs.Stamina) is < 1 and double stamina ? $", {stamina:0%} stamina" : "");
        if (hours.LockedUp) state += $". Locked up for {hours.Clock.Passage!.Left / VillageMap.Day:0} more days";
        if (hours.OnTheWay) state += $". {hours.Dealings.Road!.Value.At(hours.Now):0.#} of {2 * Dealings.ToTown} km";
        return $"{VillageFacts.TimeOf(hours.Now)}{(Sky.Raining(hours.Now) ? ", rain" : "")}, {Village.Rules.Name} rules. You: {player}{state}.{(RobberOnTheMoor.Says(Village) is string robber ? $" {robber}" : "")}";
    }

    public string Help(Func<InputAction, string, string> key)
    {
        if (Village.Ledger.FateOf(Village.Player) == Fate.Dead) return key(Scenes.Keys.Restart, " starts again.");
        Hours hours = Village.Hours;
        string rest = hours.Clock.Passage is { } waits ? $"go on with your {waits.Doing}{(waits.Left is double left ? $", {left / Hours.Hour:0.#} hours left" : "")}" : VillageMap.Night(hours.Now) ? "sleep until morning" : "rest six hours";
        return $"{key(Scenes.Keys.Strike, " strikes, and hard when you hold it and let go. ")}{key(Scenes.Keys.Shoot, " shoots. ")}{(hours.LockedUp ? "" : key(Scenes.Keys.Rest, $": {rest}."))}".Trim();
    }

    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;

    public void Look(Vector3 forward)
    {
        looking = forward;
        Village.Controls.Hold(Vector3.Zero, forward);
    }

    public void Reshape(BodySize player) => Village.Reshape(player);

    public void Step(float seconds, Vector3 playerFeet)
    {
        // A key names nobody, so it is meant for whoever the view points at. Whoever is named, the view has turned to them.
        if (asks is { } one) Village.Controls.Press(one.Deed, meant?.Who ?? Village.Strikes.Ahead(Village.Driven, one.With, looking));
        asks = null;
        Village.Step(seconds, playerFeet, Facing.Yaw(looking));
        Village.Pressed = false;
        combat.Step();
    }

    private Hotbar? hotbar, own;
    public HotbarState Hotbar { get => hotbar?.Save() ?? field; }
    public HotbarState? OwnCommands { get => own?.Save() ?? field; }
    public void Opens(Hotbar hotbar, Hotbar ownCommands) => (this.hotbar, own) = (hotbar, ownCommands);
    public IReadOnlyList<RingLine> OnTheRing => [new("Rest six hours", new("rest", Much: 6)), new("Bandage yourself", new("apply", "bandage"))];

    /// <summary>
    /// A bandage that is asked for at any moment of a blow goes on once that is over. After another bandage it is kept no longer
    /// than anything else, or whoever taps twice in a hurry would use up two.
    /// </summary>
    public double KeepsFor(Asked asked) => asked.Do == Dressing.Applies.Name && (Village.Pressed || Village.Attacking) ? Presses.UntilReady : Stage.Early;

    private static readonly PlayerKey Attacks = PlayerKey.LetGo(new Asked("strike"), new Asked("strike-hard"), after: .35);

    public string Place => Scenes.Keys.Village;
    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Strike, Attacks), Key.Of(Scenes.Keys.Shoot, new Asked("shoot")), Key.Of(Scenes.Keys.Rest, new Asked("rest"))];

    public void Offer(Actions actions)
    {
        Hours hours = Village.Hours;
        actions.Add(Attack("strike", "Strikes with your sword, at someone or straight ahead. It meets whoever you name, if they are still within reach when it falls.", Village.Sword));
        actions.Add(Attack("strike-hard", "Swings your sword back for a harder blow, which takes longer.", Village.HardSword));
        actions.Add(Attack("shoot", "Shoots an arrow, at someone or straight ahead. It meets whoever is first in its way.", Village.Bow));
        actions.Add(new("rest", "Rests so many hours. Without hours it goes back to a rest that was broken off, or else lasts six hours by day and until morning at night. When you are down, it lasts until you can get up.",
            asked => _ = asked.Much is double many ? hours.Rest(many) : hours.Rest())
        {
            Much = new("hours", 1, 24),
            Refuses = asked => StillAtIt ?? (asked.Much is not null && Village.Ledger.FateOf(Village.Player) == Fate.Down ? new(RefusalKind.AgainstTheRules, "You are down, and lie there until you can get up. Nobody can say beforehand how many hours that is.") { Meant = ["rest"] }
                : Rules(hours.WhyNoRest(asked.Much is null && Village.Ledger.FateOf(Village.Player) == Fate.Down ? Hours.Lies : Hours.Sleep))),
        });

        actions.Add(new("mortal", "Switches between homely rules and mortal rules (anyone can die, blows can miss, wounds don't heal by themselves).", asked =>
        {
            bool currently = Village.Rules is MortalRules;
            bool next = asked.To switch { "on" or "mortal" => true, "off" or "homely" => false, _ => !currently };
            if (next == currently)
            {
                answer = ("mortal", next ? "The village is already under mortal rules." : "The village is already under homely rules.");
                return;
            }
            if (switchScene is not null)
            {
                bool hasRobbers = Village.HasRobbers;
                int raiders = raidersCount;
                switchScene(m => new VillageScene(m, next ? new MortalRules(seed: 7) : new HomelyRules(), raiders: raiders, robbers: hasRobbers),
                    next ? "The village under mortal rules" : "The village under homely rules");
            }
            else
            {
                answer = ("mortal", "Village rules can't be switched here.");
            }
        }) { Plain = true, WhileHeld = true, On = ActsOn.AChoice, Choices = static () => ["on", "off"] });

        actions.Add(new("robber", "Turns the robber on the moor quest on or off.", asked =>
        {
            bool currently = Village.HasRobbers;
            bool next = asked.To switch { "on" => true, "off" => false, _ => !currently };
            if (next == currently)
            {
                answer = ("robber", next ? "The robber on the moor is already active." : "The robber on the moor is already off.");
                return;
            }
            if (switchScene is not null)
            {
                bool isMortal = Village.Rules is MortalRules;
                int raiders = raidersCount;
                switchScene(m => new VillageScene(m, isMortal ? new MortalRules(seed: 7) : new HomelyRules(), raiders: raiders, robbers: next),
                    next ? "The village with a robber on the moor" : "The village without the moor robber");
            }
            else
            {
                answer = ("robber", "The moor robber can't be switched here.");
            }
        }) { Plain = true, WhileHeld = true, On = ActsOn.AChoice, Choices = static () => ["on", "off"] });

        if (Village.HasRobbers)
            actions.Add(new("befalls", "Has one of the things happen that can come of the robber.", asked => RobberOnTheMoor.Befalls(Village, asked.To!))
            {
                On = ActsOn.AChoice, NeedsOne = true, Choices = () => RobberOnTheMoor.Befallings.Select(static one => one.Name),
                Refuses = asked => asked.To is string what && RobberOnTheMoor.WhyNot(Village, what) is string why ? new(RefusalKind.AgainstTheRules, why) : null,
            });

        PlayerAction Attack(string deed, string says, Attack with) => new(deed, says, asked =>
        {
            asks = (deed, with);
            meant = asked.Id is string id && Village.Called(id) is ActorId who ? (who, asked.To!) : null;
            Village.Pressed = true;
        })
        {
            On = ActsOn.WhatIsSeen,
            Fits = thing => Village.Called(thing.Id) is ActorId who && Village.Ledger.FateOf(who) != Fate.Dead,
            Unfit = thing => thing.Kind == ThingKind.Someone ? $"{thing.Name} is dead already." : null,
            Reach = with.Reach,
            Takes = "your attack",
            Refuses = _ => Cant ?? StillAtIt ?? (Village.Pressed || Village.Attacking ? new(RefusalKind.NotReady, "You are still at your last attack.") : Village.Is(Village.Player, Needs.Winded) ? new(RefusalKind.AgainstTheRules, "You are out of breath.") : null),
        };
    }

    private Refusal? Cant => Rules(Held);

    /// <summary>What they have just used still keeps them, such as a bandage.</summary>
    private Refusal? StillAtIt => Village.Uses.Busy(Village.Player) ? new(RefusalKind.NotReady, "You are still at something else.") : null;
    private static Refusal? Rules(string? why) => why is null ? null : new(RefusalKind.AgainstTheRules, why);

    public void About(List<Thing> things)
    {
        things.AddRange(VillageWords.Places);
        everyone.About(things);
    }

    public void Describe(string id, List<Fact> facts) => VillageWords.Describe(Village, id, facts);
    public void Here(List<Fact> facts) => VillageWords.Here(Village, facts);
    public bool Keeps(string underWay) => underWay is "your attack" or "your arrow";
    public void Foes(Gaze from, float beside, List<InteractionCandidate> into) => Village.Strikes.InReach(Village.Driven, Village.Bow, from.Eyes, from.Forward, beside, enemy ??= Village.IsEnemy, into);
    public void HappenedSince(long number, List<Happening> happenings) => Village.HappenedSince(number, happenings);
    public string Say(Happening known) => VillageWords.Say(known);

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? Village.Roster.StandingOf(Village.Player).Feet;
        double now = Village.Hours.Clock.Played;
        manners.Begin();
        foreach (ActorId who in Village.Roster.Here)
            if (who != Village.Player && Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? its) && !its.Has<OutOfSight>() && Village.Roster.StandingOf(who) is { Fate: Fate.Alive } there)
            {
                its.TryGet(out IMind? itsMind);
                Doing itsDoing = its.Get<Doing>();
                bool busyFighting = IsFighting(its.Get<Trade>().Kind, itsMind, itsDoing);
                manners.Sees(who.Value, there.Feet, there.Yaw, !busyFighting && itsDoing.Now == Stance.Standing ? its.Get<Side>().Name : null, now);
            }
        foreach (ActorId who in Village.Roster.Here)
        {
            if (who == Village.Player || !Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) || actor.Has<OutOfSight>()) continue;
            Standing standing = Village.Roster.StandingOf(who);
            ulong bodyId = FirstBody + who.Value;
            string name = Village.NameOf(who);
            if (standing.Fate != Fate.Alive)
            {
                if (combat.TryShowFallen(who, bodyId, name, in standing, now))
                {
                    if (standing.Fate == Fate.Down)
                    {
                        Vector3 markerAt = combat.FallenPositionOf(who, standing.Feet);
                        world.Draw(id++, new Box(markerAt + Vector3.UnitY * .6f, new(.2f, LabelHeight, LabelHeight), VillageScene.Low), Facing.Yaw(looking));
                    }
                    continue;
                }
                if (standing.Fate == Fate.Down) combat.OnDowned(who, bodyId, in standing);
            }
            else
            {
                combat.EnsureStanding(who, bodyId);
            }
            string kind = actor.Get<Trade>().Kind;
            Color color = ColorOf(actor.Get<Side>().Name, kind);
            (float wide, float tall) = (standing.Body.Radius * 1.5f, standing.Body.Height);
            bool lies = standing.Fate != Fate.Alive;
            Doing doing = actor.Get<Doing>();
            Attack? attack = doing.Now == Stance.Striking ? doing.Attack : null;
            bool strikes = attack is not null && doing.Into >= attack.WindUp;
            actor.TryGet(out IMind? mind);
            bool isFighting = !lies && IsFighting(kind, mind, doing);
            Weapon? weapon = WeaponOf(attack?.Name, kind, mind, Village.HasHammer(actor), isFighting);
            Blowing? blow = VillageCombat.SelectBlow(doing, weapon);
            float? combatLook = isFighting && blow is null ? TargetYawOf(mind, standing.Feet, standing.Yaw) : null;
            // Everyone keeps a number of their own, by which their body goes on moving from one picture to the next.
            (Move does, float? looks) = lies
                ? (Move.Lie, null)
                : blow is { } at
                    ? (at.Move, null)
                    : isFighting
                        ? (Move.Ready, combatLook)
                        : manners.Of(who.Value, WithPlayer.Nothing, now);
            if (bodies.Show(bodyId, name, does, standing.Feet, lies ? standing.Yaw + MathF.PI : standing.Yaw, now, looks, into: lies ? null : blow?.Along))
            {
                if (!lies && mind is Townsperson { Flees: true }) bodies.Flees(bodyId);
                if (!lies) combat.ShowAlive(who, bodyId, name, weapon, in blow, isFighting);
                // A light says that whoever lies there can be helped up.
                if (standing.Fate == Fate.Down) world.Draw(id++, new Box(standing.Feet + Vector3.UnitY * .6f, new(.2f, LabelHeight, LabelHeight), VillageScene.Low), Facing.Yaw(looking));
            }
            else if (lies)
            {
                // Down or dead they lie along the way they faced, and the dead have lost their colour.
                world.Draw(id++, new Box(standing.Feet + Vector3.UnitY * .15f, new(wide, .3f, tall), standing.Fate == Fate.Dead ? Dead : color), standing.Yaw);
            }
            else
            {
                world.Draw(id++, new Box(standing.Middle, new(wide, tall, wide), strikes ? Striking : color), standing.Yaw);
                // A face, so that it can be seen which way they look.
                world.Draw(id++, new Box(standing.Feet + Facing.Forward(standing.Yaw) * wide * .5f + Vector3.UnitY * (tall - .2f), new(wide * .6f, .22f, .12f), Skin), standing.Yaw);
            }
            if (lies) continue;
            float health = (float)Village.HealthOf(who);
            if (health < 1) world.Draw(id++, new Box(standing.Feet + Vector3.UnitY * (tall + .2f), new(.7f * health, LabelHeight, LabelHeight), health < .35f ? Low : Health), Facing.Yaw(looking));
        }
        combat.DrawDroppedWeapons();
        combat.PruneRemoved();
        world.Draw(id++, VillageMap.Signpost);
        if (fire is not null) id = DrawCamp(id);
        foreach (Shot shot in Village.Strikes.Shots) world.Draw(id++, new Box(shot.At, new(.05f, .05f, .7f), Arrow), Facing.Yaw(shot.Way));
        world.Publish();
    }

    /// <summary>His fire burns for as long as he is there. What he has got together lies beside it.</summary>
    private ulong DrawCamp(ulong id)
    {
        burns.Clear();
        Vector3 at = RobberOnTheMoor.Camp + new Vector3(-1.4f, 0, -.6f);
        for (int i = 0; i < 3; i++) world.Draw(id++, new Box(at + Vector3.UnitY * .08f, new(.12f, .12f, .9f), Wood), i * MathF.PI / 3);
        if (Village.Hours.Robbery is { IsOpen: true } quest && Village.IsUp(quest[RobberOnTheMoor.Robber]!))
        {
            world.Draw(id++, new Box(at + Vector3.UnitY * .3f, new(.3f, .35f, .3f), Fire), .5f);
            burns.Add(at + Vector3.UnitY * .7f);
        }
        world.Draw(id++, new Box(RobberOnTheMoor.Bale + Vector3.UnitY * .2f, new(.9f, .4f, .6f), Sack), .3f);
        fire!.Show(burns, Village.Roster.StandingOf(Village.Player).Feet);
        return id;
    }

    private static readonly Color Wood = new(.25f, .17f, .10f, 1), Fire = new(.98f, .55f, .15f, 1), Sack = new(.55f, .47f, .33f, 1);

    public long Happened => Village.Happened;
    public JsonObject Observe() => VillageFacts.Of(Village);
    public string Everything() => $"{Village.Hours.Clock.Played:R} {string.Join('\n', Village.Now())} {JsonSerializer.Serialize(Village.Save(), AsJson.Whole)}";

    /// <summary>The village from what a save of it has, by way of its text, as after leaving the game and coming back.</summary>
    public Func<Making, IScene> Kept()
    {
        string text = Written();
        IRuleset ruleset = Village.Rules;
        bool robbers = Village.HasRobbers;
        return making => new VillageScene(making, ruleset, saved: JsonSerializer.Deserialize<VillageSave>(text, AsJson.Whole), robbers: robbers);
    }

    public string Written() => JsonSerializer.Serialize(Village.Save() with { Hotbar = Hotbar, OwnCommands = OwnCommands, Mortal = Village.Rules is MortalRules, Robbers = Village.HasRobbers }, AsJson.Whole);

    /// <summary>The rules begin anew with it, and so do their dice.</summary>
    internal static Func<Making, IScene> From(string text, Func<IRuleset>? rules = null, bool? robbers = null)
    {
        VillageSave saved = JsonSerializer.Deserialize<VillageSave>(text, AsJson.Whole)!;
        bool useMortal = saved.Mortal;
        bool useRobbers = robbers ?? saved.Robbers;
        Func<IRuleset> makeRules = rules ?? (() => useMortal ? new MortalRules(seed: 7) : new HomelyRules());
        return making => new VillageScene(making, makeRules(), saved: saved, robbers: useRobbers);
    }

    public void SavesItself(Autosave autosave, Action<string> before)
    {
        autosave.NotWhile("a fight", () => Village.EnemyWithin(Hours.TooNear));
        autosave.NotWhile("a blow", () => Village.BlowFalls);
    }

    public void Dispose()
    {
        combat.Dispose();
        fire?.Dispose();
        world.Dispose();
    }

    /// <summary>Whether an actor is actively engaged in combat and should hold combat readiness rather than casual village idle.</summary>
    private bool IsFighting(string kind, IMind? mind, Doing doing) =>
        doing.Now == Stance.Striking
        || mind is Townsperson { Fights: true } or Follower { Fights: true } or Hunter { Fights: true }
        || (Village.Raiders.Count > 0 && kind is "raider" or "outlaw" or "guard");

    private float? TargetYawOf(IMind? mind, Vector3 feet, float fallbackYaw)
    {
        ActorId? target = mind switch
        {
            Townsperson t => t.Target,
            Follower f => f.Target,
            Hunter h => h.Target,
            _ => null,
        };
        if (target is not ActorId foe || Village.Roster.PresenceOf(foe) == Presence.Away) return null;
        Vector3 delta = (Village.Roster.StandingOf(foe).Feet - feet) with { Y = 0f };
        return delta.LengthSquared() > 1e-4f ? Facing.Yaw(delta, fallbackYaw) : null;
    }

    /// <summary>What somebody has in their hand. Those who live by it always do, and the others while they fight.</summary>
    private static Weapon? WeaponOf(string? strikes, string kind, IMind? mind, bool hasHammer, bool isFighting) => (strikes, kind) switch
    {
        ("sword" or "heavy sword", _) or (null, "raider") => Weapon.Sword,
        ("cudgel", _) or (null, "robber") => Weapon.Cudgel,
        ("knife", _) or (null, "outlaw") => Weapon.Knife,
        (null, "guard") => isFighting ? Weapon.Sword : null,
        ("hammer", _) => Weapon.Hammer,
        (null, _) when hasHammer && isFighting => Weapon.Hammer,
        ("fists", _) => Weapon.Fists,
        (null, _) when isFighting && mind is Townsperson { Fights: true } or Follower { Fights: true } => Weapon.Fists,
        _ => null,
    };

    private static Color ColorOf(string side, string kind) => (side, kind) switch
    {
        ("party", _) => new(.25f, .55f, .60f, 1),
        (_, "guard") => new(.25f, .32f, .62f, 1),
        (_, "keeper") => new(.60f, .28f, .50f, 1),
        (_, "cousin") => new(.72f, .50f, .62f, 1),
        (_, "raider" or "outlaw") => new(.62f, .16f, .12f, 1),
        (_, "robber") => new(.38f, .08f, .10f, 1),
        (_, "trader") => new(.80f, .66f, .25f, 1),
        (_, "wolf") => new(.38f, .38f, .42f, 1),
        (_, "deer") => new(.58f, .40f, .22f, 1),
        _ => new(.50f, .52f, .34f, 1),
    };
}
