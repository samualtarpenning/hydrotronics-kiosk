using Hydroponics.ApiClient.Camera;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.ApiClient.SignalR;
using Hydroponics.Core.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace Hydroponics.ApiClient;

public static class HydroponicsClientServiceCollectionExtensions
{
    public static IServiceCollection AddHydroponicsClients(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<HydroponicsClientOptions>()
            .Bind(configuration.GetSection(HydroponicsClientOptions.SectionName));

        var snapshot = new HydroponicsClientOptions();
        configuration.GetSection(HydroponicsClientOptions.SectionName).Bind(snapshot);

        if (snapshot.UseMock)
        {
            services.AddSingleton<MockHydroponicsApi>();
            services.AddSingleton<IHydroponicsApi>(provider => provider.GetRequiredService<MockHydroponicsApi>());
            services.AddSingleton<ILiveConnection, MockLiveConnection>();
            services.AddSingleton<MockCameraStreamClient>();
            services.AddSingleton<ICameraStreamClient>(provider => provider.GetRequiredService<MockCameraStreamClient>());
            return services;
        }

        services.AddHttpClient<IHydroponicsApi, HttpHydroponicsApi>((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<HydroponicsClientOptions>>().Value;
                client.BaseAddress = NormalizeBaseAddress(options.BaseUrl);
                // The resilience handler owns timeouts. A finite HttpClient.Timeout would cancel the pipeline early.
                client.Timeout = Timeout.InfiniteTimeSpan;
                if (!string.IsNullOrEmpty(options.ApiKey))
                    client.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", options.ApiKey);
            })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 3;
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(4);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(20);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
                // A replayed POST would extend a timer twice or acknowledge twice. Reads still retry.
                options.Retry.DisableForUnsafeHttpMethods();
            });

        services.AddSingleton<ILiveConnection, SignalRLiveConnection>();
        services.AddSingleton<ICameraStreamClient, HttpCameraStreamClient>();
        return services;
    }

    public static Uri NormalizeBaseAddress(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            throw new InvalidOperationException($"Hydroponics:BaseUrl '{baseUrl}' is not an absolute URI.");

        var text = uri.AbsoluteUri.EndsWith('/') ? uri.AbsoluteUri : uri.AbsoluteUri + "/";
        return new Uri(text, UriKind.Absolute);
    }
}
