using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.DesignSystem.Themes;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.Controls;

/// <summary>
/// Fullscreen theme-aware ambient canvas aligned with Panel Obsidian Glass &amp; Android SentinelBackground:
/// paints subtle radial glows and a 24px/28px architectural grid without hardcoded hex literals.
/// </summary>
public sealed class SentinelBackdrop : Control
{
    private Action<UiThemeSpec>? _themeHandler;

    public SentinelBackdrop()
    {
        IsHitTestVisible = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _themeHandler ??= _ => InvalidateVisual();
        if (ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
            ThemeManager.Current.ThemeChanged += _themeHandler;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_themeHandler != null && ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
        }
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        var spec = ThemeManager.Current?.CurrentSpec ?? SentinelThemes.ObsidianGlass;
        var c = spec.Colors;

        var bg = ThemeManager.ParseColor(c.BgWindow);
        context.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, w, h));

        var primary = ThemeManager.ParseColor(c.Primary);
        var success = ThemeManager.ParseColor(c.Success);
        var secondary = ThemeManager.ParseColor(c.Secondary);
        var accentHover = ThemeManager.ParseColor(c.AccentHover);
        var ink = ThemeManager.ParseColor(c.TextPrimary);

        var maxDim = Math.Max(w, h);

        switch (spec.SurfaceStyle)
        {
            case UiSurfaceStyle.ObsidianGlass:
                DrawRadialGlow(context, new Point(w * 0.14, h * 0.12), maxDim * 0.56, WithAlpha(primary, 46));
                DrawRadialGlow(context, new Point(w * 0.84, h * 0.22), maxDim * 0.48, WithAlpha(success, 28));
                DrawRadialGlow(context, new Point(w * 0.52, h * 0.92), maxDim * 0.52, WithAlpha(accentHover, 30));
                DrawGrid(context, w, h, 24.0, WithAlpha(ink, 8));
                break;

            case UiSurfaceStyle.DoubleBezel:
                DrawRadialGlow(context, new Point(w * 0.5, 0), w * 0.80, WithAlpha(primary, 40));
                DrawRadialGlow(context, new Point(w * 0.88, h * 0.82), maxDim * 0.44, WithAlpha(secondary, 22));
                break;

            case UiSurfaceStyle.MinimalOutline:
                DrawRadialGlow(context, new Point(w * 0.5, 0), w * 0.72, WithAlpha(primary, 24));
                DrawGrid(context, w, h, 28.0, WithAlpha(secondary, 11));
                break;

            case UiSurfaceStyle.CleanLight:
                DrawRadialGlow(context, new Point(w * 0.5, 0), w * 0.75, WithAlpha(primary, 14));
                break;
        }
    }

    private static void DrawRadialGlow(DrawingContext context, Point center, double radius, Color innerColor)
    {
        if (radius <= 0) return;
        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(center.X, center.Y, RelativeUnit.Absolute),
            GradientOrigin = new RelativePoint(center.X, center.Y, RelativeUnit.Absolute),
            RadiusX = new RelativeScalar(radius, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(radius, RelativeUnit.Absolute),
            GradientStops =
            {
                new GradientStop(innerColor, 0.0),
                new GradientStop(WithAlpha(innerColor, (byte)(innerColor.A / 3)), 0.48),
                new GradientStop(WithAlpha(innerColor, 0), 1.0)
            }
        };
        context.DrawRectangle(brush, null, new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2));
    }

    private static void DrawGrid(DrawingContext context, double w, double h, double step, Color lineColor)
    {
        if (step <= 0) return;
        var pen = new Pen(new SolidColorBrush(lineColor), 1.0);
        for (double x = 0; x <= w; x += step)
        {
            context.DrawLine(pen, new Point(x, 0), new Point(x, h));
        }
        for (double y = 0; y <= h; y += step)
        {
            context.DrawLine(pen, new Point(0, y), new Point(w, y));
        }
    }

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
}
