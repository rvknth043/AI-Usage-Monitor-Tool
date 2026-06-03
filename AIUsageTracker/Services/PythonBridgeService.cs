using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;

namespace AIUsageTracker.Services
{
    public class PythonBridgeService : IDisposable
    {
        private readonly AppSettings _settings;
        private string _pythonPath;

        public event EventHandler<FocusedElementData> ElementCaptured;
        public event EventHandler<PromptSubmissionData> PromptSubmitted;
        public event EventHandler<PromptSubmissionData> KeyCounted;
        public event EventHandler<string> StatusChanged;

        public PythonBridgeService(AppSettings settings)
        {
            _settings = settings;
        }

        public Task StartAsync()
        {
            OnStatus("Starting");
            ExtractFocusedInspector();
            _pythonPath = DetectPython();
            if (string.IsNullOrWhiteSpace(_pythonPath))
            {
                OnStatus("Python not found");
                return Task.FromResult(0);
            }

            OnStatus("Ready");
            return Task.FromResult(0);
        }

        public Task SendCommandAsync(object command)
        {
            return Task.Run(() =>
            {
                var json = JsonConvert.SerializeObject(command);
                var parsed = JObject.Parse(json);
                var commandName = (string)parsed["command"] ?? "";
                if (!string.Equals(commandName, "capture_focused_element", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                RunFocusedInspector(json);
            });
        }

        public Task StopAsync()
        {
            OnStatus("Stopped");
            return Task.FromResult(0);
        }

        private void RunFocusedInspector(string commandJson)
        {
            if (string.IsNullOrWhiteSpace(_pythonPath))
            {
                OnStatus("Python not found");
                return;
            }

            var process = new Process();
            process.StartInfo.FileName = _pythonPath;
            process.StartInfo.Arguments = string.Equals(Path.GetFileName(_pythonPath), "py.exe", StringComparison.OrdinalIgnoreCase)
                ? "-3 \"" + AppPaths.ExtractedFocusedInspectorPath + "\""
                : "\"" + AppPaths.ExtractedFocusedInspectorPath + "\"";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardInput = true;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.CreateNoWindow = true;

            try
            {
                process.Start();
                process.StandardInput.Write(commandJson);
                process.StandardInput.Close();

                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    Log.Warning("Focused inspector timed out.");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(stderr))
                {
                    Log.Warning("Focused inspector stderr: {Line}", stderr.Trim());
                }

                foreach (var rawLine in stdout.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    HandleLine(rawLine.Trim());
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Focused inspector failed.");
            }
            finally
            {
                process.Dispose();
            }
        }

        private void HandleLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (!line.TrimStart().StartsWith("{"))
            {
                Log.Warning("Python stdout noise: {Line}", line);
                return;
            }

            try
            {
                var json = JObject.Parse(line);
                var evt = (string)json["event"];
                if (evt == "element_captured")
                {
                    var data = new FocusedElementData
                    {
                        EventType = (string)json["event_type"] ?? "",
                        ProcessName = (string)json["process_name"] ?? "",
                        WindowTitle = (string)json["window_title"] ?? "",
                        ElementName = (string)json["element_name"] ?? "",
                        ElementValue = (string)json["element_value"] ?? "",
                        ElementDetails = (string)json["element_details"] ?? "",
                        ControlType = (string)json["control_type"] ?? "",
                        AutomationId = (string)json["automation_id"] ?? "",
                        Url = (string)json["url"] ?? "",
                        Error = (string)json["error"] ?? ""
                    };
                    Log.Information("Python event: process={Process} title={Title} element={Element} url={Url} error={Error}",
                        data.ProcessName,
                        data.WindowTitle,
                        data.ElementName,
                        data.Url,
                        data.Error);
                    var captured = ElementCaptured;
                    if (captured != null) captured(this, data);
                }
                else if (evt == "prompt_submitted")
                {
                    var data = new PromptSubmissionData
                    {
                        Reason = (string)json["reason"] ?? "",
                        ProcessName = (string)json["process_name"] ?? "",
                        WindowTitle = (string)json["window_title"] ?? "",
                        ElementName = (string)json["element_name"] ?? "",
                        ControlType = (string)json["control_type"] ?? "",
                        AutomationId = (string)json["automation_id"] ?? "",
                        KeyCount = (int?)json["key_count"] ?? 0
                    };
                    Log.Information("Prompt submitted: reason={Reason} keyCount={KeyCount} process={Process} title={Title} element={Element} automationId={AutomationId}",
                        data.Reason,
                        data.KeyCount,
                        data.ProcessName,
                        data.WindowTitle,
                        data.ElementName,
                        data.AutomationId);
                    var submitted = PromptSubmitted;
                    if (submitted != null) submitted(this, data);
                }
                else if (evt == "key_counted")
                {
                    var data = new PromptSubmissionData
                    {
                        ProcessName = (string)json["process_name"] ?? "",
                        WindowTitle = (string)json["window_title"] ?? "",
                        KeyCount = (int?)json["key_count"] ?? 0
                    };
                    Log.Information("Key counted: keyCount={KeyCount} process={Process} title={Title}",
                        data.KeyCount,
                        data.ProcessName,
                        data.WindowTitle);
                    var counted = KeyCounted;
                    if (counted != null) counted(this, data);
                }
                else if (evt == "ready" || evt == "pong" || evt == "mode_started")
                {
                    OnStatus(evt);
                }
                else if (evt == "error")
                {
                    Log.Warning("Python bridge error: {Line}", line);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not parse Python line {Line}", line);
            }
        }

        private static void ExtractFocusedInspector()
        {
            Directory.CreateDirectory(AppPaths.DataFolder);
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("AIUsageTracker.Assets.focused_inspector.py"))
            {
                if (stream == null)
                {
                    var source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "focused_inspector.py");
                    if (File.Exists(source))
                    {
                        File.Copy(source, AppPaths.ExtractedFocusedInspectorPath, true);
                    }
                    else
                    {
                        Log.Warning("focused_inspector.py was not found as an embedded resource or content file. Expected content path: {Path}", source);
                    }
                    return;
                }
                using (var file = File.Create(AppPaths.ExtractedFocusedInspectorPath))
                {
                    stream.CopyTo(file);
                }
            }
        }

        private string DetectPython()
        {
            if (!string.IsNullOrWhiteSpace(_settings.PythonPath) && File.Exists(_settings.PythonPath)) return _settings.PythonPath;
            var candidates = new[]
            {
                new { FileName = "py.exe", Arguments = "-3 --version", RunFileName = "py.exe", RunArgumentsPrefix = "-3 " },
                new { FileName = "python.exe", Arguments = "--version", RunFileName = "python.exe", RunArgumentsPrefix = "" },
                new { FileName = "python3.exe", Arguments = "--version", RunFileName = "python3.exe", RunArgumentsPrefix = "" }
            };
            foreach (var candidate in candidates)
            {
                try
                {
                    var p = Process.Start(new ProcessStartInfo(candidate.FileName, candidate.Arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                    if (p != null && p.WaitForExit(1000) && p.ExitCode == 0)
                    {
                        return candidate.RunFileName;
                    }
                }
                catch { }
            }
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var root = Path.Combine(local, "Programs", "Python");
            if (Directory.Exists(root))
            {
                foreach (var file in Directory.GetFiles(root, "python.exe", SearchOption.AllDirectories)) return file;
            }
            return null;
        }

        private void OnStatus(string status)
        {
            var changed = StatusChanged;
            if (changed != null) changed(this, status);
        }

        public void Dispose()
        {
            StopAsync().Wait(1000);
        }
    }
}
