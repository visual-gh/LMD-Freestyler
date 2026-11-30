using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

/// <summary>Drawn suspension on landings, never the physics. The game compresses its wheel bones while the tyres are still in the
/// air and snaps them back on landing, so here each wheel hangs while clear, is pushed up by the ground, and sinks the frame on a hard landing.</summary>
internal static class Suspension
{
    private sealed class Wheel
    {
        public string Name;

        public float Shown; // m along its travel, more is further out
        public float Radius = -1f;
        public bool Calibrated;
        public float Gap;
        public bool Down;
        public float Sink;
        public float SinkSpeed;
    }

    public const float ExtendSpeed = 3.6f; // m/s, the fastest a hanging wheel extends
    public const float ImpactThreshold = 0.8f; // m/s the tyre closes on the ground before the frame sinks over it

    // Underdamped with one small overshoot, settled in about 0.3 s.
    public const float Omega = 22f;
    public const float Zeta = 0.6f;
    public const float SinkPerImpact = 0.015f;
    public const float MaxSink = 0.06f;

    public const float HoldSeconds = 0.5f;
    public const float FadeSeconds = 0.3f;

    public const float MinFlight = 0.08f; // s. Shorter flights are bumps left to the game
    private const float RadiusEase = 0.5f;

    private const float Contact = 0.005f;

    private static readonly Breaker Breaker = new();
    private static readonly Wheel[] Wheels ={ new() { Name = "wheel_back_axis_BindJNT" }, new() { Name = "wheel_front_axis_BindJNT" } };

    private static float _weight;
    private static float _air;
    private static float _sinceLanding = float.MaxValue;
    private static bool _primed;
    private static Transform _bike;

    public static float RearSink => Wheels[0].Sink;
    public static float FrontSink => Wheels[1].Sink;

    public static float NextWeight(float weight, float air, float sinceLanding, float dt) =>
        air >= MinFlight ? 1f : sinceLanding < HoldSeconds ? weight : Mathf.MoveTowards(weight, 0f, dt / FadeSeconds);

    public static (float Sink, float Speed) Spring(float sink, float speed, float dt)
    {
        speed += (-Omega * Omega * sink - 2f * Zeta * Omega * speed) * dt;
        return (Mathf.Clamp(sink + speed * dt, -MaxSink, MaxSink), speed);
    }

    /// <summary>Start speed for an impact. At ζ 0.6 the first sink is about half of speed / ω, so the kick is twice ω times the sink wanted.</summary>
    public static float Kick(float impact) => impact < ImpactThreshold ? 0f : Mathf.Min(SinkPerImpact * impact, MaxSink) * Omega * 2f;

    /// <summary>Once per frame. Settled means standing loaded on both wheels, the only time the game's tyre clearance is its radius.</summary>
    public static void Step(Transform bike, int groundMask, float defaultRadius, Vector3 forkRest, bool forkTravels, bool rearTravels, bool airborne, bool settled, float dt)
    {
        if (bike != _bike)
        {
            _bike = bike;
            _rigKnown = false;
            _tyreOnBars = false;
            _hubPlace = null;
            foreach (var wheel in Wheels)
            {
                wheel.Radius = -1f;
                wheel.Calibrated = false;
            }
        }

        try
        {
            _rigKnown = _rigKnown || FindRig(bike, defaultRadius);
        }
        catch (Exception e)
        {
            _rigKnown = true;
            Mod.Log.Warning("front wheel rig not read: " + e.Message);
        }

        _forkRest = forkRest;
        _forkTravels = forkTravels;
        _rearTravels = rearTravels;
        _mask = groundMask;
        _defaultRadius = defaultRadius;
        _settled = settled;
        _dt = dt;
        _stepFrame = Time.frameCount;
        _air = airborne ? _air + dt : 0f;
        if (airborne)
        {
            _sinceLanding = 0f;
        }
        else if (_sinceLanding < float.MaxValue)
        {
            _sinceLanding += dt;
        }

        _weight = NextWeight(_weight, _air, _sinceLanding, dt);
        foreach (var wheel in Wheels)
        {
            if (dt > 0f)
            {
                (wheel.Sink, wheel.SinkSpeed) = Spring(wheel.Sink, wheel.SinkSpeed, dt);
            }
        }
    }

