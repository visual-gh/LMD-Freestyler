using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Control;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

/// <summary>The held-trick landing rule, fed once per physics step and kept apart from Unity so SelfCheck can run it on made-up jumps.</summary>
internal sealed class TrickRun
{
    public const float MinAirTime = 0.15f; // s. Shorter hops are bumps in the trail

    private float _air;

    // A mid-air crash leaves the airborne flag on until the respawn, so only a flight that left the ground after it counts.
    private bool _awaitGround = true;

    public bool Landed { get; private set; }

    /// <summary>One physics step. True when a trick was still held at touchdown and the rider must crash.</summary>
    public bool Tick(float dt, bool airborne, bool crashed, StyleKind style, bool bailOnLanding)
    {
        Landed = false;
        if (crashed)
        {
            Reset();
            return false;
        }

        if (airborne)
        {
            _air += _awaitGround ? 0f : dt;
            return false;
        }

        _awaitGround = false;
        Landed = _air >= MinAirTime;
        _air = 0f;
        return Landed && style != StyleKind.None && bailOnLanding;
    }

    public void Reset()
    {
        _air = 0f;
        _awaitGround = true;
        Landed = false;
    }
}

/// <summary>Judges every step of a landing from first contact until it settles, for flights the mod owned. A bounce starts over.</summary>
internal sealed class LandingWatch
{
    public const float Window = LandingSettle.MaxSeconds;

    /// <summary>s a contact may last and still be a tap, such as a wheel clipping a rock's edge, which would otherwise be judged against the rock's face.</summary>
    public const float TapSeconds = 0.1f;

    private bool _owned;
    private bool _flying;
    private float _left;
    private float _touching = -1f;

    /// <summary>First contact of a flight. The pose to judge is the one it arrived in.</summary>
    public bool First { get; private set; }

    public bool Ending { get; private set; }

    public bool Tick(float dt, bool airborne, bool owned, bool crashed)
    {
        First = false;
        Ending = false;
        if (crashed)
        {
            Reset();
            return false;
        }

        if (airborne)
        {
            _owned |= owned;
            _flying = true;
            _touching = -1f;
            return false;
        }

        // An owned flight only lands once the contact outlasts a tap, and the pose judged is still the one it arrived in.
        if (_flying && _owned)
        {
            _touching = _touching < 0f ? dt : _touching + dt;
            if (_touching < TapSeconds)
            {
                return false;
            }

            _touching = -1f;
            _left = Window;
            First = true;
        }

        _flying = false;
        if (_left <= 0f)
        {
            _owned = false;
            return false;
        }

        _left -= dt;
        Ending = _left <= 0f;
        return true;
    }

    public void Reset()
    {
        _owned = false;
        _flying = false;
        _left = 0f;
        _touching = -1f;
        First = false;
        Ending = false;
    }

    public static float Angle(Vector3 bikeUp, Vector3 groundNormal) => Vector3.Angle(bikeUp, groundNormal);

    public static bool Bad(float angle, float limit) => limit > 0f && angle > limit;

    /// <summary>A point of the rider reached the ground while the bike is badly off it, which can't be flown out of.</summary>
    public static bool BodyDown(float angle, float limit, float pointY, float groundY) => Bad(angle, limit) && pointY <= groundY + BodyMargin;

    /// <summary>Gravity only takes vertical speed down, so a rise means something hit the bike.</summary>
    public static bool Bumped(float lastVerticalSpeed, float verticalSpeed) => verticalSpeed > lastVerticalSpeed + BumpSpeed;

    public const float TakeoffGrace = 0.2f; // s with no body check while the wheels cross the lip
    public const float UpsideDown = 120f; // degrees. Only past this does a bump alone come from the rider

    public static string BodyRule(float airTime, float angle, float limit, bool bumped, bool pointDown)
    {
        if (airTime < TakeoffGrace || !Bad(angle, limit))
        {
            return null;
        }

        return pointDown ? "body point" : bumped && angle > UpsideDown ? "bump" : null;
    }

    private const float BodyMargin = 0.1f; // m. The bone is inside the body, not on its surface
    private const float BumpSpeed = 0.05f; // m/s of rise between steps that is more than rounding
}

internal static class TrickTracker
{
    private static readonly TrickRun Run = new();
    private static readonly LandingWatch Watch = new();

    private static readonly Vector3[] RiderPoints = { new(0f, 1.54f, 0f), new(0f, 1f, 0f) };

