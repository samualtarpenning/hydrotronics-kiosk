using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;

namespace Hydroponics.App.Navigation;

/// <summary>
/// Maps page view-models to views by a direct table. No reflection, so trimming cannot drop a view
/// that the table still mentions, and there is no reflection binding.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private static readonly Dictionary<Type, Func<Control>> Map = new()
    {
        [typeof(HomeViewModel)] = () => new HomeView(),
        [typeof(TrendsViewModel)] = () => new TrendsView(),
        [typeof(ControlsViewModel)] = () => new ControlsView(),
        [typeof(VideoViewModel)] = () => new VideoView(),
        [typeof(AlarmsViewModel)] = () => new AlarmsView(),
        [typeof(SystemViewModel)] = () => new SystemView(),
        [typeof(ProfileEditorViewModel)] = () => new ProfileEditorView(),
        [typeof(CalibrationViewModel)] = () => new CalibrationView(),
        [typeof(CalibrationWizardViewModel)] = () => new CalibrationWizardView()
    };

    public Control Build(object? data)
    {
        if (data is not null && Map.TryGetValue(data.GetType(), out var factory))
            return factory();

        return new TextBlock { Text = "No view" };
    }

    public bool Match(object? data) => data is not null && Map.ContainsKey(data.GetType());
}
