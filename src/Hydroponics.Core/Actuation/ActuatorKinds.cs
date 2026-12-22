namespace Hydroponics.Core.Actuation;

/// <summary>
/// Relay kinds from the dashboard and from <c>ActuatorStateChanged</c>.
/// The live hub may send <c>lights</c> while older payloads send <c>light</c>.
/// </summary>
public static class ActuatorKinds
{
    public const string Light = "light";
    public const string Pump = "pump";
    public const string Fan = "fan";
    public const string Exhaust = "exhaust";

    public static string Canonical(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind))
            return "";
        return kind.Trim().ToLowerInvariant() switch
        {
            "light" or "lights" => Light,
            "pump" or "pumps" => Pump,
            "fan" or "fans" => Fan,
            "exhaust" => Exhaust,
            _ => kind.Trim().ToLowerInvariant()
        };
    }

    public static bool Matches(string? kind, string expected) =>
        Canonical(kind) == Canonical(expected);

    public static ActuatorId? ToId(string? kind) => Canonical(kind) switch
    {
        Light => ActuatorId.Lights,
        Pump => ActuatorId.Pump,
        Fan => ActuatorId.Fan,
        Exhaust => ActuatorId.Exhaust,
        _ => null
    };
}
