using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        public AppSettings Settings { get { return _services.Settings; } }
        public RelayCommand SaveCommand { get; private set; }
        public RelayCommand RestartPythonCommand { get; private set; }

        public bool IsIntervalMode
        {
            get { return Settings.Mode == TrackingMode.Interval; }
            set
            {
                if (value)
                {
                    Settings.Mode = TrackingMode.Interval;
                    _services.SettingsStore.SaveDebounced();
                    OnPropertyChanged("IsIntervalMode");
                    OnPropertyChanged("IsFocusEventMode");
                }
            }
        }

        public bool IsFocusEventMode
        {
            get { return Settings.Mode == TrackingMode.FocusEvent; }
            set
            {
                if (value)
                {
                    Settings.Mode = TrackingMode.FocusEvent;
                    _services.SettingsStore.SaveDebounced();
                    OnPropertyChanged("IsIntervalMode");
                    OnPropertyChanged("IsFocusEventMode");
                }
            }
        }

        public double IntervalSeconds
        {
            get { return Settings.IntervalSeconds; }
            set
            {
                Settings.IntervalSeconds = (int)value;
                _services.SettingsStore.SaveDebounced();
                OnPropertyChanged("IntervalSeconds");
            }
        }

        public SettingsViewModel(AppServices services)
        {
            _services = services;
            SaveCommand = new RelayCommand(() => _services.SettingsStore.SaveNow());
            RestartPythonCommand = new RelayCommand(async () =>
            {
                await _services.Coordinator.StopAsync();
                await _services.Coordinator.StartAsync();
            });
        }
    }
}
