using HarmonyLib;
using Il2Cpp;
using Il2CppMegagon.Downhill;
using Il2CppMegagon.Downhill.Config;
using Il2CppMegagon.Downhill.Managers;
using Il2CppMegagon.Downhill.Modifier;
using Il2CppMegagon.Downhill.Tracks;
using Il2CppMegagon.Downhill.Vehicle;
using Il2CppMegagon.Downhill.Vehicle.Animation;
using Il2CppMegagon.Downhill.Vehicle.Configuration;
using Il2CppMegagon.Downhill.Vehicle.Controller;
using Il2CppRewired;
using UnityEngine;

namespace LMDFreestyler.Game;

/// <summary>The game's state, with the obfuscated interop names mapped once here. The bike's rigidbody is kinematic and FixedUpdate
/// integrates position, heading and pitch itself, so pitch is driven through those fields.</summary>
internal static class GameState
{
    /// <summary>VehicleConfiguration "Bike_G", the Daily Rides' Super Bike.</summary>
    public const int SuperBikeVehicleId = 7000;

    private const int RidingState = 100;
    private const float SlopeRayStart = 2f;
    private const float SlopeRayLength = 6f;
    private const float WideCastRadius = 0.8f;
    private const float BodyRayStart = 4f;
    private const float BodyRayLength = 10f;

    // s between searches for resting places. The search walks every object. The gap doubles on a level that has none.
    private const float RestLookGap = 2f;
    private const float RestLookGapMost = 64f;

    private const int AccelerationAxisAction = 3;
    private const int AccelerateAction = 40;
    private const int BrakeAction = 41;

    private static BikeLocomotion _bike;
    private static BikeLocomotion _sprintBlocked;
    private static float _boostFactor;
    private static float _boostInverseFactor;
    private static bool _pedalsFailed;
    private static Transform _wrapper;
    private static TrackHiddenLocation[] _restPlaces;
    private static float _lookForRestAt;
    private static float _restLookGap = RestLookGap;
    private static bool _firstInputDue;

    public static BikeLocomotion Bike
    {
        get
        {
            if (_bike == null)
            {
                var go = GameObject.Find("Bike(Clone)");
                _bike = go == null ? null : go.GetComponent<BikeLocomotion>();
                _restPlaces = null;
                _restLookGap = RestLookGap;
            }

            return _bike;
        }
    }

