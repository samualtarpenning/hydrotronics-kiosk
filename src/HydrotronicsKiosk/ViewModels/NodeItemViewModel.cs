using Avalonia.Media;
using HydrotronicsKiosk.Models;
using HydrotronicsKiosk.Mvvm;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.ViewModels;

public sealed class NodeItemViewModel : Observable
{
    private string _status;
    private bool _online;

    public NodeItemViewModel(EspNode node)
    {
        Id = node.Id;
        Name = node.Name;
        _status = node.Status;
        _online = node.Online;
    }

    public string Id { get; }
    public string Name { get; }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool Online
    {
        get => _online;
        private set
        {
            if (!Set(ref _online, value))
                return;
            Raise(nameof(LinkText));
            Raise(nameof(IsDown));
            Raise(nameof(DotBrush));
        }
    }

    public string LinkText => Online ? "Live" : "Down";

    public bool IsDown => !Online;

    public IBrush DotBrush => Online ? Palette.LeafBrightBrush : Palette.StrawberryBrush;

    public void Apply(EspNode node)
    {
        Status = node.Status;
        Online = node.Online;
    }
}
