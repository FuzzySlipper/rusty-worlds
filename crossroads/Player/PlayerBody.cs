using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Flying;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Player;

/// <summary>
/// The first-person body and camera: the Engine reads the controls, turns the view and moves the capsule one admitted
/// step at a time; <see cref="OnFoot"/> decides speeds, surface grip, stance requests and real deliberate travel;
/// <see cref="BodyRecovery"/> makes bounded recovery decisions if the Engine refuses unresolved penetration;
/// this class keeps where the body is and which way it looks.
/// Look runs on host time, so turning keeps its speed while the world holds.
/// </summary>
internal sealed class PlayerBody : IDisposable
{
    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly PlayerTuning tuning;
    private readonly CharacterControllerConfig walking;
    private readonly OnFoot onFoot;
    private readonly SprintStamina stamina;
    private readonly InWater inWater;
    private readonly BodyRecovery recovery;
    private readonly FirstPersonView view;
    private readonly FpsInput input;
    private readonly Camera camera;
    private CharacterMotion motion;
    private Vector3 originOffset;
    private ulong commandSequence;
    private bool jumpPending;
    private bool manualSprint;

    /// <param name="input">The player's keys, sticks and mouse, which stay the same from scene to scene (<see cref="Reads"/>).</param>
    /// <param name="drawnTo">How far off anything is drawn, in metres.</param>
    internal PlayerBody(IEngineContext engine, SpatialSession session, PlayerTuning tuning, FpsInput input, float drawnTo = 120)
    {
        this.engine = engine;
        this.session = session;
        this.tuning = tuning;
        this.input = input;
        onFoot = new OnFoot(tuning.ToMoveTuning(), tuning.MoveRules);
        stamina = new SprintStamina(tuning.SprintStaminaTuning);
        inWater = new InWater(tuning.SwimTuning, tuning.SwimRules);
        recovery = new BodyRecovery(tuning.RecoveryRules);
        view = new FirstPersonView(tuning.ToViewTuning(drawnTo));
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        walking = standard with
        {
            Shape = standard.Shape with { StandingHeight = tuning.Height, CrouchedHeight = tuning.CrouchedHeight, Radius = tuning.Radius },
            Ground = standard.Ground with { ForwardSpeed = tuning.Speed, BackwardSpeed = tuning.Speed, StrafeSpeed = tuning.Speed },
            Air = standard.Air with { MaximumSpeed = tuning.Speed, WishSpeedCap = tuning.Speed },
            Vertical = standard.Vertical with { Gravity = tuning.Gravity, JumpSpeed = tuning.JumpSpeed },
        };
        engine.Spatial.ValidateCharacterControllerConfig(walking);
        Place(Vector3.Zero, 0);
        camera = engine.CameraView.CreateCamera(view.Describe(Eyes, input));
    }

    /// <summary>Whether what is drawn is seen with their eyes. Another scene has a body of its own, and it is made while this one still looks.</summary>
    internal void IsSeen(bool seen)
    {
        if (seen) engine.CameraView.SetActiveCamera(camera);
        else engine.CameraView.ClearActiveCamera(new ClearActiveCameraRequest(0));
    }

    /// <summary>
    /// How the Engine reads the player's controls here: walking, sprinting, looking, jumping and crouching, each of which they can give another
    /// key. For using things the keys are the game's own (<see cref="Scenes.Keys.Use"/>).
    /// </summary>
    internal static FpsInputConfig Reads(PlayerTuning tuning, IReadOnlyList<string> afoot) => FpsInputConfig.Standard with
    {
        Bindings = FpsInputBindings.Standard with
        {
            CrouchKey = KeyboardControl.KeyC,
            SprintKey = FpsInputBindings.Standard.SprintKey,
            SprintButton = FpsInputBindings.Standard.SprintButton,
            UseKey = KeyboardControl.None,
            UseButton = ControllerButton.None,
        },
        PointerLookConfig = FpsInputConfig.Standard.PointerLookConfig with
        {
            HorizontalRadiansPerUnit = tuning.PointerRadiansPerUnit,
            VerticalRadiansPerUnit = tuning.PointerRadiansPerUnit,
        },
        FieldOfViewDegrees = tuning.FieldOfViewDegrees,
        CrouchSwitching = PlayerActionSwitching.Switch,
        Sets = afoot,
    };

    /// <summary>The middle of the capsule.</summary>
    internal Vector3 Position { get; private set; }
    internal Vector3 Feet => Position - Vector3.UnitY * (Size.Height / 2);
    internal Vector3 Eyes => view.EyesFromCentre(Position, Size, motion.Stance);
    internal Gaze Gaze => view.GazeAt(Eyes);
    internal bool Grounded => motion.Grounded;

