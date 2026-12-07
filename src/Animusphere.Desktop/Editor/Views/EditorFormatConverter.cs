using System.Globalization;
using Avalonia.Data.Converters;

namespace Animusphere.Desktop.Editor.Views;

/// <summary>Formats a localized composite format string (first value) with the remaining values.</summary>
public sealed class EditorFormatConverter : IMultiValueConverter
{
    public static readonly EditorFormatConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count == 0 || values[0] is not string format)
        {
            return string.Empty;
        }

        object?[] args = values.Skip(1).ToArray();
        return string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
