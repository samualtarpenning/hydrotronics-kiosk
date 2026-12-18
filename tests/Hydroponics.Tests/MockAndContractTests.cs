using System.Net;
using System.Text;
using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Configuration;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.ApiClient.SignalR;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hydroponics.Tests;

public class MockAndContractTests
{
    [Fact]
    public void Embedded_stage_profiles_seed_four_stages()
    {
        var catalog = StageProfileLoader.LoadEmbedded();

        Assert.Equal("1.0", catalog.SchemaVersion);
        Assert.Equal(["propagation", "vegetative", "flowering", "fruiting"], catalog.Stages.Select(stage => stage.Id).ToArray());

        var fruiting = catalog.Stages.Single(stage => stage.Id == "fruiting");
        var dayTemp = fruiting.Parameters.Single(parameter => parameter.Id == "air_temp_day_c");
        Assert.Equal(21, dayTemp.Target);
        Assert.Equal(20, dayTemp.RangeLow);
        Assert.Equal(24, dayTemp.RangeHigh);
        Assert.Equal(17, dayTemp.WarningLow);
        Assert.Equal("source", dayTemp.Basis);
        Assert.Equal(0.5, dayTemp.Hysteresis);
        Assert.Equal(300, dayTemp.PersistenceSeconds);
        Assert.Equal("Air temperature, lights on", dayTemp.Label);
        Assert.Contains("engineering judgment", catalog.Stages.SelectMany(stage => stage.Parameters).Select(parameter => parameter.Basis), StringComparer.Ordinal);

        var dissolvedOxygen = fruiting.Parameters.Single(parameter => parameter.Id == "do_mg_l");
        Assert.Null(dissolvedOxygen.RangeHigh);
        Assert.Null(dissolvedOxygen.WarningHigh);
    }

    [Fact]
    public async Task Mock_reports_dht11_readings_and_no_data_for_missing_sensors()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
        var api = new MockHydroponicsApi(clock);
        var current = await api.GetCurrentReadingsAsync(CancellationToken.None);
        var (temperature, humidity) = SensorSimulation.Sample(clock.UtcNow);

        var temp = Metric(current, MetricId.Temperature);
        var rh = Metric(current, MetricId.Humidity);
        var ph = Metric(current, MetricId.Ph);
        var air = Metric(current, MetricId.AirQuality);
        var vpd = Metric(current, MetricId.Vpd);

        Assert.Equal(temperature, temp.Value);
        Assert.Equal(ReadingQuality.Ok, temp.Quality);
        Assert.Equal("C", temp.Unit);
        Assert.Equal(humidity, rh.Value);
        Assert.Equal(ReadingQuality.Ok, rh.Quality);
        Assert.NotNull(ph.Value);
        Assert.Equal(ReadingQuality.Ok, ph.Quality);
        Assert.True(ph.Installed);
        Assert.Null(air.Value);
        Assert.Equal(ReadingQuality.NotInstalled, air.Quality);
        Assert.False(air.Installed);
        Assert.Equal(ReadingQuality.Derived, vpd.Quality);
        Assert.Equal(ClimateMath.VaporPressureDeficitKpa(temperature, humidity), vpd.Value);

