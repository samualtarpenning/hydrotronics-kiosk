using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Hydroponics.App.ViewModels;

public partial class AlarmRowViewModel : ObservableObject
{
    public string Id { get; init; } = "";
    public string Kind { get; init; } = "crop";
    public string SeverityText { get; init; } = "WARNING";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string TimeText { get; init; } = "";
    public string DateTimeText { get; init; } = "";
    public string ValueText { get; init; } = "—";
    public string BoundText { get; init; } = "—";
    public string StartedText { get; init; } = "—";
    public string TargetText { get; init; } = "—";
    public string BoundLabel { get; init; } = "Bound";
    public bool IsCritical { get; init; }
    public bool IsWarning { get; init; }
    public bool IsFault { get; init; }
    public bool IsMaintenance { get; init; }
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _ackText = "No";
}

public partial class AlarmsViewModel : ObservableObject
{
    public AlarmsViewModel(TopBarViewModel chrome) => Chrome = chrome;

    public TopBarViewModel Chrome { get; }
    public ObservableCollection<AlarmRowViewModel> Rows { get; } = new();
    public ObservableCollection<AlarmRowViewModel> Visible { get; } = new();
    public ObservableCollection<AlarmRowViewModel> History { get; } = new();
    public ObservableCollection<AlarmRowViewModel> VisibleHistory { get; } = new();

    [ObservableProperty] private string _filter = "all";
    [ObservableProperty] private bool _showHistory;
    [ObservableProperty] private AlarmRowViewModel? _selected;
    [ObservableProperty] private int _activeCount;
    [ObservableProperty] private bool _hasHistory;
    [ObservableProperty] private string _errorText = "";
    [ObservableProperty] private bool _isAcknowledgingSelected;
    [ObservableProperty] private bool _isAcknowledgingAll;

    private int _acknowledgeGate;

    public bool HasError => ErrorText.Length > 0;
    public bool HasSelection => Selected is not null;
    public bool IsAcknowledgeBusy => IsAcknowledgingSelected || IsAcknowledgingAll;
    public bool CanAcknowledgeSelected => Selected is not null && !IsAcknowledgeBusy;
    public bool CanAcknowledgeAll => !IsAcknowledgeBusy;
    public string AcknowledgeSelectedLabel => IsAcknowledgingSelected ? "Acknowledging…" : "Acknowledge";
    public string AcknowledgeAllLabel => IsAcknowledgingAll ? "Acknowledging…" : "Acknowledge all";

    public bool FilterAll => Filter == "all";
    public bool FilterCrop => Filter == "crop";
    public bool FilterFault => Filter == "fault";
    public bool FilterMaintenance => Filter == "maintenance";
    public string ActiveLabel => $"Active · {ActiveCount}";
    public bool ShowingActive => !ShowHistory;

    public TimeSpan AcknowledgeTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public Func<string, CancellationToken, Task>? Acknowledge { get; set; }

    public Func<CancellationToken, Task>? AcknowledgeAllAlarms { get; set; }

    partial void OnFilterChanged(string value)
    {
        OnPropertyChanged(nameof(FilterAll));
        OnPropertyChanged(nameof(FilterCrop));
        OnPropertyChanged(nameof(FilterFault));
        OnPropertyChanged(nameof(FilterMaintenance));
        Rebuild();
    }

    public void SetRows(IEnumerable<AlarmRowViewModel> rows)
    {
        Rows.Clear();
        foreach (var row in rows)
            Rows.Add(row);
        Rebuild();
    }

    public void SetHistory(IEnumerable<AlarmRowViewModel> rows)
    {
        History.Clear();
        foreach (var row in rows)
            History.Add(row);
        Rebuild();
    }

