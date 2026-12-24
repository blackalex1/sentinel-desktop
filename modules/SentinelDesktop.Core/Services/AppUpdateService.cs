using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using SentinelDesktop.Models;

namespace SentinelDesktop.Services;

public class AppUpdateService
{
    private static readonly Lazy<AppUpdateService> _instance = new(() => new AppUpdateService());
    public static AppUpdateService Instance => _instance.Value;

    public const string CurrentVersion = "0.0.6";
    private readonly HttpClient _httpClient;
    private GithubAsset? _latestExeAsset;
    private List<GithubAsset> _latestReleaseAssets = new();

    public string LatestVersion { get; private set; } = CurrentVersion;
    public string TagName { get; private set; } = $"v{CurrentVersion}";
    public bool HasUpdate { get; private set; }
    public string ReleaseNotes { get; private set; } = string.Empty;
    public string ReleaseUrl { get; private set; } = "https://github.com/blackalex1/sentinel-desktop/releases";
    public string DownloadUrl { get; private set; } = string.Empty;
    public string PublishedAt { get; private set; } = string.Empty;
    public bool IsChecking { get; private set; }
    public bool IsDownloading { get; private set; }
    public double DownloadProgress { get; private set; }
    public string StatusMessage { get; private set; } = "Проверка обновлений...";

    public event Action? UpdateStatusChanged;

    private AppUpdateService()
    {
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("User-Agent", $"Sentinel-Desktop-Client/{CurrentVersion}");
        _httpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github.v3+json");
    }

    public async Task<bool> CheckForUpdateAsync(bool force = false)
    {
        if (IsChecking) return HasUpdate;
        IsChecking = true;
        StatusMessage = "Проверка обновлений на GitHub...";
        UpdateStatusChanged?.Invoke();

        try
        {
            var url = "https://api.github.com/repos/blackalex1/sentinel-desktop/releases/latest";
            var response = await _httpClient.GetAsync(url);
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync();
                var release = JsonSerializer.Deserialize<GithubReleaseInfo>(json);
                if (release != null)
                {
                    TagName = release.TagName;
                    LatestVersion = release.TagName.TrimStart('v', 'V');
                    ReleaseNotes = release.Body ?? string.Empty;
                    ReleaseUrl = release.HtmlUrl ?? "https://github.com/blackalex1/sentinel-desktop/releases";
                    PublishedAt = release.PublishedAt?.ToString("dd.MM.yyyy") ?? string.Empty;

                    // Locate Windows EXE asset and preserve release asset list for SHA-256 verification
                    _latestExeAsset = null;
                    _latestReleaseAssets = release.Assets ?? new List<GithubAsset>();
                    DownloadUrl = string.Empty;
                    foreach (var asset in _latestReleaseAssets)
                    {
                        if (asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                            asset.Name.Contains("SentinelDesktop", StringComparison.OrdinalIgnoreCase))
                        {
                            _latestExeAsset = asset;
                            DownloadUrl = asset.DownloadUrl;
                            break;
                        }
                    }

                    var (cmpOk, _, isNewer) = SentinelCoreNative.CompareVersions(LatestVersion, CurrentVersion);
                    HasUpdate = cmpOk && isNewer;
                    StatusMessage = HasUpdate
                        ? $"Доступна новая версия v{LatestVersion}!"
                        : "Установлена актуальная версия";

                    UpdateStatusChanged?.Invoke();
                    return HasUpdate;
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"[Updater] Ошибка проверки обновлений: {ex.Message}", "WARN");
            StatusMessage = "Не удалось проверить обновления";
        }
        finally
        {
            IsChecking = false;
            UpdateStatusChanged?.Invoke();
        }

        return false;
    }

    public async Task<bool> DownloadAndInstallUpdateAsync(Action<double, string>? progressCallback = null)
    {
        if (IsDownloading || string.IsNullOrWhiteSpace(DownloadUrl)) return false;

        IsDownloading = true;
        StatusMessage = "Загрузка обновления...";
        UpdateStatusChanged?.Invoke();

        var tempExePath = string.Empty;
        var scriptPath = string.Empty;
        try
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"SentinelDesktopUpdate_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            tempExePath = Path.Combine(tempDir, "SentinelDesktop.exe");

            progressCallback?.Invoke(0.1, "Подключение к GitHub...");

            using (var resp = await _httpClient.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                var totalBytes = resp.Content.Headers.ContentLength ?? (_latestExeAsset?.Size > 0 ? _latestExeAsset.Size : 65_000_000L);
                using var stream = await resp.Content.ReadAsStreamAsync();
                using var fs = new FileStream(tempExePath, FileMode.Create, FileAccess.Write, FileShare.None);

                var buffer = new byte[81920];
                long readBytes = 0;
                int bytesRead;

                while ((bytesRead = await stream.ReadAsync(buffer)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, bytesRead));
                    readBytes += bytesRead;
                    var progress = Math.Min(0.85, (double)readBytes / totalBytes * 0.85);
                    DownloadProgress = progress;
                    progressCallback?.Invoke(progress, $"Загрузка: {progress * 100:0}% ({readBytes / (1024 * 1024)} MB)");
                }
            }