    private static int _mask;
    private static float _defaultRadius;
    private static bool _settled;
    private static float _dt;
    private static int _stepFrame = -1;
    private static Vector3 _forkRest;
    private static bool _rigKnown;
    private static bool _tyreOnBars;
    private static bool _forkTravels = true;
    private static bool _rearTravels = true;

    public const float MaxOff = 0.1f; // m either way from the game's place, a wheel's real travel
    private const float LeastLift = 0.5f; // on ground steep to the travel, the lift is at most twice the sink

    private const float Nudge = 0.1f;

    private const float SagShare = 0.055f; // a fixed front hub's sag until the bike has stood still once

    private static Vector3? _hubPlace;

    /// <summary>The front wheel has no travel to show. Its tyre is skinned to the bars (the Super Bike) or the bike is rigid (Bike C).</summary>
    public static bool FrontFixed => _tyreOnBars || !_forkTravels;

    public static bool RearFixed => !_rearTravels;

    public static float Hang(float shown, float game, float dt) => game > shown ? Mathf.Min(game, shown + ExtendSpeed * dt) : shown;

    public static float Bound(float shown, float game, float most = float.MaxValue) => Mathf.Min(Mathf.Clamp(shown, game - MaxOff, game + MaxOff), most);

    // The Super Bike's front tyre follows the bars, not the axle bone. The mesh isn't readable, so the bone is nudged and the
    // mesh baked to see whether anything a tyre's radius below the axle came along.
    private static bool FindRig(Transform bike, float radius)
    {
        var axle = BikeRig.Bone("wheel_front_axis_BindJNT");
        var skin = bike.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.name == "mergedMesh");
        if (axle == null || skin == null || skin.sharedMesh == null)
        {
            return false;
        }

        var before = new Mesh();
        var after = new Mesh();
        var at = axle.position;
        var up = bike.up;
        skin.BakeMesh(before);
        axle.position = at + up * Nudge;
        skin.BakeMesh(after);
        axle.position = at;
        var was = before.vertices;
        var now = after.vertices;
        var tyre = false;
        for (var i = 0; i < was.Length && !tyre; i++)
        {
            tyre = (now[i] - was[i]).sqrMagnitude > Nudge * Nudge * 0.25f && Vector3.Dot(at - skin.transform.TransformPoint(was[i]), up) > radius * 0.75f;
        }

        UnityEngine.Object.Destroy(before);
        UnityEngine.Object.Destroy(after);
        _tyreOnBars = !tyre;
        if (_tyreOnBars)
        {
            Mod.Log.Msg("This bike's front tyre is fixed to the bars: its hub stays in the middle of it.");
        }

