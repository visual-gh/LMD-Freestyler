using Il2CppMegagon.Downhill.Vehicle.Configuration;
using Il2CppMegagon.Downhill.Vehicle.Controller;
using LMDFreestyler.Game;
using UnityEngine;

namespace LMDFreestyler.Control;

/// <summary>Per-bike feel from the bike menu's bars, so players can read it off the screen. Agility sets the turn rate, Stability
/// the spin-up and Jumping the pop height. The Super Bike isn't in the menu and counts as the most agile.</summary>
internal static class Agility
{
    private const float MaxBar = 6f;
    private const float LightSpinUp = 0.4f;
    private const float HeavySpinUp = 0.6f;
    private const float LowestPop = 0.35f;
    private const float HighestPop = 0.8f;

    // Better Flying Control raises the game's air steering 2.7 times, which makes a flip too fast to land on purpose.
    private const float MaxAirControlRatio = 1.5f;

    public static float Normalized(int vehicleId, int bar) =>
        vehicleId == GameState.SuperBikeVehicleId ? 1f : Mathf.Clamp01(bar / MaxBar);

    public static float Rate(float agility, float min, float max) => Mathf.Lerp(min, max, Mathf.Clamp01(agility));

    /// <summary>Seconds of full stick to reach the top rate.</summary>
    public static float SpinUp(int stabilityBar) => Mathf.Lerp(LightSpinUp, HeavySpinUp, Mathf.Clamp01(stabilityBar / MaxBar));

    /// <summary>Metres a full preload pops the bike.</summary>
    public static float PopHeight(int jumpingBar) => Mathf.Lerp(LowestPop, HighestPop, Mathf.Clamp01(jumpingBar / MaxBar));

    public static float CurrentAirRate(BikeLocomotion ridden, float airControlRatio)
    {
        var bike = Ridden(ridden);
        var agility = bike == null ? 0.5f : Normalized(bike.ID, bike.displayProperties.m_agility);
        return Rate(agility, Config.MinFlipRate, Config.MaxFlipRate) * Mathf.Clamp(airControlRatio, 1f, MaxAirControlRatio);
    }

    public static float CurrentSpinUp(BikeLocomotion ridden)
    {
        var bike = Ridden(ridden);
        return SpinUp(bike == null ? 3 : bike.displayProperties.m_stability);
    }

    public static float CurrentPopHeight(BikeLocomotion ridden)
    {
        var bike = Ridden(ridden);
        return PopHeight(bike == null ? 3 : bike.displayProperties.m_jumping);
    }

    // Matched by its riding parameters. A Daily Ride can put the rider on a different bike from the profile's.
    private static VehicleConfiguration Ridden(BikeLocomotion ridden)
    {
        var parameters = GameState.Parameters(ridden);
        var id = GameState.ActiveVehicle;
        VehicleConfiguration fallback = null;
        foreach (var bike in GameState.Vehicles)
        {
            if (bike.locomotionParameter != null && parameters != null && bike.locomotionParameter.Pointer == parameters.Pointer)
            {
                return bike;
            }

            if (bike.ID == id)
            {
                fallback = bike;
            }
        }

        return fallback;
    }
}
