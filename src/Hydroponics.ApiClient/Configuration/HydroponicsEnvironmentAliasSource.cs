using Microsoft.Extensions.Configuration;

namespace Hydroponics.ApiClient.Configuration;

/// <summary>
/// Maps the short environment variable names onto the Hydroponics configuration section.
/// The host also loads the standard <c>Hydroponics__*</c> variables. A variable that is
/// present, including an empty string, overrides appsettings.
/// </summary>
public sealed class HydroponicsEnvironmentAliasSource : IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => new Provider();

    private sealed class Provider : ConfigurationProvider
    {
        public override void Load()
        {
            Map("HYDROPONICS_BASE_URL", "Hydroponics:BaseUrl", static value => value);
            Map("HYDROPONICS_API_KEY", "Hydroponics:ApiKey", static value => value);
            Map("HYDROPONICS_USE_MOCK", "Hydroponics:UseMock", NormalizeBool);
            Map("HYDROPONICS_TEMPERATURE_UNIT", "Hydroponics:TemperatureUnit", static value => value);
            Map("HYDROPONICS_HUB_PATH", "Hydroponics:HubPath", static value => value);
            Map("HYDROPONICS_AIR_NEAR_FRACTION", "Hydroponics:AirQuality:NearFraction", static value => value);
            Map("HYDROPONICS_AIR_BASELINE_POINTS", "Hydroponics:AirQuality:MinimumBaselinePoints", static value => value);
            Map("HYDROPONICS_AIR_BASELINE_MINUTES", "Hydroponics:AirQuality:MinimumBaselineMinutes", static value => value);
        }

        private void Map(string variable, string key, Func<string, string> normalize)
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (value is null)
                return;

            Data[key] = normalize(value.Trim());
        }

        private static string NormalizeBool(string value) => value.ToLowerInvariant() switch
        {
            "1" or "yes" or "y" or "on" => "true",
            "0" or "no" or "n" or "off" => "false",
            _ => value
        };
    }
}
