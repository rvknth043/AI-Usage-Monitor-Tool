using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace AIUsageTracker
{
    public class AIUsageEvent
    {
        public long Id { get; set; }
        public DateTime Timestamp { get; set; }
        public DateTime StartTimestamp { get; set; }
        public DateTime EndTimestamp { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ElementName { get; set; }
        public string ElementValue { get; set; }
        public string ElementDetails { get; set; }
        public string ControlType { get; set; }
        public string AutomationId { get; set; }
        public string Url { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public string SurfaceLabel { get; set; }
        public string AIToolName { get; set; }
        public string TriggerMode { get; set; }
        public string InteractionKind { get; set; }
        public string MatchedRule { get; set; }
        public int QualificationScore { get; set; }
        public string QualificationReason { get; set; }
        public double DurationSeconds { get; set; }
        public double ActiveDurationSeconds { get; set; }
        public double PassiveDurationSeconds { get; set; }
        public int PromptCount { get; set; }
        public int KeyCount { get; set; }
        public bool IsConfirmedAI { get; set; }
        public string UserNote { get; set; }

        [JsonIgnore]
        public DateTime LocalTimestamp { get { return Timestamp.ToLocalTime(); } }

        [JsonIgnore]
        public DateTime LocalStartTimestamp { get { return EventStartTimestamp.ToLocalTime(); } }

        [JsonIgnore]
        public DateTime LocalEndTimestamp { get { return EventEndTimestamp.ToLocalTime(); } }

        [JsonIgnore]
        public DateTime EventStartTimestamp
        {
            get
            {
                if (StartTimestamp != DateTime.MinValue) return StartTimestamp;
                return Timestamp.AddSeconds(-Math.Max(0, DurationSeconds));
            }
        }

        [JsonIgnore]
        public DateTime EventEndTimestamp
        {
            get
            {
                if (EndTimestamp != DateTime.MinValue) return EndTimestamp;
                return Timestamp;
            }
        }

        [JsonIgnore]
        public string DurationText { get { return FormatDuration(DurationSeconds); } }

        [JsonIgnore]
        public string ActiveDurationText { get { return FormatDuration(ActiveDurationSeconds); } }

        [JsonIgnore]
        public string PassiveDurationText { get { return FormatDuration(PassiveDurationSeconds); } }

        public AIUsageEvent()
        {
            Timestamp = DateTime.UtcNow;
            StartTimestamp = DateTime.MinValue;
            EndTimestamp = DateTime.MinValue;
            ProcessName = "";
            WindowTitle = "";
            ElementName = "";
            ElementValue = "";
            ElementDetails = "";
            ControlType = "";
            AutomationId = "";
            Url = "";
            SurfaceLabel = "";
            AIToolName = "";
            TriggerMode = "";
            InteractionKind = "Passive";
            MatchedRule = "";
            QualificationReason = "";
            DurationSeconds = 0;
            ActiveDurationSeconds = 0;
            PassiveDurationSeconds = 0;
            PromptCount = 0;
            KeyCount = 0;
            IsConfirmedAI = true;
            UserNote = "";
        }

        public static string FormatDuration(double seconds)
        {
            if (seconds <= 0) return "0s";
            var value = TimeSpan.FromSeconds(seconds);
            if (value.TotalHours >= 1) return string.Format("{0:0}h {1:00}m", Math.Floor(value.TotalHours), value.Minutes);
            if (value.TotalMinutes >= 1) return string.Format("{0:0}m {1:00}s", Math.Floor(value.TotalMinutes), value.Seconds);
            return string.Format("{0:0}s", Math.Round(value.TotalSeconds));
        }
    }

    public class FocusedElementData
    {
        public string EventType { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ElementName { get; set; }
        public string ElementValue { get; set; }
        public string ElementDetails { get; set; }
        public string ControlType { get; set; }
        public string AutomationId { get; set; }
        public string Url { get; set; }
        public string Error { get; set; }

        public FocusedElementData()
        {
            EventType = "";
            ProcessName = "";
            WindowTitle = "";
            ElementName = "";
            ElementValue = "";
            ElementDetails = "";
            ControlType = "";
            AutomationId = "";
            Url = "";
            Error = "";
        }
    }

    public class PromptSubmissionData
    {
        public string Reason { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ElementName { get; set; }
        public string ControlType { get; set; }
        public string AutomationId { get; set; }
        public int KeyCount { get; set; }

        public PromptSubmissionData()
        {
            Reason = "";
            ProcessName = "";
            WindowTitle = "";
            ElementName = "";
            ControlType = "";
            AutomationId = "";
            KeyCount = 0;
        }
    }

    public class UnqualifiedFocusedElement
    {
        public long Id { get; set; }
        public DateTime Timestamp { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public string ElementName { get; set; }
        public string ElementValue { get; set; }
        public string ElementDetails { get; set; }
        public string ControlType { get; set; }
        public string AutomationId { get; set; }
        public string Url { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public string SurfaceLabel { get; set; }
        public string AIToolName { get; set; }
        public string Reason { get; set; }
        public int QualificationScore { get; set; }
        public string QualificationReason { get; set; }

        [JsonIgnore]
        public DateTime LocalTimestamp { get { return Timestamp.ToLocalTime(); } }

        public UnqualifiedFocusedElement()
        {
            Timestamp = DateTime.UtcNow;
            ProcessName = "";
            WindowTitle = "";
            ElementName = "";
            ElementValue = "";
            ElementDetails = "";
            ControlType = "";
            AutomationId = "";
            Url = "";
            Surface = AIDetectionSurface.Custom;
            SurfaceLabel = "";
            AIToolName = "";
            Reason = "";
            QualificationReason = "";
        }
    }

    public class ClassificationResult
    {
        public AIDetectionSurface Surface { get; private set; }
        public string SurfaceLabel { get; private set; }
        public string AIToolName { get; private set; }

        public ClassificationResult(AIDetectionSurface surface, string surfaceLabel, string aiToolName)
        {
            Surface = surface;
            SurfaceLabel = surfaceLabel;
            AIToolName = aiToolName;
        }
    }

    public class QualificationResult
    {
        public bool IsAI { get; private set; }
        public int Score { get; private set; }
        public string Reason { get; private set; }
        public string MatchedRule { get; private set; }

        public QualificationResult(bool isAI, int score, string reason, string matchedRule)
        {
            IsAI = isAI;
            Score = score;
            Reason = reason;
            MatchedRule = matchedRule;
        }
    }

    public class DashboardStats
    {
        public Dictionary<AIDetectionSurface, int> TodayBySurface { get; private set; }
        public int EventsToday { get; private set; }
        public int ActiveEventsToday { get; private set; }
        public int PassiveEventsToday { get; private set; }
        public double ActiveSecondsToday { get; private set; }
        public double PassiveSecondsToday { get; private set; }
        public double CurrentActiveSeconds { get; private set; }
        public int PromptCountToday { get; private set; }
        public DateTime? LastEvent { get; private set; }

        public DashboardStats(Dictionary<AIDetectionSurface, int> todayBySurface, int eventsToday, DateTime? lastEvent)
            : this(todayBySurface, eventsToday, 0, 0, 0, 0, 0, 0, lastEvent)
        {
        }

        public DashboardStats(Dictionary<AIDetectionSurface, int> todayBySurface, int eventsToday, int activeEventsToday, int passiveEventsToday, DateTime? lastEvent)
            : this(todayBySurface, eventsToday, activeEventsToday, passiveEventsToday, 0, 0, 0, 0, lastEvent)
        {
        }

        public DashboardStats(Dictionary<AIDetectionSurface, int> todayBySurface, int eventsToday, int activeEventsToday, int passiveEventsToday, double activeSecondsToday, double passiveSecondsToday, DateTime? lastEvent)
            : this(todayBySurface, eventsToday, activeEventsToday, passiveEventsToday, activeSecondsToday, passiveSecondsToday, 0, 0, lastEvent)
        {
        }

        public DashboardStats(Dictionary<AIDetectionSurface, int> todayBySurface, int eventsToday, int activeEventsToday, int passiveEventsToday, double activeSecondsToday, double passiveSecondsToday, double currentActiveSeconds, int promptCountToday, DateTime? lastEvent)
        {
            TodayBySurface = todayBySurface;
            EventsToday = eventsToday;
            ActiveEventsToday = activeEventsToday;
            PassiveEventsToday = passiveEventsToday;
            ActiveSecondsToday = activeSecondsToday;
            PassiveSecondsToday = passiveSecondsToday;
            CurrentActiveSeconds = currentActiveSeconds;
            PromptCountToday = promptCountToday;
            LastEvent = lastEvent;
        }
    }

    public class HourlyStat
    {
        public DateTime Hour { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public int Count { get; set; }
    }

    public class ToolStat
    {
        public string ToolName { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public int Count { get; set; }
        public double ActiveSeconds { get; set; }
        public double PassiveSeconds { get; set; }

        [JsonIgnore]
        public double TotalSeconds { get { return ActiveSeconds + PassiveSeconds; } }

        [JsonIgnore]
        public string ActiveTimeText { get { return AIUsageEvent.FormatDuration(ActiveSeconds); } }

        [JsonIgnore]
        public string PassiveTimeText { get { return AIUsageEvent.FormatDuration(PassiveSeconds); } }

        [JsonIgnore]
        public string TotalTimeText { get { return AIUsageEvent.FormatDuration(TotalSeconds); } }
    }

    public class LogFilter
    {
        public string SearchText { get; set; }
        public AIDetectionSurface? Surface { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string ProcessName { get; set; }
        public int Limit { get; set; }

        public LogFilter()
        {
            Limit = 1000;
        }
    }
}
