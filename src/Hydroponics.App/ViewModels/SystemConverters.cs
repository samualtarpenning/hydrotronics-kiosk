using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Hydroponics.App.ViewModels;

/// <summary>Weak node Wi-Fi (&lt; −75 dBm) is amber; otherwise primary text.</summary>
public sealed class WeakWifiBrush : IValueConverter
{
    public static readonly WeakWifiBrush Instance = new();
    private static readonly IBrush Weak = new SolidColorBrush(Color.Parse("#FFC043"));
    private static readonly IBrush Normal = new SolidColorBrush(Color.Parse("#F4F7FA"));
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? Weak : Normal;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The disk tile shows the word "Read-only" instead of a number; use a smaller size so it fits.</summary>
public sealed class ReadOnlyFont : IValueConverter
{
    public static readonly ReadOnlyFont Instance = new();
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? 22d : 28d;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
