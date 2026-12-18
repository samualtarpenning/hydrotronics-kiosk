namespace Hydroponics.Core.Api;

public class HydroponicsClientException : Exception
{
    public HydroponicsClientException(string message) : base(message)
    {
    }

    public HydroponicsClientException(string message, Exception inner) : base(message, inner)
    {
    }
}

public sealed class HydroponicsNotFoundException : HydroponicsClientException
{
    public HydroponicsNotFoundException(string message) : base(message)
    {
    }
}

public sealed class HydroponicsConflictException : HydroponicsClientException
{
    public HydroponicsConflictException(string message) : base(message)
    {
    }
}

/// <summary>The HTTP call failed or returned a status this client does not map to a more specific exception.</summary>
public sealed class HydroponicsApiException : HydroponicsClientException
{
    public HydroponicsApiException(int statusCode, string? responseBody, string message)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public HydroponicsApiException(int statusCode, string? responseBody, string message, Exception inner)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public int StatusCode { get; }

    public string? ResponseBody { get; }
}
