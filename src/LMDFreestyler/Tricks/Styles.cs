using LMDFreestyler.Control;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

internal enum StyleKind
{
    None,
    TabletopLeft,
    TabletopRight,
    Superman,
    NoHander,
}

/// <summary>Held trick poses laid over the animation, visual only. Angles turn around the bike's axes in the order listed. Springs
/// rather than a timed blend let the body follow late and let a trick swap mid-air without restarting.</summary>
internal static class Styles
{
    // Trail parts follow the slower spring, Push adds degrees the longer the trick is held, and Pivot turns the bone around
    // another bone instead of its own joint.
    private readonly record struct Part(string Bone, Vector3 Axis, float Angle, bool Trail = false, float Push = 0f, string Pivot = null);

    private static readonly Vector3 SteerAxis = new(0f, 0.94f, -0.34f);

    // The bike rolls flat around the hips, so the legs go with it and can't cross the frame.
    private static Part[] Tabletop(float side) => new Part[]
    {
        new("handlebar_BindJNT", SteerAxis, side * -28f),
        new("root_BindJNT", Vector3.forward, side * 66f, Push: side * 10f, Pivot: "spine_1_BindJNT"),
        new("root_BindJNT", Vector3.up, side * -24f, Pivot: "spine_1_BindJNT"),
        new("spine_2_BindJNT", Vector3.forward, side * -26f, Trail: true),
        new("spine_3_BindJNT", Vector3.forward, side * -20f, Trail: true),
        new("spine_3_BindJNT", Vector3.up, side * 10f, Trail: true),
        new("head_BindJNT", Vector3.forward, side * -14f, Trail: true),
    };

    private static readonly Part[] TabletopLeftPose = Tabletop(1f);
    private static readonly Part[] TabletopRightPose = Tabletop(-1f);

    private static readonly Part[] SupermanPose =
    {
        new("hip_L_BindJNT", Vector3.right, 32f, Trail: true),
        new("hip_R_BindJNT", Vector3.right, 46f, Trail: true),
        new("hip_L_BindJNT", Vector3.forward, 8f, Trail: true),
        new("hip_R_BindJNT", Vector3.forward, -8f, Trail: true),
        new("knee_L_BindJNT", Vector3.right, -22f, Trail: true),
        new("knee_R_BindJNT", Vector3.right, -6f, Trail: true),
        new("spine_2_BindJNT", Vector3.right, -12f, Trail: true),
        new("head_BindJNT", Vector3.right, -26f, Trail: true),
    };

    private static readonly Part[] NoHanderPose =
    {
        new("shoulder_L_BindJNT", Vector3.up, -80f),
        new("shoulder_L_BindJNT", Vector3.forward, -35f),
        new("shoulder_R_BindJNT", Vector3.up, 80f),
        new("shoulder_R_BindJNT", Vector3.forward, 35f),
    };

    private static readonly StyleKind[] Kinds = { StyleKind.TabletopLeft, StyleKind.TabletopRight, StyleKind.Superman, StyleKind.NoHander };

    private const float RatePerBlend = 1.7f;
    private const float AttackDamping = 0.72f;
    private const float TrailRate = 0.72f;

    private const float CommittedWeight = 0.35f; // a pose this far in counts as held at touchdown. A late press isn't a bail

    private const float PushSeconds = 0.6f;

    // Degrees the body hangs around the bars, hips up. The bike's turning adds SwingDelay seconds times its rate.
    private const float SwingBase = 44f;
    private const float SwingDelay = 0.2f;
    private const float SwingLeast = 16f;
    private const float SwingMost = 80f;
    private const float SwayMost = 30f;
    private const float SwingStiffness = 90f;
    private const float SwingDamping = 13f;

    /// <summary>A body throw drives the bike around faster, which is the point of the trick.</summary>
    public const float SupermanRateBoost = 1.3f;

    private static readonly float[] Lead = new float[Kinds.Length];
    private static readonly float[] LeadSpeed = new float[Kinds.Length];
    private static readonly float[] Trail = new float[Kinds.Length];
    private static readonly float[] TrailSpeed = new float[Kinds.Length];
    private static readonly Breaker Breaker = new();
    private static float _heldFor;
    private static float _swing;
    private static float _swingSpeed;
    private static float _sway;
    private static float _swaySpeed;
    private static Quaternion _lastFrame = Quaternion.identity;
    private static bool _framePrimed;

