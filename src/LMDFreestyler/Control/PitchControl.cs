using HarmonyLib;
using Il2CppMegagon.Downhill.Cameras;
using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using LMDFreestyler.Tricks;
using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>Weight shift on the ground and rotation in the air, written over the game's physics step right after it runs. In the air
/// AirSpin owns the bike from the first pull until it is slow and near level. On the ground the shift is an offset on the
/// game's pitch, tilted around the wheel that stays down, so the game keeps following the terrain.</summary>
internal static partial class PitchControl
{
    // Near the centre of mass. A flip around the origin, which sits on the ground, would swing the bike like a pendulum.
    private static readonly Vector3 Pivot = new(0f, 0.9f, -0.08f);

    private const float NoOffset = 0.00001f; // m², too small to see
    private const float PivotFade = 0.06f; // s; a landing shouldn't pop the bike sideways

    private static readonly AirSpin Spin = new();
    private static readonly GroundLean Lean = new();
    private static readonly JumpCharge Charge = new();
    private static readonly LandingSettle Settle = new();

    private const float FadeShare = 0.35f;
    private const float TeleportDistance = 4f; // m per physics step. More than this is a respawn or warp, not riding
    private const float WheelUpAngle = 2f; // degrees, so a touch of the stick doesn't take LB + RB from LMD VR, tuned by feel

    private static readonly Breaker Breaker = new();

    // Everything one flight or one stretch of ground riding builds up. Reset() throws it all away at once.
    private struct Flight
    {
        public bool Spinning;
        public bool Pivoting;
        public bool Holding;
        public bool Stopping;
        public bool RolledOff;
        public bool Popped;
        public bool GroundPrimed;
        public bool WasAirborne;
        public bool Tapped;

        // A nose landing the game's swing bounced back into the air. The settle carries on in the air, on screen only.
        public bool SwungOff;

        public float Shift; // degrees, negative is nose up
        public float Roll;
        public float RollVelocity;
        public float RollOffLeft;
        public float Contact;
        public float LastSpeed;
        public float LastAirVerticalSpeed;
        public float LastAirRate;
        public float GroundRate;
        public float CarryShare;
        public float RearShift;
        public Vector3 ShownOffset;
        public Vector3 PivotOffset;
        public Vector3 PivotVelocity;
        public Vector3 Carried;
        public Vector3 CameraLag;
        public Vector3 CameraLagVelocity;
        public Vector3 RearHold;
        public Vector3 HeldBefore;
        public Vector3 HeldNow;

        // Every field starts at zero or false. No Quaternions here. Their default isn't identity.
        public static Flight Fresh() => default;
    }

    private static Flight _f;

    // Bike tuning, kept through a reset and refreshed at each take-off.
    private static float _airRate = 200f; // deg/s
    private static float _spinUp = 0.5f; // s
    private static float _popHeight = 0.55f; // m

    // Hand-offs between hooks within one frame.
    private static bool _liftHidden;
    private static Vector3 _shownAt;
    private static Quaternion _shownAs = Quaternion.identity;
    private static Vector3 _cameraHeldBy;

    // Run state and values carried from one step to the next. Each is written before it is read. Reset() leaves them alone.
    private static bool _resting;
    private static Vector3 _lastPosition;
    private static float _pitchBefore;
    private static float _holdPitch;
    private static float _travelPitch;
    private static float _lastGroundPitch;
    private static Quaternion _pose = Quaternion.identity;
    private static Quaternion _pivotReference = Quaternion.identity;
    private static float _fade = PivotFade;

    /// <summary>Ground weight shift applied now, degrees, negative is nose up.</summary>
    public static float Shift => _f.Shift;

    public static float Crouch => Charge.Crouch;

    /// <summary>A wheel is up on the ground or held up in the air, so LB + RB belongs to the rider and not to the camera chord.</summary>
    public static bool WheelUp => Mathf.Abs(Lean.Angle) > WheelUpAngle || _f.Holding;

    /// <summary>The mod has taken this flight from the game, from the first pull or a held wheelie until the next ground contact.</summary>
    public static bool Owned => _f.Pivoting || _f.Holding;

    /// <summary>The bike's pose this step without the ground lean, so a manual isn't judged as a bad landing.</summary>
    public static Quaternion Pose => _pose;

    public static string DebugState => FormattableString.Invariant(
        $"owned {Owned}, spinning {_f.Spinning}, holding {_f.Holding}, lean {Lean.Angle:0.0}, shift {_f.Shift:0.0}, settle {Settle.Offset:0.0}, roll {_f.Roll:0.0}, carry {_f.CarryShare:0.00}, pivot offset {_f.PivotOffset.magnitude * 100f:0} cm, shown offset {_f.ShownOffset.magnitude * 100f:0} cm");

    public static bool InControl { get; private set; } = true;

    public static Vector3 ShownPosition(BikeLocomotion bike) => GameState.Position(bike) + _f.ShownOffset;

