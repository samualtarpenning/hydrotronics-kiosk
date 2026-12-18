namespace Hydroponics.Core.Units;

/// <summary>
/// Display unit for air temperature. The API and stored readings are always Celsius.
/// Fahrenheit is the device default; Celsius is an optional setting.
/// </summary>
public enum TemperatureUnit
{
    Fahrenheit = 0,
    Celsius = 1
}
