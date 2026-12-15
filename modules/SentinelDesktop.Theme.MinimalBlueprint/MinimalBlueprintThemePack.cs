using SentinelDesktop.DesignSystem.Themes;
using SentinelDesktop.Facade;
using SentinelDesktop.Theme.MinimalBlueprint.Views;

namespace SentinelDesktop.Theme.MinimalBlueprint;

/// <summary>
/// Architectural Minimal Blueprint theme pack matching panel/frontend/themes/minimal-blueprint/.
/// Overrides the main shell layout (top command bar instead of side rail) and telemetry LogsView,
/// while returning null for all other sections to inherit DefaultThemePack seamlessly.
/// </summary>
public sealed class MinimalBlueprintThemePack : IUiThemePack
{
    public string Id => "minimal_blueprint";
    public string Name => "Minimal Blueprint";
    public string Description => "Чертёжный макет с верхней панелью навигации и fallback на Default для остальных разделов";
    public UiThemeSpec DefaultSpec => SentinelThemes.MinimalBlueprint;

    public object? TryCreateShellWindow(ISentinelShellScreen shellScreen)
    {
        return new BlueprintMainWindow { DataContext = shellScreen };
    }

    public object? TryCreateSectionView(UiSectionId sectionId, object screenModel)
    {
        return sectionId switch
        {
            UiSectionId.Logs => new BlueprintLogsView { DataContext = screenModel },
            _ => null
        };
    }

    public bool OverridesSection(UiSectionId sectionId) => sectionId == UiSectionId.Logs;
}
