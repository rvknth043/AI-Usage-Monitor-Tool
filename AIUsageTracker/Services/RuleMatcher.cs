using System;
using System.Text.RegularExpressions;

namespace AIUsageTracker.Services
{
    public static class RuleMatcher
    {
        public static bool Matches(TrackingRule rule, FocusedElementData data)
        {
            if (rule == null || !rule.IsEnabled) return false;
            return MatchesPart(rule.ProcessNamePattern, data.ProcessName, rule.UseRegex, rule.ProcessNameMatchType)
                && MatchesPart(rule.WindowTitlePattern, data.WindowTitle, rule.UseRegex, rule.WindowTitleMatchType)
                && MatchesPart(rule.UrlPattern, data.Url, rule.UseRegex, rule.UrlMatchType)
                && MatchesPart(rule.ElementNamePattern, data.ElementName, rule.UseRegex)
                && MatchesPart(rule.AutomationIdPattern, data.AutomationId, rule.UseRegex)
                && MatchesPart(rule.ElementDetailsPattern, data.ElementDetails, rule.UseRegex);
        }

        public static bool MatchesForeground(TrackingRule rule, FocusedElementData data)
        {
            if (rule == null || !rule.IsEnabled) return false;
            return MatchesPart(rule.ProcessNamePattern, data.ProcessName, rule.UseRegex, rule.ProcessNameMatchType)
                && MatchesPart(rule.WindowTitlePattern, data.WindowTitle, rule.UseRegex, rule.WindowTitleMatchType)
                && MatchesPart(rule.UrlPattern, data.Url, rule.UseRegex, rule.UrlMatchType);
        }

        public static bool MatchesPart(string pattern, string value, bool regex)
        {
            return MatchesPart(pattern, value, regex, RuleMatchType.Contains);
        }

        public static bool MatchesPart(string pattern, string value, bool regex, RuleMatchType matchType)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return true;
            value = value ?? "";
            if (regex || matchType == RuleMatchType.Regex)
            {
                return Regex.IsMatch(value, pattern, RegexOptions.IgnoreCase);
            }

            var parts = pattern.Split('|');
            foreach (var rawPart in parts)
            {
                var part = rawPart.Trim();
                if (part.Length == 0) continue;
                if (MatchesLiteralPart(part, value, matchType))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesLiteralPart(string part, string value, RuleMatchType matchType)
        {
            if (part.IndexOf('*') >= 0 || part.IndexOf('?') >= 0)
            {
                var wildcard = "^" + Regex.Escape(part).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                if (Regex.IsMatch(value, wildcard, RegexOptions.IgnoreCase)) return true;
            }

            if (matchType == RuleMatchType.StartsWith) return value.StartsWith(part, StringComparison.OrdinalIgnoreCase);
            if (matchType == RuleMatchType.EndsWith) return value.EndsWith(part, StringComparison.OrdinalIgnoreCase);
            if (matchType == RuleMatchType.Equals) return string.Equals(value, part, StringComparison.OrdinalIgnoreCase);
            return value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
