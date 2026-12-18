using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Time;

namespace Hydroponics.App.ViewModels;

public partial class SystemViewModel
{
    private readonly IServerClock? _clock;
    private readonly IHydroponicsApi? _api;
    private readonly List<string> _zones = [.. DisplayTime.CommonZoneIds];
    private int _zoneIndex;
    private DateTime _manualWall;

    public SystemViewModel(IServerClock? clock = null, IHydroponicsApi? api = null)
    {
        _clock = clock;
        _api = api;
        _manualWall = DateTime.Now;
        RefreshDisplayedTime();
    }

    [ObservableProperty] private string _systemTimeSummary = "—";
    [ObservableProperty] private bool _isTimeEditorOpen;
    [ObservableProperty] private string _editorTimeText = "";
    [ObservableProperty] private string _editorDateText = "";
    [ObservableProperty] private string _editorZoneText = "";
    [ObservableProperty] private bool _useNtp = true;
    [ObservableProperty] private string _ntpBadgeText = "NTP syncing";
    [ObservableProperty] private bool _isNtpSyncedBadge;
    [ObservableProperty] private bool _isNtpSyncingBadge = true;
    [ObservableProperty] private bool _isManualBadge;
    [ObservableProperty] private string _zoneNameText = "Central Time";
    [ObservableProperty] private string _zoneOffsetText = "";
    [ObservableProperty] private string _monthText = "";
    [ObservableProperty] private string _dayText = "";
    [ObservableProperty] private string _yearText = "";
    [ObservableProperty] private string _hourText = "";
    [ObservableProperty] private string _minuteText = "";
    [ObservableProperty] private string _timeError = "";
    [ObservableProperty] private bool _isApplying;

    public bool ShowManualSteppers => !UseNtp;

    public bool HasTimeError => TimeError.Length > 0;

    public string SelectedZoneId => _zones.Count == 0 ? DisplayTime.DefaultTimeZoneId : _zones[_zoneIndex];

    public void RefreshDisplayedTime()
    {
        if (_clock is null)
            return;

        var display = _clock.DisplayNow;
        var time = display.ToString("h:mm tt", CultureInfo.InvariantCulture);
        if (!_clock.IsSynced)
            SystemTimeSummary = time + " · Waiting for server";
        else
        {
            var source = IsManual(_clock) ? "Manual" : "NTP";
            SystemTimeSummary = $"{time} · {DisplayTime.FriendlyName(_clock.TimeZoneId)} · {source}";
        }

        var row = DetailRows.FirstOrDefault(item => item.Label == "Clock (NTP)");
        if (row is not null && _clock.IsSynced)
            row.Value = FormatClockNtp(new SystemStatusDto());

        if (IsTimeEditorOpen)
            UpdateEditorHeader();
    }

    [RelayCommand]
    private void OpenTimeEditor()
    {
        _zones.Clear();
        _zones.AddRange(DisplayTime.ZonesIncluding(_clock?.TimeZoneId));
        var current = _clock?.TimeZoneId ?? DisplayTime.DefaultTimeZoneId;
        _zoneIndex = Math.Max(0, _zones.FindIndex(zone => string.Equals(zone, current, StringComparison.Ordinal)));
        var manual = _clock is not null
            && (!_clock.NtpEnabled || string.Equals(_clock.TimeSource, "manual", StringComparison.OrdinalIgnoreCase));
        UseNtp = !manual;
        var preview = PreviewNow();
        _manualWall = new DateTime(preview.Year, preview.Month, preview.Day, preview.Hour, preview.Minute, 0);
        TimeError = "";
        IsTimeEditorOpen = true;
        UpdateZoneTexts();
        UpdateStepperTexts();
        UpdateBadge();
        UpdateEditorHeader();
        OnPropertyChanged(nameof(ShowManualSteppers));
    }

    [RelayCommand]
    private void CancelTimeEditor()
    {
        TimeError = "";
        IsTimeEditorOpen = false;
    }

    [RelayCommand]
    private async Task ApplyTime()
    {
        if (IsApplying)
            return;

        if (_api is null)
        {
            TimeError = "Offline · the time was not changed.";
            return;
        }

        string? utcTime = null;
        if (!UseNtp)
        {
            if (!DisplayTime.TryWallClockToUtc(_manualWall, SelectedZoneId, FallbackOffset(), out var utc, out var error))
            {
                TimeError = error ?? "That time doesn't exist in this time zone.";
                return;
            }

            if (!DisplayTime.IsInRange(utc))
            {
                TimeError = "That time is out of range.";
                return;
            }

            utcTime = DisplayTime.ToUtcTimestamp(utc);
        }

        try
        {
            IsApplying = true;
            TimeError = "";
            var updated = await _api.UpdateSystemTimeAsync(new UpdateSystemTimeRequest
            {
                UseNtp = UseNtp,
                TimeZoneId = SelectedZoneId,
                UtcTime = utcTime
            }, CancellationToken.None).ConfigureAwait(true);
            _clock?.Sync(updated);
            IsTimeEditorOpen = false;
            RefreshDisplayedTime();
        }
        catch (HydroponicsApiException ex) when (ex.StatusCode == 400)
        {
            TimeError = "Couldn't set that time. Check the date and time zone.";
        }
        catch (Exception)
        {
            TimeError = "Offline · the time was not changed.";
        }
        finally
        {
            IsApplying = false;
        }
    }