    public static StyleKind Active { get; private set; }

    public static StyleKind Committed
    {
        get
        {
            var i = Array.IndexOf(Kinds, Active);
            return i >= 0 && Lead[i] >= CommittedWeight ? Active : StyleKind.None;
        }
    }

    public static bool Airborne { get; set; }

    /// <summary>The trick already showing stays until it is let go, so rolling a thumb over the stick doesn't flick through tricks.</summary>
    public static StyleKind Pick(StyleKind current, ushort held)
    {
        if (held == 0)
        {
            return StyleKind.None;
        }

        var currentBit = current switch
        {
            StyleKind.TabletopLeft => StickInput.TrickLeft,
            StyleKind.TabletopRight => StickInput.TrickRight,
            StyleKind.Superman => StickInput.TrickUp,
            StyleKind.NoHander => StickInput.TrickDown,
            _ => (ushort)0,
        };
        if ((held & currentBit) != 0)
        {
            return current;
        }

        if ((held & StickInput.TrickLeft) != 0)
        {
            return StyleKind.TabletopLeft;
        }

        if ((held & StickInput.TrickRight) != 0)
        {
            return StyleKind.TabletopRight;
        }

        return (held & StickInput.TrickUp) != 0 ? StyleKind.Superman : StyleKind.NoHander;
    }

    /// <summary>Once per frame. A direction held on the ground fires at take-off, so a trick can be queued for the lip.</summary>
    public static void Update()
    {
        var held = (ushort)(StickInput.KeyTricks | StickInput.StickTricks);
        if (held == 0)
        {
            Active = StyleKind.None;
        }
        else if (Airborne)
        {
            Active = Pick(Active, held);
        }
    }

    public static void LateUpdate()
    {
        if (Breaker.Tripped)
        {
            return;
        }

        try
        {
            Pose();
        }
        catch (Exception e)
        {
            Breaker.Trip("styles", e);
        }
    }

    public static (float Value, float Speed) StepWeight(float value, float speed, float target, float rate, float dt)
    {
        var damping = target > 0f ? AttackDamping : 1f;
        var (next, nextSpeed) = Smooth.Spring(value, speed, target, rate * rate, 2f * damping * rate, dt);
        if (target <= 0f && next < 0.005f)
        {
            return (0f, 0f);
        }

        return (next, nextSpeed);
    }

    private static void Pose()
    {
        var bike = GameState.Riding ? GameState.Bike : null;
        if (bike == null || GameState.Crashed(bike) || GameState.Resting)
        {
            if (Showing)
            {
                Reset();
            }

            return;
        }

        // The game's pause doesn't stop the clock. The springs hold still instead.
        var dt = GameState.Paused ? 0f : Mathf.Min(Time.deltaTime, 0.05f);
        var wanted = Airborne ? Active : StyleKind.None;
        var rate = RatePerBlend / Mathf.Max(0.01f, Config.StyleBlendSeconds);
        _heldFor = wanted == StyleKind.None ? 0f : _heldFor + dt;
        for (var i = 0; i < Kinds.Length; i++)
        {
            var target = Kinds[i] == wanted ? 1f : 0f;
            (Lead[i], LeadSpeed[i]) = StepWeight(Lead[i], LeadSpeed[i], target, rate, dt);
            (Trail[i], TrailSpeed[i]) = StepWeight(Trail[i], TrailSpeed[i], target, rate * TrailRate, dt);
        }

        var frame = bike.transform.rotation;
        StepSwing(frame, dt);
        if (!Showing)
        {
            BikeRig.ArmIk(true);
            return;
        }

        if (!BikeRig.Find(bike))
        {
            return;
        }

        // The arms' IK would put the hands back on the bars and a later pose is too late. The solver stands down.
        var handsOn = Lead[Array.IndexOf(Kinds, StyleKind.NoHander)] <= 0f;
        BikeRig.ArmIk(handsOn);

        BikeRig.BeforePose();
        var push = Smooth.Ease(_heldFor, PushSeconds);
        for (var i = 0; i < Kinds.Length; i++)
        {
            if (Lead[i] <= 0f && Trail[i] <= 0f)
            {
                continue;
            }

            if (Kinds[i] == StyleKind.Superman)
            {
                BodySwing(frame, Trail[i]);
            }

            foreach (var part in PoseOf(Kinds[i]))
            {
                var weight = part.Trail ? Trail[i] : Lead[i];
                Apply(part, frame, (part.Angle + part.Push * push) * weight);
            }
        }

        BikeRig.AfterPose();
        if (BikeRig.PoseBroken)
        {
            Breaker.WarnOnce($"style pose not finite: {wanted} swing {_swing} sway {_sway} frame {frame} dt {dt}");
            Reset();
            BikeRig.Restore();
        }
    }

