namespace Hydroponics.ApiClient.Http;

public sealed class ActuatorCommandBody
{
    public string Command { get; set; } = "";

    public bool? On { get; set; }

    public int? Minutes { get; set; }

    public int? OnMinutes { get; set; }

    public int? OffMinutes { get; set; }
}

public sealed class PowerCommand
{
    public bool On { get; set; }
}

public sealed class ManualOverrideCommand
{
    public bool On { get; set; }

    public int ExpiresInSeconds { get; set; }
}

public sealed class TimedRunCommand
{
    public int Minutes { get; set; }
}

public sealed class CycleCommand
{
    public int OnMinutes { get; set; }

    public int OffMinutes { get; set; }
}

public sealed class ExtendTimerCommand
{
    public int AdditionalMinutes { get; set; }
}

public sealed class SetActiveStageCommand
{
    public string StageId { get; set; } = "";
}
