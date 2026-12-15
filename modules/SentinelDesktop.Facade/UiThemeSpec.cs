using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SentinelDesktop.Facade;

public sealed class UiThemeDescriptor
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "obsidian_glass";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "Obsidian Glass";

    [JsonPropertyName("subtitle")]
    public string Subtitle { get; set; } = string.Empty;

    [JsonPropertyName("isDark")]
    public bool IsDark { get; set; } = true;

    [JsonPropertyName("surfaceStyle")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public UiSurfaceStyle SurfaceStyle { get; set; } = UiSurfaceStyle.ObsidianGlass;

    [JsonPropertyName("isExternal")]
    public bool IsExternal { get; set; }

    [JsonPropertyName("hasCustomShell")]
    public bool HasCustomShell { get; set; }
}

/// <summary>
/// Pure semantic palette schema with zero hardcoded hex literals in the Facade layer.
/// Concrete palettes are populated by DesignSystem themes or external themes/*/theme.json packs.
/// </summary>
public sealed class UiColorPalette
{
    [JsonPropertyName("bgWindow")] public string BgWindow { get; set; } = string.Empty;
    [JsonPropertyName("bgSidebar")] public string BgSidebar { get; set; } = string.Empty;
    [JsonPropertyName("bgSurface")] public string BgSurface { get; set; } = string.Empty;
    [JsonPropertyName("bgSurfaceHover")] public string BgSurfaceHover { get; set; } = string.Empty;
    [JsonPropertyName("bgSurfaceSub")] public string BgSurfaceSub { get; set; } = string.Empty;
    [JsonPropertyName("bgSurfaceInput")] public string BgSurfaceInput { get; set; } = string.Empty;
    [JsonPropertyName("bgShellOuter")] public string BgShellOuter { get; set; } = string.Empty;
    [JsonPropertyName("bgCodeLog")] public string BgCodeLog { get; set; } = string.Empty;

    [JsonPropertyName("borderSubtle")] public string BorderSubtle { get; set; } = string.Empty;
    [JsonPropertyName("borderDefault")] public string BorderDefault { get; set; } = string.Empty;
    [JsonPropertyName("borderHover")] public string BorderHover { get; set; } = string.Empty;
    [JsonPropertyName("borderHighlight")] public string BorderHighlight { get; set; } = string.Empty;
    [JsonPropertyName("borderShell")] public string BorderShell { get; set; } = string.Empty;
    [JsonPropertyName("borderInputFocus")] public string BorderInputFocus { get; set; } = string.Empty;

    [JsonPropertyName("textPrimary")] public string TextPrimary { get; set; } = string.Empty;
    [JsonPropertyName("textSecondary")] public string TextSecondary { get; set; } = string.Empty;
    [JsonPropertyName("textMuted")] public string TextMuted { get; set; } = string.Empty;
    [JsonPropertyName("textDim")] public string TextDim { get; set; } = string.Empty;
    [JsonPropertyName("textOnPrimary")] public string TextOnPrimary { get; set; } = string.Empty;
    [JsonPropertyName("textOnAccent")] public string TextOnAccent { get; set; } = string.Empty;

    [JsonPropertyName("primary")] public string Primary { get; set; } = string.Empty;
    [JsonPropertyName("primaryHover")] public string PrimaryHover { get; set; } = string.Empty;
    [JsonPropertyName("primaryContainer")] public string PrimaryContainer { get; set; } = string.Empty;

    [JsonPropertyName("secondary")] public string Secondary { get; set; } = string.Empty;
    [JsonPropertyName("secondaryContainer")] public string SecondaryContainer { get; set; } = string.Empty;

    [JsonPropertyName("accent")] public string Accent { get; set; } = string.Empty;
    [JsonPropertyName("accentHover")] public string AccentHover { get; set; } = string.Empty;
    [JsonPropertyName("accentContainer")] public string AccentContainer { get; set; } = string.Empty;

    [JsonPropertyName("info")] public string Info { get; set; } = string.Empty;
    [JsonPropertyName("infoBorder")] public string InfoBorder { get; set; } = string.Empty;
    [JsonPropertyName("infoContainer")] public string InfoContainer { get; set; } = string.Empty;

    [JsonPropertyName("success")] public string Success { get; set; } = string.Empty;
    [JsonPropertyName("successBorder")] public string SuccessBorder { get; set; } = string.Empty;
    [JsonPropertyName("successContainer")] public string SuccessContainer { get; set; } = string.Empty;

    [JsonPropertyName("warning")] public string Warning { get; set; } = string.Empty;
    [JsonPropertyName("warningBorder")] public string WarningBorder { get; set; } = string.Empty;
    [JsonPropertyName("warningContainer")] public string WarningContainer { get; set; } = string.Empty;

    [JsonPropertyName("danger")] public string Danger { get; set; } = string.Empty;
    [JsonPropertyName("dangerBorder")] public string DangerBorder { get; set; } = string.Empty;
    [JsonPropertyName("dangerContainer")] public string DangerContainer { get; set; } = string.Empty;

