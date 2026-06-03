using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AIUsageTracker.Controls
{
    public partial class SurfaceBadge : UserControl
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(SurfaceBadge), new PropertyMetadata(""));
        public static readonly DependencyProperty BadgeBrushProperty = DependencyProperty.Register("BadgeBrush", typeof(Brush), typeof(SurfaceBadge), new PropertyMetadata(Brushes.DodgerBlue));

        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
        public Brush BadgeBrush { get { return (Brush)GetValue(BadgeBrushProperty); } set { SetValue(BadgeBrushProperty, value); } }

        public SurfaceBadge()
        {
            InitializeComponent();
        }
    }
}
