using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.ViewModels;

public static class VideoStateConverters
{
    public static readonly IValueConverter DimWhenStalled = new FuncConverter<VideoViewportState, bool>(
        state => state == VideoViewportState.Stalled);

    public static readonly IValueConverter UpdatedBrush = new FuncConverter<bool, IBrush>(
        stale => stale ? Brush.Parse("#FF9F0A") : Brush.Parse("#F5F7FA"));

    public static readonly IValueConverter StatusBrush = new FuncConverter<bool, IBrush>(
        warning => warning ? Brush.Parse("#FF9F0A") : Brush.Parse("#30D158"));

    public static readonly IValueConverter ValueBrush = new FuncConverter<bool, IBrush>(
        warning => warning ? Brush.Parse("#FF9F0A") : Brush.Parse("#FFFFFF"));

    private sealed class FuncConverter<TIn, TOut> : IValueConverter
    {
        private readonly Func<TIn, TOut> _convert;

        public FuncConverter(Func<TIn, TOut> convert) => _convert = convert;

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is TIn typed ? _convert(typed) : default(TOut);

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
