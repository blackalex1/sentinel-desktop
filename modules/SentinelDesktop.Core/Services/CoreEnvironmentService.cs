using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text.Json;
using System.Threading.Tasks;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public static class CoreEnvironmentService
{
    public static bool IsElevatingHandoff { get; set; } = false;

    public static string GetDataDirectory()
    {
        var localData = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SentinelDesktop", "data");

        try
        {
            Directory.CreateDirectory(localData);
            var testFile = Path.Combine(localData, ".writetest");
            File.WriteAllText(testFile, "ok");
            File.Delete(testFile);
            return localData;
        }
        catch
        {
            // Fallback for Program Files / non-writable installations
            try
            {
                Directory.CreateDirectory(appData);
                // Migrate existing vault if present in localData but not in appData
                var localVault = Path.Combine(localData, "vault.json");
                var appVault = Path.Combine(appData, "vault.json");
                if (File.Exists(localVault) && !File.Exists(appVault))
                {
                    File.Copy(localVault, appVault, true);
                }
            }
            catch { }
            return appData;
        }
    }

    public static bool IsAdministrator()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }
        catch { }
        return false;
    }

    public static void EnsureWintunDriver()
    {
        try
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var binDir = Path.Combine(exeDir, "binaries");
            Directory.CreateDirectory(binDir);

            var targetInBin = Path.Combine(binDir, "wintun.dll");

            if (!File.Exists(targetInBin))
            {
                var assembly = typeof(CoreEnvironmentService).Assembly;
                using var stream = assembly.GetManifestResourceStream("wintun.dll");
                if (stream != null)
                {
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    var bytes = ms.ToArray();
                    File.WriteAllBytes(targetInBin, bytes);
                    LoggingService.Instance.LogApp("Драйвер Wintun успешно извлечен в binaries/wintun.dll.");
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"Не удалось извлечь wintun.dll: {ex.Message}", "WARN");
        }
    }

    public static bool AreGeoDataFilesInstalled()
    {
        var exeDir = AppDomain.CurrentDomain.BaseDirectory;
        var binDir = Path.Combine(exeDir, "binaries");
        var currDir = Directory.GetCurrentDirectory();

        foreach (var dir in new[] { binDir, exeDir, Path.Combine(currDir, "binaries"), currDir })
        {
            if (CheckGeoStatusInDir(dir))
            {
                return true;
            }
        }
        return false;
    }

    private static bool CheckGeoStatusInDir(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            if (SentinelCoreNative.IsAvailable())
            {
                var json = SentinelCoreNative.GetGeoFilesStatus(JsonSerializer.Serialize(new { binDir = dir }));
                if (!string.IsNullOrWhiteSpace(json))
                {
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    bool hasGeoip = root.TryGetProperty("geoip.dat", out var gi) &&
                                    gi.TryGetProperty("exists", out var gie) && gie.ValueKind == JsonValueKind.True;
                    bool hasGeosite = root.TryGetProperty("geosite.dat", out var gs) &&
                                      gs.TryGetProperty("exists", out var gse) && gse.ValueKind == JsonValueKind.True;
                    if (hasGeoip && hasGeosite) return true;
                }
            }
            return File.Exists(Path.Combine(dir, "geoip.dat")) && File.Exists(Path.Combine(dir, "geosite.dat"));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsCoreBinaryInstalled(string coreType = "sing-box")
    {
        EnsureWintunDriver();
        var resolvedCore = CoreEnginesCatalog.GetEngine(coreType);
        var exeDir = AppDomain.CurrentDomain.BaseDirectory;
        var coreExe = Path.Combine(exeDir, "binaries", resolvedCore.ExeName);
        if (File.Exists(coreExe)) return true;
        if (File.Exists(Path.Combine(exeDir, resolvedCore.ExeName))) return true;

        if (resolvedCore.Id == "xray")
        {
            if (File.Exists(Path.Combine(exeDir, "binaries", "wxray.exe"))) return true;
            if (File.Exists(Path.Combine(exeDir, "wxray.exe"))) return true;
            return false;
        }

        if (File.Exists(Path.Combine(exeDir, "binaries", "sing-box.exe"))) return true;
        if (File.Exists(Path.Combine(exeDir, "sing-box.exe"))) return true;
        return false;
    }

    public static string? ResolveCoreExecutable(CoreEngineOption resolvedCore, bool isXray)
    {
        var exeDir = AppDomain.CurrentDomain.BaseDirectory;
        var binDir = Path.Combine(exeDir, "binaries");
        var coreExe = Path.Combine(binDir, resolvedCore.ExeName);
        if (File.Exists(coreExe)) return coreExe;

        coreExe = Path.Combine(exeDir, resolvedCore.ExeName);
        if (File.Exists(coreExe)) return coreExe;

        if (isXray)
        {
            var wxray = Path.Combine(binDir, "wxray.exe");
            if (File.Exists(wxray)) return wxray;

            wxray = Path.Combine(exeDir, "wxray.exe");
            if (File.Exists(wxray)) return wxray;
        }
        else
        {
            var fallback = Path.Combine(binDir, "sing-box.exe");
            if (File.Exists(fallback)) return fallback;

            fallback = Path.Combine(exeDir, "sing-box.exe");
            if (File.Exists(fallback)) return fallback;
        }

        return null;
    }

    public static int FindAvailablePort(int startingPort)
    {
        for (int port = startingPort; port < startingPort + 50; port++)
        {
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                listener.Stop();
                return port;
            }
            catch { }
        }
        return startingPort;
    }

    public static string GetCoreVersion(string? coreExe, bool isXray)
    {
        if (string.IsNullOrEmpty(coreExe) || !File.Exists(coreExe))
        {
            return isXray ? "1.8.0" : "1.13.18";
        }

        var raw = SentinelCoreNative.GetCoreVersion(isXray ? "xray" : "sing-box", coreExe);
        if (!string.IsNullOrWhiteSpace(raw) &&
            !raw.Equals("Unknown", StringComparison.OrdinalIgnoreCase) &&
            !raw.Equals("Not Installed", StringComparison.OrdinalIgnoreCase))
        {
            return raw.Trim().TrimStart('v', 'V');
        }

        return isXray ? "1.8.0" : "1.13.18";
    }

    private static bool _ruleSetsInitStarted = false;

    public static string GetSingBoxWorkDirectory()
    {
        var dataDir = GetDataDirectory();
        var workDir = Path.GetFullPath(Path.Combine(dataDir, "singbox"));
        // Reject UNC/network paths required by sentinel_core ResolveSingBoxDataPath
        if (workDir.StartsWith("\\\\", StringComparison.Ordinal) ||
            workDir.StartsWith("//", StringComparison.Ordinal))
        {
            workDir = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SentinelDesktop",
                "singbox"));
        }

        try
        {
            Directory.CreateDirectory(workDir);
            Directory.CreateDirectory(Path.Combine(workDir, "rules"));
        }
        catch { }

        return workDir;
    }

    public static string GetRulesDirectory()
    {
        var rulesDir = Path.Combine(GetSingBoxWorkDirectory(), "rules");
        try
        {
            Directory.CreateDirectory(rulesDir);
        }
        catch { }
        return rulesDir;
    }

    public static Task EnsureRuleSetsAsync()
    {
        if (_ruleSetsInitStarted) return Task.CompletedTask;
        _ruleSetsInitStarted = true;

        return Task.Run(() =>
        {
            try
            {
                var workDir = GetSingBoxWorkDirectory();
                SentinelCoreNative.PrepareSingboxRules(string.Empty, workDir, prefetch: true);
            }
            catch (Exception ex)
            {
                LoggingService.Instance.LogApp($"[RuleSet] Ошибка фоновой инициализации правил: {ex.Message}", "WARN");
            }
        });
    }
}
