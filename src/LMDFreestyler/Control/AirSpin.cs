using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>The bike as a small rigid body in flight, kept apart from Unity so SelfCheck can fly it. Angular velocity is in the bike's
/// axes (x pitch, positive nose down) and the stick's axis is fixed to the bike, so a diagonal is a cork.</summary>
internal sealed class AirSpin
{
    private const float DragTime = 3f; // s, long so letting go doesn't stop a flip
    private const float OffAxisShare = 0.5f;

    // Below this angle from the start and this rate, a released bike swings back as a whip.
    private const float WhipAngle = 70f;
    private const float WhipRate = 200f;
    private const float WhipStiffness = 30f;
    private const float WhipDamping = 11f;

    private const float RampDeadband = 50f; // deg/s at the lip. Below this is just the trail's shape
    private const float RampShare = 0.6f;
    private const float LipPullShare = 0.45f;
    private const float MaxSeedShare = 0.75f;

    // Where the game's levelling may take the bike back. FreeFallPitch is the game's m_freeFallAngle.
    private const float FreeFallPitch = -15.9f;
    private const float HandbackPitch = 35f;
    private const float HandbackRoll = 8f;
    private const float HandbackRate = 40f;

    public Vector3 Omega { get; private set; }
    public Quaternion Rotation { get; private set; } = Quaternion.identity;
    private Quaternion _neutral = Quaternion.identity;
    private bool _committed;

    public static Vector3 CarriedYaw(Quaternion rotation, float yawRate) => Quaternion.Inverse(rotation) * new Vector3(0f, yawRate, 0f);

    public void Begin(Quaternion rotation, Vector3 omega)
    {
        Rotation = rotation;
        _neutral = rotation;
        Omega = omega;
        _committed = false;
    }

    /// <summary>With Spin Assist off a released spin stops in this share of its spin-up instead of freezing.</summary>
    public const float StopShare = 1f / 3f;

    /// <summary>Stick up is nose down. With keepSpinning (Spin Assist) a released spin carries on, and without it the bike stops.</summary>
    public void Step(float dt, Vector2 stick, float topRate, float spinUp, bool keepSpinning = true)
    {
        var input = new Vector3(stick.y, stick.x, 0f);
        var omega = Omega;
        var strength = input.magnitude;
        var stop = topRate / (spinUp * StopShare) * dt;

        _committed |= Quaternion.Angle(Rotation, _neutral) >= WhipAngle || omega.magnitude >= WhipRate;
        if (strength > 0f)
        {
            var axis = input / strength;
            var along = Vector3.Dot(omega, axis);
            var off = omega - axis * along;
            var torque = topRate / spinUp * strength * dt;
            var target = topRate * strength;

            // Past the stick's rate there is no torque, so only drag slows a kick from the lip, unless Spin Assist is off.
            if (along < target)
            {
                along = Mathf.Min(along + (!keepSpinning && along < 0f ? Mathf.Max(torque, stop) : torque), target);
            }
            else if (!keepSpinning)
            {
                along = Mathf.Max(along - stop, target);
            }

            omega = axis * along + Vector3.MoveTowards(off, Vector3.zero, keepSpinning ? torque * OffAxisShare : Mathf.Max(torque * OffAxisShare, stop));
        }
        else if (!_committed)
        {
            // Yaw and roll only. A spring on pitch would be a landing assist. The whip undoes a trick and never finishes one.
            (Quaternion.Inverse(Rotation) * _neutral).ToAngleAxis(out var angle, out var turn);
            var away = Mathf.DeltaAngle(0f, angle) * turn;
            omega.x = keepSpinning ? omega.x : Mathf.MoveTowards(omega.x, 0f, stop);
            omega.y += (WhipStiffness * away.y - WhipDamping * omega.y) * dt;
            omega.z += (WhipStiffness * away.z - WhipDamping * omega.z) * dt;
        }
        else if (!keepSpinning)
        {
            omega = Vector3.MoveTowards(omega, Vector3.zero, stop);
        }

        omega *= Smooth.Decay(dt, DragTime);
        Omega = omega;
        var rate = omega.magnitude;
        if (rate > 0f)
        {
            Rotation = Quaternion.Normalize(Rotation * Quaternion.AngleAxis(rate * dt, omega / rate));
        }
    }

    /// <summary>Only a pop seeds a spin, from the ramp's kick and a pull at the lip. Any other take-off starts from rest.</summary>
    public static float TakeoffSeed(bool popped, float rampRate, float stickY, float topRate)
    {
        if (!popped)
        {
            return 0f;
        }

        var ramp = Mathf.Abs(rampRate) < RampDeadband || (rampRate > 0f && stickY == 0f) ? 0f : rampRate * RampShare;
        var cap = topRate * MaxSeedShare;
        return Mathf.Clamp(ramp + stickY * topRate * LipPullShare, -cap, cap);
    }

    public static bool MayHandBack(float pitch, float roll, float rate, Vector2 stick) =>
        stick == Vector2.zero && rate < HandbackRate && Mathf.Abs(roll) < HandbackRoll && Mathf.Abs(Mathf.DeltaAngle(pitch, FreeFallPitch)) < HandbackPitch;

    // degrees of roll the other reading must save before the game's fields switch to it, to stop a cork near 90 from flickering. Tuned by feel
    private const float ReadingMargin = 30f;

    /// <summary>The game has no roll, so of the two readings (h, p, r) and (h + 180, 180 - p, r + 180) it gets the one with the smaller
    /// roll. Choosing by heading instead can land the game's bike upside down while the drawn one lands on its wheels.</summary>
    public static void Decompose(Quaternion rotation, float lastHeading, out float heading, out float pitch, out float roll)
    {
        var forward = rotation * Vector3.forward;
        var up = rotation * Vector3.up;
        var right = rotation * Vector3.right;
        if (Mathf.Abs(forward.y) > 0.999f)
        {
            var top = forward.y > 0f ? -up : up;
            heading = lastHeading + Mathf.DeltaAngle(lastHeading, Mathf.Atan2(top.x, top.z) * Mathf.Rad2Deg);
            pitch = forward.y > 0f ? -90f : 90f;
            roll = 0f;
            return;
        }

        var h = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        var p = Mathf.Asin(-forward.y) * Mathf.Rad2Deg;
        var r = Mathf.Atan2(right.y, up.y) * Mathf.Rad2Deg;
        var turned = Mathf.DeltaAngle(0f, r + 180f);
        var onFirst = Mathf.Abs(Mathf.DeltaAngle(lastHeading, h)) <= 90f;
        var first = onFirst ? Mathf.Abs(r) <= Mathf.Abs(turned) + ReadingMargin : Mathf.Abs(r) + ReadingMargin < Mathf.Abs(turned);
        if (first)
        {
            heading = lastHeading + Mathf.DeltaAngle(lastHeading, h);
            pitch = p;
            roll = r;
        }
        else
        {
            heading = lastHeading + Mathf.DeltaAngle(lastHeading, h + 180f);
            pitch = Mathf.DeltaAngle(0f, 180f - p);
            roll = turned;
        }
    }
}
