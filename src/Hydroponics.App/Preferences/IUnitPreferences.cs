using Hydroponics.ApiClient;
using Hydroponics.Core.Units;
using Microsoft.Extensions.Options;

namespace Hydroponics.App.Preferences;

public interface IUnitPreferences
{
    TemperatureUnit TemperatureUnit { get; }
}

public sealed class ConfiguredUnitPreferences : IUnitPreferences
{
    public ConfiguredUnitPreferences(IOptions<HydroponicsClientOptions> options)
    {
        TemperatureUnit = TemperatureUnitParser.ParseOrDefault(options.Value.TemperatureUnit);
    }

    public TemperatureUnit TemperatureUnit { get; }
}