    private void Rebuild()
    {
        Visible.Clear();
        foreach (var row in Rows.Where(Matches))
            Visible.Add(row);
        VisibleHistory.Clear();
        foreach (var row in History.Where(Matches))
            VisibleHistory.Add(row);
        HasHistory = VisibleHistory.Count > 0;
        var pool = ShowHistory ? VisibleHistory : Visible;
        if (Selected is null || !pool.Contains(Selected))
            Select(pool.FirstOrDefault(row => row.IsWarning) ?? pool.FirstOrDefault());
    }

    partial void OnShowHistoryChanged(bool value)
    {
        OnPropertyChanged(nameof(ActiveLabel));
        OnPropertyChanged(nameof(ShowingActive));
        Rebuild();
    }

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));
    partial void OnActiveCountChanged(int value) => OnPropertyChanged(nameof(ActiveLabel));
    partial void OnSelectedChanged(AlarmRowViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanAcknowledgeSelected));
        AcknowledgeSelectedCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsAcknowledgingSelectedChanged(bool value) => NotifyAcknowledgeChrome();
    partial void OnIsAcknowledgingAllChanged(bool value) => NotifyAcknowledgeChrome();

    private void NotifyAcknowledgeChrome()
    {
        OnPropertyChanged(nameof(IsAcknowledgeBusy));
        OnPropertyChanged(nameof(CanAcknowledgeSelected));
        OnPropertyChanged(nameof(CanAcknowledgeAll));
        OnPropertyChanged(nameof(AcknowledgeSelectedLabel));
        OnPropertyChanged(nameof(AcknowledgeAllLabel));
        AcknowledgeSelectedCommand.NotifyCanExecuteChanged();
        AcknowledgeAllCommand.NotifyCanExecuteChanged();
    }

    public bool Matches(AlarmRowViewModel row) =>
        Filter == "all" || row.Kind == Filter;

    [RelayCommand] private void SetFilter(string? kind) => Filter = kind ?? "all";
    [RelayCommand] private void ShowActive() => ShowHistory = false;
    [RelayCommand] private void ShowHistoryList() => ShowHistory = true;
    [RelayCommand] private void Select(AlarmRowViewModel? row)
    {
        foreach (var item in Rows.Concat(History))
            item.IsSelected = item == row;
        Selected = row;
    }

    [RelayCommand(CanExecute = nameof(CanAcknowledgeSelected))]
    private async Task AcknowledgeSelected()
    {
        if (Selected is null || Acknowledge is null)
            return;
        if (Interlocked.CompareExchange(ref _acknowledgeGate, 1, 0) != 0)
            return;

        var id = Selected.Id;
        IsAcknowledgingSelected = true;
        ErrorText = "";
        try
        {
            using var timeout = new CancellationTokenSource(AcknowledgeTimeout);
            await Acknowledge(id, timeout.Token);
        }
        catch (OperationCanceledException)
        {
            ErrorText = "Could not acknowledge the alarm.";
        }
        catch (Exception)
        {
            ErrorText = "Could not acknowledge the alarm.";
        }
        finally
        {
            IsAcknowledgingSelected = false;
            Interlocked.Exchange(ref _acknowledgeGate, 0);
        }
    }

    [RelayCommand] private void AddNote() { }

    [RelayCommand(CanExecute = nameof(CanAcknowledgeAll))]
    private async Task AcknowledgeAll()
    {
        if (AcknowledgeAllAlarms is null)
            return;
        if (Interlocked.CompareExchange(ref _acknowledgeGate, 1, 0) != 0)
            return;

        IsAcknowledgingAll = true;
        ErrorText = "";
        try
        {
            using var timeout = new CancellationTokenSource(AcknowledgeTimeout);
            await AcknowledgeAllAlarms(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            ErrorText = "Could not acknowledge the alarms.";
        }
        catch (Exception)
        {
            ErrorText = "Could not acknowledge the alarms.";
        }
        finally
        {
            IsAcknowledgingAll = false;
            Interlocked.Exchange(ref _acknowledgeGate, 0);
        }
    }
}
