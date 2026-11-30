using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Control;

internal static partial class PitchControl
{
    /// <summary>Share of the pivot offset moved into the game's position, none up high and all of it close to the ground where landings are judged.</summary>
    public static float CarryShare(float clearance, float fall = 0f)
    {
        // The band widens with the fall speed so it always takes about the same time to cross.
        var band = Mathf.Max(CarryFrom - CarryFull, Mathf.Max(fall, 0f) * CarryRamp);
        var t = Mathf.Clamp01((CarryFull + band - clearance) / band);
        return t * t * (3f - 2f * t);
    }

    private const float CarryFrom = 1f;
    private const float CarryFull = 0.25f;
    private const float CarryRamp = 0.45f; // s

    /// <summary>Rises at once, falls at CarryRelease per second, so the bike isn't thrown back up when the ground drops away.</summary>
    public static float StepShare(float share, float wanted, float dt) => wanted >= share ? wanted : Mathf.Max(wanted, share - CarryRelease * dt);

    private const float CarryRelease = 1.5f;

    /// <summary>Each carry move is kept off the camera, then let in over CameraCatchUp so it doesn't jolt.</summary>
    public static Vector3 FadeCameraLag(Vector3 lag, ref Vector3 velocity, float dt)
    {
        var next = Vector3.SmoothDamp(lag, Vector3.zero, ref velocity, CameraCatchUp, Mathf.Infinity, dt);
        if (next.sqrMagnitude < NoOffset)
        {
            velocity = Vector3.zero;
            return Vector3.zero;
        }

        return next;
    }

    private const float CameraCatchUp = 0.15f;

    // Rough height of the lower wheel in metres, which on a tipped bike is half a wheelbase times the tip below the origin.
    private static float Clearance(BikeLocomotion bike)
    {
        var at = GameState.Position(bike);
        var tipped = GameState.HalfWheelbase(bike) * Mathf.Abs(Mathf.Sin(GameState.Pitch(bike) * Mathf.Deg2Rad));
        return GameState.TryGroundHeight(bike, at - _f.Carried, out var ground) ? UncarriedClearance(at.y, _f.Carried.y, ground, tipped) : 100f;
    }

    /// <summary>Clearance of the game's flight without the carry. With the carry in, the share chases itself.</summary>
    public static float UncarriedClearance(float y, float carriedY, float ground, float tipped) => y - carriedY - ground - tipped;

    /// <summary>The camera follows the origin, which the pivot moves, so it is held off by the same offset for this frame's render.
    /// ReleaseCamera puts it back before the camera's script runs, so its smoothing never sees the difference.</summary>
    public static void HoldCamera()
    {
        var camera = Camera.main;
        // Interpolated between the last two steps like the body. Bike and camera agree on every frame.
        var held = Vector3.Lerp(_f.HeldBefore, _f.HeldNow, Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime));
        if (camera != null && held != Vector3.zero)
        {
            camera.transform.position -= held;
            _cameraHeldBy = held;
        }
    }

    public static void ReleaseCamera()
    {
        var camera = Camera.main;
        if (camera != null && _cameraHeldBy != Vector3.zero)
        {
            camera.transform.position += _cameraHeldBy;
        }

        _cameraHeldBy = Vector3.zero;
    }
}
