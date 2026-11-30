using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>Weight shift on the ground with momentum, kept apart from Unity so SelfCheck can ride it. Angle is positive nose up. A
/// lean only lifts a wheel with something behind it, pedalling or speed for the front and braking or speed for the rear.</summary>
internal sealed class GroundLean
{
    public const float TopSpeed = 15f; // m/s counted as top speed by the authority curves, tuned by feel

    private const float BalanceAngle = 30f;
    private const float ManualLimit = 45f;
    private const float NoseDownLimit = 15f;

    // The pull keeps its full strength up to BreakOutAngle so the break-out stays easy, then fades to PullFloor. Tuned by feel.
    private const float BreakOutAngle = 9f;
    private const float FadeEndAngle = 42f;
    private const float PullFloor = 0.1f;

    private const float RisingDamping = 5f;

    // Past the balance point the rider holds the bike with their arms. It grows with the square of the angle, so it tips, then settles.
    private const float OverSpring = 0.3f;

    private const float LimitSpring = 6f; // much stiffer; a full pull stops short of ManualLimit
    private const float PullTorque = 320f;
    private const float PushTorque = 180f;
    private const float PressTorque = 320f;
    private const float FrontWeight = 60f;
    private const float PressSpring = 20f;
    private const float Damping = 3f;
    private const float Bounce = 0.15f;
    private const float AgileWheelieSteer = 0.79f;
    private const float HeavyWheelieSteer = 0.62f;
    private const float WheelieSteerLift = 10f;

    // Stopped with no pedal the lifted wheel comes down by itself, as the rider's foot would. Tuned by feel.
    private const float StopHysteresis = 0.5f;
    private const float StopBrakeLead = 6.5f; // m/s per unit of brake. The wheel starts down before the bike stops
    private const float StopRate = 85f;
    private const float StopAccel = 500f;

    public float Angle { get; private set; }
    public float Velocity { get; private set; }

    /// <summary>Pedalling at low speed lifts easiest, where the rear wheel's torque is highest.</summary>
    public static float LiftAuthority(float speed01, float pedal)
    {
        var pedalling = Mathf.Lerp(1f, 0.6f, speed01);
        var coasting = Mathf.Min(pedalling * 0.75f, 0.05f + 2f * speed01);
        return Mathf.Lerp(coasting, pedalling, Mathf.Clamp01(pedal));
    }

    public static float PressAuthority(float speed01, float brake) =>
        Mathf.Max(Mathf.Clamp01(brake) * Mathf.Min(1f, 0.15f + 3f * speed01), Mathf.Clamp01((speed01 - 0.05f) * 1.8f));

    public const float NoseNoDrive = 3f; // degrees nose down. Past this the rear wheel is up and pedalling drives nothing

    public static bool Drives(float angle) => angle > -NoseNoDrive;

    /// <summary>The game sees a lifted bike as level, so a wheelie would otherwise steer at full rate.</summary>
    public static float SteerShare(float angle, float agility) =>
        Mathf.Lerp(1f, Mathf.Lerp(HeavyWheelieSteer, AgileWheelieSteer, Mathf.Clamp01(agility)), Mathf.Clamp01(angle / WheelieSteerLift));

    private static float PullShare(float angle) =>
        Mathf.Lerp(1f, PullFloor, Mathf.SmoothStep(0f, 1f, (angle - BreakOutAngle) / (FadeEndAngle - BreakOutAngle)));

    private static float OverBalance(float angle)
    {
        var past = Mathf.Max(angle - BalanceAngle, 0f);
        var over = Mathf.Max(angle - ManualLimit, 0f);
        return OverSpring * past * past + LimitSpring * over * over;
    }

    /// <summary>Below the stop speed with no pedal. Pedalling turns it off, which lets a wheelie start from standstill.</summary>
    public static bool Stopping(bool was, float speed, float pedal, float brake, float stopSpeed)
    {
        var below = stopSpeed + StopBrakeLead * Mathf.Clamp01(brake);
        return pedal <= 0f && (speed < below || (was && speed < below + StopHysteresis));
    }

    public void Seed(float angle, float velocity)
    {
        Angle = angle;
        Velocity = velocity;
    }

    private float StepStopped(float dt)
    {
        var angle = Angle;
        if (angle == 0f)
        {
            Velocity = 0f;
            return 0f;
        }

        var velocity = Mathf.MoveTowards(Velocity, -Mathf.Sign(angle) * StopRate, StopAccel * dt);
        var next = angle + velocity * dt;
        var down = Mathf.Sign(next) != Mathf.Sign(angle);
        Angle = down ? 0f : next;
        Velocity = down ? 0f : velocity;
        return down && angle > 0f ? -velocity : 0f;
    }

    /// <summary>One physics step. Returns how hard the lifted wheel came down in deg/s, or 0.</summary>
    public float Step(float dt, float stickY, float speed01, float pedal, float brake, bool stopped = false)
    {
        if (stopped)
        {
            return StepStopped(dt);
        }

        var pull = Mathf.Max(-stickY, 0f);
        var push = Mathf.Max(stickY, 0f);
        var angle = Angle;
        var velocity = Velocity;
        var damping = Damping;
        float accel;
        if (angle > 0f || (angle == 0f && pull > 0f))
        {
            var drive = pull * PullTorque * LiftAuthority(speed01, pedal) * PullShare(angle);
            accel = drive - FrontWeight * (1f - angle / BalanceAngle) - push * PushTorque - OverBalance(angle);
            if (velocity > 0f || angle > BalanceAngle)
            {
                damping = Mathf.Lerp(Damping, RisingDamping, Mathf.SmoothStep(0f, 1f, angle / BreakOutAngle));
            }
        }
        else
        {
            accel = -push * PressTorque * PressAuthority(speed01, brake) - PressSpring * angle;
        }

        velocity += (accel - damping * velocity) * dt;
        var next = angle + velocity * dt;
        var impact = 0f;
        if ((angle > 0f && next <= 0f) || (angle == 0f && next < 0f && push == 0f))
        {
            impact = -velocity;
            velocity = impact * Bounce;
            next = 0f;
        }
        else if (angle < 0f && next >= 0f)
        {
            velocity = 0f;
            next = 0f;
        }

        if (next <= -NoseDownLimit)
        {
            next = -NoseDownLimit;
            velocity = 0f;
        }

        Angle = next;
        Velocity = velocity;
        return impact;
    }

    public void Reset()
    {
        Angle = 0f;
        Velocity = 0f;
    }
}
