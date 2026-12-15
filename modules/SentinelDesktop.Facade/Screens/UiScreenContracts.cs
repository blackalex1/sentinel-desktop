using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SentinelDesktop.Models;

namespace SentinelDesktop.Facade;

public interface ISentinelShellScreen : INotifyPropertyChanged
{
    object CurrentPage { get; }
    UiSectionId ActiveSection { get; }
    string ActivePage { get; }
    bool HasAppUpdate { get; }

    bool IsDashboardActive { get; }
    bool IsServersActive { get; }
    bool IsRoutingActive { get; }
    bool IsHotspotActive { get; }
    bool IsSecurityActive { get; }
    bool IsCoreManagerActive { get; }
    bool IsLogsActive { get; }

    UiTone DashboardForegroundTone { get; }
    UiTone DashboardIconTone { get; }
    UiTone ServersForegroundTone { get; }
    UiTone ServersIconTone { get; }
    UiTone RoutingForegroundTone { get; }
    UiTone RoutingIconTone { get; }
    UiTone HotspotForegroundTone { get; }
    UiTone HotspotIconTone { get; }
    UiTone SecurityForegroundTone { get; }
    UiTone SecurityIconTone { get; }
    UiTone CoreManagerForegroundTone { get; }
    UiTone CoreManagerIconTone { get; }
    UiTone LogsForegroundTone { get; }
    UiTone LogsIconTone { get; }

    string ActiveCoreDisplayName { get; }
    UiTone ActiveCoreTone { get; }
    bool IsCoreLocked { get; }
    double LockedTabOpacity { get; }
    bool IsXrayActive { get; }

    string ActiveThemeName { get; }
    IRelayCommand<string> NavigateCommand { get; }
    IRelayCommand CycleThemeCommand { get; }

    IDashboardScreen DashboardScreen { get; }
    IServersScreen ServersScreen { get; }
    IRoutingScreen RoutingScreen { get; }
    IHotspotScreen HotspotScreen { get; }
    ISecurityScreen SecurityScreen { get; }
    ICoreManagerScreen CoreManagerScreen { get; }
    ILogsScreen LogsScreen { get; }
}

public interface IDashboardScreen : INotifyPropertyChanged
{
    bool IsConnected { get; }
    bool IsConnecting { get; }
    string ConnectButtonText { get; }
    string SessionDuration { get; }
    string DownloadSpeed { get; }
    string UploadSpeed { get; }
    string TotalDownload { get; }
    string TotalUpload { get; }
    string PublicIp { get; }
    string Country { get; }
    string PingDisplay { get; }
    bool IsTunMode { get; }
    bool IsSystemProxy { get; }

    ServerProfile? SelectedServer { get; }
    CoreEngineOption SelectedCoreEngine { get; }
    bool IsSingboxSelected { get; }
    bool IsXraySelected { get; }
    bool IsCoreMissing { get; }
    string CoreMissingMessage { get; }
    bool HasAlert { get; }
    string AlertTitle { get; }
    string AlertMessage { get; }
    string AlertActionText { get; }

    List<CoreEngineOption> AvailableCoreEngines { get; }
    bool IsCoreProtocolCompatible { get; }
    string CoreProtocolWarning { get; }

    IAsyncRelayCommand ToggleConnectionCommand { get; }
    IRelayCommand<string> SetModeCommand { get; }
    IRelayCommand<string> SetCoreEngineCommand { get; }
    IRelayCommand GoToCoreManagerCommand { get; }
    IRelayCommand GoToServersCommand { get; }
    IRelayCommand RefreshIpCommand { get; }
    IRelayCommand DismissAlertCommand { get; }
    IRelayCommand ExecuteAlertActionCommand { get; }
}

public interface IServersScreen : INotifyPropertyChanged
{
    ObservableCollection<ServerProfile> Servers { get; }
    ServerProfile? SelectedServer { get; set; }
    int TotalServersCount { get; }

    bool IsImportOpen { get; set; }
    string ImportUriText { get; set; }
    bool IsEditOpen { get; set; }
    ServerProfile EditingServer { get; set; }
    string GeneratedUriPreview { get; }

