namespace Hydroponics.ApiClient.Mock;

/// <summary>
/// Deterministic stand-in for the DHT11. It is not a plant model. pH and air quality stay absent
/// because those sensors are not installed.
/// </summary>
public static class SensorSimulation
{
    public static (double TemperatureC, double HumidityPercent) Sample(DateTimeOffset instant)
    {
        var seconds = instant.ToUnixTimeSeconds();
        var temperature = 21.5 + 1.5 * Math.Sin(seconds / 3600.0);
        var humidity = Math.Clamp(60.0 + 5.0 * Math.Sin(seconds / 5400.0 + 1.0), 0, 100);
        return (temperature, humidity);
    }
}