    private static bool Showing => Lead.Any(w => w > 0f) || Trail.Any(w => w > 0f);

    private static void Apply(Part part, Quaternion frame, float degrees)
    {
        var bone = BikeRig.Bone(part.Bone);
        if (bone == null)
        {
            return;
        }

        BikeRig.Touch(bone);
        var turn = Quaternion.AngleAxis(degrees, frame * part.Axis);
        var pivot = part.Pivot == null ? null : BikeRig.Bone(part.Pivot);
        if (pivot != null)
        {
            // Read first. The pivot is a child of the bone and moves with it.
            var around = pivot.position;
            bone.position = around + turn * (bone.position - around);
        }

        bone.rotation = turn * bone.rotation;
    }

    // The hands stay on the grips and the body turns around the bars, driven late by the bike's own turning.
    private static void StepSwing(Quaternion frame, float dt)
    {
        if (dt <= 0f)
        {
            return;
        }

        if (!_framePrimed)
        {
            _lastFrame = frame;
            _framePrimed = true;
        }

        var turning = Smooth.TurnRate(_lastFrame, frame, dt);
        _lastFrame = frame;
        var (pitch, yaw) = SwingTarget(turning.x, turning.y);
        (_swing, _swingSpeed) = Smooth.Spring(_swing, _swingSpeed, pitch, SwingStiffness, SwingDamping, dt);
        (_sway, _swaySpeed) = Smooth.Spring(_sway, _swaySpeed, yaw, SwingStiffness, SwingDamping, dt);
    }

    /// <summary>Rates in deg/s, positive nose down and right. Clamped so the hips never fall into the seat or go over the bars.</summary>
    public static (float Pitch, float Yaw) SwingTarget(float pitchRate, float yawRate) =>
        (Mathf.Clamp(SwingBase - pitchRate * SwingDelay, SwingLeast, SwingMost),
         Mathf.Clamp(-yawRate * SwingDelay, -SwayMost, SwayMost));

    private static void BodySwing(Quaternion frame, float weight)
    {
        var bars = BikeRig.Bone("handlebar_BindJNT");
        var hips = BikeRig.Bone("spine_1_BindJNT");
        if (bars == null || hips == null)
        {
            return;
        }

        BikeRig.Touch(hips);
        var turn = Quaternion.AngleAxis(_sway * weight, frame * Vector3.up) * Quaternion.AngleAxis(_swing * weight, frame * Vector3.right);
        hips.position = bars.position + turn * (hips.position - bars.position);
        hips.rotation = turn * hips.rotation;
    }

    public static void Reset()
    {
        Active = StyleKind.None;
        Array.Clear(Lead);
        Array.Clear(LeadSpeed);
        Array.Clear(Trail);
        Array.Clear(TrailSpeed);
        _heldFor = 0f;
        _swing = SwingBase;
        _swingSpeed = 0f;
        _sway = 0f;
        _swaySpeed = 0f;
        _framePrimed = false;
        BikeRig.ArmIk(true);
    }

    private static Part[] PoseOf(StyleKind style) => style switch
    {
        StyleKind.TabletopLeft => TabletopLeftPose,
        StyleKind.TabletopRight => TabletopRightPose,
        StyleKind.Superman => SupermanPose,
        StyleKind.NoHander => NoHanderPose,
        _ => Array.Empty<Part>(),
    };
}
