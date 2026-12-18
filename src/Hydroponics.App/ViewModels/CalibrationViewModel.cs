using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;

namespace Hydroponics.App.ViewModels;

public partial class CalibrationProbeViewModel : ObservableObject
{
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Glyph { get; init; } = "ph";
    public bool IsPh => Glyph == "ph";
    public bool IsEc => Glyph == "ec";
    public bool IsCo2 => Glyph == "co2";
    public bool IsTemp => Glyph == "temp";
    public bool IsAir => Glyph == "air";
    public bool ShowsLearnedStatus { get; init; }
    public string LearnedText { get; init; } = "";
    public bool IsAbsent => !Installed && !ShowsLearnedStatus;
    public bool ShowDue => Installed && !ShowsLearnedStatus;
    [ObservableProperty] private bool _installed = true;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _dueText = "";
    [ObservableProperty] private string _calibratedText = "";
    [ObservableProperty] private bool _dueSoon;
    public bool HasCalibratedText => !string.IsNullOrWhiteSpace(CalibratedText);
    partial void OnCalibratedTextChanged(string value) => OnPropertyChanged(nameof(HasCalibratedText));
    public bool CanCalibrate => Installed && Glyph == "ph";
}

public partial class CalibrationViewModel : ObservableObject
{
    public CalibrationViewModel(TopBarViewModel chrome)
    {
        Chrome = chrome;
        Probes.Add(new CalibrationProbeViewModel
        {
            Name = "pH probe",
            Glyph = "ph",
            Detail = "Atlas Scientific EZO pH · 3-point capable",
            Installed = true,
            Status = "Not calibrated yet",
            DueText = "Not calibrated yet",
            CalibratedText = "",
            DueSoon = false
        });
        Probes.Add(new CalibrationProbeViewModel { Name = "EC probe", Glyph = "ec", Detail = "Electrical conductivity", Installed = false });
        Probes.Add(new CalibrationProbeViewModel { Name = "CO₂ sensor", Glyph = "co2", Detail = "Air CO₂", Installed = false });
        Probes.Add(new CalibrationProbeViewModel
        {
            Name = "Air quality sensor",
            Glyph = "air",
            Detail = "MQ135 · relative reading, compared with usual level",
            Installed = true,
            ShowsLearnedStatus = true,
            LearnedText = "No calibration needed · usual level learned automatically"
        });
        Probes.Add(new CalibrationProbeViewModel { Name = "Solution temp", Glyph = "temp", Detail = "Needed for pH temperature compensation", Installed = false });
    }

    public INavigationService? Navigation { get; set; }

    public TopBarViewModel Chrome { get; }
    public ObservableCollection<CalibrationProbeViewModel> Probes { get; } = new();

    [RelayCommand] private void Back() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void StartPh() => Navigation?.Navigate(NavigationKeys.CalibrationWizard);
}

public partial class CalibrationWizardViewModel : ObservableObject
{
    public CalibrationWizardViewModel()
    {
        Step = 3;
    }

    public INavigationService? Navigation { get; set; }

    /// <summary>Wired by the screen session. Null keeps the local step walk for an unbound wizard.</summary>
    public Func<Task>? Advance { get; set; }

    public Func<Task>? SkipStep { get; set; }
    public Func<Task>? CancelSession { get; set; }
    public Func<Task>? Finish { get; set; }

    [ObservableProperty] private int _step = 3;
    [ObservableProperty] private int _stepCount = 5;
    [ObservableProperty] private string _stepKind = "";
    [ObservableProperty] private string _stepName = "";
    [ObservableProperty] private bool _sessionBound;
    [ObservableProperty] private bool _canCapture;
    [ObservableProperty] private bool _canSkip;
    [ObservableProperty] private bool _highSkipped;
    [ObservableProperty] private string _liveText = "4.01";
    [ObservableProperty] private string _stability = "Stable · ready to capture";
    [ObservableProperty] private string _drift = "Drift 0.01 pH over 30 s";
    [ObservableProperty] private bool _isStable;

    public bool HasDrift => !string.IsNullOrWhiteSpace(Drift);

    partial void OnDriftChanged(string value) => OnPropertyChanged(nameof(HasDrift));
    [ObservableProperty] private string _stabilityRule = "";
    [ObservableProperty] private bool _dosingPaused;
    [ObservableProperty] private bool _liveFromBackend;
    [ObservableProperty] private bool _midCaptured = true;
    [ObservableProperty] private bool _lowCaptured;
    [ObservableProperty] private bool _highCaptured;
    [ObservableProperty] private string _stepTitle = "Step 3 · Low point: pH 4.00";
    [ObservableProperty] private string _note = "pH is not temperature-compensated because no solution temperature sensor is installed.";

