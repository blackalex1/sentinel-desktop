using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SentinelDesktop.Facade;
using SentinelDesktop.Models;
using SentinelDesktop.Services;

namespace SentinelDesktop.ViewModels;

public partial class CoreCardViewModel : ObservableObject, ICoreCardScreen
{
    public string CoreKey { get; }
    public string DisplayName { get; }
    public string Subtitle { get; }
    public string Description { get; }
    public UiTone AccentTone { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInstalled))]
    [NotifyPropertyChangedFor(nameof(IsSelectedVersionInstalled))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(InstallButtonTone))]
    [NotifyPropertyChangedFor(nameof(InstallButtonIcon))]
    private string _installedVersion = "Проверка...";

    public bool IsInstalled => !string.IsNullOrWhiteSpace(InstalledVersion) &&
                              !InstalledVersion.Contains("Не установлено", StringComparison.OrdinalIgnoreCase) &&
                              !InstalledVersion.Contains("Ошибка", StringComparison.OrdinalIgnoreCase) &&
                              !InstalledVersion.Contains("Проверка", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    private ObservableCollection<GithubReleaseInfo> _availableReleases = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectedVersionInstalled))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(InstallButtonTone))]
    [NotifyPropertyChangedFor(nameof(InstallButtonIcon))]
    private GithubReleaseInfo? _selectedRelease;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    private bool _isDownloading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadPercentDisplay))]
    private double _downloadProgress;

    public string DownloadPercentDisplay => $"{(int)(DownloadProgress * 100)}%";

    [ObservableProperty]
    private string _downloadStatus = string.Empty;

    public bool IsSelectedVersionInstalled => CheckIsSelectedVersionInstalled();

    public bool CanDownload => !IsDownloading && SelectedRelease != null && !IsSelectedVersionInstalled;

    public string InstallButtonText
    {
        get
        {
            if (IsSelectedVersionInstalled) return "Установлено";
            if (!IsInstalled) return "Скачать и установить";
            return "Обновить / Установить";
        }
    }

    public UiTone InstallButtonTone => IsSelectedVersionInstalled ? UiTone.Success : UiTone.Primary;

    public string InstallButtonIcon => IsSelectedVersionInstalled
        ? "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z"
        : "M19.35 10.04C18.67 6.59 15.64 4 12 4 9.11 4 6.6 5.64 5.35 8.04 2.34 8.36 0 10.91 0 14c0 3.31 2.69 6 6 6h13c2.76 0 5-2.24 5-5 0-2.64-2.05-4.78-4.65-4.96zM17 13l-5 5-5-5h3V9h4v4h3z";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveBadgeText))]
    [NotifyPropertyChangedFor(nameof(ActiveBadgeTone))]
    private bool _isActiveEngine;

    public bool IsEngineType => CoreKey == "singbox" || CoreKey == "xray";

    public string ActiveBadgeText => IsActiveEngine ? "● Активное ядро" : "Сделать активным";
    public UiTone ActiveBadgeTone => IsActiveEngine ? UiTone.Success : UiTone.Neutral;

    public CoreCardViewModel(string coreKey, string displayName, string subtitle, string description, UiTone accentTone)
    {
        CoreKey = coreKey;
        DisplayName = displayName;
        Subtitle = subtitle;
        Description = description;
        AccentTone = accentTone;
        RefreshInstalledVersion();
    }

    public void RefreshInstalledVersion()
    {
        Task.Run(() =>
        {
            var v = CoreUpdateService.Instance.DetectInstalledVersion(CoreKey);
            UiPlatform.Dispatcher.Post(() =>
            {
                InstalledVersion = v;
                OnPropertyChanged(nameof(IsInstalled));
                OnPropertyChanged(nameof(IsSelectedVersionInstalled));
                OnPropertyChanged(nameof(InstallButtonText));
                OnPropertyChanged(nameof(CanDownload));
                OnPropertyChanged(nameof(InstallButtonTone));
                OnPropertyChanged(nameof(InstallButtonIcon));
            });
        });
    }

    public async Task<bool> LoadReleasesAsync(bool includePrereleases)
    {
        if (IsLoading) return AvailableReleases.Count > 0;
        IsLoading = true;

        try
        {
            var list = await CoreUpdateService.Instance.FetchReleasesAsync(CoreKey, includePrereleases);
            await UiPlatform.Dispatcher.InvokeAsync(() =>
            {
                AvailableReleases.Clear();
                foreach (var r in list)
                {
                    AvailableReleases.Add(r);
                }
                if (AvailableReleases.Count > 0)
                {
                    // Prefer matching currently installed version if found, otherwise first stable
                    var matchInstalled = AvailableReleases.FirstOrDefault(r => IsSameVersion(r.TagName, InstalledVersion));
                    SelectedRelease = matchInstalled ?? AvailableReleases.FirstOrDefault(r => !r.IsPrerelease) ?? AvailableReleases[0];
                    if (DownloadStatus.StartsWith("Не удалось загрузить релизы", StringComparison.Ordinal))
                    {
                        DownloadStatus = string.Empty;
                    }
                }
                else if (string.IsNullOrWhiteSpace(DownloadStatus))
                {
                    DownloadStatus = "Список релизов пуст (проверьте доступ к GitHub)";
                }
            });
            return list.Count > 0;
        }
        catch (Exception ex)
        {
            LoggingService.Instance.LogApp($"Ошибка загрузки релизов для {DisplayName}: {ex.Message}", "WARN");
            UiPlatform.Dispatcher.Post(() =>
            {
                if (AvailableReleases.Count == 0)
                {
                    DownloadStatus = $"Не удалось загрузить релизы: {ex.Message}";
                }
            });
            return false;
        }
        finally
        {
            UiPlatform.Dispatcher.Post(() => IsLoading = false);
        }
    }

    [RelayCommand]
    public async Task DownloadSelectedAsync()
    {
        if (IsDownloading || SelectedRelease == null || IsSelectedVersionInstalled) return;

        var asset = CoreUpdateService.Instance.FindWindowsAsset(SelectedRelease.Assets, CoreKey);
        if (asset == null)
        {
            DownloadStatus = "Совместимый Windows бинарник не найден";
            return;
        }

        IsDownloading = true;
        DownloadProgress = 0.0;
        DownloadStatus = "Подключение к GitHub...";

        var progress = new Progress<(double Progress, string Status)>(report =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                DownloadProgress = report.Progress;
                DownloadStatus = report.Status;
            });
        });

        try
        {
            var targetTag = SelectedRelease.TagName;
            await Task.Run(async () =>
            {
                await CoreUpdateService.Instance.DownloadAndInstallAssetAsync(asset, CoreKey, progress, SelectedRelease?.Assets, targetTag);
            });

            var requiresRestart = CoreUpdateService.Instance.LastInstallRequiresRestart;
            DownloadStatus = requiresRestart
                ? "Отложено: перезапустите Sentinel для замены DLL"
                : "Успешно установлено!";
            RefreshInstalledVersion();
            if (!requiresRestart)
            {
                _ = Task.Delay(3500).ContinueWith(_ =>
                {
                    UiPlatform.Dispatcher.Post(() =>
                    {
                        if (!IsDownloading && DownloadStatus == "Успешно установлено!")
                        {
                            DownloadStatus = string.Empty;
                        }
                    });
                });
            }
        }
        catch (Exception ex)
        {
            DownloadStatus = $"Ошибка: {ex.Message}";
            LoggingService.Instance.LogApp($"Ошибка загрузки {DisplayName}: {ex.Message}", "ERROR");
        }
        finally
        {
            IsDownloading = false;
            RefreshInstalledVersion();
        }
    }

    private bool CheckIsSelectedVersionInstalled()
    {
        if (SelectedRelease == null || string.IsNullOrWhiteSpace(InstalledVersion)) return false;
        if (!IsInstalled) return false;

        return IsSameVersion(SelectedRelease.TagName, InstalledVersion);
    }

    private static bool IsSameVersion(string tag, string installed)
    {
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(installed)) return false;

        var trimmedInstalled = installed.Trim();
        if (trimmedInstalled.Equals("dev", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var (ok, cmp, _) = SentinelCoreNative.CompareVersions(tag, installed);
        if (ok)
        {
            return cmp == 0;
        }

        var tClean = tag.Trim().TrimStart('v', 'V', '.');
        var iClean = trimmedInstalled.TrimStart('v', 'V', '.');
        if (string.IsNullOrWhiteSpace(tClean) || string.IsNullOrWhiteSpace(iClean)) return false;

        if (string.Equals(tClean, iClean, StringComparison.OrdinalIgnoreCase)) return true;

        return (tClean.Length > iClean.Length && tClean.StartsWith(iClean, StringComparison.OrdinalIgnoreCase) &&
                (tClean[iClean.Length] == '-' || tClean[iClean.Length] == '+')) ||
               (iClean.Length > tClean.Length && iClean.StartsWith(tClean, StringComparison.OrdinalIgnoreCase) &&
                (iClean[tClean.Length] == '-' || iClean[tClean.Length] == '+'));
    }
}

