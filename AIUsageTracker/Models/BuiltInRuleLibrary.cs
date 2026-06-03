using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace AIUsageTracker
{
    public static class BuiltInRuleLibrary
    {
        private const string RulesFileName = "default-rules.json";

        public static List<TrackingRule> GetAll()
        {
            var rules = LoadRules();
            foreach (var rule in rules)
            {
                if (rule.Id == Guid.Empty) rule.Id = Guid.NewGuid();
                rule.IsBuiltIn = true;
            }
            return rules;
        }

        private static List<TrackingRule> LoadRules()
        {
            EnsureEditableRulesFile();
            var rules = TryLoadRules(EditableRulesPath);
            if (rules.Count > 0) return rules;
            return TryLoadRules(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", RulesFileName));
        }

        private static List<TrackingRule> TryLoadRules(string path)
        {
            try
            {
                if (!File.Exists(path)) return new List<TrackingRule>();
                var json = File.ReadAllText(path);
                return JsonConvert.DeserializeObject<List<TrackingRule>>(json) ?? new List<TrackingRule>();
            }
            catch
            {
                return new List<TrackingRule>();
            }
        }

        private static void EnsureEditableRulesFile()
        {
            var editablePath = EditableRulesPath;
            if (File.Exists(editablePath)) return;

            Directory.CreateDirectory(Path.GetDirectoryName(editablePath));
            var bundledPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config", RulesFileName);
            if (File.Exists(bundledPath))
            {
                File.Copy(bundledPath, editablePath, false);
            }
        }

        public static string EditableRulesPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AIUsageTracker", RulesFileName);
            }
        }
    }
}
