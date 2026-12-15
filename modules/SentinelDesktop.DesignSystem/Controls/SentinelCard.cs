using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.Controls;

/// <summary>
/// Theme-aware surface card primitive adapting automatically to active UiSurfaceStyle
/// (ObsidianGlass, DoubleBezel, MinimalOutline, CleanLight).
/// </summary>
public class SentinelCard : Border
{
    public static readonly StyledProperty<bool> IsSubSurfaceProperty =
        AvaloniaProperty.Register<SentinelCard, bool>(nameof(IsSubSurface));

    public bool IsSubSurface
    {
        get => GetValue(IsSubSurfaceProperty);
        set => SetValue(IsSubSurfaceProperty, value);
    }

    private Action<UiThemeSpec>? _themeHandler;

    static SentinelCard()
    {
        IsSubSurfaceProperty.Changed.AddClassHandler<SentinelCard>((card, _) => card.ApplySurfaceStyle(null));
    }

    public SentinelCard()
    {
        ApplySurfaceStyle(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _themeHandler ??= spec => ApplySurfaceStyle(spec);
        if (ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
            ThemeManager.Current.ThemeChanged += _themeHandler;
        }
        ApplySurfaceStyle(null);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_themeHandler != null && ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
        }
    }

    private void ApplySurfaceStyle(UiThemeSpec? specOverride)
    {
        var spec = specOverride ?? ThemeManager.Current?.CurrentSpec;
        if (spec == null) return;

        var c = spec.Colors;
        CornerRadius = new CornerRadius(IsSubSurface ? spec.Shapes.SubCardRadius : spec.Shapes.CardRadius);
        Background = new SolidColorBrush(ThemeManager.ParseColor(IsSubSurface ? c.BgSurfaceSub : c.BgSurface));

        BorderBrush = new SolidColorBrush(ThemeManager.ParseColor(
            spec.SurfaceStyle == UiSurfaceStyle.MinimalOutline ? c.BorderDefault : c.BorderSubtle));

        BorderThickness = spec.SurfaceStyle switch
        {
            UiSurfaceStyle.DoubleBezel => new Thickness(1.5),
            UiSurfaceStyle.MinimalOutline => new Thickness(1),
            UiSurfaceStyle.CleanLight => new Thickness(1),
            _ => new Thickness(1)
        };

        var shadowColor = ThemeManager.ParseColor(c.ShadowColor);
        var inkColor = ThemeManager.ParseColor(c.TextPrimary);
        var rimColor = Color.FromArgb(spec.IsDark ? (byte)18 : (byte)160, inkColor.R, inkColor.G, inkColor.B);
        BoxShadow = spec.SurfaceStyle switch
        {
            UiSurfaceStyle.ObsidianGlass => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 10, Blur = 28, Color = shadowColor },
                new[] { new BoxShadow { IsInset = true, OffsetX = 0, OffsetY = 1, Blur = 0, Color = rimColor } }),
            UiSurfaceStyle.DoubleBezel => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 12, Blur = 30, Color = shadowColor }),
            UiSurfaceStyle.CleanLight => new BoxShadows(
                new BoxShadow { OffsetX = 0, OffsetY = 4, Blur = 14, Color = shadowColor }),
            _ => default
        };
    }
}
