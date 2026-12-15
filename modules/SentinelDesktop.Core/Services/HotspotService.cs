using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public class HotspotDiscoveryResult
{
    public bool Found { get; set; }
    public string GatewayIP { get; set; } = string.Empty;
    public int PairingPort { get; set; } = 18080;
    public string ProxyType { get; set; } = "SOCKS5";
    public int SocksPort { get; set; } = 10808;
    public int HttpPort { get; set; } = 10809;
    public bool AuthRequired { get; set; }
    public bool VpnActive { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? ErrorMessage { get; set; }
}

public class HotspotService
{
    private static readonly Lazy<HotspotService> _lazy = new(() => new HotspotService());
    public static HotspotService Instance => _lazy.Value;

    private static readonly int[] CandidatePorts = { 18080, 18081, 18082, 19080, 19081 };
    private readonly HttpClient _httpClient;

    private HotspotService()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.Zero,
            ConnectTimeout = TimeSpan.FromSeconds(3)
        };
        _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
    }

    public async Task<List<string>> GetCandidateGatewaysAsync()
    {
        return await Task.Run(() =>
        {
            var wifiGateways = new List<string>();
            var wifiDhcpServers = new List<string>();
            var otherGateways = new List<string>();
            var otherDhcpServers = new List<string>();

            static bool IsUsableIpv4(IPAddress? ipAddress, out string addr)
            {
                addr = string.Empty;
                if (ipAddress == null || ipAddress.AddressFamily != AddressFamily.InterNetwork)
                    return false;

                addr = ipAddress.ToString();
                return !string.IsNullOrEmpty(addr) &&
                       !addr.StartsWith("0.0.0.0", StringComparison.Ordinal) &&
                       !addr.StartsWith("127.", StringComparison.Ordinal) &&
                       !addr.StartsWith("169.254.", StringComparison.Ordinal) &&
                       !addr.StartsWith("172.19.", StringComparison.Ordinal);
            }

            static void AddUnique(List<string> list, string addr)
            {
                if (!list.Contains(addr)) list.Add(addr);
            }

            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces();
                foreach (var iface in interfaces)
                {
                    try
                    {
                        if (iface.OperationalStatus != OperationalStatus.Up) continue;
                        if (iface.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                            iface.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                        var name = iface.Name.ToLowerInvariant();
                        var desc = iface.Description.ToLowerInvariant();

                        bool isHypervisorOrVpn =
                            name.Contains("vmware") || desc.Contains("vmware") ||
                            name.Contains("virtualbox") || desc.Contains("virtualbox") ||
                            name.Contains("hyper-v") || desc.Contains("hyper-v") ||
                            name.Contains("vethernet") || desc.Contains("vethernet") ||
                            name.Contains("wsl") || desc.Contains("wsl") ||
                            name.Contains("wintun") || desc.Contains("wintun") ||
                            name.Contains("wireguard") || desc.Contains("wireguard") ||
                            name.Contains("openvpn") || desc.Contains("openvpn") ||
                            name.Contains("tailscale") || desc.Contains("tailscale") ||
                            name.Contains("zerotier") || desc.Contains("zerotier") ||
                            name.Contains("sentinel") || desc.Contains("sentinel") ||
                            name.Contains("singbox") || desc.Contains("singbox") ||
                            name.Contains("sing-box") || desc.Contains("sing-box") ||
                            name.Contains("xray") || desc.Contains("xray") ||
                            name.Contains("radmin") || desc.Contains("radmin") ||
                            name.Contains("hamachi") || desc.Contains("hamachi");

                        if (isHypervisorOrVpn) continue;

                        bool isTapOrTun =
                            name.Contains("tun") || desc.Contains("tun") ||
                            name.Contains("tap") || desc.Contains("tap");

                        // Skip generic TUN/TAP adapters unless the OS classifies the NIC as hardware 802.11 Wi-Fi
                        if (isTapOrTun && iface.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)
                            continue;

                        bool isWifi = iface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                                      name.Contains("wi-fi") || name.Contains("wifi") ||
                                      name.Contains("беспроводн") || desc.Contains("wireless") || desc.Contains("wi-fi");

                        var ipProps = iface.GetIPProperties();
                        foreach (var gw in ipProps.GatewayAddresses)
                        {
                            if (IsUsableIpv4(gw.Address, out var addr))
                            {
                                AddUnique(isWifi ? wifiGateways : otherGateways, addr);
                            }
                        }

                        if (OperatingSystem.IsWindows())
                        {
                            foreach (var dhcp in ipProps.DhcpServerAddresses)
                            {
                                if (IsUsableIpv4(dhcp, out var addr))
                                {
                                    AddUnique(isWifi ? wifiDhcpServers : otherDhcpServers, addr);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }

            var result = new List<string>();
            foreach (var ip in wifiGateways) AddUnique(result, ip);
            foreach (var ip in wifiDhcpServers) AddUnique(result, ip);
            foreach (var ip in otherGateways) AddUnique(result, ip);
            foreach (var ip in otherDhcpServers) AddUnique(result, ip);

            if (result.Count == 0)
            {
                result.Add("192.168.43.1");
            }

            return result;
        });
    }

    public async Task<HotspotDiscoveryResult> ScanAllGatewaysAsync(List<string>? candidateGateways, CancellationToken cancellationToken = default)
    {
        if (candidateGateways == null || candidateGateways.Count == 0)
        {
            candidateGateways = await GetCandidateGatewaysAsync();
        }

        var uniqueIps = candidateGateways
            .Select(ip => ip?.Trim() ?? string.Empty)
            .Where(ip => !string.IsNullOrWhiteSpace(ip) &&
                         IPAddress.TryParse(ip, out var parsed) &&
                         parsed.AddressFamily == AddressFamily.InterNetwork)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (uniqueIps.Count == 0)
        {
            return new HotspotDiscoveryResult
            {
                Found = false,
                ErrorMessage = "Устройства с активной раздачей Sentinel не обнаружены в сети"
            };
        }

        var (found, firstFailure) = await RunUntilFirstMatchAsync(
            uniqueIps.Select<string, Func<CancellationToken, Task<HotspotDiscoveryResult>>>(
                ip => ct => ProbePairingServerAsync(ip, ct)),
            res => res.Found,
            cancellationToken).ConfigureAwait(false);

        if (found != null)
        {
            return found;
        }

        if (uniqueIps.Count == 1 && firstFailure != null)
        {
            return firstFailure;
        }

        return new HotspotDiscoveryResult
        {
            Found = false,
            GatewayIP = uniqueIps[0],
            ErrorMessage = $"Телефон не обнаружен (проверены: {string.Join(", ", uniqueIps)})"
        };
    }

    public async Task<HotspotDiscoveryResult> ProbePairingServerAsync(string targetIP, CancellationToken cancellationToken = default)
    {
        var ip = targetIP?.Trim() ?? string.Empty;
        if (!IPAddress.TryParse(ip, out var parsedIp) || parsedIp.AddressFamily != AddressFamily.InterNetwork)
        {
            return new HotspotDiscoveryResult
            {
                Found = false,
                ErrorMessage = "Укажите корректный IPv4-адрес шлюза или телефона"
            };
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new HotspotDiscoveryResult
            {
                Found = false,
                GatewayIP = ip,
                ErrorMessage = $"Поиск на {ip} отменен"
            };
        }

        // 1. Probe all HTTP pairing ports concurrently (canceling siblings on first hit)
        var (httpHit, _) = await RunUntilFirstMatchAsync(
            CandidatePorts.Select<int, Func<CancellationToken, Task<HotspotDiscoveryResult?>>>(
                port => ct => ProbeHttpPairingPortAsync(ip, port, ct)),
            res => res != null && res.Found,
            cancellationToken).ConfigureAwait(false);

        if (httpHit != null)
        {
            return httpHit;
        }

        return new HotspotDiscoveryResult
        {
            Found = false,
            GatewayIP = ip,
            ErrorMessage = $"Телефон ({ip}) не отвечает на портах сопряжения"
        };
    }

    private static async Task<(T? match, T? firstResult)> RunUntilFirstMatchAsync<T>(
        IEnumerable<Func<CancellationToken, Task<T>>> taskFactories,
        Func<T, bool> isMatch,
        CancellationToken cancellationToken) where T : class?
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = taskFactories.Select(factory => factory(cts.Token)).ToList();

        T? firstResult = default;
        while (pending.Count > 0)
        {
            var completed = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(completed);

            var result = await completed.ConfigureAwait(false);
            if (result != null)
            {
                firstResult ??= result;
                if (isMatch(result))
                {
                    cts.Cancel();
                    try { await Task.WhenAll(pending).ConfigureAwait(false); } catch { }
                    return (result, firstResult);
                }
            }
        }

        return (default, firstResult);
    }

    private async Task<HotspotDiscoveryResult?> ProbeHttpPairingPortAsync(string ip, int port, CancellationToken cancellationToken)
    {
        try
        {
            var pingUri = $"http://{ip}:{port}/pair/ping";
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(1500));
            using var response = await _httpClient.GetAsync(pingUri, cts.Token).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                bool vpnActive = true;
                try
                {
                    var pingBody = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(pingBody))
                    {
                        using var doc = JsonDocument.Parse(pingBody);
                        if (doc.RootElement.TryGetProperty("vpnActive", out var vpnProp) &&
                            (vpnProp.ValueKind == JsonValueKind.True || vpnProp.ValueKind == JsonValueKind.False))
                        {
                            vpnActive = vpnProp.GetBoolean();
                        }
                    }
                }
                catch { }

                return new HotspotDiscoveryResult
                {
                    Found = true,
                    GatewayIP = ip,
                    PairingPort = port,
                    ProxyType = "SOCKS5",
                    SocksPort = 10808,
                    HttpPort = 10809,
                    AuthRequired = false,
                    VpnActive = vpnActive
                };
            }
        }
        catch { }

        return null;
    }

    public async Task<(bool success, ServerProfile? server, string? error)> RequestPairingAsync(
        string ip,
        int port,
        Action<string>? onSasCodeReady = null)
    {
        try
        {
            // 0. Fast-path: If device was already paired, sync configs instantly via Bearer token without modal prompt on phone
            var vault = StorageService.Load();
            var existing = vault.Servers.FirstOrDefault(s => s.Address == ip && !string.IsNullOrEmpty(s.HotspotToken) && !string.IsNullOrEmpty(s.HotspotKey));
            if (existing != null)
            {
                var fastResult = await TryFastTokenSyncAsync(ip, port, existing);
                if (fastResult.success && fastResult.server != null)
                {
                    LoggingService.Instance.LogApp($"⚡ Мгновенная синхронизация сопряженного устройства ({ip}) выполнена успешно");
                    return (true, fastResult.server, null);
                }
            }

            // 1. Ephemeral ECDH P-256 initialization (/pair/init)
            using var clientEcdh = HotspotCrypto.GenerateEcdhP256KeyPair();
            var initUri = $"http://{ip}:{port}/pair/init";
            var initPayload = new
            {
                clientPublicKey = clientEcdh.PublicKeySpkiBase64,
                clientName = "Sentinel Desktop Windows",
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                nonce = HotspotCrypto.GenerateNonce()
            };
            var initContent = new StringContent(JsonSerializer.Serialize(initPayload), Encoding.UTF8, "application/json");
            using var initCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var initResponse = await _httpClient.PostAsync(initUri, initContent, initCts.Token);
            var initBody = await initResponse.Content.ReadAsStringAsync();

            if (!initResponse.IsSuccessStatusCode)
            {
                return (false, null, ExtractServerError(initBody, "Не удалось инициализировать ECDH-сессию на телефоне"));
            }

            string? pairSessionId;
            string? serverPublicKey;
            using (var initDoc = JsonDocument.Parse(initBody))
            {
                var initRoot = initDoc.RootElement;
                if (!initRoot.TryGetProperty("success", out var initSuccess) || !initSuccess.GetBoolean())
                {
                    return (false, null, ExtractServerError(initBody, "Телефон отклонил инициализацию ECDH-сессии"));
                }
                pairSessionId = initRoot.TryGetProperty("pairSessionId", out var sidProp) ? sidProp.GetString() : null;
                serverPublicKey = initRoot.TryGetProperty("serverPublicKey", out var spkProp) ? spkProp.GetString() : null;
            }

            if (string.IsNullOrWhiteSpace(pairSessionId) || string.IsNullOrWhiteSpace(serverPublicKey))
            {
                return (false, null, "Телефон не вернул параметры ECDH-ключа");
            }

            var derived = HotspotCrypto.DeriveEcdhSessionKeys(
                clientEcdh.PrivateKey,
                serverPublicKey,
                clientEcdh.PublicKeySpkiBase64,
                serverPublicKey);

            onSasCodeReady?.Invoke(derived.SasCode);

            // 2. Encrypted pairing request (/pair/request) with AES-256-GCM + timestamp + nonce + SAS
            var innerRequestJson = JsonSerializer.Serialize(new
            {
                clientName = "Sentinel Desktop Windows",
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                nonce = HotspotCrypto.GenerateNonce(),
                sasCode = derived.SasCode
            });
            var encryptedRequest = HotspotCrypto.Encrypt(innerRequestJson, derived.AesKey);

            var reqUri = $"http://{ip}:{port}/pair/request";
            var reqContent = new StringContent(
                JsonSerializer.Serialize(new { pairSessionId, encryptedPayload = encryptedRequest }),
                Encoding.UTF8,
                "application/json");

            // Allow up to 45 seconds for user approval (30s) plus Android synchronous Xray reload
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var response = await _httpClient.PostAsync(reqUri, reqContent, cts.Token);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                return (false, null, ExtractServerError(body, "Ошибка ответа сервера сопряжения на телефоне"));
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var isApproved = root.TryGetProperty("success", out var s) && s.GetBoolean();
            if (!isApproved)
            {
                var err = root.TryGetProperty("error", out var e) ? e.GetString() : "Сопряжение отклонено на телефоне";
                return (false, null, err);
            }

            if (!root.TryGetProperty("encryptedPayload", out var encProp))
            {
                return (false, null, "Телефон вернул ответ без обязательного зашифрованного контейнера");
            }

            var encPayload = encProp.GetString();
            if (string.IsNullOrWhiteSpace(encPayload))
            {
                return (false, null, "Получен пустой зашифрованный пакет от телефона");
            }

            string decrypted;
            try
            {
                decrypted = HotspotCrypto.Decrypt(encPayload, derived.AesKey);
            }
            catch (Exception ex)
            {
                LoggingService.Instance.LogApp($"Ошибка расшифровки пакета сопряжения: {ex.Message}", "WARN");
                return (false, null, "Ошибка расшифровки или подлинности ответа сопряжения");
            }

            using var decDoc = JsonDocument.Parse(decrypted);
            var decRoot = decDoc.RootElement;

            if (decRoot.TryGetProperty("sasVerified", out var sasProp))
            {
                var echoedSas = sasProp.GetString()?.Trim();
                if (!string.Equals(echoedSas, derived.SasCode, StringComparison.Ordinal))
                {
                    return (false, null, "Несовпадение подтвержденного SAS-кода");
                }
            }

            var deviceToken = decRoot.TryGetProperty("token", out var t) ? t.GetString() : null;
            var masterKey = decRoot.TryGetProperty("masterKey", out var mk) ? mk.GetString() : null;
            if (string.IsNullOrWhiteSpace(deviceToken) || string.IsNullOrWhiteSpace(masterKey))
            {
                return (false, null, "Отсутствуют учетные данные в расшифрованном ответе телефона");
            }

            var server = new ServerProfile
            {
                Id = $"hotspot-{DateTime.Now.Ticks}",
                Name = $"Sentinel Hotspot ({ip})",
                Address = ip,
                Port = 10808,
                Protocol = "socks",
                Country = "HOTSPOT",
                HotspotKey = masterKey,
                HotspotToken = deviceToken,
                HotspotPairingPort = port,
                IsSelected = true
            };
            ApplyDecryptedProxyConfig(server, decRoot, port);

            return (true, server, null);
        }
        catch (OperationCanceledException)
        {
            return (false, null, "Время ожидания подтверждения на телефоне истекло (45 сек)");
        }
        catch (Exception ex)
        {
            return (false, null, $"Сбой подключения: {ex.Message}");
        }
    }

    private static string ExtractServerError(string responseBody, string fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(responseBody))
            {
                using var errDoc = JsonDocument.Parse(responseBody);
                if (errDoc.RootElement.TryGetProperty("error", out var errProp))
                {
                    var msg = errProp.GetString();
                    if (!string.IsNullOrWhiteSpace(msg)) return msg;
                }
            }
        }
        catch { }
        return fallback;
    }

    private async Task<(bool success, ServerProfile? server)> TryFastTokenSyncAsync(string ip, int port, ServerProfile existing)
    {
        try
        {
            var reqUri = $"http://{ip}:{port}/pair/config";
            using var req = new HttpRequestMessage(HttpMethod.Get, reqUri);
            req.Headers.Add("Authorization", $"Bearer {existing.HotspotToken}");

            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
            var resp = await _httpClient.SendAsync(req, cts.Token);

            if (resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("encryptedPayload", out var encProp))
                {
                    var encPayload = encProp.GetString();
                    if (!string.IsNullOrEmpty(encPayload) && !string.IsNullOrEmpty(existing.HotspotKey))
                    {
                        var keyBytes = Convert.FromBase64String(existing.HotspotKey);
                        var decrypted = HotspotCrypto.Decrypt(encPayload, keyBytes);
                        using var decDoc = JsonDocument.Parse(decrypted);
                        var decRoot = decDoc.RootElement;

                        if (ApplyDecryptedProxyConfig(existing, decRoot, port))
                        {
                            PersistHotspotServerUpdate(existing);
                        }

                        return (true, existing);
                    }
                }
            }
        }
        catch { }
        return (false, null);
    }

    /// <summary>
    /// Applies decrypted LAN proxy parameters from Android into [ServerProfile].
    /// Returns true if any endpoint or credential field changed.
    /// </summary>
    public static bool ApplyDecryptedProxyConfig(ServerProfile server, JsonElement decRoot, int pairingPort = 0)
    {
        var prevProto = server.Protocol;
        var prevPort = server.Port;
        var prevUser = server.Username;
        var prevPass = server.Password;
        var prevPairingPort = server.HotspotPairingPort;

        if (decRoot.TryGetProperty("proxyType", out var ptProp))
        {
            var pt = ptProp.GetString()?.Trim().ToLowerInvariant();
            if (pt == "http" || pt == "https") server.Protocol = "http";
            else if (pt == "socks" || pt == "socks5") server.Protocol = "socks";
        }
        else if (string.IsNullOrWhiteSpace(server.Protocol))
        {
            server.Protocol = "socks";
        }

        int? socksPortVal = decRoot.TryGetProperty("socksPort", out var sp) && sp.TryGetInt32(out var spv) && spv > 0 ? spv : null;
        int? httpPortVal = decRoot.TryGetProperty("httpPort", out var hp) && hp.TryGetInt32(out var hpv) && hpv > 0 ? hpv : null;
        int? primaryPortVal = decRoot.TryGetProperty("port", out var p) && p.TryGetInt32(out var pv) && pv > 0 ? pv : null;

        int? resolvedPort = server.Protocol == "http"
            ? (httpPortVal ?? primaryPortVal ?? socksPortVal)
            : (socksPortVal ?? primaryPortVal);
        if (resolvedPort.HasValue)
        {
            server.Port = resolvedPort.Value;
        }

        bool hasAuthFlag = decRoot.TryGetProperty("authRequired", out var arProp) &&
            (arProp.ValueKind == JsonValueKind.True || arProp.ValueKind == JsonValueKind.False);
        bool authEnabled = !hasAuthFlag || arProp.GetBoolean();

        if (!authEnabled)
        {
            server.Username = null;
            server.Password = null;
        }
        else
        {
            if (decRoot.TryGetProperty("username", out var uProp))
            {
                var u = uProp.GetString();
                server.Username = string.IsNullOrWhiteSpace(u) ? null : u;
            }
            else if (hasAuthFlag)
            {
                server.Username = null;
            }

            if (decRoot.TryGetProperty("password", out var pwProp))
            {
                var pw = pwProp.GetString();
                server.Password = string.IsNullOrWhiteSpace(pw) ? null : pw;
            }
            else if (hasAuthFlag)
            {
                server.Password = null;
            }
        }

        if (pairingPort > 0)
        {
            server.HotspotPairingPort = pairingPort;
        }

        return !string.Equals(prevProto, server.Protocol, StringComparison.OrdinalIgnoreCase) ||
               prevPort != server.Port ||
               !string.Equals(prevUser, server.Username, StringComparison.Ordinal) ||
               !string.Equals(prevPass, server.Password, StringComparison.Ordinal) ||
               prevPairingPort != server.HotspotPairingPort;
    }

    private static void PersistHotspotServerUpdate(ServerProfile updated)
    {
        try
        {
            var vault = StorageService.Load();
            var stored = vault.Servers.FirstOrDefault(s => s.Id == updated.Id) ??
                         vault.Servers.FirstOrDefault(s =>
                             string.Equals(s.Country, "HOTSPOT", StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(s.Address, updated.Address, StringComparison.OrdinalIgnoreCase));
            if (stored != null)
            {
                stored.Protocol = updated.Protocol;
                stored.Port = updated.Port;
                stored.Username = updated.Username;
                stored.Password = updated.Password;
                stored.HotspotPairingPort = updated.HotspotPairingPort;
                StorageService.Save(vault, notifyServers: false);
                StorageService.NotifyServersChanged();
            }
        }
        catch { }
    }

    /// <summary>
    /// Sends an encrypted session start signal to Sentinel Mobile to dynamically enable hotspot proxying inbounds.
    /// </summary>
    public async Task<bool> NotifySessionStartAsync(ServerProfile server)
    {
        var (success, _) = await StartSessionAsync(server);
        return success;
    }

    /// <summary>
    /// Sends an encrypted session start signal to Sentinel Mobile and synchronizes active LAN proxy settings.
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage)> StartSessionAsync(ServerProfile server)
    {
        if (server == null || string.IsNullOrWhiteSpace(server.Address))
        {
            return (false, "Не указан адрес телефона для Hotspot-подключения.");
        }
        if (string.IsNullOrEmpty(server.HotspotToken) || string.IsNullOrEmpty(server.HotspotKey))
        {
            LoggingService.Instance.LogApp("Отсутствуют учетные данные сопряжения Hotspot (требуется повторное сопряжение ECDH)", "WARN");
            return (false, "Отсутствуют учетные данные сопряжения. Выполните сопряжение во вкладке «Раздача с телефона».");
        }

        string? lastError = null;
        try
        {
            var keyBytes = Convert.FromBase64String(server.HotspotKey);
            var portsToTry = await ResolvePortsForSessionActionAsync(server);

            foreach (var port in portsToTry)
            {
                try
                {
                    var reqUri = $"http://{server.Address}:{port}/hotspot/session/start";
                    var startPayload = new
                    {
                        client = "Sentinel Desktop Windows",
                        timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        nonce = HotspotCrypto.GenerateNonce()
                    };

                    var plainJson = JsonSerializer.Serialize(startPayload);
                    var encryptedPayload = HotspotCrypto.Encrypt(plainJson, keyBytes);

                    var bodyObj = new
                    {
                        token = server.HotspotToken,
                        encryptedPayload = encryptedPayload
                    };

                    var reqContent = new StringContent(JsonSerializer.Serialize(bodyObj), Encoding.UTF8, "application/json");
                    using var req = new HttpRequestMessage(HttpMethod.Post, reqUri) { Content = reqContent };
                    req.Headers.Add("Authorization", $"Bearer {server.HotspotToken}");

                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var resp = await _httpClient.SendAsync(req, cts.Token);
                    var respBody = await resp.Content.ReadAsStringAsync(cts.Token);

                    if (resp.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(respBody);
                        if (!doc.RootElement.TryGetProperty("encryptedPayload", out var encProp))
                        {
                            continue;
                        }

                        var encStr = encProp.GetString();
                        if (string.IsNullOrWhiteSpace(encStr))
                        {
                            continue;
                        }

                        var decResp = HotspotCrypto.Decrypt(encStr, keyBytes);
                        using var decDoc = JsonDocument.Parse(decResp);
                        if (ApplyDecryptedProxyConfig(server, decDoc.RootElement, port))
                        {
                            PersistHotspotServerUpdate(server);
                        }

                        LoggingService.Instance.LogApp(
                            $"✅ Защищенная сессия Hotspot успешно запущена на телефоне ({server.Address}:{server.Port}, {server.Protocol.ToUpperInvariant()})");
                        return (true, null);
                    }

                    lastError = ExtractServerError(respBody, $"Телефон отклонил старт сессии (HTTP {(int)resp.StatusCode})");
                    if (resp.StatusCode == HttpStatusCode.Unauthorized ||
                        resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        return (false, "Телефон отклонил токен сопряжения. Выполните повторное сопряжение во вкладке «Раздача с телефона».");
                    }
                    if (resp.StatusCode == HttpStatusCode.ServiceUnavailable ||
                        resp.StatusCode == HttpStatusCode.BadRequest)
                    {
                        return (false, lastError);
                    }
                }
                catch (OperationCanceledException)
                {
                    lastError = "Превышено время ожидания ответа от телефона.";
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
            LoggingService.Instance.LogApp($"Ошибка отправки сигнала старта сессии: {ex.Message}", "WARN");
        }

        return (false, lastError ?? "Мобильный сервер сопряжения (порты 18080-19081) недоступен. Убедитесь, что открыто приложение Sentinel Mobile и включён VPN.");
    }

    private async Task<List<int>> ResolvePortsForSessionActionAsync(ServerProfile server, CancellationToken cancellationToken = default)
    {
        var ports = new List<int>();
        if (server.HotspotPairingPort > 0)
        {
            ports.Add(server.HotspotPairingPort);
        }
        else
        {
            var probe = await ProbePairingServerAsync(server.Address, cancellationToken).ConfigureAwait(false);
            if (probe.Found && probe.PairingPort > 0)
            {
                ports.Add(probe.PairingPort);
            }
        }

        foreach (var p in CandidatePorts)
        {
            if (!ports.Contains(p))
            {
                ports.Add(p);
            }
        }
        return ports;
    }

    /// <summary>
    /// Sends an encrypted session stop signal to Sentinel Mobile to safely deactivate hotspot proxying inbounds.
    /// </summary>
    public async Task NotifySessionStopAsync(ServerProfile? server, int totalTimeoutMs = 2000)
    {
        if (server == null || string.IsNullOrWhiteSpace(server.Address)) return;
        if (string.IsNullOrEmpty(server.HotspotToken) || string.IsNullOrEmpty(server.HotspotKey)) return;

        try
        {
            using var overallCts = new CancellationTokenSource(Math.Max(400, totalTimeoutMs));
            var keyBytes = Convert.FromBase64String(server.HotspotKey);
            var portsToTry = server.HotspotPairingPort > 0
                ? new List<int> { server.HotspotPairingPort }.Concat(CandidatePorts.Where(p => p != server.HotspotPairingPort)).ToList()
                : CandidatePorts.ToList();

            foreach (var port in portsToTry)
            {
                if (overallCts.IsCancellationRequested) break;
                try
                {
                    var reqUri = $"http://{server.Address}:{port}/hotspot/session/stop";
                    var stopPayload = new
                    {
                        client = "Sentinel Desktop Windows",
                        timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        nonce = HotspotCrypto.GenerateNonce()
                    };

                    var plainJson = JsonSerializer.Serialize(stopPayload);
                    var encryptedPayload = HotspotCrypto.Encrypt(plainJson, keyBytes);

                    var bodyObj = new
                    {
                        token = server.HotspotToken,
                        encryptedPayload = encryptedPayload
                    };

                    var reqContent = new StringContent(JsonSerializer.Serialize(bodyObj), Encoding.UTF8, "application/json");
                    using var req = new HttpRequestMessage(HttpMethod.Post, reqUri) { Content = reqContent };
                    req.Headers.Add("Authorization", $"Bearer {server.HotspotToken}");

                    using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(overallCts.Token);
                    reqCts.CancelAfter(TimeSpan.FromMilliseconds(900));
                    var resp = await _httpClient.SendAsync(req, reqCts.Token);
                    if (resp.IsSuccessStatusCode)
                    {
                        LoggingService.Instance.LogApp($"Защищенная сессия Hotspot остановлена на телефоне ({server.Address})");
                        break;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private static async Task<bool> TestTcpPortAsync(string ip, int port, int timeoutMs = 800, CancellationToken cancellationToken = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);
            using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            socket.NoDelay = true;
            await socket.ConnectAsync(ip, port, cts.Token).ConfigureAwait(false);
            return socket.Connected;
        }
        catch
        {
            return false;
        }
    }
}
