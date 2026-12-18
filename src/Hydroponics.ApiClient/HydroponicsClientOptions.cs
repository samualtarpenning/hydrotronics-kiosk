namespace Hydroponics.ApiClient;

public sealed class HydroponicsClientOptions
{
    public const string SectionName = "Hydroponics";

    /// <summary>When true, the process uses <c>MockHydroponicsApi</c> and does not open a socket.</summary>
    public bool UseMock { get; set; } = true;

    public string BaseUrl { get; set; } = "http://192.168.1.112:8080";

    public string ApiKey { get; set; } = "";

    /// <summary>Fahrenheit (default) or Celsius. Readings on the wire stay in Celsius.</summary>
    public string TemperatureUnit { get; set; } = "Fahrenheit";

    public string HubPath { get; set; } = "/hubs/live";
}
