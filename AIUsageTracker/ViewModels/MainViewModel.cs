using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        private object _currentViewModel;
        private string _selectedKey;
        private string _pythonStatus;
        private string _lastEventText;
        private int _eventsToday;

        public ObservableCollection<NavItem> Navigation { get; private set; }
        public DashboardViewModel Dashboard { get; private set; }
        public SurfaceBreakdownViewModel SurfaceBreakdown { get; private set; }
        public LogViewModel Log { get; private set; }
        public ConfigurationViewModel Configuration { get; private set; }
        public SettingsViewModel Settings { get; private set; }
        public RelayCommand ShowDashboardCommand { get; private set; }
        public RelayCommand ShowSurfaceCommand { get; private set; }
        public RelayCommand ShowLogCommand { get; private set; }
        public RelayCommand ShowConfigurationCommand { get; private set; }
        public RelayCommand ShowSettingsCommand { get; private set; }

        public object CurrentViewModel { get { return _currentViewModel; } set { Set(ref _currentViewModel, value); } }
        public string SelectedKey { get { return _selectedKey; } set { Set(ref _selectedKey, value); } }
        public string PythonStatus { get { return _pythonStatus; } set { Set(ref _pythonStatus, value); } }
        public string ActiveMode { get { return _services.Settings.Mode.ToString(); } }
        public string LastEventText { get { return _lastEventText; } set { Set(ref _lastEventText, value); } }
        public int EventsToday { get { return _eventsToday; } set { Set(ref _eventsToday, value); } }

        public MainViewModel(AppServices services)
        {
            _services = services;
            PythonStatus = "Stopped";
            LastEventText = "No events";
            Dashboard = new DashboardViewModel(services);
            SurfaceBreakdown = new SurfaceBreakdownViewModel(services);
            Log = new LogViewModel(services);
            Configuration = new ConfigurationViewModel(services);
            Settings = new SettingsViewModel(services);
            Navigation = new ObservableCollection<NavItem>
            {
                new NavItem{ Key="dashboard", Title="Dashboard", Icon="D" },
                new NavItem{ Key="surface", Title="Surface Breakdown", Icon="S" },
                new NavItem{ Key="log", Title="Event Log", Icon="L" },
                new NavItem{ Key="configuration", Title="Configuration", Icon="C" },
                new NavItem{ Key="settings", Title="Settings", Icon="T" }
            };
            ShowDashboardCommand = new RelayCommand(() => Navigate("dashboard"));
            ShowSurfaceCommand = new RelayCommand(() => Navigate("surface"));
            ShowLogCommand = new RelayCommand(() => Navigate("log"));
            ShowConfigurationCommand = new RelayCommand(() => Navigate("configuration"));
            ShowSettingsCommand = new RelayCommand(() => Navigate("settings"));
            Navigate(string.IsNullOrWhiteSpace(services.Settings.LastWindowTab) ? "dashboard" : services.Settings.LastWindowTab);

            _services.Coordinator.StatusChanged += (s, status) => Application.Current.Dispatcher.Invoke(() => PythonStatus = status);
            _services.Coordinator.UsageRecorded += (s, e) => Application.Current.Dispatcher.Invoke(async () =>
            {
                LastEventText = e.Timestamp.ToLocalTime().ToString("HH:mm:ss") + " · " + e.AIToolName;
                await Dashboard.RefreshAsync();
                await Log.RefreshAsync();
                var stats = await _services.Storage.GetDashboardStatsAsync();
                EventsToday = stats.EventsToday;
            });
        }

        public async Task StartAsync()
        {
            await Dashboard.RefreshAsync();
            await Log.RefreshAsync();
            await SurfaceBreakdown.RefreshAsync();
            await _services.Coordinator.StartAsync();
        }

        private void Navigate(string key)
        {
            SelectedKey = key;
            _services.Settings.LastWindowTab = key;
            _services.SettingsStore.SaveDebounced();
            if (key == "surface") CurrentViewModel = SurfaceBreakdown;
            else if (key == "log") CurrentViewModel = Log;
            else if (key == "configuration") CurrentViewModel = Configuration;
            else if (key == "settings") CurrentViewModel = Settings;
            else CurrentViewModel = Dashboard;
        }
    }
}
