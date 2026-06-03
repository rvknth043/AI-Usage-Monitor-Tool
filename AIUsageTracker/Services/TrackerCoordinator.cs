using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Serilog;

namespace AIUsageTracker.Services
{
    public class TrackerCoordinator
    {
        private readonly AppSettings _settings;
        private readonly ForegroundContextService _foreground;
        private readonly PythonBridgeService _python;
        private readonly SurfaceClassifier _classifier;
        private readonly AIQualificationService _qualification;
        private readonly StorageService _storage;
        private Timer _timer;
        private Timer _foregroundMonitorTimer;
        private string _lastKey;
        private DateTime _lastSeen;
        private int _captureInProgress;
        private int _foregroundMonitorInProgress;
        private bool _focusHandlerRegistered;
        private readonly object _sessionSync = new object();
        private AIUsageEvent _currentSession;
        private string _currentSessionKey;
        private string _currentSessionInteractionKind;
        private int _pendingPromptCount;
        private int _pendingKeyCount;
        private string _pendingPromptProcessName;
        private DateTime _pendingPromptAt;

        public event EventHandler<AIUsageEvent> UsageRecorded;
        public event EventHandler<string> StatusChanged;

        public TrackerCoordinator(AppSettings settings, ForegroundContextService foreground, PythonBridgeService python, SurfaceClassifier classifier, AIQualificationService qualification, StorageService storage)
        {
            _settings = settings;
            _foreground = foreground;
            _python = python;
            _classifier = classifier;
            _qualification = qualification;
            _storage = storage;
            _python.ElementCaptured += async (s, data) => await ProcessCaptureAsync(data);
            _python.PromptSubmitted += async (s, data) => await ProcessPromptSubmittedAsync(data);
            _python.KeyCounted += async (s, data) => await ProcessKeyCountedAsync(data);
            _python.StatusChanged += (s, status) =>
            {
                var changed = StatusChanged;
                if (changed != null) changed(this, status);
            };
        }

        public async Task StartAsync()
        {
            await _python.StartAsync();
            if (_settings.Mode == TrackingMode.FocusEvent)
            {
                Automation.AddAutomationFocusChangedEventHandler(OnAutomationFocusChanged);
                _focusHandlerRegistered = true;
                await RequestCaptureFromForegroundAsync("focus_changed");
            }
            else
            {
                _timer = new Timer(async _ => await RequestCaptureFromForegroundAsync("interval_poll"), null, 1000, Math.Max(2, _settings.IntervalSeconds) * 1000);
            }
            _foregroundMonitorTimer = new Timer(async _ => await MonitorForegroundAsync(), null, 1000, 1000);
            var changed = StatusChanged;
            if (changed != null) changed(this, "Tracking");
        }

        public async Task StopAsync()
        {
            if (_timer != null) _timer.Dispose();
            if (_foregroundMonitorTimer != null) _foregroundMonitorTimer.Dispose();
            if (_focusHandlerRegistered)
            {
                Automation.RemoveAutomationFocusChangedEventHandler(OnAutomationFocusChanged);
                _focusHandlerRegistered = false;
            }
            await CloseCurrentSessionAsync(DateTime.UtcNow);
            await _python.StopAsync();
        }

        private async Task MonitorForegroundAsync()
        {
            if (Interlocked.Exchange(ref _foregroundMonitorInProgress, 1) == 1) return;
            try
            {
                var context = _foreground.Capture();
                if (!string.IsNullOrWhiteSpace(context.Error))
                {
                    await CloseCurrentSessionAsync(DateTime.UtcNow);
                    return;
                }

                var shouldInspect = _classifier.ShouldInspectForeground(context);
                if (!shouldInspect)
                {
                    await CloseCurrentSessionAsync(DateTime.UtcNow);
                    return;
                }

                var shouldRequestCapture = false;
                var processChanged = false;
                var contextChanged = false;
                lock (_sessionSync)
                {
                    processChanged = _currentSession != null &&
                                     !string.Equals(_currentSession.ProcessName, context.ProcessName, StringComparison.OrdinalIgnoreCase);
                    contextChanged = _currentSession != null &&
                                     !processChanged &&
                                     ForegroundContextChanged(_currentSession, context);
                    shouldRequestCapture = _currentSession == null || processChanged || contextChanged;
                }

                if (shouldRequestCapture)
                {
                    if (processChanged)
                    {
                        await CloseCurrentSessionAsync(DateTime.UtcNow);
                    }
                    await RequestCaptureFromForegroundAsync("foreground_monitor");
                }
            }
            finally
            {
                Interlocked.Exchange(ref _foregroundMonitorInProgress, 0);
            }
        }

