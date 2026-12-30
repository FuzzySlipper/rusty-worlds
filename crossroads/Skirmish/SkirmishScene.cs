using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crossroads.Battles;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Walking;

namespace Crossroads.Skirmish;

/// <summary>
/// Ten against ten in the open with a reserve behind each (#13235), to find out whether it stays one battle when those near the player are people and all others are only counted.
/// It is a trial: it answers that, and nothing of it has to stay.
/// </summary>
internal sealed class SkirmishScene : IScene
{
    private const string Strikes = "strike", Guards = "guard", Rests = "rest", Marks = "marks", Hearts = "hearts", Steady = "steady", YourBlow = "your blow", YourGuard = "your guard";
    private const double Minute = 60, Step60 = 1d / 60;
    private static readonly Color Grass = new(.33f, .43f, .22f, 1), Stone = new(.47f, .46f, .43f, 1);

    private readonly BoxWorld world;
    private readonly DaySky sky;
    private readonly Bodies bodies;
    private readonly WalkGrid grid;
    private readonly RosterThings people;
    private readonly SkirmishLook look;
    private Vector3 looking = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private bool guards;

    internal SkirmishScene(Making making, SkirmishSave? saved = null, ulong seed = 1)
    {
        sky = new DaySky(making.Engine);
        world = making.World(Field, sky: sky);
        bodies = making.Own(new Bodies(making.Engine, world, MoveTable.Read()));
        Ground = new WalkGround(new Barriers(making.Engine.Spatial, Session));
        Battle = new Skirmish(Ground.Barriers, Skirmish.TenAndTen(), new() { Seed = saved?.Seed ?? seed, SeesYou = saved?.SeesYou ?? true, Hearts = true }, PlayerFeet, saved);
        grid = world.WaysOf(1, 1f);
        grid.Derive(new(-60, -1, -80), new(60, 3, 80));
        look = new SkirmishLook(Battle, world, bodies);
        people = new RosterThings(Battle.People.Ledger, Battle.People.Roster, Battle.People.Player, new BodySize(.85f, .3f), (who, _) => new Thing(NameOf(who), ThingKind.Someone, default, default));
        making.Play.Takes(YourBlow, () => Battle.People.YourDoing.IsActing, canAct: true);
        making.Play.Takes(YourGuard, () => Battle.People.YourDoing.Guard!.WantsTime, canAct: true);
    }

    internal static Func<Making, IScene> From(string text)
    {
        SkirmishSave saved = JsonSerializer.Deserialize<SkirmishSave>(text, AsJson.Whole) ?? throw new JsonException("The skirmish save was empty.");
        return making => new SkirmishScene(making, saved);
    }

    // Open ground, with stones far out on both sides, to see how far one is.
    private static Box[] Field { get; } =
    [
        new(new(0, -.5f, 0), new(240, 1, 240), Grass),
        .. Enumerable.Range(0, 9).SelectMany(i => (Box[])[new(new(-46, .5f, -80 + i * 20), new(1.4f, 1, 1.2f), Stone), new(new(46, .4f, -72 + i * 18), new(1.2f, .8f, 1.6f), Stone)]),
    ];

    internal Skirmish Battle { get; }
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet => new(-34, 0, 18);
    public float PlayerYawDegrees => 62;
    public string Place => Scenes.Keys.Skirmish;
    public string PlayersPlace => NearFight.Field;
    public string PlaceAt(Vector3 feet) => NearFight.Field;
    public BodySize? BodyOf(ActorId who) => Battle.People.Roster.StandingOf(who).Body;
    public Inspector? Inspector => field ??= new(Battle.People.Roster, Battle.People.Ledger, NameOf, at => $"{at:0} s", () => Battle.People.Player);
    public StrikeLog? Blows => Battle.People.Strikes.Log;
    public string? Held => Battle.People.YouAreUp ? null : "You are down. In a moment you are up again.";
    public IEnumerable<IOverlay> Overlays(IEngineContext engine) =>
        [new PeopleOverlay(Battle.People.Roster, NameOf), new BodiesOverlay(Battle.People.Roster, Battle.People.Strikes), new BlowsOverlay(Battle.People.Strikes.Log!, Battle.People.Roster), new GridOverlay(() => grid, Ground.Barriers)];

