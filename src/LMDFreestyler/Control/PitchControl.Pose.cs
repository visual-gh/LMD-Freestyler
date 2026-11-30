using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Control;

internal static partial class PitchControl
{
    // A wheelie turns on its rear wheel, but the game turns the bike around its origin, half a wheelbase ahead. Shifting the
    // bike forward along its travel puts that wheel on the origin's line. It follows the lift only. Normal riding is untouched.
    private const float RearHoldLift = 10f; // degrees of lift for the full shift, tuned by feel
    private const float RearHoldEase = 0.15f;
    private const float RearHoldCap = 0.4f;

    /// <summary>The forward shift after one step, in metres. The game's position field, and with it the line and the clock, is left alone.</summary>
    public static float RearShift(float shift, float toRear, float lift, float dt)
    {
        var target = Mathf.Min(toRear, RearHoldCap) * Mathf.Clamp01(lift / RearHoldLift);
        return Mathf.Lerp(shift, target, Smooth.Ease(dt, RearHoldEase));
    }

    private static float TiltLift(BikeLocomotion bike, float tilt) => TiltLift(tilt, GameState.HalfWheelbase(bike), GameState.WheelCentreHeight(bike));

    // On a nose landing the game stands its bike on the slope and leaves the origin in the air, so the lift is taken from
    // the ground and the wheel that touched stays down.
    private static float GroundedLift(BikeLocomotion bike, float tilt)
    {
        var at = GameState.Position(bike);
        return GameState.TryGroundHeight(bike, at, out var ground) ? GroundedLift(TiltLift(bike, tilt), at.y - ground, BikeUp(bike).y) : TiltLift(bike, tilt);
    }

    public static float GroundedLift(float lift, float above, float upY) => Mathf.Max(0f, lift - Mathf.Max(0f, above * upY));

    // The lean on screen becomes the game's pose in the air. Nothing on screen moves and the game's bike stands where the drawn one does.
    private static void TiltIntoGame(BikeLocomotion bike, float pitch, float pitchVelocity)
    {
        var lift = BikeUp(bike) * TiltLift(bike, _f.Shift);
        GameState.SetPosition(bike, GameState.Position(bike) + lift);
        GameState.SetPitch(bike, pitch, pitchVelocity);
        _f.Shift = 0f;
    }

    private static Vector3 BikeUp(BikeLocomotion bike) => GameRotation(GameState.Heading(bike), GameState.Pitch(bike)) * Vector3.up;

    /// <summary>Height to raise the origin so the wheel left down keeps its place, including the axle height that tilting takes away.</summary>
    public static float TiltLift(float tilt, float halfWheelbase, float axle)
    {
        var radians = Mathf.Abs(tilt) * Mathf.Deg2Rad;
        return Mathf.Sin(radians) * halfWheelbase + axle * (1f - Mathf.Cos(radians));
    }

    private static Vector3 RearHoldOffset(float heading, float travelPitch) => GameRotation(heading, travelPitch) * Vector3.forward * _f.RearShift;

    // The game casts its wheel rays from the bike as drawn and takes drag, grip and turning from the load they find, so a
    // lifted wheel would roll freer and a wheelie would be the fast way down. For its step the game sees a plain bike.
    private static void HideLift(BikeLocomotion bike)
    {
        if (Lean.Angle == 0f && _f.RearHold == Vector3.zero && !_f.Holding)
        {
            return;
        }

        try
        {
            var bikeTransform = bike.transform;
            _shownAt = bikeTransform.position;
            _shownAs = bikeTransform.rotation;
            _liftHidden = true;
            bikeTransform.SetPositionAndRotation(GameState.Position(bike), GameRotation(GameState.Heading(bike), GameState.Pitch(bike)));
        }
        catch (Exception e)
        {
            TurnOff(e);
        }
    }

    // Straight after the game's step, because the body is interpolated from wherever it stands. The sync would wipe any body
    // target set before it, so it runs here and the game's target is set again.
    private static void ShowLift(BikeLocomotion bike)
    {
        if (!_liftHidden)
        {
            return;
        }

        _liftHidden = false;
        bike.transform.SetPositionAndRotation(_shownAt, _shownAs);
        Physics.SyncTransforms();
        var body = GameState.Body(bike);
        body.MovePosition(GameState.Position(bike));
        body.MoveRotation(GameRotation(GameState.Heading(bike), GameState.Pitch(bike)));
    }

    private static Quaternion GameRotation(float heading, float pitch) => Quaternion.Euler(0f, heading, 0f) * Quaternion.Euler(pitch, 0f, 0f);
}