        private void OnAutomationFocusChanged(object sender, AutomationFocusChangedEventArgs e)
        {
            Task.Run(async () => await RequestCaptureFromForegroundAsync("focus_changed"));
        }

        private async Task RequestCaptureFromForegroundAsync(string eventType)
        {
            if (Interlocked.Exchange(ref _captureInProgress, 1) == 1) return;
            try
            {
                var context = _foreground.Capture();
                if (!string.IsNullOrWhiteSpace(context.Error))
                {
                    Log.Information("WPF prefilter skipped: error={Error}", context.Error);
                    await CloseCurrentSessionAsync(DateTime.UtcNow);
                    return;
                }

                Log.Information("WPF prefilter: process={Process} title={Title} url={Url}",
                    context.ProcessName,
                    Truncate(context.WindowTitle, 120),
                    context.Url);

                if (!_classifier.ShouldInspectForeground(context))
                {
                    Log.Information("WPF prefilter skipped: no_configured_match process={Process} title={Title} url={Url}",
                        context.ProcessName,
                        Truncate(context.WindowTitle, 120),
                        context.Url);
                    await CloseCurrentSessionAsync(DateTime.UtcNow);
                    return;
                }

                await _python.SendCommandAsync(new
                {
                    command = "capture_focused_element",
                    event_type = eventType,
                    process_name = context.ProcessName,
                    window_title = context.WindowTitle,
                    url = context.Url
                });
            }
            finally
            {
                Interlocked.Exchange(ref _captureInProgress, 0);
            }
        }

        private async Task ProcessCaptureAsync(FocusedElementData data)
        {
            if (!string.IsNullOrWhiteSpace(data.Error))
            {
                Log.Information("Capture skipped: python_error={Error}", data.Error);
                await CloseCurrentSessionAsync(DateTime.UtcNow);
                return;
            }

            Log.Information("Capture raw: mode={EventType} process={Process} title={Title} element={Element} control={ControlType} automationId={AutomationId} url={Url}",
                data.EventType,
                data.ProcessName,
                Truncate(data.WindowTitle, 120),
                Truncate(data.ElementName, 120),
                data.ControlType,
                data.AutomationId,
                data.Url);

            var classification = _classifier.Classify(data);
            if (classification == null)
            {
                Log.Information("Capture skipped: no_classification process={Process} title={Title} element={Element} url={Url}",
                    data.ProcessName,
                    Truncate(data.WindowTitle, 120),
                    Truncate(data.ElementName, 120),
                    data.Url);
                await CloseCurrentSessionAsync(DateTime.UtcNow);
                await RecordUnqualifiedAsync(data, null, "No classification", null);
                return;
            }

            if (!SurfaceEnabled(classification.Surface))
            {
                Log.Information("Capture skipped: surface_disabled surface={Surface} tool={Tool}", classification.Surface, classification.AIToolName);
                await CloseCurrentSessionAsync(DateTime.UtcNow);
                return;
            }

            var duplicate = IsDuplicate(data);
            if (duplicate)
            {
                Log.Information("Capture duplicate extending session: process={Process} element={Element} automationId={AutomationId}",
                    data.ProcessName,
                    Truncate(data.ElementName, 120),
                    data.AutomationId);
            }

            var q = _qualification.Qualify(data, classification);
            if (!q.IsAI)
            {
                Log.Information("Capture skipped: low_score surface={Surface} tool={Tool} score={Score} reason={Reason}",
                    classification.Surface,
                    classification.AIToolName,
                    q.Score,
                    q.Reason);
                await CloseCurrentSessionAsync(DateTime.UtcNow);
                await RecordUnqualifiedAsync(data, classification, "Low qualification score", q);
                return;
            }

            var interactionKind = DetermineInteractionKind(data, classification);
            var ev = await UpsertQualifiedSessionAsync(data, classification, q, interactionKind);
            Log.Information("Capture stored: id={Id} surface={Surface} tool={Tool} interaction={InteractionKind} durationSeconds={DurationSeconds} score={Score} rule={Rule}",
                ev.Id,
                ev.Surface,
                ev.AIToolName,
                ev.InteractionKind,
                ev.DurationSeconds,
                ev.QualificationScore,
                ev.MatchedRule);
            var recorded = UsageRecorded;
            if (recorded != null) recorded(this, ev);
        }

