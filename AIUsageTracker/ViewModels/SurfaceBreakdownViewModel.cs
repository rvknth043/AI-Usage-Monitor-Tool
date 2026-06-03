using System.Collections.ObjectModel;
using System.Threading.Tasks;
using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class SurfaceBreakdownViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        public ObservableCollection<ToolStat> TopTools { get; private set; }

        public SurfaceBreakdownViewModel(AppServices services)
        {
            _services = services;
            TopTools = new ObservableCollection<ToolStat>();
        }

        public async Task RefreshAsync()
        {
            var tools = await _services.Storage.GetTopToolsAsync(7);
            TopTools.Clear();
            foreach (var tool in tools) TopTools.Add(tool);
        }
    }
}
