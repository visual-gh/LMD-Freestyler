using LMDFreestyler.Control;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

/// <summary>Spring layers over the animation that sell the weight, visual only. Arm IK solves after this, but legs have no IK, so they
/// are solved here to keep the feet on the pedals.</summary>
internal static class Rider
{
    private const float CrouchStiffness = 150f;
    private const float CrouchDamping = 20f;
    private const float LagStiffness = 60f;
    private const float LagDamping = 12f;
    private const float MaxLag = 15f;
    private const float MaxTurnChange = 1500f;

    private const float BikeSink = 0.07f; // m at full crouch
    private const float HipSink = 0.20f;
    private const float SpineBend = 16f;

    private const float ExtendSeconds = 0.12f;
    private const float TuckSeconds = 0.45f;
    private const float Extend = -0.35f;
    private const float Tuck = 0.35f;

    // With LB the hips go back for a wheelie and forward for a nose press, whether or not the bike answers yet.
    private const float ShiftReach = 0.24f; // m
    private const float ShiftForwardShare = 0.55f;
    private const float ShiftSink = 0.06f;
    private const float ShiftBend = 16f;
    private const float ShiftStiffness = 90f;
    private const float ShiftDamping = 15f;

    private static readonly Breaker Breaker = new();
    private static float _weightShift;
    private static float _weightShiftVelocity;
    private static float _crouch;
    private static float _crouchVelocity;
    private static float _popAge = float.MaxValue;
    private static Vector3 _lag;
    private static Vector3 _lagVelocity;
    private static Vector3 _lastTurn;
    private static Vector3 _turnChange;
    private static Quaternion _lastRotation;
    private static bool _primed;

    /// <summary>A knock from below, as crouch speed in full crouches per second.</summary>
    public static void Kick(float speed) => _crouchVelocity += speed;

    public static void Pop() => _popAge = 0f;

    public static void LateUpdate()
    {
        if (Breaker.Tripped)
        {
            return;
        }

        try
        {
            Apply();
        }
        catch (Exception e)
        {
            Breaker.Trip("rider motion", e);
        }
    }

    public static void Reset()
    {
        BikeRig.Restore();
        AirPoseFilter.Reset();
        Suspension.Reset();
        _crouch = 0f;
        _crouchVelocity = 0f;
        _weightShift = 0f;
        _weightShiftVelocity = 0f;
        _popAge = float.MaxValue;
        _lag = Vector3.zero;
        _lagVelocity = Vector3.zero;
        _turnChange = Vector3.zero;
        _primed = false;
    }

    private static void Apply()
    {
        var bike = GameState.Riding ? GameState.Bike : null;
        if (bike == null || GameState.Crashed(bike) || GameState.Resting)
        {
            if (_primed)
            {
                Reset();
            }

            return;
        }

        if (!BikeRig.Find(bike))
        {
            return;
        }

        // The game's pause doesn't stop the clock. The springs hold still instead.
        var dt = GameState.Paused ? 0f : Mathf.Min(Time.deltaTime, 0.05f);
        var frame = bike.transform.rotation;
        Simulate(frame, dt);
        // From here every bone this moves carries what hangs on it. Unity placed lights, helmet and pack on the animation's pose.
        BikeRig.BeforePose();
        AirPoseFilter.Apply(Styles.Airborne, dt);
        var settled = !Styles.Airborne && GameState.FrontLoad(bike) > 0.9f && GameState.RearLoad(bike) > 0.9f && GameState.Speed(bike) < 0.5f;
        Suspension.Step(bike.transform, bike.m_groundLayerMask, GameState.WheelCentreHeight(bike), GameState.ForkRest(bike), GameState.ForkTravels(bike), GameState.SwingarmTravels(bike), Styles.Airborne, settled, dt);

        // Over a wheel with no travel to show, the frame turns about that axle instead, or the tyre would sink into the ground.
        var frontDrop = Suspension.FrontFixed ? 0f : _crouch * BikeSink + Suspension.FrontSink;
        var rearDrop = Suspension.RearFixed ? 0f : _crouch * BikeSink + Suspension.RearSink;
        var bikeDrop = frame * Vector3.down * ((frontDrop + rearDrop) * 0.5f);
        var hipDrop = frame * Vector3.down * (_crouch * HipSink);

        var legs = new[] { Limb.Leg("L"), Limb.Leg("R") };
        PitchOverWheels(frame, frontDrop - rearDrop);
        foreach (var leg in legs)
        {
            leg?.Note(bikeDrop);
        }

        Shift("cog_BindJNT", bikeDrop);
        Shift("wheel_back_axis_BindJNT", -bikeDrop);
        Shift("wheel_front_axis_BindJNT", -bikeDrop);
        var reach = _weightShift * (_weightShift > 0f ? ShiftForwardShare : 1f);
        Shift("spine_1_BindJNT", hipDrop + frame * (Vector3.forward * (reach * ShiftReach) + Vector3.down * (Mathf.Abs(_weightShift) * ShiftSink)));

        var bend = Vector3.right * (_crouch * SpineBend + reach * ShiftBend);
        Turn("spine_1_BindJNT", frame, bend + _lag * 0.4f);
        Turn("spine_3_BindJNT", frame, _lag * 0.3f);
        Turn("head_BindJNT", frame, -bend * 0.6f + _lag * 0.3f);

        foreach (var leg in legs)
        {
            leg?.Solve();
        }

        BikeRig.AfterPose();
        if (BikeRig.PoseBroken)
        {
            Breaker.WarnOnce($"rider pose not finite: crouch {_crouch} shift {_weightShift} lag {_lag} frame {frame} dt {dt}");
            Reset();
        }
    }

