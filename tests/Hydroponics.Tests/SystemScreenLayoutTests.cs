using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

public class SystemScreenLayoutTests
{
    [Fact]
    public void System_layout_uses_desktop_sections_and_live_fixture_data()
    {
        var now = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);
        var clock = new ServerClock();
        clock.Sync(new Hydroponics.Core.Contract.SystemTimeDto
        {
            ServerUtc = now,
            TimeZoneId = "America/Chicago",
            UtcOffsetSeconds = -21600,
            NtpEnabled = true,
            NtpSynced = true,
            TimeSource = "ntp"
        });
        var system = new SystemViewModel(clock);
        var status = DesignDashboard.SystemOk(now);
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        system.ApplyLiveConnection(LiveConnectionState.Connected);
        system.ApplyDashboardHardware(DesignDashboard.Home(now));
        system.ApplyCameraDiagnostic("Camera idle");
        system.RefreshDisplayedTime();

        Assert.Equal("Connected", system.ConnectionHeroText);
        Assert.True(system.ConnectionHeroOk);
        Assert.Equal("Live", system.LiveUpdatesText);
        Assert.Equal("Local network", system.TransportText);
        Assert.Equal("HEALTHY", system.RuntimeHealthText);
        Assert.Equal("v4.0.0", system.VersionText);
        Assert.Equal("118.0", system.CpuHeroText);
        Assert.Equal("°F", system.CpuHeroUnit);
        Assert.Equal("1.06", system.MemoryUsedGbText);
        Assert.Contains("3.70 GB", system.MemoryTotalGbText, StringComparison.Ordinal);
        Assert.Equal("ONLINE", system.RelayController.PillText);
        Assert.Contains("Garden Relays", system.RelayController.Detail, StringComparison.Ordinal);
        Assert.Equal(4, system.RelayChips.Count);
        Assert.Contains(system.RelayChips, chip => chip.Label == "Lights ON" && chip.ModeText == "AUTO");
        Assert.Equal("ONLINE", system.SensorBoard.PillText);
        Assert.Equal("OK", system.PhProbe.PillText);
        Assert.Equal("STREAM READY", system.CameraDevice.PillText);
        Assert.Contains("LAN 192.168.1.0/24", system.LanSummaryText, StringComparison.Ordinal);
        Assert.Equal("Greenhouse · −52 dBm", system.ServerUplink.Detail);
        Assert.DoesNotContain("192.168.1.50", system.ServerUplink.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(system.ServiceChips, chip => chip.Text.Contains("SignalR", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(system.ServiceChips, chip => chip.Text.Contains("Live updates", StringComparison.Ordinal));
        Assert.DoesNotContain("Pi", system.RelayController.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("tent", system.RelayController.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("NTP SYNCED", system.ClockPillText);
        Assert.Contains("America/Chicago", system.ClockTimezoneText, StringComparison.Ordinal);
        Assert.Equal("v1.1.0", system.KioskVersionText);
        Assert.Equal("v4.0.0", system.VersionText);
    }

    [Fact]
    public void Ph_probe_shows_fault_without_a_valid_reading_and_not_installed_when_missing()
    {
        var now = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);
        var system = new SystemViewModel();
        system.Apply(DesignDashboard.SystemOk(now), SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);

        var fault = DesignDashboard.Home(now);
        var ph = fault.Metrics.Single(metric => metric.Metric == "ph");
        ph.Value = null;
        ph.Status = "fault";
        system.ApplyDashboardHardware(fault);
        Assert.Equal("FAULT", system.PhProbe.PillText);
        Assert.Contains("No valid reading", system.PhProbe.Detail, StringComparison.Ordinal);

        var missing = DesignDashboard.Home(now);
        var missingPh = missing.Metrics.Single(metric => metric.Metric == "ph");
        missingPh.Installed = false;
        missingPh.Status = "notInstalled";
        missingPh.Value = null;
        system.ApplyDashboardHardware(missing);
        Assert.Equal("NOT INSTALLED", system.PhProbe.PillText);
        Assert.Equal("Not installed", system.PhProbe.Detail);
    }

    [Fact]
    public void Connection_hero_stays_offline_until_the_live_link_is_connected()
    {
        var now = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);
        var system = new SystemViewModel();
        system.Apply(DesignDashboard.SystemOk(now), SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.False(system.ConnectionHeroOk);
        Assert.Equal("Offline", system.ConnectionHeroText);

        system.ApplyLiveConnection(LiveConnectionState.Connected);
        Assert.True(system.ConnectionHeroOk);
        Assert.Equal("Connected", system.ConnectionHeroText);
    }
}
