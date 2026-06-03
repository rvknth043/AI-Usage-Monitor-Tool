using System.Collections.Generic;

namespace AIUsageTracker
{
    public class AISignalDefinition
    {
        public string Name { get; set; }
        public AIDetectionSurface Surface { get; set; }
        public List<string> Keywords { get; set; }
        public List<string> UrlPatterns { get; set; }
        public List<string> ProcessNames { get; set; }

        public AISignalDefinition()
        {
            Name = "";
            Keywords = new List<string>();
            UrlPatterns = new List<string>();
            ProcessNames = new List<string>();
        }
    }
}
