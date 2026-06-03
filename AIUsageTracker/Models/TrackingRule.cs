using System;

namespace AIUsageTracker
{
    public class TrackingRule
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public bool IsEnabled { get; set; }
        public bool IsBuiltIn { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public string ProcessNamePattern { get; set; }
        public RuleMatchType ProcessNameMatchType { get; set; }
        public string WindowTitlePattern { get; set; }
        public RuleMatchType WindowTitleMatchType { get; set; }
        public string UrlPattern { get; set; }
        public RuleMatchType UrlMatchType { get; set; }
        public string ElementNamePattern { get; set; }
        public string AutomationIdPattern { get; set; }
        public string ElementDetailsPattern { get; set; }
        public bool UseRegex { get; set; }
        public string Notes { get; set; }

        public TrackingRule()
        {
            Id = Guid.NewGuid();
            Name = "";
            IsEnabled = true;
            ProcessNameMatchType = RuleMatchType.Contains;
            WindowTitleMatchType = RuleMatchType.Contains;
            UrlMatchType = RuleMatchType.Contains;
        }
    }

    public enum RuleMatchType
    {
        Contains,
        StartsWith,
        EndsWith,
        Equals,
        Regex
    }

    public enum AIDetectionSurface
    {
        BrowserAI,
        Office365Copilot,
        TeamsCopilot,
        IdeAI,
        DesktopAI,
        Custom
    }
}
