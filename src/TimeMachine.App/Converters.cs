using System.Globalization;
using System.Windows.Data;

namespace TimeMachine.App;

/// <summary>"1 Deleted since then" → "Deleted since then": the leading number only orders the sections.</summary>
public sealed class SectionTitleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string s && s.Length > 2 && char.IsDigit(s[0]) ? s[2..] : value;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
