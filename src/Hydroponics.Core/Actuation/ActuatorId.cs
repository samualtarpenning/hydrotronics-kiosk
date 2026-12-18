namespace Hydroponics.Core.Actuation;

/// <summary>
/// Outputs the controller can switch. Every device is on/off only: no dimming and no speed.
/// </summary>
public enum ActuatorId
{
    Lights = 0,
    Pump = 1,
    Fan = 2,
    Exhaust = 3
}
