namespace Hydroponics.Core.Units;

/// <summary>
/// Converts between Celsius (the wire and storage unit) and Fahrenheit (the default display unit).
/// </summary>
public static class TemperatureConverter
{
    public static double ToFahrenheit(double celsius) => celsius * 9.0 / 5.0 + 32.0;

    public static double ToCelsius(double fahrenheit) => (fahrenheit - 32.0) * 5.0 / 9.0;

    public static double Convert(double value, TemperatureUnit from, TemperatureUnit to)
    {
        if (from == to)
            return value;

        return to == TemperatureUnit.Fahrenheit
            ? ToFahrenheit(value)
            : ToCelsius(value);
    }

    public static string Symbol(TemperatureUnit unit) =>
        unit == TemperatureUnit.Fahrenheit ? "°F" : "°C";
}