            // 1. Mandatory SHA-256 verification against release manifest / GitHub API digest
            progressCallback?.Invoke(0.88, "Проверка контрольной суммы SHA-256...");
            var targetAsset = _latestExeAsset ?? new GithubAsset
            {
                Name = Path.GetFileName(new Uri(DownloadUrl).AbsolutePath),
                DownloadUrl = DownloadUrl
            };

            var expectedHash = await CoreUpdateService.TryFetchExpectedChecksumAsync(_httpClient, targetAsset, _latestReleaseAssets);
            if (string.IsNullOrEmpty(expectedHash))
            {
                throw new CryptographicException($"Контрольная сумма SHA-256 для {targetAsset.Name} отсутствует в релизе GitHub. Обновление отклонено.");
            }

            var actualHash = await CoreUpdateService.ComputeFileSha256Async(tempExePath);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new CryptographicException($"Не совпадает SHA-256 хеш обновления! Ожидался: {expectedHash}, получен: {actualHash}.");
            }
            LoggingService.Instance.LogApp($"[Updater] SHA-256 обновления подтверждён ({actualHash}).");

            // 2. Authenticode signature verification (strict if signed or if running binary is signed)
            var currentExe = Environment.ProcessPath ??
                             Process.GetCurrentProcess().MainModule?.FileName ??
                             Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SentinelDesktop.exe");

            if (OperatingSystem.IsWindows())
            {
                progressCallback?.Invoke(0.93, "Проверка цифровой подписи Authenticode...");
                VerifyAuthenticodeSignature(tempExePath, currentExe);
            }

            // Stop active VPN core cleanly before replacing binary and exiting
            if (VpnCoreService.Instance.IsRunning)
            {
                progressCallback?.Invoke(0.95, "Остановка активного туннеля перед обновлением...");
                await VpnCoreService.Instance.StopAsync();
            }

            progressCallback?.Invoke(1.0, "Запуск процесса обновления...");

            var currentDir = Path.GetDirectoryName(currentExe) ?? AppDomain.CurrentDomain.BaseDirectory;
            var requiresElevation = !CanWriteToDirectory(currentDir) && !CoreEnvironmentService.IsAdministrator();
            scriptPath = Path.Combine(tempDir, "apply_update.bat");
            var pid = Environment.ProcessId;

            var scriptContent = $@"@echo off
setlocal enabledelayedexpansion
set ""SRC={tempExePath}""
set ""DST={currentExe}""
set ""PID={pid}""

for /l %%i in (1,1,20) do (
    tasklist /fi ""PID eq %PID%"" 2>nul | find ""%PID%"" >nul
    if errorlevel 1 goto copy_phase
    timeout /t 1 /nobreak > nul
)
taskkill /f /pid %PID% > nul 2>&1
timeout /t 1 /nobreak > nul

:copy_phase
for /l %%j in (1,1,10) do (
    copy /y ""%SRC%"" ""%DST%"" > nul 2>&1
    if not errorlevel 1 goto launch_phase
    timeout /t 1 /nobreak > nul
)
exit /b 1

