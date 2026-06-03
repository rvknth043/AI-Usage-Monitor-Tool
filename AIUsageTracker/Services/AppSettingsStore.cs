using System;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using Serilog;

namespace AIUsageTracker.Services
{
    public class AppSettingsStore
    {
        private readonly Timer _saveTimer;
        public AppSettings Settings { get; private set; }

        public AppSettingsStore()
        {
            Directory.CreateDirectory(AppPaths.DataFolder);
            Settings = Load();
            _saveTimer = new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public void SaveDebounced()
        {
            _saveTimer.Change(500, Timeout.Infinite);
        }

        public void SaveNow()
        {
            try
            {
                var json = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                File.WriteAllText(AppPaths.SettingsPath, json);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to save settings");
            }
        }

        private static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppPaths.SettingsPath))
                {
                    return JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(AppPaths.SettingsPath)) ?? new AppSettings();
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load settings");
            }

            return new AppSettings();
        }
    }
}
