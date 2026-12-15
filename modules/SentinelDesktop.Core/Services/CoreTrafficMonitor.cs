using System;
using System.IO;
using System.Net;
using System.Text.Json;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public class CoreTrafficMonitor
{
    private readonly System.Timers.Timer _trafficTimer;
    private long _totalDown;
    private long _totalUp;
    private Func<bool>? _isRunningProvider;

    public event Action<TrafficStats>? TrafficUpdated;

    public CoreTrafficMonitor()
    {
        _trafficTimer = new System.Timers.Timer(1000);
        _trafficTimer.Elapsed += (s, e) => _ = PollTrafficAsync();
    }

    public void Start(Func<bool> isRunningProvider)
    {
        _isRunningProvider = isRunningProvider;
        Reset();
        _trafficTimer.Start();
    }

    public void Stop()
    {
        _trafficTimer.Stop();
        TrafficUpdated?.Invoke(new TrafficStats());
    }

    public void Reset()
    {
        SentinelCoreNative.ResetRealtimeTraffic();
        _totalDown = 0;
        _totalUp = 0;
    }

    public System.Threading.Tasks.Task PollTrafficAsync(string clashAddr = "127.0.0.1:9090")
    {
        var isRunning = _isRunningProvider?.Invoke() ?? false;
        if (!isRunning) return System.Threading.Tasks.Task.CompletedTask;

        try
        {
            var json = SentinelCoreNative.GetRealtimeTraffic(clashAddr);
            if (!string.IsNullOrEmpty(json))
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                long downSpeed = 0;
                long upSpeed = 0;
                long downTotal = 0;
                long upTotal = 0;

                if (root.TryGetProperty("downloadSpeed", out var ds) && ds.ValueKind == JsonValueKind.Number) downSpeed = ds.GetInt64();
                else if (root.TryGetProperty("downSpeed", out var dsLegacy) && dsLegacy.ValueKind == JsonValueKind.Number) downSpeed = dsLegacy.GetInt64();

                if (root.TryGetProperty("uploadSpeed", out var us) && us.ValueKind == JsonValueKind.Number) upSpeed = us.GetInt64();
                else if (root.TryGetProperty("upSpeed", out var usLegacy) && usLegacy.ValueKind == JsonValueKind.Number) upSpeed = usLegacy.GetInt64();

                if (root.TryGetProperty("downloadTotal", out var dt) && dt.ValueKind == JsonValueKind.Number) downTotal = dt.GetInt64();
                if (root.TryGetProperty("uploadTotal", out var ut) && ut.ValueKind == JsonValueKind.Number) upTotal = ut.GetInt64();

                if (downTotal > 0) _totalDown = downTotal;
                else _totalDown += downSpeed;

                if (upTotal > 0) _totalUp = upTotal;
                else _totalUp += upSpeed;

                TrafficUpdated?.Invoke(new TrafficStats
                {
                    DownSpeedBytes = downSpeed,
                    UpSpeedBytes = upSpeed,
                    TotalDownBytes = _totalDown,
                    TotalUpBytes = _totalUp,
                    IsConnected = isRunning
                });
            }
        }
        catch { }

        return System.Threading.Tasks.Task.CompletedTask;
    }
}
