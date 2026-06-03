using System;
using System.IO;

namespace AIUsageTracker.Services
{
    public static class AppPaths
    {
        public static string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AIUsageTracker"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataFolder, "settings.json"); }
        }

        public static string ExtractedTrackerPath
        {
            get { return Path.Combine(DataFolder, "tracker.py"); }
        }

        public static string ExtractedFocusedInspectorPath
        {
            get { return Path.Combine(DataFolder, "focused_inspector.py"); }
        }
    }
}
