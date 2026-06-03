using System.Collections.ObjectModel;
using System.Threading.Tasks;
using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class LogViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        private string _searchText;
        public ObservableCollection<AIUsageEvent> Events { get; private set; }
        public RelayCommand RefreshCommand { get; private set; }

        public string SearchText
        {
            get { return _searchText; }
            set { if (Set(ref _searchText, value)) RefreshAfterSearchChanged(); }
        }

        public LogViewModel(AppServices services)
        {
            _services = services;
            Events = new ObservableCollection<AIUsageEvent>();
            RefreshCommand = new RelayCommand(async () => await RefreshAsync());
        }

        public async Task RefreshAsync()
        {
            var rows = await _services.Storage.QueryAsync(new LogFilter { SearchText = SearchText, Limit = 1000 });
            Events.Clear();
            foreach (var row in rows) Events.Add(row);
        }

        private async void RefreshAfterSearchChanged()
        {
            await RefreshAsync();
        }
    }
}