        private async Task<AIUsageEvent> UpsertQualifiedSessionAsync(FocusedElementData data, ClassificationResult classification, QualificationResult qualification, string interactionKind)
        {
            var now = DateTime.UtcNow;
            var sessionKey = BuildSessionKey(data, classification);
            AIUsageEvent previousSession = null;
            AIUsageEvent sessionToInsert = null;
            AIUsageEvent sessionToUpdate = null;

            lock (_sessionSync)
            {
                if (_currentSession != null && !string.Equals(_currentSessionKey, sessionKey, StringComparison.OrdinalIgnoreCase))
                {
                    ExtendSessionLocked(_currentSession, now, _currentSessionInteractionKind);
                    previousSession = _currentSession;
                    _currentSession = null;
                    _currentSessionKey = null;
                    _currentSessionInteractionKind = null;
                }

                if (_currentSession == null)
                {
                    _currentSession = CreateSession(data, classification, qualification, interactionKind, now, _settings.Mode == TrackingMode.FocusEvent ? "FocusEvent" : "Interval");
                    _currentSessionKey = sessionKey;
                    _currentSessionInteractionKind = interactionKind;
                    ApplyPendingPromptsLocked(_currentSession, now);
                    sessionToInsert = _currentSession;
                }
                else
                {
                    ExtendSessionLocked(_currentSession, now, _currentSessionInteractionKind);
                    UpdateSessionDetailsLocked(_currentSession, data, classification, qualification, interactionKind);
                    _currentSessionInteractionKind = interactionKind;
                    ApplyPendingPromptsLocked(_currentSession, now);
                    sessionToUpdate = _currentSession;
                }
            }

            if (previousSession != null) await _storage.UpdateEventAsync(previousSession);
            if (sessionToInsert != null) await _storage.InsertEventAsync(sessionToInsert);
            if (sessionToUpdate != null) await _storage.UpdateEventAsync(sessionToUpdate);
            return sessionToInsert ?? sessionToUpdate;
        }

        private async Task ProcessPromptSubmittedAsync(PromptSubmissionData data)
        {
            AIUsageEvent sessionToUpdate = null;
            var requestCapture = false;
            lock (_sessionSync)
            {
                if (_currentSession == null)
                {
                    QueuePendingPromptLocked(data);
                    requestCapture = true;
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(data.ProcessName) &&
                        !string.Equals(_currentSession.ProcessName, data.ProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        QueuePendingPromptLocked(data);
                        requestCapture = true;
                    }
                    else
                    {
                        ExtendSessionLocked(_currentSession, DateTime.UtcNow, _currentSessionInteractionKind);
                        _currentSession.PromptCount++;
                        _currentSession.KeyCount += Math.Max(0, data.KeyCount);
                        if (!string.IsNullOrWhiteSpace(data.ElementName)) _currentSession.ElementName = data.ElementName;
                        if (!string.IsNullOrWhiteSpace(data.ControlType)) _currentSession.ControlType = data.ControlType;
                        if (!string.IsNullOrWhiteSpace(data.AutomationId)) _currentSession.AutomationId = data.AutomationId;
                        sessionToUpdate = _currentSession;
                    }
                }
            }

            if (requestCapture)
            {
                await RequestCaptureFromForegroundAsync("prompt_submitted");
                return;
            }

            if (sessionToUpdate != null)
            {
                await _storage.UpdateEventAsync(sessionToUpdate);
                var recorded = UsageRecorded;
                if (recorded != null) recorded(this, sessionToUpdate);
            }
        }