    private string NameOf(ActorId who) => who == Battle.People.Player ? "you" : Battle.People.Ledger.OriginOf(who).Name;

    public void Look(Vector3 forward) => looking = forward;
    public void IsSeen(bool seen) => sky.IsSeen(seen);
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;
    public void Reshape(BodySize player) => Battle.People.Roster.Reshape(Battle.People.Player, new Body(player));

    public void Step(float seconds, Vector3 playerFeet)
    {
        Battle.Step(seconds, playerFeet, Facing.Yaw(looking with { Y = 0 }, 0));
        grid.Update();
    }

    public IReadOnlyList<Key> Keys { get; } =
        [Key.Of(Scenes.Keys.Strike, new Asked(Strikes)), Key.Of(Scenes.Keys.Guard, PlayerKey.While(new Asked(Guards, "up"), new Asked(Guards, "down"))), Key.Of(Scenes.Keys.Rest, new Asked(Rests))];

    public void Offer(Actions actions)
    {
        actions.Add(new(Strikes, "Strikes with your sword, the way you look. Six of your blows bring a man down.", _ => Battle.People.YouStrike(looking))
        {
            On = ActsOn.WhatIsSeen, Takes = YourBlow, Refuses = _ => Battle.People.YourDoing.IsActing ? new(RefusalKind.NotReady, "You are still at your last one.") : null,
        });
        actions.Add(new(Guards, "Raises your guard or lets it go. 'guard' is a tap, 'guard up' holds it until 'guard down'.", asked =>
        {
            guards = asked.To == "up";
            Battle.People.YouGuard(true);
            if (!guards) Battle.People.YouGuard(false);
        })
        { On = ActsOn.AChoice, Choices = () => ["up", "down"], Takes = YourGuard });
        actions.Add(new(Rests, "A minute passes at once. Whoever is near you is only counted for that long.", _ =>
        {
            Vector3 feet = Battle.People.Roster.StandingOf(Battle.People.Player).Feet;
            Battle.Rest(Minute, Step60, feet);
            while (!Battle.Pass()) { }
        }));
        actions.Add(new(Hearts, "Says whether they can lose heart. Without it they fight to the last.", _ => Battle.Hearts = !Battle.Hearts));
        actions.Add(new(Steady, "Says how steady they are who can lose heart: 0 is a mob, 50 are soldiers and 100 old soldiers. Without a number they are soldiers.", asked => Battle.Soldiers = SoldiersHeart.Of((float)(asked.Much ?? 50) / 100))
        { Much = new("of a hundred", 0, 100) });
        actions.Add(new(Marks, "Shows over everybody's head whether they are a person now (yellow) or only counted (grey), or no longer.", _ => look.Marks = !look.Marks));
    }

    public IReadOnlyList<DeveloperPage> Pages => pages ??= [new("skirmish", "The skirmish", page =>
    {
        page.Under("The companies");
        foreach (Company one in Battle.Companies)
        {
            int near = Battle.All.Count(soldier => soldier.Of == one && soldier.IsNear);
            page.Says($"{one.Name}: {one.Strength} of {one.Full}, {Doing(one)}. {near} of them are people now.");
        }
        page.Under("To look at it");
        page.Switch("Mark who is a person and who is counted", look.Marks, "words.do marks", "words.do marks", "Yellow is a person who fights with real blows. Grey is a number.");
        page.Switch("They can lose heart", Battle.Hearts, "words.do hearts", "words.do hearts", "Without it they fight to the last.");
        page.Slider("How steady they are", $"words.do \"{Steady} {PageLines.Value}\"", 100 * Battle.Soldiers.Steady, 0, 100, 5);
        page.Says("0 is a mob, 50 are soldiers and 100 old soldiers.");
        page.Button("A minute passes", "words.do rest", "Everybody is only counted for that long.");
        page.Button("All as it was", "words.do restart", "The same battle from the beginning.");
    })];
    private DeveloperPage[]? pages;