    /// <summary>GameStateManager's state is 10 in the menu and 100 while riding.</summary>
    public static bool Riding
    {
        get
        {
            try
            {
                return (int)GameStateManager.prop_EnumNPublicSealedva5vUnique_0 == RidingState;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Set by LMD Drone through reflection while it flies. The bike stands still and the pad is the drone's, so it counts as a pause.</summary>
    public static bool SetAside { get; set; }

    /// <summary>The game's pause leaves Time.timeScale alone. Any active child of the UI's "Wrapper" counts except those up while riding.</summary>
    public static bool Paused
    {
        get
        {
            if (SetAside)
            {
                return true;
            }

            if (_wrapper == null)
            {
                var found = GameObject.Find("Wrapper");
                if (found == null)
                {
                    return false;
                }

                _wrapper = found.transform;
            }

            for (var i = 0; i < _wrapper.childCount; i++)
            {
                var child = _wrapper.GetChild(i).gameObject;
                if (child.activeSelf && !child.name.StartsWith("BlackBorder") && !child.name.StartsWith("SplashScreen") && !child.name.StartsWith("PlayScreen") && !child.name.StartsWith("ResultScreen"))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>TrackHiddenLocation.field_Private_Boolean_0, on from "Take a break" until the rider is back on the bike.</summary>
    public static bool Resting
    {
        get
        {
            if (_restPlaces == null || (_restPlaces.Length == 0 && Time.unscaledTime > _lookForRestAt) || _restPlaces.Any(r => r == null))
            {
                _restPlaces = Resources.FindObjectsOfTypeAll<TrackHiddenLocation>().Where(r => r.gameObject.scene.IsValid()).ToArray();
                _lookForRestAt = Time.unscaledTime + _restLookGap;
                _restLookGap = Mathf.Min(_restLookGap * 2f, RestLookGapMost);
            }

            return _restPlaces.Any(r => r.field_Private_Boolean_0);
        }
    }

    /// <summary>PlayManager.field_Private_Boolean_0, plus InputMethod.field_Private_Boolean_3 because a checkpoint restart leaves the
    /// first on with the clock at zero. True when unreadable.</summary>
    public static bool ClockRunning
    {
        get
        {
            try
            {
                var input = Il2CppMegagon.Downhill.InputManager.prop_InputMethod_0;
                if (input != null && input.field_Private_Boolean_3)
                {
                    return false;
                }

                var play = Manager<PlayManager>.prop_T_0;
                return play == null || play.field_Private_Boolean_0;
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>InputMethod.field_Private_Boolean_3, on while the game waits for the run's first input to start the clock.</summary>
    public static bool WaitingForFirstInput
    {
        get
        {
            try
            {
                var input = Il2CppMegagon.Downhill.InputManager.prop_InputMethod_0;
                return input != null && input.field_Private_Boolean_3;
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool JumpCounts
    {
        get
        {
            var bike = Riding ? Bike : null;
            if (bike == null || Crashed(bike) || Paused || Resting)
            {
                _firstInputDue = false;
                return false;
            }

            // The wait ends on a frame and the clock starts on the next physics step, so the press that ended it must survive the gap.
            var play = Manager<PlayManager>.prop_T_0;
            var running = play == null || play.field_Private_Boolean_0;
            _firstInputDue = !running && (_firstInputDue || WaitingForFirstInput);
            return running || _firstInputDue;
        }
    }

    // Asked every frame while the game waits for the first input. True starts the clock with event 600 for presses it misses.
    [HarmonyPatch(typeof(Il2CppMegagon.Downhill.Input.InputMethod_AdaptiveSwitch), nameof(Il2CppMegagon.Downhill.Input.InputMethod_AdaptiveSwitch.prop_Boolean_4), MethodType.Getter)]
    private static class FirstInput
    {
        private static void Postfix(ref bool __result)
        {
            if (Config.Enabled && LMDFreestyler.Control.StickInput.JumpStartsRun)
            {
                __result = true;
            }
        }
    }

    /// <summary>field_Private_Boolean_1 is true from take-off to touchdown.</summary>
    public static bool Airborne(BikeLocomotion bike) => bike.field_Private_Boolean_1;

    /// <summary>field_Private_Boolean_2, or any reason in prop_CrashReason_0.</summary>
    public static bool Crashed(BikeLocomotion bike) => bike.field_Private_Boolean_2 || bike.prop_CrashReason_0 != CrashReason.NoCrash;

    /// <summary>field_Private_Single_5 is the heading in degrees, the Y of the bike's rotation.</summary>
    public static float Heading(BikeLocomotion bike) => bike.field_Private_Single_5;

    /// <summary>field_Private_Single_6 is the pitch in degrees, the X of the bike's rotation, positive nose down.</summary>
    public static float Pitch(BikeLocomotion bike) => bike.field_Private_Single_6;

    /// <summary>field_Private_Single_11 is the pitch velocity in deg/s that the game eases the pitch with.</summary>
    public static void SetPitch(BikeLocomotion bike, float pitch, float velocity)
    {
        bike.field_Private_Single_6 = pitch;
        bike.field_Private_Single_11 = velocity;
    }

    public static float PitchVelocity(BikeLocomotion bike) => bike.field_Private_Single_11;

    /// <summary>field_Private_Single_7 is the vertical speed in m/s, positive up.</summary>
    public static float VerticalSpeed(BikeLocomotion bike) => bike.field_Private_Single_7;

    /// <summary>Vertical speed alone may be flattened by the next step, so the position is lifted too, clear of the wheel rays' ground contact.</summary>
    public static void Pop(BikeLocomotion bike, float speed, float lift)
    {
        bike.field_Private_Single_7 = speed;
        bike.field_Private_Vector3_0 += Vector3.up * lift;
    }

    /// <summary>field_Private_Single_8 is the speed in m/s.</summary>
    public static float Speed(BikeLocomotion bike) => bike.field_Private_Single_8;

    /// <summary>Sets both sprint factors to 1. A sprint then rides at pedalling speed and the game's drag slows it.</summary>
    public static void BlockSprint(BikeLocomotion bike, bool block)
    {
        if (block && _sprintBlocked == null)
        {
            _sprintBlocked = bike;
            _boostFactor = bike.m_boostFactor;
            _boostInverseFactor = bike.m_boostInverseSpeedFactor;
            bike.m_boostFactor = 1f;
            bike.m_boostInverseSpeedFactor = 1f;
        }
        else if (!block && _sprintBlocked != null)
        {
            _sprintBlocked.m_boostFactor = _boostFactor;
            _sprintBlocked.m_boostInverseSpeedFactor = _boostInverseFactor;
            _sprintBlocked = null;
        }
    }

    // Method_Private_Void_3 reads this step's input first thing in FixedUpdate, afresh every step. Nothing to restore.
    [HarmonyPatch(typeof(BikeLocomotion), nameof(BikeLocomotion.Method_Private_Void_3))]
    private static class ReadInput
    {
        private static void Postfix(BikeLocomotion __instance)
        {
            // Steering by screen, LB + down for a wheelie would turn the bike around. While LB has the stick, only sideways steers, as on the classic scheme.
            if (Config.Enabled && LMDFreestyler.Control.StickInput.LeanOwnsSteering)
            {
                __instance.field_Private_Single_1 = LMDFreestyler.Control.StickInput.Stick.x;
            }

            __instance.field_Private_Single_1 *= SteerShare;
            if (!Drives && __instance.field_Private_Single_2 > 0f)
            {
                __instance.field_Private_Single_2 = 0f;
            }
        }
    }

    // Steering by screen, Update hands the animation the game's own steering, not the physics'. Given the same, the front wheel points where the bike turns.
    [HarmonyPatch(typeof(BikeAnimation), nameof(BikeAnimation.Method_Private_Void_Single_Single_Single_Boolean_0))]
    private static class ShownSteering
    {
        private static void Prefix(ref float __1)
        {
            if (Config.Enabled && LMDFreestyler.Control.StickInput.LeanOwnsSteering)
            {
                __1 = LMDFreestyler.Control.StickInput.Stick.x * SteerShare;
            }
        }
    }

    /// <summary>field_Private_Single_2 (0x174) is 0 coasting, 1 pedalling, above 1 sprinting. Off on a nose manual, where the drive wheel is up.</summary>
    public static bool Drives { get; set; } = true;

    /// <summary>Scales field_Private_Single_1 (0x170), the steering input from -1 to 1. A wheelie turns less than a bike on both wheels.</summary>
    public static float SteerShare { get; set; } = 1f;

    /// <summary>field_Private_Single_10 (0x1DC) is the yaw rate in deg/s that FixedUpdate turns the heading by.</summary>
    public static void SetYawRate(BikeLocomotion bike, float rate) => bike.field_Private_Single_10 = rate;

    public static float YawRate(BikeLocomotion bike) => bike.field_Private_Single_10;

    /// <summary>field_Private_Single_1 is this step's steering, -1 to 1, after SteerShare.</summary>
    public static float Steer(BikeLocomotion bike) => bike.field_Private_Single_1;

    /// <summary>Direction of the game's x/z velocity (0x1C0) in degrees like the heading. On the ground the heading is pulled back onto it.</summary>
    public static float VelocityHeading(BikeLocomotion bike)
    {
        var velocity = ValueTypePublicSealedSiObSiObSiObSiObObObUnique.Method_Public_Static_Vector2_ValueTypePublicSealedSiObSiObSiObSiObObObUnique_0(bike.field_Private_ValueTypePublicSealedSiObSiObSiObSiObObObUnique_1);
        return Mathf.Atan2(velocity.x, velocity.y) * Mathf.Rad2Deg;
    }

    /// <summary>field_Private_Single_20 is the front wheel's suspension load, above 0 on the ground.</summary>
    public static float FrontLoad(BikeLocomotion bike) => bike.field_Private_Single_20;

    /// <summary>field_Private_Single_21 is the rear wheel's.</summary>
    public static float RearLoad(BikeLocomotion bike) => bike.field_Private_Single_21;

    /// <summary>Rewired actions ACCELERATION_AXIS (3), ACCELERATE (40) and BRAKE (41) of player 0, given up for good after one failure.</summary>
    public static void TryPedals(BikeLocomotion bike, out float pedal, out float brake, out bool known)
    {
        pedal = 0f;
        brake = 0f;
        known = false;
        if (_pedalsFailed)
        {
            return;
        }

        try
        {
            if (!ReInput.isReady)
            {
                return;
            }

            var player = ReInput.players.GetPlayer(0);
            var axis = player.GetAxis(AccelerationAxisAction);
            pedal = Mathf.Max(axis, player.GetButton(AccelerateAction) ? 1f : 0f);
            brake = Mathf.Max(-axis, player.GetButton(BrakeAction) ? 1f : 0f);
            known = true;
        }
        catch (Exception e)
        {
            _pedalsFailed = true;
            Mod.Log.Warning("pedal input not readable, using the speed instead: " + e.Message);
        }
    }

    public static void SetHeading(BikeLocomotion bike, float heading) => bike.field_Private_Single_5 = heading;

    /// <summary>field_Private_Vector3_0, handed to the rigidbody every step.</summary>
    public static Vector3 Position(BikeLocomotion bike) => bike.field_Private_Vector3_0;

    public static void SetPosition(BikeLocomotion bike, Vector3 position) => bike.field_Private_Vector3_0 = position;

    /// <summary>field_Private_Rigidbody_0, the kinematic body on Bike(Clone) that shows the game's state.</summary>
    public static Rigidbody Body(BikeLocomotion bike) => bike.field_Private_Rigidbody_0;

    public static float HalfWheelbase(BikeLocomotion bike) =>
        Vector3.Distance(bike.m_wheelCenterTransformFront.position, bike.m_wheelCenterTransformRear.position) * 0.5f;

    public static float WheelCentreHeight(BikeLocomotion bike) => bike.m_wheelCenterTransformRear.localPosition.y;

    /// <summary>field_Private_Vector3_5 (0x2F8) is the front axle bone's place on the bars with the fork fully extended, (-0.6, 0, 0) on
    /// every bike. Method_Private_Void_4 uses it when the fork ray finds no ground and scales it by the hit otherwise.</summary>
    public static Vector3 ForkRest(BikeLocomotion bike) => bike.field_Private_Vector3_5;

    /// <summary>field_Private_Boolean_6 (0x2E8) and _7 (0x2E9) gate the two branches of Method_Private_Void_4 that move the fork and turn
    /// the swingarm. Both are off on Bike C, which is rigid (m_frontSuspension and m_rearSuspension are 0).</summary>
    public static bool ForkTravels(BikeLocomotion bike) => bike.field_Private_Boolean_6;

    public static bool SwingarmTravels(BikeLocomotion bike) => bike.field_Private_Boolean_7;

    /// <summary>Once per physics step, a plane through four ray hits around the bike, eased, with a wide cast at a ledge.</summary>
    public static void ReadGround(BikeLocomotion bike, float dt)
    {
        var turn = Quaternion.Euler(0f, Heading(bike), 0f);
        var along = turn * Vector3.forward * (HalfWheelbase(bike) * GroundPlane.BaselineShare);
        var across = turn * Vector3.right * GroundPlane.SideOffset;
        var position = Position(bike);
        var from = position + Vector3.up * SlopeRayStart;
        int mask = bike.m_groundLayerMask;
        for (var i = 0; i < 4; i++)
        {
            var offset = i == 0 ? along : i == 1 ? across : i == 2 ? -along : -across;
            GroundHits[i] = Physics.Raycast(from + offset, Vector3.down, out var hit, SlopeRayLength, mask);
            GroundPoints[i] = hit.point;
            GroundNormals[i] = hit.normal;
        }

        var source = GroundPlane.Normal(GroundPoints, GroundNormals, GroundHits, out var raw);
        if (source == null && Physics.SphereCast(from, WideCastRadius, Vector3.down, out var wide, SlopeRayLength, mask))
        {
            raw = wide.normal;
            source = "wide";
        }

        var stale = _groundSource == null || (position - _groundAt).sqrMagnitude > GroundPlane.Teleport * GroundPlane.Teleport;
        _groundAt = position;
        _groundSource = source;
        if (source != null)
        {
            _groundRaw = raw;
            _groundEased = stale ? raw : GroundPlane.Ease(_groundEased, raw, dt);
        }
    }

    private static readonly Vector3[] GroundPoints = new Vector3[4];
    private static readonly Vector3[] GroundNormals = new Vector3[4];
    private static readonly bool[] GroundHits = new bool[4];
    private static Vector3 _groundEased = Vector3.up;
    private static Vector3 _groundRaw = Vector3.up;
    private static Vector3 _groundAt;
    private static string _groundSource;

    /// <summary>The eased ground's pitch along the heading, positive downhill like the bike's. False when nothing was below this step.</summary>
    public static bool TrySlopePitch(BikeLocomotion bike, out float pitch)
    {
        pitch = _groundSource == null ? 0f : GroundPlane.Pitch(_groundEased, Heading(bike));
        return _groundSource != null;
    }

    public static bool TryGroundNormal(out Vector3 normal, out Vector3 raw, out string source)
    {
        normal = _groundEased;
        raw = _groundRaw;
        source = _groundSource;
        return source != null;
    }

    public static bool TryGroundHeight(BikeLocomotion bike, Vector3 point, out float height)
    {
        var from = new Vector3(point.x, Mathf.Max(point.y, Position(bike).y) + BodyRayStart, point.z);
        var hit = Physics.Raycast(from, Vector3.down, out var ground, BodyRayLength, bike.m_groundLayerMask);
        height = hit ? ground.point.y : 0f;
        return hit;
    }

    /// <summary>Method_Private_Void_CrashReason_0 is what FixedUpdate calls for every crash type.</summary>
    public static void Crash(BikeLocomotion bike)
    {
        CrashLog.Ours = true;
        try
        {
            bike.Method_Private_Void_CrashReason_0(CrashReason.LostControl);
        }
        finally
        {
            CrashLog.Ours = false;
        }
    }

    public static int ActiveVehicle =>
        ObjectPublicOb1SePl1BoInInSePlUnique.field_Private_Static_ObjectPublicOb1SePl1BoInInSePlUnique_0?
            .field_Private_Object1PublicStObBo1UIObBoObBoObUnique_1_PlayerProfileParameter_0?.field_Private_T_0?.prop?.vhl ?? 0;

    public static LocomotionParameter Parameters(BikeLocomotion bike) => bike.field_Private_LocomotionParameter_0;

    public static IEnumerable<VehicleConfiguration> Vehicles
    {
        get
        {
            var all = GameConfig.ActiveConfig?.vehicleDB?.m_allVehicleConfigurations;
            if (all == null)
            {
                yield break;
            }

            foreach (var bike in all)
            {
                if (bike != null)
                {
                    yield return bike;
                }
            }
        }
    }

    /// <summary>Better Flying Control's AirControlModifierEffect value (0.8) over the bike's m_rotateInAir (0.3), or 1 without the modifier.</summary>
    public static float AirControlRatio(BikeLocomotion bike)
    {
        var effects = Manager<ModifierManager>.prop_T_0?.field_Private_List_1_ModifierEffectBase_0;
        for (var i = 0; effects != null && i < effects.Count; i++)
        {
            var air = effects[i]?.TryCast<AirControlModifierEffect>();
            if (air != null && bike.m_rotateInAir > 0f)
            {
                return air.RotateInAir / bike.m_rotateInAir;
            }
        }

        return 1f;
    }

    /// <summary>Mirrored Mode's MapMirrorModifierEffect is in the ride.</summary>
    public static bool Mirrored
    {
        get
        {
            var effects = Manager<ModifierManager>.prop_T_0?.field_Private_List_1_ModifierEffectBase_0;
            for (var i = 0; effects != null && i < effects.Count; i++)
            {
                if (effects[i]?.TryCast<MapMirrorModifierEffect>() != null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The pad steers by screen direction, which the game calls Absolute: the bike heads where the stick points, so stick down turns it toward the camera.</summary>
    public static bool ScreenSteering
    {
        get
        {
            try
            {
                var input = Il2CppMegagon.Downhill.InputManager.prop_InputMethod_0?.TryCast<Il2CppMegagon.Downhill.Input.InputMethod_AdaptiveSwitch>();
                return input != null && input.field_Private_GamepadConfigurations_0 == Il2CppMegagon.Downhill.Input.Devices.GamepadConfigurations.Absolute;
            }
            catch
            {
                return false;
            }
        }
    }
}

/// <summary>The ground's plane from ray hits, kept apart from Unity so SelfCheck can feed it made-up ground. One facet's normal can be
/// 30 degrees off the trail you see, so the plane comes from where the hits are and not from their normals.</summary>
internal static class GroundPlane
{
    public const float BaselineShare = 1.5f; // wheelbases between front and rear rays; a rock shorter than the bike averages out
    public const float SideOffset = 0.5f;
    public const float SteepFace = 50f; // degrees from the other hits' normals. Further is a rock face or a wall
    public const float EaseSeconds = 0.1f;
    public const float Teleport = 3f; // m in one step, which can only be a respawn

    public static string Normal(Vector3[] points, Vector3[] normals, bool[] hit, out Vector3 normal)
    {
        var mean = Vector3.zero;
        for (var i = 0; i < points.Length; i++)
        {
            mean += hit[i] ? normals[i] : Vector3.zero;
        }

        normal = Vector3.up;
        var kept = 0;
        var sum = Vector3.zero;
        var plane = Vector3.zero;
        var first = -1;
        var last = -1;
        for (var i = 0; i < points.Length; i++)
        {
            if (!hit[i] || Vector3.Angle(normals[i], mean) > SteepFace)
            {
                continue;
            }

            kept++;
            sum += normals[i];
            if (first < 0)
            {
                first = i;
            }
            else
            {
                plane += Vector3.Cross(points[last] - points[first], points[i] - points[first]);
            }

            last = i;
        }

        if (kept >= 3 && plane.sqrMagnitude > 1e-6f)
        {
            normal = (plane.y < 0f ? -plane : plane).normalized;
            return "plane";
        }

        if (kept == 0)
        {
            return null;
        }

        normal = sum.normalized;
        return "normals";
    }

    public static Vector3 Ease(Vector3 eased, Vector3 raw, float dt) => Vector3.Slerp(eased, raw, Smooth.Ease(dt, EaseSeconds));

    public static float Pitch(Vector3 normal, float heading) =>
        Mathf.Atan2(Vector3.Dot(normal, Quaternion.Euler(0f, heading, 0f) * Vector3.forward), normal.y) * Mathf.Rad2Deg;
}
