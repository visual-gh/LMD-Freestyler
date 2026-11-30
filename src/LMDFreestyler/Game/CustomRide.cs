using System.Reflection;
using MelonLoader;

namespace LMDFreestyler.Game;

/// <summary>Whether this ride is one of LMD Custom Rides' (its CustomSession.Active), read by reflection so there is no compile-time
/// reference. The pop only works there. In normal runs it could open lines the game doesn't have.</summary>
internal static class CustomRide
{
    private static PropertyInfo _active;
    private static bool _resolved;

    public static bool Now
    {
        get
        {
            if (!_resolved)
            {
                Resolve();
            }

            if (_active == null)
            {
                return false;
            }

            try
            {
                return (bool)_active.GetValue(null);
            }
            catch (Exception e)
            {
                _active = null;
                Mod.Log.Warning("LMD Custom Rides can't be read, so the pop is off: " + e.GetBaseException().Message);
                return false;
            }
        }
    }

    private static void Resolve()
    {
        _resolved = true;
        try
        {
            var melon = MelonBase.RegisteredMelons.FirstOrDefault(m => m.Info.Name == "LMD Custom Rides");
            _active = melon?.GetType().Assembly.GetType("LMDCustomRides.Game.CustomSession")?.GetProperty("Active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (melon != null && _active == null)
            {
                Mod.Log.Warning("Found LMD Custom Rides but not its ride, so the pop is off.");
            }
        }
        catch (Exception e)
        {
            Mod.Log.Warning("Couldn't look for LMD Custom Rides, so the pop is off: " + e.GetBaseException().Message);
        }
    }
}
