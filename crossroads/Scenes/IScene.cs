using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Conversing;
using RustyWorlds.Flying;
using RustyWorlds.Commands;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Maps;
using RustyWorlds.Moving;
using RustyWorlds.Reading;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Questing;
using RustyWorlds.Pressing;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>
/// One named place in Crossroads. A scene builds its known starting state when it is made, so resetting one is making
/// it again: it keeps nothing anywhere else. What it says of itself for those who can't see it is <see cref="ISightRules"/>.
/// </summary>
internal interface IScene : ISightRules, IDisposable
{
    /// <summary>What the scene's bodies, the player's among them, collide with, and what stands between two points of it.</summary>
    SpatialSession Session { get; }
    WalkGround Ground { get; }

    /// <summary>The grid the player is shown the way by where they are, or null while their ground loads.</summary>
    WalkGrid? Grid { get; }

    /// <summary>Where the player's feet start, and which way they face: 0 is -Z, a quarter turn is +X.</summary>
    Vector3 PlayerFeet { get; }
    float PlayerYawDegrees { get; }

    /// <summary>What the player's body meets that isn't among the session's still boxes, such as a shut door.</summary>
    ReadOnlyMemory<CharacterObstacle> Obstacles => default;

    /// <summary>
    /// The water the player swims in with their feet here, and how fast it takes them along, or none where they stand, wade or are out of it.
    /// It is asked before each step.
    /// </summary>
    (CharacterMovementRequest Swims, Vector3 Carries) Water(Vector3 feet) => default;

    /// <summary>Structured water facts at the player's feet for shared <see cref="InWater"/> handling, or <see cref="WaterFact.Dry"/>.</summary>
    WaterFact WaterAt(Vector3 feet) => WaterFact.Dry;

    /// <summary>Optional explicit vertical swim intent (-1 dive, +1 rise) from words or scripts; null reads held Jump/Crouch keys.</summary>
    float? SwimVertical => null;

    /// <summary>Receives the authoritative settled <see cref="SwimStep"/> right after the body steps in water.</summary>
    void SteppedWater(in SwimStep step) { }

    /// <summary>How far a blow pushes the player in this step, in metres. It is asked for once before each step, and walls stop it.</summary>
    Vector3 Pushes() => default;

    /// <summary>Receives the authoritative settled <see cref="MoveStep"/> right after the body steps on foot.</summary>
    void SteppedBody(in MoveStep step, float seconds) { }

    /// <summary>Notifies the scene of an explicit camera cut (teleport, flight return or set-down) so visual motion resets without jumping.</summary>
    void ViewCut() { }

    /// <summary>Saved water state to restore onto the player's <see cref="InWater"/> when a saved scene begins, or null.</summary>
    WaterSaveState? SavedWater => null;

    /// <summary>How far off anything is drawn, in metres. A scene with hills in it says more.</summary>
    float DrawnTo => 120;

    /// <summary>Who knows the way beyond the grid, in a scene that is wider than that.</summary>
    IFarWay? FarWay => null;

    /// <summary>The size and feel of the player's body here, for a scene that has a body of its own.</summary>
    PlayerTuning Body(PlayerTuning usual) => usual;

    /// <summary>Optional fixed held-item vertical field of view in degrees (e.g. Chaos 55.1°), or null to use <see cref="PlayerTuning.HandFieldOfViewDegrees"/>.</summary>
    float? HandFieldOfViewDegrees => null;

    /// <summary>Optional purely visual eye offset for the current frame (scaled by Engine camera motion; never alters <see cref="Gaze"/>).</summary>
    ViewOffset ViewOffset => ViewOffset.None;

    /// <summary>Optional scene-owned external camera pose (such as the yard's overhead <c>V</c> tactical view); null uses first-person eyes.</summary>
    CameraPose? OverheadCamera => null;

    /// <summary>Optional overland travel screen state published to <c>ui/worlds-travel.ts</c>, or null while inactive.</summary>
    TravelScreenState? OverlandTravel => null;

    /// <summary>Whether overland travel mode owns pointer and keyboard input right now.</summary>
    bool TravelOpen => false;

    /// <summary>Handles one request sent from <c>ui/worlds-travel.ts</c>. Returns true when handled.</summary>
    bool HandleTravel(TravelRequest request) => false;

    /// <summary>Optional viewport info (FOV in degrees and width/height aspect) for scenes that project 3D markers onto the HUD.</summary>
    void SetViewportInfo(float fovDegrees, float aspect) { }

