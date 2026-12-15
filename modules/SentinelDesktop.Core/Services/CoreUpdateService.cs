using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public class CoreUpdateService
{
    private static readonly Lazy<CoreUpdateService> _lazy = new(() => new CoreUpdateService());
    public static CoreUpdateService Instance => _lazy.Value;

    public event Action<string>? CoreInstalled;

    private readonly HttpClient _httpClient;
    private readonly Dictionary<string, (DateTime CachedAt, List<GithubReleaseInfo> Releases)> _releasesCache = new();

    public static readonly Dictionary<string, (string Repo, string DisplayName, string ExeName)> Repositories = new()
    {
        { "singbox", ("SagerNet/sing-box", "Sing-box Core", "sing-box.exe") },
        { "xray", ("XTLS/Xray-core", "Xray-core", "xray.exe") },
        { "sentinel_core", ("blackalex1/sentinel-core", "Sentinel FFI Engine", "libsentinel-core-windows-amd64.dll") },
        { "geodata", ("Loyalsoldier/v2ray-rules-dat", "Базы GeoIP & GeoSite (.dat)", "geosite.dat") }
    };

    private CoreUpdateService()
    {
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "SentinelDesktop-Updater");
        _httpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github.v3+json");
    }

    public bool LastInstallRequiresRestart { get; private set; }

    public string GetBinariesDirectory()
    {
        var binDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "binaries");
        Directory.CreateDirectory(binDir);
        return binDir;
    }

    /// <summary>
    /// Applies any staged *.pending_update files in binaries/ and base directory before native DLLs are loaded.
    /// </summary>
    public static void ApplyPendingUpdates()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var binDir = Path.Combine(baseDir, "binaries");

        foreach (var dir in new[] { binDir, baseDir })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var pendingFile in Directory.GetFiles(dir, "*.pending_update", SearchOption.TopDirectoryOnly))
                {
                    var targetPath = pendingFile.Substring(0, pendingFile.Length - ".pending_update".Length);
                    if (string.IsNullOrWhiteSpace(targetPath)) continue;

                    try
                    {
                        File.Move(pendingFile, targetPath, overwrite: true);
                        LoggingService.Instance.LogApp($"Применено отложенное обновление компонента: {Path.GetFileName(targetPath)}");
                    }
                    catch (Exception ex)
                    {
                        LoggingService.Instance.LogApp($"Не удалось применить отложенное обновление {Path.GetFileName(targetPath)}: {ex.Message}", "WARN");
                    }
                }
            }
            catch { }
        }
    }

    public void InvalidateCache()
    {
        _releasesCache.Clear();
        SentinelCoreNative.InvalidateReleaseCache();
    }

    private static string ToCoreTarget(string coreKey) => coreKey.ToLowerInvariant() switch
    {
        "singbox" or "sing-box" => "sing-box",
        "xray" or "xray-core" => "xray",
        "hysteria" or "hysteria2" => "hysteria2",
        "sentinel_core" or "sentinel-core" => "sentinel-core",
        _ => coreKey.ToLowerInvariant()
    };

    public string DetectInstalledVersion(string coreKey)
    {
        try
        {
            var binDir = GetBinariesDirectory();
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var nativeAvailable = SentinelCoreNative.IsAvailable();

            if (coreKey == "geodata")
            {
                foreach (var dir in new[] { binDir, baseDir })
                {
                    bool hasGeoFiles = false;
                    if (nativeAvailable)
                    {
                        var statusJson = SentinelCoreNative.GetGeoFilesStatus(JsonSerializer.Serialize(new { binDir = dir }));
                        if (!string.IsNullOrWhiteSpace(statusJson))
                        {
                            using var doc = JsonDocument.Parse(statusJson);
                            var root = doc.RootElement;
                            bool hasGeosite = root.TryGetProperty("geosite.dat", out var gs) &&
                                              gs.TryGetProperty("exists", out var gse) && gse.ValueKind == JsonValueKind.True;
                            bool hasGeoip = root.TryGetProperty("geoip.dat", out var gi) &&
                                            gi.TryGetProperty("exists", out var gie) && gie.ValueKind == JsonValueKind.True;
                            hasGeoFiles = hasGeosite && hasGeoip;
                        }
                    }

                    var geositePath = Path.Combine(dir, "geosite.dat");
                    var geoipPath = Path.Combine(dir, "geoip.dat");
                    if (!hasGeoFiles)
                    {
                        hasGeoFiles = File.Exists(geositePath) && File.Exists(geoipPath);
                    }

                    if (hasGeoFiles)
                    {
                        return File.Exists(geositePath)
                            ? "v." + File.GetLastWriteTime(geositePath).ToString("yyyy.MM.dd")
                            : "Установлено";
                    }
                }
                return "Не установлено";
            }

            if (coreKey == "sentinel_core")
            {
                var dllExists = File.Exists(Path.Combine(binDir, "libsentinel-core-windows-amd64.dll")) ||
                                File.Exists(Path.Combine(binDir, "libsentinel-core.dll")) ||
                                File.Exists(Path.Combine(binDir, "sentinel-core.dll")) ||
                                File.Exists(Path.Combine(baseDir, "libsentinel-core-windows-amd64.dll")) ||
                                File.Exists(Path.Combine(baseDir, "libsentinel-core.dll")) ||
                                File.Exists(Path.Combine(baseDir, "sentinel-core.dll"));

                var raw = SentinelCoreNative.GetVersion();
                if (!dllExists || string.IsNullOrWhiteSpace(raw) || raw.Equals("dev", StringComparison.OrdinalIgnoreCase) || raw.Contains("Не установлено", StringComparison.OrdinalIgnoreCase))
                {
                    return "Не установлено";
                }

                var trimmed = raw.Trim();
                return trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? trimmed : "v" + trimmed;
            }

            var exeName = Repositories.TryGetValue(coreKey, out var repo) ? repo.ExeName : "sing-box.exe";
            var targetPath = ResolveCoreExePath(coreKey, exeName, binDir, baseDir);
            if (targetPath == null)
            {
                return "Не установлено";
            }

            if (nativeAvailable)
            {
                var version = SentinelCoreNative.GetCoreVersion(ToCoreTarget(coreKey), targetPath);
                if (!string.IsNullOrWhiteSpace(version) &&
                    !version.Equals("Not Installed", StringComparison.OrdinalIgnoreCase) &&
                    !version.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                {
                    return version;
                }
            }

            return DetectCoreVersionDirect(coreKey, targetPath);
        }
        catch
        {
            return "Установлено";
        }
    }

    private static string? ResolveCoreExePath(string coreKey, string exeName, string binDir, string baseDir)
    {
        var candidates = new List<string>
        {
            Path.Combine(binDir, exeName),
            Path.Combine(baseDir, exeName)
        };
        if (coreKey == "xray")
        {
            candidates.Add(Path.Combine(binDir, "wxray.exe"));
            candidates.Add(Path.Combine(baseDir, "wxray.exe"));
        }
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string DetectCoreVersionDirect(string coreKey, string exePath)
    {
        var argSets = coreKey == "xray"
            ? new[] { "version", "-version" }
            : new[] { "version" };

        foreach (var args in argSets)
        {
            try
            {
                using var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = args,
                        WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };
                if (!proc.Start()) continue;
                var stdout = proc.StandardOutput.ReadToEnd();
                var stderr = proc.StandardError.ReadToEnd();
                if (!proc.WaitForExit(3000))
                {
                    try { proc.Kill(true); } catch { }
                    continue;
                }
                var combined = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout + "\n" + stderr;
                var match = Regex.Match(combined, @"(?:version[:\s]+|sing-box\s+version\s+|Xray\s+)v?(\d+\.\d+(?:\.\d+)*(?:-[a-zA-Z0-9.]+)?)", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    return "v" + match.Groups[1].Value;
                }
            }
            catch { }
        }
        return "Установлено";
    }

    public async Task<List<GithubReleaseInfo>> FetchReleasesAsync(string coreKey, bool includePrereleases, bool forceRefresh = false)
    {
        if (!Repositories.TryGetValue(coreKey, out var meta))
        {
            throw new ArgumentException("Неизвестный тип ядра: " + coreKey);
        }

        var cacheKey = $"{coreKey}_{includePrereleases}";
        if (!forceRefresh && _releasesCache.TryGetValue(cacheKey, out var cached) &&
            DateTime.UtcNow - cached.CachedAt < TimeSpan.FromMinutes(20))
        {
            return cached.Releases;
        }

        Exception? lastError = null;

        // 1. Try native sentinel-core FFI release fetcher when DLL is present
        if (coreKey != "geodata" && SentinelCoreNative.IsAvailable())
        {
            try
            {
                var reqJson = JsonSerializer.Serialize(new
                {
                    target = ToCoreTarget(coreKey),
                    channel = includePrereleases ? "beta" : "stable",
                    includePrerelease = includePrereleases,
                    limit = 30,
                    force = forceRefresh
                });

                var respJson = await Task.Run(() => SentinelCoreNative.ListReleases(reqJson));
                var mapped = ParseNativeReleasesJson(respJson, includePrereleases);
                if (mapped.Count > 0)
                {
                    _releasesCache[cacheKey] = (DateTime.UtcNow, mapped);
                    return mapped;
                }
            }
            catch (Exception ex)
            {
                lastError = ex;
                LoggingService.Instance.LogApp($"[Updater] Native ListReleases ({coreKey}) не удался, переход на HTTP fallback: {ex.Message}", "WARN");
            }
        }

        // 2. Direct GitHub REST API (works standalone without sentinel-core.dll and for geodata)
        try
        {
            var restReleases = await FetchGithubRestReleasesAsync(meta.Repo, includePrereleases);
            if (restReleases.Count > 0)
            {
                _releasesCache[cacheKey] = (DateTime.UtcNow, restReleases);
                return restReleases;
            }
        }
        catch (Exception ex)
        {
            lastError = ex;
            LoggingService.Instance.LogApp($"[Updater] GitHub REST API ({meta.Repo}) недоступен: {ex.Message}", "WARN");
        }

        // 3. GitHub Atom feed fallback (avoids REST API rate limits)
        try
        {
            var atomUrl = $"https://github.com/{meta.Repo}/releases.atom";
            var atomXml = await _httpClient.GetStringAsync(atomUrl);
            var atomReleases = ParseAtomReleasesXml(coreKey, meta.Repo, atomXml, includePrereleases);
            if (atomReleases.Count > 0)
            {
                _releasesCache[cacheKey] = (DateTime.UtcNow, atomReleases);
                return atomReleases;
            }
        }
        catch (Exception ex)
        {
            lastError = ex;
            LoggingService.Instance.LogApp($"[Updater] GitHub Atom feed ({meta.Repo}) недоступен: {ex.Message}", "WARN");
        }

        if (_releasesCache.TryGetValue(cacheKey, out var fallbackCache))
        {
            return fallbackCache.Releases;
        }

        if (lastError != null)
        {
            throw lastError;
        }

        return new List<GithubReleaseInfo>();
    }

    public static List<GithubReleaseInfo> ParseNativeReleasesJson(string respJson, bool includePrereleases)
    {
        if (string.IsNullOrWhiteSpace(respJson))
        {
            return new List<GithubReleaseInfo>();
        }

        List<CoreReleaseDto> entries;
        using (var doc = JsonDocument.Parse(respJson))
        {
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("success", out var succProp) && succProp.ValueKind == JsonValueKind.False)
                {
                    var errMsg = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : "unknown native error";
                    throw new InvalidOperationException($"SentinelListReleases error: {errMsg}");
                }

                if (root.TryGetProperty("releases", out var relProp) && relProp.ValueKind == JsonValueKind.Array)
                {
                    entries = JsonSerializer.Deserialize<List<CoreReleaseDto>>(relProp.GetRawText()) ?? new List<CoreReleaseDto>();
                }
                else
                {
                    entries = new List<CoreReleaseDto>();
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                entries = JsonSerializer.Deserialize<List<CoreReleaseDto>>(respJson) ?? new List<CoreReleaseDto>();
            }
            else
            {
                entries = new List<CoreReleaseDto>();
            }
        }

        var mapped = new List<GithubReleaseInfo>(entries.Count);
        foreach (var entry in entries)
        {
            bool isPre = entry.IsPrerelease || entry.Prerelease;
            if (!includePrereleases && isPre) continue;

            DateTime? pubDate = DateTime.TryParse(entry.PublishedAt, out var dt) ? dt : null;
            var assets = (entry.Assets ?? new List<CoreAssetDto>())
                .Select(a => new GithubAsset
                {
                    Name = a.Name ?? string.Empty,
                    DownloadUrl = a.DownloadUrl ?? string.Empty,
                    Size = a.Size,
                    Digest = string.IsNullOrWhiteSpace(a.Sha256) ? string.Empty : $"sha256:{a.Sha256}"
                })
                .ToList();

            if (assets.Count == 0 && !string.IsNullOrWhiteSpace(entry.DownloadUrl))
            {
                assets.Add(new GithubAsset
                {
                    Name = Path.GetFileName(entry.DownloadUrl.Split('?', 2)[0]),
                    DownloadUrl = entry.DownloadUrl
                });
            }

            mapped.Add(new GithubReleaseInfo
            {
                TagName = entry.Tag ?? string.Empty,
                Name = entry.Name ?? string.Empty,
                Body = entry.Body ?? string.Empty,
                IsPrerelease = isPre,
                PublishedAt = pubDate,
                HtmlUrl = entry.HtmlUrl ?? string.Empty,
                Assets = assets
            });
        }

        return mapped;
    }

    private async Task<List<GithubReleaseInfo>> FetchGithubRestReleasesAsync(string repo, bool includePrereleases)
    {
        var url = $"https://api.github.com/repos/{repo}/releases?per_page=30";
        var response = await _httpClient.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"GitHub API вернул статус {(int)response.StatusCode}: {response.ReasonPhrase}");
        }

        var json = await response.Content.ReadAsStringAsync();
        var allReleases = JsonSerializer.Deserialize<List<GithubReleaseInfo>>(json) ?? new List<GithubReleaseInfo>();
        var filtered = allReleases.FindAll(r => !r.IsDraft && (includePrereleases || !r.IsPrerelease));

        if (!includePrereleases && filtered.Count == 0 && allReleases.Count > 0)
        {
            try
            {
                var latestResp = await _httpClient.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
                if (latestResp.IsSuccessStatusCode)
                {
                    var latestJson = await latestResp.Content.ReadAsStringAsync();
                    var latest = JsonSerializer.Deserialize<GithubReleaseInfo>(latestJson);
                    if (latest != null && !latest.IsDraft && !latest.IsPrerelease && !string.IsNullOrWhiteSpace(latest.TagName))
                    {
                        filtered.Add(latest);
                    }
                }
            }
            catch { }
        }

        return filtered;
    }

    public static List<GithubReleaseInfo> ParseAtomReleasesXml(string coreKey, string repo, string atomXml, bool includePrereleases)
    {
        if (string.IsNullOrWhiteSpace(atomXml)) return new List<GithubReleaseInfo>();

        var doc = XDocument.Parse(atomXml);
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var result = new List<GithubReleaseInfo>();

        foreach (var entry in doc.Descendants(atom + "entry"))
        {
            var href = entry.Elements(atom + "link")
                .Select(l => (string?)l.Attribute("href"))
                .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)) ?? string.Empty;

            var rawTag = string.Empty;
            var tagMarker = "/releases/tag/";
            var idx = href.IndexOf(tagMarker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                rawTag = Uri.UnescapeDataString(href.Substring(idx + tagMarker.Length).TrimEnd('/'));
            }
            if (string.IsNullOrWhiteSpace(rawTag))
            {
                var idVal = (string?)entry.Element(atom + "id") ?? string.Empty;
                var slash = idVal.LastIndexOf('/');
                if (slash >= 0 && slash + 1 < idVal.Length)
                {
                    rawTag = idVal.Substring(slash + 1);
                }
            }
            if (string.IsNullOrWhiteSpace(rawTag)) continue;

            var title = ((string?)entry.Element(atom + "title"))?.Trim();
            var updatedStr = (string?)entry.Element(atom + "updated");
            DateTime? updatedAt = DateTime.TryParse(updatedStr, out var dt) ? dt : null;

            bool isPre = Regex.IsMatch(rawTag, @"(?:alpha|beta|rc|pre|dev|nightly)", RegexOptions.IgnoreCase);
            if (!includePrereleases && isPre) continue;

            var assets = BuildSyntheticReleaseAssets(coreKey, repo, rawTag);
            result.Add(new GithubReleaseInfo
            {
                TagName = rawTag,
                Name = string.IsNullOrWhiteSpace(title) ? rawTag : title!,
                IsPrerelease = isPre,
                PublishedAt = updatedAt,
                HtmlUrl = string.IsNullOrWhiteSpace(href) ? $"https://github.com/{repo}/releases/tag/{rawTag}" : href,
                Assets = assets
            });
        }

        return result;
    }

    private static List<GithubAsset> BuildSyntheticReleaseAssets(string coreKey, string repo, string rawTag)
    {
        var baseUrl = $"https://github.com/{repo}/releases/download/{rawTag}";
        var cleanTag = rawTag.TrimStart('v', 'V');

        return coreKey.ToLowerInvariant() switch
        {
            "singbox" => new List<GithubAsset>
            {
                new() { Name = $"sing-box-{cleanTag}-windows-amd64.zip", DownloadUrl = $"{baseUrl}/sing-box-{cleanTag}-windows-amd64.zip" }
            },
            "xray" => new List<GithubAsset>
            {
                new() { Name = "Xray-windows-64.zip", DownloadUrl = $"{baseUrl}/Xray-windows-64.zip" },
                new() { Name = "Xray-windows-64.zip.dgst", DownloadUrl = $"{baseUrl}/Xray-windows-64.zip.dgst" }
            },
            "sentinel_core" => new List<GithubAsset>
            {
                new() { Name = "libsentinel-core-windows-amd64.dll", DownloadUrl = $"{baseUrl}/libsentinel-core-windows-amd64.dll" },
                new() { Name = "sentinel-core-windows-amd64.dll", DownloadUrl = $"{baseUrl}/sentinel-core-windows-amd64.dll" },
                new() { Name = "checksums.txt", DownloadUrl = $"{baseUrl}/checksums.txt" }
            },
            "geodata" => new List<GithubAsset>
            {
                new() { Name = "geosite.dat", DownloadUrl = $"{baseUrl}/geosite.dat" },
                new() { Name = "geosite.dat.sha256sum", DownloadUrl = $"{baseUrl}/geosite.dat.sha256sum" },
                new() { Name = "geoip.dat", DownloadUrl = $"{baseUrl}/geoip.dat" },
                new() { Name = "geoip.dat.sha256sum", DownloadUrl = $"{baseUrl}/geoip.dat.sha256sum" }
            },
            _ => new List<GithubAsset>()
        };
    }

    public GithubAsset? FindWindowsAsset(List<GithubAsset> assets, string coreKey)
    {
        if (assets.Count == 0) return null;

        var norm = coreKey.ToLowerInvariant();

        if (norm == "geodata")
        {
            return assets.Find(a => a.Name.Equals("geosite.dat", StringComparison.OrdinalIgnoreCase)) ??
                   assets.Find(a => a.Name.Equals("geoip.dat", StringComparison.OrdinalIgnoreCase)) ??
                   assets.Find(a => a.Name.Equals("rules.zip", StringComparison.OrdinalIgnoreCase));
        }

        if (norm == "sentinel_core")
        {
            var exactDll = assets.Find(a => a.Name.Equals("libsentinel-core-windows-amd64.dll", StringComparison.OrdinalIgnoreCase));
            if (exactDll != null) return exactDll;

            foreach (var a in assets)
            {
                var n = a.Name.ToLowerInvariant();
                if ((n.Contains("windows") || n.Contains("win")) && (n.Contains("amd64") || n.Contains("x86_64") || n.Contains("64")) &&
                    (n.EndsWith(".dll") || n.EndsWith(".zip")))
                    return a;
            }
            foreach (var a in assets)
            {
                if (a.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return a;
            }
        }
        else if (norm == "xray")
        {
            foreach (var a in assets)
            {
                var n = a.Name.ToLowerInvariant();
                if (n.Contains("windows") && (n.Contains("64") || n.Contains("amd64") || n.Contains("x86_64")) && n.EndsWith(".zip"))
                    return a;
            }
        }
        else if (norm == "singbox")
        {
            foreach (var a in assets)
            {
                var n = a.Name.ToLowerInvariant();
                if (n.Contains("windows") && (n.Contains("amd64") || n.Contains("x86_64") || n.Contains("64")) &&
                    !n.Contains("legacy") && (n.EndsWith(".zip") || n.EndsWith(".tar.gz")))
                    return a;
            }
        }

        return assets.FirstOrDefault();
    }

    public async Task<string> DownloadAndInstallAssetAsync(
        GithubAsset asset,
        string coreKey,
        IProgress<(double Progress, string Status)> progress,
        List<GithubAsset>? allReleaseAssets = null,
        string? versionTag = null)
    {
        progress.Report((0.05, "Подготовка sentinel-core загрузчика..."));

        if (VpnCoreService.Instance.IsRunning)
        {
            progress.Report((0.08, "Остановка активного туннеля ядра..."));
            await VpnCoreService.Instance.StopAsync();
        }

        var binDir = GetBinariesDirectory();
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var useNative = SentinelCoreNative.IsAvailable() &&
                        !(coreKey == "sentinel_core" &&
                          !asset.Name.Equals("libsentinel-core-windows-amd64.dll", StringComparison.OrdinalIgnoreCase));

        if (!useNative)
        {
            return await DownloadAndInstallDirectAsync(asset, coreKey, binDir, baseDir, progress, allReleaseAssets);
        }

        if (coreKey == "geodata")
        {
            progress.Report((0.15, "Загрузка и проверка SHA-256 geoip.dat и geosite.dat через sentinel-core..."));
            var assets = allReleaseAssets ?? new List<GithubAsset>();
            var geositeAsset = assets.Find(a => a.Name.Equals("geosite.dat", StringComparison.OrdinalIgnoreCase))
                               ?? (asset.Name.Equals("geosite.dat", StringComparison.OrdinalIgnoreCase) ? asset : null);
            var geoipAsset = assets.Find(a => a.Name.Equals("geoip.dat", StringComparison.OrdinalIgnoreCase))
                             ?? (asset.Name.Equals("geoip.dat", StringComparison.OrdinalIgnoreCase) ? asset : null);

            var geoReq = JsonSerializer.Serialize(new
            {
                binDir,
                geoipUrl = geoipAsset?.DownloadUrl ?? string.Empty,
                geositeUrl = geositeAsset?.DownloadUrl ?? string.Empty
            });

            var geoJson = await Task.Run(() => SentinelCoreNative.DownloadGeoFiles(geoReq));
            using var geoDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(geoJson) ? "{}" : geoJson);
            var geoRoot = geoDoc.RootElement;
            bool ok = geoRoot.TryGetProperty("success", out var gOk) && gOk.ValueKind == JsonValueKind.True;
            if (!ok)
            {
                var errMsg = "Ошибка загрузки GeoIP/GeoSite";
                if (geoRoot.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array && errs.GetArrayLength() > 0)
                {
                    errMsg = string.Join("; ", errs.EnumerateArray().Select(e => e.GetString()));
                }
                throw new InvalidOperationException(errMsg);
            }

            LastInstallRequiresRestart = false;
            progress.Report((1.0, "Базы GeoIP & GeoSite успешно обновлены и проверены!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} успешно обновлен через sentinel-core ({asset.Name}).");
            CoreInstalled?.Invoke(coreKey);
            return Path.Combine(binDir, "geosite.dat");
        }

        var target = ToCoreTarget(coreKey);
        var shaHex = string.Empty;
        if (!string.IsNullOrWhiteSpace(asset.Digest))
        {
            shaHex = asset.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                ? asset.Digest.Substring("sha256:".Length).Trim()
                : asset.Digest.Trim();
        }

        var reqPayload = JsonSerializer.Serialize(new
        {
            target,
            binDir,
            version = versionTag ?? string.Empty,
            downloadUrl = asset.DownloadUrl,
            sha256 = shaHex,
            taskKey = target
        });

        using var cts = new System.Threading.CancellationTokenSource();
        var pollTask = PollProgressAsync(target, progress, cts.Token);

        string resJson;
        try
        {
            resJson = await Task.Run(() => SentinelCoreNative.DownloadCoreArtifact(reqPayload));
        }
        finally
        {
            cts.Cancel();
            try { await pollTask; } catch { }
        }

        using var resDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(resJson) ? "{}" : resJson);
        var resRoot = resDoc.RootElement;
        bool success = resRoot.TryGetProperty("success", out var sProp) && sProp.ValueKind == JsonValueKind.True;
        if (!success)
        {
            var err = resRoot.TryGetProperty("error", out var eProp) ? eProp.GetString() : "Не удалось установить компонент";
            LoggingService.Instance.LogApp($"Ошибка установки {coreKey}: {err}", "CRITICAL");
            throw new InvalidOperationException(err);
        }

        bool restartRequired = resRoot.TryGetProperty("restart_required", out var rProp) && rProp.ValueKind == JsonValueKind.True;
        var outPath = resRoot.TryGetProperty("libPath", out var lProp) && !string.IsNullOrWhiteSpace(lProp.GetString())
            ? lProp.GetString()!
            : (resRoot.TryGetProperty("binPath", out var bProp) && !string.IsNullOrWhiteSpace(bProp.GetString())
                ? bProp.GetString()!
                : Path.Combine(binDir, Repositories[coreKey].ExeName));

        LastInstallRequiresRestart = restartRequired;
        if (restartRequired)
        {
            progress.Report((1.0, "Файл занят процессом — обновление отложено до перезапуска!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} загружен в .pending_update и будет применён при следующем запуске Sentinel Desktop.", "WARN");
        }
        else
        {
            if (coreKey == "sentinel_core")
            {
                CleanupLegacySentinelCoreDuplicates(binDir, baseDir);
            }
            progress.Report((1.0, "Компоненты успешно установлены и готовы к работе!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} успешно обновлен через sentinel-core: {asset.Name}");
        }

        CoreInstalled?.Invoke(coreKey);
        return outPath;
    }

    private async Task<string> DownloadAndInstallDirectAsync(
        GithubAsset asset,
        string coreKey,
        string binDir,
        string baseDir,
        IProgress<(double Progress, string Status)> progress,
        List<GithubAsset>? allReleaseAssets)
    {
        var assets = allReleaseAssets ?? new List<GithubAsset>();
        if (coreKey == "geodata")
        {
            var geositeAsset = assets.Find(a => a.Name.Equals("geosite.dat", StringComparison.OrdinalIgnoreCase))
                               ?? (asset.Name.Equals("geosite.dat", StringComparison.OrdinalIgnoreCase) ? asset : null);
            var geoipAsset = assets.Find(a => a.Name.Equals("geoip.dat", StringComparison.OrdinalIgnoreCase))
                             ?? (asset.Name.Equals("geoip.dat", StringComparison.OrdinalIgnoreCase) ? asset : null);

            if (geositeAsset == null && geoipAsset == null)
            {
                throw new InvalidOperationException("Файлы geoip.dat / geosite.dat не найдены в выбранном релизе.");
            }

            bool restartReq = false;
            if (geositeAsset != null)
            {
                var tmpGeosite = await DownloadAndVerifyTempFileAsync(geositeAsset, assets, progress, 0.1, 0.48, "geosite.dat");
                try
                {
                    if (InstallOrStageFile(tmpGeosite, Path.Combine(binDir, "geosite.dat"))) restartReq = true;
                }
                finally
                {
                    try { File.Delete(tmpGeosite); } catch { }
                }
            }

            if (geoipAsset != null)
            {
                var tmpGeoip = await DownloadAndVerifyTempFileAsync(geoipAsset, assets, progress, 0.5, 0.9, "geoip.dat");
                try
                {
                    if (InstallOrStageFile(tmpGeoip, Path.Combine(binDir, "geoip.dat"))) restartReq = true;
                }
                finally
                {
                    try { File.Delete(tmpGeoip); } catch { }
                }
            }

            LastInstallRequiresRestart = restartReq;
            progress.Report((1.0, "Базы GeoIP & GeoSite успешно обновлены и проверены!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} успешно обновлен через прямой загрузчик.");
            CoreInstalled?.Invoke(coreKey);
            return Path.Combine(binDir, "geosite.dat");
        }

        var tmpFile = await DownloadAndVerifyTempFileAsync(asset, assets, progress, 0.1, 0.85, asset.Name);
        bool stagedRestart = false;
        var expectedName = Repositories[coreKey].ExeName;
        var destPath = Path.Combine(binDir, expectedName);

        try
        {
            progress.Report((0.9, "Распаковка и установка компонента..."));
            if (asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                asset.Name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            {
                var tempExtract = Path.Combine(Path.GetTempPath(), $"sentinel_ext_{Guid.NewGuid():N}");
                Directory.CreateDirectory(tempExtract);
                try
                {
                    if (asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        ExtractZipSafe(tmpFile, tempExtract);
                    }
                    else
                    {
                        await ExtractTarGzSafeAsync(tmpFile, tempExtract);
                    }

                    var extractedFiles = Directory.GetFiles(tempExtract, "*", SearchOption.AllDirectories);
                    bool installedPrimary = false;
                    foreach (var file in extractedFiles)
                    {
                        var fName = Path.GetFileName(file);
                        if (fName.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
                        {
                            if (InstallOrStageFile(file, destPath)) stagedRestart = true;
                            installedPrimary = true;
                        }
                        else if (fName.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) ||
                                 fName.Equals("wintun.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            if (InstallOrStageFile(file, Path.Combine(binDir, fName))) stagedRestart = true;
                        }
                    }

                    if (!installedPrimary)
                    {
                        var fallbackExe = extractedFiles.FirstOrDefault(f =>
                            f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
                        if (fallbackExe == null)
                        {
                            throw new InvalidOperationException($"В архиве {asset.Name} не найден исполняемый файл {expectedName}.");
                        }
                        if (InstallOrStageFile(fallbackExe, destPath)) stagedRestart = true;
                    }
                }
                finally
                {
                    try { Directory.Delete(tempExtract, true); } catch { }
                }
            }
            else
            {
                if (InstallOrStageFile(tmpFile, destPath)) stagedRestart = true;
            }
        }
        finally
        {
            try { File.Delete(tmpFile); } catch { }
        }

        LastInstallRequiresRestart = stagedRestart;
        if (stagedRestart)
        {
            progress.Report((1.0, "Файл занят процессом — обновление отложено до перезапуска!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} загружен в .pending_update и будет применён при следующем запуске Sentinel Desktop.", "WARN");
        }
        else
        {
            if (coreKey == "sentinel_core")
            {
                CleanupLegacySentinelCoreDuplicates(binDir, baseDir);
            }
            progress.Report((1.0, "Компоненты успешно установлены и готовы к работе!"));
            LoggingService.Instance.LogApp($"Компонент {coreKey} успешно установлен напрямую: {asset.Name}");
        }

        CoreInstalled?.Invoke(coreKey);
        return destPath;
    }

    private async Task<string> DownloadAndVerifyTempFileAsync(
        GithubAsset asset,
        List<GithubAsset> allAssets,
        IProgress<(double Progress, string Status)> progress,
        double startProgress,
        double endProgress,
        string label)
    {
        if (string.IsNullOrWhiteSpace(asset.DownloadUrl))
        {
            throw new InvalidOperationException($"Отсутствует URL загрузки для {label}.");
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"sentinel_dl_{Guid.NewGuid():N}.tmp");
        progress.Report((startProgress, $"Загрузка {label}..."));

        try
        {
            using (var resp = await _httpClient.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                var totalBytes = resp.Content.Headers.ContentLength ?? asset.Size;
                await using var netStream = await resp.Content.ReadAsStreamAsync();
                await using var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                var buffer = new byte[81920];
                long readTotal = 0;
                int bytesRead;
                while ((bytesRead = await netStream.ReadAsync(buffer)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, bytesRead));
                    readTotal += bytesRead;
                    if (totalBytes > 0)
                    {
                        var frac = Math.Clamp((double)readTotal / totalBytes, 0.0, 1.0);
                        var pct = startProgress + (endProgress - startProgress) * frac;
                        progress.Report((pct, $"Загрузка {label}: {readTotal / (1024.0 * 1024.0):F1} / {totalBytes / (1024.0 * 1024.0):F1} МБ"));
                    }
                }
            }

            progress.Report((endProgress, $"Проверка SHA-256 для {label}..."));
            var expectedHash = await TryFetchExpectedChecksumAsync(_httpClient, asset, allAssets);
            if (string.IsNullOrEmpty(expectedHash))
            {
                expectedHash = await TryProbeReleaseChecksumsByUrlAsync(asset);
            }
            if (string.IsNullOrEmpty(expectedHash))
            {
                throw new CryptographicException($"Контрольная сумма SHA-256 для {asset.Name} не найдена в релизе GitHub. Установка отклонена.");
            }

            var actualHash = await ComputeFileSha256Async(tempFile);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException($"Не совпадает SHA-256 для {asset.Name}! Ожидался {expectedHash}, получен {actualHash}.");
            }

            return tempFile;
        }
        catch
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            throw;
        }
    }

    private async Task<string?> TryProbeReleaseChecksumsByUrlAsync(GithubAsset targetAsset)
    {
        try
        {
            var url = targetAsset.DownloadUrl.Split('?', 2)[0];
            var lastSlash = url.LastIndexOf('/');
            if (lastSlash <= 0) return null;
            var baseDir = url.Substring(0, lastSlash);

            var singleCandidates = new[]
            {
                url + ".dgst",
                url + ".sha256sum",
                url + ".sha256"
            };
            foreach (var cand in singleCandidates)
            {
                try
                {
                    var text = await _httpClient.GetStringAsync(cand);
                    var parsed = ParseChecksum(text, targetAsset.Name, isSingleTargetFile: true);
                    if (!string.IsNullOrEmpty(parsed)) return parsed;
                }
                catch { }
            }

            var multiCandidates = new[]
            {
                baseDir + "/checksums.txt",
                baseDir + "/SHA256SUMS.txt",
                baseDir + "/sha256sums.txt"
            };
            foreach (var cand in multiCandidates)
            {
                try
                {
                    var text = await _httpClient.GetStringAsync(cand);
                    var parsed = ParseChecksum(text, targetAsset.Name, isSingleTargetFile: false);
                    if (!string.IsNullOrEmpty(parsed)) return parsed;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static bool InstallOrStageFile(string sourcePath, string destPath)
    {
        try
        {
            File.Copy(sourcePath, destPath, overwrite: true);
            return false;
        }
        catch (IOException)
        {
            File.Copy(sourcePath, destPath + ".pending_update", overwrite: true);
            return true;
        }
    }

    private static void ExtractZipSafe(string zipPath, string destinationDir)
    {
        var fullRoot = Path.GetFullPath(destinationDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var destPath = Path.GetFullPath(Path.Combine(fullRoot, entry.FullName));
            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Обнаружен небезопасный путь в архиве: {entry.FullName}");
            }
            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);
            entry.ExtractToFile(destPath, overwrite: true);
        }
    }

    private static async Task ExtractTarGzSafeAsync(string tarGzPath, string destinationDir)
    {
        var fullRoot = Path.GetFullPath(destinationDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        await using var fs = File.OpenRead(tarGzPath);
        await using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new TarReader(gz);
        TarEntry? entry;
        while ((entry = await reader.GetNextEntryAsync()) != null)
        {
            if (entry.EntryType is TarEntryType.Directory or TarEntryType.GlobalExtendedAttributes or TarEntryType.ExtendedAttributes)
            {
                continue;
            }
            if (entry.EntryType is not TarEntryType.RegularFile and not TarEntryType.V7RegularFile)
            {
                continue;
            }
            var destPath = Path.GetFullPath(Path.Combine(fullRoot, entry.Name));
            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Обнаружен небезопасный путь в tar.gz архиве: {entry.Name}");
            }
            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);
            await entry.ExtractToFileAsync(destPath, overwrite: true);
        }
    }

    private static async Task PollProgressAsync(string taskKey, IProgress<(double Progress, string Status)> progress, System.Threading.CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var snapJson = SentinelCoreNative.GetDownloadProgress(taskKey);
                if (!string.IsNullOrWhiteSpace(snapJson))
                {
                    using var doc = JsonDocument.Parse(snapJson);
                    var root = doc.RootElement;
                    bool active = root.TryGetProperty("active", out var act) && act.ValueKind == JsonValueKind.True;
                    int pct = root.TryGetProperty("percent", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
                    string stage = root.TryGetProperty("stage", out var st) ? st.GetString() ?? "Загрузка..." : "Загрузка...";
                    string speed = root.TryGetProperty("speed", out var sp) ? sp.GetString() ?? "" : "";
                    long dl = root.TryGetProperty("downloaded_bytes", out var db) && db.ValueKind == JsonValueKind.Number ? db.GetInt64() : 0;
                    long tot = root.TryGetProperty("total_bytes", out var tb) && tb.ValueKind == JsonValueKind.Number ? tb.GetInt64() : 0;

                    if (active)
                    {
                        var detail = tot > 0
                            ? $"{stage}: {dl / (1024.0 * 1024.0):F1} / {tot / (1024.0 * 1024.0):F1} МБ ({speed})"
                            : stage;
                        progress.Report((Math.Clamp(pct / 100.0, 0.05, 0.99), detail));
                    }
                }
            }
            catch { }

            try
            {
                await Task.Delay(150, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static void CleanupLegacySentinelCoreDuplicates(string binDir, string baseDir)
    {
        var stalePaths = new[]
        {
            Path.Combine(binDir, "libsentinel-core.dll"),
            Path.Combine(binDir, "sentinel-core.dll"),
            Path.Combine(baseDir, "libsentinel-core.dll"),
            Path.Combine(baseDir, "sentinel-core.dll")
        };

        foreach (var path in stalePaths)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }

    internal static async Task<string> ComputeFileSha256Async(string filePath)
    {
        using var sha256 = SHA256.Create();
        await using var stream = File.OpenRead(filePath);
        var hashBytes = await sha256.ComputeHashAsync(stream);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    internal static async Task<string?> TryFetchExpectedChecksumAsync(
        HttpClient httpClient,
        GithubAsset targetAsset,
        List<GithubAsset> allAssets)
    {
        try
        {
            var direct = allAssets.FirstOrDefault(a =>
                a.Name.Equals(targetAsset.Name + ".dgst", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals(targetAsset.Name + ".sha256sum", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals(targetAsset.Name + ".sha256", StringComparison.OrdinalIgnoreCase));

            if (direct != null)
            {
                var content = await httpClient.GetStringAsync(direct.DownloadUrl);
                var found = ParseChecksum(content, targetAsset.Name, isSingleTargetFile: true);
                if (!string.IsNullOrEmpty(found)) return found;
            }

            var combined = allAssets.FirstOrDefault(a =>
                a.Name.Equals("checksums.txt", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals("sha256sums.txt", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals("sha256sum.txt", StringComparison.OrdinalIgnoreCase) ||
                a.Name.Equals("hashes.txt", StringComparison.OrdinalIgnoreCase) ||
                a.Name.EndsWith(".sha256sum", StringComparison.OrdinalIgnoreCase));

            if (combined != null)
            {
                var content = await httpClient.GetStringAsync(combined.DownloadUrl);
                var found = ParseChecksum(content, targetAsset.Name, isSingleTargetFile: false);
                if (!string.IsNullOrEmpty(found)) return found;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"[Security] Не удалось загрузить контрольные суммы релиза: {ex.Message}", "WARN");
        }

        if (!string.IsNullOrWhiteSpace(targetAsset.Digest))
        {
            var raw = targetAsset.Digest.Trim();
            if (raw.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                raw = raw.Substring("sha256:".Length).Trim();
            }
            if (raw.Length == 64 && IsHexString(raw))
            {
                return raw.ToLowerInvariant();
            }
        }

        return null;
    }

    internal static string? ParseChecksum(string text, string targetFileName, bool isSingleTargetFile)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (isSingleTargetFile &&
                (line.StartsWith("SHA2-256=", StringComparison.OrdinalIgnoreCase) ||
                 line.StartsWith("SHA256=", StringComparison.OrdinalIgnoreCase) ||
                 line.StartsWith("SHA-256=", StringComparison.OrdinalIgnoreCase)))
            {
                var hashCandidate = line.Substring(line.IndexOf('=') + 1).Trim().ToLowerInvariant();
                if (hashCandidate.Length >= 64 && IsHexString(hashCandidate.Substring(0, 64)))
                {
                    return hashCandidate.Substring(0, 64);
                }
            }

            var bsdMatch = Regex.Match(line, @"^(?:SHA2-256|SHA-256|SHA256)\s*\(([^)]+)\)\s*=\s*([0-9a-fA-F]{64})$");
            if (bsdMatch.Success)
            {
                var bsdPath = bsdMatch.Groups[1].Value.Replace('\\', '/').Trim();
                var bsdName = Path.GetFileName(bsdPath);
                if (bsdName.Equals(targetFileName, StringComparison.OrdinalIgnoreCase) ||
                    bsdPath.Equals(targetFileName, StringComparison.OrdinalIgnoreCase))
                {
                    return bsdMatch.Groups[2].Value.ToLowerInvariant();
                }
            }

            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                var hashCandidate = parts[0].Trim().ToLowerInvariant();
                var pathToken = parts[^1].Replace('\\', '/').Trim().TrimStart('*');
                var baseName = Path.GetFileName(pathToken);
                if (hashCandidate.Length == 64 && IsHexString(hashCandidate) &&
                    (baseName.Equals(targetFileName, StringComparison.OrdinalIgnoreCase) ||
                     pathToken.Equals(targetFileName, StringComparison.OrdinalIgnoreCase)))
                {
                    return hashCandidate;
                }
            }
        }

        if (isSingleTargetFile)
        {
            var trimmed = text.Trim();
            if (trimmed.Length == 64 && IsHexString(trimmed))
            {
                return trimmed.ToLowerInvariant();
            }
        }

        return null;
    }

    private static bool IsHexString(string str)
    {
        foreach (var c in str)
        {
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                return false;
        }
        return true;
    }

    private sealed class CoreAssetDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("download_url")]
        public string? DownloadUrl { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("sha256")]
        public string? Sha256 { get; set; }
    }

    private sealed class CoreReleaseDto
    {
        [JsonPropertyName("tag")]
        public string? Tag { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("download_url")]
        public string? DownloadUrl { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }

        [JsonPropertyName("is_prerelease")]
        public bool IsPrerelease { get; set; }

        [JsonPropertyName("published_at")]
        public string? PublishedAt { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("assets")]
        public List<CoreAssetDto>? Assets { get; set; }
    }
}
