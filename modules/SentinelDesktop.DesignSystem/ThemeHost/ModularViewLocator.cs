using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.ThemeHost;

/// <summary>
/// Modular Avalonia DataTemplate that resolves UI Facade Screen interfaces through UiFacadeRegistry,
/// delegating to the active IUiThemePack with automatic fallback to DefaultThemePack.
/// </summary>
public sealed class ModularViewLocator : IDataTemplate
{
    private readonly UiFacadeRegistry _registry;

    public ModularViewLocator(UiFacadeRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public Control? Build(object? param)
    {
        if (param == null) return null;

        if (!TryMapSectionId(param, out var sectionId))
        {
            return new TextBlock { Text = $"Unknown screen contract: {param.GetType().Name}" };
        }

        var resolved = _registry.ResolveSectionView(sectionId, param);
        if (resolved is Control control)
        {
            control.DataContext ??= param;
            return control;
        }

        return new TextBlock { Text = $"No view registered for section: {sectionId}" };
    }

    public bool Match(object? data) => TryMapSectionId(data, out _);

    public static bool TryMapSectionId(object? data, out UiSectionId sectionId)
    {
        switch (data)
        {
            case IDashboardScreen:
                sectionId = UiSectionId.Dashboard;
                return true;
            case IServersScreen:
                sectionId = UiSectionId.Servers;
                return true;
            case IRoutingScreen:
                sectionId = UiSectionId.Routing;
                return true;
            case IHotspotScreen:
                sectionId = UiSectionId.Hotspot;
                return true;
            case ISecurityScreen:
                sectionId = UiSectionId.Security;
                return true;
            case ICoreManagerScreen:
                sectionId = UiSectionId.CoreManager;
                return true;
            case ILogsScreen:
                sectionId = UiSectionId.Logs;
                return true;
            default:
                sectionId = UiSectionId.Dashboard;
                return false;
        }
    }
}
