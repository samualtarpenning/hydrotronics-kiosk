using Hydroponics.Core.Connection;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hydroponics.ApiClient.SignalR;

public static class HubConnectionStateMapper
{
    public static LiveConnectionState Map(HubConnectionState state) => state switch
    {
        HubConnectionState.Connected => LiveConnectionState.Connected,
        HubConnectionState.Connecting => LiveConnectionState.Connecting,
        HubConnectionState.Reconnecting => LiveConnectionState.Reconnecting,
        _ => LiveConnectionState.Disconnected
    };
}
