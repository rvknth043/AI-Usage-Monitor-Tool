using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AIUsageTracker.Services
{
    public class StorageService
    {
        private readonly object _syncRoot = new object();
        private readonly List<AIUsageEvent> _events = new List<AIUsageEvent>();
        private readonly List<UnqualifiedFocusedElement> _unqualified = new List<UnqualifiedFocusedElement>();
        private long _nextId = 1;
        private long _nextUnqualifiedId = 1;

        private string StorePath
        {
            get { return Path.Combine(AppPaths.DataFolder, "usage-events.json"); }
        }

        private string UnqualifiedStorePath
        {
            get { return Path.Combine(AppPaths.DataFolder, "unqualified-focused-elements.json"); }
        }

        public Task InitializeAsync()
        {
            return Task.Run(() =>
            {
                Directory.CreateDirectory(AppPaths.DataFolder);
                lock (_syncRoot)
                {
                    if (File.Exists(StorePath))
                    {
                        var json = File.ReadAllText(StorePath);
                        var loaded = JsonConvert.DeserializeObject<List<AIUsageEvent>>(json) ?? new List<AIUsageEvent>();
                        _events.Clear();
                        _events.AddRange(loaded);
                        _nextId = _events.Count == 0 ? 1 : _events.Max(e => e.Id) + 1;
                    }

                    if (File.Exists(UnqualifiedStorePath))
                    {
                        var json = File.ReadAllText(UnqualifiedStorePath);
                        var loaded = JsonConvert.DeserializeObject<List<UnqualifiedFocusedElement>>(json) ?? new List<UnqualifiedFocusedElement>();
                        _unqualified.Clear();
                        _unqualified.AddRange(loaded);
                        _nextUnqualifiedId = _unqualified.Count == 0 ? 1 : _unqualified.Max(e => e.Id) + 1;
                    }
                }
            });
        }

        public Task InsertEventAsync(AIUsageEvent e)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    e.Id = _nextId++;
                    e.ElementValue = Truncate(e.ElementValue, 1000);
                    _events.Add(Clone(e));
                    SaveLocked();
                }
            });
        }

        public Task UpdateEventAsync(AIUsageEvent e)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var index = _events.FindIndex(item => item.Id == e.Id);
                    if (index < 0) return;
                    e.ElementValue = Truncate(e.ElementValue, 1000);
                    e.ElementDetails = Truncate(e.ElementDetails, 2000);
                    _events[index] = Clone(e);
                    SaveLocked();
                }
            });
        }

        public Task IncrementPromptCountAsync(long id)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var item = _events.FirstOrDefault(e => e.Id == id);
                    if (item == null) return;
                    item.PromptCount++;
                    SaveLocked();
                }
            });
        }

        public Task<List<AIUsageEvent>> QueryAsync(LogFilter filter)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    IEnumerable<AIUsageEvent> query = _events;
                    if (filter.From.HasValue) query = query.Where(e => e.Timestamp >= filter.From.Value);
                    if (filter.To.HasValue) query = query.Where(e => e.Timestamp <= filter.To.Value);
                    if (filter.Surface.HasValue) query = query.Where(e => e.Surface == filter.Surface.Value);
                    if (!string.IsNullOrWhiteSpace(filter.ProcessName)) query = query.Where(e => TextEquals(e.ProcessName, filter.ProcessName));
                    if (!string.IsNullOrWhiteSpace(filter.SearchText))
                    {
                        var search = filter.SearchText;
                        query = query.Where(e =>
                            Contains(e.ProcessName, search) ||
                            Contains(e.WindowTitle, search) ||
                            Contains(e.ElementName, search) ||
                            Contains(e.ElementValue, search) ||
                            Contains(e.AIToolName, search) ||
                            Contains(e.Url, search));
                    }

                    return query
                        .OrderByDescending(e => e.Timestamp)
                        .Take(filter.Limit <= 0 ? 1000 : filter.Limit)
                        .Select(Clone)
                        .ToList();
                }
            });
        }

        public Task InsertUnqualifiedCaptureAsync(UnqualifiedFocusedElement capture)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    if (IsDuplicateUnqualified(capture)) return;
                    capture.Id = _nextUnqualifiedId++;
                    capture.ElementValue = Truncate(capture.ElementValue, 1000);
                    _unqualified.Add(Clone(capture));
                    if (_unqualified.Count > 1000)
                    {
                        _unqualified.RemoveRange(0, _unqualified.Count - 1000);
                    }
                    SaveUnqualifiedLocked();
                }
            });
        }

        public Task<List<UnqualifiedFocusedElement>> QueryUnqualifiedCapturesAsync(int limit)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    return _unqualified
                        .OrderByDescending(e => e.Timestamp)
                        .Take(limit <= 0 ? 500 : limit)
                        .Select(Clone)
                        .ToList();
                }
            });
        }

        public Task DeleteUnqualifiedCaptureAsync(long id)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    _unqualified.RemoveAll(e => e.Id == id);
                    SaveUnqualifiedLocked();
                }
            });
        }

        public Task<DashboardStats> GetDashboardStatsAsync()
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var today = DateTime.Today;
                    var todayEvents = _events.Where(e => e.IsConfirmedAI && e.Timestamp.ToLocalTime() >= today).ToList();
                    var counts = todayEvents
                        .GroupBy(e => e.Surface)
                        .ToDictionary(g => g.Key, g => g.Count());
                    var active = todayEvents.Count(e => string.Equals(e.InteractionKind, "Active", StringComparison.OrdinalIgnoreCase));
                    var passive = todayEvents.Count - active;
                    var activeSeconds = todayEvents.Sum(e => e.ActiveDurationSeconds);
                    var passiveSeconds = todayEvents.Sum(e => e.PassiveDurationSeconds);
                    var promptCount = todayEvents.Sum(e => e.PromptCount);
                    var last = _events.Count == 0 ? (DateTime?)null : _events.Max(e => e.Timestamp).ToLocalTime();
                    return new DashboardStats(counts, todayEvents.Count, active, passive, activeSeconds, passiveSeconds, 0, promptCount, last);
                }
            });
        }

        public Task<List<HourlyStat>> GetHourlyStatsAsync(int hours)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var from = DateTime.UtcNow.AddHours(-hours);
                    return _events
                        .Where(e => e.Timestamp >= from)
                        .GroupBy(e => new { Hour = new DateTime(e.Timestamp.Year, e.Timestamp.Month, e.Timestamp.Day, e.Timestamp.Hour, 0, 0, DateTimeKind.Utc), e.Surface })
                        .Select(g => new HourlyStat { Hour = g.Key.Hour.ToLocalTime(), Surface = g.Key.Surface, Count = g.Count() })
                        .OrderBy(s => s.Hour)
                        .ToList();
                }
            });
        }

        public Task<List<ToolStat>> GetTopToolsAsync(int days)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var from = DateTime.UtcNow.AddDays(-days);
                    return _events
                        .Where(e => e.Timestamp >= from)
                        .GroupBy(e => new { e.AIToolName, e.Surface })
                        .OrderByDescending(g => g.Sum(e => e.ActiveDurationSeconds + e.PassiveDurationSeconds))
                        .Take(10)
                        .Select(g => new ToolStat
                        {
                            ToolName = g.Key.AIToolName,
                            Surface = g.Key.Surface,
                            Count = g.Count(),
                            ActiveSeconds = g.Sum(e => e.ActiveDurationSeconds),
                            PassiveSeconds = g.Sum(e => e.PassiveDurationSeconds)
                        })
                        .ToList();
                }
            });
        }

        public Task UpdateNoteAsync(long id, string note)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var item = _events.FirstOrDefault(e => e.Id == id);
                    if (item != null)
                    {
                        item.UserNote = note ?? "";
                        SaveLocked();
                    }
                }
            });
        }

        public Task MarkNotAIAsync(long id)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var item = _events.FirstOrDefault(e => e.Id == id);
                    if (item != null)
                    {
                        item.IsConfirmedAI = false;
                        SaveLocked();
                    }
                }
            });
        }

        public Task DeleteAsync(long id)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    _events.RemoveAll(e => e.Id == id);
                    SaveLocked();
                }
            });
        }

        public Task ClearEventsAsync()
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    _events.Clear();
                    _nextId = 1;
                    SaveLocked();
                }
            });
        }

        public Task<int> PurgeOlderThanAsync(DateTime cutoff)
        {
            return Task.Run(() =>
            {
                lock (_syncRoot)
                {
                    var removed = _events.RemoveAll(e => e.Timestamp < cutoff);
                    if (removed > 0) SaveLocked();
                    return removed;
                }
            });
        }

        private void SaveLocked()
        {
            var json = JsonConvert.SerializeObject(_events.OrderBy(e => e.Timestamp).ToList(), Formatting.Indented);
            File.WriteAllText(StorePath, json);
        }

        private void SaveUnqualifiedLocked()
        {
            var json = JsonConvert.SerializeObject(_unqualified.OrderBy(e => e.Timestamp).ToList(), Formatting.Indented);
            File.WriteAllText(UnqualifiedStorePath, json);
        }

        private bool IsDuplicateUnqualified(UnqualifiedFocusedElement capture)
        {
            var recentCutoff = DateTime.UtcNow.AddSeconds(-10);
            return _unqualified.Any(e =>
                e.Timestamp >= recentCutoff &&
                TextEquals(e.ProcessName, capture.ProcessName) &&
                TextEquals(e.WindowTitle, capture.WindowTitle) &&
                TextEquals(e.ElementName, capture.ElementName) &&
                TextEquals(e.AutomationId, capture.AutomationId) &&
                TextEquals(e.Url, capture.Url) &&
                TextEquals(e.Reason, capture.Reason));
        }

        private static AIUsageEvent Clone(AIUsageEvent e)
        {
            return new AIUsageEvent
            {
                Id = e.Id,
                Timestamp = e.Timestamp,
                StartTimestamp = e.EventStartTimestamp,
                EndTimestamp = e.EventEndTimestamp,
                ProcessName = e.ProcessName,
                WindowTitle = e.WindowTitle,
                ElementName = e.ElementName,
                ElementValue = e.ElementValue,
                ElementDetails = e.ElementDetails,
                ControlType = e.ControlType,
                AutomationId = e.AutomationId,
                Url = e.Url,
                Surface = e.Surface,
                SurfaceLabel = e.SurfaceLabel,
                AIToolName = e.AIToolName,
                TriggerMode = e.TriggerMode,
                InteractionKind = string.IsNullOrWhiteSpace(e.InteractionKind) ? "Passive" : e.InteractionKind,
                MatchedRule = e.MatchedRule,
                QualificationScore = e.QualificationScore,
                QualificationReason = e.QualificationReason,
                DurationSeconds = e.DurationSeconds,
                ActiveDurationSeconds = e.ActiveDurationSeconds,
                PassiveDurationSeconds = e.PassiveDurationSeconds,
                PromptCount = e.PromptCount,
                KeyCount = e.KeyCount,
                IsConfirmedAI = e.IsConfirmedAI,
                UserNote = e.UserNote
            };
        }

        private static UnqualifiedFocusedElement Clone(UnqualifiedFocusedElement e)
        {
            return new UnqualifiedFocusedElement
            {
                Id = e.Id,
                Timestamp = e.Timestamp,
                ProcessName = e.ProcessName,
                WindowTitle = e.WindowTitle,
                ElementName = e.ElementName,
                ElementValue = e.ElementValue,
                ElementDetails = e.ElementDetails,
                ControlType = e.ControlType,
                AutomationId = e.AutomationId,
                Url = e.Url,
                Surface = e.Surface,
                SurfaceLabel = e.SurfaceLabel,
                AIToolName = e.AIToolName,
                Reason = e.Reason,
                QualificationScore = e.QualificationScore,
                QualificationReason = e.QualificationReason
            };
        }

        private static bool Contains(string value, string search)
        {
            return (value ?? "").IndexOf(search ?? "", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TextEquals(string left, string right)
        {
            return string.Equals(left ?? "", right ?? "", StringComparison.OrdinalIgnoreCase);
        }

        private static string Truncate(string value, int length)
        {
            return value != null && value.Length > length ? value.Substring(0, length) : (value ?? "");
        }
    }
}
