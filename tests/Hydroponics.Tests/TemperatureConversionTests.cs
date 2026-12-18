using Hydroponics.Core.Readings;
using Hydroponics.Core.Units;

namespace Hydroponics.Tests;

public class TemperatureConversionTests
{
    [Fact]
    public void Fahrenheit_is_the_default_when_the_setting_is_missing()
    {
        Assert.Equal(TemperatureUnit.Fahrenheit, TemperatureUnitParser.ParseOrDefault(null));
        Assert.Equal(TemperatureUnit.Fahrenheit, TemperatureUnitParser.ParseOrDefault("  "));
        Assert.Equal(TemperatureUnit.Fahrenheit, TemperatureUnitParser.ParseOrDefault("Fahrenheit"));
        Assert.Equal(TemperatureUnit.Celsius, TemperatureUnitParser.ParseOrDefault("celsius"));
        Assert.Equal(TemperatureUnit.Celsius, TemperatureUnitParser.ParseOrDefault("°C"));
    }

    [Theory]
    [InlineData(0, 32)]
    [InlineData(100, 212)]
    [InlineData(22, 71.6)]
    [InlineData(-40, -40)]
    public void Celsius_converts_to_Fahrenheit(double celsius, double fahrenheit)
    {
        Assert.Equal(fahrenheit, TemperatureConverter.ToFahrenheit(celsius), 5);
        Assert.Equal(celsius, TemperatureConverter.ToCelsius(fahrenheit), 5);
    }

    [Fact]
    public void Convert_is_a_no_op_when_the_units_match()
    {
        Assert.Equal(18.5, TemperatureConverter.Convert(18.5, TemperatureUnit.Celsius, TemperatureUnit.Celsius), 5);
    }

    [Fact]
    public void Missing_sensor_formats_as_no_data()
    {
        var reading = new MetricReading
        {
            Metric = MetricId.Ph,
            Value = null,
            Unit = "pH",
            Quality = ReadingQuality.NoData
        };

        Assert.Equal("No data", MeasurementDisplay.Format(reading, TemperatureUnit.Fahrenheit));
        Assert.Equal("No data", MeasurementDisplay.FormatTemperature(null, TemperatureUnit.Fahrenheit));
    }

    [Fact]
    public void Temperature_display_uses_the_selected_unit_and_keeps_storage_in_celsius()
    {
        var reading = new MetricReading
        {
            Metric = MetricId.Temperature,
            Value = 22,
            Unit = "C",
            Quality = ReadingQuality.Ok
        };

        Assert.Equal("71.6 °F", MeasurementDisplay.Format(reading, TemperatureUnit.Fahrenheit));
        Assert.Equal("22.0 °C", MeasurementDisplay.Format(reading, TemperatureUnit.Celsius));
        Assert.Equal("°F", TemperatureConverter.Symbol(TemperatureUnit.Fahrenheit));
        Assert.Equal("°C", TemperatureConverter.Symbol(TemperatureUnit.Celsius));
    }

    [Fact]
    public void Vpd_matches_the_requirements_example()
    {
        // 22 °C / 60 % RH → about 1.06 kPa, from the requirements notes.
        var vpd = ClimateMath.VaporPressureDeficitKpa(22, 60);
        Assert.Equal(1.06, vpd, 2);
    }
}
