using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class DashboardViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        private int _browserCount;
        private int _officeCount;
        private int _teamsCount;
        private int _ideCount;
        private int _desktopCount;
        private int _activeCount;
        private int _passiveCount;
        private string _activeTime;
        private string _passiveTime;
        private string _currentActiveTime;
        private int _promptCount;

        public ObservableCollection<AIUsageEvent> RecentEvents { get; private set; }
        public RelayCommand ClearCapturedDataCommand { get; private set; }
        public int BrowserCount { get { return _browserCount; } set { Set(ref _browserCount, value); } }
        public int OfficeCount { get { return _officeCount; } set { Set(ref _officeCount, value); } }
        public int TeamsCount { get { return _teamsCount; } set { Set(ref _teamsCount, value); } }
        public int IdeCount { get { return _ideCount; } set { Set(ref _ideCount, value); } }
        public int DesktopCount { get { return _desktopCount; } set { Set(ref _desktopCount, value); } }
        public int ActiveCount { get { return _activeCount; } set { Set(ref _activeCount, value); } }
        public int PassiveCount { get { return _passiveCount; } set { Set(ref _passiveCount, value); } }
        public string ActiveTime { get { return _activeTime; } set { Set(ref _activeTime, value); } }
        public string PassiveTime { get { return _passiveTime; } set { Set(ref _passiveTime, value); } }
        public string CurrentActiveTime { get { return _currentActiveTime; } set { Set(ref _currentActiveTime, value); } }
        public int PromptCount { get { return _promptCount; } set { Set(ref _promptCount, value); } }

        public DashboardViewModel(AppServices services)
        {
            _services = services;
            RecentEvents = new ObservableCollection<AIUsageEvent>();
            ClearCapturedDataCommand = new RelayCommand(async () => await ClearCapturedDataAsync());
            ActiveTime = "0s";
            PassiveTime = "0s";
            CurrentActiveTime = "0s";
        }

        public async Task RefreshAsync()
        {
            var stats = await _services.Storage.GetDashboardStatsAsync();
            BrowserCount = Count(stats, AIDetectionSurface.BrowserAI);
            OfficeCount = Count(stats, AIDetectionSurface.Office365Copilot);
            TeamsCount = Count(stats, AIDetectionSurface.TeamsCopilot);
            IdeCount = Count(stats, AIDetectionSurface.IdeAI);
            DesktopCount = Count(stats, AIDetectionSurface.DesktopAI);
            ActiveCount = stats.ActiveEventsToday;
            PassiveCount = stats.PassiveEventsToday;
            ActiveTime = AIUsageEvent.FormatDuration(stats.ActiveSecondsToday);
            PassiveTime = AIUsageEvent.FormatDuration(stats.PassiveSecondsToday);
            CurrentActiveTime = AIUsageEvent.FormatDuration(_services.Coordinator.GetCurrentActiveSeconds());
            PromptCount = stats.PromptCountToday;
            var rows = await _services.Storage.QueryAsync(new LogFilter { Limit = 30 });
            RecentEvents.Clear();
            foreach (var row in rows) RecentEvents.Add(row);
        }

        private static int Count(DashboardStats stats, AIDetectionSurface surface)
        {
            return stats.TodayBySurface.ContainsKey(surface) ? stats.TodayBySurface[surface] : 0;
        }

        private async Task ClearCapturedDataAsync()
        {
            await _services.Coordinator.StopAsync();
            await _services.Storage.ClearEventsAsync();
            RecentEvents.Clear();
            ActiveTime = "0s";
            PassiveTime = "0s";
            CurrentActiveTime = "0s";
            PromptCount = 0;
            await _services.Coordinator.StartAsync();
        }
    }
}