    /// <summary>Changes whenever scene collision edits change outside doors, so body recovery retries at once.</summary>
    ulong GroundRevision => 0;

    /// <summary>Recent scene-space volumes of ground that closed over the player (if any), for barrier-safe recovery.</summary>
    ReadOnlyMemory<RustyWorlds.Places.ClosedVolume> ClosedVolumes => default;

    /// <summary>Converts between a place-coordinate <see cref="Spot"/> and scene feet for a scene with connected places; null uses the scene's single origin offset.</summary>
    Vector3? RecoveryScene(in Spot spot) => null;
    Spot? RecoverySpot(Vector3 sceneFeet, float yawRadians) => null;

    /// <summary>What the page shows beside the words, in a scene that has more to show, as JSON. Which scene it is for, it says itself.</summary>
    string Panel => "";

    /// <summary>Live player vitals for the gameplay Vitals HUD and Character Sheet, or null for default full vitality.</summary>
    SceneVitals? Vitals => null;

    /// <summary>Takes one step back on something the scene itself has open (such as the ring's look from above). True when something closed.</summary>
    bool Back() => false;

    /// <summary>Which way the player looks, given before each step.</summary>
    void Look(Vector3 forward) { }

    /// <summary>Full eye gaze and feet position, given before each step and before drawing.</summary>
    void Look(in Gaze gaze, Vector3 feet) => Look(gaze.Forward);

    /// <summary>Why the player can't move or do anything, in a sentence, or null when they can.</summary>
    string? Held => null;

    /// <summary>Why the player can't jump just now, or null, and what share of their pace they walk at, such as while they cast.</summary>
    string? CantJump => null;
    float Pace => 1;

    /// <summary>What came of an action the player just did here, when it isn't what they asked for.</summary>
    string? CameOf(string action) => null;

    /// <summary>Adds what the player can do here and nowhere else, and says which keys ask for it, and as what kind of place (<see cref="Scenes.Keys"/>).</summary>
    void Offer(Actions actions) { }
    IReadOnlyList<Key> Keys => [];
    string Place { get; }

    /// <summary>What there is to try out here and nowhere else, as pages of the developer menu. It needs no key of its own.</summary>
    IReadOnlyList<DeveloperPage> Pages => [];

    /// <summary>Gives the scene what lies between the keys and its actions, for something that depends on a key that is held, such as a guard that calls off a blow.</summary>
    void Hears(Presses presses) { }

    /// <summary>What there is to use here and who the player is among those who use it, or null for a scene with nothing of the kind.</summary>
    (Uses Uses, ActorId Player)? Usable => null;

    /// <summary>When a scene lets the player carry loose objects by hand, reports whether one is held and which action puts it down on Use.</summary>
    (Func<bool> IsCarrying, string PlaceAction)? Carrying => null;

    /// <summary>
    /// What lies on the hotbar here, to begin with or as a save has it, or null for a scene that has none, and what lies on the ring of
    /// the player's own. The two that are made of it are given to the scene, which saves them.
    /// </summary>
    HotbarState? Hotbar => null;
    HotbarState? OwnCommands => null;
    void Opens(Hotbar hotbar, Hotbar ownCommands) { }

    /// <summary>The player's maps, in a scene that has any.</summary>
    MapBook? Maps => null;

    /// <summary>What the player has read and written, in a scene that has anything to read.</summary>
    Journal? Journal => null;

    /// <summary>Told how a text is shown to them. False when it isn't, because they play in words, and then it has to be told.</summary>
    void Shows(Func<string, bool> text) { }

    /// <summary>Rules for an open conversation screen (<see cref="TalkView"/>), in a scene whose people have topics to ask.</summary>
    ITalkViewRules? Talking => null;

    /// <summary>Told how a conversation screen opens for someone. False when playing in words, where talking stays one line at a time.</summary>
    void Talks(Func<string, bool> open) { }

    /// <summary>How many places of the hotbar are the first of the pack. The others, and with 0 all of them, only hold requests.</summary>
    int OfThePack => 0;

    /// <summary>What the scene has to add to the ring of commands, two lines at most.</summary>
    IReadOnlyList<RingLine> OnTheRing => [];

    /// <summary>An open question waiting on a heading of the radial (such as a road meeting offer), or null when none waits.</summary>
    RadialPrompt? RadialPrompt => null;

