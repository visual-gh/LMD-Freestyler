using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using LMDFreestyler.Tricks;
using UnityEngine;

namespace LMDFreestyler.Control;

internal static partial class PitchControl
{
    private const float EngageStick = 0.25f; // below this, left and right stay the game's air steering
    private const float AirRollFade = 0.3f;

    // A flight above this lean without a pop rolled off a wheelie, so its held stick waits a moment. Tuned by feel.
    private const float RollOffLean = 10f;
    private const float RollOffSeconds = 0.25f;

    private const float BounceSeconds = 0.2f; // on the ground for less than this is a bounce, tuned by feel

    // degrees the drawn bike may be nose down of the game's when a landing bounces off, before it counts as the game's swing onto the ground
    private const float SwungAngle = 40f;

    public static bool RollsOff(float lean, bool popped, bool bounced) => !popped && (lean > RollOffLean || bounced);

    /// <summary>Up or down takes the bike from the game, and so does sideways with a trick held (a 360, not a lined-up landing).</summary>
    public static bool TakesSpin(Vector2 stick, bool trick) =>
        Mathf.Abs(stick.y) > EngageStick || (trick && Mathf.Abs(stick.x) > EngageStick);

    /// <summary>Called at a run's start, on a settings reload and at every take-off. The rates depend on the bike and the modifiers.</summary>
    public static void RefreshRate()
    {
        var bike = GameState.Bike;
        if (bike == null)
        {
            return;
        }

        var rate = Agility.CurrentAirRate(bike, GameState.AirControlRatio(bike));
        _spinUp = Agility.CurrentSpinUp(bike);
        _popHeight = Agility.CurrentPopHeight(bike);
        if (rate != _airRate)
        {
            _airRate = rate;
            Mod.Log.Msg($"Air rotation {_airRate:0} deg/s, spin-up {_spinUp:0.00} s on this bike.");
        }
    }

    /// <summary>Moves the origin so a rotation turns around the pivot. Zero at the reference. The flight path stays the game's.</summary>
    public static Vector3 PivotOffset(Quaternion reference, Quaternion rotation) => reference * Pivot - rotation * Pivot;

