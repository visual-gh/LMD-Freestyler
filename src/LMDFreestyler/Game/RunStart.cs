using HarmonyLib;
using Il2Cpp;

namespace LMDFreestyler.Game;

internal static class RunStart
{
    // A ride's start and the pause menu's restart go through this, but not a respawn, which is the same run.
    [HarmonyPatch(typeof(ObjectPublicBoGaObInSiStObDi2LiUnique), nameof(ObjectPublicBoGaObInSiStObDi2LiUnique.Method_Public_Void_GameMode_EnumPublicSealedva5v2_String_Int32_PDM_0))]
    private static class RunSetup
    {
        private static void Postfix()
        {
            try
            {
                Control.PitchControl.RefreshRate();
            }
            catch (Exception e)
            {
                // Never throw inside the game's run setup.
                Mod.Log.Warning("run start: " + e.Message);
            }
        }
    }
}
