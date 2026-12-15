using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.VisualTree;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.Attached;

/// <summary>
/// Reactive attached behavior translating semantic UiTone bindings into active theme brushes
/// and automatically refreshing controls whenever ThemeManager switches palettes at runtime.
/// </summary>
public static class ToneAssist
{
    public static readonly AttachedProperty<UiTone?> ForegroundToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("ForegroundTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> BackgroundToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("BackgroundTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> BorderToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("BorderTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> BadgeToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("BadgeTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> SolidBackgroundToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("SolidBackgroundTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> FillToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("FillTone", typeof(ToneAssist));

    public static readonly AttachedProperty<UiTone?> StrokeToneProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, UiTone?>("StrokeTone", typeof(ToneAssist));

    private static readonly AttachedProperty<bool> IsHookedProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, bool>("IsHooked", typeof(ToneAssist));

    private static readonly AttachedProperty<Action<UiThemeSpec>?> ThemeHandlerProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, Action<UiThemeSpec>?>("ThemeHandler", typeof(ToneAssist));

    static ToneAssist()
    {
        ForegroundToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        BackgroundToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        BorderToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        BadgeToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        SolidBackgroundToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        FillToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
        StrokeToneProperty.Changed.AddClassHandler<AvaloniaObject>((obj, _) => OnToneChanged(obj));
    }

    public static void SetForegroundTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(ForegroundToneProperty, value);
    public static UiTone? GetForegroundTone(AvaloniaObject obj) => obj.GetValue(ForegroundToneProperty);

    public static void SetBackgroundTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(BackgroundToneProperty, value);
    public static UiTone? GetBackgroundTone(AvaloniaObject obj) => obj.GetValue(BackgroundToneProperty);

    public static void SetBorderTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(BorderToneProperty, value);
    public static UiTone? GetBorderTone(AvaloniaObject obj) => obj.GetValue(BorderToneProperty);

    public static void SetBadgeTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(BadgeToneProperty, value);
    public static UiTone? GetBadgeTone(AvaloniaObject obj) => obj.GetValue(BadgeToneProperty);

    public static void SetSolidBackgroundTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(SolidBackgroundToneProperty, value);
    public static UiTone? GetSolidBackgroundTone(AvaloniaObject obj) => obj.GetValue(SolidBackgroundToneProperty);

    public static void SetFillTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(FillToneProperty, value);
    public static UiTone? GetFillTone(AvaloniaObject obj) => obj.GetValue(FillToneProperty);

    public static void SetStrokeTone(AvaloniaObject obj, UiTone? value) => obj.SetValue(StrokeToneProperty, value);
    public static UiTone? GetStrokeTone(AvaloniaObject obj) => obj.GetValue(StrokeToneProperty);

    private static void OnToneChanged(AvaloniaObject obj)
    {
        EnsureSubscribed(obj);
        ApplyAllTones(obj, null);
    }

    private static void EnsureSubscribed(AvaloniaObject obj)
    {
        if (obj.GetValue(IsHookedProperty)) return;
        obj.SetValue(IsHookedProperty, true);

        if (obj is Visual visual)
        {
            Action<UiThemeSpec> handler = spec => ApplyAllTones(obj, spec);
            obj.SetValue(ThemeHandlerProperty, handler);

            visual.AttachedToVisualTree += (_, _) =>
            {
                if (ThemeManager.Current is { } tm)
                {
                    tm.ThemeChanged -= handler;
                    tm.ThemeChanged += handler;
                }
                ApplyAllTones(obj, null);
            };

            visual.DetachedFromVisualTree += (_, _) =>
            {
                if (ThemeManager.Current is { } tm)
                {
                    tm.ThemeChanged -= handler;
                }
            };

            if (visual.IsAttachedToVisualTree() && ThemeManager.Current is { } currentTm)
            {
                currentTm.ThemeChanged -= handler;
                currentTm.ThemeChanged += handler;
            }
        }
    }

    private static void ApplyAllTones(AvaloniaObject obj, UiThemeSpec? spec)
    {
        var fgTone = GetForegroundTone(obj);
        if (fgTone.HasValue)
        {
            var brush = ThemeManager.ResolveForegroundBrush(fgTone.Value, spec);
            switch (obj)
            {
                case TextBlock tb:
                    tb.Foreground = brush;
                    break;
                case ContentControl cc:
                    cc.Foreground = brush;
                    break;
                case TemplatedControl tc:
                    tc.Foreground = brush;
                    break;
            }
        }

        var badgeTone = GetBadgeTone(obj);
        if (badgeTone.HasValue)
        {
            var bgBrush = ThemeManager.ResolveContainerBrush(badgeTone.Value, spec);
            var borderBrush = ThemeManager.ResolveBorderBrush(badgeTone.Value, spec);
            ApplyBackground(obj, bgBrush);
            ApplyBorderBrush(obj, borderBrush);
        }

        var bgTone = GetBackgroundTone(obj);
        if (bgTone.HasValue)
        {
            ApplyBackground(obj, ThemeManager.ResolveContainerBrush(bgTone.Value, spec));
        }

        var solidBgTone = GetSolidBackgroundTone(obj);
        if (solidBgTone.HasValue)
        {
            ApplyBackground(obj, ThemeManager.ResolveSolidBrush(solidBgTone.Value, spec));
        }

        var borderTone = GetBorderTone(obj);
        if (borderTone.HasValue)
        {
            ApplyBorderBrush(obj, ThemeManager.ResolveBorderBrush(borderTone.Value, spec));
        }

        var fillTone = GetFillTone(obj);
        if (fillTone.HasValue && obj is Shape shapeFill)
        {
            shapeFill.Fill = ThemeManager.ResolveSolidBrush(fillTone.Value, spec);
        }

        var strokeTone = GetStrokeTone(obj);
        if (strokeTone.HasValue && obj is Shape shapeStroke)
        {
            shapeStroke.Stroke = ThemeManager.ResolveBorderBrush(strokeTone.Value, spec);
        }
    }

    private static void ApplyBackground(AvaloniaObject obj, IBrush brush)
    {
        switch (obj)
        {
            case Border b:
                b.Background = brush;
                break;
            case TemplatedControl tc:
                tc.Background = brush;
                break;
            case Panel p:
                p.Background = brush;
                break;
        }
    }

    private static void ApplyBorderBrush(AvaloniaObject obj, IBrush brush)
    {
        switch (obj)
        {
            case Border b:
                b.BorderBrush = brush;
                break;
            case TemplatedControl tc:
                tc.BorderBrush = brush;
                break;
        }
    }
}
