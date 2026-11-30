using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>An offset on the game's pitch after touchdown, because the game snaps the bike onto the slope. The bike falls onto the
/// second wheel under its weight, then dips on the suspension. The game's motion is taken in as it happens.</summary>
internal sealed class LandingSettle
{
    /// <summary>s. Short enough that a landing never reads as slow. Also how long a landing is judged for.</summary>
    public const float MaxSeconds = 0.3f;

    private const float SecondsAtReference = 0.2f;
    private const float ReferenceAngle = 25f;
    private const float MinSeconds = 0.08f;

    private const float Gravity = 1100f; // deg/s² the nose falls at from level, about twice a real bike so it doesn't read as slow
    private const float LeastPull = 0.35f;
    private const float Absorbed = 0.3f; // share of the contact speed the suspension takes, and tyres and legs take the rest

    // A dip of 1 to 2 degrees that comes back in about 0.15 s.
    private const float SuspensionRate = 25f;
    private const float SuspensionDamping = 0.7f;

    private const float Done = 0.05f;
    private const float DoneSpeed = 2f;

    private float _speed;
    private float _elapsed;
    private float _lastPitch;
    private bool _active;
    private bool _down;
    private float _side;

    /// <summary>Degrees still to come down.</summary>
    public float Offset { get; private set; }

    public bool Active => _active;

    /// <summary>Rough length of a landing this far off, which times the pivot offset's fade.</summary>
    public static float Seconds(float angle) => Mathf.Clamp(SecondsAtReference * Mathf.Abs(angle) / ReferenceAngle, MinSeconds, MaxSeconds);

    public void Begin(float flightPitch, float gamePitch)
    {
        Offset = Mathf.DeltaAngle(gamePitch, flightPitch);
        _lastPitch = gamePitch;
        _speed = 0f;
        _elapsed = 0f;
        _active = true;
        _down = false;
        _side = Mathf.Abs(Offset) < Done ? 0f : Mathf.Sign(Offset);
    }

    public float Step(float dt, float gamePitch)
    {
        if (!_active)
        {
            return 0f;
        }

        Offset += Mathf.DeltaAngle(gamePitch, _lastPitch);
        _lastPitch = gamePitch;
        _elapsed += dt;

        if (!_down && _side == 0f && Mathf.Abs(Offset) >= Done)
        {
            _side = Mathf.Sign(Offset);
        }

        if (!_down && _side == 0f)
        {
            // Nothing to come down yet.
        }
        else if (!_down)
        {
            var pull = Gravity * Mathf.Max(LeastPull, Mathf.Cos(Offset * Mathf.Deg2Rad));
            _speed -= _side * pull * dt;
            var next = Offset + _speed * dt;
            if (Mathf.Sign(next) != _side || next == 0f)
            {
                _down = true;
                _speed *= Absorbed;
                next = 0f;
            }

            Offset = next;
        }
        else
        {
            _speed += (-SuspensionRate * SuspensionRate * Offset - 2f * SuspensionDamping * SuspensionRate * _speed) * dt;
            Offset += _speed * dt;
        }

        if (((_down || _side == 0f) && _elapsed > MinSeconds && Mathf.Abs(Offset) < Done && Mathf.Abs(_speed) < DoneSpeed) || _elapsed > MaxSeconds * 2f)
        {
            Reset();
        }

        return Offset;
    }

    public void Reset()
    {
        Offset = 0f;
        _speed = 0f;
        _active = false;
    }
}
