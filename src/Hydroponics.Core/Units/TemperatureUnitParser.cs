namespace Hydroponics.Core.Units;

public static class TemperatureUnitParser
{
    public static TemperatureUnit ParseOrDefault(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return TemperatureUnit.Fahrenheit;

        return text.Trim().ToLowerInvariant() switch
        {
            "c" or "celsius" or "°c" or "degc" => TemperatureUnit.Celsius,
            "f" or "fahrenheit" or "°f" or "degf" => TemperatureUnit.Fahrenheit,
            _ => TemperatureUnit.Fahrenheit
        };
    }
}
