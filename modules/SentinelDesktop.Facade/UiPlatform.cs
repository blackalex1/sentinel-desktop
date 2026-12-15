using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SentinelDesktop.Facade;

public interface IUiDispatcher
{
    void Post(Action action);
    Task InvokeAsync(Action action);
}

public interface IUiHost
{
    Task SetClipboardTextAsync(string text);
    Task<string?> GetClipboardTextAsync();
    void RequestShutdown(int exitCode = 0);
}

public interface IThemeCoordinator
{
    string ActiveThemeId { get; }
    UiThemeSpec CurrentSpec { get; }
    IReadOnlyList<UiThemeDescriptor> AvailableThemes { get; }
    event Action<UiThemeSpec>? ThemeChanged;
    bool ApplyTheme(string themeId, bool persist = true);
    void ApplyCustomSpec(UiThemeSpec spec);
    void ReloadExternalThemes();
}

/// <summary>
/// Connective facade pack interface for pluggable Avalonia themes.
/// Each pack may override the root shell and/or any subset of section views;
/// missing sections automatically fall back to the default theme pack (like panel/frontend/themes/).
/// </summary>
public interface IUiThemePack
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    UiThemeSpec DefaultSpec { get; }

    /// <summary>Creates a custom main shell window, or returns null to use fallback.</summary>
    object? TryCreateShellWindow(ISentinelShellScreen shellScreen);

    /// <summary>Creates a custom section view control, or returns null to fall back to default pack.</summary>
    object? TryCreateSectionView(UiSectionId sectionId, object screenModel);

    /// <summary>Checks whether this pack explicitly overrides the given section.</summary>
    bool OverridesSection(UiSectionId sectionId);
}

public sealed class InlineUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

public sealed class NoOpUiHost : IUiHost
{
    public Task SetClipboardTextAsync(string text) => Task.CompletedTask;
    public Task<string?> GetClipboardTextAsync() => Task.FromResult<string?>(null);
    public void RequestShutdown(int exitCode = 0) { }
}

/// <summary>
/// Platform abstraction holder registered at app startup by the host executable.
/// Keeps Core & ViewModels 100% decoupled from Avalonia.
/// </summary>
public static class UiPlatform
{
    public static IUiDispatcher Dispatcher { get; set; } = new InlineUiDispatcher();
    public static IUiHost Host { get; set; } = new NoOpUiHost();
    public static IThemeCoordinator? ThemeCoordinator { get; set; }
}
