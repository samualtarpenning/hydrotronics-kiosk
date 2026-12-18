using System.Globalization;
using Hydroponics.Core.Readings;

namespace Hydroponics.Core.Units;

/// <summary>
/// Formats a reading for the UI. Missing sensors become the words "No data" rather than a zero or a dash that could be mistaken for a real measurement.
/// </summary>
public static class MeasurementDisplay
{
    public static string FormatTemperature(double? celsius, TemperatureUnit unit)
    {
        if (celsius is null)
            return "No data";

        var value = unit == TemperatureUnit.Fahrenheit
            ? TemperatureConverter.ToFahrenheit(celsius.Value)
            : celsius.Value;
        return string.Create(CultureInfo.InvariantCulture, $"{value:0.0} {TemperatureConverter.Symbol(unit)}");
    }

    public static string Format(MetricReading reading, TemperatureUnit temperatureUnit)
    {
        if (!reading.Installed || reading.Quality is ReadingQuality.NotInstalled)
            return "Not installed";

        if (reading.Quality is ReadingQuality.NoData || reading.Value is null)
            return "No data";

        if (reading.Quality is ReadingQuality.Fault)
            return "Fault";

        if (reading.Metric == MetricId.Temperature)
            return FormatTemperature(reading.Value, temperatureUnit);

        var suffix = reading.Quality == ReadingQuality.Stale ? " (stale)" : "";
        return string.Create(CultureInfo.InvariantCulture, $"{reading.Value.Value:0.##} {reading.Unit}{suffix}");
    }
}
