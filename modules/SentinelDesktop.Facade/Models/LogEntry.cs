using System;
using SentinelDesktop.Facade;

namespace SentinelDesktop.Models;

public class LogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Source { get; set; } = "APP"; // APP, CORE, FFI, NETWORK
    public string Level { get; set; } = "INFO"; // INFO, WARN, ERROR, DEBUG
    public string Message { get; set; } = string.Empty;

    public string TimeFormatted => Timestamp.ToString("HH:mm:ss.fff");

    public UiTone SourceTone => Source switch
    {
        "CORE" => UiTone.Info,
        "FFI" => UiTone.Accent,
        "NETWORK" => UiTone.Success,
        _ => UiTone.Neutral
    };

    public UiTone LevelTone => Level switch
    {
        "ERROR" or "FATAL" => UiTone.Danger,
        "WARN" => UiTone.Warning,
        "DEBUG" => UiTone.Subtle,
        _ => UiTone.Default
    };

    public string FormattedLine => $"[{TimeFormatted}] [{Source}] [{Level}] {Message}";
}
