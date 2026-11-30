using Il2CppInterop.Runtime;
using Il2CppMegagon.Downhill.Vehicle.Controller;
using UnityEngine;
using UnityEngine.Animations;

namespace LMDFreestyler.Game;

/// <summary>Bones of the merged bike and rider skeleton on Bike(Clone), found by name once per bike. "cog_BindJNT" carries both, and
/// the rider branches off at "spine_1_BindJNT". Helmet, backpack and lights hang on ParentConstraints Unity has already
/// evaluated, so a pose carries them along by hand.</summary>
internal static class BikeRig
{
    private sealed class Follower
    {
        public Transform Driven;
        public Transform Source;
        public Vector3 SourcePosition;
        public Quaternion SourceRotation;
    }

    private static readonly Dictionary<string, Transform> Bones = new();
    private static readonly Dictionary<IntPtr, (Vector3 Position, Quaternion Rotation)> Rest = new();
    private static readonly List<Follower> Followers = new();
    private static readonly List<Behaviour> ArmSolvers = new();
    private static readonly List<(Transform Bone, Vector3 Position, Quaternion Rotation)> Touched = new();
    private static BikeLocomotion _bike;

    public static bool Find(BikeLocomotion bike)
    {
        // Compared as objects. A new level's bike can reuse the old one's address.
        if (bike == _bike)
        {
            return Bones.Count > 0;
        }

        _bike = bike;
        Touched.Clear();
        Bones.Clear();
        Rest.Clear();
        Followers.Clear();
        foreach (var component in bike.GetComponentsInChildren(Il2CppType.Of<Transform>(), true))
        {
            var bone = component.Cast<Transform>();
            if (bone.name.EndsWith("_BindJNT", StringComparison.Ordinal) && !Bones.ContainsKey(bone.name))
            {
                Bones[bone.name] = bone;
                Rest[bone.Pointer] = (bone.localPosition, bone.localRotation);
            }
        }

        ArmSolvers.Clear();
        foreach (var name in new[] { "shoulder_L_BindJNT", "shoulder_R_BindJNT" })
        {
            var solver = Bone(name)?.GetComponent("IKSolver")?.TryCast<Behaviour>();
            if (solver != null)
            {
                ArmSolvers.Add(solver);
            }
        }

        foreach (var component in bike.GetComponentsInChildren(Il2CppType.Of<ParentConstraint>(), true))
        {
            var constraint = component.Cast<ParentConstraint>();
            if (constraint.sourceCount > 0 && constraint.GetSource(0).sourceTransform != null)
            {
                Followers.Add(new Follower { Driven = constraint.transform, Source = constraint.GetSource(0).sourceTransform });
            }
        }

        return Bones.Count > 0;
    }

    public static Transform Bone(string name) => Bones.TryGetValue(name, out var bone) ? bone : null;

    /// <summary>A bone's local position when the bike was found, before the game or a mod moved it.</summary>
    public static Vector3? RestPosition(Transform bone) => bone != null && Rest.TryGetValue(bone.Pointer, out var rest) ? rest.Position : null;

    /// <summary>Call before moving a bone. Not every channel is animated, so without Restore() a move would add up frame after frame.</summary>
    public static void Touch(Transform bone)
    {
        if (Touched.All(t => t.Bone.Pointer != bone.Pointer))
        {
            var position = bone.localPosition;
            var rotation = bone.localRotation;
            if (!Finite(position) || !Finite(rotation))
            {
                // A broken channel the animation doesn't write would otherwise be restored broken every frame.
                (position, rotation) = Rest.TryGetValue(bone.Pointer, out var rest) ? rest : (Vector3.zero, Quaternion.identity);
            }

            Touched.Add((bone, position, rotation));
        }
    }

    public static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    public static bool Finite(Quaternion q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);

    /// <summary>A moved bone went NaN or infinite, which makes the whole rider vanish.</summary>
    public static bool PoseBroken => Touched.Any(t => t.Bone != null && (!Finite(t.Bone.localPosition) || !Finite(t.Bone.localRotation)));

    public static void Restore()
    {
        foreach (var (bone, position, rotation) in Touched)
        {
            if (bone != null)
            {
                bone.localPosition = position;
                bone.localRotation = rotation;
            }
        }

        Touched.Clear();
    }

    /// <summary>The shoulders' IKSolvers keep the hands on the bars.</summary>
    public static void ArmIk(bool on)
    {
        foreach (var solver in ArmSolvers)
        {
            if (solver != null && solver.enabled != on)
            {
                solver.enabled = on;
            }
        }
    }

    public static void BeforePose()
    {
        foreach (var f in Followers)
        {
            if (f.Source != null)
            {
                f.SourcePosition = f.Source.position;
                f.SourceRotation = f.Source.rotation;
            }
        }
    }

    public static void AfterPose()
    {
        foreach (var f in Followers)
        {
            if (f.Source == null || f.Driven == null)
            {
                continue;
            }

            var turn = f.Source.rotation * Quaternion.Inverse(f.SourceRotation);
            f.Driven.position = f.Source.position + turn * (f.Driven.position - f.SourcePosition);
            f.Driven.rotation = turn * f.Driven.rotation;
        }
    }
}