        var from = clock.UtcNow.AddHours(-24);
        var to = clock.UtcNow;
        var history = await api.GetHourlyHistoryAsync(MetricId.Temperature, from, to, CancellationToken.None);
        var missing = await api.GetHourlyHistoryAsync(MetricId.Ec, from, to, CancellationToken.None);
        Assert.Equal(24, history.Points.Count);
        Assert.All(history.Points, point => Assert.Equal(ReadingQuality.Ok, point.Quality));
        Assert.All(missing.Points, point =>
        {
            Assert.Null(point.Value);
            Assert.Equal(ReadingQuality.NotInstalled, point.Quality);
        });
        Assert.Empty((await api.GetHourlyHistoryAsync(MetricId.Humidity, to, from, CancellationToken.None)).Points);
    }

    [Fact]
    public async Task Mock_actuators_are_on_off_and_honor_override_run_cycle_cancel_and_extend()
    {
        var clock = new ManualClock();
        var api = new MockHydroponicsApi(clock);

        var lights = await api.SetPowerAsync(ActuatorId.Lights, true, CancellationToken.None);
        Assert.True(lights.IsOn);
        Assert.Equal(ActuatorMode.On, lights.Mode);
        Assert.True(lights.BaselineOn);

        var forcedOff = await api.SetManualOverrideAsync(ActuatorId.Lights, false, TimeSpan.FromMinutes(30), CancellationToken.None);
        Assert.False(forcedOff.IsOn);
        Assert.Equal(ActuatorMode.ManualOverride, forcedOff.Mode);
        Assert.True(forcedOff.BaselineOn);

        clock.Advance(TimeSpan.FromMinutes(30));
        var restored = (await api.GetActuatorsAsync(CancellationToken.None)).Single(item => item.Id == ActuatorId.Lights);
        Assert.True(restored.IsOn);
        Assert.Equal(ActuatorMode.On, restored.Mode);

        var run = await api.StartTimedRunAsync(ActuatorId.Pump, TimeSpan.FromMinutes(10), CancellationToken.None);
        Assert.True(run.IsOn);
        Assert.Equal(ActuatorMode.TimedRun, run.Mode);

        var extended = await api.ExtendTimerAsync(ActuatorId.Pump, TimeSpan.FromMinutes(5), CancellationToken.None);
        Assert.Equal(clock.UtcNow.AddMinutes(15), extended.TimedRunEndsAt);

        clock.Advance(TimeSpan.FromMinutes(12));
        var stillOn = (await api.GetActuatorsAsync(CancellationToken.None)).Single(item => item.Id == ActuatorId.Pump);
        Assert.True(stillOn.IsOn);

        clock.Advance(TimeSpan.FromMinutes(4));
        var finished = (await api.GetActuatorsAsync(CancellationToken.None)).Single(item => item.Id == ActuatorId.Pump);
        Assert.False(finished.IsOn);
        Assert.Equal(ActuatorMode.Off, finished.Mode);

        var cycle = await api.SetRecurringCycleAsync(ActuatorId.Fan, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), CancellationToken.None);
        Assert.True(cycle.IsOn);
        Assert.Equal(300, cycle.CycleOnSeconds);
        Assert.Equal(300, cycle.CycleOffSeconds);

        clock.Advance(TimeSpan.FromMinutes(5));
        var offPhase = (await api.GetActuatorsAsync(CancellationToken.None)).Single(item => item.Id == ActuatorId.Fan);
        Assert.False(offPhase.IsOn);
        Assert.Equal(false, offPhase.CyclePhaseIsOn);

        clock.Advance(TimeSpan.FromMinutes(5));
        var onPhase = (await api.GetActuatorsAsync(CancellationToken.None)).Single(item => item.Id == ActuatorId.Fan);
        Assert.True(onPhase.IsOn);

        var cancelled = await api.CancelTimerAsync(ActuatorId.Fan, CancellationToken.None);
        Assert.False(cancelled.IsOn);
        Assert.Equal(ActuatorMode.Off, cancelled.Mode);
        await Assert.ThrowsAsync<HydroponicsConflictException>(() => api.CancelTimerAsync(ActuatorId.Fan, CancellationToken.None));
        await Assert.ThrowsAsync<HydroponicsConflictException>(() => api.ExtendTimerAsync(ActuatorId.Exhaust, TimeSpan.FromMinutes(1), CancellationToken.None));

        var exhaust = await api.StartTimedRunAsync(ActuatorId.Exhaust, TimeSpan.FromMinutes(20), CancellationToken.None);
        Assert.True(exhaust.IsOn);
        var stopped = await api.CancelTimerAsync(ActuatorId.Exhaust, CancellationToken.None);
        Assert.False(stopped.IsOn);
    }

    [Fact]
    public async Task Mock_seeds_schedules_grow_stage_alarms_and_both_nodes()
    {
        var clock = new ManualClock();
        var api = new MockHydroponicsApi(clock);

        var schedules = await api.GetSchedulesAsync(CancellationToken.None);
        Assert.Contains(schedules, schedule => schedule.Id == "lights-photoperiod" && schedule.Actuator == ActuatorId.Lights);
        Assert.Contains(schedules, schedule => schedule.Id == "pump-daytime" && schedule.Pattern == SchedulePattern.ClockEvents);

        var added = await api.UpsertScheduleAsync(new Schedule
        {
            Id = "exhaust-afternoon",
            Name = "Afternoon exhaust",
            Actuator = ActuatorId.Exhaust,
            Enabled = true,
            Pattern = SchedulePattern.DailyWindow,
            WindowStartLocal = new TimeOnly(12, 0),
            WindowEndLocal = new TimeOnly(16, 0),
            Days = [DayOfWeek.Monday]
        }, CancellationToken.None);
        Assert.Equal("exhaust-afternoon", added.Id);
        await api.DeleteScheduleAsync(added.Id, CancellationToken.None);
        await Assert.ThrowsAsync<HydroponicsNotFoundException>(() => api.DeleteScheduleAsync(added.Id, CancellationToken.None));

        var active = await api.GetActiveStageAsync(CancellationToken.None);
        Assert.Equal("fruiting", active.StageId);
        var vegetative = await api.SetActiveStageAsync("vegetative", CancellationToken.None);
        Assert.Equal("vegetative", vegetative.StageId);
        await Assert.ThrowsAsync<HydroponicsNotFoundException>(() => api.SetActiveStageAsync("winter", CancellationToken.None));

        Assert.Empty(await api.GetAlarmsAsync(false, CancellationToken.None));
        var alarm = api.RaiseSimulated(AlarmSeverity.Warning, "humidity", "Mock warning");
        Assert.Equal(AlarmSeverity.Warning, alarm.Severity);
        var acknowledged = await api.AcknowledgeAlarmAsync(alarm.Id, CancellationToken.None);
        Assert.NotNull(acknowledged.AcknowledgedAt);
        api.ClearSimulated(alarm.Id);
        Assert.Empty(await api.GetAlarmsAsync(false, CancellationToken.None));
        Assert.Single(await api.GetAlarmsAsync(true, CancellationToken.None));

        var health = await api.GetDeviceHealthAsync(CancellationToken.None);
        var sensor = health.Nodes.Single(node => node.Role == DeviceRole.Sensor);
        var relay = health.Nodes.Single(node => node.Role == DeviceRole.Relay);
        Assert.Equal("esp8266-sensor", sensor.Id);
        Assert.Equal(["temperature", "humidity", "ph"], sensor.ReportedChannels);
        Assert.Contains("ph", sensor.ReportedChannels);
        Assert.Equal("esp8266-relay", relay.Id);
        Assert.Equal(["lights", "pump", "fan", "exhaust"], relay.ReportedChannels);
        Assert.True(sensor.Online);
        Assert.True(relay.Online);
    }

    [Fact]
    public async Task Http_client_parses_no_data_and_sends_the_api_key()
    {
        HttpRequestMessage? seen = null;
        var handler = new StubHandler(request =>
        {
            seen = request;
            const string json = """
                {
                  "timestamp": "2026-12-16T12:00:00Z",
                  "metrics": [
                    {"metric":"temperature","value":22.0,"unit":"C","quality":"ok","sampledAt":"2026-12-16T12:00:00Z"},
                    {"metric":"ph","value":null,"unit":"pH","quality":"noData","sampledAt":null}
                  ]
                }
                """;
            return Json(json);
        });

        var api = Client(handler, "secret");
        var readings = await api.GetCurrentReadingsAsync(CancellationToken.None);

        Assert.NotNull(seen);
        Assert.Equal("secret", seen!.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal(ApiRoutes.ContractVersion, seen.Headers.GetValues("X-Api-Contract").Single());
        Assert.EndsWith("/api/readings/current", seen.RequestUri?.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(22, Metric(readings, MetricId.Temperature).Value);
        Assert.Equal(ReadingQuality.NoData, Metric(readings, MetricId.Ph).Quality);
        Assert.Null(Metric(readings, MetricId.Ph).Value);
    }

    [Fact]
    public async Task Http_client_posts_a_timed_run_in_whole_minutes_and_maps_status_codes()
    {
        string? body = null;
        var handler = new StubHandler(async request =>
        {
            body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return Json("""
                {"id":"pump","isOn":true,"mode":"timedRun","baselineOn":false,"timedRunEndsAt":"2026-12-16T12:15:00Z"}
                """);
        });
        var api = Client(handler, "k");

        var state = await api.StartTimedRunAsync(ActuatorId.Pump, TimeSpan.FromMinutes(15), CancellationToken.None);
        Assert.Equal(ActuatorMode.TimedRun, state.Mode);
        Assert.Contains("\"durationSeconds\":900", body, StringComparison.Ordinal);
        Assert.DoesNotContain("durationSeconds\":null", body, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.StartTimedRunAsync(ActuatorId.Pump, TimeSpan.Zero, CancellationToken.None));

        var missing = Client(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("missing", Encoding.UTF8, "text/plain")
        }), "k");
        await Assert.ThrowsAsync<HydroponicsNotFoundException>(() => missing.AcknowledgeAlarmAsync("nope", CancellationToken.None));

        var conflict = Client(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("busy", Encoding.UTF8, "text/plain")
        }), "k");
        await Assert.ThrowsAsync<HydroponicsConflictException>(() => conflict.CancelTimerAsync(ActuatorId.Fan, CancellationToken.None));
    }

    [Fact]
    public async Task UseMock_selects_the_simulator_and_otherwise_the_http_client()
    {
        await using var mock = BuildProvider(useMock: true);
        Assert.IsType<MockHydroponicsApi>(mock.GetRequiredService<IHydroponicsApi>());
        Assert.IsType<MockLiveConnection>(mock.GetRequiredService<ILiveConnection>());

        await using var live = BuildProvider(useMock: false);
        Assert.IsType<HttpHydroponicsApi>(live.GetRequiredService<IHydroponicsApi>());
        Assert.IsType<SignalRLiveConnection>(live.GetRequiredService<ILiveConnection>());
    }

    [Fact]
    public void Short_environment_variables_override_appsettings()
    {
        const string url = "HYDROPONICS_BASE_URL";
        const string mock = "HYDROPONICS_USE_MOCK";
        var previousUrl = Environment.GetEnvironmentVariable(url);
        var previousMock = Environment.GetEnvironmentVariable(mock);
        Environment.SetEnvironmentVariable(url, "http://tent.local:5080");
        Environment.SetEnvironmentVariable(mock, "0");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Hydroponics:BaseUrl"] = "http://127.0.0.1:5080",
                    ["Hydroponics:UseMock"] = "true"
                })
                .Add<HydroponicsEnvironmentAliasSource>(_ => { })
                .Build();

            Assert.Equal("http://tent.local:5080", configuration["Hydroponics:BaseUrl"]);
            Assert.Equal("false", configuration["Hydroponics:UseMock"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(url, previousUrl);
            Environment.SetEnvironmentVariable(mock, previousMock);
        }
    }

    [Fact]
    public void Hub_uri_carries_the_api_key_for_the_websocket()
    {
        var uri = SignalRLiveConnection.BuildHubUri(new HydroponicsClientOptions
        {
            BaseUrl = "http://127.0.0.1:5080",
            ApiKey = "abc",
            HubPath = "/hubs/live"
        });

        Assert.Equal("http://127.0.0.1:5080/hubs/live?apiKey=abc", uri.AbsoluteUri);
    }

    private static ServiceProvider BuildProvider(bool useMock)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Hydroponics:UseMock"] = useMock ? "true" : "false",
            ["Hydroponics:BaseUrl"] = "http://127.0.0.1:9",
            ["Hydroponics:ApiKey"] = "secret"
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddHydroponicsClients(configuration);
        return services.BuildServiceProvider();
    }

    private static HttpHydroponicsApi Client(HttpMessageHandler handler, string apiKey)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:5080/") };
        http.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", apiKey);
        return new HttpHydroponicsApi(http);
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private static MetricReading Metric(CurrentReadings readings, MetricId id) =>
        readings.Metrics.Single(item => item.Metric == id);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _send;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
            : this(request => Task.FromResult(send(request)))
        {
        }

        public StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _send(request);
    }
}
