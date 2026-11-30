using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Control;

internal static partial class PitchControl
{
    // The held angle moves with the stick, from 45 nose up to 15 nose down. The catch window ends short of the landing crash
    // angle so a catch can't also be judged a crash.
    private const float HoldRate = 60f; // deg/s
    private const float HoldNoseUp = 45f;
    private const float HoldNoseDown = 15f;
    private const float CatchNearest = 5f;
    private const float CatchNoseUp = 40f;
    private const float CatchNoseDown = 15f;
    private const float CatchRate = 90f;
    private const float CatchFade = 0.1f; // s, tuned by feel

    /// <summary>The held angle after one step, as pitch, positive nose down. A take-off outside the limits isn't snapped inside them.</summary>
    public static float StepHold(float pitch, float stickY, float dt)
    {
        var next = pitch + stickY * HoldRate * dt;
        return stickY > 0f ? Mathf.Min(next, Mathf.Max(pitch, HoldNoseDown)) : Mathf.Max(next, Mathf.Min(pitch, -HoldNoseUp));
    }

    public static bool Catchable(float offSlope, float crashLimit)
    {
        var margin = crashLimit > 0f ? crashLimit - CatchNearest : float.MaxValue;
        return (offSlope >= CatchNearest && offSlope <= Mathf.Min(CatchNoseUp, margin)) || (offSlope <= -CatchNearest && offSlope >= -Mathf.Min(CatchNoseDown, margin));
    }

    // The game keeps seeing a plain bike, so time, distance and touchdown are a plain pop's.
    private static void HoldStep(BikeLocomotion bike, Vector2 stick, float dt)
    {
        var heading = GameState.Heading(bike);
        _holdPitch = StepHold(_holdPitch, stick.y, dt);
        _f.Shift = Mathf.DeltaAngle(GameState.Pitch(bike), _holdPitch);
        _f.RearShift = RearShift(_f.RearShift, GameState.HalfWheelbase(bike), -_f.Shift, dt);
        _f.RearHold = RearHoldOffset(heading, _travelPitch);
        _f.PivotOffset = Vector3.SmoothDamp(_f.PivotOffset, Vector3.zero, ref _f.PivotVelocity, _fade, Mathf.Infinity, dt);
        _pose = GameRotation(heading, _holdPitch);
        _f.ShownOffset = _f.PivotOffset + _f.RearHold + BikeUp(bike) * TiltLift(bike, _f.Shift);
        var body = GameState.Body(bike);
        body.MoveRotation(_pose);
        body.MovePosition(GameState.Position(bike) + _f.ShownOffset);
    }

    // The lean takes over and the game's pitch goes straight to the ground, so there is no swing left to settle. A bounce
    // counts as a roll-off so the slam can't seed a flip.
    private static void Catch(BikeLocomotion bike, float offSlope, float slope, float rate)
    {
        Lean.Seed(offSlope, Mathf.Clamp(rate, -CatchRate, CatchRate));
        Settle.Reset();
        _f.Holding = false;
        GameState.SetPitch(bike, slope, 0f);
        _travelPitch = slope;
        _f.RearHold = RearHoldOffset(GameState.Heading(bike), slope);
        _f.PivotOffset = _f.ShownOffset - _f.RearHold - BikeUp(bike) * TiltLift(bike, offSlope);
        _f.PivotVelocity = Vector3.zero;
        _fade = CatchFade;
        _f.RolledOff = true;
        _f.Tapped = false;
    }
}