    /// <summary>Optional radial placement for container verbs (such as "take") learned from things in this scene.</summary>
    RadialPlace? UseRadial(Verb verb) => null;

    /// <summary>How long a press is kept here that came before the player was ready for it, in seconds of play.</summary>
    double KeepsFor(Asked asked) => Stage.Early;

    /// <summary>Whether the player's pack has places, which can be used by their numbers.</summary>
    bool PackHasPlaces => false;

    /// <summary>The room the player's body takes from now on, as they crouch or stand up. Their feet stay where they are.</summary>
    void Reshape(BodySize player) { }

    /// <summary>Whether the player begins here crouched, as a save may have them.</summary>
    bool PlayerCrouches => false;

    /// <summary>
    /// Gives the scene the two ways in which it moves the player, who otherwise only walks: along with its origin, if it ever moves
    /// that, and to another spot, by where their feet are and which way they face, in radians.
    /// </summary>
    void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) { }

    /// <summary>What the player looks at when the scene has just set them down before something, or null to look straight ahead.</summary>
    Vector3? LooksAt => null;

    /// <summary>
    /// Where the view is that flies about without the player (<see cref="FlyingView"/>), or null while they look with their own eyes.
    /// Ground that is only drawn loads about it. What is solid, and everyone here, stays with the player.
    /// </summary>
    void SeenFrom(Vector3? eyes) { }

    /// <summary>How high the ground lies under a point, and how high the water stands there, or null where there is none.</summary>
    float? GroundUnder(Vector3 eyes) => Ground.FloorUnder(eyes, 0, Stage.Deepest);
    float? WaterUnder(Vector3 eyes) => null;

    /// <summary>Where the player comes to stand who is set down from a point, or why they can't.</summary>
    /// <param name="eyes">The point in the air.</param>
    /// <param name="body">How much room they take.</param>
    /// <param name="steepest">The steepest slope they can stand on, in radians.</param>
    Landing Under(Vector3 eyes, BodySize body, float steepest) => Landing.Under(Ground, body, eyes, Stage.Deepest, steepest);

    /// <summary>
    /// Whether the scene brings the player to such a spot itself, because the ground there has to load first. It then moves them once it
    /// carries (<see cref="MovesPlayer"/>). Otherwise they are set down at once.
    /// </summary>
    bool Brings(Vector3 feet, float yaw) => false;

    /// <summary>What the player remembers of what they have seen, for a scene in which a place begins anew and they forget it.</summary>
    void Remembers(Sight sight) { }

    /// <summary>
    /// Goes on with whatever doesn't wait for the world, such as ground that is loading. Given at every update between two steps, and
    /// also while the world is held.
    /// </summary>
    void Meanwhile() { }

    /// <summary>
    /// Whether the player looks at this scene from here on. It is made while they are still in another, and what the Engine has only one of, such
    /// as the sky, belongs to the one they are in.
    /// </summary>
    void IsSeen(bool seen) { }

    /// <summary>The same scene is about to be made anew. What outlasts it has to be written by then.</summary>
    void GoesOnIn() { }

    /// <summary>Whether something is loading that the world waits for.</summary>
    bool Loads => false;

    /// <summary>Whether something that is under way now goes on from a save, by its line in the play time.</summary>
    bool Keeps(string underWay) => false;

    /// <summary>What things here hold, in a scene where some do. What the player opens of it is told to the scene, which tells it in turn of all they use.</summary>
    Contents? Contents => null;
    void Opens(Search search) { }

    /// <summary>A time of the scene's clock in words, for a developer who asks what has become of something.</summary>
    string Said(double at) => FormattableString.Invariant($"{at:0.0} s");

    /// <summary>The places for what the player wears, in a scene where they wear anything, and what stands beside them.</summary>
    Gear? Gear => null;
    IReadOnlyList<string> Wears => [];

    /// <summary>The kinds of things that the player can look for in their pack, and how much of what they or what is open can hold is in it, for a bar.</summary>
    IReadOnlyList<PackFilter> Filters => [];
    (double Has, double Most)? Load(bool own) => null;

    /// <summary>Whether the pack is a tab of a small menu, to try that out.</summary>
    bool PackInMenu => false;

    /// <summary>What stands above it while it is open, such as "On the counter", or null when its name will do.</summary>
    string? Titled(string thing) => null;

    /// <summary>A line of a list as it is shown, such as "apple 5".</summary>
    string Say(in Lot lot) => $"{lot.Item.Value} {lot.Count}";

    /// <summary>The same without how many, whatever there is to say of it besides, and how full the player's pack or what they have open is.</summary>
    string Call(in Lot lot) => lot.Item.Value;
    string About(in Lot lot) => "";
    string Holds(bool own) => "";

    /// <summary>One admitted step of everything in the scene but the player.</summary>
    void Step(float seconds, Vector3 playerFeet);

    /// <summary>Draws the scene as it stands.</summary>
    void Publish();

    /// <summary>How many things have happened here so far that a player would want to be told of.</summary>
    long Happened => 0;

    /// <summary>Words the page shows for the scene, or none. Every scene has to say so itself, or one that is written wrongly would be silent.</summary>
    /// <param name="key">What the player calls the key for something and then what it does, or nothing when it has no key.</param>
    string Notice(Func<InputAction, string, string> key);

    /// <summary>How this scene is played and what its own keys do, shown on the first page of the developer menu rather than over the picture.</summary>
    /// <param name="key">What the player calls the key for something and then what it does, or nothing when it has no key.</param>
    string Help(Func<InputAction, string, string> key) => "";

    /// <summary>Told once the overlays are this scene's, for one whose own actions switch one of them.</summary>
    void Draws(Overlays drawn) { }

    /// <summary>What a developer can have drawn over the scene, and the place the player is in, whose people and things that shows.</summary>
    IEnumerable<IOverlay> Overlays(IEngineContext engine) => [new GridOverlay(() => Grid, Ground.Barriers), .. Usable is var (uses, player) ? [new ThingsOverlay(uses, () => player)] : Array.Empty<IOverlay>()];
    string PlayersPlace => "";

    /// <summary>Who answers a developer who asks about anybody here or away, and whose decisions can be followed. Null where there is nobody to ask about.</summary>
    Inspector? Inspector => null;

    /// <summary>Which place a point is in, and has the time pass until an hour comes next, for a developer who jumps about. </summary>
    string PlaceAt(Vector3 feet) => "";
    HourCame PassTo(double hour) => HourCame.Refused("Here the hour goes only by what is played.");

    /// <summary>The kinds of weather there are here, which it is where the player is, and one of them at once, for the same.</summary>
    IReadOnlyList<string> Weathers => [];
    string? Weather => null;
    string? HaveWeather(string kind) => "The weather can't be set here.";

    /// <summary>How the weather is and what comes, for the menu's page on it.</summary>
    string WeatherSays => "";

    /// <summary>How much room somebody takes who is away, for the same.</summary>
    BodySize? BodyOf(ActorId who) => null;

    Minds? Minds => null;

    /// <summary>What others want of the player here, and the clock that goes by, for a developer who asks after it. Null where nobody wants anything.</summary>
    (Quests Quests, Clock Clock)? Wanted => null;

    /// <summary>Where the last blows and shots are kept with why they missed, for a developer who switches that on. Null where nobody strikes.</summary>
    StrikeLog? Blows => null;

    /// <summary>Who can be followed here with the view, or null in a scene with nobody in it. A scene whose people are in no roster says it itself.</summary>
    IFollowed? Followed => Inspector is Inspector all ? new FollowedPeople(all, Minds) : null;

    /// <summary>What a tool reads of the scene, or null when there is nothing to say.</summary>
    JsonObject? Observe();

    /// <summary>Everything there is to the scene but the player's body, to the last digit, so that two games can be told apart.</summary>
    string Everything() => Observe()?.ToJsonString() ?? "";

    /// <summary>Adds whoever the player fights and could strike or shoot from where they are, for the help with the view (<see cref="ViewHelp.Foes"/>).</summary>
    void Foes(Gaze from, float beside, List<InteractionCandidate> into) { }

    /// <summary>Makes the scene again from what its own save has of it, or null when it has none.</summary>
    Func<Making, IScene>? Kept() => null;

    /// <summary>What a save of the scene has of it, as text, or null when it has none. <see cref="SceneList.From"/> makes the scene of it again.</summary>
    string? Written() => null;

    /// <summary>Where the player is, for the list of saves, in a scene with places.</summary>
    string? Where => null;

    /// <summary>
    /// What the scene adds to when it saves itself: moments that are bad ones here, such as a fight. It asks for a save when something
    /// worth one has come about, and says beforehand when hours are about to pass (<see cref="Crossroads.Saving.Saves"/>).
    /// </summary>
    void SavesItself(Autosave autosave, Action<string> before) { }

    string ISightRules.Self => "player";
}
