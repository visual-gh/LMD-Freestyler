using System.Runtime.InteropServices;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>XInput pads and the keyboard, read once per frame. The game's default steering doesn't use stick Y.</summary>
internal static class StickInput
{
    public const ushort TrickUp = 0x0001;
    public const ushort TrickDown = 0x0002;
    public const ushort TrickLeft = 0x0004;
    public const ushort TrickRight = 0x0008;
    private const ushort LeftShoulder = 0x0100;
    private const ushort RightShoulder = 0x0200;

    private const float TrickStick = 0.5f; // a diagonal past this holds two directions

    private static bool _unavailable;
    private static bool _claimed;
    private static bool _jumpArmed;
    private static bool _startPress;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint userIndex, out XInputState state);

    private static int _pads;
    private static uint _probe;
    private static float _nextProbe;

    // XInputGetState on an empty slot is slow. Empty slots are probed one at a time, every 0.25 s.
    private static bool Read(uint slot, out XInputState state)
    {
        var bit = 1 << (int)slot;
        var probe = false;
        if (slot == _probe && UnityEngine.Time.unscaledTime >= _nextProbe)
        {
            probe = true;
            _probe = (_probe + 1) & 3;
            _nextProbe = UnityEngine.Time.unscaledTime + 0.25f;
        }

        if ((_pads & bit) == 0 && !probe)
        {
            state = default;
            return false;
        }

        if (XInputGetState(slot, out state) == 0)
        {
            _pads |= bit;
            return true;
        }

        _pads &= ~bit;
        return false;
    }

    /// <summary>-1..1 per axis, right and up positive, after the dead zone.</summary>
    public static Vector2 Stick { get; private set; }

    public static bool Lean { get; private set; }

    /// <summary>LB is held with the pad steering by screen: the game steers from the stick's sideways part alone.</summary>
    public static bool LeanOwnsSteering { get; private set; }

    public static ushort KeyTricks { get; private set; }

    public static ushort StickTricks { get; private set; }

    /// <summary>Jump is held and was pressed after the ride could take input, so a press held through a crash or pause doesn't pop.</summary>
    public static bool Jump { get; private set; }

    public static bool JumpStartsRun { get; private set; }

    public static bool TakeStartPress()
    {
        var pressed = _startPress;
        _startPress = false;
        return pressed;
    }

    public static bool JumpArmed(bool armed, bool held, bool live) => live && (armed || !held);

    public static void Poll()
    {
        ushort buttons = 0;
        var raw = Vector2.zero;
        var rawRight = Vector2.zero;
        if (!_unavailable)
        {
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    if (Read(i, out var state))
                    {
                        buttons |= state.Buttons;
                        var s = new Vector2(state.ThumbLX, state.ThumbLY) / 32767f;
                        if (s.sqrMagnitude > raw.sqrMagnitude)
                        {
                            raw = s;
                        }

                        var r = new Vector2(state.ThumbRX, state.ThumbRY) / 32767f;
                        if (r.sqrMagnitude > rawRight.sqrMagnitude)
                        {
                            rawRight = r;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _unavailable = true;
                Mod.Log.Warning("XInput not available, gamepad controls disabled");
            }
        }

        // Mirrored Mode flips the picture and the game's steering, not the pad: sideways is flipped here so spins and tabletops follow the screen.
        var mirrored = GameState.Mirrored;
        var keys = new Vector2(
            (Input.GetKey(KeyCode.L) ? 1f : 0f) - (Input.GetKey(KeyCode.J) ? 1f : 0f),
            (Input.GetKey(KeyCode.I) ? 1f : 0f) - (Input.GetKey(KeyCode.K) ? 1f : 0f));
        Stick = Shape(Mirror(keys.sqrMagnitude > 0f ? keys : raw, mirrored), Config.Deadzone);
        _claimed = ClaimsBoth(buttons, PitchControl.WheelUp, _claimed);
        Lean = LeanHeld(buttons, Input.GetKey(KeyCode.U), _claimed);
        LeanOwnsSteering = Lean && keys == Vector2.zero && GameState.ScreenSteering;
        // Jump only works in LMD Custom Rides' rides. In base-game runs a pop could open lines that don't exist.
        var jump = JumpHeld(buttons, Input.GetKey(KeyCode.O), _claimed) && CustomRide.Now;
        var live = GameState.JumpCounts;
        _jumpArmed = JumpArmed(_jumpArmed, jump, live);
        Jump = jump && _jumpArmed;
        JumpStartsRun = Jump && GameState.WaitingForFirstInput;
        _startPress = live && (_startPress || JumpStartsRun);
        KeyTricks = (ushort)((Input.GetKey(KeyCode.T) ? TrickUp : 0) | (Input.GetKey(KeyCode.G) ? TrickDown : 0) |
                             (Input.GetKey(mirrored ? KeyCode.H : KeyCode.F) ? TrickLeft : 0) | (Input.GetKey(mirrored ? KeyCode.F : KeyCode.H) ? TrickRight : 0));
        StickTricks = StickTricksOf(buttons, Shape(Mirror(rawRight, mirrored), Config.Deadzone));
    }

    public static Vector2 Mirror(Vector2 stick, bool mirrored) => mirrored ? new Vector2(-stick.x, stick.y) : stick;

    /// <summary>The right stick picks a trick on its own, except while LB + RB is held (LMD Alt Camera's chord).</summary>
    public static ushort StickTricksOf(ushort buttons, Vector2 stick) =>
        (buttons & (LeftShoulder | RightShoulder)) == (LeftShoulder | RightShoulder) ? (ushort)0 : TricksOf(stick);

    public static ushort TricksOf(Vector2 stick) =>
        (ushort)((stick.y > TrickStick ? TrickUp : 0) | (stick.y < -TrickStick ? TrickDown : 0) |
                 (stick.x < -TrickStick ? TrickLeft : 0) | (stick.x > TrickStick ? TrickRight : 0));

    public static Vector2 Shape(Vector2 raw, float deadzone)
    {
        var magnitude = Mathf.Min(1f, raw.magnitude);
        return magnitude <= deadzone ? Vector2.zero : raw.normalized * ((magnitude - deadzone) / (1f - deadzone));
    }

    /// <summary>LB + RB is the camera chord except with a wheel up, because a wheelie holds LB and a pop from it needs RB. The pair
    /// stays the rider's until one is let go, or a wheelie coming down mid-hold would read as a release and pop.</summary>
    public static bool ClaimsBoth(ushort buttons, bool wheelUp, bool claimed) =>
        (buttons & (LeftShoulder | RightShoulder)) == (LeftShoulder | RightShoulder) && (wheelUp || claimed);

    public static bool LeanHeld(ushort buttons, bool key, bool claimed) =>
        key || ((buttons & LeftShoulder) != 0 && ((buttons & RightShoulder) == 0 || claimed));

    public static bool JumpHeld(ushort buttons, bool key, bool claimed) =>
        key || ((buttons & RightShoulder) != 0 && ((buttons & LeftShoulder) == 0 || claimed));
}