    List<SchemaSelectOption> AvailableProtocols { get; }
    List<SchemaSelectOption> AvailableSecurities { get; }
    List<SchemaSelectOption> AvailableFingerprints { get; }
    List<SchemaSelectOption> AvailableTransports { get; }
    List<SchemaSelectOption> AvailableFlows { get; }
    List<SchemaSelectOption> AvailableXhttpModes { get; }
    List<SchemaSelectOption> AvailableHeaderTypes { get; }

    string? EditingProtocol { get; set; }
    string? EditingTransport { get; set; }
    string? EditingSecurity { get; set; }
    string? EditingFp { get; set; }
    string? EditingFlow { get; set; }
    string? EditingXhttpMode { get; set; }
    string? EditingHeaderType { get; set; }

    bool ShowFlowField { get; }
    bool ShowXhttpModeField { get; }
    bool ShowHeaderTypeField { get; }
    bool ShowFingerprintField { get; }
    bool ShowUuidField { get; }
    bool ShowPasswordField { get; }
    bool ShowUsernameField { get; }
    bool ShowPrimaryPasswordOnly { get; }
    bool ShowTuicPasswordField { get; }
    bool IsXrayActive { get; }
    bool IsFetchingCertPin { get; }
    bool ShowTlsCertSection { get; }
    bool ShowAllowInsecureField { get; }
    bool ShowCertPinField { get; }

    string StatusMessage { get; }
    bool HasStatusMessage { get; }
    bool IsCoreMissing { get; }

    IRelayCommand GoToCoreManagerCommand { get; }
    IRelayCommand<ServerProfile> SelectServerCommand { get; }
    IAsyncRelayCommand PingAllCommand { get; }
    IAsyncRelayCommand<ServerProfile> PingSingleCommand { get; }
    IRelayCommand<ServerProfile> DeleteServerCommand { get; }
    IRelayCommand OpenImportDialogCommand { get; }
    IRelayCommand CloseImportDialogCommand { get; }
    IRelayCommand<ServerProfile> OpenEditDialogCommand { get; }
    IRelayCommand CloseEditDialogCommand { get; }
    IRelayCommand UpdateUriPreviewCommand { get; }
    IAsyncRelayCommand CopyGeneratedUriCommand { get; }
    IRelayCommand SaveEditedServerCommand { get; }
    IAsyncRelayCommand PasteFromClipboardCommand { get; }
    IAsyncRelayCommand FetchCertPinCommand { get; }
    IAsyncRelayCommand ImportUriCommand { get; }
}

public interface IDnsPresetItemScreen : INotifyPropertyChanged
{
    string Id { get; }
    string Title { get; }
    string Subtitle { get; }
    string IconPath { get; }
    bool IsSelected { get; }
    UiTone BorderTone { get; }
    UiTone BackgroundTone { get; }
    UiTone TitleTone { get; }
    UiTone IconTone { get; }
}

public interface IRoutingScreen : INotifyPropertyChanged
{
    ObservableCollection<CorePreset> Presets { get; }
    ObservableCollection<CustomRoutingRule> CustomRules { get; }
    ObservableCollection<RoutingTableItem> TableRules { get; }

    bool IsRuleEditorOpen { get; set; }
    string FormRuleName { get; set; }
    string FormRuleAction { get; set; }
    string FormDomainsText { get; set; }
    string FormIpsText { get; set; }
    string FormPortsText { get; set; }
    string FormProtocolsText { get; set; }

    string StatusMessage { get; }
    bool HasStatusMessage { get; }

    ObservableCollection<IDnsPresetItemScreen> DnsPresets { get; }
    IDnsPresetItemScreen? SelectedDnsPreset { get; }
    string CustomDnsInput { get; set; }
    bool IsCustomDnsSelected { get; }
    ObservableCollection<DnsResolverItem> ActiveResolvers { get; }
    bool IsDnsSavedFeedback { get; }

    int EnabledPresetsCount { get; }
    int CustomRulesCount { get; }

    void ReorderTableItems(RoutingTableItem source, RoutingTableItem target);

