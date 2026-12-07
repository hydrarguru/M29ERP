using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace M29.Client.Views;

public sealed class LogoBitmapConverter : IValueConverter
{
    public static LogoBitmapConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is byte[] content ? new Bitmap(new MemoryStream(content)) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
