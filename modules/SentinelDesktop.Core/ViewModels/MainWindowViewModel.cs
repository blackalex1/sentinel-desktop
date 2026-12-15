using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SentinelDesktop.Facade;
using SentinelDesktop.Models;
using SentinelDesktop.Services;

namespace SentinelDesktop.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, ISentinelShellScreen
{
    [ObservableProperty]
    private object _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveSection))]
    [NotifyPropertyChangedFor(nameof(IsDashboardActive))]
    [NotifyPropertyChangedFor(nameof(IsServersActive))]
    [NotifyPropertyChangedFor(nameof(IsRoutingActive))]
    [NotifyPropertyChangedFor(nameof(IsHotspotActive))]
    [NotifyPropertyChangedFor(nameof(IsSecurityActive))]
    [NotifyPropertyChangedFor(nameof(IsCoreManagerActive))]
    [NotifyPropertyChangedFor(nameof(IsLogsActive))]
    [NotifyPropertyChangedFor(nameof(DashboardForegroundTone))]
    [NotifyPropertyChangedFor(nameof(DashboardIconTone))]
    [NotifyPropertyChangedFor(nameof(ServersForegroundTone))]
    [NotifyPropertyChangedFor(nameof(ServersIconTone))]
    [NotifyPropertyChangedFor(nameof(RoutingForegroundTone))]
    [NotifyPropertyChangedFor(nameof(RoutingIconTone))]
    [NotifyPropertyChangedFor(nameof(HotspotForegroundTone))]
    [NotifyPropertyChangedFor(nameof(HotspotIconTone))]
    [NotifyPropertyChangedFor(nameof(SecurityForegroundTone))]
    [NotifyPropertyChangedFor(nameof(SecurityIconTone))]
    [NotifyPropertyChangedFor(nameof(CoreManagerForegroundTone))]
    [NotifyPropertyChangedFor(nameof(CoreManagerIconTone))]
    [NotifyPropertyChangedFor(nameof(LogsForegroundTone))]
    [NotifyPropertyChangedFor(nameof(LogsIconTone))]
    private string _activePage = "dashboard";

    [ObservableProperty]
    private bool _hasAppUpdate;

    public UiSectionId ActiveSection => UiSectionExtensions.ParseSectionId(ActivePage);

    public bool IsDashboardActive => ActivePage == "dashboard";
    public bool IsServersActive => ActivePage == "servers";
    public bool IsRoutingActive => ActivePage == "routing";
    public bool IsHotspotActive => ActivePage == "hotspot" || ActivePage == "connect";
    public bool IsSecurityActive => ActivePage == "security" || ActivePage == "threats";
    public bool IsCoreManagerActive => ActivePage == "cores" || ActivePage == "coremanager";
    public bool IsLogsActive => ActivePage == "logs";

    public UiTone DashboardForegroundTone => IsDashboardActive ? UiTone.Default : UiTone.Muted;
    public UiTone DashboardIconTone => IsDashboardActive ? UiTone.Accent : UiTone.Subtle;

    public UiTone ServersForegroundTone => IsServersActive ? UiTone.Default : UiTone.Muted;
    public UiTone ServersIconTone => IsServersActive ? UiTone.Info : UiTone.Subtle;

    public UiTone RoutingForegroundTone => IsRoutingActive ? UiTone.Default : UiTone.Muted;
    public UiTone RoutingIconTone => IsRoutingActive ? UiTone.Primary : UiTone.Subtle;

    public UiTone HotspotForegroundTone => IsHotspotActive ? UiTone.Default : UiTone.Muted;
    public UiTone HotspotIconTone => IsHotspotActive ? UiTone.Info : UiTone.Subtle;

    public UiTone SecurityForegroundTone => IsSecurityActive ? UiTone.Default : UiTone.Muted;
    public UiTone SecurityIconTone => IsSecurityActive ? UiTone.Danger : UiTone.Subtle;

    public UiTone CoreManagerForegroundTone => IsCoreManagerActive ? UiTone.Default : UiTone.Muted;
    public UiTone CoreManagerIconTone => IsCoreManagerActive ? UiTone.Success : UiTone.Subtle;

    public UiTone LogsForegroundTone => IsLogsActive ? UiTone.Default : UiTone.Muted;
    public UiTone LogsIconTone => IsLogsActive ? UiTone.Warning : UiTone.Subtle;

    public string ActiveCoreDisplayName => Dashboard?.SelectedCoreEngine?.DisplayName ?? "Sing-box";
    public UiTone ActiveCoreTone => Dashboard?.SelectedCoreEngine?.Tone ?? UiTone.Info;
    public string ActiveThemeName => UiPlatform.ThemeCoordinator?.CurrentSpec?.Name ?? "Obsidian Glass";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LockedTabOpacity))]
    [NotifyPropertyChangedFor(nameof(IsCoreLocked))]
    private bool _isCoreEngineReady = true;

    [ObservableProperty]
    private bool _isXrayActive;

    public bool IsCoreLocked => !IsCoreEngineReady;
    public double LockedTabOpacity => IsCoreEngineReady ? 1.0 : 0.4;

    public DashboardViewModel Dashboard { get; }
    public ServersViewModel Servers { get; }
    public RoutingViewModel Routing { get; }
    public HotspotViewModel Hotspot { get; }
    public SecurityViewModel Security { get; }
    public CoreManagerViewModel CoreManager { get; }
    public LogsViewModel Logs { get; }

    public IDashboardScreen DashboardScreen => Dashboard;
    public IServersScreen ServersScreen => Servers;
    public IRoutingScreen RoutingScreen => Routing;
    public IHotspotScreen HotspotScreen => Hotspot;
    public ISecurityScreen SecurityScreen => Security;
    public ICoreManagerScreen CoreManagerScreen => CoreManager;
    public ILogsScreen LogsScreen => Logs;

    public MainWindowViewModel()
    {
        Dashboard = new DashboardViewModel();
        Servers = new ServersViewModel();
        Routing = new RoutingViewModel();
        Hotspot = new HotspotViewModel();
        Security = new SecurityViewModel();
        CoreManager = new CoreManagerViewModel();
        Logs = new LogsViewModel();
        _currentPage = Dashboard;

        var vault = StorageService.Load();
        IsXrayActive = vault.Settings.CoreType.Equals("xray", StringComparison.OrdinalIgnoreCase);

        CheckCoreReadiness();

        Dashboard.RequestNavigateToCores += () => Navigate("cores");
        Dashboard.RequestNavigateToServers += () => Navigate("servers");
        Dashboard.RequestNavigateToHotspot += () => Navigate("hotspot");
        Servers.RequestNavigateToCores += () => Navigate("cores");

        if (UiPlatform.ThemeCoordinator != null)
        {
            UiPlatform.ThemeCoordinator.ThemeChanged += _ =>
                UiPlatform.Dispatcher.Post(() => OnPropertyChanged(nameof(ActiveThemeName)));
        }

        StorageService.CoreTypeChanged += coreType =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                IsXrayActive = coreType.Equals("xray", StringComparison.OrdinalIgnoreCase);
                OnPropertyChanged(nameof(ActiveCoreDisplayName));
                OnPropertyChanged(nameof(ActiveCoreTone));
            });
        };

        Dashboard.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(Dashboard.SelectedCoreEngine))
            {
                OnPropertyChanged(nameof(ActiveCoreDisplayName));
                OnPropertyChanged(nameof(ActiveCoreTone));
                IsXrayActive = Dashboard?.SelectedCoreEngine?.Id == "xray";
            }
            if (e.PropertyName == nameof(Dashboard.IsCoreMissing))
            {
                CheckCoreReadiness();
            }
        };

        CoreUpdateService.Instance.CoreInstalled += _ => UiPlatform.Dispatcher.Post(CheckCoreReadiness);

        AppUpdateService.Instance.UpdateStatusChanged += () =>
        {
            UiPlatform.Dispatcher.Post(() =>
            {
                HasAppUpdate = AppUpdateService.Instance.HasUpdate;
            });
        };
        _ = AppUpdateService.Instance.CheckForUpdateAsync();
    }

    [RelayCommand]
    public void CycleTheme()
    {
        var coordinator = UiPlatform.ThemeCoordinator;
        if (coordinator == null || coordinator.AvailableThemes.Count == 0) return;

        var list = coordinator.AvailableThemes;
        var idx = -1;
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Id, coordinator.ActiveThemeId, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        var next = list[(idx + 1) % list.Count];
        coordinator.ApplyTheme(next.Id, persist: true);
        StorageService.SaveUiTheme(next.Id);
    }

    public void CheckCoreReadiness()
    {
        var vpnCoreInstalled = VpnCoreService.IsCoreBinaryInstalled();
        var ffiCoreInstalled = SentinelCoreNative.IsAvailable();
        IsCoreEngineReady = vpnCoreInstalled && ffiCoreInstalled;
    }

    [RelayCommand]
    private void Navigate(string page)
    {
        var target = page.ToLowerInvariant();
        CheckCoreReadiness();

        // Prevent opening locked tabs if required cores are missing
        if (!IsCoreEngineReady && (target == "servers" || target == "routing" || target == "hotspot" || target == "connect" || target == "security" || target == "threats"))
        {
            Dashboard.AlertTitle = "ТРЕБУЕТСЯ ЗАГРУЗКА ЯДЕР";
            Dashboard.AlertMessage = "Вкладки серверов, маршрутизации и безопасности заблокированы до установки ядер Sing-box и Sentinel FFI Engine.";
            Dashboard.AlertActionText = "Скачать ядра →";
            Dashboard.HasAlert = true;
            target = "cores";
        }

        ActivePage = target;
        CurrentPage = ActivePage switch
        {
            "servers" => Servers,
            "routing" => Routing,
            "hotspot" or "connect" => Hotspot,
            "security" or "threats" => Security,
            "cores" or "coremanager" => CoreManager,
            "logs" => Logs,
            _ => Dashboard
        };

        if (target == "logs")
        {
            Logs.RefreshLogs();
        }
        else if (target == "servers")
        {
            Servers.LoadServers();
        }
        else if (target == "hotspot" || target == "connect")
        {
            Hotspot.RefreshOnActivated();
        }
        else if (target == "dashboard" || string.IsNullOrEmpty(target))
        {
            Dashboard.LoadInitialData();
        }
    }
}