    IRelayCommand<CorePreset> TogglePresetCommand { get; }
    IRelayCommand<RoutingTableItem> ToggleTableRowCommand { get; }
    IRelayCommand SaveRoutingCommand { get; }
    IRelayCommand AddNewRuleCommand { get; }
    IRelayCommand<RoutingTableItem> EditTableRowCommand { get; }
    IRelayCommand<RoutingTableItem> DeleteTableRowCommand { get; }
    IRelayCommand<RoutingTableItem> MoveTableRowUpCommand { get; }
    IRelayCommand<RoutingTableItem> MoveTableRowDownCommand { get; }
    IRelayCommand SaveRuleEditorCommand { get; }
    IRelayCommand CloseRuleEditorCommand { get; }
    IAsyncRelayCommand ExportPresetCommand { get; }
    IAsyncRelayCommand ImportPresetCommand { get; }
    IRelayCommand<IDnsPresetItemScreen> SelectDnsPresetCommand { get; }
    IAsyncRelayCommand SaveDnsSettingsCommand { get; }
}

public interface ISecurityScreen : INotifyPropertyChanged
{
    ObservableCollection<PortShieldRule> PortRules { get; }
    ObservableCollection<ThreatIncident> Incidents { get; }
    ObservableCollection<BlockedAppItem> BlockedApps { get; }

    bool KillSwitchEnabled { get; }
    bool DnsLeakShieldEnabled { get; }
    bool AdBlockShieldEnabled { get; }
    string ShieldMode { get; }
    int BlockThreshold { get; }
    int AutoUnblockMinutes { get; }

    bool IsPcapCapturing { get; }
    string PcapRemainingDisplay { get; }
    string PcapReasonDisplay { get; }
    string PcapFilePath { get; }

    string SelectedTab { get; }
    bool IsAddPortDialogOpen { get; set; }
    string NewPortNumberText { get; set; }
    string NewPortProtocol { get; set; }
    string NewPortName { get; set; }
    string NewPortRisk { get; set; }
    string NewPortSeverity { get; set; }
    string AddPortErrorMessage { get; }

    bool IsThresholdMode { get; }
    bool IsStrictMode { get; }
    bool IsAlertOnlyMode { get; }

    bool IsThreshold1 { get; }
    bool IsThreshold2 { get; }
    bool IsThreshold3 { get; }
    bool IsThreshold5 { get; }
    bool IsThreshold10 { get; }

    bool IsUnblock0 { get; }
    bool IsUnblock5 { get; }
    bool IsUnblock15 { get; }
    bool IsUnblock60 { get; }
    bool IsUnblock1440 { get; }

    string ShieldModeDisplay { get; }
    int ProtectedPortsCount { get; }
    int BlockedThreatsCount { get; }
    int BlockedAppsCount { get; }

    string ProtectedPortsDisplay { get; }
    string KillSwitchStatusText { get; }
    string DnsStatusText { get; }
    string AdBlockStatusText { get; }

    bool IsShieldTabActive { get; }
    bool IsIncidentsTabActive { get; }
    bool IsBlockedAppsTabActive { get; }

    bool IsXrayActive { get; }
    bool IsSecurityEnabled { get; }
    double SecurityControlsOpacity { get; }

    IRelayCommand<string> SelectTabCommand { get; }
    IRelayCommand<string> SetShieldModeCommand { get; }
    IRelayCommand<object> SetBlockThresholdCommand { get; }
    IRelayCommand<object> SetAutoUnblockMinutesCommand { get; }
    IRelayCommand<PortShieldRule> TogglePortRuleCommand { get; }
    IRelayCommand OpenAddPortDialogCommand { get; }
    IRelayCommand CloseAddPortDialogCommand { get; }
    IRelayCommand SaveNewPortCommand { get; }
    IRelayCommand<PortShieldRule> DeletePortRuleCommand { get; }
    IRelayCommand ToggleKillSwitchCommand { get; }
    IRelayCommand ToggleDnsLeakShieldCommand { get; }
    IRelayCommand ToggleAdBlockShieldCommand { get; }
    IRelayCommand ClearAllIncidentsCommand { get; }
    IRelayCommand<BlockedAppItem> UnblockAppCommand { get; }
    IRelayCommand UnblockAllAppsCommand { get; }
    IRelayCommand OpenPcapFolderCommand { get; }
    IRelayCommand StopPcapCaptureCommand { get; }
}