    public static void Reset()
    {
        _f = Flight.Fresh();
        Lean.Reset();
        Settle.Reset();
        Charge.Reset();
        GameState.BlockSprint(null, false);
        GameState.SteerShare = 1f;
        GameState.Drives = true;
    }

    private static void Step(BikeLocomotion bike)
    {
        if (!Config.Enabled || !GameState.Riding)
        {
            Reset();
            return;
        }

        // Before the pause check. A break's cutscene also reads as a pause, and a flip must not carry on through it.
        if (GameState.Resting)
        {
            if (!_resting)
            {
                EndForRest(bike);
                TrickTracker.Reset();
            }

            _resting = true;
            Reset();
            return;
        }

        _resting = false;

        // The game holds the bike still under the pause menu, so a flip carries on from where it was.
        if (GameState.Paused)
        {
            Charge.Reset();
            return;
        }

        // A restart or a warp. Whatever the mod was doing belongs to the old place.
        var position = GameState.Position(bike);
        if ((position - _lastPosition).sqrMagnitude > TeleportDistance * TeleportDistance)
        {
            Reset();
            TrickTracker.Reset();
        }

        _lastPosition = position;
        if (GameState.Crashed(bike))
        {
            KeepCrashPose(bike);
            Reset();
            return;
        }

        // The game holds the bike until the clock starts, so a preload would do nothing and a pop would throw it.
        InControl = GameState.ClockRunning;
        if (!InControl)
        {
            Reset();
            return;
        }

        // On the ground the stick only shifts weight with LB held. A thumb resting low isn't a wheelie.
        if (GameState.Airborne(bike))
        {
            Air(bike, StickInput.Stick);
        }
        else
        {
            Ground(bike, StickInput.Lean ? StickInput.Stick.y : 0f);
        }
    }

    // The offset goes into the game's position once, so the ragdoll starts from the pose on screen and not below the ground.
    private static void KeepCrashPose(BikeLocomotion bike)
    {
        if (_f.Shift == 0f && _f.PivotOffset == Vector3.zero && _f.RearHold == Vector3.zero)
        {
            return;
        }

        var position = GameState.Position(bike) + _f.PivotOffset + _f.RearHold + BikeUp(bike) * TiltLift(bike, _f.Shift);
        GameState.SetPosition(bike, position);
        var body = GameState.Body(bike);
        body.MovePosition(position);
        body.MoveRotation(GameRotation(GameState.Heading(bike), GameState.Pitch(bike) + _f.Shift) * Quaternion.Euler(0f, 0f, _f.Roll));
    }

    // The game restores the pitch in its field when the break ends, so leave the slope's pitch there, not the flight's.
    private static void EndForRest(BikeLocomotion bike)
    {
        var pitch = GameState.TrySlopePitch(bike, out var slope) ? slope : 0f;
        GameState.SetPitch(bike, pitch, 0f);
        var body = GameState.Body(bike);
        body.MoveRotation(GameRotation(GameState.Heading(bike), pitch));
        body.MovePosition(GameState.Position(bike));
    }

    // After the camera's script, which overwrites anything set earlier in the frame.
    [HarmonyPatch(typeof(PlayCamera), nameof(PlayCamera.LateUpdate))]
    private static class CameraStep
    {
        private static void Postfix()
        {
            if (Config.Enabled && !Breaker.Tripped)
            {
                HoldCamera();
            }
        }
    }

    [HarmonyPatch(typeof(BikeLocomotion), nameof(BikeLocomotion.FixedUpdate))]
    private static class PhysicsStep
    {
        private static void Prefix(BikeLocomotion __instance)
        {
            if (Config.Enabled && !Breaker.Tripped)
            {
                _pitchBefore = GameState.Pitch(__instance);
                HideLift(__instance);
            }
        }

        private static void Postfix(BikeLocomotion __instance)
        {
            CrashLog.Track(__instance);
            try
            {
                AfterGame(__instance);
            }
            finally
            {
                CrashLog.Record(__instance);
            }
        }

        private static void AfterGame(BikeLocomotion __instance)
        {
            if (!Config.Enabled || Breaker.Tripped)
            {
                return;
            }

            try
            {
                ShowLift(__instance);
                GameState.ReadGround(__instance, Time.fixedDeltaTime);
                Step(__instance);
                _f.HeldBefore = _f.HeldNow;
                _f.HeldNow = _f.PivotOffset + _f.RearHold + _f.CameraLag;
                if (!GameState.Riding || GameState.Resting)
                {
                    TrickTracker.Reset();
                }
                else if (!GameState.Paused)
                {
                    TrickTracker.Step(__instance);
                }
            }
            catch (Exception e)
            {
                TurnOff(e);
            }
        }
    }

    private static void TurnOff(Exception e)
    {
        GameState.BlockSprint(null, false);
        GameState.SteerShare = 1f;
        GameState.Drives = true;
        Breaker.Trip("pitch control", e);
    }
}
