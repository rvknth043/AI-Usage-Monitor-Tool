using System.Windows.Controls;
using System.Windows;

namespace AIUsageTracker.Views
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
        }

        private void ToggleElementDetailsButton_Click(object sender, RoutedEventArgs e)
        {
            var showDetails = ElementDetailsColumn.Visibility != Visibility.Visible;
            ElementDetailsColumn.Visibility = showDetails ? Visibility.Visible : Visibility.Collapsed;
            ToggleElementDetailsButton.Content = showDetails ? "- Details" : "+ Details";
        }
    }
}
