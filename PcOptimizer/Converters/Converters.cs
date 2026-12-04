using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PcOptimizer.Models;

namespace PcOptimizer.Converters;

public class RiskToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is TweakRiskLevel risk)
        {
            // Apple translucent vibrant pill backgrounds (never harsh solid blocks)
            return risk switch
            {
                TweakRiskLevel.Safe => new SolidColorBrush(Color.FromArgb(44, 48, 209, 88)),      // Apple System Green tint
                TweakRiskLevel.Moderate => new SolidColorBrush(Color.FromArgb(46, 255, 159, 10)), // Apple System Orange tint
                TweakRiskLevel.Advanced => new SolidColorBrush(Color.FromArgb(46, 255, 69, 58)),  // Apple System Red tint
                _ => new SolidColorBrush(Color.FromArgb(40, 142, 142, 147))
            };
        }

        return new SolidColorBrush(Color.FromArgb(40, 142, 142, 147));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class RiskToForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is TweakRiskLevel risk)
        {
            return risk switch
            {
                TweakRiskLevel.Safe => new SolidColorBrush(Color.FromRgb(48, 209, 88)),       // #30D158
                TweakRiskLevel.Moderate => new SolidColorBrush(Color.FromRgb(255, 179, 64)),  // #FFB340
                TweakRiskLevel.Advanced => new SolidColorBrush(Color.FromRgb(255, 105, 97)),  // #FF6961
                _ => new SolidColorBrush(Color.FromRgb(174, 174, 178))
            };
        }

        return new SolidColorBrush(Color.FromRgb(174, 174, 178));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class StringEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class RiskToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is TweakRiskLevel risk)
        {
            return risk switch
            {
                TweakRiskLevel.Safe => "Seguro",
                TweakRiskLevel.Moderate => "Moderado",
                TweakRiskLevel.Advanced => "Avançado",
                _ => ""
            };
        }

        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class NotNullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is not null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
