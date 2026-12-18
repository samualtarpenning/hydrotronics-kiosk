namespace Hydroponics.Core.Actuation;

public static class ActuatorCommandRules
{
    public const int MaxMinutes = 24 * 60;

    public static void RequirePositiveMinutes(int minutes, string parameterName)
    {
        if (minutes <= 0 || minutes > MaxMinutes)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                minutes,
                $"Minutes must be between 1 and {MaxMinutes}.");
        }
    }
}
