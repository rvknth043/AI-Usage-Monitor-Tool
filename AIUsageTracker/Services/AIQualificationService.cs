using System;
using System.Collections.Generic;
using System.Linq;

namespace AIUsageTracker.Services
{
    public class AIQualificationService
    {
        private readonly AppSettings _settings;
        private readonly string[] _keywords = { "copilot", "ask copilot", "draft with copilot", "rewrite", "summarize", "explain", "ai assistant", "github copilot", "cursor", "cascade", "tabnine", "amazon q", "chatgpt", "claude", "codex", "gemini", "perplexity", "chat input", "message copilot", "describe what you'd like", "write your prompt", "m365-chat", "chat-editor", "prompt-textarea", "userinput", "ql-editor", "new-input-ui", "promirror" };

        public AIQualificationService(AppSettings settings)
        {
            _settings = settings;
        }

        public QualificationResult Qualify(FocusedElementData data, ClassificationResult classification)
        {
            var score = 0;
            var reasons = new List<string>();
            var proc = (data.ProcessName ?? "").ToLowerInvariant();
            var text = string.Join(" ", data.WindowTitle, data.ElementName, data.AutomationId, data.ElementValue, data.ElementDetails, data.Url).ToLowerInvariant();
            var matchedRule = "";

            foreach (var rule in BuiltInRuleLibrary.GetAll().Concat(_settings.CustomRules ?? new List<TrackingRule>()))
            {
                if (RuleMatcher.Matches(rule, data))
                {
                    matchedRule = rule.Name;
                    score += rule.IsBuiltIn ? 2 : 3;
                    reasons.Add("rule:" + rule.Name);
                    break;
                }
            }

            if (classification.Surface == AIDetectionSurface.BrowserAI)
            {
                if (!string.IsNullOrWhiteSpace(data.Url))
                {
                    score += 4;
                    reasons.Add("known AI URL");
                }
                else if (text.Contains("chat input") || text.Contains("message copilot") || text.Contains("copilot") || text.Contains("chatgpt") || text.Contains("claude") || text.Contains("gemini") || text.Contains("perplexity") || text.Contains("prompt-textarea") || text.Contains("ql-editor"))
                {
                    score += 3;
                    reasons.Add("browser AI UI signal");
                }

                if (string.Equals(data.ControlType, "Edit", StringComparison.OrdinalIgnoreCase)) score += 1;
            }
            else if (classification.Surface == AIDetectionSurface.Office365Copilot || classification.Surface == AIDetectionSurface.TeamsCopilot || classification.Surface == AIDetectionSurface.IdeAI)
            {
                if (classification.Surface == AIDetectionSurface.TeamsCopilot)
                {
                    if (HasTeamsCopilotSignal(text)) { score += 4; reasons.Add("Teams Copilot signal"); }
                    if (text.Contains("copilot") || text.Contains("recap") || text.Contains("m365-chat")) { score += 2; reasons.Add("Teams AI title/pane"); }
                }
                else
                {
                    if (ContainsAny(text, _keywords) || ContainsAny(text, _settings.ExtraAIKeywords)) { score += 4; reasons.Add("AI UI signal"); }
                    if (text.Contains("copilot") || text.Contains("recap") || text.Contains("ai assistant") || text.Contains("m365-chat") || text.Contains("chat-editor")) { score += 2; reasons.Add("AI title/pane"); }
                }

                if (classification.Surface == AIDetectionSurface.TeamsCopilot && IsSparseCapture(data) && IsTeamsProcess(proc))
                {
                    score += 2;
                    reasons.Add("Teams sparse UIA fallback");
                }

                if (classification.Surface == AIDetectionSurface.IdeAI && IsSparseCapture(data) && IsKnownSparseIdeAIHost(proc, text))
                {
                    score += 2;
                    reasons.Add("IDE sparse UIA fallback");
                }
            }
            else if (classification.Surface == AIDetectionSurface.DesktopAI)
            {
                score += 4;
                reasons.Add("known desktop AI process");
            }

            if (ContainsAny(text, _settings.ExtraAIUrlPatterns)) { score += 2; reasons.Add("custom URL signal"); }
            if (ContainsAny(text, _settings.ExtraAIKeywords)) { score += 1; reasons.Add("custom keyword"); }

            return new QualificationResult(score >= 2, score, string.Join(", ", reasons), matchedRule);
        }

        private static bool ContainsAny(string text, IEnumerable<string> needles)
        {
            if (needles == null) return false;
            return needles.Any(k => !string.IsNullOrWhiteSpace(k) && text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool IsSparseCapture(FocusedElementData data)
        {
            return string.IsNullOrWhiteSpace(data.ElementName) &&
                   string.IsNullOrWhiteSpace(data.AutomationId) &&
                   string.IsNullOrWhiteSpace(data.ElementValue);
        }

        private static bool IsTeamsProcess(string proc)
        {
            return proc == "teams.exe" || proc == "ms-teams.exe" || proc == "msteams.exe";
        }

        private static bool HasTeamsCopilotSignal(string text)
        {
            return text.Contains("copilot") ||
                   text.Contains("recap") ||
                   text.Contains("m365-chat") ||
                   text.Contains("microsoft 365 chat") ||
                   text.Contains("ai-compose") ||
                   text.Contains("ai-rewrite") ||
                   text.Contains("copilotpane") ||
                   text.Contains("copilot-channel");
        }

        private static bool IsKnownSparseIdeAIHost(string proc, string text)
        {
            if (proc == "cursor.exe" || proc == "windsurf.exe" || proc == "codex.exe") return true;
            if ((proc == "eclipse.exe" || proc == "javaw.exe") && text.Contains("eclipse")) return true;
            return false;
        }
    }
}
