using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

/// <summary>The game's animation jolts the bars and frame in long flights while the bike's path stays smooth, so these bones are eased
/// in the air. It holds through the landing's first moment, where the hips drop in one frame, and lets go on the ground.</summary>
internal static class AirPoseFilter
{
    private sealed class Eased
    {
        public string Name;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private const float EaseSeconds = 0.08f;
    private const float BlendSeconds = 0.12f;

    // s. The hips drop about 0.1 s after the airborne flag goes off
    private const float LandingHold = 0.2f;
    private const float LandingFade = 0.25f;

    private static float _sinceLanding = float.MaxValue;

    private static readonly Eased[] Bones =
    {
        new() { Name = "cog_BindJNT" },
        new() { Name = "handlebar_BindJNT" },
        new() { Name = "spine_1_BindJNT" },
        new() { Name = "spine_3_BindJNT" },
        new() { Name = "head_BindJNT" },
    };

    private static float _weight;
    private static bool _primed;

    public static float Follow(float dt) => dt <= 0f ? 0f : Smooth.Ease(dt, EaseSeconds);

    public static float NextWeight(float weight, bool airborne, float sinceLanding, float dt) =>
        airborne ? Mathf.MoveTowards(weight, 1f, dt / BlendSeconds)
        : sinceLanding < LandingHold ? weight
        : Mathf.MoveTowards(weight, 0f, dt / LandingFade);

    /// <summary>Once per frame after the animation and before any pose. The rider's layers build on the eased bones.</summary>
    public static void Apply(bool airborne, float dt)
    {
        _sinceLanding = airborne ? 0f : _sinceLanding < float.MaxValue ? _sinceLanding + dt : _sinceLanding;
        _weight = NextWeight(_weight, airborne, _sinceLanding, dt);
        var follow = Follow(dt);
        foreach (var eased in Bones)
        {
            var bone = BikeRig.Bone(eased.Name);
            if (bone == null)
            {
                continue;
            }

            var position = bone.localPosition;
            var rotation = bone.localRotation;

            if (!_primed || _weight <= 0f)
            {
                eased.Position = position;
                eased.Rotation = rotation;
                continue;
            }

            eased.Position = Vector3.Lerp(eased.Position, position, follow);
            eased.Rotation = Quaternion.Slerp(eased.Rotation, rotation, follow);
            BikeRig.Touch(bone);
            bone.localPosition = Vector3.Lerp(position, eased.Position, _weight);
            bone.localRotation = Quaternion.Slerp(rotation, eased.Rotation, _weight);
        }

        _primed = true;
    }

    public static void Reset()
    {
        _weight = 0f;
        _sinceLanding = float.MaxValue;
        _primed = false;
    }
}