    [RelayCommand] private void PreviousZone() => StepZone(-1);
    [RelayCommand] private void NextZone() => StepZone(1);
    [RelayCommand] private void MonthUp() => Shift(value => value.AddMonths(1));
    [RelayCommand] private void MonthDown() => Shift(value => value.AddMonths(-1));
    [RelayCommand] private void DayUp() => Shift(value => value.AddDays(1));
    [RelayCommand] private void DayDown() => Shift(value => value.AddDays(-1));
    [RelayCommand] private void YearUp() => Shift(value => value.AddYears(1));
    [RelayCommand] private void YearDown() => Shift(value => value.AddYears(-1));
    [RelayCommand] private void HourUp() => Shift(value => value.AddHours(1));
    [RelayCommand] private void HourDown() => Shift(value => value.AddHours(-1));
    [RelayCommand] private void MinuteUp() => Shift(value => value.AddMinutes(1));
    [RelayCommand] private void MinuteDown() => Shift(value => value.AddMinutes(-1));

    partial void OnUseNtpChanged(bool value)
    {
        UpdateBadge();
        OnPropertyChanged(nameof(ShowManualSteppers));
    }

    partial void OnTimeErrorChanged(string value) => OnPropertyChanged(nameof(HasTimeError));

    private void StepZone(int delta)
    {
        if (_zones.Count == 0)
            return;
        _zoneIndex = (_zoneIndex + delta % _zones.Count + _zones.Count) % _zones.Count;
        UpdateZoneTexts();
        UpdateEditorHeader();
    }

    private void Shift(Func<DateTime, DateTime> change)
    {
        DateTime next;
        try
        {
            next = change(_manualWall);
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }

        if (next.Year is < 2020 or > 2100)
            return;
        _manualWall = next;
        UpdateStepperTexts();
    }

    private void UpdateStepperTexts()
    {
        MonthText = _manualWall.ToString("MMM", CultureInfo.InvariantCulture);
        DayText = _manualWall.Day.ToString(CultureInfo.InvariantCulture);
        YearText = _manualWall.Year.ToString(CultureInfo.InvariantCulture);
        HourText = _manualWall.ToString("h tt", CultureInfo.InvariantCulture);
        MinuteText = _manualWall.ToString("mm", CultureInfo.InvariantCulture);
    }

    private void UpdateZoneTexts()
    {
        ZoneNameText = DisplayTime.FriendlyName(SelectedZoneId);
        ZoneOffsetText = DisplayTime.FormatOffset(PreviewNow().Offset);
        EditorZoneText = $"{ZoneNameText} · {ZoneOffsetText}";
    }

    private void UpdateEditorHeader()
    {
        var live = PreviewNow();
        EditorTimeText = live.ToString("h:mm tt", CultureInfo.InvariantCulture);
        EditorDateText = live.ToString("dddd, MMM d, yyyy", CultureInfo.InvariantCulture);
        EditorZoneText = $"{DisplayTime.FriendlyName(SelectedZoneId)} · {DisplayTime.FormatOffset(live.Offset)}";
    }

    private void UpdateBadge()
    {
        if (!UseNtp)
        {
            NtpBadgeText = "Manual";
            IsManualBadge = true;
            IsNtpSyncedBadge = false;
            IsNtpSyncingBadge = false;
            return;
        }

        var synced = _clock is { IsSynced: true, NtpEnabled: true, NtpSynced: true }
            && !string.Equals(_clock.TimeSource, "manual", StringComparison.OrdinalIgnoreCase);
        NtpBadgeText = synced ? "NTP synced" : "NTP syncing";
        IsManualBadge = false;
        IsNtpSyncedBadge = synced;
        IsNtpSyncingBadge = !synced;
    }

    private DateTimeOffset PreviewNow()
    {
        var utc = _clock is { IsSynced: true } ? _clock.UtcNow : DateTimeOffset.UtcNow;
        return DisplayTime.ToZone(utc, SelectedZoneId, FallbackOffset());
    }

    private int FallbackOffset() =>
        _clock is not null && string.Equals(SelectedZoneId, _clock.TimeZoneId, StringComparison.Ordinal)
            ? _clock.UtcOffsetSeconds
            : 0;

    private string FormatServerStarted(DateTime? utc)
    {
        if (utc is null)
            return SystemFormat.None;
        if (_clock is null)
            return utc.Value.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
        return _clock.ToDisplay(utc.Value).ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
    }

    private string FormatClockNtp(SystemStatusDto dto)
    {
        if (_clock is { IsSynced: true })
        {
            if (IsManual(_clock))
                return "Manual";
            return _clock.NtpSynced ? "Synced" : "Not synced";
        }

        return dto.ClockSynced is null ? SystemFormat.None : dto.ClockSynced == true ? "Synced" : "Not synced";
    }

    private static bool IsManual(IServerClock clock) =>
        !clock.NtpEnabled || string.Equals(clock.TimeSource, "manual", StringComparison.OrdinalIgnoreCase);
}
