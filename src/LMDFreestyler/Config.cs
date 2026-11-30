using MelonLoader;
using MelonLoader.Preferences;
using MelonLoader.Utils;

namespace LMDFreestyler;

/// <summary>UserData\LMDFreestyler.cfg. F11 reloads it.</summary>
internal static class Config
{
    private static MelonPreferences_Category _category;
    private static MelonPreferences_Entry<bool> _enabled;
    private static MelonPreferences_Entry<bool> _styleBailOnLanding;
    private static MelonPreferences_Entry<bool> _spinAssist;
    private static MelonPreferences_Entry<float> _deadzone;
    private static MelonPreferences_Entry<bool> _crashDetails;

    public static bool Enabled
    {
        get => _enabled.Value;
        set => _enabled.Value = value;
    }

    public static bool StyleBailOnLanding => _styleBailOnLanding.Value;

    // Fixed so every rider plays by the same rules.
    public const float LandingCrashAngle = 75f; // degrees off the ground past which a landing is a crash
    public const float MaxFlipRate = 260f; // deg/s on the most agile bike
    public const float MinFlipRate = 150f; // deg/s on the least agile bike
    public const float StyleBlendSeconds = 0.15f;

    public static bool SpinAssist => _spinAssist.Value;
    public static float Deadzone => _deadzone.Value;
    public static bool CrashDetails => _crashDetails.Value;

    public static void Init()
    {
        _category = MelonPreferences.CreateCategory("LMDFreestyler", "LMD Freestyler");
        _category.SetFilePath(Path.Combine(MelonEnvironment.UserDataDirectory, "LMDFreestyler.cfg"));
        _enabled = _category.CreateEntry("Enabled", true, description: "Freestyle control on or off at game start. F8 switches it while playing.");
        _styleBailOnLanding = _category.CreateEntry("StyleBailOnLanding", true, "Crash on Held Trick", description: "Still holding a style at touchdown is a crash.");
        _spinAssist = _category.CreateEntry("SpinAssist", true, "Spin Assist", "On, a flip or 360 keeps turning when you let go of the stick: push the other way to slow it down. Off, the bike turns only while you hold the stick, as fast as you push it, and stops when you let go.");
        _deadzone = _category.CreateEntry("Deadzone", 0.2f, "Stick Dead Zone", "Stick travel that is ignored, from 0.1 to 0.3.", validator: new ValueRange<float>(0.1f, 0.3f));
        _crashDetails = _category.CreateEntry("CrashDetails", false, "Crash Details", "Every crash also logs the game's and the drawn bike's rotations, the contact (normal, what was hit), the speeds and the time since the wheels were last down, and saves the last 2.5 s as a CSV in UserData\\LMDFreestyler-crashes. For tracking down unfair crashes.");
        _category.SaveToFile(false);
    }

    public static void Changed(Action switched)
    {
        _enabled.OnEntryValueChanged.Subscribe((_, _) => switched());
    }

    public static void Reload()
    {
        _category.LoadFromFile(false);
    }
}
