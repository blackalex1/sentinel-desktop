using Avalonia.Markup.Xaml;

namespace SentinelDesktop.DesignSystem.Styles;

public partial class DesignSystemStyles : Avalonia.Styling.Styles
{
    public DesignSystemStyles()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
