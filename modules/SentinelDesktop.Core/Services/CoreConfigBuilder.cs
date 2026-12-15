using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public static class CoreConfigBuilder
{
    public static async Task<(bool success, string configPath, string? error)> BuildAndSaveConfigAsync(
        ServerProfile server,
        AppSettings settings,
        CoreEngineOption resolvedCore,
        int socksPort,
        int httpPort,
        string coreLogLevel)
    {
        var isXray = resolvedCore.Id == "xray";
        var modeStr = settings.IsTunMode ? "desktop_tun" : "system_proxy";

        var dataDir = CoreEnvironmentService.GetDataDirectory();
        Directory.CreateDirectory(dataDir);
        var configPath = Path.Combine(dataDir, "running_config.json");

        var dnsPreset = DnsPresetsCatalog.GetPreset(settings.SelectedDnsPresetId);
        List<string> activeDnsList;
        string remoteServer;
        string directServer;
        if (dnsPreset.Id == "custom" && !string.IsNullOrWhiteSpace(settings.CustomDnsServers))
        {
            activeDnsList = settings.CustomDnsServers
                .Split(new[] { ',', '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();
            remoteServer = activeDnsList.FirstOrDefault(s => s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) ?? "https://dns.google/dns-query";
            directServer = activeDnsList.FirstOrDefault(s => !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) ?? "8.8.8.8";
        }
        else
        {
            activeDnsList = dnsPreset.Servers;
            remoteServer = dnsPreset.RemoteServer;
            directServer = dnsPreset.DirectServer;
        }

        var coreExe = CoreEnvironmentService.ResolveCoreExecutable(resolvedCore, isXray);
        var coreVersion = CoreEnvironmentService.GetCoreVersion(coreExe, isXray);
        var singboxWorkDir = CoreEnvironmentService.GetSingBoxWorkDirectory();
        var astLogLevel = isXray && string.Equals(coreLogLevel, "trace", StringComparison.OrdinalIgnoreCase)
            ? "debug"
            : coreLogLevel;

        var serverNodeJson = JsonSerializer.SerializeToNode(server);
        string? directIp = null;
        string? directIfName = null;
        if (isXray && settings.IsTunMode && serverNodeJson is JsonObject srvObj)
        {
            var (defaultPhysicalIp, _) = DesktopTunRoutingService.GetPhysicalInterfaceInfo();
            var defaultPhysicalIfName = GetPhysicalInterfaceName();
            var (serverLocalIp, _, serverIfName) = DesktopTunRoutingService.GetRouteForDestination(server.Address);
            var proxyIp = serverLocalIp ?? defaultPhysicalIp;
            var proxyIfName = serverIfName ?? defaultPhysicalIfName;
            directIp = defaultPhysicalIp;
            directIfName = defaultPhysicalIfName;

            LoggingService.Instance.LogApp($"[CoreConfig] Привязка прокси к интерфейсу {proxyIfName ?? "auto"} (IP: {proxyIp ?? "auto"}), прямого трафика к {directIfName ?? "auto"} (IP: {directIp ?? "auto"})");

            if (!string.IsNullOrEmpty(proxyIp)) srvObj["sendThrough"] = proxyIp;
            if (!string.IsNullOrEmpty(proxyIfName)) srvObj["interface"] = proxyIfName;
        }

        // Pure Intent Specification for sentinel-core Go compiler
        var spec = new
        {
            targetCore = resolvedCore.TargetCoreAst,
            coreVersion = coreVersion,
            logLevel = astLogLevel,
            accessLog = isXray ? "console" : null,
            errorLog = isXray ? "console" : null,
            dnsLog = isXray ? true : (bool?)null,
            clashApiAddress = "127.0.0.1:9090",
            workDir = isXray ? null : singboxWorkDir,
            serverNode = serverNodeJson,
            clientInbound = new
            {
                mode = modeStr,
                socksPort = socksPort,
                httpPort = httpPort,
                autoRoute = settings.IsTunMode,
                strictRoute = settings.IsTunMode,
                inet6Address = settings.IsTunMode ? "fd00::2/64" : null,
                directInterface = directIfName,
                directSendThrough = directIp
            },
            dns = new
            {
                remoteServer = remoteServer,
                directServer = directServer,
                strategy = "ipv4_only",
                servers = activeDnsList
            },
            routing = RoutingService.Instance.BuildRoutingSpecForAst(includeSecurityRules: true)
        };

        var specJson = JsonSerializer.Serialize(spec, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
        var buildResultJson = SentinelCoreNative.BuildConfig(specJson);

        if (string.IsNullOrEmpty(buildResultJson) || buildResultJson.StartsWith("{\"error\""))
        {
            return (false, configPath, $"Ошибка сборщика SentinelBuildConfig: {buildResultJson}");
        }

        string actualConfig;
        try
        {
            using var doc = JsonDocument.Parse(buildResultJson);
            if (doc.RootElement.TryGetProperty("warnings", out var warningsProp) &&
                warningsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var w in warningsProp.EnumerateArray())
                {
                    var action = w.TryGetProperty("action", out var actProp) ? actProp.GetString() : "WARNING";
                    var msg = w.TryGetProperty("message", out var msgProp) ? msgProp.GetString() : w.GetRawText();
                    if (!string.IsNullOrWhiteSpace(msg))
                    {
                        LoggingService.Instance.LogApp($"[CoreConfig] {action}: {msg}", "WARN");
                    }
                }
            }

            if (doc.RootElement.TryGetProperty("configJson", out var cfgProp))
            {
                actualConfig = cfgProp.GetString() ?? buildResultJson;
            }
            else if (doc.RootElement.TryGetProperty("config", out var cProp))
            {
                actualConfig = cProp.GetString() ?? buildResultJson;
            }
            else
            {
                actualConfig = buildResultJson;
            }
        }
        catch
        {
            actualConfig = buildResultJson;
        }

        await File.WriteAllTextAsync(configPath, actualConfig);

        if (!isXray)
        {
            SentinelCoreNative.PrepareSingboxRules(configPath, singboxWorkDir, prefetch: true);
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var fileInfo = new FileInfo(configPath);
                var fileSecurity = new System.Security.AccessControl.FileSecurity();
                var currentUser = System.Security.Principal.WindowsIdentity.GetCurrent().User;
                if (currentUser != null)
                {
                    fileSecurity.SetOwner(currentUser);
                    fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                    fileSecurity.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                        currentUser,
                        System.Security.AccessControl.FileSystemRights.FullControl,
                        System.Security.AccessControl.AccessControlType.Allow));
                    fileSecurity.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                        new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null),
                        System.Security.AccessControl.FileSystemRights.FullControl,
                        System.Security.AccessControl.AccessControlType.Allow));
                    fileInfo.SetAccessControl(fileSecurity);
                }
            }
            catch { }
        }

        LoggingService.Instance.LogApp("Конфигурация ядра скомпилирована через Sentinel AST Core и защищена правами доступа");
        return (true, configPath, null);
    }

    private static string? GetPhysicalInterfaceName()
    {
        try
        {
            // 1. First pass: find active physical interface with valid non-TUN IPv4 gateway
            foreach (var card in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (card.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || 
                        card.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("TAP", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("sentinel", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("tun", StringComparison.OrdinalIgnoreCase)) continue;

                    var props = card.GetIPProperties();
                    foreach (var gw in props.GatewayAddresses)
                    {
                        if (gw.Address != null && 
                            gw.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && 
                            !gw.Address.Equals(System.Net.IPAddress.Any) &&
                            !gw.Address.ToString().StartsWith("0.0.0.0") &&
                            !gw.Address.ToString().StartsWith("172.19."))
                        {
                            return card.Name;
                        }
                    }
                }
                catch { }
            }

            // 2. Second pass: fallback to any active physical adapter with non-TUN private IPv4
            foreach (var card in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (card.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || 
                        card.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("TAP", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("sentinel", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("tun", StringComparison.OrdinalIgnoreCase)) continue;

                    var ipProps = card.GetIPProperties();
                    var hasIpv4 = ipProps.UnicastAddresses.Any(u => 
                        u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && 
                        !System.Net.IPAddress.IsLoopback(u.Address) &&
                        !u.Address.ToString().StartsWith("169.254") &&
                        !u.Address.ToString().StartsWith("172.19."));

                    if (hasIpv4)
                    {
                        return card.Name;
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }
}