public interface IHotspotScreen : INotifyPropertyChanged
{
    ObservableCollection<string> CandidateGateways { get; }
    string TargetIp { get; set; }
    bool IsScanning { get; }
    bool IsPairing { get; }
    bool IsPhoneFound { get; }
    string CurrentPin { get; set; }
    string StatusMessage { get; }
    UiTone StatusTone { get; }
    string DiscoveryStatusText { get; }
    UiTone DiscoveryStatusTone { get; }

    IRelayCommand<string> SelectGatewayCommand { get; }
    IRelayCommand GeneratePinCommand { get; }
    IAsyncRelayCommand ProbePhoneCommand { get; }
    IAsyncRelayCommand RequestPairingAndConnectCommand { get; }
    IRelayCommand OpenMobileGithubCommand { get; }
}

public interface ILogsScreen : INotifyPropertyChanged
{
    ObservableCollection<LogEntry> DisplayLogs { get; }
    string SearchQuery { get; set; }
    bool AutoScroll { get; set; }
    string StatusMessage { get; }
    bool HasStatusMessage { get; }

    List<LogLevelOption> AvailableLogLevels { get; }
    LogLevelOption SelectedLogLevel { get; set; }

    int TotalCount { get; }
    int DisplayCount { get; }

    bool IsAllFilterActive { get; }
    bool IsCoreFilterActive { get; }
    bool IsAppFilterActive { get; }
    bool IsErrorFilterActive { get; }

    IRelayCommand<string> SetFilterCommand { get; }
    IRelayCommand ClearLogsCommand { get; }
    IAsyncRelayCommand CopyLogsCommand { get; }
    IRelayCommand OpenLogsFolderCommand { get; }
}

public interface ICoreCardScreen : INotifyPropertyChanged
{
    string CoreKey { get; }
    string DisplayName { get; }
    string Subtitle { get; }
    string Description { get; }
    UiTone AccentTone { get; }

    string InstalledVersion { get; }
    bool IsInstalled { get; }
    ObservableCollection<GithubReleaseInfo> AvailableReleases { get; }
    GithubReleaseInfo? SelectedRelease { get; set; }
    bool IsLoading { get; }
    bool IsDownloading { get; }
    double DownloadProgress { get; }
    string DownloadPercentDisplay { get; }
    string DownloadStatus { get; }
    bool IsSelectedVersionInstalled { get; }
    bool CanDownload { get; }
    string InstallButtonText { get; }
    UiTone InstallButtonTone { get; }
    string InstallButtonIcon { get; }
    bool IsActiveEngine { get; }
    bool IsEngineType { get; }
    string ActiveBadgeText { get; }
    UiTone ActiveBadgeTone { get; }

    IAsyncRelayCommand DownloadSelectedCommand { get; }
}

public interface ICoreManagerScreen : INotifyPropertyChanged
{
    ObservableCollection<ICoreCardScreen> Cards { get; }
    bool IncludePrereleases { get; set; }
    bool IsLoadingAll { get; }
    string StatusMessage { get; }
    bool HasStatusMessage { get; }

    List<LogLevelOption> AvailableLogLevels { get; }
    LogLevelOption SelectedLogLevel { get; set; }

    ObservableCollection<UiThemeDescriptor> AvailableThemes { get; }
    UiThemeDescriptor? SelectedTheme { get; set; }
    string ActiveThemeId { get; }

    bool HasAppUpdate { get; }
    string AppCurrentVersion { get; }
    string AppLatestVersion { get; }
    string AppReleaseNotes { get; }
    bool IsCheckingAppUpdate { get; }
    bool IsDownloadingAppUpdate { get; }
    string AppStatusBadge { get; }
    UiTone AppStatusTone { get; }

    IRelayCommand<string> SetActiveEngineCommand { get; }
    IAsyncRelayCommand RefreshAllCommand { get; }
    IRelayCommand OpenBinariesFolderCommand { get; }
    IAsyncRelayCommand CheckAppUpdateCommand { get; }
    IAsyncRelayCommand ApplyAppUpdateCommand { get; }
    IRelayCommand OpenDesktopReleasesCommand { get; }

    IRelayCommand<string> SelectThemeCommand { get; }
    IRelayCommand ReloadThemesCommand { get; }
    IRelayCommand OpenThemesFolderCommand { get; }
}
