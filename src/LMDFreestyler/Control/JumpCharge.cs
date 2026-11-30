using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>Hold to preload, release to pop. Kept apart from Unity so SelfCheck can run it.</summary>
internal sealed class JumpCharge
{
    private const float Gravity = 12.5f; // m/s², the game's m_gravity
    private const float MaxHold = 0.4f;
    private const float TapShare = 0.35f; // of the full height, enough to hop a root without replacing the preload
    private const float TapSeconds = 0.1f;

    private float _hold;
    private bool _charging;

    public float Crouch => _hold / MaxHold;

    /// <summary>A held preload costs the sprint, so crouching can't be the fast way down. A tap costs nothing.</summary>
    public bool CostsSprint => _charging && _hold >= TapSeconds;

    public static float PopSpeed(float height) => Mathf.Sqrt(2f * Gravity * height);

    /// <summary>Either wheel on the ground is enough. Wheelies and stoppies pop too.</summary>
    public static bool Loaded(bool airborne, float front, float rear) => !airborne && (front > 0f || rear > 0f);

    /// <summary>A step with no load on either wheel is a flicker. It neither loses the hold nor pops.</summary>
    public float Step(float dt, bool held, bool loaded, float fullHeight)
    {
        if (held)
        {
            _charging = true;
            _hold = Mathf.Min(_hold + dt, MaxHold);
            return 0f;
        }

        if (!loaded)
        {
            return 0f;
        }

        var pop = _charging ? PopSpeed(fullHeight * Mathf.Lerp(TapShare, 1f, Crouch)) : 0f;
        Reset();
        return pop;
    }

    public void Reset()
    {
        _hold = 0f;
        _charging = false;
    }
}
