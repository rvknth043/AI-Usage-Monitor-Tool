using System;
using System.Collections.Generic;

namespace AIUsageTracker.Services
{
    public class SurfaceClassifier
    {
        private readonly AppSettings _settings;
        private readonly HashSet<string> _browsers = Set("chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "iexplore.exe");
        private readonly HashSet<string> _office = Set("winword.exe", "excel.exe", "powerpnt.exe", "outlook.exe", "onenote.exe", "msaccess.exe");
        private readonly HashSet<string> _teams = Set("teams.exe", "ms-teams.exe", "msteams.exe");
        private readonly HashSet<string> _ides = Set("code.exe", "code - insiders.exe", "cursor.exe", "windsurf.exe", "devenv.exe", "idea64.exe", "pycharm64.exe", "webstorm64.exe", "rider64.exe", "clion64.exe", "goland64.exe", "phpstorm64.exe", "rubymine64.exe", "eclipse.exe", "javaw.exe", "windowsterminal.exe", "wt.exe", "alacritty.exe", "wezterm.exe", "nvim.exe");
        private readonly HashSet<string> _desktopAi = Set("copilot.exe", "microsoftcopilot.exe", "m365copilot.exe", "lmstudio.exe", "jan.exe", "gpt4all.exe", "codex.exe", "claude.exe");

        public SurfaceClassifier(AppSettings settings)
        {
            _settings = settings;
        }

        public ClassificationResult Classify(FocusedElementData data)
        {
            var proc = (data.ProcessName ?? "").ToLowerInvariant();
            var combined = ((data.WindowTitle ?? "") + " " + (data.ElementName ?? "") + " " + (data.AutomationId ?? "") + " " + (data.ElementValue ?? "") + " " + (data.ElementDetails ?? "")).ToLowerInvariant();

            if (_browsers.Contains(proc))
            {
                if (IsMicrosoft365WebCopilot(data, combined))
                {
                    return new ClassificationResult(AIDetectionSurface.Office365Copilot, "Microsoft 365 Copilot", OfficeWebTool(data.WindowTitle));
                }

                var ruleClassification = ClassifyBrowserRule(data);
                if (ruleClassification != null)
                {
                    return ruleClassification;
                }

                var tool = BrowserTool(data.Url);
                if (tool == null)
                {
                    tool = BrowserTool(combined);
                }
                return tool == null ? null : new ClassificationResult(AIDetectionSurface.BrowserAI, "Browser AI", tool);
            }

            if (_office.Contains(proc))
            {
                return new ClassificationResult(AIDetectionSurface.Office365Copilot, "Microsoft 365 Copilot", OfficeTool(proc));
            }

            if (_teams.Contains(proc))
            {
                if (!HasTeamsCopilotSignal(combined))
                {
                    return null;
                }

                var label = combined.Contains("recap") ? "Teams Meeting Recap" : "Teams Copilot";
                return new ClassificationResult(AIDetectionSurface.TeamsCopilot, label, "Teams Copilot");
            }

            if (proc == "m365copilot.exe")
            {
                return new ClassificationResult(AIDetectionSurface.Office365Copilot, "Microsoft 365 Copilot", "Microsoft 365 Copilot");
            }

            if (_ides.Contains(proc))
            {
                if (IsSignalRequiredIde(proc) && !HasIdeAISignal(combined))
                {
                    return null;
                }

                return new ClassificationResult(AIDetectionSurface.IdeAI, "IDE AI Assistant", IdeTool(proc, combined));
            }

            if (_desktopAi.Contains(proc) || combined.Contains("codex"))
            {
                return new ClassificationResult(AIDetectionSurface.DesktopAI, "Desktop AI", DesktopTool(proc, combined));
            }

            foreach (var rule in BuiltInRuleLibrary.GetAll())
            {
                if (rule.Surface == AIDetectionSurface.DesktopAI && RuleMatcher.Matches(rule, data))
                {
                    return new ClassificationResult(AIDetectionSurface.DesktopAI, "Desktop AI", rule.Name.Replace(" App", ""));
                }
            }

            foreach (var rule in _settings.CustomRules ?? new List<TrackingRule>())
            {
                if (RuleMatcher.Matches(rule, data))
                {
                    return new ClassificationResult(rule.Surface, SurfaceLabel(rule.Surface), rule.Name);
                }
            }

            foreach (var extra in _settings.ExtraProcessNames)
            {
                if (proc.Equals(extra, StringComparison.OrdinalIgnoreCase))
                {
                    return new ClassificationResult(AIDetectionSurface.Custom, "Custom AI", extra);
                }
            }

            return null;
        }

        public bool ShouldInspectForeground(FocusedElementData data)
        {
            var proc = (data.ProcessName ?? "").ToLowerInvariant();
            var title = (data.WindowTitle ?? "").ToLowerInvariant();
            var url = (data.Url ?? "").ToLowerInvariant();
            var text = title + " " + url;

            if (MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, null) ||
                MatchesAnyRuleForeground(_settings.CustomRules, data, null))
            {
                return true;
            }

            if (proc == "cursor.exe")
            {
                return true;
            }

            if (_teams.Contains(proc))
            {
                return true;
            }

            if (_browsers.Contains(proc))
            {
                return MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, AIDetectionSurface.BrowserAI) ||
                       MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, AIDetectionSurface.Office365Copilot) ||
                       MatchesAnyRuleForeground(_settings.CustomRules, data, null);
            }

