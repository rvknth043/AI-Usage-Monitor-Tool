using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace UIInspector
{
    public class InspectorCapture
    {
        public DateTime Timestamp { get; set; }
        public string EventType { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ElementName { get; set; }
        public string ElementValue { get; set; }
        public string ControlType { get; set; }
        public string AutomationId { get; set; }
        public string ClassName { get; set; }
        public string RuntimeId { get; set; }
        public string FrameworkId { get; set; }
        public string HelpText { get; set; }
        public string BoundingRectangle { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string Error { get; set; }

        public string LocalTime
        {
            get { return Timestamp.ToLocalTime().ToString("dd-MM-yyyy HH:mm:ss.fff"); }
        }
    }

    public class PythonInspectorService : IDisposable
    {
        private Process _process;
        private CancellationTokenSource _readerCts;

        public event EventHandler<InspectorCapture> Captured;
        public event EventHandler<string> StatusChanged;
        public event EventHandler<string> ErrorReceived;

        public Task StartAsync(bool captureFromMouse)
        {
            return Task.Run(() =>
            {
                if (_process != null && !_process.HasExited) return;

                var python = DetectPython();
                if (string.IsNullOrWhiteSpace(python))
                {
                    RaiseStatus("Python not found");
                    return;
                }

                var scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scripts", "ui_inspector.py");
                if (!File.Exists(scriptPath))
                {
                    RaiseStatus("Script not found: " + scriptPath);
                    return;
                }

                _readerCts = new CancellationTokenSource();
                _process = new Process();
                _process.StartInfo.FileName = python;
                var modeArgument = captureFromMouse ? " --mouse" : "";
                _process.StartInfo.Arguments = string.Equals(Path.GetFileName(python), "py.exe", StringComparison.OrdinalIgnoreCase)
                    ? "-3 \"" + scriptPath + "\"" + modeArgument
                    : "\"" + scriptPath + "\"" + modeArgument;
                _process.StartInfo.UseShellExecute = false;
                _process.StartInfo.RedirectStandardOutput = true;
                _process.StartInfo.RedirectStandardError = true;
                _process.StartInfo.CreateNoWindow = true;
                _process.Start();

                Task.Run(() => ReadStdoutAsync(_readerCts.Token));
                Task.Run(() => ReadStderrAsync(_readerCts.Token));
                RaiseStatus("Inspecting");
            });
        }

        public Task StopAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    if (_process != null && !_process.HasExited)
                    {
                        _process.Kill();
                    }
                }
                catch
                {
                }
                finally
                {
                    if (_readerCts != null) _readerCts.Cancel();
                    RaiseStatus("Stopped");
                }
            });
        }

        private async Task ReadStdoutAsync(CancellationToken token)
        {
            var buffer = new StringBuilder();
            var chars = new char[512];
            while (!token.IsCancellationRequested && _process != null && !_process.HasExited)
            {
                var read = await _process.StandardOutput.ReadAsync(chars, 0, chars.Length);
                if (read <= 0) break;
                buffer.Append(chars, 0, read);
                var text = buffer.ToString();
                int index;
                while ((index = text.IndexOf('\n')) >= 0)
                {
                    var line = text.Substring(0, index).Trim();
                    text = text.Substring(index + 1);
                    HandleLine(line);
                }
                buffer.Clear();
                buffer.Append(text);
            }
        }

        private async Task ReadStderrAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _process != null && !_process.HasExited)
            {
                var line = await _process.StandardError.ReadLineAsync();
                if (line == null) break;
                var handler = ErrorReceived;
                if (handler != null) handler(this, line);
            }
        }

        private void HandleLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (!line.TrimStart().StartsWith("{")) return;

            try
            {
                var json = JObject.Parse(line);
                var evt = (string)json["event"];
                if (evt == "ready")
                {
                    RaiseStatus("Ready");
                    return;
                }
                if (evt != "element_captured") return;

                var capture = new InspectorCapture
                {
                    Timestamp = DateTime.UtcNow,
                    EventType = (string)json["event_type"] ?? "",
                    ProcessName = (string)json["process_name"] ?? "",
                    WindowTitle = (string)json["window_title"] ?? "",
                    ElementName = (string)json["element_name"] ?? "",
                    ElementValue = (string)json["element_value"] ?? "",
                    ControlType = (string)json["control_type"] ?? "",
                    AutomationId = (string)json["automation_id"] ?? "",
                    ClassName = (string)json["class_name"] ?? "",
                    RuntimeId = (string)json["runtime_id"] ?? "",
                    FrameworkId = (string)json["framework_id"] ?? "",
                    HelpText = (string)json["help_text"] ?? "",
                    BoundingRectangle = (string)json["bounding_rectangle"] ?? "",
                    Left = (double?)json["left"] ?? 0,
                    Top = (double?)json["top"] ?? 0,
                    Width = (double?)json["width"] ?? 0,
                    Height = (double?)json["height"] ?? 0,
                    Error = (string)json["error"] ?? ""
                };

                var handler = Captured;
                if (handler != null) handler(this, capture);
            }
            catch (Exception ex)
            {
                var handler = ErrorReceived;
                if (handler != null) handler(this, "Parse error: " + ex.Message + " | " + line);
            }
        }

        private static string DetectPython()
        {
            var candidates = new[] { "py.exe", "python.exe", "python3.exe" };
            foreach (var candidate in candidates)
            {
                try
                {
                    var args = string.Equals(candidate, "py.exe", StringComparison.OrdinalIgnoreCase) ? "-3 --version" : "--version";
                    var p = Process.Start(new ProcessStartInfo(candidate, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                    if (p != null && p.WaitForExit(1000) && p.ExitCode == 0) return candidate;
                }
                catch
                {
                }
            }

            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var root = Path.Combine(local, "Programs", "Python");
            if (Directory.Exists(root))
            {
                foreach (var file in Directory.GetFiles(root, "python.exe", SearchOption.AllDirectories)) return file;
            }

            return "";
        }

        private void RaiseStatus(string status)
        {
            var handler = StatusChanged;
            if (handler != null) handler(this, status);
        }

        public void Dispose()
        {
            StopAsync().Wait(1000);
        }
    }
}
