using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace JArvIs.UI.Converters;

public sealed class ScoreToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var score = value is int i ? i : 0;
        var key = score >= 70 ? "DangerBrush" : score >= 40 ? "WarnBrush" : "GoodBrush";
        return Application.Current.FindResource(key);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}