    private static Quaternion _arrivedIn = Quaternion.identity;
    private static bool _lastAirborne;
    private static float _lastVerticalSpeed;
    private static Vector3 _lastNormal = Vector3.up;
    private static Vector3 _lastRaw = Vector3.up;
    private static float _airTime;
    private static float _worst;
    private static string _worstFrom;

    public static void Step(BikeLocomotion bike)
    {
        var airborne = GameState.Airborne(bike);
        Styles.Airborne = airborne;
        var dt = Time.fixedDeltaTime;
        var crashed = GameState.Crashed(bike);
        if (Run.Tick(dt, airborne, crashed, Styles.Committed, Config.StyleBailOnLanding))
        {
            Mod.Log.Msg("Style held at touchdown: crash.");
            GameState.Crash(bike);
            return;
        }

        var owned = PitchControl.Owned;
        _airTime = airborne ? _airTime + dt : 0f;
        if (airborne)
        {
            _arrivedIn = PitchControl.Pose;

            if (owned)
            {
                var source = ReadNormal();
                if (_lastAirborne && BodyOnGround(bike, source))
                {
                    Watch.Reset();
                    GameState.Crash(bike);
                    return;
                }
            }
        }

        _lastAirborne = airborne;
        _lastVerticalSpeed = GameState.VerticalSpeed(bike);

        // The game has no crash for a bad landing angle and swings the bike onto the slope even from upside down.
        if (Watch.Tick(dt, airborne, owned, crashed))
        {
            Judge(bike);
        }
    }

    // The game only sees ground under its wheel rays. Upside down they are far above the origin, so the bike can slide on its
    // back with the airborne flag on and nothing judged. The origin, head or hips reaching the ground counts as the contact.
    private static bool BodyOnGround(BikeLocomotion bike, string source)
    {
        var pose = PitchControl.Pose;
        var angle = LandingWatch.Angle(pose * Vector3.up, _lastNormal);
        if (_airTime < LandingWatch.TakeoffGrace || !LandingWatch.Bad(angle, Config.LandingCrashAngle))
        {
            return false;
        }

        // Only a hit slows a fall in the air, whether it is a rock or a bank the rays can't see.
        var bumped = LandingWatch.Bumped(_lastVerticalSpeed, GameState.VerticalSpeed(bike));
        var shown = PitchControl.ShownPosition(bike);
        var down = Touches(bike, GameState.Position(bike), angle);
        foreach (var point in RiderPoints)
        {
            down |= Touches(bike, shown + pose * point, angle);
        }

        var rule = LandingWatch.BodyRule(_airTime, angle, Config.LandingCrashAngle, bumped, down);
        if (rule != null)
        {
            LogCrash(angle, pose, source, rule);
        }

        return rule != null;
    }

    private static void LogCrash(float angle, Quaternion pose, string source, string rule) =>
        Mod.Log.Msg($"Crash ({rule}): {angle:0} degrees off the ground, {LandingWatch.Angle(pose * Vector3.up, _lastRaw):0} off the raw normal; " +
                    $"ground tilt {Vector3.Angle(_lastNormal, Vector3.up):0} smoothed, {Vector3.Angle(_lastRaw, Vector3.up):0} raw (normal: {source}), {_airTime:0.00} s in the air.");

    private static bool Touches(BikeLocomotion bike, Vector3 point, float angle) =>
        GameState.TryGroundHeight(bike, point, out var ground) && LandingWatch.BodyDown(angle, Config.LandingCrashAngle, point.y, ground);

    private static string ReadNormal()
    {
        if (GameState.TryGroundNormal(out var normal, out var raw, out var source))
        {
            _lastNormal = normal;
            _lastRaw = raw;
            return source;
        }

        return "last";
    }

    private static void Judge(BikeLocomotion bike)
    {
        var source = ReadNormal();
        var pose = Watch.First ? _arrivedIn : PitchControl.Pose;
        var angle = LandingWatch.Angle(pose * Vector3.up, _lastNormal);
        if (Watch.First || angle > _worst)
        {
            _worst = angle;
            _worstFrom = source;
        }

        if (LandingWatch.Bad(angle, Config.LandingCrashAngle))
        {
            LogCrash(angle, pose, source, "landing");
            Watch.Reset();
            GameState.Crash(bike);
        }
        else if (Watch.Ending)
        {
            Mod.Log.Msg($"Landing {_worst:0} degrees off the ground (normal: {_worstFrom}): ok.");
        }
    }

    public static void Reset()
    {
        Run.Reset();
        Watch.Reset();
        _lastNormal = Vector3.up;
        _lastRaw = Vector3.up;
        _airTime = 0f;
        Styles.Airborne = false;
    }
}
