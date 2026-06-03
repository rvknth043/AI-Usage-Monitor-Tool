using System;
using System.Collections.ObjectModel;
using AIUsageTracker.Services;

namespace AIUsageTracker.ViewModels
{
    public class ConfigurationViewModel : ViewModelBase
    {
        private readonly AppServices _services;
        private UnqualifiedFocusedElement _selectedUnqualifiedCapture;
        public ObservableCollection<TrackingRule> Rules { get; private set; }
        public ObservableCollection<RuleMatchType> MatchTypes { get; private set; }
        public ObservableCollection<string> ExtraKeywords { get; private set; }
        public ObservableCollection<string> ExtraUrls { get; private set; }
        public ObservableCollection<string> ExtraProcesses { get; private set; }
        public ObservableCollection<UnqualifiedFocusedElement> UnqualifiedCaptures { get; private set; }
        public RelayCommand RefreshUnqualifiedCommand { get; private set; }
        public RelayCommand CreateRuleFromCaptureCommand { get; private set; }
        public RelayCommand DiscardCaptureCommand { get; private set; }

        public UnqualifiedFocusedElement SelectedUnqualifiedCapture
        {
            get { return _selectedUnqualifiedCapture; }
            set
            {
                if (Set(ref _selectedUnqualifiedCapture, value))
                {
                    CreateRuleFromCaptureCommand.RaiseCanExecuteChanged();
                    DiscardCaptureCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public ConfigurationViewModel(AppServices services)
        {
            _services = services;
            MatchTypes = new ObservableCollection<RuleMatchType>((RuleMatchType[])Enum.GetValues(typeof(RuleMatchType)));
            Rules = new ObservableCollection<TrackingRule>();
            foreach (var rule in BuiltInRuleLibrary.GetAll()) Rules.Add(rule);
            foreach (var rule in services.Settings.CustomRules) Rules.Add(rule);
            ExtraKeywords = new ObservableCollection<string>(services.Settings.ExtraAIKeywords);
            ExtraUrls = new ObservableCollection<string>(services.Settings.ExtraAIUrlPatterns);
            ExtraProcesses = new ObservableCollection<string>(services.Settings.ExtraProcessNames);
            UnqualifiedCaptures = new ObservableCollection<UnqualifiedFocusedElement>();
            RefreshUnqualifiedCommand = new RelayCommand(async () => await RefreshUnqualifiedAsync());
            CreateRuleFromCaptureCommand = new RelayCommand(async () => await CreateRuleFromCaptureAsync(), () => SelectedUnqualifiedCapture != null);
            DiscardCaptureCommand = new RelayCommand(async () => await DiscardCaptureAsync(), () => SelectedUnqualifiedCapture != null);
            RefreshUnqualifiedCommand.Execute(null);
        }

        private async System.Threading.Tasks.Task RefreshUnqualifiedAsync()
        {
            var rows = await _services.Storage.QueryUnqualifiedCapturesAsync(200);
            UnqualifiedCaptures.Clear();
            foreach (var row in rows) UnqualifiedCaptures.Add(row);
        }

        private async System.Threading.Tasks.Task CreateRuleFromCaptureAsync()
        {
            var capture = SelectedUnqualifiedCapture;
            if (capture == null) return;

            var rule = new TrackingRule
            {
                Id = Guid.NewGuid(),
                Name = BuildRuleName(capture),
                IsEnabled = true,
                IsBuiltIn = false,
                Surface = capture.Surface,
                ProcessNamePattern = capture.ProcessName,
                UrlPattern = capture.Url,
                ProcessNameMatchType = RuleMatchType.Contains,
                WindowTitleMatchType = RuleMatchType.Contains,
                UrlMatchType = RuleMatchType.Contains,
                ElementNamePattern = capture.ElementName,
                AutomationIdPattern = capture.AutomationId,
                ElementDetailsPattern = capture.ElementDetails,
                Notes = "Created from unqualified focused element capture."
            };

            _services.Settings.CustomRules.Add(rule);
            Rules.Add(rule);
            _services.SettingsStore.SaveNow();
            await _services.Storage.DeleteUnqualifiedCaptureAsync(capture.Id);
            await RefreshUnqualifiedAsync();
        }

        private async System.Threading.Tasks.Task DiscardCaptureAsync()
        {
            var capture = SelectedUnqualifiedCapture;
            if (capture == null) return;
            await _services.Storage.DeleteUnqualifiedCaptureAsync(capture.Id);
            await RefreshUnqualifiedAsync();
        }

        private static string BuildRuleName(UnqualifiedFocusedElement capture)
        {
            var process = string.IsNullOrWhiteSpace(capture.ProcessName) ? "Unknown Process" : capture.ProcessName;
            var element = string.IsNullOrWhiteSpace(capture.ElementName) ? capture.AutomationId : capture.ElementName;
            if (string.IsNullOrWhiteSpace(element)) return "Captured " + process;
            if (element.Length > 40) element = element.Substring(0, 40);
            return "Captured " + process + " - " + element;
        }
    }
}
