using System;
using System.Collections.Generic;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.Themes;

/// <summary>
/// Single source of truth for all built-in Sentinel Desktop color palettes and design tokens.
/// Aligned with x-prox (Android Compose DesignSystem) and panel/frontend/themes/.
/// </summary>
public static class SentinelThemes
{
    public static readonly UiThemeSpec ObsidianGlass = CreateObsidianGlass();
    public static readonly UiThemeSpec CyberpunkDark = CreateCyberpunkDark();
    public static readonly UiThemeSpec MinimalBlueprint = CreateMinimalBlueprint();
    public static readonly UiThemeSpec LightClean = CreateLightClean();

    public static IReadOnlyList<UiThemeSpec> BuiltInThemes { get; } = new[]
    {
        ObsidianGlass,
        CyberpunkDark,
        MinimalBlueprint,
        LightClean
    };

    public static UiThemeSpec CloneSpec(UiThemeSpec source)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(source);
        var copy = System.Text.Json.JsonSerializer.Deserialize<UiThemeSpec>(json) ?? CreateObsidianGlass();
        copy.IsExternal = source.IsExternal;
        return copy;
    }

    public static UiThemeSpec NormalizeSpec(UiThemeSpec? spec)
    {
        if (spec == null) return CloneSpec(ObsidianGlass);

        var baseline = spec.IsDark ? ObsidianGlass : LightClean;
        var result = CloneSpec(spec);

        result.Id = string.IsNullOrWhiteSpace(result.Id) ? "custom_theme" : result.Id.Trim();
        result.Name = string.IsNullOrWhiteSpace(result.Name) ? result.Id : result.Name.Trim();
        result.Colors ??= new UiColorPalette();
        result.Shapes ??= CloneShapes(baseline.Shapes);
        result.Spacing ??= CloneSpacing(baseline.Spacing);
        result.Typography ??= CloneTypography(baseline.Typography);

        var target = result.Colors;
        var src = baseline.Colors;

        target.BgWindow = Fill(target.BgWindow, src.BgWindow);
        target.BgSidebar = Fill(target.BgSidebar, src.BgSidebar);
        target.BgSurface = Fill(target.BgSurface, src.BgSurface);
        target.BgSurfaceHover = Fill(target.BgSurfaceHover, src.BgSurfaceHover);
        target.BgSurfaceSub = Fill(target.BgSurfaceSub, src.BgSurfaceSub);
        target.BgSurfaceInput = Fill(target.BgSurfaceInput, src.BgSurfaceInput);
        target.BgShellOuter = Fill(target.BgShellOuter, src.BgShellOuter);
        target.BgCodeLog = Fill(target.BgCodeLog, src.BgCodeLog);

        target.BorderSubtle = Fill(target.BorderSubtle, src.BorderSubtle);
        target.BorderDefault = Fill(target.BorderDefault, src.BorderDefault);
        target.BorderHover = Fill(target.BorderHover, src.BorderHover);
        target.BorderHighlight = Fill(target.BorderHighlight, src.BorderHighlight);
        target.BorderShell = Fill(target.BorderShell, src.BorderShell);
        target.BorderInputFocus = Fill(target.BorderInputFocus, src.BorderInputFocus);

        target.TextPrimary = Fill(target.TextPrimary, src.TextPrimary);
        target.TextSecondary = Fill(target.TextSecondary, src.TextSecondary);
        target.TextMuted = Fill(target.TextMuted, src.TextMuted);
        target.TextDim = Fill(target.TextDim, src.TextDim);
        target.TextOnPrimary = Fill(target.TextOnPrimary, src.TextOnPrimary);
        target.TextOnAccent = Fill(target.TextOnAccent, src.TextOnAccent);

        target.Primary = Fill(target.Primary, src.Primary);
        target.PrimaryHover = Fill(target.PrimaryHover, src.PrimaryHover);
        target.PrimaryContainer = Fill(target.PrimaryContainer, src.PrimaryContainer);

        target.Secondary = Fill(target.Secondary, src.Secondary);
        target.SecondaryContainer = Fill(target.SecondaryContainer, src.SecondaryContainer);

        target.Accent = Fill(target.Accent, src.Accent);
        target.AccentHover = Fill(target.AccentHover, src.AccentHover);
        target.AccentContainer = Fill(target.AccentContainer, src.AccentContainer);

        target.Info = Fill(target.Info, src.Info);
        target.InfoBorder = Fill(target.InfoBorder, src.InfoBorder);
        target.InfoContainer = Fill(target.InfoContainer, src.InfoContainer);

        target.Success = Fill(target.Success, src.Success);
        target.SuccessBorder = Fill(target.SuccessBorder, src.SuccessBorder);
        target.SuccessContainer = Fill(target.SuccessContainer, src.SuccessContainer);

        target.Warning = Fill(target.Warning, src.Warning);
        target.WarningBorder = Fill(target.WarningBorder, src.WarningBorder);
        target.WarningContainer = Fill(target.WarningContainer, src.WarningContainer);

        target.Danger = Fill(target.Danger, src.Danger);
        target.DangerBorder = Fill(target.DangerBorder, src.DangerBorder);
        target.DangerContainer = Fill(target.DangerContainer, src.DangerContainer);

        target.Neutral = Fill(target.Neutral, src.Neutral);
        target.NeutralBorder = Fill(target.NeutralBorder, src.NeutralBorder);
        target.NeutralContainer = Fill(target.NeutralContainer, src.NeutralContainer);

        target.NavHoverBg = Fill(target.NavHoverBg, src.NavHoverBg);
        target.NavHoverBorder = Fill(target.NavHoverBorder, src.NavHoverBorder);
        target.NavActiveBg = Fill(target.NavActiveBg, src.NavActiveBg);
        target.NavActiveBorder = Fill(target.NavActiveBorder, src.NavActiveBorder);

        target.SegmentBg = Fill(target.SegmentBg, src.SegmentBg);
        target.SegmentActiveBg = Fill(target.SegmentActiveBg, src.SegmentActiveBg);
        target.SegmentActiveBorder = Fill(target.SegmentActiveBorder, src.SegmentActiveBorder);
        target.SegmentActiveText = Fill(target.SegmentActiveText, src.SegmentActiveText);

        target.HeroIdleBg = Fill(target.HeroIdleBg, src.HeroIdleBg);
        target.HeroIdleBorder = Fill(target.HeroIdleBorder, src.HeroIdleBorder);
        target.HeroIdleHoverBg = Fill(target.HeroIdleHoverBg, src.HeroIdleHoverBg);
        target.HeroIdleHoverBorder = Fill(target.HeroIdleHoverBorder, src.HeroIdleHoverBorder);
        target.HeroConnectedBg = Fill(target.HeroConnectedBg, src.HeroConnectedBg);
        target.HeroConnectedBorder = Fill(target.HeroConnectedBorder, src.HeroConnectedBorder);

        target.ShadowColor = Fill(target.ShadowColor, src.ShadowColor);
        target.OverlayBackdrop = Fill(target.OverlayBackdrop, src.OverlayBackdrop);

        target.MascotArmorTop = Fill(target.MascotArmorTop, src.MascotArmorTop);
        target.MascotArmorMid = Fill(target.MascotArmorMid, src.MascotArmorMid);
        target.MascotArmorBottom = Fill(target.MascotArmorBottom, src.MascotArmorBottom);
        target.MascotHornFill = Fill(target.MascotHornFill, src.MascotHornFill);
        target.MascotClampFill = Fill(target.MascotClampFill, src.MascotClampFill);
        target.MascotVisorFill = Fill(target.MascotVisorFill, src.MascotVisorFill);
        target.MascotInactiveGlyph = Fill(target.MascotInactiveGlyph, src.MascotInactiveGlyph);

        result.Typography.BodyFontFamily = Fill(result.Typography.BodyFontFamily, baseline.Typography.BodyFontFamily);
        result.Typography.MonoFontFamily = Fill(result.Typography.MonoFontFamily, baseline.Typography.MonoFontFamily);
        result.Spacing.CardPadding = Fill(result.Spacing.CardPadding, baseline.Spacing.CardPadding);
        result.Spacing.SubCardPadding = Fill(result.Spacing.SubCardPadding, baseline.Spacing.SubCardPadding);
        result.Spacing.PageMargin = Fill(result.Spacing.PageMargin, baseline.Spacing.PageMargin);

        return result;
    }

    private static string Fill(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static UiShapeTokens CloneShapes(UiShapeTokens s) => new()
    {
        CardRadius = s.CardRadius,
        SubCardRadius = s.SubCardRadius,
        ButtonRadius = s.ButtonRadius,
        HeroButtonRadius = s.HeroButtonRadius,
        InputRadius = s.InputRadius,
        BadgeRadius = s.BadgeRadius
    };

    private static UiSpacingTokens CloneSpacing(UiSpacingTokens s) => new()
    {
        CardPadding = s.CardPadding,
        SubCardPadding = s.SubCardPadding,
        PageMargin = s.PageMargin
    };

    private static UiTypographyTokens CloneTypography(UiTypographyTokens t) => new()
    {
        BodyFontFamily = t.BodyFontFamily,
        MonoFontFamily = t.MonoFontFamily
    };

    private static UiThemeSpec CreateObsidianGlass() => new()
    {
        Id = "obsidian_glass",
        Name = "Obsidian Glass",
        Description = "Современный дизайн панели и Android: графитовое стекло, сетка 24px и Linear Indigo",
        IsDark = true,
        SurfaceStyle = UiSurfaceStyle.ObsidianGlass,
        LayoutPackId = "default",
        Colors = new UiColorPalette
        {
            BgWindow = "#0C0D11",
            BgSidebar = "#D60D0E13",
            BgSurface = "#B815161C",
            BgSurfaceHover = "#D622242E",
            BgSurfaceSub = "#A60B0C10",
            BgSurfaceInput = "#B808090D",
            BgShellOuter = "#4008090D",
            BgCodeLog = "#CC06070A",

            BorderSubtle = "#17FFFFFF",
            BorderDefault = "#1CFFFFFF",
            BorderHover = "#33FFFFFF",
            BorderHighlight = "#668A92E6",
            BorderShell = "#17FFFFFF",
            BorderInputFocus = "#5E6AD2",

            TextPrimary = "#FFFFFF",
            TextSecondary = "#E8E9EF",
            TextMuted = "#9FA3B2",
            TextDim = "#6B7080",
            TextOnPrimary = "#FFFFFF",
            TextOnAccent = "#FFFFFF",

            Primary = "#5E6AD2",
            PrimaryHover = "#6975E0",
            PrimaryContainer = "#295E6AD2",

            Secondary = "#38BDF8",
            SecondaryContainer = "#2438BDF8",

            Accent = "#5E6AD2",
            AccentHover = "#8A92E6",
            AccentContainer = "#2E8A92E6",

            Info = "#38BDF8",
            InfoBorder = "#5938BDF8",
            InfoContainer = "#2438BDF8",

            Success = "#38B266",
            SuccessBorder = "#7338B266",
            SuccessContainer = "#2638B266",

            Warning = "#D99A2B",
            WarningBorder = "#73D99A2B",
            WarningContainer = "#26D99A2B",

            Danger = "#E0453F",
            DangerBorder = "#73E0453F",
            DangerContainer = "#26E0453F",

            Neutral = "#9FA3B2",
            NeutralBorder = "#1CFFFFFF",
            NeutralContainer = "#A612141B",

            NavHoverBg = "#0DFFFFFF",
            NavHoverBorder = "#14FFFFFF",
            NavActiveBg = "#17FFFFFF",
            NavActiveBorder = "#1FFFFFFF",

            SegmentBg = "#A608090D",
            SegmentActiveBg = "#3D5E6AD2",
            SegmentActiveBorder = "#598A92E6",
            SegmentActiveText = "#FFFFFF",

            HeroIdleBg = "#295E6AD2",
            HeroIdleBorder = "#8A92E6",
            HeroIdleHoverBg = "#406975E0",
            HeroIdleHoverBorder = "#A5ACFF",
            HeroConnectedBg = "#2638B266",
            HeroConnectedBorder = "#38B266",

            ShadowColor = "#5C000000",
            OverlayBackdrop = "#D105060A",

            MascotArmorTop = "#1C1E28",
            MascotArmorMid = "#12141B",
            MascotArmorBottom = "#08090D",
            MascotHornFill = "#22242E",
            MascotClampFill = "#22242E",
            MascotVisorFill = "#CC05060A",
            MascotInactiveGlyph = "#308A92E6"
        },
        Shapes = new UiShapeTokens
        {
            CardRadius = 14,
            SubCardRadius = 10,
            ButtonRadius = 8,
            HeroButtonRadius = 12,
            InputRadius = 8,
            BadgeRadius = 6
        },
        Spacing = new UiSpacingTokens
        {
            CardPadding = "18,16",
            SubCardPadding = "12,10",
            PageMargin = "28,20,28,24"
        },
        Typography = new UiTypographyTokens
        {
            BodyFontFamily = "Inter, Outfit, Segoe UI, Arial, sans-serif",
            MonoFontFamily = "JetBrains Mono, Cascadia Mono, Consolas, monospace"
        }
    };

    private static UiThemeSpec CreateCyberpunkDark() => new()
    {
        Id = "cyberpunk_dark",
        Name = "Cosmic Cyberpunk",
        Description = "Двойной кант, глубокий космос, электрический фиолетовый и Cyber Cyan",
        IsDark = true,
        SurfaceStyle = UiSurfaceStyle.DoubleBezel,
        LayoutPackId = "default",
        Colors = new UiColorPalette
        {
            BgWindow = "#06060A",
            BgSidebar = "#E608061A",
            BgSurface = "#0D0D15",
            BgSurfaceHover = "#141422",
            BgSurfaceSub = "#0B0B14",
            BgSurfaceInput = "#080810",
            BgShellOuter = "#990A0A14",
            BgCodeLog = "#040408",

            BorderSubtle = "#14FFFFFF",
            BorderDefault = "#24FFFFFF",
            BorderHover = "#738B5CF6",
            BorderHighlight = "#8B5CF6",
            BorderShell = "#16FFFFFF",
            BorderInputFocus = "#06B6D4",

            TextPrimary = "#F8FAFC",
            TextSecondary = "#CBD5E1",
            TextMuted = "#64748B",
            TextDim = "#475569",
            TextOnPrimary = "#FFFFFF",
            TextOnAccent = "#FFFFFF",

            Primary = "#8B5CF6",
            PrimaryHover = "#A78BFA",
            PrimaryContainer = "#2E1065",

            Secondary = "#06B6D4",
            SecondaryContainer = "#083344",

            Accent = "#6366F1",
            AccentHover = "#C084FC",
            AccentContainer = "#2A1659",

            Info = "#06B6D4",
            InfoBorder = "#0891B2",
            InfoContainer = "#083344",

            Success = "#10B981",
            SuccessBorder = "#059669",
            SuccessContainer = "#064E3B",

            Warning = "#F59E0B",
            WarningBorder = "#D97706",
            WarningContainer = "#451A03",

            Danger = "#F43F5E",
            DangerBorder = "#E11D48",
            DangerContainer = "#4C0519",

            Neutral = "#64748B",
            NeutralBorder = "#1E293B",
            NeutralContainer = "#131320",

            NavHoverBg = "#121222",
            NavHoverBorder = "#242442",
            NavActiveBg = "#1A1636",
            NavActiveBorder = "#738B5CF6",

            SegmentBg = "#080810",
            SegmentActiveBg = "#0E3B4A",
            SegmentActiveBorder = "#06B6D4",
            SegmentActiveText = "#22D3EE",

            HeroIdleBg = "#241447",
            HeroIdleBorder = "#8B5CF6",
            HeroIdleHoverBg = "#341B69",
            HeroIdleHoverBorder = "#A78BFA",
            HeroConnectedBg = "#064E3B",
            HeroConnectedBorder = "#10B981",

            ShadowColor = "#75000000",
            OverlayBackdrop = "#CC04040A",

            MascotArmorTop = "#161626",
            MascotArmorMid = "#0D0D1A",
            MascotArmorBottom = "#06060D",
            MascotHornFill = "#1F1F36",
            MascotClampFill = "#1F1F36",
            MascotVisorFill = "#D004040A",
            MascotInactiveGlyph = "#308B5CF6"
        },
        Shapes = new UiShapeTokens
        {
            CardRadius = 18,
            SubCardRadius = 14,
            ButtonRadius = 12,
            HeroButtonRadius = 22,
            InputRadius = 10,
            BadgeRadius = 8
        },
        Spacing = new UiSpacingTokens
        {
            CardPadding = "20,18",
            SubCardPadding = "14,12",
            PageMargin = "28,20,28,24"
        },
        Typography = new UiTypographyTokens
        {
            BodyFontFamily = "Outfit, Inter, Segoe UI, Arial, sans-serif",
            MonoFontFamily = "JetBrains Mono, Cascadia Mono, Consolas, monospace"
        }
    };

    private static UiThemeSpec CreateMinimalBlueprint() => new()
    {
        Id = "minimal_blueprint",
        Name = "Minimal Blueprint",
        Description = "Чёткая инженерная сетка, верхняя навигация и акценты Sky Blue",
        IsDark = true,
        SurfaceStyle = UiSurfaceStyle.MinimalOutline,
        LayoutPackId = "minimal_blueprint",
        Colors = new UiColorPalette
        {
            BgWindow = "#090D16",
            BgSidebar = "#F0090D16",
            BgSurface = "#E00F172A",
            BgSurfaceHover = "#F2141E36",
            BgSurfaceSub = "#EB0B1120",
            BgSurfaceInput = "#0B1120",
            BgShellOuter = "#330B1120",
            BgCodeLog = "#060A12",

            BorderSubtle = "#2E38BDF8",
            BorderDefault = "#4538BDF8",
            BorderHover = "#8C38BDF8",
            BorderHighlight = "#38BDF8",
            BorderShell = "#2E38BDF8",
            BorderInputFocus = "#38BDF8",

            TextPrimary = "#F8FAFC",
            TextSecondary = "#CBD5E1",
            TextMuted = "#94A3B8",
            TextDim = "#64748B",
            TextOnPrimary = "#FFFFFF",
            TextOnAccent = "#090D16",

            Primary = "#0EA5E9",
            PrimaryHover = "#38BDF8",
            PrimaryContainer = "#1E0EA5E9",

            Secondary = "#38BDF8",
            SecondaryContainer = "#1E38BDF8",

            Accent = "#0284C7",
            AccentHover = "#38BDF8",
            AccentContainer = "#2438BDF8",

            Info = "#38BDF8",
            InfoBorder = "#8C38BDF8",
            InfoContainer = "#1E38BDF8",

            Success = "#10B981",
            SuccessBorder = "#059669",
            SuccessContainer = "#1F10B981",

            Warning = "#F59E0B",
            WarningBorder = "#D97706",
            WarningContainer = "#1FF59E0B",

            Danger = "#F43F5E",
            DangerBorder = "#E11D48",
            DangerContainer = "#1FF43F5E",

            Neutral = "#94A3B8",
            NeutralBorder = "#2E38BDF8",
            NeutralContainer = "#111A2E",

            NavHoverBg = "#141E36",
            NavHoverBorder = "#4538BDF8",
            NavActiveBg = "#240EA5E9",
            NavActiveBorder = "#38BDF8",

            SegmentBg = "#0B1120",
            SegmentActiveBg = "#240EA5E9",
            SegmentActiveBorder = "#38BDF8",
            SegmentActiveText = "#FFFFFF",

            HeroIdleBg = "#1E0EA5E9",
            HeroIdleBorder = "#38BDF8",
            HeroIdleHoverBg = "#330EA5E9",
            HeroIdleHoverBorder = "#7DD3FC",
            HeroConnectedBg = "#1F10B981",
            HeroConnectedBorder = "#10B981",

            ShadowColor = "#30000000",
            OverlayBackdrop = "#C0090D16",

            MascotArmorTop = "#141E36",
            MascotArmorMid = "#0F172A",
            MascotArmorBottom = "#090D16",
            MascotHornFill = "#1E293B",
            MascotClampFill = "#1E293B",
            MascotVisorFill = "#CC090D16",
            MascotInactiveGlyph = "#3038BDF8"
        },
        Shapes = new UiShapeTokens
        {
            CardRadius = 8,
            SubCardRadius = 6,
            ButtonRadius = 6,
            HeroButtonRadius = 8,
            InputRadius = 6,
            BadgeRadius = 4
        },
        Spacing = new UiSpacingTokens
        {
            CardPadding = "16,14",
            SubCardPadding = "12,10",
            PageMargin = "24,18,24,22"
        },
        Typography = new UiTypographyTokens
        {
            BodyFontFamily = "Inter, Outfit, Segoe UI, Arial, sans-serif",
            MonoFontFamily = "JetBrains Mono, Cascadia Mono, Consolas, monospace"
        }
    };

    private static UiThemeSpec CreateLightClean() => new()
    {
        Id = "light_clean",
        Name = "Light Clean",
        Description = "Светлый минимализм с высокой читаемостью и акцентами Indigo",
        IsDark = false,
        SurfaceStyle = UiSurfaceStyle.CleanLight,
        LayoutPackId = "default",
        Colors = new UiColorPalette
        {
            BgWindow = "#F1F5F9",
            BgSidebar = "#FAFFFFFF",
            BgSurface = "#FFFFFF",
            BgSurfaceHover = "#F8FAFC",
            BgSurfaceSub = "#F8FAFC",
            BgSurfaceInput = "#F8FAFC",
            BgShellOuter = "#80F1F5F9",
            BgCodeLog = "#F8FAFC",

            BorderSubtle = "#1F0F172A",
            BorderDefault = "#CBD5E1",
            BorderHover = "#804F46E5",
            BorderHighlight = "#4F46E5",
            BorderShell = "#CBD5E1",
            BorderInputFocus = "#4F46E5",

            TextPrimary = "#0F172A",
            TextSecondary = "#334155",
            TextMuted = "#64748B",
            TextDim = "#94A3B8",
            TextOnPrimary = "#FFFFFF",
            TextOnAccent = "#FFFFFF",

            Primary = "#4F46E5",
            PrimaryHover = "#6366F1",
            PrimaryContainer = "#E0E7FF",

            Secondary = "#0891B2",
            SecondaryContainer = "#CFFAFE",

            Accent = "#6366F1",
            AccentHover = "#4F46E5",
            AccentContainer = "#EEF2FF",

            Info = "#0891B2",
            InfoBorder = "#06B6D4",
            InfoContainer = "#ECFEFF",

            Success = "#059669",
            SuccessBorder = "#10B981",
            SuccessContainer = "#D1FAE5",

            Warning = "#D97706",
            WarningBorder = "#F59E0B",
            WarningContainer = "#FEF3C7",

            Danger = "#E11D48",
            DangerBorder = "#F43F5E",
            DangerContainer = "#FFE4E6",

            Neutral = "#64748B",
            NeutralBorder = "#CBD5E1",
            NeutralContainer = "#E2E8F0",

            NavHoverBg = "#F1F5F9",
            NavHoverBorder = "#CBD5E1",
            NavActiveBg = "#EEF2FF",
            NavActiveBorder = "#804F46E5",

            SegmentBg = "#E2E8F0",
            SegmentActiveBg = "#FFFFFF",
            SegmentActiveBorder = "#4F46E5",
            SegmentActiveText = "#4F46E5",

            HeroIdleBg = "#EEF2FF",
            HeroIdleBorder = "#4F46E5",
            HeroIdleHoverBg = "#E0E7FF",
            HeroIdleHoverBorder = "#4338CA",
            HeroConnectedBg = "#D1FAE5",
            HeroConnectedBorder = "#059669",

            ShadowColor = "#1F0F172A",
            OverlayBackdrop = "#800F172A",

            MascotArmorTop = "#E2E8F0",
            MascotArmorMid = "#CBD5E1",
            MascotArmorBottom = "#94A3B8",
            MascotHornFill = "#64748B",
            MascotClampFill = "#64748B",
            MascotVisorFill = "#DC0F172A",
            MascotInactiveGlyph = "#404F46E5"
        },
        Shapes = new UiShapeTokens
        {
            CardRadius = 16,
            SubCardRadius = 14,
            ButtonRadius = 12,
            HeroButtonRadius = 16,
            InputRadius = 10,
            BadgeRadius = 8
        },
        Spacing = new UiSpacingTokens
        {
            CardPadding = "18,16",
            SubCardPadding = "12,10",
            PageMargin = "28,20,28,24"
        },
        Typography = new UiTypographyTokens
        {
            BodyFontFamily = "Inter, Outfit, Segoe UI, Arial, sans-serif",
            MonoFontFamily = "JetBrains Mono, Cascadia Mono, Consolas, monospace"
        }
    };
}
