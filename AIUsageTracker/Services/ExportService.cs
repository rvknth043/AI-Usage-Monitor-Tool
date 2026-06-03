using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AIUsageTracker.Services
{
    public class ExportService
    {
        private readonly StorageService _storage;

        public ExportService(StorageService storage)
        {
            _storage = storage;
        }

        public async Task ExportCsvAsync(string path, LogFilter filter)
        {
            var rows = await _storage.QueryAsync(filter);
            var sb = new StringBuilder();
            sb.AppendLine("LocalStartTimestamp,LocalEndTimestamp,Surface,AITool,Interaction,DurationSeconds,ActiveSeconds,PassiveSeconds,PromptCount,KeyCount,Process,WindowTitle,ElementName,ElementDetails,Value,ControlType,AutomationId,Url,Score,Rule,Note");
            foreach (var e in rows)
            {
                sb.AppendLine(string.Join(",", Q(e.LocalStartTimestamp.ToString("s")), Q(e.LocalEndTimestamp.ToString("s")), Q(e.SurfaceLabel), Q(e.AIToolName), Q(e.InteractionKind), e.DurationSeconds.ToString("0.0", CultureInfo.InvariantCulture), e.ActiveDurationSeconds.ToString("0.0", CultureInfo.InvariantCulture), e.PassiveDurationSeconds.ToString("0.0", CultureInfo.InvariantCulture), e.PromptCount.ToString(CultureInfo.InvariantCulture), e.KeyCount.ToString(CultureInfo.InvariantCulture), Q(e.ProcessName), Q(e.WindowTitle), Q(e.ElementName), Q(e.ElementDetails), Q(e.ElementValue), Q(e.ControlType), Q(e.AutomationId), Q(e.Url), e.QualificationScore.ToString(), Q(e.MatchedRule), Q(e.UserNote)));
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        public async Task ExportJsonAsync(string path, LogFilter filter)
        {
            var rows = await _storage.QueryAsync(filter);
            File.WriteAllText(path, JsonConvert.SerializeObject(rows, Formatting.Indented), Encoding.UTF8);
        }

        private static string Q(string value)
        {
            value = value ?? "";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