:launch_phase
del ""%SRC%"" > nul 2>&1
start """" ""%DST%""
(goto) 2>nul & del ""%~f0""
exit /b 0
";
            await File.WriteAllTextAsync(scriptPath, scriptContent);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                UseShellExecute = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            if (requiresElevation)
            {
                LoggingService.Instance.LogApp($"[Updater] Каталог '{currentDir}' требует прав Администратора (Program Files) — запрос UAC...");
                psi.Verb = "runas";
            }

            Process.Start(psi);
            Environment.Exit(0);
            return true;
        }
        catch (Win32Exception winEx) when (winEx.NativeErrorCode == 1223)
        {
            CleanupTempFiles(tempExePath, scriptPath);
            const string cancelMsg = "Обновление отменено: запрос прав Администратора (UAC) отклонён пользователем.";
            LoggingService.Instance.LogApp($"[Updater] {cancelMsg}", "WARN");
            StatusMessage = cancelMsg;
            progressCallback?.Invoke(0, cancelMsg);
            return false;
        }
        catch (Exception ex)
        {
            CleanupTempFiles(tempExePath, scriptPath);
            var level = ex is CryptographicException ? "CRITICAL" : "ERROR";
            LoggingService.Instance.LogApp($"[Updater] Ошибка при установке обновления: {ex.Message}", level);
            StatusMessage = $"Ошибка обновления: {ex.Message}";
            progressCallback?.Invoke(0, StatusMessage);
            return false;
        }
        finally
        {
            IsDownloading = false;
            UpdateStatusChanged?.Invoke();
        }
    }

    private static void CleanupTempFiles(string tempExePath, string scriptPath)
    {
        try { if (!string.IsNullOrEmpty(tempExePath) && File.Exists(tempExePath)) File.Delete(tempExePath); } catch { }
        try { if (!string.IsNullOrEmpty(scriptPath) && File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
    }

    private static bool CanWriteToDirectory(string directoryPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
                return false;

            var probe = Path.Combine(directoryPath, $".sentinel_write_probe_{Guid.NewGuid():N}");
            using (File.Create(probe)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void VerifyAuthenticodeSignature(string downloadedExePath, string currentExePath)
    {
        var currentStatus = GetAuthenticodeStatus(currentExePath);
        var newStatus = GetAuthenticodeStatus(downloadedExePath);

        const uint TrustENoSignature = 0x800B0100;
        if (currentStatus == 0 && newStatus != 0)
        {
            throw new CryptographicException(
                $"Текущий исполняемый файл подписан Authenticode, но обновление не имеет доверенной подписи (0x{newStatus:X8}).");
        }

        if (newStatus != 0 && newStatus != TrustENoSignature)
        {
            throw new CryptographicException(
                $"Цифровая подпись Authenticode обновления недействительна или не является доверенной (код 0x{newStatus:X8}).");
        }

        if (newStatus == 0)
        {
            LoggingService.Instance.LogApp("[Updater] Цифровая подпись Authenticode обновления проверена и доверена.");
        }
        else
        {
            LoggingService.Instance.LogApp("[Updater] Authenticode-подпись у релиза отсутствует; целостность подтверждена по SHA-256.");
        }
    }

    private static uint GetAuthenticodeStatus(string filePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return 0x800B0100; // TRUST_E_NOSIGNATURE

        var wtdFileInfo = new WINTRUST_FILE_INFO
        {
            cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
            pcwszFilePath = Marshal.StringToCoTaskMemUni(filePath),
            hFile = IntPtr.Zero,
            pgKnownSubject = IntPtr.Zero
        };

        var fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        var winTrustDataPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_DATA>());
        var actionGuid = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2

        try
        {
            Marshal.StructureToPtr(wtdFileInfo, fileInfoPtr, false);

            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = 2, // WTD_UI_NONE
                fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                dwUnionChoice = 1, // WTD_CHOICE_FILE
                pFile = fileInfoPtr,
                dwStateAction = 1 // WTD_STATEACTION_VERIFY
            };

            Marshal.StructureToPtr(data, winTrustDataPtr, false);
            uint result = WinVerifyTrust(IntPtr.Zero, ref actionGuid, winTrustDataPtr);

            // Release state handle allocated during WTD_STATEACTION_VERIFY
            var verifiedData = Marshal.PtrToStructure<WINTRUST_DATA>(winTrustDataPtr);
            if (verifiedData.hWVTStateData != IntPtr.Zero)
            {
                verifiedData.dwStateAction = 2; // WTD_STATEACTION_CLOSE
                Marshal.StructureToPtr(verifiedData, winTrustDataPtr, false);
                WinVerifyTrust(IntPtr.Zero, ref actionGuid, winTrustDataPtr);
            }

            return result;
        }
        finally
        {
            if (wtdFileInfo.pcwszFilePath != IntPtr.Zero) Marshal.FreeCoTaskMem(wtdFileInfo.pcwszFilePath);
            Marshal.FreeHGlobal(fileInfoPtr);
            Marshal.FreeHGlobal(winTrustDataPtr);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint WinVerifyTrust(
        IntPtr hwnd,
        ref Guid pgActionID,
        IntPtr pWVTData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }
}
