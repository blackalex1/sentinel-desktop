using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using SentinelDesktop.DesignSystem.Themes;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.ThemeHost;

/// <summary>
/// Runtime theme coordinator implementing Sentinel Desktop dynamic palette & token switching.
/// Populates Avalonia DynamicResource keys so every View updates immediately without restart.
/// </summary>
public sealed class ThemeManager : IThemeCoordinator
{
    public static ThemeManager? Current { get; private set; }

    private readonly UiFacadeRegistry _registry;
    private readonly string _externalThemesDir;
    private readonly Func<Application?> _appProvider;
    private readonly Dictionary<string, UiThemeSpec> _themes = new(StringComparer.OrdinalIgnoreCase);

    public string ActiveThemeId { get; private set; } = SentinelThemes.ObsidianGlass.Id;
    public UiThemeSpec CurrentSpec { get; private set; } = SentinelThemes.NormalizeSpec(SentinelThemes.ObsidianGlass);

    public event Action<UiThemeSpec>? ThemeChanged;
    public event Action<string>? ThemePersistRequested;

    public IReadOnlyList<UiThemeDescriptor> AvailableThemes =>
        _themes.Values.Select(spec => new UiThemeDescriptor
        {
            Id = spec.Id,
            Name = spec.Name,
            Subtitle = spec.Description,
            IsDark = spec.IsDark,
            SurfaceStyle = spec.SurfaceStyle,
            IsExternal = spec.IsExternal,
            HasCustomShell = !string.IsNullOrWhiteSpace(spec.LayoutPackId) &&
                             !string.Equals(spec.LayoutPackId, _registry.FallbackPackId, StringComparison.OrdinalIgnoreCase)
        }).ToArray();

    public ThemeManager(
        UiFacadeRegistry registry,
        string? externalThemesDir = null,
        Func<Application?>? appProvider = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _externalThemesDir = string.IsNullOrWhiteSpace(externalThemesDir)
            ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "themes")
            : externalThemesDir;
        _appProvider = appProvider ?? (() => Application.Current);