    [JsonPropertyName("neutral")] public string Neutral { get; set; } = string.Empty;
    [JsonPropertyName("neutralBorder")] public string NeutralBorder { get; set; } = string.Empty;
    [JsonPropertyName("neutralContainer")] public string NeutralContainer { get; set; } = string.Empty;

    [JsonPropertyName("navHoverBg")] public string NavHoverBg { get; set; } = string.Empty;
    [JsonPropertyName("navHoverBorder")] public string NavHoverBorder { get; set; } = string.Empty;
    [JsonPropertyName("navActiveBg")] public string NavActiveBg { get; set; } = string.Empty;
    [JsonPropertyName("navActiveBorder")] public string NavActiveBorder { get; set; } = string.Empty;

    [JsonPropertyName("segmentBg")] public string SegmentBg { get; set; } = string.Empty;
    [JsonPropertyName("segmentActiveBg")] public string SegmentActiveBg { get; set; } = string.Empty;
    [JsonPropertyName("segmentActiveBorder")] public string SegmentActiveBorder { get; set; } = string.Empty;
    [JsonPropertyName("segmentActiveText")] public string SegmentActiveText { get; set; } = string.Empty;

    [JsonPropertyName("heroIdleBg")] public string HeroIdleBg { get; set; } = string.Empty;
    [JsonPropertyName("heroIdleBorder")] public string HeroIdleBorder { get; set; } = string.Empty;
    [JsonPropertyName("heroIdleHoverBg")] public string HeroIdleHoverBg { get; set; } = string.Empty;
    [JsonPropertyName("heroIdleHoverBorder")] public string HeroIdleHoverBorder { get; set; } = string.Empty;
    [JsonPropertyName("heroConnectedBg")] public string HeroConnectedBg { get; set; } = string.Empty;
    [JsonPropertyName("heroConnectedBorder")] public string HeroConnectedBorder { get; set; } = string.Empty;

    [JsonPropertyName("shadowColor")] public string ShadowColor { get; set; } = string.Empty;
    [JsonPropertyName("overlayBackdrop")] public string OverlayBackdrop { get; set; } = string.Empty;

    [JsonPropertyName("mascotArmorTop")] public string MascotArmorTop { get; set; } = string.Empty;
    [JsonPropertyName("mascotArmorMid")] public string MascotArmorMid { get; set; } = string.Empty;
    [JsonPropertyName("mascotArmorBottom")] public string MascotArmorBottom { get; set; } = string.Empty;
    [JsonPropertyName("mascotHornFill")] public string MascotHornFill { get; set; } = string.Empty;
    [JsonPropertyName("mascotClampFill")] public string MascotClampFill { get; set; } = string.Empty;
    [JsonPropertyName("mascotVisorFill")] public string MascotVisorFill { get; set; } = string.Empty;
    [JsonPropertyName("mascotInactiveGlyph")] public string MascotInactiveGlyph { get; set; } = string.Empty;
}

public sealed class UiShapeTokens
{
    [JsonPropertyName("cardRadius")] public double CardRadius { get; set; } = 14;
    [JsonPropertyName("subCardRadius")] public double SubCardRadius { get; set; } = 10;
    [JsonPropertyName("buttonRadius")] public double ButtonRadius { get; set; } = 8;
    [JsonPropertyName("heroButtonRadius")] public double HeroButtonRadius { get; set; } = 12;
    [JsonPropertyName("inputRadius")] public double InputRadius { get; set; } = 8;
    [JsonPropertyName("badgeRadius")] public double BadgeRadius { get; set; } = 6;
}

public sealed class UiSpacingTokens
{
    [JsonPropertyName("cardPadding")] public string CardPadding { get; set; } = "18,16";
    [JsonPropertyName("subCardPadding")] public string SubCardPadding { get; set; } = "12,10";
    [JsonPropertyName("pageMargin")] public string PageMargin { get; set; } = "28,20,28,24";
}

public sealed class UiTypographyTokens
{
    [JsonPropertyName("bodyFontFamily")] public string BodyFontFamily { get; set; } = "Inter, Outfit, Segoe UI, Arial, sans-serif";
    [JsonPropertyName("monoFontFamily")] public string MonoFontFamily { get; set; } = "JetBrains Mono, Cascadia Mono, Consolas, monospace";
}

public sealed class UiThemeSpec
{
    [JsonPropertyName("id")] public string Id { get; set; } = "obsidian_glass";
    [JsonPropertyName("name")] public string Name { get; set; } = "Obsidian Glass";
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("isDark")] public bool IsDark { get; set; } = true;
    [JsonPropertyName("surfaceStyle")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public UiSurfaceStyle SurfaceStyle { get; set; } = UiSurfaceStyle.ObsidianGlass;

    [JsonPropertyName("layoutPackId")] public string? LayoutPackId { get; set; }
    [JsonPropertyName("colors")] public UiColorPalette Colors { get; set; } = new();
    [JsonPropertyName("shapes")] public UiShapeTokens Shapes { get; set; } = new();
    [JsonPropertyName("spacing")] public UiSpacingTokens Spacing { get; set; } = new();
    [JsonPropertyName("typography")] public UiTypographyTokens Typography { get; set; } = new();

    [JsonIgnore] public bool IsExternal { get; set; }
}
