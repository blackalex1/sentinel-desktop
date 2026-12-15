using System;
using SentinelDesktop.DesignSystem.Themes;
using SentinelDesktop.Facade;
using SentinelDesktop.Theme.Default.Views;

namespace SentinelDesktop.Theme.Default;

/// <summary>
/// Canonical fallback theme pack providing complete views for all 7 Sentinel UI facade sections.
/// Depends only on SentinelDesktop.Facade and SentinelDesktop.DesignSystem.
/// </summary>
public sealed class DefaultThemePack : IUiThemePack
{
    public string Id => "default";
    public string Name => "Sentinel Default Pack";
    public string Description => "Полный базовый пакет экранов Sentinel Desktop (Obsidian / Cyberpunk / Light)";
    public UiThemeSpec DefaultSpec => SentinelThemes.ObsidianGlass;

    public object? TryCreateShellWindow(ISentinelShellScreen shellScreen)
    {
        return new MainWindow { DataContext = shellScreen };
    }

    public object? TryCreateSectionView(UiSectionId sectionId, object screenModel)
    {
        return sectionId switch
        {
            UiSectionId.Dashboard => new DashboardView { DataContext = screenModel },
            UiSectionId.Servers => new ServersView { DataContext = screenModel },
            UiSectionId.Routing => new RoutingView { DataContext = screenModel },
            UiSectionId.Hotspot => new HotspotView { DataContext = screenModel },
            UiSectionId.Security => new SecurityView { DataContext = screenModel },
            UiSectionId.CoreManager => new CoreManagerView { DataContext = screenModel },
            UiSectionId.Logs => new LogsView { DataContext = screenModel },
            _ => null
        };
    }

    public bool OverridesSection(UiSectionId sectionId) => Enum.IsDefined(sectionId);
}
