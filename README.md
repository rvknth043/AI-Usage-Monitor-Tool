# AI Usage Tracker

AI Usage Tracker is a WPF desktop monitor for Windows that records interactions with AI tools across browser apps, Microsoft 365 Copilot, Teams Copilot, IDE assistants, and native AI desktop apps.

## Detected Surfaces

| Surface | Apps | Detection method |
|---|---|---|
| Browser AI | ChatGPT, Claude, Gemini, Perplexity, Copilot Web, Poe, You.com, HuggingChat | Browser process plus address bar URL |
| Microsoft 365 Copilot | Word, Excel, PowerPoint, Outlook, OneNote | Office process plus Copilot task pane UI Automation signals |
| Teams Copilot | Teams chat, meetings, channels, recap | Teams process plus Copilot and recap element signals |
| IDE AI | VS Code, Visual Studio, Cursor, Windsurf, JetBrains, Eclipse, terminals | IDE process plus chat, Copilot, AI Assistant, Tabnine, Amazon Q signals |
| Desktop AI | Windows Copilot, Ollama, LM Studio, Jan, GPT4All | Known process name or AI-branded window title |

## Prerequisites

- Windows 10 22H2 or newer
- .NET Framework 4.6 Desktop Runtime
- Visual Studio with .NET Framework 4.6 targeting pack to build
- Python 3.10+

## First Run

1. Run `SetupPython.bat`.
2. Build and launch `AIUsageTracker.sln`.
3. The app creates `%AppData%\AIUsageTracker\usage-events.json` and `%AppData%\AIUsageTracker\settings.json`.
4. Built-in tracking rules are loaded from code and custom rules are merged from settings.

## Tracking Modes

Interval mode sends a poll command every few seconds. It is steadier and usually lower risk with Teams and Office.

Focus Event mode subscribes to UI Automation focus events. It has lower latency but can produce more UIA traffic and may miss events in apps that block focus notifications.

## Rules and Scoring

Events are first classified into a surface. Qualified AI usage is then scored. Known AI URLs and known AI panes are strong signals; custom rules and extra keywords add additional evidence. A score of 2 or higher is stored as AI usage.

## Data and Export

Data is stored locally as JSON at `%AppData%\AIUsageTracker\usage-events.json`. CSV and JSON export helpers are available through `ExportService`.

## Troubleshooting

- Python not found: install Python 3.10+ and run `SetupPython.bat`.
- Office Copilot not detected: ensure Office UI Automation/accessibility is available and try Interval mode.
- Teams events missing: Teams can block focus events; switch to Interval mode.
- IDE not detected: check the process name in Task Manager and add a custom process/rule.
- High CPU in Focus Event mode: switch back to Interval mode or increase the interval.