        Current = this;
        ReloadExternalThemes();
    }

    public void ReloadExternalThemes()
    {
        _themes.Clear();
        foreach (var builtIn in SentinelThemes.BuiltInThemes)
        {
            var copy = SentinelThemes.NormalizeSpec(builtIn);
            copy.IsExternal = false;
            _themes[copy.Id] = copy;
        }

        try
        {
            if (Directory.Exists(_externalThemesDir))
            {
                foreach (var dir in Directory.GetDirectories(_externalThemesDir))
                {
                    var manifestPath = Path.Combine(dir, "theme.json");
                    if (!File.Exists(manifestPath)) continue;

                    try
                    {
                        var json = File.ReadAllText(manifestPath);
                        var raw = JsonSerializer.Deserialize<UiThemeSpec>(json);
                        if (raw == null) continue;

                        if (string.IsNullOrWhiteSpace(raw.Id))
                        {
                            raw.Id = Path.GetFileName(dir);
                        }

                        raw.IsExternal = true;
                        var normalized = SentinelThemes.NormalizeSpec(raw);
                        normalized.IsExternal = true;
                        _themes[normalized.Id] = normalized;
                    }
                    catch
                    {
                        // Ignore malformed external theme.json files safely
                    }
                }
            }
        }
        catch
        {
            // Ignore unreadable external themes folder
        }
    }

    public bool ApplyTheme(string themeId, bool persist = true)
    {
        var spec = !string.IsNullOrWhiteSpace(themeId) && _themes.TryGetValue(themeId.Trim(), out var found)
            ? found
            : _themes.GetValueOrDefault(SentinelThemes.ObsidianGlass.Id) ?? SentinelThemes.ObsidianGlass;

        ApplyInternal(spec, persist);
        return true;
    }

    public void ApplyCustomSpec(UiThemeSpec spec)
    {
        if (spec == null) throw new ArgumentNullException(nameof(spec));
        var normalized = SentinelThemes.NormalizeSpec(spec);
        _themes[normalized.Id] = normalized;
        ApplyInternal(normalized, persist: false);
    }

    private void ApplyInternal(UiThemeSpec rawSpec, bool persist)
    {
        var spec = SentinelThemes.NormalizeSpec(rawSpec);
        spec.IsExternal = rawSpec.IsExternal;

        ActiveThemeId = spec.Id;
        CurrentSpec = spec;

        var packId = string.IsNullOrWhiteSpace(spec.LayoutPackId)
            ? _registry.FallbackPackId
            : spec.LayoutPackId!;
        _registry.SetActivePack(packId);

        PushResourcesToApplication(spec);

        ThemeChanged?.Invoke(spec);
        if (persist)
        {
            ThemePersistRequested?.Invoke(spec.Id);
        }
    }

    private void PushResourcesToApplication(UiThemeSpec spec)
    {
        var app = _appProvider();
        if (app == null) return;

        app.RequestedThemeVariant = spec.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var res = app.Resources;
        var c = spec.Colors;

        SetColorAndBrush(res, "BgWindow", c.BgWindow);
        SetColorAndBrush(res, "BgSidebar", c.BgSidebar);
        SetColorAndBrush(res, "BgSurface", c.BgSurface);
        SetColorAndBrush(res, "BgSurfaceHover", c.BgSurfaceHover);
        SetColorAndBrush(res, "BgSurfaceSub", c.BgSurfaceSub);
        SetColorAndBrush(res, "BgSurfaceInput", c.BgSurfaceInput);
        SetColorAndBrush(res, "BgShellOuter", c.BgShellOuter);
        SetColorAndBrush(res, "BgCodeLog", c.BgCodeLog);

        SetColorAndBrush(res, "BorderSubtle", c.BorderSubtle);
        SetColorAndBrush(res, "BorderDefault", c.BorderDefault);
        SetColorAndBrush(res, "BorderHover", c.BorderHover);
        SetColorAndBrush(res, "BorderHighlight", c.BorderHighlight);
        SetColorAndBrush(res, "BorderShell", c.BorderShell);
        SetColorAndBrush(res, "BorderInputFocus", c.BorderInputFocus);

        SetColorAndBrush(res, "TextPrimary", c.TextPrimary);
        SetColorAndBrush(res, "TextSecondary", c.TextSecondary);
        SetColorAndBrush(res, "TextMuted", c.TextMuted);
        SetColorAndBrush(res, "TextDim", c.TextDim);
        SetColorAndBrush(res, "TextOnPrimary", c.TextOnPrimary);
        SetColorAndBrush(res, "TextOnAccent", c.TextOnAccent);

        SetColorAndBrush(res, "Primary", c.Primary);
        SetColorAndBrush(res, "PrimaryHover", c.PrimaryHover);
        SetColorAndBrush(res, "PrimaryContainer", c.PrimaryContainer);

        SetColorAndBrush(res, "Secondary", c.Secondary);
        SetColorAndBrush(res, "SecondaryContainer", c.SecondaryContainer);

        SetColorAndBrush(res, "Accent", c.Accent);
        SetColorAndBrush(res, "AccentHover", c.AccentHover);
        SetColorAndBrush(res, "AccentContainer", c.AccentContainer);

        SetColorAndBrush(res, "Info", c.Info);
        SetColorAndBrush(res, "InfoBorder", c.InfoBorder);
        SetColorAndBrush(res, "InfoContainer", c.InfoContainer);

        SetColorAndBrush(res, "Success", c.Success);
        SetColorAndBrush(res, "SuccessBorder", c.SuccessBorder);
        SetColorAndBrush(res, "SuccessContainer", c.SuccessContainer);

        SetColorAndBrush(res, "Warning", c.Warning);
        SetColorAndBrush(res, "WarningBorder", c.WarningBorder);
        SetColorAndBrush(res, "WarningContainer", c.WarningContainer);

        SetColorAndBrush(res, "Danger", c.Danger);
        SetColorAndBrush(res, "DangerBorder", c.DangerBorder);
        SetColorAndBrush(res, "DangerContainer", c.DangerContainer);

        SetColorAndBrush(res, "Neutral", c.Neutral);
        SetColorAndBrush(res, "NeutralBorder", c.NeutralBorder);
        SetColorAndBrush(res, "NeutralContainer", c.NeutralContainer);

        SetColorAndBrush(res, "NavHoverBg", c.NavHoverBg);
        SetColorAndBrush(res, "NavHoverBorder", c.NavHoverBorder);
        SetColorAndBrush(res, "NavActiveBg", c.NavActiveBg);
        SetColorAndBrush(res, "NavActiveBorder", c.NavActiveBorder);

        SetColorAndBrush(res, "SegmentBg", c.SegmentBg);
        SetColorAndBrush(res, "SegmentActiveBg", c.SegmentActiveBg);
        SetColorAndBrush(res, "SegmentActiveBorder", c.SegmentActiveBorder);
        SetColorAndBrush(res, "SegmentActiveText", c.SegmentActiveText);

        SetColorAndBrush(res, "HeroIdleBg", c.HeroIdleBg);
        SetColorAndBrush(res, "HeroIdleBorder", c.HeroIdleBorder);
        SetColorAndBrush(res, "HeroIdleHoverBg", c.HeroIdleHoverBg);
        SetColorAndBrush(res, "HeroIdleHoverBorder", c.HeroIdleHoverBorder);
        SetColorAndBrush(res, "HeroConnectedBg", c.HeroConnectedBg);
        SetColorAndBrush(res, "HeroConnectedBorder", c.HeroConnectedBorder);

        SetColorAndBrush(res, "ShadowColor", c.ShadowColor);
        SetColorAndBrush(res, "OverlayBackdrop", c.OverlayBackdrop);

        // Aliases for fluent controls when light theme switches
        res["TextControlForeground"] = new SolidColorBrush(ParseColor(c.TextPrimary));
        res["TextControlBackground"] = new SolidColorBrush(ParseColor(c.BgSurfaceInput));
        res["TextControlBackgroundFocused"] = new SolidColorBrush(ParseColor(c.BgSurfaceInput));
        res["TextControlBackgroundPointerOver"] = new SolidColorBrush(ParseColor(c.BgSurfaceHover));
        res["TextControlBorderBrush"] = new SolidColorBrush(ParseColor(c.BorderDefault));
        res["TextControlBorderBrushFocused"] = new SolidColorBrush(ParseColor(c.BorderInputFocus));

        res["Sentinel.Radius.Card"] = new CornerRadius(spec.Shapes.CardRadius);
        res["Sentinel.Radius.SubCard"] = new CornerRadius(spec.Shapes.SubCardRadius);
        res["Sentinel.Radius.Button"] = new CornerRadius(spec.Shapes.ButtonRadius);
        res["Sentinel.Radius.HeroButton"] = new CornerRadius(spec.Shapes.HeroButtonRadius);
        res["Sentinel.Radius.Input"] = new CornerRadius(spec.Shapes.InputRadius);
        res["Sentinel.Radius.Badge"] = new CornerRadius(spec.Shapes.BadgeRadius);

        res["Sentinel.Padding.Card"] = ParseThickness(spec.Spacing.CardPadding, new Thickness(24, 20));
        res["Sentinel.Padding.SubCard"] = ParseThickness(spec.Spacing.SubCardPadding, new Thickness(14, 12));
        res["Sentinel.Margin.Page"] = ParseThickness(spec.Spacing.PageMargin, new Thickness(32, 16, 32, 28));

        res["Sentinel.Font.Body"] = new FontFamily(spec.Typography.BodyFontFamily);
        res["Sentinel.Font.Mono"] = new FontFamily(spec.Typography.MonoFontFamily);

        var shadowColor = ParseColor(c.ShadowColor);
        res["Sentinel.BoxShadow.Modal"] = new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 16,
            Blur = 48,
            Spread = 0,
            Color = shadowColor
        });

        var inkColor = ParseColor(c.TextPrimary);
        var rimColor = Color.FromArgb(spec.IsDark ? (byte)18 : (byte)160, inkColor.R, inkColor.G, inkColor.B);
        res["Sentinel.BoxShadow.Card"] = spec.SurfaceStyle switch
        {
            UiSurfaceStyle.ObsidianGlass => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 10, Blur = 28, Spread = 0, Color = shadowColor },
                new[] { new BoxShadow { IsInset = true, OffsetX = 0, OffsetY = 1, Blur = 0, Spread = 0, Color = rimColor } }),
            UiSurfaceStyle.DoubleBezel => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 12, Blur = 32, Spread = 0, Color = shadowColor }),
            UiSurfaceStyle.CleanLight => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 4, Blur = 14, Spread = 0, Color = shadowColor }),
            _ => default(BoxShadows)
        };
    }

    public static IBrush ResolveForegroundBrush(UiTone tone, UiThemeSpec? specOverride = null)
    {
        if (tone == UiTone.Transparent) return Brushes.Transparent;
        var spec = specOverride ?? Current?.CurrentSpec ?? SentinelThemes.ObsidianGlass;
        var c = spec.Colors;
        var hex = tone switch
        {
            UiTone.Muted => c.TextMuted,
            UiTone.Subtle => c.TextDim,
            UiTone.Inverse => c.TextOnPrimary,
            UiTone.Neutral => c.Neutral,
            UiTone.Primary => spec.IsDark ? c.AccentHover : c.Primary,
            UiTone.Secondary => c.Secondary,
            UiTone.Accent => c.AccentHover,
            UiTone.Info => c.Info,
            UiTone.Success => c.Success,
            UiTone.Warning => c.Warning,
            UiTone.Danger => c.Danger,
            _ => c.TextPrimary
        };
        return new SolidColorBrush(ParseColor(hex));
    }

    public static IBrush ResolveContainerBrush(UiTone tone, UiThemeSpec? specOverride = null)
    {
        if (tone == UiTone.Transparent) return Brushes.Transparent;
        var spec = specOverride ?? Current?.CurrentSpec ?? SentinelThemes.ObsidianGlass;
        var c = spec.Colors;
        var hex = tone switch
        {
            UiTone.Primary => c.PrimaryContainer,
            UiTone.Secondary => c.SecondaryContainer,
            UiTone.Accent => c.AccentContainer,
            UiTone.Info => c.InfoContainer,
            UiTone.Success => c.SuccessContainer,
            UiTone.Warning => c.WarningContainer,
            UiTone.Danger => c.DangerContainer,
            UiTone.Neutral or UiTone.Muted or UiTone.Subtle => c.NeutralContainer,
            UiTone.Inverse => c.Primary,
            _ => c.BgSurface
        };
        return new SolidColorBrush(ParseColor(hex));
    }

    public static IBrush ResolveBorderBrush(UiTone tone, UiThemeSpec? specOverride = null)
    {
        if (tone == UiTone.Transparent) return Brushes.Transparent;
        var spec = specOverride ?? Current?.CurrentSpec ?? SentinelThemes.ObsidianGlass;
        var c = spec.Colors;
        var hex = tone switch
        {
            UiTone.Subtle => c.BorderSubtle,
            UiTone.Muted or UiTone.Neutral => c.NeutralBorder,
            UiTone.Primary => c.BorderHighlight,
            UiTone.Secondary => c.Secondary,
            UiTone.Accent => c.Accent,
            UiTone.Info => c.InfoBorder,
            UiTone.Success => c.SuccessBorder,
            UiTone.Warning => c.WarningBorder,
            UiTone.Danger => c.DangerBorder,
            _ => c.BorderDefault
        };
        return new SolidColorBrush(ParseColor(hex));
    }

    public static IBrush ResolveSolidBrush(UiTone tone, UiThemeSpec? specOverride = null)
    {
        if (tone == UiTone.Transparent) return Brushes.Transparent;
        var spec = specOverride ?? Current?.CurrentSpec ?? SentinelThemes.ObsidianGlass;
        var c = spec.Colors;
        var hex = tone switch
        {
            UiTone.Primary => c.Primary,
            UiTone.Secondary => c.Secondary,
            UiTone.Accent => c.Accent,
            UiTone.Info => c.Info,
            UiTone.Success => c.Success,
            UiTone.Warning => c.Warning,
            UiTone.Danger => c.Danger,
            UiTone.Muted or UiTone.Neutral => c.Neutral,
            UiTone.Subtle => c.TextDim,
            UiTone.Inverse => c.TextOnPrimary,
            _ => c.TextPrimary
        };
        return new SolidColorBrush(ParseColor(hex));
    }

    public static Color ParseColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return Colors.Transparent;
        return Color.TryParse(hex.Trim(), out var parsed) ? parsed : Colors.Transparent;
    }

    private static void SetColorAndBrush(IResourceDictionary res, string tokenName, string hex)
    {
        var color = ParseColor(hex);
        res[$"Sentinel.Color.{tokenName}"] = color;
        res[$"Sentinel.Brush.{tokenName}"] = new SolidColorBrush(color);
    }

    private static Thickness ParseThickness(string? value, Thickness fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        try
        {
            return Thickness.Parse(value);
        }
        catch
        {
            return fallback;
        }
    }
}