    private static string Doing(Company one) => one.Strength == 0 ? "all down" : one.Order.Does switch { Skirmish.Waits => "waits behind", Skirmish.ComesIn => "comes in", Skirmish.GoesBack => "goes back", Skirmish.IsBack => "rests behind", _ => "fights" };

    public string Notice(Func<InputAction, string, string> key)
    {
        string you = Battle.People.YouAreUp ? $"{Battle.People.YourHealth:0} of {NearFight.YouBear} health, {Battle.People.YouBreathe * 100:0}% breath" : "down";
        string end = Battle.Winner is string side ? $"\n{(side == "nobody" ? "Nobody is" : side == "blue" ? "Your people are" : "The red are")} left on the field." : "";
        string ran = Battle.Lost.Ran == 0 ? "" : $"\n{Battle.Lost.Ran} have run{(Battle.Lost.Back == 0 ? "" : $", and {Battle.Lost.Back} of them came back")}.";
        return $"You: {you}.\nBlue: {Said("blue")}. Red: {Said("red")}.{ran}{end}";
    }

    private string Said(string side) => string.Join(", ", Battle.Companies.Where(one => one.Side == side).Select(one => $"{one.Strength} {(one.Strength == 0 ? "left" : Doing(one).Replace("fights", "fight").Replace("waits", "wait").Replace("comes", "come").Replace("goes", "go").Replace("rests", "rest"))}"));

    public string Help(Func<InputAction, string, string> key) =>
        $"{key(Scenes.Keys.Strike, " strikes. ")}{key(Scenes.Keys.Guard, " guards while you hold it. ")}{key(Scenes.Keys.Rest, " lets a minute pass.")}".Trim();

    public long Happened => Battle.Companies.Sum(one => one.Fallen.Count) + (Battle.Winner is null ? 0 : 1);

    public void Publish()
    {
        look.Draw(seenFrom ?? Battle.People.Roster.StandingOf(Battle.People.Player).Feet);
        world.Publish();
    }

    public void Dispose() => world.Dispose();

    public Func<Making, IScene> Kept() => From(Written());
    public string Written() => JsonSerializer.Serialize(Battle.Save(), AsJson.Whole);
    public string Everything() => $"{Battle.Clock.Played:R} {Written()}";

    public JsonObject? Observe()
    {
        JsonObject seen = new() { ["now"] = Battle.Clock.Now, ["winner"] = Battle.Winner, ["marks"] = look.Marks, ["hearts"] = Battle.Hearts, ["steady"] = Battle.Soldiers.Steady, ["ran"] = Battle.Lost.Ran, ["back"] = Battle.Lost.Back, ["you"] = $"{Battle.People.YourHealth:0.##} {Battle.People.YouAreUp}", ["near"] = Battle.All.Count(one => one.IsNear), ["counted"] = Battle.All.Count(one => one.Stands && !one.IsNear), ["fallen"] = Battle.All.Count(one => !one.Stands) };
        foreach (Company one in Battle.Companies) seen[one.Name] = string.Create(CultureInfo.InvariantCulture, $"{one.Strength} {one.Order.Does} {one.Where(Battle.Clock.Now)}");
        return seen;
    }

    // For whoever plays in words.

    public void About(List<Thing> things) => people.About(things);

    public void Describe(string id, List<Fact> facts)
    {
        foreach (One one in Battle.All)
            if (one.IsNear && one.Name == id && Battle.Hearts && one.Heart.Why() is string why) facts.Add(new Fact("heart", one.Heart.Is.ToString(), $"their heart: {why}"));
        foreach (One one in Battle.All)
            if (one.IsNear && one.Name == id) facts.Add(new Fact("health", Battle.People.Of(one).Health, $"{Battle.People.Of(one).Health:0} of {Battle.People.Bears} hits left"));
    }

    public void Foes(Gaze from, float beside, List<Rusty.Engine.Interaction.InteractionCandidate> into) { }
}