            if (_office.Contains(proc))
            {
                return MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, AIDetectionSurface.Office365Copilot) ||
                       MatchesAnyRuleForeground(_settings.CustomRules, data, null);
            }

            if (_ides.Contains(proc))
            {
                return MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, AIDetectionSurface.IdeAI) ||
                       MatchesAnyRuleForeground(_settings.CustomRules, data, null);
            }

            if (_desktopAi.Contains(proc) || text.Contains("codex"))
            {
                return MatchesAnyRuleForeground(BuiltInRuleLibrary.GetAll(), data, AIDetectionSurface.DesktopAI) ||
                       MatchesAnyRuleForeground(_settings.CustomRules, data, null);
            }

            foreach (var extra in _settings.ExtraProcessNames)
            {
                if (proc.Equals(extra, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return MatchesAnyRuleForeground(_settings.CustomRules, data, null);
        }

        private static bool MatchesAnyRuleForeground(IEnumerable<TrackingRule> rules, FocusedElementData data, AIDetectionSurface? surface)
        {
            if (rules == null) return false;
            foreach (var rule in rules)
            {
                if (rule == null || !rule.IsEnabled) continue;
                if (surface.HasValue && rule.Surface != surface.Value) continue;
                if (!HasForegroundSignal(rule)) continue;
                if (RuleMatcher.MatchesForeground(rule, data))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasForegroundSignal(TrackingRule rule)
        {
            return !string.IsNullOrWhiteSpace(rule.WindowTitlePattern) ||
                   !string.IsNullOrWhiteSpace(rule.UrlPattern);
        }

        private static string SurfaceLabel(AIDetectionSurface surface)
        {
            if (surface == AIDetectionSurface.BrowserAI) return "Browser AI";
            if (surface == AIDetectionSurface.Office365Copilot) return "Microsoft 365 Copilot";
            if (surface == AIDetectionSurface.TeamsCopilot) return "Teams Copilot";
            if (surface == AIDetectionSurface.IdeAI) return "IDE AI Assistant";
            if (surface == AIDetectionSurface.DesktopAI) return "Desktop AI";
            return "Custom AI";
        }

        private static HashSet<string> Set(params string[] values)
        {
            return new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
        }

        private static string BrowserTool(string url)
        {
            url = (url ?? "").ToLowerInvariant();
            if (url.Contains("codex")) return "Codex";
            if (url.Contains("chat.openai.com") || url.Contains("chatgpt.com")) return "ChatGPT";
            if (url.Contains("chatgpt") || url.Contains("openai")) return "ChatGPT";
            if (url.Contains("claude.ai")) return "Claude";
            if (url.Contains("claude")) return "Claude";
            if (url.Contains("gemini.google.com") || url.Contains("bard.google.com")) return "Gemini";
            if (url.Contains("gemini") || url.Contains("bard")) return "Gemini";
            if (url.Contains("perplexity.ai")) return "Perplexity";
            if (url.Contains("perplexity")) return "Perplexity";
            if (url.Contains("copilot.microsoft.com")) return "Copilot (Web)";
            if (url.Contains("copilot")) return "Copilot (Web)";
            if (url.Contains("ql-editor") && url.Contains("new-input-ui")) return "Gemini";
            if (url.Contains("poe.com")) return "Poe";
            if (url.Contains("you.com")) return "You.com";
            if (url.Contains("huggingface.co")) return "HuggingChat";
            if (url.Contains("mistral.ai")) return "Mistral";
            if (url.Contains("groq.com")) return "Groq";
            if (url.Contains("together.ai")) return "Together AI";
            return null;
        }

        private static string OfficeTool(string proc)
        {
            if (proc == "winword.exe") return "Word Copilot";
            if (proc == "excel.exe") return "Excel Copilot";
            if (proc == "powerpnt.exe") return "PowerPoint Copilot";
            if (proc == "outlook.exe") return "Outlook Copilot";
            if (proc == "onenote.exe") return "OneNote Copilot";
            return "Microsoft 365 Copilot";
        }

        private static bool IsMicrosoft365WebCopilot(FocusedElementData data, string combined)
        {
            var title = (data.WindowTitle ?? "").ToLowerInvariant();
            var element = (data.ElementName ?? "").ToLowerInvariant();
            var automationId = (data.AutomationId ?? "").ToLowerInvariant();

            if (automationId.Contains("m365-chat") || automationId.Contains("copilot") || automationId.Contains("chat-editor"))
            {
                return IsOfficeWebDocument(title) ||
                       element.Contains("chat") ||
                       element.Contains("message copilot") ||
                       element.Contains("describe what you'd like");
            }

            if (IsOfficeWebDocument(title) &&
                (element.Contains("chat input") ||
                 element.Contains("message copilot") ||
                 element.Contains("describe what you'd like") ||
                 combined.Contains("ask copilot") ||
                 combined.Contains("draft with copilot") ||
                 combined.Contains("rewrite") ||
                 combined.Contains("summarize")))
            {
                return true;
            }

            return false;
        }

        private static bool IsOfficeWebDocument(string title)
        {
            return title.Contains(".docx") ||
                   title.Contains(".xlsx") ||
                   title.Contains(".pptx") ||
                   title.Contains("word") ||
                   title.Contains("excel") ||
                   title.Contains("outlook") ||
                   title.Contains("inbox") ||
                   title.Contains("powerpoint") ||
                   title.Contains("office") ||
                   title.Contains("microsoft 365");
        }

        private static string OfficeWebTool(string title)
        {
            title = (title ?? "").ToLowerInvariant();
            if (title.Contains(".docx") || title.Contains("word")) return "Word Copilot (Web)";
            if (title.Contains(".xlsx") || title.Contains("excel")) return "Excel Copilot (Web)";
            if (title.Contains("outlook") || title.Contains("inbox")) return "Outlook Copilot (Web)";
            if (title.Contains(".pptx") || title.Contains("powerpoint")) return "PowerPoint Copilot (Web)";
            return "Microsoft 365 Copilot (Web)";
        }

        private static bool HasTeamsCopilotSignal(string text)
        {
            text = text ?? "";
            return text.Contains("copilot") ||
                   text.Contains("recap") ||
                   text.Contains("m365-chat") ||
                   text.Contains("microsoft 365 chat") ||
                   text.Contains("ai-compose") ||
                   text.Contains("ai-rewrite") ||
                   text.Contains("copilotpane") ||
                   text.Contains("copilot-channel");
        }

        private ClassificationResult ClassifyBrowserRule(FocusedElementData data)
        {
            foreach (var rule in BuiltInRuleLibrary.GetAll())
            {
                if ((rule.Surface == AIDetectionSurface.BrowserAI || rule.Surface == AIDetectionSurface.Office365Copilot) &&
                    RuleMatcher.Matches(rule, data))
                {
                    if (rule.Surface == AIDetectionSurface.Office365Copilot)
                    {
                        return new ClassificationResult(AIDetectionSurface.Office365Copilot, "Microsoft 365 Copilot", OfficeWebTool(data.WindowTitle));
                    }

                    return new ClassificationResult(AIDetectionSurface.BrowserAI, "Browser AI", BrowserRuleTool(rule.Name));
                }
            }

            return null;
        }

        private static string BrowserRuleTool(string ruleName)
        {
            ruleName = (ruleName ?? "").ToLowerInvariant();
            if (ruleName.Contains("chatgpt")) return "ChatGPT";
            if (ruleName.Contains("copilot")) return "Copilot (Web)";
            if (ruleName.Contains("gemini")) return "Gemini";
            return ruleName;
        }

        private static string IdeTool(string proc, string text)
        {
            if (text.Contains("codex")) return "Codex";
            if (proc == "cursor.exe") return "Cursor AI";
            if (proc == "windsurf.exe") return "Windsurf / Cascade";
            if (proc == "devenv.exe") return text.Contains("intellicode") ? "IntelliCode" : "GitHub Copilot (Visual Studio)";
            if (proc.Contains("idea") || proc.Contains("pycharm") || proc.Contains("webstorm") || proc.Contains("rider") || proc.Contains("clion") || proc.Contains("goland") || proc.Contains("phpstorm") || proc.Contains("rubymine")) return "JetBrains AI Assistant";
            if (proc == "eclipse.exe" || proc == "javaw.exe")
            {
                if (text.Contains("copilot4eclipse") || text.Contains("copilot")) return "Eclipse Copilot";
                if (text.Contains("amazon q")) return "Amazon Q";
                return "Tabnine";
            }
            if (proc.Contains("terminal") || proc == "wt.exe" || proc == "alacritty.exe" || proc == "wezterm.exe" || proc == "nvim.exe") return "GitHub Copilot CLI";
            return "GitHub Copilot (VS Code)";
        }

        private static bool IsSignalRequiredIde(string proc)
        {
            return proc == "eclipse.exe" || proc == "javaw.exe";
        }

        private static bool HasIdeAISignal(string text)
        {
            text = text ?? "";
            return text.Contains("github copilot") ||
                   text.Contains("copilot4eclipse") ||
                   text.Contains("copilot chat") ||
                   text.Contains("ask copilot") ||
                   text.Contains("copilotchat") ||
                   text.Contains("@workspace") ||
                   text.Contains("tabnine") ||
                   text.Contains("amazon q") ||
                   text.Contains("codewhisperer") ||
                   text.Contains("ai suggestion") ||
                   text.Contains("ai assistant") ||
                   text.Contains("ask ai") ||
                   text.Contains("ai chat") ||
                   text.Contains("aichat") ||
                   text.Contains("messageinput");
        }

        private static string DesktopTool(string proc, string text)
        {
            if (proc == "codex.exe" || text.Contains("codex")) return "Codex";
            if (proc == "claude.exe") return "Claude";
            if (proc == "m365copilot.exe") return "Microsoft 365 Copilot";
            if (proc == "copilot.exe" || proc == "microsoftcopilot.exe") return "Windows Copilot";
            if (proc == "lmstudio.exe") return "LM Studio";
            if (proc == "jan.exe") return "Jan.ai";
            if (proc == "gpt4all.exe") return "GPT4All";
            return "Desktop AI";
        }
    }
}
