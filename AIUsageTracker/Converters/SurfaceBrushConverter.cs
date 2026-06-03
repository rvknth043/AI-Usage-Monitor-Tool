using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace AIUsageTracker.Converters
{
    public class SurfaceBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is AIDetectionSurface)) return new SolidColorBrush(Color.FromRgb(59, 130, 246));
            switch ((AIDetectionSurface)value)
            {
                case AIDetectionSurface.BrowserAI: return new SolidColorBrush(Color.FromRgb(6, 182, 212));
                case AIDetectionSurface.Office365Copilot: return new SolidColorBrush(Color.FromRgb(34, 197, 94));
                case AIDetectionSurface.TeamsCopilot: return new SolidColorBrush(Color.FromRgb(168, 85, 247));
                case AIDetectionSurface.IdeAI: return new SolidColorBrush(Color.FromRgb(245, 158, 11));
                case AIDetectionSurface.DesktopAI: return new SolidColorBrush(Color.FromRgb(239, 68, 68));
                default: return new SolidColorBrush(Color.FromRgb(59, 130, 246));
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
