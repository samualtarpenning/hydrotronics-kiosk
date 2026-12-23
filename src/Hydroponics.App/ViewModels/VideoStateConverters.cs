using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Hydroponics.App.ViewModels;

public static class VideoStateConverters
{
    public static readonly IValueConverter DimWhenStalled = new FuncConverter<VideoViewportState, bool>(
        state => state == VideoViewportState.Stalled);

    public static readonly IValueConverter UpdatedBrush = new FuncConverter<bool, IBrush>(
        stale => stale ? Brush.Parse("#FF9F0A") : Brush.Parse("#F5F7FA"));

    public static readonly IValueConverter StatusBrush = new FuncConverter<MetricViewModel, IBrush>(
        metric => BrushForStatus(metric));

    public static readonly IValueConverter ValueBrush = new FuncConverter<MetricViewModel, IBrush>(
        metric =>
        {
            if (metric is null)
                return Brush.Parse("#FFFFFF");
            if (!metric.IsInstalled)
                return Brush.Parse("#9BA6B5");
            if (metric.IsOffline || metric.ValueText is "—" or "--")
                return Brush.Parse("#8E99A8");
            if (metric.IsCritical)
                return Brush.Parse("#FF453A");
            if (metric.IsWarning)
                return Brush.Parse("#FF9F0A");
            return Brush.Parse("#FFFFFF");
        });

    private static IBrush BrushForStatus(MetricViewModel? metric)
    {
        if (metric is null || !metric.IsInstalled)
            return Brush.Parse("#8E99A8");
        if (metric.IsCritical)
            return Brush.Parse("#FF453A");
        if (metric.IsWarning)
            return Brush.Parse("#FF9F0A");
        if (metric.IsOffline)
            return Brush.Parse("#8E99A8");
        return Brush.Parse("#30D158");
    }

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