        return true;
    }

    // After the game's bike late update, which places the wheels. Each wheel moves only along its own travel and never more
    // than MaxOff from the game's place, so a wheel beside a rock face isn't thrown off it.
    private static void Place()
    {
        if (_stepFrame != Time.frameCount || _bike == null)
        {
            return;
        }

        var bike = BikeRig.Bone("root_BindJNT") ?? _bike;
        var dt = _dt;
        foreach (var wheel in Wheels)
        {
            var bone = BikeRig.Bone(wheel.Name);
            if (bone == null || bone.parent == null)
            {
                continue;
            }

            var front = wheel == Wheels[1];
            if (front && _tyreOnBars)
            {
                // The tyre is drawn around the hub where the game's fork holds it standing still. That place is learnt once and kept.
                if (_settled && dt > 0f)
                {
                    _hubPlace = _hubPlace == null ? bone.localPosition : Vector3.Lerp(_hubPlace.Value, bone.localPosition, dt / RadiusEase);
                }

                BikeRig.Touch(bone);
                bone.localPosition = _hubPlace ?? _forkRest * (1f - SagShare);
                wheel.Down = true;
                continue;
            }

            if (front ? !_forkTravels : !_rearTravels)
            {
                wheel.Down = true;
                continue;
            }

            var animated = bone.position;
            var from = front ? bone.parent.position : bike.position;
            var reach = front ? animated - bone.parent.position : -bike.up;
            var most = front ? bone.parent.TransformVector(_forkRest).magnitude : float.MaxValue;
            var outward = reach.normalized;
            var game = Vector3.Dot(animated - from, outward);

            var hit = Physics.Raycast(animated + Vector3.up, Vector3.down, out var ground, 3f, _mask);

            var normal = hit && ground.normal.y > 0.5f ? ground.normal : Vector3.up;
            float Clearance(Vector3 at) => hit ? Vector3.Dot(at - ground.point, normal) : float.MaxValue;

            if (wheel.Radius < 0f)
            {
                wheel.Radius = _defaultRadius;
            }

            if (!_primed || _weight <= 0f)
            {
                wheel.Shown = game;
                wheel.Down = true;
                if (hit && _settled && dt > 0f)
                {
                    wheel.Radius = wheel.Calibrated ? Mathf.Lerp(wheel.Radius, Clearance(animated), dt / RadiusEase) : Clearance(animated);
                    wheel.Calibrated = true;
                }

                continue;
            }

            // The wheel only hangs or extends, and only the ground pushes it in, so the frame comes down onto a planted tyre.
            var shown = Hang(wheel.Shown, game, dt);

            var sunk = wheel.Radius - Clearance(animated + outward * (shown - game));
            if (sunk > 0f)
            {
                shown -= sunk / Mathf.Max(Vector3.Dot(-outward, normal), LeastLift);
            }

            shown = Bound(shown, game, most);
            var at = animated + outward * (shown - game);
            var gap = Clearance(at) - wheel.Radius;

            if (!wheel.Down && gap <= Contact && dt > 0f)
            {
                wheel.SinkSpeed += Kick((wheel.Gap - gap) / dt);
            }

            wheel.Down = gap <= Contact;
            wheel.Gap = Mathf.Max(gap, 0f);
            wheel.Shown = shown;
            BikeRig.Touch(bone);
            bone.position = Vector3.Lerp(animated, at, _weight);
        }

        _primed = true;
        AttachRear();
    }

    // The rear disc, caliper and swingarm end are skinned to the swingarm, not the axle bone, so an axle moved alone leaves them
    // behind. The swingarm turns about its pivot until its end meets the axle, and the axle goes back to its rest place there.
    private static void AttachRear()
    {
        var arm = BikeRig.Bone("back_suspension_BindJNT");
        var axle = BikeRig.Bone("wheel_back_axis_BindJNT");
        var rest = BikeRig.RestPosition(axle);
        if (arm == null || axle == null || rest == null || axle.parent != arm)
        {
            return;
        }

        var pivot = arm.position;
        var side = (BikeRig.Bone("root_BindJNT") ?? _bike).right;
        var now = Vector3.ProjectOnPlane(arm.TransformPoint(rest.Value) - pivot, side);
        var wanted = Vector3.ProjectOnPlane(axle.position - pivot, side);
        var degrees = Vector3.SignedAngle(now, wanted, side);
        if (!float.IsFinite(degrees))
        {
            return;
        }

        BikeRig.Touch(arm);
        BikeRig.Touch(axle);
        arm.rotation = Quaternion.AngleAxis(degrees, side) * arm.rotation;
        axle.localPosition = rest.Value;
    }

    [HarmonyLib.HarmonyPatch(typeof(Il2CppMegagon.Downhill.Vehicle.Controller.BikeLocomotion), nameof(Il2CppMegagon.Downhill.Vehicle.Controller.BikeLocomotion.LateUpdate))]
    private static class AfterGameLateUpdate
    {
        private static void Postfix()
        {
            if (Breaker.Tripped)
            {
                return;
            }

            try
            {
                // Lights, helmet and pack hang on constraints Unity has already placed. They are carried along with the bones.
                BikeRig.BeforePose();
                Place();
                BikeRig.AfterPose();
            }
            catch (Exception e)
            {
                Breaker.Trip("landing suspension", e);
            }
        }
    }

    public static void Reset()
    {
        _weight = 0f;
        _air = 0f;
        _sinceLanding = float.MaxValue;
        _primed = false;
        foreach (var wheel in Wheels)
        {
            wheel.Sink = wheel.SinkSpeed = 0f;
            wheel.Down = true;
        }
    }
}