    public bool Step1 => Step == 1;
    public bool Step2 => Step == 2;
    public bool Step3 => Step == 3;
    public bool Step4 => Step == 4;
    public bool Step5 => Step == 5;
    public bool Step1Done => Step > 1;
    public bool Step2Done => Step > 2;
    public bool Step3Done => Step > 3;
    public bool Step4Done => Step > 4;
    public bool Step2Future => Step < 2;
    public bool Step3Future => Step < 3;
    public bool Step4Future => Step < 4;
    public bool Step5Future => Step < 5;
    public bool CanGoBack => Step > 1 && !SessionBound;
    public string CaptureLabel => StepKind == "finish" ? "Finish" : "Capture point";
    public string Instruction1 { get; private set; } = "1. Rinse the probe with distilled water and blot dry.";
    public string Instruction2 { get; private set; } = "2. Place it in fresh pH 4.00 buffer.";
    public string Instruction3 { get; private set; } = "3. Wait for Stable, then tap Capture.";
    public string StepCaption => StepName is { Length: > 0 } name
        ? $"Step {Step} of {StepCount} · {name}"
        : Step switch
        {
            1 => "Step 1 of 5 · Prepare",
            2 => "Step 2 of 5 · Mid point 7.00",
            3 => "Step 3 of 5 · Low point 4.00",
            4 => "Step 4 of 5 · High point 10.00",
            _ => "Step 5 of 5 · Finish"
        };

    partial void OnStepNameChanged(string value)
    {
        if (value.Length > 0)
            StepTitle = $"Step {Step} · {value}";
        OnPropertyChanged(nameof(StepCaption));
    }

    partial void OnStepCountChanged(int value) => OnPropertyChanged(nameof(StepCaption));
    partial void OnStepKindChanged(string value) => OnPropertyChanged(nameof(CaptureLabel));
    partial void OnSessionBoundChanged(bool value) => OnPropertyChanged(nameof(CanGoBack));

    partial void OnStepChanged(int value)
    {
        StepTitle = StepName is { Length: > 0 } name
            ? $"Step {value} · {name}"
            : value switch
            {
                1 => "Step 1 · Prepare the probe",
                2 => "Step 2 · Mid point: pH 7.00",
                3 => "Step 3 · Low point: pH 4.00",
                4 => "Step 4 · High point: pH 10.00 (optional)",
                _ => "Step 5 · Finish"
            };
        if (!LiveFromBackend && !SessionBound)
        {
            LiveText = value switch
            {
                2 => "7.01",
                4 => "10.02",
                5 => "5.90",
                _ => "4.01"
            };
        }
        Instruction1 = value switch
        {
            1 => "1. Rinse the probe and have 7.00, 4.00, and optional 10.00 buffers ready.",
            2 => "1. Rinse the probe with distilled water and blot dry.",
            4 => "1. Rinse the probe with distilled water and blot dry.",
            5 => "1. Confirm the points below.",
            _ => "1. Rinse the probe with distilled water and blot dry."
        };
        Instruction2 = value switch
        {
            1 => "2. Dosing stays paused until you finish or cancel.",
            2 => "2. Place it in fresh pH 7.00 buffer.",
            4 => "2. Place it in fresh pH 10.00 buffer.",
            5 => "2. Finishing logs the session and resumes dosing.",
            _ => "2. Place it in fresh pH 4.00 buffer."
        };
        Instruction3 = value switch
        {
            5 => "3. Return the probe to the reservoir.",
            _ => "3. Wait for Stable, then tap Capture."
        };
        OnPropertyChanged(nameof(Step1));
        OnPropertyChanged(nameof(Step2));
        OnPropertyChanged(nameof(Step3));
        OnPropertyChanged(nameof(Step4));
        OnPropertyChanged(nameof(Step5));
        OnPropertyChanged(nameof(Step1Done));
        OnPropertyChanged(nameof(Step2Done));
        OnPropertyChanged(nameof(Step3Done));
        OnPropertyChanged(nameof(Step4Done));
        OnPropertyChanged(nameof(Step2Future));
        OnPropertyChanged(nameof(Step3Future));
        OnPropertyChanged(nameof(Step4Future));
        OnPropertyChanged(nameof(Step5Future));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(Instruction1));
        OnPropertyChanged(nameof(Instruction2));
        OnPropertyChanged(nameof(Instruction3));
        OnPropertyChanged(nameof(StepCaption));
        OnPropertyChanged(nameof(CaptureLabel));
    }

    [RelayCommand]
    private async Task Cancel()
    {
        if (CancelSession is not null)
            await CancelSession();
        Navigation?.Navigate(NavigationKeys.Calibration);
    }

    [RelayCommand]
    private void Back()
    {
        if (SessionBound || Step <= 1)
            return;
        Step--;
    }

    [RelayCommand]
    private async Task Skip()
    {
        if (SkipStep is not null)
            await SkipStep();
    }

    [RelayCommand]
    private async Task Capture()
    {
        if (SessionBound)
        {
            if (StepKind == "finish")
            {
                if (Finish is not null)
                    await Finish();
                Navigation?.Navigate(NavigationKeys.Calibration);
            }
            else if (Advance is not null)
            {
                await Advance();
            }

            return;
        }

        if (Step == 2) MidCaptured = true;
        if (Step == 3) LowCaptured = true;
        if (Step == 4) HighCaptured = true;
        if (Step < 5) Step++;
        else Navigation?.Navigate(NavigationKeys.Calibration);
    }
}
