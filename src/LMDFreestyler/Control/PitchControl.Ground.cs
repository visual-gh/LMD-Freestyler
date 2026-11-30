using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using LMDFreestyler.Tricks;
using UnityEngine;

namespace LMDFreestyler.Control;

internal static partial class PitchControl
{
    // m/s², the change of speed read as full pedal or full brake when the input can't be read, tuned by feel
    private const float PedalAccel = 3f;
    private const float BrakeAccel = 6f;

    private const float RollFade = 0.08f; // s. The game has no roll of its own to remove it
    private const float KickAngle = 30f;
    private const float PopLift = 0.12f; // m, lifts the bike clear of ground contact on a pop, tuned by feel

    // Touchdown speed and wheel-down rate to rider crouch speed. 7 m/s gives most of a full crouch.
    private const float TouchdownKick = 3f;
    private const float MaxTouchdownKick = 25f;
    private const float WheelDownKick = 0.2f;

    private const float StopSpeed = 1.5f; // m/s. Below this with no pedal a lifted wheel comes down, as the rider's foot would
    private const float CatchRoll = 10f;

    private static void Ground(BikeLocomotion bike, float stickY)
    {
        var dt = Time.fixedDeltaTime;
        _f.Contact += dt;
        _f.CameraLag = FadeCameraLag(_f.CameraLag, ref _f.CameraLagVelocity, dt);
        if (_f.WasAirborne)
        {
            _fade = PivotFade;

            _f.Carried = Vector3.zero;
            _f.CarryShare = 0f;

            _f.Tapped = _f.Pivoting && !_f.Holding;
            _f.SwungOff = false;

            // How far the flight's pose is off the ground it met. A plain jump's landing stays the game's, so it is zero there.
            var offSlope = 0f;
            var flight = _f.Holding ? _holdPitch : _pitchBefore;
            var hasSlope = GameState.TrySlopePitch(bike, out var slope);
            var off = Mathf.DeltaAngle(flight, hasSlope ? slope : GameState.Pitch(bike));
            if (StickInput.Lean && hasSlope && Catchable(off, Config.LandingCrashAngle) && Mathf.Abs(_f.Roll) < CatchRoll)
            {
                Catch(bike, off, slope, _f.Holding ? -StickInput.Stick.y * HoldRate : _f.Spinning ? -Spin.Omega.x : -GameState.PitchVelocity(bike));
            }
            else if (_f.Pivoting || _f.Holding)
            {
                offSlope = Mathf.Abs(off);
                BeginSettle(bike, flight, offSlope);
            }

            if (_f.LastAirVerticalSpeed < 0f)
            {
                var hardness = 1f + offSlope / KickAngle;
                Rider.Kick(Mathf.Min(-_f.LastAirVerticalSpeed * TouchdownKick * hardness, MaxTouchdownKick));
            }
        }

        var pop = Charge.Step(dt, StickInput.Jump || StickInput.TakeStartPress(), JumpCharge.Loaded(GameState.Airborne(bike), GameState.FrontLoad(bike), GameState.RearLoad(bike)), _popHeight);
        GameState.BlockSprint(bike, Charge.CostsSprint);
        if (pop > 0f)
        {
            GameState.Pop(bike, pop, PopLift);
            _f.Popped = true;
            Rider.Pop();
            Mod.Log.Msg($"Pop: {pop:0.0} m/s.");
        }

        _f.WasAirborne = false;
        _f.Spinning = false;
        _f.Pivoting = false;
        var speed = GameState.Speed(bike);
        GameState.TryPedals(bike, out var pedal, out var brake, out var known);
        if (!known)
        {
            var accel = (speed - _f.LastSpeed) / dt;
            pedal = Mathf.Clamp01(accel / PedalAccel);
            brake = Mathf.Clamp01(-accel / BrakeAccel);
        }

        _f.LastSpeed = speed;
        _f.Stopping = GroundLean.Stopping(_f.Stopping, speed, pedal, brake, StopSpeed);
        var impact = Lean.Step(dt, stickY, Mathf.Clamp01(speed / GroundLean.TopSpeed), pedal, brake, _f.Stopping);
        if (impact > 0f)
        {
            Rider.Kick(impact * WheelDownKick);
        }

        GameState.SteerShare = GroundLean.SteerShare(Lean.Angle, _airRate / Config.MaxFlipRate);
        GameState.Drives = GroundLean.Drives(Lean.Angle);

        var heading = GameState.Heading(bike);
        _travelPitch = GameState.Pitch(bike);
        _f.RearShift = RearShift(_f.RearShift, GameState.HalfWheelbase(bike), Lean.Angle, dt);
        _f.RearHold = RearHoldOffset(heading, _travelPitch);

        var settle = Settle.Step(dt, GameState.Pitch(bike));
        _f.Shift = -Lean.Angle + settle;
        _pose = GameRotation(GameState.Heading(bike), GameState.Pitch(bike) + settle) * Quaternion.Euler(0f, 0f, _f.Roll);
        _f.PivotOffset = Vector3.SmoothDamp(_f.PivotOffset, Vector3.zero, ref _f.PivotVelocity, _fade, Mathf.Infinity, dt);
        _f.Roll = Mathf.SmoothDamp(_f.Roll, 0f, ref _f.RollVelocity, Mathf.Max(RollFade, _fade), Mathf.Infinity, dt);

        // At a lip this is the ramp's kick. The settle is left out so a bounce can't turn a landing into a new spin.
        var felt = GameState.Pitch(bike) - Lean.Angle;
        var rate = _f.GroundPrimed ? Mathf.DeltaAngle(_lastGroundPitch, felt) / dt : 0f;
        _f.GroundRate = Mathf.Lerp(_f.GroundRate, rate, 0.25f);
        _lastGroundPitch = felt;
        _f.GroundPrimed = true;

        var pitch = GameState.Pitch(bike) + _f.Shift;
        if (_f.Shift == 0f && _f.PivotOffset.sqrMagnitude < NoOffset && _f.RearHold.sqrMagnitude < NoOffset && Mathf.Abs(_f.Roll) < 0.05f)
        {
            _f.PivotOffset = Vector3.zero;
            _f.RearShift = 0f;
            _f.RearHold = Vector3.zero;
            _f.Roll = 0f;
            _f.ShownOffset = Vector3.zero;
            return;
        }

        var body = GameState.Body(bike);
        // While a landing settles the wheel that touched stays down. A lean keeps the plain lift, or over a rock that wheel would sink in.
        var lift = Settle.Active && Lean.Angle == 0f ? GroundedLift(bike, _f.Shift) : TiltLift(bike, _f.Shift);
        _f.ShownOffset = _f.PivotOffset + _f.RearHold + BikeUp(bike) * lift;
        body.MoveRotation(GameRotation(GameState.Heading(bike), pitch) * Quaternion.Euler(0f, 0f, _f.Roll));
        body.MovePosition(GameState.Position(bike) + _f.ShownOffset);
    }
}
