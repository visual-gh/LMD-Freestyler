using LMDFreestyler.Control;
using LMDFreestyler.Game;
using LMDFreestyler.Tricks;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(LMDFreestyler.Mod), "LMD Freestyler", LMDFreestyler.Mod.Version, "Visual")]
[assembly: MelonGame("Megagon Industries", "Lonely Mountains: Downhill")]

namespace LMDFreestyler;

public class Mod : MelonMod
{
    public const string Version = "1.0.0";

    internal static MelonLogger.Instance Log { get; private set; }

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        Config.Init();
        Log.Msg("LMD Freestyler " + Version + (Config.Enabled ? " on" : " off") + " (UserData\\LMDFreestyler.cfg).");
        Config.Changed(() => Switched());
        CrashLog.PatchExtras(HarmonyInstance);
    }

    public override void OnUpdate()
    {
        if (Input.GetKeyDown(KeyCode.F8))
        {
            Config.Enabled = !Config.Enabled;
        }

        if (Input.GetKeyDown(KeyCode.F11))
        {
            Config.Reload();
            Log.Msg("Settings reloaded.");
            PitchControl.RefreshRate();
        }

        if (!Config.Enabled)
        {
            return;
        }

        BikeRig.Restore();
        PitchControl.ReleaseCamera();
        StickInput.Poll();
        Styles.Update();
    }

    // By F8, the Mods page or a reloaded config. Off leaves nothing behind on the bike or the rider.
    private static void Switched()
    {
        Log.Msg("Freestyle " + (Config.Enabled ? "on." : "off."));
        if (!Config.Enabled)
        {
            Styles.Reset();
            Rider.Reset();
            PitchControl.ReleaseCamera();
            TrickTracker.Reset();
            PitchControl.Reset();
        }
    }

    public override void OnLateUpdate()
    {
        if (Config.Enabled)
        {
            Rider.LateUpdate();
            Styles.LateUpdate();
        }
    }
}
