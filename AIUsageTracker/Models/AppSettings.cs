using System.Collections.Generic;

namespace AIUsageTracker
{
    public class AppSettings
    {
        public TrackingMode Mode { get; set; }
        public int IntervalSeconds { get; set; }
        public int DeduplicationSeconds { get; set; }
        public bool StartMinimized { get; set; }
        public bool StartOnBoot { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool EnableBrowserTracking { get; set; }
        public bool EnableOfficeTracking { get; set; }
        public bool EnableTeamsTracking { get; set; }
        public bool EnableIDETracking { get; set; }
        public bool EnableDesktopAITracking { get; set; }
        public DataRetention Retention { get; set; }
        public string PythonPath { get; set; }
        public string LastWindowTab { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public List<TrackingRule> CustomRules { get; set; }
        public List<string> ExtraAIKeywords { get; set; }
        public List<string> ExtraAIUrlPatterns { get; set; }
        public List<string> ExtraProcessNames { get; set; }

        public AppSettings()
        {
            Mode = TrackingMode.Interval;
            IntervalSeconds = 5;
            DeduplicationSeconds = 2;
            MinimizeToTray = true;
            EnableBrowserTracking = true;
            EnableOfficeTracking = true;
            EnableTeamsTracking = true;
            EnableIDETracking = true;
            EnableDesktopAITracking = true;
            Retention = DataRetention.Days90;
            WindowWidth = 1280;
            WindowHeight = 800;
            CustomRules = new List<TrackingRule>();
            ExtraAIKeywords = new List<string>();
            ExtraAIUrlPatterns = new List<string>();
            ExtraProcessNames = new List<string>();
        }
    }

    public enum TrackingMode { Interval, FocusEvent }
    public enum DataRetention { Days7, Days30, Days90, Forever }
}