    /// <summary>Whether they swam in the last step.</summary>
    internal bool Swims { get; private set; }
    /// <summary>The steepest slope it can stand on, in radians.</summary>
    internal float Steepest => (float)walking.Surface.MaximumSlopeRadians;
    internal LookState Looks => view.Look;
    internal bool Crouched => motion.Stance == CharacterStance.Crouched;

    /// <summary>The shared on-foot movement policy, sprint stamina pool, swimming policy, bounded penetration recovery, first-person view and the facts of the last resolved step.</summary>
    internal OnFoot OnFoot => onFoot;
    internal SprintStamina Stamina => stamina;
    internal InWater InWater => inWater;
    internal BodyRecovery Recovery => recovery;
    internal FirstPersonView View => view;
    internal FpsInput Input => input;
    internal ViewOffset VisualOffset { get; set; }
    internal MoveStep LastStep { get; private set; }
    internal SwimStep LastSwim { get; private set; }
    internal RecoveryResult? LastRecovery { get; private set; }
    internal bool StandWaits => onFoot.StandWaits;

    /// <summary>The room the body takes as it is now, and what it takes upright.</summary>
    internal BodySize Size => new(tuning.Radius, Crouched ? tuning.CrouchedHeight : tuning.Height);
    internal BodySize Upright => new(tuning.Radius, tuning.Height);

    /// <summary>Whether it was asked to crouch or stand up, and is about to. Waiting for headroom under a low roof does not keep the world running.</summary>
    internal bool Bending => onFoot.AboutTo;

    /// <summary>Whether something was asked of the body that begins at its next step: a jump, a crouch or standing up.</summary>
    internal bool AboutTo => jumpPending || onFoot.AboutTo;

    /// <summary>Whether the body has yet to come to rest across the floor. A swimmer whom only the waves move is at rest.</summary>
    internal bool Moving => Across(motion.ControlledVelocity) || !Swims && Across(motion.ExternalVelocity);

    /// <summary>Everything there is to the body and the view, to the last digit.</summary>
    internal string Everything => $"{Position} {motion.ControlledVelocity} {motion.ExternalVelocity} {motion.Grounded} {motion.Stance} {onFoot.WantsCrouch} {jumpPending} {Looks.YawRadians:R} {Looks.PitchRadians:R}";

    /// <summary>Whether it is off the floor, or about to leave it for a jump that was asked for. Stuck between steep faces it hangs still, and can jump from there.</summary>
    internal bool InTheAir => jumpPending || !motion.Grounded && !motion.Wedged && !Swims;
    internal float YawDegrees => view.YawDegrees;
    internal float PitchDegrees => view.PitchDegrees;

    /// <summary>Which way the player looks, one metre long.</summary>
    internal Vector3 Forward => view.Forward;

    /// <summary>
    /// What helps them keep the view on something, or null: given how far they turned it, to the right and up in radians, how long
    /// the update is and whether they walk, it says how far the view turns.
    /// </summary>
    internal Func<Vector2, float, bool, Vector2>? Helped { get; set; }

    /// <summary>
    /// Takes in what the player did and turns the view. Call it at every update, whether or not the world steps. An update can come in
    /// several pieces, and then its time, for which a stick turns the view, belongs to the last.
    /// </summary>
    internal FpsInputFrame ReadInput(ReadOnlySpan<ProductInputEvent> events, float hostSeconds)
    {
        FpsInputFrame frame = input.Consume(events, hostSeconds);
        view.ApplyLook(input, in frame, hostSeconds, Helped, frame.Movement != Vector2.Zero);
        return frame;
    }

    /// <summary>
    /// Turns the view from an already-consumed <see cref="StickFrame"/>, keeping mouse deltas free of stick curves,
    /// stick fine-aim slowdown and stick aiming help while honouring focus suppression.
    /// </summary>
    internal void ApplyLook(in StickFrame frame, float hostSeconds) =>
        view.ApplyLook(input, in frame, hostSeconds, Helped, frame.WorldMovement != Vector2.Zero);

