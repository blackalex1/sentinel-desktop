using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SentinelDesktop.DesignSystem.ThemeHost;
using SentinelDesktop.Facade;

namespace SentinelDesktop.DesignSystem.Controls;

/// <summary>
/// Semantic status pill powered by UiTone, automatically switching colors when ThemeManager changes.
/// </summary>
public class SentinelBadge : Border
{
    public static readonly StyledProperty<UiTone> ToneProperty =
        AvaloniaProperty.Register<SentinelBadge, UiTone>(nameof(Tone), UiTone.Neutral);

    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<SentinelBadge, string>(nameof(Text), string.Empty);

    public UiTone Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private readonly TextBlock _label;
    private Action<UiThemeSpec>? _themeHandler;

    static SentinelBadge()
    {
        ToneProperty.Changed.AddClassHandler<SentinelBadge>((b, _) => b.ApplyTone(null));
        TextProperty.Changed.AddClassHandler<SentinelBadge>((b, e) => b._label.Text = e.NewValue as string ?? string.Empty);
    }

    public SentinelBadge()
    {
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 4);

        _label = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Child = _label;
        ApplyTone(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _themeHandler ??= spec => ApplyTone(spec);
        if (ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
            ThemeManager.Current.ThemeChanged += _themeHandler;
        }
        ApplyTone(null);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_themeHandler != null && ThemeManager.Current != null)
        {
            ThemeManager.Current.ThemeChanged -= _themeHandler;
        }
    }

    private void ApplyTone(UiThemeSpec? specOverride)
    {
        var spec = specOverride ?? ThemeManager.Current?.CurrentSpec;
        if (spec != null)
        {
            CornerRadius = new CornerRadius(spec.Shapes.BadgeRadius);
        }

        Background = ThemeManager.ResolveContainerBrush(Tone, spec);
        BorderBrush = ThemeManager.ResolveBorderBrush(Tone, spec);
        _label.Foreground = ThemeManager.ResolveForegroundBrush(Tone, spec);
    }
}