        private async Task ProcessKeyCountedAsync(PromptSubmissionData data)
        {
            if (data.KeyCount <= 0) return;

            AIUsageEvent sessionToUpdate = null;
            var requestCapture = false;
            lock (_sessionSync)
            {
                if (_currentSession == null)
                {
                    QueuePendingKeyCountLocked(data);
                    requestCapture = true;
                }
                else if (!string.IsNullOrWhiteSpace(data.ProcessName) &&
                         !string.Equals(_currentSession.ProcessName, data.ProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    QueuePendingKeyCountLocked(data);
                    requestCapture = true;
                }
                else
                {
                    ExtendSessionLocked(_currentSession, DateTime.UtcNow, _currentSessionInteractionKind);
                    _currentSession.KeyCount += Math.Max(0, data.KeyCount);
                    sessionToUpdate = _currentSession;
                }
            }

            if (requestCapture)
            {
                await RequestCaptureFromForegroundAsync("key_counted");
                return;
            }

            if (sessionToUpdate != null)
            {
                await _storage.UpdateEventAsync(sessionToUpdate);
                var recorded = UsageRecorded;
                if (recorded != null) recorded(this, sessionToUpdate);
            }
        }

        private void QueuePendingKeyCountLocked(PromptSubmissionData data)
        {
            _pendingKeyCount += Math.Max(0, data.KeyCount);
            _pendingPromptProcessName = data.ProcessName ?? "";
            _pendingPromptAt = DateTime.UtcNow;
        }

        private void QueuePendingPromptLocked(PromptSubmissionData data)
        {
            _pendingPromptCount++;
            _pendingKeyCount += Math.Max(0, data.KeyCount);
            _pendingPromptProcessName = data.ProcessName ?? "";
            _pendingPromptAt = DateTime.UtcNow;
        }

        private void ApplyPendingPromptsLocked(AIUsageEvent session, DateTime now)
        {
            if (_pendingPromptCount <= 0 && _pendingKeyCount <= 0) return;
            if ((now - _pendingPromptAt).TotalSeconds > 10)
            {
                _pendingPromptCount = 0;
                _pendingKeyCount = 0;
                _pendingPromptProcessName = "";
                return;
            }
            if (!string.IsNullOrWhiteSpace(_pendingPromptProcessName) &&
                !string.Equals(session.ProcessName, _pendingPromptProcessName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            session.PromptCount += _pendingPromptCount;
            session.KeyCount += _pendingKeyCount;
            _pendingPromptCount = 0;
            _pendingKeyCount = 0;
            _pendingPromptProcessName = "";
        }

        public double GetCurrentActiveSeconds()
        {
            lock (_sessionSync)
            {
                if (_currentSession == null) return 0;
                if (!string.Equals(_currentSession.InteractionKind, "Active", StringComparison.OrdinalIgnoreCase)) return 0;
                return Math.Max(0, (DateTime.UtcNow - _currentSession.EventStartTimestamp).TotalSeconds);
            }
        }

        private static AIUsageEvent CreateSession(FocusedElementData data, ClassificationResult classification, QualificationResult qualification, string interactionKind, DateTime startTimestamp, string triggerMode)
        {
            return new AIUsageEvent
            {
                Timestamp = startTimestamp,
                StartTimestamp = startTimestamp,
                EndTimestamp = startTimestamp,
                ProcessName = data.ProcessName,
                WindowTitle = data.WindowTitle,
                ElementName = data.ElementName,
                ElementValue = Truncate(data.ElementValue, 1000),
                ElementDetails = Truncate(data.ElementDetails, 2000),
                ControlType = data.ControlType,
                AutomationId = data.AutomationId,
                Url = data.Url,
                Surface = classification.Surface,
                SurfaceLabel = classification.SurfaceLabel,
                AIToolName = classification.AIToolName,
                TriggerMode = triggerMode,
                InteractionKind = interactionKind,
                MatchedRule = qualification.MatchedRule,
                QualificationScore = qualification.Score,
                QualificationReason = qualification.Reason,
                DurationSeconds = 0,
                ActiveDurationSeconds = 0,
                PassiveDurationSeconds = 0
            };
        }

        private void UpdateSessionDetailsLocked(AIUsageEvent session, FocusedElementData data, ClassificationResult classification, QualificationResult qualification, string interactionKind)
        {
            session.Timestamp = DateTime.UtcNow;
            session.ProcessName = data.ProcessName;
            session.WindowTitle = data.WindowTitle;
            session.ElementName = data.ElementName;
            session.ElementValue = Truncate(data.ElementValue, 1000);
            session.ElementDetails = Truncate(data.ElementDetails, 2000);
            session.ControlType = data.ControlType;
            session.AutomationId = data.AutomationId;
            session.Url = data.Url;
            session.Surface = classification.Surface;
            session.SurfaceLabel = classification.SurfaceLabel;
            session.AIToolName = classification.AIToolName;
            session.TriggerMode = _settings.Mode == TrackingMode.FocusEvent ? "FocusEvent" : "Interval";
            session.MatchedRule = qualification.MatchedRule;
            session.QualificationScore = Math.Max(session.QualificationScore, qualification.Score);
            session.QualificationReason = qualification.Reason;
            if (string.Equals(interactionKind, "Active", StringComparison.OrdinalIgnoreCase))
            {
                session.InteractionKind = "Active";
            }
        }

        private static void ExtendSessionLocked(AIUsageEvent session, DateTime endTimestamp, string interactionKind)
        {
            if (endTimestamp < session.EventEndTimestamp) return;
            var segmentSeconds = Math.Max(0, (endTimestamp - session.EventEndTimestamp).TotalSeconds);
            session.EndTimestamp = endTimestamp;
            session.Timestamp = endTimestamp;
            session.DurationSeconds = Math.Max(0, (session.EventEndTimestamp - session.EventStartTimestamp).TotalSeconds);

            if (!string.IsNullOrWhiteSpace(interactionKind))
            {
                if (string.Equals(interactionKind, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    session.ActiveDurationSeconds += segmentSeconds;
                    session.InteractionKind = "Active";
                }
                else
                {
                    session.PassiveDurationSeconds += segmentSeconds;
                    if (session.ActiveDurationSeconds <= 0)
                    {
                        session.InteractionKind = "Passive";
                    }
                }
            }
        }

        private async Task CloseCurrentSessionAsync(DateTime endTimestamp)
        {
            AIUsageEvent sessionToUpdate = null;
            lock (_sessionSync)
            {
                if (_currentSession == null) return;
                ExtendSessionLocked(_currentSession, endTimestamp, _currentSessionInteractionKind);
                sessionToUpdate = _currentSession;
                _currentSession = null;
                _currentSessionKey = null;
                _currentSessionInteractionKind = null;
            }

            await _storage.UpdateEventAsync(sessionToUpdate);
            var recorded = UsageRecorded;
            if (recorded != null) recorded(this, sessionToUpdate);
        }

        private static bool ForegroundContextChanged(AIUsageEvent session, FocusedElementData context)
        {
            if (session == null || context == null) return false;
            return !string.Equals(session.WindowTitle ?? "", context.WindowTitle ?? "", StringComparison.OrdinalIgnoreCase) ||
                   !string.Equals(session.Url ?? "", context.Url ?? "", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildSessionKey(FocusedElementData data, ClassificationResult classification)
        {
            return (data.ProcessName ?? "") + "|" +
                   classification.Surface + "|" +
                   (classification.AIToolName ?? "");
        }

        private async Task RecordUnqualifiedAsync(FocusedElementData data, ClassificationResult classification, string reason, QualificationResult qualification)
        {
            var capture = new UnqualifiedFocusedElement
            {
                Timestamp = DateTime.UtcNow,
                ProcessName = data.ProcessName,
                WindowTitle = data.WindowTitle,
                ElementName = data.ElementName,
                ElementValue = Truncate(data.ElementValue, 1000),
                ElementDetails = Truncate(data.ElementDetails, 2000),
                ControlType = data.ControlType,
                AutomationId = data.AutomationId,
                Url = data.Url,
                Surface = classification == null ? AIDetectionSurface.Custom : classification.Surface,
                SurfaceLabel = classification == null ? "Unclassified" : classification.SurfaceLabel,
                AIToolName = classification == null ? "" : classification.AIToolName,
                Reason = reason,
                QualificationScore = qualification == null ? 0 : qualification.Score,
                QualificationReason = qualification == null ? "" : qualification.Reason
            };
            await _storage.InsertUnqualifiedCaptureAsync(capture);
        }

        private static string DetermineInteractionKind(FocusedElementData data, ClassificationResult classification)
        {
            var control = (data.ControlType ?? "").ToLowerInvariant();
            var element = (data.ElementName ?? "").ToLowerInvariant();
            var automationId = (data.AutomationId ?? "").ToLowerInvariant();
            var value = (data.ElementValue ?? "").ToLowerInvariant();
            var details = (data.ElementDetails ?? "").ToLowerInvariant();
            var text = element + " " + automationId + " " + value + " " + details;

            var isTextInput =
                control.Contains("edit") ||
                control.Contains("document") ||
                control.Contains("text") ||
                automationId.Contains("editor") ||
                automationId.Contains("compose") ||
                automationId.Contains("chat") ||
                automationId.Contains("prompt") ||
                automationId.Contains("messageinput") ||
                details.Contains("promirror");

            var isPromptLike =
                text.Contains("chat input") ||
                text.Contains("prompt") ||
                text.Contains("ask") ||
                text.Contains("ask copilot") ||
                text.Contains("ask ai") ||
                text.Contains("ask cursor") ||
                text.Contains("describe what you'd like") ||
                text.Contains("message") ||
                text.Contains("compose") ||
                text.Contains("copilotchatinput") ||
                text.Contains("m365-chat") ||
                text.Contains("chat-editor") ||
                text.Contains("ql-editor") ||
                text.Contains("new-input-ui") ||
                text.Contains("promirror") ||
                text.Contains("write your prompt") ||
                text.Contains("@workspace");

            if (isTextInput && isPromptLike)
            {
                return "Active";
            }

            if (classification.Surface == AIDetectionSurface.BrowserAI &&
                isTextInput &&
                (text.Contains("chat") || text.Contains("message") || text.Contains("ask")))
            {
                return "Active";
            }

            return "Passive";
        }

        private bool SurfaceEnabled(AIDetectionSurface surface)
        {
            if (surface == AIDetectionSurface.BrowserAI) return _settings.EnableBrowserTracking;
            if (surface == AIDetectionSurface.Office365Copilot) return _settings.EnableOfficeTracking;
            if (surface == AIDetectionSurface.TeamsCopilot) return _settings.EnableTeamsTracking;
            if (surface == AIDetectionSurface.IdeAI) return _settings.EnableIDETracking;
            if (surface == AIDetectionSurface.DesktopAI) return _settings.EnableDesktopAITracking;
            return true;
        }

        private bool IsDuplicate(FocusedElementData data)
        {
            var key = (data.ProcessName ?? "") + "|" + (data.ElementName ?? "") + "|" + (data.AutomationId ?? "");
            var now = DateTime.UtcNow;
            if (key == _lastKey && (now - _lastSeen).TotalSeconds < Math.Max(1, _settings.DeduplicationSeconds)) return true;
            _lastKey = key;
            _lastSeen = now;
            return false;
        }

        private static string Truncate(string value, int length)
        {
            return value != null && value.Length > length ? value.Substring(0, length) : (value ?? "");
        }
    }
}
