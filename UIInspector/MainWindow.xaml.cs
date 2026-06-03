using System;
using System.Collections.ObjectModel;
using System.Windows;

namespace UIInspector
{
    public partial class MainWindow : Window
    {
        private readonly PythonInspectorService _service = new PythonInspectorService();
        private readonly OverlayWindow _overlay = new OverlayWindow();

        public ObservableCollection<InspectorCapture> Captures { get; private set; }

        public MainWindow()
        {
            Captures = new ObservableCollection<InspectorCapture>();
            InitializeComponent();
            DataContext = this;

            _service.Captured += OnCaptured;
            _service.StatusChanged += OnStatusChanged;
            _service.ErrorReceived += OnErrorReceived;
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            await _service.StartAsync(MouseModeCheckBox.IsChecked == true);
        }

        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            await _service.StopAsync();
            _overlay.Hide();
        }

        private void OnCaptured(object sender, InspectorCapture capture)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Captures.Insert(0, capture);
                while (Captures.Count > 500)
                {
                    Captures.RemoveAt(Captures.Count - 1);
                }

                CaptureGrid.SelectedItem = capture;
                CaptureGrid.ScrollIntoView(capture);
                DrawOverlay(capture);
            }));
        }

        private void OnStatusChanged(object sender, string status)
        {
            Dispatcher.BeginInvoke(new Action(() => StatusText.Text = status));
        }

        private void OnErrorReceived(object sender, string error)
        {
            Dispatcher.BeginInvoke(new Action(() => StatusText.Text = error));
        }

        private void CaptureGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var capture = CaptureGrid.SelectedItem as InspectorCapture;
            if (capture == null) return;

            SelectedNameText.Text = capture.ElementName;
            SelectedMetaText.Text = "Process: " + capture.ProcessName +
                                    " | Type: " + capture.ControlType +
                                    " | AutomationId: " + capture.AutomationId +
                                    " | RuntimeId: " + capture.RuntimeId +
                                    " | Framework: " + capture.FrameworkId;
            SelectedBoundsText.Text = "Bounds: " + capture.BoundingRectangle;
            SelectedValueText.Text = "Value: " + capture.ElementValue +
                                     Environment.NewLine + "Help: " + capture.HelpText +
                                     Environment.NewLine + "Error: " + capture.Error;
            DrawOverlay(capture);
        }

        private void DrawOverlay(InspectorCapture capture)
        {
            if (capture == null || capture.Width <= 0 || capture.Height <= 0)
            {
                _overlay.Hide();
                return;
            }

            _overlay.ShowOutline(new Rect(capture.Left, capture.Top, capture.Width, capture.Height));
        }

        protected override async void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _overlay.Close();
            await _service.StopAsync();
            _service.Dispose();
        }
    }
}