    private static void Simulate(Quaternion frame, float dt)
    {
        if (dt <= 0f)
        {
            return;
        }

        if (!_primed)
        {
            _lastRotation = frame;
            _lastTurn = Vector3.zero;
            _primed = true;
        }

        var target = PitchControl.Crouch;
        if (_popAge < TuckSeconds)
        {
            target = _popAge < ExtendSeconds ? Extend : Tuck;
            _popAge += dt;
        }

        (_crouch, _crouchVelocity) = Smooth.Spring(_crouch, _crouchVelocity, target, CrouchStiffness, CrouchDamping, dt);
        _crouch = Mathf.Clamp(_crouch, -1f, 1f);

        var shifting = StickInput.Lean && !Styles.Airborne && PitchControl.InControl ? StickInput.Stick.y : 0f;
        (_weightShift, _weightShiftVelocity) = Smooth.Spring(_weightShift, _weightShiftVelocity, shifting, ShiftStiffness, ShiftDamping, dt);

        // The rider lags changes in the bike's turning rather than the turning. A steady spin settles out.
        var turn = Smooth.TurnRate(_lastRotation, frame, dt);
        _lastRotation = frame;
        var change = Vector3.ClampMagnitude((turn - _lastTurn) / dt, MaxTurnChange);
        _lastTurn = turn;
        _turnChange = Vector3.Lerp(_turnChange, change, 0.3f);
        for (var i = 0; i < 3; i++)
        {
            var (value, speed) = Smooth.Spring(_lag[i], _lagVelocity[i], -_turnChange[i] / LagStiffness, LagStiffness, LagDamping, dt);
            _lag[i] = Mathf.Clamp(value, -MaxLag, MaxLag);
            _lagVelocity[i] = speed;
        }
    }

    private static void PitchOverWheels(Quaternion frame, float frontLower)
    {
        var cog = BikeRig.Bone("cog_BindJNT");
        var rear = BikeRig.Bone("wheel_back_axis_BindJNT");
        var front = BikeRig.Bone("wheel_front_axis_BindJNT");
        if (cog == null || rear == null || front == null || Mathf.Abs(frontLower) < 0.0005f)
        {
            return;
        }

        var rearAt = rear.position;
        var frontAt = front.position;
        var degrees = Mathf.Atan2(frontLower, Vector3.Distance(rearAt, frontAt)) * Mathf.Rad2Deg;
        BikeRig.Touch(cog);
        BikeRig.Touch(rear);
        BikeRig.Touch(front);
        cog.RotateAround((rearAt + frontAt) * 0.5f, frame * Vector3.right, degrees);
        rear.position = rearAt;
        front.position = frontAt;
    }

    private static void Shift(string name, Vector3 by)
    {
        var bone = BikeRig.Bone(name);
        if (bone != null)
        {
            BikeRig.Touch(bone);
            bone.position += by;
        }
    }

    private static void Turn(string name, Quaternion frame, Vector3 degrees)
    {
        var bone = BikeRig.Bone(name);
        if (bone != null)
        {
            BikeRig.Touch(bone);
            bone.rotation = frame * Quaternion.Euler(degrees) * Quaternion.Inverse(frame) * bone.rotation;
        }
    }
}