    private static void Air(BikeLocomotion bike, Vector2 stick)
    {
        var dt = Time.fixedDeltaTime;
        var heading = GameState.Heading(bike);
        var body = GameState.Body(bike);
        var seed = 0f;
        _f.CameraLag = FadeCameraLag(_f.CameraLag, ref _f.CameraLagVelocity, dt);
        Charge.Reset();
        GameState.BlockSprint(bike, false);
        GameState.SteerShare = 1f;
        GameState.Drives = true;
        _f.LastAirVerticalSpeed = GameState.VerticalSpeed(bike);
        if (!_f.WasAirborne)
        {
            RefreshRate();
            _f.WasAirborne = true;
            var wasLean = Lean.Angle;

            // LB held with a wheel up keeps the lean through the flight, drawn over the game's plain flight.
            if (StickInput.Lean && Mathf.Abs(wasLean) > WheelUpAngle)
            {
                _f.Holding = true;
                _holdPitch = _pitchBefore + _f.Shift;
                Lean.Reset();
                Settle.Reset();
            }

            // On a nose landing the game's swing stands the bike on the slope in one step and the wheels leave the ground. The drawn
            // bike settles down to that pose in the air, because handing it back nose down makes the game crash it.
            _f.SwungOff = !_f.Holding && _f.Contact < BounceSeconds && Settle.Offset > SwungAngle;

            // Leaving the ground mid-manual or mid-settle, the offset and its lift become the game's, so the low wheel stays where
            // it is drawn. The game already wrote this step's body from the old pose, so that is set again.
            if (_f.Shift != 0f && !_f.Holding && !_f.SwungOff)
            {
                TiltIntoGame(bike, _pitchBefore + _f.Shift, GameState.PitchVelocity(bike));
                Lean.Reset();
                Settle.Reset();
                body.MoveRotation(GameRotation(heading, GameState.Pitch(bike)) * Quaternion.Euler(0f, 0f, _f.Roll));
                body.MovePosition(GameState.Position(bike) + _f.PivotOffset + _f.RearHold);
            }

            // Rolling off an edge in a wheelie, the stick held back is still the wheelie's pull. It waits a moment.
            var bounced = _f.RolledOff && _f.Contact < BounceSeconds;

            // A wheel only clipped something, so the flip goes on at its own rate and the ground's slam seeds nothing.
            var tapped = !_f.Holding && !_f.SwungOff && _f.Tapped && _f.Contact < LandingWatch.TapSeconds;
            _f.Tapped = false;
            var rollOff = !_f.Holding && !tapped && RollsOff(wasLean, _f.Popped, bounced);

            // Only a pop carries the lip's kick into the flight. Off a drop the flight stays the game's until the stick moves.
            seed = AirSpin.TakeoffSeed(_f.Popped && !_f.Holding, _f.GroundRate, stick.y, _airRate);
            _f.RolledOff = rollOff;
            _f.Contact = 0f;
            _f.Popped = false;
            _f.RollOffLeft = rollOff ? RollOffSeconds : 0f;
            _f.GroundPrimed = false;
            if (tapped)
            {
                BeginSpin(heading, GameState.Pitch(bike), Mathf.Clamp(_f.LastAirRate, -_airRate, _airRate));
            }
            else if (seed != 0f)
            {
                BeginSpin(heading, GameState.Pitch(bike), seed);
            }
        }

        if (_f.Holding)
        {
            if (StickInput.Lean)
            {
                HoldStep(bike, stick, dt);
                return;
            }

            _f.Holding = false;
            TiltIntoGame(bike, _holdPitch, 0f);
            body.MoveRotation(GameRotation(heading, _holdPitch));
            body.MovePosition(GameState.Position(bike) + _f.PivotOffset + _f.RearHold);
        }

        _f.RollOffLeft -= dt;
        stick = _f.RollOffLeft > 0f ? Vector2.zero : stick;
        if (!_f.Spinning && TakesSpin(stick, Styles.Active != StyleKind.None))
        {
            // Pitch starts from rest because the game's levelling isn't the rider's spin, and the game's yaw this step is undone.
            var yawRate = GameState.YawRate(bike);
            BeginSpin(heading - yawRate * dt, GameState.Pitch(bike), 0f, yawRate);
        }

        var rotation = GameRotation(heading, GameState.Pitch(bike));
        if (_f.Spinning)
        {
            var boost = Styles.Active == StyleKind.Superman ? Styles.SupermanRateBoost : 1f;
            Spin.Step(dt, stick, _airRate * boost, _spinUp / boost, Config.SpinAssist);
            AirSpin.Decompose(Spin.Rotation, heading, out var newHeading, out var pitch, out _f.Roll);
            GameState.SetHeading(bike, newHeading);
            GameState.SetPitch(bike, pitch, Spin.Omega.x);
            rotation = Spin.Rotation;
            body.MoveRotation(rotation);

            // Only hand back when slow and near level. The game's levelling would otherwise undo the spin and land the bike by itself.
            if (AirSpin.MayHandBack(pitch, _f.Roll, Spin.Omega.magnitude, stick))
            {
                _f.Spinning = false;
                _f.RollVelocity = 0f;
                GameState.SetYawRate(bike, Spin.Omega.y);
            }
        }
        else if (_f.Roll != 0f)
        {
            _f.Roll = Mathf.SmoothDamp(_f.Roll, 0f, ref _f.RollVelocity, AirRollFade, Mathf.Infinity, dt);
            rotation *= Quaternion.Euler(0f, 0f, _f.Roll);
            body.MoveRotation(rotation);
        }

        var settleLift = Vector3.zero;
        if (_f.SwungOff)
        {
            if (_f.Spinning)
            {
                _f.SwungOff = false;
                Settle.Reset();
                _f.Shift = 0f;
            }
            else
            {
                _f.Shift = Settle.Step(dt, GameState.Pitch(bike));
                rotation = GameRotation(heading, GameState.Pitch(bike) + _f.Shift) * Quaternion.Euler(0f, 0f, _f.Roll);
                body.MoveRotation(rotation);

                settleLift = BikeUp(bike) * GroundedLift(bike, _f.Shift);
                _f.SwungOff = _f.Shift != 0f;
            }
        }

        _pose = rotation;

        _f.RearShift = _f.RearShift * _f.RearShift < NoOffset ? 0f : RearShift(_f.RearShift, 0f, 0f, dt);
        _f.RearHold = RearHoldOffset(heading, _travelPitch);

        if (_f.Pivoting)
        {
            // Near the ground the game's bike moves to the drawn one so both touch down together, and the picture doesn't move.
            var full = PivotOffset(_pivotReference, rotation);
            _f.CarryShare = StepShare(_f.CarryShare, CarryShare(Clearance(bike), -GameState.VerticalSpeed(bike)), dt);
            var carry = full * _f.CarryShare;
            if (carry != _f.Carried)
            {
                GameState.SetPosition(bike, GameState.Position(bike) + carry - _f.Carried);

                _f.CameraLag += carry - _f.Carried;
                _f.Carried = carry;
            }

            _f.PivotOffset = full - _f.Carried;
        }

        _f.LastAirRate = _f.Spinning ? Spin.Omega.x : GameState.PitchVelocity(bike);

        if (_f.Pivoting || _f.RearHold != Vector3.zero || settleLift != Vector3.zero)
        {
            body.MovePosition(GameState.Position(bike) + _f.PivotOffset + _f.RearHold + settleLift);
        }

        _f.ShownOffset = _f.PivotOffset + _f.RearHold + settleLift;
    }

    private static void BeginSpin(float heading, float pitch, float pitchRate, float yawRate = 0f)
    {
        // A second take-over in the same flight keeps the reference and the roll, or the pose would jump.
        if (!_f.Pivoting)
        {
            _pivotReference = GameRotation(heading, pitch);
        }

        var rotation = GameRotation(heading, pitch) * Quaternion.Euler(0f, 0f, _f.Roll);
        Spin.Begin(rotation, new Vector3(pitchRate, 0f, 0f) + AirSpin.CarriedYaw(rotation, yawRate));
        _f.Spinning = true;
        _f.Pivoting = true;
    }

    // First contact of a flight the mod owned. The tilt's lift starts here, so the pivot offset drops by it and nothing pops on contact.
    private static void BeginSettle(BikeLocomotion bike, float flightPitch, float offSlope)
    {
        Settle.Begin(flightPitch, GameState.Pitch(bike));
        _fade = Mathf.Max(PivotFade, LandingSettle.Seconds(offSlope) * FadeShare);

        if (!_f.Holding)
        {
            _f.PivotOffset -= BikeUp(bike) * TiltLift(bike, Settle.Offset);
        }

        _f.Holding = false;
    }
}
