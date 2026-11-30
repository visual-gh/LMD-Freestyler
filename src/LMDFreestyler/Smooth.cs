using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler;

/// <summary>Easing and spring maths shared by the bike and rider layers.</summary>
internal static class Smooth
{
    public static float Decay(float dt, float seconds) => Mathf.Exp(-dt / seconds);

    /// <summary>Share of the way to a target that an exponential ease covers in `dt`.</summary>
    public static float Ease(float dt, float seconds) => 1f - Decay(dt, seconds);

    /// <summary>Semi-implicit step. Stays stable on a slow frame.</summary>
    public static (float Value, float Speed) Spring(float value, float speed, float target, float stiffness, float damping, float dt)
    {
        speed += (stiffness * (target - value) - damping * speed) * dt;
        return (value + speed * dt, speed);
    }

    /// <summary>deg/s around the bike's axes. Zero when rounding defeats ToAngleAxis. A NaN in a spring never leaves.</summary>
    public static Vector3 TurnRate(Quaternion from, Quaternion to, float dt)
    {
        (Quaternion.Inverse(from) * to).ToAngleAxis(out var angle, out var axis);
        var rate = Mathf.DeltaAngle(0f, angle) / dt * axis;
        return BikeRig.Finite(rate) ? rate : Vector3.zero;
    }
}
