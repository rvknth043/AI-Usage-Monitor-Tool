using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace AIUsageTracker.Services
{
    public class ForegroundContextService
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        public FocusedElementData Capture()
        {
            var result = new FocusedElementData { EventType = "wpf_prefilter" };
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                {
                    result.Error = "no_foreground_window";
                    return result;
                }

                result.WindowTitle = ReadWindowTitle(hwnd);
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid > 0)
                {
                    using (var process = Process.GetProcessById((int)pid))
                    {
                        result.ProcessName = process.ProcessName + ".exe";
                    }
                }

                if (IsBrowser(result.ProcessName))
                {
                    result.Url = TryReadBrowserUrl(hwnd);
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }

            return result;
        }

        private static string ReadWindowTitle(IntPtr hwnd)
        {
            var buffer = new StringBuilder(1024);
            GetWindowText(hwnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        private static bool IsBrowser(string processName)
        {
            var proc = (processName ?? "").ToLowerInvariant();
            return proc == "chrome.exe" ||
                   proc == "msedge.exe" ||
                   proc == "firefox.exe" ||
                   proc == "brave.exe" ||
                   proc == "opera.exe" ||
                   proc == "vivaldi.exe" ||
                   proc == "iexplore.exe";
        }

        private static string TryReadBrowserUrl(IntPtr hwnd)
        {
            try
            {
                var root = AutomationElement.FromHandle(hwnd);
                if (root == null) return "";
                return FindAddressBarValue(root) ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string FindAddressBarValue(AutomationElement root)
        {
            if (root == null) return null;

            AutomationElementCollection children;
            try
            {
                children = root.FindAll(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            }
            catch
            {
                return null;
            }

            foreach (AutomationElement child in children)
            {
                if (!IsAddressBar(child)) continue;
                var value = ReadValue(child);
                if (LooksLikeUrl(value)) return value;
            }

            foreach (AutomationElement child in children)
            {
                var value = ReadValue(child);
                if (LooksLikeUrl(value)) return value;
            }

            return null;
        }

        private static bool IsAddressBar(AutomationElement element)
        {
            try
            {
                var controlType = element.Current.ControlType;
                if (controlType != ControlType.Edit) return false;

                var automationId = (element.Current.AutomationId ?? "").ToLowerInvariant();
                var name = (element.Current.Name ?? "").ToLowerInvariant();
                return automationId.Contains("addresseditbox") ||
                       automationId.Contains("urlbar-input") ||
                       automationId.Contains("omnibox") ||
                       automationId.Contains("addressbox") ||
                       automationId.Contains("urlbar") ||
                       automationId.Contains("location") ||
                       automationId.Contains("search") ||
                       name.Contains("address and search bar") ||
                       name.Contains("address bar") ||
                       name.Contains("location bar") ||
                       name.Contains("search or type url") ||
                       name.Contains("search or enter address") ||
                       name.Contains("search or enter web address");
            }
            catch
            {
                return false;
            }
        }

        private static string ReadValue(AutomationElement element)
        {
            try
            {
                object pattern;
                if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                {
                    return ((ValuePattern)pattern).Current.Value ?? "";
                }
            }
            catch
            {
            }

            return "";
        }

        private static bool LooksLikeUrl(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0 || value.IndexOf(' ') >= 0) return false;
            return value.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase) ||
                   value.StartsWith("edge://", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains(".");
        }
    }
}
