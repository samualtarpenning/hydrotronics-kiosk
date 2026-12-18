namespace Hydroponics.Core.Readings;

/// <summary>
/// Metrics the UI asks the backend for. Installed today: DHT11 air temperature and humidity,
/// Atlas EZO pH, and VPD derived from temperature and humidity.
/// EC, CO2, solution temperature, reservoir level, dissolved oxygen and DLI are not installed.
/// The MQ135 reading is metric <c>airQuality</c>, unit <c>counts</c>, range 0 to 1023.
/// History queries also accept <c>airquality</c> and <c>air_quality</c>. The current-readings
/// mock still reports it not installed until a device is registered.
/// </summary>
public enum MetricId
{
    Temperature = 0,
    Humidity = 1,
    Ph = 2,
    AirQuality = 3,
    Vpd = 4,
    Ec = 5,
    Co2 = 6,
    SolutionTemperature = 7,
    ReservoirLevel = 8,
    Dli = 9,
    DissolvedOxygen = 10
}
