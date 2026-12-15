using System;
using System.Collections.Generic;
using System.Linq;

namespace SentinelDesktop.Facade;

/// <summary>
/// Central UI Facade Pack Registry matching panel/frontend/facade/ + panel/frontend/themes/.
/// Resolves custom shell windows and section views with automatic fallback to the default pack.
/// </summary>
public sealed class UiFacadeRegistry
{
    private readonly Dictionary<string, IUiThemePack> _packs = new(StringComparer.OrdinalIgnoreCase);

    public string FallbackPackId { get; private set; } = "default";
    public string ActivePackId { get; private set; } = "default";

    public event Action<IUiThemePack>? ActivePackChanged;

    public IReadOnlyCollection<IUiThemePack> RegisteredPacks => _packs.Values;

    public void RegisterPack(IUiThemePack pack, bool isFallback = false)
    {
        if (pack == null) throw new ArgumentNullException(nameof(pack));
        if (string.IsNullOrWhiteSpace(pack.Id))
            throw new ArgumentException("Theme pack Id cannot be empty.", nameof(pack));

        _packs[pack.Id] = pack;
        if (isFallback)
        {
            FallbackPackId = pack.Id;
        }
    }

    public IUiThemePack? TryGetPack(string? packId)
    {
        if (string.IsNullOrWhiteSpace(packId)) return null;
        return _packs.TryGetValue(packId, out var pack) ? pack : null;
    }

    public IUiThemePack? GetFallbackPack() => TryGetPack(FallbackPackId);

    public IUiThemePack? GetActivePack() => TryGetPack(ActivePackId) ?? GetFallbackPack();

    public bool SetActivePack(string? packId)
    {
        var resolved = string.IsNullOrWhiteSpace(packId)
            ? FallbackPackId
            : (_packs.ContainsKey(packId) ? packId : FallbackPackId);

        if (string.Equals(ActivePackId, resolved, StringComparison.OrdinalIgnoreCase) && _packs.ContainsKey(resolved))
        {
            return false;
        }

        ActivePackId = resolved;
        if (GetActivePack() is { } pack)
        {
            ActivePackChanged?.Invoke(pack);
        }
        return true;
    }

    public object? ResolveShellWindow(ISentinelShellScreen shellScreen)
    {
        if (shellScreen == null) throw new ArgumentNullException(nameof(shellScreen));

        var active = GetActivePack();
        var fallback = GetFallbackPack();

        if (active != null)
        {
            var customShell = active.TryCreateShellWindow(shellScreen);
            if (customShell != null) return customShell;
        }

        if (fallback != null && !ReferenceEquals(fallback, active))
        {
            return fallback.TryCreateShellWindow(shellScreen);
        }

        return null;
    }

    public object? ResolveSectionView(UiSectionId sectionId, object screenModel)
    {
        if (screenModel == null) throw new ArgumentNullException(nameof(screenModel));

        var active = GetActivePack();
        var fallback = GetFallbackPack();

        if (active != null)
        {
            var customView = active.TryCreateSectionView(sectionId, screenModel);
            if (customView != null) return customView;
        }

        if (fallback != null && !ReferenceEquals(fallback, active))
        {
            return fallback.TryCreateSectionView(sectionId, screenModel);
        }

        return null;
    }

    /// <summary>
    /// Verifies that the registered fallback pack (typically DefaultThemePack) covers 100% of canonical UiSectionIds.
    /// </summary>
    public IReadOnlyList<UiSectionId> GetMissingFallbackSections()
    {
        var fallback = GetFallbackPack();
        var all = Enum.GetValues<UiSectionId>();
        if (fallback == null) return all;

        return all.Where(s => !fallback.OverridesSection(s)).ToArray();
    }
}