    /// <summary>One admitted step of the body, in the water that it swims in and that takes it along, if any.</summary>
    internal void Step(FpsInputFrame frame, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles = default,
        (CharacterMovementRequest Swims, Vector3 Carries) water = default, SurfaceGrip grip = default,
        Vector3 shove = default, Vector3 impulse = default, WalkGround? ground = null, string place = "",
        bool collidersPending = false, ulong groundRevision = 0, WaterFact waterFact = default, float? verticalIntent = null,
        Func<Spot, Vector3>? toScene = null, Func<Vector3, Spot>? toSpot = null,
        ReadOnlyMemory<ClosedVolume> closedVolumes = default)
    {
        bool useInWater = waterFact.Present || inWater.Swimming;
        SwimPlan swimPlan = default;
        CharacterMovementRequest movement;
        Vector3 carries;
        CharacterMotion before;

        if (useInWater)
        {
            float vertical = verticalIntent ?? ((frame.JumpHeld ? 1f : 0f) - (frame.CrouchHeld ? 1f : 0f));
            swimPlan = inWater.Prepare(waterFact, Feet, Size, vertical, seconds, motion);
            Swims = swimPlan.Swimming;
            before = swimPlan.Motion;
            movement = swimPlan.Movement;
            carries = swimPlan.Swimming ? swimPlan.Carries : water.Carries;
        }
        else
        {
            bool swam = Swims;
            Swims = water.Swims.Mode == CharacterMovementMode.Swimming;
            // What the last wave gave is theirs, and they lose it as they come to stand.
            if (swam && !Swims) motion = motion with { ControlledVelocity = motion.ControlledVelocity + motion.ExternalVelocity, ExternalVelocity = Vector3.Zero };
            before = motion;
            movement = water.Swims;
            carries = water.Carries;
            if (inWater.CurrentExposure > 0f) inWater.Prepare(WaterFact.Dry, Feet, Size, 0f, seconds, before);
        }

        bool canSprintNow = !Swims && !Crouched && !onFoot.WantsCrouch && stamina.CanSprint;
        if (canSprintNow)
        {
            if (frame.SprintHeld || manualSprint) onFoot.Sprint(true);
            else if (!onFoot.SprintSwitched) onFoot.Sprint(false);
        }
        else
        {
            onFoot.Sprint(false);
        }

        MovePlan plan = onFoot.Prepare(walking, before, frame.Movement, grip, seconds, shove, impulse, aside: Swims);
        Vector3 externalVelocity = Swims || plan.ExternalVelocity == Vector3.Zero ? carries : plan.ExternalVelocity + carries;
        CharacterStepReceipt moved;
        try
        {
            moved = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(session, Position, before, default,
                obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(movement, plan.Wish, Looks.YawRadians, jumpPending, frame.JumpHeld, plan.CrouchRequested,
                    externalVelocity, plan.ExternalImpulse, seconds, ++commandSequence)));
        }
        catch (EngineCallException failure) when (ground is not null && BodyRecovery.IsUnresolvedPenetration(failure))
        {
            Vector3 offset = originOffset;
            Func<Spot, Vector3> spotToScene = toScene ?? (s => s.Feet + offset);
            Func<Vector3, Spot> sceneToSpot = toSpot ?? (v => new Spot(place, v - offset, Looks.YawRadians));
            Spot current = sceneToSpot(Feet);
            RecoveryResult result = recovery.Recover(ground, current, before, Size, walking.Shape.ContactSkin,
                spotToScene, sceneToSpot,
                obstacles, collidersPending, failure, seconds, groundRevision, closedVolumes);
            LastRecovery = result;
            if (result.Moved && result.Spot is Spot recovered)
            {
                motion = result.Motion;
                Position = spotToScene(recovered) + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
                jumpPending = false;
                view.Cut();
            }
            return;
        }
        jumpPending = false;
        LastRecovery = null;
        LastStep = onFoot.Settle(plan, before, moved, seconds);
        stamina.Tick(LastStep.Sprinting, seconds);
        Position = moved.Transform.Translation;
        motion = LastStep.Motion;
        view.Advance(seconds);
        if (useInWater)
        {
            LastSwim = inWater.Settle(swimPlan, moved, LastStep.Body);
            Swims = LastSwim.Swimming;
        }
        else
        {
            LastSwim = default;
        }
        if (ground is not null)
        {
            Spot healthy = toSpot is not null ? toSpot(Feet) : new Spot(place, Feet - originOffset, Looks.YawRadians);
            recovery.NoteHealthy(healthy, Size, motion.Stance, motion.Grounded, !collidersPending);
        }
    }

    /// <summary>The scene's origin has moved. The body goes on as it went, and the view doesn't glide after it.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        (Position, motion) = (Position + by, motion.Rebased(by));
        originOffset += by;
        onFoot.MoveOrigin(by);
        inWater.MoveOrigin(by);
        view.MoveOrigin();
    }

    /// <summary>
    /// Sets the body down at rest with its feet here. Yaw 0 faces -Z. A jump, a crouch or standing up that was asked for and hasn't
    /// begun lapses, for whether there is room for it was asked where they were.
    /// </summary>
    /// <param name="feet">Where its feet are.</param>
    /// <param name="yawDegrees">Which way it faces.</param>
    /// <param name="onFloor">Whether they are known to be on the floor. Otherwise it falls the last little way.</param>
    /// <param name="crouched">Whether it is crouched. Null is as it is now.</param>
    /// <param name="standWaits">Whether a crouched body is waiting for headroom to stand up.</param>
    internal void Place(Vector3 feet, float yawDegrees, bool onFloor = false, bool? crouched = null, bool standWaits = false)
    {
        CharacterStance stance = crouched ?? Crouched ? CharacterStance.Crouched : CharacterStance.Standing;
        motion = motion with { Stance = stance };
        Position = feet + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
        motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, onFloor, stance, 0, 0, 0, false, 0,
            Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, Position.Y, Position.Y, 0, 0);
        view.Place(new LookState(yawDegrees * MathF.PI / 180, 0));
        onFoot.Place(stance, standWaits);
        stamina.Load(new SprintStaminaState(stamina.Maximum, stamina.Maximum));
        inWater.Place();
        LastSwim = default;
        recovery.Invalidate();
        LastRecovery = null;
        ReleaseInput();
        Swims = false;
    }

    internal OnFootState ReadOnFoot() => onFoot.Read();
    internal WaterSaveState ReadWater() => inWater.Read();
    internal void RestoreWater(WaterSaveState state)
    {
        inWater.Restore(state);
        Swims = inWater.Swimming;
    }
    internal RecoveryState ReadRecovery() => recovery.Read();
    internal void RestoreRecovery(RecoveryState state) => recovery.Restore(state);

    internal void RestoreOnFoot(OnFootState state)
    {
        onFoot.Restore(state);
        if (motion.Stance != state.Stance)
        {
            Vector3 feet = Feet;
            motion = motion with { Stance = state.Stance };
            Position = feet + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
        }
    }

    internal void LookBy(double yawDegrees, double pitchDegrees) =>
        view.LookBy(yawDegrees, pitchDegrees, input.Config.PointerLookConfig);

    /// <summary>Turns the view to a point.</summary>
    internal void LookAt(Vector3 point) =>
        view.LookAt(Eyes, point, input.Config.PointerLookConfig);

    /// <summary>Has the body jump at the next step. Whether it may is asked before, in the one list of actions.</summary>
    internal void Jump() => jumpPending = true;

    /// <summary>Has the body crouch or stand up at the next step, with its feet where they are. Whether there is room to is asked before.</summary>
    internal void Crouch(bool down, bool fromHold = false) => onFoot.Crouch(down, fromHold);

    /// <summary>Flips crouch as a switch.</summary>
    internal void ToggleCrouch(bool waitIfBlocked = false) => onFoot.ToggleCrouch(waitIfBlocked);

    /// <summary>Sets held running on or off, or flips switched running.</summary>
    internal void Sprint(bool on)
    {
        manualSprint = on;
        onFoot.Sprint(on);
    }
    internal void ToggleSprint() => onFoot.ToggleSprint();

    /// <summary>Forgets held keys, and what was asked of the body but hasn't begun, so nothing stays pressed across a pause or a restart.</summary>
    internal void ReleaseInput()
    {
        LetGoOfSticks();
        input.Controls.DropAll();
        jumpPending = false;
        manualSprint = false;
        onFoot.ReleaseInput();
    }

    /// <summary>
    /// Forgets where the sticks are, because they belong to something else for a while: they walk on once they push one anew. A jump
    /// that was asked for still comes. Of the keys the Engine says itself which are held no longer (<see cref="PlayerControls.Live"/>).
    /// </summary>
    internal void LetGoOfSticks() => input.Physical.Clear();

    /// <summary>
    /// Places the camera at the eyes, or where a view is that flies about without the body. Such a view moves on real time and at every
    /// update, and so it is shown as it is, while the body moves with the world's steps and glides from one to the next.
    /// </summary>
    internal void Publish(double worldSeconds, FlyingView? flying = null, in ViewClearance clearance = default, bool worldHeld = false)
    {
        engine.CameraView.UpdateCameraSample(view.Sample(camera, Eyes, input, worldSeconds, flying, VisualOffset, clearance, worldHeld));
    }

    /// <summary>Places the camera at a scene-owned pose (such as an overhead tactical view), cutting cleanly with no interpolation.</summary>
    internal void PublishPose(double worldSeconds, in CameraPose pose, float farPlane)
    {
        ViewLens lens = view.Lens(input);
        CameraDescriptor descriptor = new(
            pose,
            CameraBasisMode.Derived,
            default,
            new CameraProjection(CameraProjectionKind.Perspective, lens.WorldFovDegrees, 0, view.Tuning.NearPlane, farPlane),
            new CameraViewport(0, 0, 1, 1),
            lens.HandFovDegrees);
        engine.CameraView.UpdateCameraSample(new CameraSampleRequest(camera, descriptor, worldSeconds, 0d, CameraInterpolation.Latest, 1));
    }

    public void Dispose() => camera.Dispose();

    /// <summary>A centimetre in a second or less is what is left over from sums, and not movement.</summary>
    private static bool Across(Vector3 velocity) => new Vector2(velocity.X, velocity.Z).LengthSquared() > .0001f;
}