public partial class CoreManagerViewModel : ViewModelBase, ICoreManagerScreen
{
    private bool _syncingTheme;

    [ObservableProperty]
    private ObservableCollection<ICoreCardScreen> _cards = new();

    [ObservableProperty]
    private bool _includePrereleases = false;

    [ObservableProperty]
    private bool _isLoadingAll;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _hasStatusMessage;

    public List<LogLevelOption> AvailableLogLevels => LogLevelsCatalog.AvailableLevels;

    [ObservableProperty]
    private LogLevelOption _selectedLogLevel;

    [ObservableProperty]
    private ObservableCollection<UiThemeDescriptor> _availableThemes = new();

    [ObservableProperty]
    private UiThemeDescriptor? _selectedTheme;

    public string ActiveThemeId => UiPlatform.ThemeCoordinator?.ActiveThemeId ?? "obsidian_glass";

    public CoreManagerViewModel()
    {
        AppUpdateService.Instance.UpdateStatusChanged += () =>
        {
            UiPlatform.Dispatcher.Post(NotifyAppUpdateState);
        };
        var vault = StorageService.Load();
        _selectedLogLevel = LogLevelsCatalog.GetLevel(vault.Settings.LogLevel);

        Cards.Add(new CoreCardViewModel(
            "singbox",
            "Sing-box Core",
            "Рекомендуемое ядро (Wintun TUN, Reality, PortShield)",
            "Главное ядро Sentinel по умолчанию. Поддержка нативного TUN-драйвера Windows Wintun, Reality, ECH, Smart Routing и модуля безопасности PortShield.",
            UiTone.Info
        ));

        Cards.Add(new CoreCardViewModel(
            "xray",
            "Xray-core",
            "Классическое ядро (VLESS Reality, VMess, Trojan)",
            "Быстрое ядро для обхода блокировок. Обратите внимание: для Xray модуль безопасности PortShield отключается и требуются базы GeoData.",
            UiTone.Accent
        ));

        Cards.Add(new CoreCardViewModel(
            "geodata",
            "Базы правил GeoIP & GeoSite",
            "Файлы маршрутизации (geoip.dat & geosite.dat)",
            "Необходимы для работы ядра Xray-core и классической маршрутизации доменов и IP-адресов.",
            UiTone.Warning
        ));

        Cards.Add(new CoreCardViewModel(
            "sentinel_core",
            "Sentinel FFI Engine",
            "Нативная Go библиотека (sentinel-core.dll)",
            "Ядро маршрутизации, FFI-мост, компиляция AST-спецификаций, PortShield аудит и сверхбыстрые замеры пинга.",
            UiTone.Success
        ));

        UpdateActiveEngineStatus(vault.Settings.CoreType);
        RefreshThemeList();

        if (UiPlatform.ThemeCoordinator != null)
        {
            UiPlatform.ThemeCoordinator.ThemeChanged += _ => UiPlatform.Dispatcher.Post(RefreshThemeList);
        }

        StorageService.LogLevelChanged += levelId =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                if (_selectedLogLevel?.Id != levelId)
                {
                    _selectedLogLevel = LogLevelsCatalog.GetLevel(levelId);
                    OnPropertyChanged(nameof(SelectedLogLevel));
                }
            });
        };

        StorageService.CoreTypeChanged += coreType =>
        {
            UiPlatform.Dispatcher.Post(() => UpdateActiveEngineStatus(coreType));
        };

        CoreUpdateService.Instance.CoreInstalled += _ =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                foreach (var card in Cards.OfType<CoreCardViewModel>())
                {
                    card.RefreshInstalledVersion();
                }
            });
        };

        _ = RefreshAllInternalAsync(refreshInstalled: false);
    }

    public void RefreshThemeList()
    {
        var coordinator = UiPlatform.ThemeCoordinator;
        _syncingTheme = true;
        try
        {
            AvailableThemes.Clear();
            if (coordinator != null)
            {
                foreach (var desc in coordinator.AvailableThemes)
                {
                    AvailableThemes.Add(desc);
                }
                SelectedTheme = AvailableThemes.FirstOrDefault(t =>
                    string.Equals(t.Id, coordinator.ActiveThemeId, StringComparison.OrdinalIgnoreCase))
                    ?? AvailableThemes.FirstOrDefault();
            }
            OnPropertyChanged(nameof(ActiveThemeId));
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    partial void OnSelectedThemeChanged(UiThemeDescriptor? value)
    {
        if (_syncingTheme || value == null) return;
        SelectTheme(value.Id);
    }

    [RelayCommand]
    public void SelectTheme(string? themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId)) return;
        var coordinator = UiPlatform.ThemeCoordinator;
        if (coordinator == null) return;

        coordinator.ApplyTheme(themeId, persist: true);
        StorageService.SaveUiTheme(themeId);
        RefreshThemeList();
        var activeName = coordinator.CurrentSpec?.Name ?? themeId;
        ShowStatus($"Оформление переключено на «{activeName}»");
    }

    [RelayCommand]
    public void ReloadThemes()
    {
        UiPlatform.ThemeCoordinator?.ReloadExternalThemes();
        RefreshThemeList();
        ShowStatus($"Загружено тем оформления: {AvailableThemes.Count}");
    }

    [RelayCommand]
    public void OpenThemesFolder()
    {
        try
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes");
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowStatus($"Ошибка открытия папки тем: {ex.Message}");
        }
    }

    public void UpdateActiveEngineStatus(string activeId)
    {
        foreach (var c in Cards.OfType<CoreCardViewModel>())
        {
            var isCurrent = (c.CoreKey == "singbox" && (activeId == "sing-box" || activeId == "singbox" || activeId == "auto")) ||
                            (c.CoreKey == "xray" && activeId == "xray");
            c.IsActiveEngine = isCurrent;
        }
    }

    [RelayCommand]
    public void SetActiveEngine(string coreKey)
    {
        var targetId = coreKey == "xray" ? "xray" : "sing-box";
        var vault = StorageService.Load();
        vault.Settings.CoreType = targetId;
        StorageService.Save(vault);
        StorageService.NotifyCoreTypeChanged(targetId);
        UpdateActiveEngineStatus(targetId);
        ShowStatus($"Активное ядро переключено на {CoreEnginesCatalog.GetEngine(targetId).DisplayName}");
    }

    partial void OnSelectedLogLevelChanged(LogLevelOption value)
    {
        if (value == null) return;
        var vault = StorageService.Load();
        if (vault.Settings.LogLevel != value.Id)
        {
            vault.Settings.LogLevel = value.Id;
            StorageService.Save(vault);
            StorageService.NotifyLogLevelChanged(value.Id);
            ShowStatus($"Уровень логирования ядра изменен на '{value.DisplayName}'");
            LoggingService.Instance.LogApp($"Уровень детализации логов ядра переключен на '{value.DisplayName}' ({value.SingboxLevel})");

            // Hot reload core dynamically with new log level if VPN is currently active
            if (VpnCoreService.Instance.IsRunning)
            {
                _ = VpnCoreService.Instance.HotReloadLogLevelAsync(value.Id);
            }
        }
    }

    partial void OnIncludePrereleasesChanged(bool value)
    {
        _ = RefreshAllInternalAsync(refreshInstalled: false);
    }

    [RelayCommand]
    public Task RefreshAllAsync() => RefreshAllInternalAsync(refreshInstalled: true);

    private async Task RefreshAllInternalAsync(bool refreshInstalled)
    {
        if (IsLoadingAll) return;
        IsLoadingAll = true;
        ShowStatus("Запрос релизов ядер с GitHub API...");

        if (refreshInstalled)
        {
            foreach (var card in Cards.OfType<CoreCardViewModel>())
            {
                card.RefreshInstalledVersion();
            }
        }

        var tasks = Cards.OfType<CoreCardViewModel>().Select(c => c.LoadReleasesAsync(IncludePrereleases)).ToArray();
        var results = await Task.WhenAll(tasks);

        IsLoadingAll = false;
        if (results.All(ok => ok))
        {
            ShowStatus("Списки релизов успешно обновлены");
        }
        else if (results.Any(ok => ok))
        {
            ShowStatus("Некоторые списки релизов не удалось загрузить (см. логи)");
        }
        else
        {
            ShowStatus("Не удалось получить списки релизов с GitHub");
        }
    }

    [RelayCommand]
    public void OpenBinariesFolder()
    {
        try
        {
            var binDir = CoreUpdateService.Instance.GetBinariesDirectory();
            Process.Start(new ProcessStartInfo
            {
                FileName = binDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowStatus($"Ошибка открытия папки: {ex.Message}");
        }
    }

    public bool HasAppUpdate => AppUpdateService.Instance.HasUpdate;
    public string AppCurrentVersion => AppUpdateService.CurrentVersion;
    public string AppLatestVersion => AppUpdateService.Instance.LatestVersion;
    public string AppReleaseNotes => AppUpdateService.Instance.ReleaseNotes;
    public bool IsCheckingAppUpdate => AppUpdateService.Instance.IsChecking;
    public bool IsDownloadingAppUpdate => AppUpdateService.Instance.IsDownloading;
    public string AppStatusBadge => HasAppUpdate ? $"Доступно v{AppLatestVersion}" : "Актуально";
    public UiTone AppStatusTone => HasAppUpdate ? UiTone.Danger : UiTone.Success;

    [RelayCommand]
    public async Task CheckAppUpdateAsync()
    {
        ShowStatus("Проверка обновлений Sentinel Desktop...");
        await AppUpdateService.Instance.CheckForUpdateAsync(force: true);
        NotifyAppUpdateState();
    }

    [RelayCommand]
    public async Task ApplyAppUpdateAsync()
    {
        ShowStatus("Загрузка и установка обновления...");
        if (string.IsNullOrWhiteSpace(AppUpdateService.Instance.DownloadUrl))
        {
            await AppUpdateService.Instance.CheckForUpdateAsync(force: true);
        }
        await AppUpdateService.Instance.DownloadAndInstallUpdateAsync((p, msg) =>
        {
            UiPlatform.Dispatcher.Post(() => ShowStatus(msg));
        });
    }

    [RelayCommand]
    public void OpenDesktopReleases()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = AppUpdateService.Instance.ReleaseUrl,
                UseShellExecute = true
            });
        }
        catch { }
    }

    public void NotifyAppUpdateState()
    {
        OnPropertyChanged(nameof(HasAppUpdate));
        OnPropertyChanged(nameof(AppCurrentVersion));
        OnPropertyChanged(nameof(AppLatestVersion));
        OnPropertyChanged(nameof(AppReleaseNotes));
        OnPropertyChanged(nameof(IsCheckingAppUpdate));
        OnPropertyChanged(nameof(IsDownloadingAppUpdate));
        OnPropertyChanged(nameof(AppStatusBadge));
        OnPropertyChanged(nameof(AppStatusTone));
    }

    private void ShowStatus(string msg)
    {
        UiPlatform.Dispatcher.Post(() =>
        {
            StatusMessage = msg;
            HasStatusMessage = true;
        });
        Task.Delay(3500).ContinueWith(_ =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                if (StatusMessage == msg)
                {
                    HasStatusMessage = false;
                    StatusMessage = string.Empty;
                }
            });
        });
    }
}
