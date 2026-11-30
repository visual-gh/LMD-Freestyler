using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Tricks;

/// <summary>Two-bone solve that bends the knee in the plane it already bends in, so the foot stays on the pedal under the crouch.</summary>
internal sealed class Limb
{
    private Transform _root;
    private Transform _middle;
    private Transform _end;
    private Vector3 _target;
    private Quaternion _endRotation;

    public static Limb Leg(string side)
    {
        var hip = BikeRig.Bone($"hip_{side}_BindJNT");
        var knee = BikeRig.Bone($"knee_{side}_BindJNT");
        var ankle = BikeRig.Bone($"ankle_{side}_BindJNT");
        return hip == null || knee == null || ankle == null ? null : new Limb { _root = hip, _middle = knee, _end = ankle };
    }

    /// <summary>Call before the pose with what the pose will do to the pedal.</summary>
    public void Note(Vector3 endMove)
    {
        BikeRig.Touch(_root);
        BikeRig.Touch(_middle);
        BikeRig.Touch(_end);
        _target = _end.position + endMove;
        _endRotation = _end.rotation;
    }

    public void Solve()
    {
        var upper = Vector3.Distance(_root.position, _middle.position);
        var lower = Vector3.Distance(_middle.position, _end.position);
        var reach = Mathf.Clamp(Vector3.Distance(_root.position, _target), Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
        var toRoot = _root.position - _middle.position;
        var toEnd = _end.position - _middle.position;
        var plane = Vector3.Cross(toEnd, toRoot);
        if (plane.sqrMagnitude > 1e-8f)
        {
            var wanted = Mathf.Acos(Mathf.Clamp((upper * upper + lower * lower - reach * reach) / (2f * upper * lower), -1f, 1f)) * Mathf.Rad2Deg;
            _middle.rotation = Quaternion.AngleAxis(Vector3.Angle(toRoot, toEnd) - wanted, plane) * _middle.rotation;
        }

        _root.rotation = Quaternion.FromToRotation(_end.position - _root.position, _target - _root.position) * _root.rotation;
        _end.rotation = _endRotation;
    }
}
