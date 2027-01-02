using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Hands = RustyWorlds.Actors.Hands;

namespace Crossroads.Ring;

/// <summary>What a save has of the ring.</summary>
internal sealed record RingSceneSave(RingSave Fight, double Played, Vector3 Looking, bool LookingAtBlow, long Happened, IReadOnlyList<Happening> Happenings);

/// <summary>
/// A room with up to three enemies in it, to find by trying how a blow should count in first person, and how much may come at once (docs/fighting.md, "The ring"). The panel beside
/// it changes every number while one plays. Nothing here is what Worlds will have: it is there to find the values, and to show whether the
/// curve is right.
/// </summary>
internal sealed class RingScene : IScene
{
    private const float HalfSize = 10, WallHeight = 3, Thickness = .5f;
    internal const string Looks = "the look at what counted", Foe = "fighter";

    internal static string NameOf(int foe) => foe <= 1 ? Foe : $"{Foe}-{foe}";
    private Fighter? Called(string id) => Fight.Foes.FirstOrDefault(one => NameOf(one.Number) == id);

    private static readonly Color Floor = new(.42f, .38f, .32f, 1), Wall = new(.55f, .56f, .52f, 1), Post = new(.30f, .42f, .46f, 1);
    internal static readonly Box Pillar = new(new(-3.5f, 1.25f, 1), new(.5f, 2.5f, .5f), Post);
    private static readonly Box[] Boxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        Pillar,
    ];

    /// <summary>What stands at a point, for whoever asks why a blow missed.</summary>
    internal static string Solid(Vector3 at) => at.Y < .05f ? "the floor" : Vector3.Clamp(at, Pillar.Centre - Pillar.Size, Pillar.Centre + Pillar.Size) == at ? "the post" : "a wall";

    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly FirstPersonHand firstPersonHand;
    private readonly RingStore store;
    private readonly Happenings happenings = new(kept: 40);
    private readonly CharacterObstacle[] solid = new CharacterObstacle[3];
    private WalkGrid? grid;
    private Vector3 looking = -Vector3.UnitZ, eyes;
    private readonly float[] walked = new float[3];
    private readonly Vector3[] were = new Vector3[3];
    private double played;
    private int saved, sounded;
    private bool flown, looks;

    internal RingScene(Making making, RingSceneSave? saved = null)
    {
        (IEngineContext engine, PlayTime play) = (making.Engine, making.Play);
        world = making.World(Boxes);
        bodies = new Bodies(engine, world, MoveTable.Read());
        firstPersonHand = new FirstPersonHand(engine, world);
        store = making.Own(new RingStore(engine));
        if (saved is null && store.Last is JsonObject last) Values.Take(last);
        Wrong = store.WrongOnes.Count;
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        Fight = new RingFight(Values, Ground.Barriers) { Rules = EmptyHands.Rules };
        if (saved is not null)
        {
            Fight.Restore(saved.Fight, dropsKeptUp: true);
            played = saved.Played;
            looking = saved.Looking;
            Looking = saved.LookingAtBlow;
            happenings.Restore(saved.Happened, saved.Happenings);
            PlayerFeet = saved.Fight.You;
            PlayerYawDegrees = Facing.Yaw(saved.Looking) * 180 / MathF.PI;
        }
        else
        {
            PlayerFeet = new(0, 0, 3);
            PlayerYawDegrees = 0;
            Fight.Begin(new(0, 0, -2.5f), PlayerFeet);
        }
        this.saved = Values.Revision;
        followed = new RingFollowed(Fight, NameOf, () => looking);
        eyes = PlayerFeet + Vector3.UnitY * Mine.EyeHeight;
        play.Takes("your blow", () => Fight.Yours.Strikes, canAct: true);
        // Holding it takes time, in a world that waits as well, and one can walk and strike out of it.
        play.Takes("your guard", () => Fight.Yours.WantsGuard || Fight.Yours.Height > 0, canAct: true);
        play.Takes("your spell", () => Fight.CastsNow && Fight.Casting!.Yours.Ready is null && Fight.Casting.Yours.Of(Hands.Left).Ready is null, canAct: true);
        // What has left your hand flies on by itself. One that you hold ready takes no time, or a world that waits would run until it is lost.
        play.Takes("your spell in the air", () => Fight.YourSpellFlies, canAct: true);
        play.Holds(Looks, () => Looking);
        play.Holds("the sliders", () => AtSliders && Values.WaitsForSliders);
    }

    internal RingValues Values { get; } = new();
    internal RingFight Fight { get; }

    /// <summary>His blows and his guard are what there is to hear of him.</summary>
    public IFollowed Followed => followed;
    private readonly RingFollowed followed;
    internal RingStore Store => store;

    /// <summary>Whether the world is held for a look at the last blow.</summary>
    internal bool Looking { get; set; }

    public bool Back()
    {
        if (!Looking) return false;
        Looking = false;
        return true;
    }

    /// <summary>Whether the mouse is with the sliders now, and not in the game.</summary>
    internal bool AtSliders { get; set; }

    /// <summary>How many blows somebody has said were wrong.</summary>
    internal int Wrong { get; private set; }

    private PlayerTuning Mine => RingValues.Cameras[Values.Camera];
    public PlayerTuning Body(PlayerTuning usual) => Mine;

    /// <summary>How high your eyes are above your feet now, which is lower while you crouch.</summary>
    private float EyeHeight => (size?.Height ?? Mine.Height) - Mine.EyeBelowTop;
    private BodySize? size;
    public void Reshape(BodySize player) => size = player;
    public SpatialSession Session => world.Session;
    internal BoxWorld World => world;
    internal Bodies Bodies => bodies;
    internal FirstPersonHand FirstPersonHand => firstPersonHand;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid ??= world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
    public Vector3 PlayerFeet { get; }
    public float PlayerYawDegrees { get; }
    public string Place => Scenes.Keys.Ring;
    public StrikeLog Blows => Fight.Log;
    public bool Keeps(string underWay) => underWay is "your blow" or "your guard" or "your spell" or "your spell in the air";

    public Func<Making, IScene> Kept()
    {
        string text = Written();
        return From(text);
    }

    public string Written() => JsonSerializer.Serialize(new RingSceneSave(Fight.Save(), played, looking, Looking, happenings.Count, [.. happenings.Last]), AsJson.Whole);

    internal static Func<Making, IScene> From(string text)
    {
        RingSceneSave saved = JsonSerializer.Deserialize<RingSceneSave>(text, AsJson.Whole)!;
        return making => new RingScene(making, saved);
    }

    public void SavesItself(Autosave autosave, Action<string> before) => autosave.NotWhile("a fight", () => Fight.Foes.Count > 0);
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) => [new GridOverlay(() => Grid, Ground.Barriers), new BlowsOverlay(Fight.Log)];

    /// <summary>The exercise that is being done, or was done last.</summary>
    internal Exercise? Doing { get; set; }

    /// <summary>He is as solid to you as you are to him, but for when he lies.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            int many = 0;
            foreach (Fighter foe in Fight.Foes)
            {
                if (!foe.Stands) continue;
                float wide = foe.Kind.Body.Radius * .73f;
                solid[many++] = new CharacterObstacle((ulong)foe.Number, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), foe.Feet - new Vector3(wide, 0, wide), foe.Feet + new Vector3(wide, foe.Body.Height, wide), true, Vector3.Zero, Vector3.Zero);
            }
            return solid.AsMemory(0, many);
        }
    }

    // While you cast you walk and don't run, but for a short spell, and slowly while you keep one up. You jump with none of them.
    public string? CantJump => Fight.Spells is { AtASpell: true } ? "You can't jump while you cast." : null;
    public float Pace => Fight.Spells?.Yours is { MayRun: false } yours ? MathF.Min(1, (Casting.KeepsUp(yours) is null ? Walks : Creeps) / Mine.Speed) : 1;
    private const float Walks = 3.5f, Creeps = 1.8f;

    public void Look(Vector3 forward)
    {
        looking = forward;
        // Looking round takes no time, so in a world that waits you know about whomever you have looked at.
        Fight.LooksAt(forward);
    }
    public void SeenFrom(Vector3? eyes) => (seenFrom, flown) = (eyes, eyes is not null);
    private Vector3? seenFrom;

    /// <summary>Whether the enemies are drawn from boxes as they once were, to compare the two.</summary>
    internal bool InBoxes { get; set; }

    /// <summary>Optional cast/body override for Ring foes (used by <c>ring.foe-pose</c> for cross-frame visual checks).</summary>
    internal string? FoeBody { get; set; }

    public void Step(float seconds, Vector3 playerFeet)
    {
        played += seconds;
        for (int i = 0; i < Fight.Foes.Count; i++) were[i] = Fight.Foes[i].Feet;
        eyes = playerFeet + Vector3.UnitY * EyeHeight;
        Fight.Step(seconds, playerFeet, eyes, looking);
        followed.Step();
        for (int i = 0; i < Fight.Foes.Count; i++) walked[i] += Vector3.Distance(were[i], Fight.Foes[i].Feet);
        foreach ((string what, int who) in Fight.Happened)
        {
            sounded++;
            // A fresh guard rings brighter, whoever's it is.
            bool fresh = what is "stopped" or "he stops it" && Fight.Stops.Exists(one => one.Tired <= 0 && who == (what == "stopped" ? one.By : one.At));
            events.Add(what == "hit" && Fight.Last?.Guard is Guarded.Aside or Guarded.Dice or Guarded.Through ? Through() : fresh ? $"{what} fresh" : what);
            if (what is "commits") continue;
            bool yours = what.StartsWith("you", StringComparison.Ordinal);
            if (what is "he stops it" or "his shield stops it") happenings.Add(new Happening(0, played, what) { Who = "player", By = NameOf(who) });
            else happenings.Add(new Happening(0, played, what) { Who = yours ? NameOf(who) : "player", By = yours ? "player" : NameOf(who), Hurts = what is "hit" or "you hit" or "his spell hits" or "his beam ends" or "your spell hits" });
            if (what is not ("hit" or "missed" or "stopped" or "broke")) continue;
            looks |= Values.Holds;
            if (Doing is not { Over: false }) continue;
            Doing.Count(Fight.Last!, what == "hit");
            if (Doing.Over) store.Note(Doing);
        }
        // A blow may hit a moment before the hit point. The world is held when the weapon has come all the way.
        // And if you had asked for your guard, once it is there, to say how late it was.
        bool comes = Fight.Last is { Came: Came.Blade or Came.Smear, Asked: not null, GuardIsUp: false } hit && Fight.Yours.WantsGuard && Fight.Clock - hit.Started - hit.Over < 1;
        if (looks && !comes && Fight.Foes.All(foe => foe.Is != DoingIs.Strike)) (looks, Looking) = (false, true);
        if (events.Count > 8) events.RemoveRange(0, events.Count - 8);
        // The sliders are kept once a second, and not with every little move of one.
        if ((int)played != (int)(played - seconds)) Keep();
    }

    private readonly List<string> events = [];

    /// <summary>A hit although your guard was up looks and sounds like nothing else, but for the comparison in which it seems caught.</summary>
    private string Through()
    {
        if (!Values.Dagger.FalseCatch) return "hit through";
        Fight.Yours.SeemsCaught();
        return "hit caught";
    }

    /// <summary>One that begins after this one goes on with the values as they are now.</summary>
    public void GoesOnIn() => Keep();

    private void Keep()
    {
        if (saved == Values.Revision) return;
        store.Last = Values.Write();
        saved = Values.Revision;
    }

    private static readonly PlayerKey Strikes = PlayerKey.LetGo(new Asked("strike"), new Asked("strike-hard"), after: .25);
    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Strike, Strikes), Key.Of(Scenes.Keys.Guard, PlayerKey.While(new Asked("guard", "up"), new Asked("guard", "down"))), Key.Of(Scenes.Keys.CastBolt, new Asked("cast", Casting.Bolt)), Key.Of(Scenes.Keys.CastFireball, new Asked("cast", Casting.Fireball)), Key.Of(Scenes.Keys.ReadyFireball, new Asked("ready", Casting.Fireball)),
        Key.Of(Scenes.Keys.KeepBeam, PlayerKey.While(new Asked("keep", Casting.Beam), new Asked("keep", "stop"))), Key.Of(Scenes.Keys.KeepShield, PlayerKey.While(new Asked("keep", Casting.Shield), new Asked("keep", "stop"))),
        Key.Of(Scenes.Keys.WhatCounted, new Asked("what-counted")), Key.Of(Scenes.Keys.ThatWasWrong, new Asked("wrong"))];

    /// <summary>Your guard has to know whether you are drawing back for a blow, and may drop that.</summary>
    public void Hears(Presses presses)
    {
        Fight.Yours.Draws = () => presses.Drawing?.Key == Strikes;
        Fight.Yours.CallsOff = () => presses.Drop(Strikes);
    }

    public void Offer(Actions actions)
    {
        actions.Add(Blow("strike", "Strikes from one side, and the next time from the other. It meets whoever is under the crosshair at the hit point.", hard: false));
        actions.Add(Blow("strike-hard", "Strikes from above, which takes longer and has him stagger.", hard: true));
        actions.Add(new("guard", "Raises your guard. 'guard' is a tap, 'guard 2' holds it for two seconds, and 'guard up' until 'guard down'. It stops every blow from the front. At first that costs nothing, and the longer it is up the more breath.", asked =>
        {
            Fight.Yours.Asks(asked.To != "down", (float)(asked.Much ?? 0));
            if (asked is { To: null, Much: null }) Fight.Yours.Asks(false);
        }) { On = ActsOn.AChoice, Choices = static () => ["up", "down"], Much = new("seconds", .1, 30), Takes = "your guard" });
        actions.Add(new("what-counted", "Holds the world and shows from above what counted in his last blow. Another 'what-counted' ends that.", _ => Looking = !Looking) { WhileHeld = true });
        actions.Add(new("wrong", "Says that his last blow was wrong: a hit that you had got away from, or a miss that should have hit. It is written down with all the values.", _ => Note()) { WhileHeld = true });

        actions.Add(Spell("cast", "Casts one of your two spells, the quick bolt or the fireball, which takes longer and bursts. It goes where you look when it leaves your hand. One that you hold ready leaves at once.", holds: false));
        actions.Add(Spell("ready", "Makes a spell ready and holds it until you cast it. Your guard puts it away, and that costs nothing.", holds: true));

        actions.Add(new("keep", "Keeps up a beam or a shield, which costs breath at every beat. 'keep beam' goes on until 'keep stop', and 'keep beam 2' for two seconds. The beam turns after your eyes, slowly, and whoever stands in it to the last staggers. The shield stops spells from the front, and no blow.", asked =>
        {
            if (asked.To == "stop") Fight.Spells?.EndsIt();
            else Fight.Casting?.Keeps(asked.To!, looking, (float)(asked.Much ?? 0));
        })
        {
            On = ActsOn.AChoice, Choices = static () => [.. Casting.KeptOnes, "stop"], NeedsOne = true, Much = new("seconds", .1, 30), Takes = "your spell",
            Refuses = asked => asked.To != "stop" && Fight.Casting?.WhyNotKeep(asked.To!) is string why ? new(RefusalKind.NotReady, why) : null,
        });

        PlayerAction Spell(string name, string says, bool holds) => new(name, says, asked =>
        {
            if (Fight.Casting is not Casting casting) return;
            string spell = asked.To!;
            string? readyName = casting.Yours.Ready?.Name ?? casting.Yours.Of(Hands.Left).Ready?.Name;
            if (holds || readyName != spell || !casting.LetsGo()) casting.Cast(spell, looking, holds);
        })
        {
            On = ActsOn.AChoice, Choices = static () => Casting.Spells, NeedsOne = true, Takes = "your spell",
            Refuses = asked => Fight.Casting?.WhyNot(holds ? null : asked.To, asked.To) is string why ? new(RefusalKind.NotReady, why) : null,
        };
        PlayerAction Blow(string name, string says, bool hard) => new(name, says, _ => Fight.Strike(hard))
        {
            // To name him only turns your eyes to him. Whom it meets, the crosshair says.
            On = ActsOn.WhatIsSeen,
            Fits = thing => Called(thing.Id) is not null,
            Takes = "your blow",
            Refuses = _ => Fight.Yours.Strikes ? new(RefusalKind.NotReady, "You are still at your last blow.")
                : Fight.Yours.IsOpen ? new(RefusalKind.NotReady, "Your weapon was turned aside.")
                : (Fight.YourSpellHands & Fight.Yours.WeaponHands) != 0 ? new(RefusalKind.NotReady, "You are at a spell.")
                : Fight.Spells?.Yours.Is == DoingIs.Stagger ? new(RefusalKind.NotReady, "You stagger.") : null,
        };
    }

    private void Note()
    {
        store.Note(new JsonObject { ["when"] = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), ["blow"] = RingPanel.Of(Fight.Last), ["values"] = Fight.Last?.Values.DeepClone() ?? Values.Write() });
        Wrong++;
        // A blow after the ten is none of them, and neither is one that you broke off.
        if (Doing is not { } doing || Fight.Last is not { } last || !doing.WasWrong(last)) return;
        // The ten are written down as the last of them comes to its end, and this can be said a moment later.
        if (doing.Over) store.Again(doing);
    }

    // The look from above says what came of the last blow, and nobody strikes or guards meanwhile. So there is less to say, and room for it.
    public string Notice(Func<InputAction, string, string> key) => string.Concat(
        $"{Values.Foe.Kind.Says}{Beside(2)}{Beside(3)}. {(Fight.Foes.Count > 1 ? "They" : Values.Who == RingValues.Rat ? "It" : "He")} hit you {Times(Fight.Struck)} and missed {Times(Fight.Missed)}. You stopped {Fight.Stopped} and hit back {Times(Fight.YouStruck)}.",
        Doing is { } exercise ? $"\n{exercise.Says}" : "",
        // Only while whoever struck it is still there. Of an enemy chosen before this one it would say something untrue.
        !Looking && Fight.Last is { Came: not Came.UnderWay } last && Fight.Foes.Any(foe => foe.Number == last.Number && foe.Kind == last.Foe.Kind) ? $"\n{Words.Of(last.Blow).Says}: {last.Lines}" : "",
        Fight.YourCame is string yours ? $"\n{yours}" : "",
        Wrong > 0 ? $"\nMarked wrong: {Wrong}." : "");

    public string Help(Func<InputAction, string, string> key) => string.Concat(
        Looking ? "" : $"{key(Scenes.Keys.Strike, " strikes, and from above when you hold it. ")}{key(Scenes.Keys.Guard, " guards while you hold it. ")}{key(Scenes.Keys.CastBolt, " casts a bolt, ")}{key(Scenes.Keys.CastFireball, " a fireball, and ")}{key(Scenes.Keys.ReadyFireball, " holds one ready. ")}{key(Scenes.Keys.KeepBeam, " keeps up a beam while you hold it, and ")}{key(Scenes.Keys.KeepShield, " a shield against spells. ")}",
        key(Scenes.Keys.WhatCounted, Looking ? " goes on. " : " shows what counted. "),
        key(Scenes.Keys.ThatWasWrong, $" says that his blow was wrong ({Wrong} so far).")).Trim();

    private string Beside(int number)
    {
        if (Values.PlaceOf(number) == RingValues.Alone) return "";
        string says = Values.FoeOf(number).Kind.Says, who = (number == 2 ? Values.Other : Values.ThirdIs) == RingValues.Same ? "another" : $"{char.ToLowerInvariant(says[0])}{says[1..]}";
        return $", and {who} {(Values.PlaceOf(number) == RingValues.Behind ? "behind you" : "beside")}";
    }

    private static string Times(int many) => many == 1 ? "once" : $"{many} times";

    private (int, bool, bool, int, int, string, string, string, string) shown;
    private string panel = "";

    /// <summary>What the page shows of the ring. It is made anew only when something of it has changed.</summary>
    public string Panel
    {
        get
        {
            bool reach = Values.Yours.Shows && Fight.Reached(eyes, looking).Count > 0;
            string unseen = Unseen;
            string states = States;
            string you = You;
            (int, bool, bool, int, int, string, string, string, string) now = (sounded, Looking, reach, Values.Revision, Wrong, Looking ? $"{Fight.Last?.Number} {Fight.Last?.Moments.Count} {Fight.Last?.Keys.Count}" : "", unseen, states, you);
            if (now == shown && panel.Length > 0) return panel;
            shown = now;
            return panel = RingPanel.Write(this, reach, sounded, events, unseen, states, you).ToJsonString();
        }
    }

    /// <summary>What you are at, how much of it is over, your breath and how tired your guard is, in percent, and what keeps your guard down. Nothing while you are free and have all your breath.</summary>
    private string You
    {
        get
        {
            YourSide yours = Fight.Yours;
            (string state, float over) = yours.State;
            float breath = yours.Breath / Values.Breath.Most;
            if (Fight.CastsNow)
            {
                Doing spells = Fight.Spells!.Yours;
                string? spellState = spells.Ready is not null || spells.Of(Hands.Left).Ready is not null ? "ready"
                    : spells.IsUnderWay || spells.Of(Hands.Left).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike ? "casting"
                    : Casting.KeepsUp(spells) is string kept ? $"keeps-{kept}" : null;
                if (spellState is not null) state = state == "free" ? spellState : $"{state}+{spellState}";
            }
            return state == "free" && breath >= 1 && yours.Tired is null or 0 ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{state} {over * 100:0} {breath * 100:0} {(yours.Winded ? 1 : 0)} {(yours.Tired ?? 0) * 100:0} {yours.HeldBack}");
        }
    }

    /// <summary>
    /// What each of them is doing, how much of it is over in percent, and where the spot over his head is in the picture: from the middle to
    /// the right and up, in half heights of it. Nothing while that is turned off.
    /// </summary>
    private string States
    {
        get
        {
            if (!Values.States && !(Values.Reasons && (Values.Minds || Values.Courage)) || flown) return "";
            Vector3 ahead = Vector3.Normalize(looking), right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), up = Vector3.Cross(right, ahead);
            float half = MathF.Tan(Mine.FieldOfViewDegrees * MathF.PI / 360);
            List<string> all = [];
            foreach (Fighter foe in Fight.Foes)
            {
                if (foe.IsOut) continue;
                Vector3 to = foe.Feet + Vector3.UnitY * (foe.Rise + foe.Body.Height + .3f) - eyes;
                float far = Vector3.Dot(to, ahead);
                if (far < .1f) continue;
                (string state, float over) = foe.State;
                all.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(Values.States ? state : "-")} {over * 100:0} {Vector3.Dot(to, right) / far / half:0.###} {Vector3.Dot(to, up) / far / half:0.###}{(Values.Reasons && foe.OverHead is { Length: > 0 } why ? $"\t{why}" : "")}"));
            }
            return string.Join('|', all);
        }
    }

    /// <summary>Where somebody draws back whom you don't see, in degrees to your right, for each of them. The page marks it at the edge of the picture.</summary>
    private string Unseen
    {
        get
        {
            string all = "";
            if (!Values.Marks) return all;
            foreach (Fighter foe in Fight.Foes)
            {
                if (foe.UnderWay is not { Came: Came.UnderWay } && foe.Spell is null || !Fight.Unseen(foe)) continue;
                float off = MathF.IEEERemainder(Facing.Yaw(foe.Feet - Fight.You) - Facing.Yaw(Fight.Looks), MathF.Tau) * 180 / MathF.PI;
                all += string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(all.Length > 0 ? " " : "")}{MathF.Round(off / 5) * 5:0}");
            }
            return all;
        }
    }

    public void About(List<Thing> things)
    {
        foreach (Fighter foe in Fight.Foes) if (!foe.IsOut) things.Add(new Thing(NameOf(foe.Number), ThingKind.Someone, foe.Feet, foe.Body));
        things.Add(new Thing("post", ThingKind.Something, Pillar.Centre with { Y = 0 }, new(.35f, Pillar.Size.Y)));
    }

    public void Describe(string id, List<Fact> facts)
    {
        if (Called(id) is not { } foe) return;
        string does = foe.Is switch
        {
            DoingIs.Warning or DoingIs.Committed => foe.Holds ? "has his arm back" : "draws back", DoingIs.Strike => "strikes", DoingIs.Recovery => foe.State.Is == "open" ? "stands open, with his weapon turned aside" : "recovers",
            DoingIs.Flinch => "flinches", DoingIs.Stagger => "staggers", DoingIs.Down => "lies on the floor", DoingIs.Guard => "guards",
            _ => foe.Bout switch { Bout.Runs => "runs away", Bout.Kneels => "kneels and has yielded", Bout.Leaves => "has yielded and goes", _ => foe.Wavers ? "wavers" : "threatens you" },
        };
        facts.Add(new("does", does, does));
    }

    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public long Happened => happenings.Count;
    public string Say(Happening known) => known.What switch
    {
        "draws back" => $"{known.By} draws back.",
        "draws back behind" => $"{known.By} draws back behind you.",
        "looses" => $"{known.By} looses an arrow.",
        "fires" => $"{known.By} fires.",
        "hit" => $"{known.By} hits you.",
        "missed" => $"{known.By} misses you.",
        "stopped" => $"Your guard stops {known.By}'s blow.",
        "broke" => $"Your guard stops {known.By}'s blow and breaks.",
        "you hit" => $"You hit {known.Who}.",
        "he stops it" => $"{known.By} stops your blow with his guard.",
        "you break his guard" => $"You break {known.Who}'s guard.",
        "casts" => $"{known.By} begins a spell.",
        "casts behind" => $"{known.By} begins a spell behind you.",
        "loses his spell" => $"{known.By} loses his spell.",
        "his spell hits" => $"{known.By}'s spell hits you.",
        "his spell misses" => $"{known.By}'s spell misses you.",
        "your spell hits" => $"Your spell hits {known.Who}.",
        "your spell misses" => "Your spell hits nobody.",
        "you lose your spell" => "You lose your spell.",
        "raises his shield" => $"{known.By} raises a shield against your spell.",
        "his shield stops it" => $"{known.By}'s shield stops your spell.",
        "your shield stops it" => $"Your shield stops {known.By}'s spell.",
        "his beam ends" => $"{known.By} holds his beam to the last, and you stagger.",
        "wavers" => $"{known.By} wavers.",
        "is steady again" => $"{known.By} takes heart again.",
        "loses heart" => $"{known.By} loses heart.",
        "runs" => $"{known.By} runs.",
        "yields" => $"{known.By} yields, and kneels.",
        "fights on" => $"{known.By} has nowhere to go, and fights on.",
        "gets away" => $"{known.By} is out through the gate.",
        "calls that he comes back" => $"{known.By} shouts behind the gate.",
        "comes back" => $"{known.By} comes back through the gate.",
        "gets up again" => $"{known.By} gets up again, because you struck him.",
        "gets up and goes" => $"{known.By} gets up and goes.",
        "is gone" => $"{known.By} is gone.",
        "a new fight" => "A new fight begins.",
        _ => "You hit nobody.",
    };

    public JsonObject Observe() => new()
    {
        ["enemy"] = Values.Who, ["second"] = Values.Second, ["other"] = Values.Other, ["third"] = Values.Third, ["thirdIs"] = Values.ThirdIs, ["pressure"] = Values.PressureLike, ["pause"] = Math.Round(Fight.Pressure.Left, 2), ["hands"] = Values.Hands, ["counts"] = Values.Way, ["exercise"] = Doing?.Says, ["camera"] = Values.Camera, ["turns"] = Values.TurnsLike,
        ["foes"] = new JsonArray([.. Fight.Foes.Select(foe => (JsonNode)new JsonObject { ["does"] = $"{foe.Is}", ["feet"] = new JsonArray(foe.Feet.X, foe.Feet.Y, foe.Feet.Z), ["yaw"] = foe.Yaw, ["known"] = Fight.Knows(foe), ["heart"] = foe.Heart?.Is.ToString(), ["bout"] = foe.Heart is null ? null : $"{foe.Bout}" })]),
        ["struck"] = Fight.Struck, ["missed"] = Fight.Missed, ["stopped"] = Fight.Stopped, ["youDo"] = $"{Fight.Yours.Is}", ["guards"] = Fight.Yours.Counts, ["heldBack"] = Fight.Yours.HeldBack, ["breath"] = Math.Round(Fight.Yours.Breath, 1), ["guardTired"] = Fight.Yours.Tired is float tired ? Math.Round(tired, 2) : null, ["youStruck"] = Fight.YouStruck, ["yours"] = Fight.YourCame,
        ["last"] = Fight.Last?.Says, ["looking"] = Looking, ["wrong"] = Wrong,
    };

    public string Everything() => $"{Fight.Everything} {Looking} {Wrong} {Doing?.Says} {Values.Write().ToJsonString()}";

    public void Publish()
    {
        ulong id = 1;
        bodies.SeenFrom = seenFrom ?? eyes;
        for (int i = 0; i < Fight.Foes.Count; i++) id = RingLook.Draw(world, Fight.Foes[i], id, walked[i], InBoxes ? null : bodies, played, FoeBody);
        if (Values.Courage) id = RingLook.Gate(world, id, Values.GateIsOpen);
        for (int i = 0; i < Fight.Shots.Count; i++) id = RingLook.Flying(world, Fight.Shots[i], id);
        if (Fight.Spells is { } spells)
        {
            foreach (ref readonly RustyWorlds.Actors.Shot spell in spells.Flying) id = SpellLook.Flying(world, spell, id, played);
            id = SpellLook.Yours(world, bodies, spells, id, played, eyes, looking, EyeHeight);
            foreach (Flash flash in spells.Flashes) id = flash.Draw(world, id, spells.Over(flash));
        }
        if (!flown)
        {
            bool casts = Fight.CastsNow;
            if (!InBoxes && Fight.Yours.Holding == Held.Sword)
            {
                firstPersonHand.Show(Fight.Yours, played);
            }
            else
            {
                firstPersonHand.HideThisFrame();
                id = RingLook.Hand(world, Fight.Yours, id, EyeHeight, leftToo: !casts);
            }
            if (casts) id = SpellLook.Hand(world, bodies, Fight.Spells!, id, played, EyeHeight);
        }
        else
        {
            firstPersonHand.HideThisFrame();
        }
        if (Looking && Fight.Last is { Moments: [.., var last] } blow) RingLook.Floor(world, blow, last, id);
        world.Publish();
    }

    public void Dispose()
    {
        Keep();
        store.Dispose();
        world.Dispose();
    }
}
