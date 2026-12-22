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

    public bool HasError => ErrorText.Length > 0;

    public bool FilterAll => Filter == "all";
    public bool FilterCrop => Filter == "crop";
    public bool FilterFault => Filter == "fault";
    public bool FilterMaintenance => Filter == "maintenance";
    public string ActiveLabel => $"Active · {ActiveCount}";
    public bool ShowingActive => !ShowHistory;

    public Func<string, Task>? Acknowledge { get; set; }

    public Func<Task>? AcknowledgeAllAlarms { get; set; }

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

    [RelayCommand]
    private Task AcknowledgeSelected() =>
        Selected is null || Acknowledge is null ? Task.CompletedTask : Acknowledge(Selected.Id);

    [RelayCommand] private void AddNote() { }

    [RelayCommand]
    private Task AcknowledgeAll() =>
        AcknowledgeAllAlarms is null ? Task.CompletedTask : AcknowledgeAllAlarms();
}
