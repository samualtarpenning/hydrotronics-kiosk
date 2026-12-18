using Avalonia.Controls;
using Avalonia.Interactivity;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.Views;

public partial class ProfileEditorView : UserControl
{
    public ProfileEditorView() => InitializeComponent();

    private void OnParameterClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ProfileParamViewModel parameter } && DataContext is ProfileEditorViewModel editor)
            editor.SelectParameterCommand.Execute(parameter);
    }
}
