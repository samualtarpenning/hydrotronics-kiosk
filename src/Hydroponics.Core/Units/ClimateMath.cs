namespace Hydroponics.Core.Units;

/// <summary>
/// Derived climate values. VPD uses the August–Roche–Magnus approximation cited in the
/// requirements notes: SVP = 0.6108 · exp(17.27 · T / (T + 237.3)) kPa, T in °C.
/// </summary>
public static class ClimateMath
{
    public static double SaturationVaporPressureKpa(double temperatureCelsius)
    {
        return 0.6108 * Math.Exp(17.27 * temperatureCelsius / (temperatureCelsius + 237.3));
    }

    public static double VaporPressureDeficitKpa(double temperatureCelsius, double relativeHumidityPercent)
    {
        var rh = Math.Clamp(relativeHumidityPercent, 0, 100);
        return SaturationVaporPressureKpa(temperatureCelsius) * (1.0 - rh / 100.0);
    }
}
