using System;

namespace SentinelDesktop.Facade;

/// <summary>
/// Semantic visual tone independent of any concrete color palette or hex code.
/// Concrete colors are resolved dynamically by the active theme in DesignSystem.
/// </summary>
public enum UiTone
{
    Default = 0,
    Neutral,
    Muted,
    Subtle,
    Inverse,
    Transparent,
    Primary,
    Secondary,
    Accent,
    Info,
    Success,
    Warning,
    Danger
}

/// <summary>
/// Canonical navigation sections declared by the Sentinel UI facade.
/// Every IUiThemePack uses these identifiers to map screens and fallback gracefully.
/// </summary>
public enum UiSectionId
{
    Dashboard,
    Servers,
    Routing,
    Hotspot,
    Security,
    CoreManager,
    Logs
}

/// <summary>
/// Structural card rendering preset aligned with Sentinel Mobile & Panel design systems.
/// </summary>
public enum UiSurfaceStyle
{
    ObsidianGlass,
    DoubleBezel,
    MinimalOutline,
    CleanLight
}

public static class UiSectionExtensions
{
    public static string ToRouteKey(this UiSectionId id) => id switch
    {
        UiSectionId.Dashboard => "dashboard",
        UiSectionId.Servers => "servers",
        UiSectionId.Routing => "routing",
        UiSectionId.Hotspot => "hotspot",
        UiSectionId.Security => "security",
        UiSectionId.CoreManager => "cores",
        UiSectionId.Logs => "logs",
        _ => "dashboard"
    };

    public static UiSectionId ParseSectionId(string? route)
    {
        return (route ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "servers" => UiSectionId.Servers,
            "routing" => UiSectionId.Routing,
            "hotspot" or "connect" => UiSectionId.Hotspot,
            "security" or "threats" => UiSectionId.Security,
            "cores" or "coremanager" => UiSectionId.CoreManager,
            "logs" => UiSectionId.Logs,
            _ => UiSectionId.Dashboard
        };
    }
}
