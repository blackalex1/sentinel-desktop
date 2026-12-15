using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace SentinelDesktop.Services;

public static class DesktopTunRoutingService
{
    private static string? _lastServerAddress;
    private static string? _lastOriginalGateway;
    private static string? _lastActualInterfaceName;

    public static async Task<bool> SetupTunRoutesAsync(
        string interfaceName,
        string serverAddress,
        System.Collections.Generic.List<string>? dnsServers = null,
        Func<bool>? isCoreRunning = null)
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            _lastServerAddress = serverAddress;
            _lastOriginalGateway = GetDefaultGateway();

            LoggingService.Instance.LogApp($"[TUN-Route] Ожидание инициализации адаптера '{interfaceName}'...");

            // Wait up to 25 seconds for Wintun adapter to appear (Xray can take 5-8s to parse geosite/geoip rules on startup)
            string? actualInterfaceName = null;
            for (int i = 0; i < 100; i++)
            {
                if (isCoreRunning != null && !isCoreRunning())
                {
                    LoggingService.Instance.LogApp("[TUN-Route] Процесс ядра завершился до инициализации TUN-адаптера.", "WARN");
                    return false;
                }

                var iface = NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => n.Name.Equals(interfaceName, StringComparison.OrdinalIgnoreCase) ||
                                         (n.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) &&
                                          n.Name.StartsWith(interfaceName, StringComparison.OrdinalIgnoreCase)));
                if (iface != null)
                {
                    actualInterfaceName = iface.Name;
                    break;
                }
                await Task.Delay(250);
            }

            if (string.IsNullOrEmpty(actualInterfaceName))
            {
                LoggingService.Instance.LogApp($"[TUN-Route] Внимание: адаптер '{interfaceName}' не обнаружен в системе за отведенное время", "WARN");
                return false;
            }

            _lastActualInterfaceName = actualInterfaceName;
            await Task.Delay(400); // Give Wintun driver a brief moment to settle
            if (isCoreRunning != null && !isCoreRunning())
            {
                return false;
            }

            LoggingService.Instance.LogApp($"[TUN-Route] Конфигурация IP, DNS и маршрутов для адаптера '{actualInterfaceName}'...");

            // 1. Set static IPv4 and default gateway
            RunProcess("netsh", $"interface ip set address name=\"{actualInterfaceName}\" source=static addr=172.19.0.1 mask=255.255.255.252 gateway=172.19.0.2 gwmetric=1");

            // 1b. Dual-Stack IPv6: Set static ULA IPv6 address and default route (RFC 4193 ULA fd00::/64)
            RunProcess("netsh", $"interface ipv6 set address interface=\"{actualInterfaceName}\" address=fd00::2/64 advertise=no");
            RunProcess("netsh", $"interface ipv6 add route prefix=::/0 interface=\"{actualInterfaceName}\" nexthop=fd00::1 metric=1");

            // 2. Set DNS servers (IPv4 + IPv6)
            var primaryDns = dnsServers?.FirstOrDefault(s => !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !s.Contains(':')) ?? "8.8.8.8";
            var secondaryDns = dnsServers?.Where(s => !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !s.Contains(':')).Skip(1).FirstOrDefault() ?? "1.1.1.1";

            RunProcess("netsh", $"interface ip set dns name=\"{actualInterfaceName}\" source=static addr={primaryDns} validate=no");
            RunProcess("netsh", $"interface ip add dns name=\"{actualInterfaceName}\" addr={secondaryDns} index=2 validate=no");

            var primaryDns6 = dnsServers?.FirstOrDefault(s => !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && s.Contains(':')) ?? "2001:4860:4860::8888";
            RunProcess("netsh", $"interface ipv6 set dnsservers name=\"{actualInterfaceName}\" source=static address={primaryDns6} validate=no");

            // 3. Add static route to proxy server via original physical gateway to avoid routing loops
            if (!string.IsNullOrWhiteSpace(serverAddress))
            {
                IPAddress? srvIp = null;
                if (!IPAddress.TryParse(serverAddress, out srvIp))
                {
                    try
                    {
                        var ips = await Dns.GetHostAddressesAsync(serverAddress);
                        srvIp = ips.FirstOrDefault(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                             ?? ips.FirstOrDefault(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6);
                    }
                    catch { }
                }

                if (srvIp != null && srvIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    var targetIpStr = srvIp.ToString();
                    _lastServerAddress = targetIpStr;

                    var (routeLocalIp, routeIfIndex, routeIfName) = GetRouteForDestination(targetIpStr);

                    if (!IsPrivateIp(srvIp) && !string.IsNullOrEmpty(_lastOriginalGateway))
                    {
                        RunProcess("route", $"add {targetIpStr} mask 255.255.255.255 {_lastOriginalGateway} metric 1");
                        LoggingService.Instance.LogApp($"[TUN-Route] Статический маршрут к узлу {serverAddress} ({targetIpStr}) через шлюз {_lastOriginalGateway} добавлен");
                    }
                    else if (!string.IsNullOrEmpty(routeLocalIp) && routeIfIndex > 0)
                    {
                        RunProcess("route", $"add {targetIpStr} mask 255.255.255.255 {routeLocalIp} metric 1 if {routeIfIndex}");
                        LoggingService.Instance.LogApp($"[TUN-Route] Прямой маршрут к локальному узлу {serverAddress} ({targetIpStr}) на интерфейсе {routeIfName ?? "auto"} (IP: {routeLocalIp}, IF {routeIfIndex}) добавлен");
                    }
                    else
                    {
                        var (physicalIp, ifIndex) = GetPhysicalInterfaceInfo();
                        if (!string.IsNullOrEmpty(physicalIp) && ifIndex > 0)
                        {
                            RunProcess("route", $"add {targetIpStr} mask 255.255.255.255 {physicalIp} metric 1 if {ifIndex}");
                            LoggingService.Instance.LogApp($"[TUN-Route] Прямой маршрут к локальному узлу {serverAddress} ({targetIpStr}) на интерфейсе {physicalIp} (IF {ifIndex}) добавлен");
                        }
                    }
                }
                else if (srvIp != null && srvIp.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                {
                    _lastServerAddress = srvIp.ToString();
                    LoggingService.Instance.LogApp($"[TUN-Route] Обнаружен IPv6-адрес сервера {_lastServerAddress}; пропуск IPv4 route add");
                }
            }

            LoggingService.Instance.LogApp($"[TUN-Route] Адаптер '{actualInterfaceName}' успешно сконфигурирован (IP: 172.19.0.1, IPv6: fd00::2/64, GW: 172.19.0.2, DNS: {primaryDns})");
            return true;
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"[TUN-Route] Ошибка настройки маршрутов TUN: {ex.Message}", "WARN");
            return false;
        }
    }

    public static void TeardownTunRoutes()
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            if (!string.IsNullOrEmpty(_lastServerAddress) && IPAddress.TryParse(_lastServerAddress, out var parsedAddr) &&
                parsedAddr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                RunProcess("route", $"delete {_lastServerAddress}");
                LoggingService.Instance.LogApp($"[TUN-Route] Статический маршрут к узлу {_lastServerAddress} удален");
            }

            if (!string.IsNullOrEmpty(_lastActualInterfaceName))
            {
                RunProcess("netsh", $"interface ip set address name=\"{_lastActualInterfaceName}\" source=dhcp");
                RunProcess("netsh", $"interface ip set dns name=\"{_lastActualInterfaceName}\" source=dhcp");
                RunProcess("netsh", $"interface ipv6 delete route prefix=::/0 interface=\"{_lastActualInterfaceName}\"");
                RunProcess("netsh", $"interface ipv6 delete address interface=\"{_lastActualInterfaceName}\" address=fd00::2");
            }
        }
        catch { }
        finally
        {
            _lastServerAddress = null;
            _lastOriginalGateway = null;
            _lastActualInterfaceName = null;
        }
    }

    public static (string? localIp, int ifIndex, string? interfaceName) GetRouteForDestination(string? destIpOrHost)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(destIpOrHost)) return (null, 0, null);

            IPAddress? targetIp = null;
            if (!IPAddress.TryParse(destIpOrHost, out targetIp))
            {
                try
                {
                    var ips = Dns.GetHostAddresses(destIpOrHost);
                    targetIp = ips.FirstOrDefault(i => i.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                }
                catch { }
            }

            if (targetIp == null) return (null, 0, null);

            using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, 0);
            socket.Connect(targetIp, 65530);
            if (socket.LocalEndPoint is IPEndPoint localEp)
            {
                var localIp = localEp.Address.ToString();
                if (localIp.StartsWith("172.19.") || localIp.StartsWith("127."))
                {
                    return (null, 0, null);
                }

                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                {
                    try
                    {
                        if (card.OperationalStatus != OperationalStatus.Up) continue;
                        var ipProps = card.GetIPProperties();
                        if (ipProps.UnicastAddresses.Any(u => u.Address.ToString() == localIp))
                        {
                            var ifIndex = ipProps.GetIPv4Properties()?.Index ?? 0;
                            return (localIp, ifIndex, card.Name);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        return (null, 0, null);
    }

    private static string? GetDefaultGateway()
    {
        try
        {
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (card.OperationalStatus != OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType == NetworkInterfaceType.Loopback || 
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
                            !gw.Address.Equals(IPAddress.Any) &&
                            !gw.Address.ToString().StartsWith("0.0.0.0") &&
                            !gw.Address.ToString().StartsWith("172.19."))
                        {
                            return gw.Address.ToString();
                        }
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static bool IsPrivateIp(IPAddress ip)
    {
        var bytes = ip.GetAddressBytes();
        if (bytes.Length != 4) return false;
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168);
    }

    public static (string? ip, int ifIndex) GetPhysicalInterfaceInfo()
    {
        try
        {
            // 1. First pass: find physical adapter with valid non-TUN gateway
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (card.OperationalStatus != OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType == NetworkInterfaceType.Loopback || 
                        card.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("TAP", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("sentinel", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("tun", StringComparison.OrdinalIgnoreCase)) continue;

                    var ipProps = card.GetIPProperties();
                    var hasValidGateway = ipProps.GatewayAddresses.Any(gw => 
                        gw.Address != null && 
                        gw.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && 
                        !gw.Address.Equals(IPAddress.Any) && 
                        !gw.Address.ToString().StartsWith("0.0.0.0") &&
                        !gw.Address.ToString().StartsWith("172.19."));

                    if (hasValidGateway)
                    {
                        int ifIndex = 0;
                        try { ifIndex = ipProps.GetIPv4Properties()?.Index ?? 0; } catch { }

                        foreach (var unicast in ipProps.UnicastAddresses)
                        {
                            if (unicast.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && 
                                !unicast.Address.Equals(IPAddress.Any) && 
                                !unicast.Address.ToString().StartsWith("169.254") &&
                                !unicast.Address.ToString().StartsWith("172.19."))
                            {
                                return (unicast.Address.ToString(), ifIndex);
                            }
                        }
                    }
                }
                catch { }
            }

            // 2. Second pass: fallback to any active physical adapter with non-TUN IPv4
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (card.OperationalStatus != OperationalStatus.Up) continue;
                    if (card.NetworkInterfaceType == NetworkInterfaceType.Loopback || 
                        card.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("TAP", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                        card.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("sentinel", StringComparison.OrdinalIgnoreCase) ||
                        card.Name.Contains("tun", StringComparison.OrdinalIgnoreCase)) continue;

                    var ipProps = card.GetIPProperties();
                    int ifIndex = 0;
                    try { ifIndex = ipProps.GetIPv4Properties()?.Index ?? 0; } catch { }

                    foreach (var unicast in ipProps.UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && 
                            !unicast.Address.Equals(IPAddress.Any) && 
                            !unicast.Address.ToString().StartsWith("169.254") &&
                            !unicast.Address.ToString().StartsWith("172.19."))
                        {
                            return (unicast.Address.ToString(), ifIndex);
                        }
                    }
                }
                catch { }
            }
        }
        catch { }
        return (null, 0);
    }

    private static void RunProcess(string fileName, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
        }
        catch { }
    }
}
