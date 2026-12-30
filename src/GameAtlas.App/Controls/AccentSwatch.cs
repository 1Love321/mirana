using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace GameAtlas.App.Controls;

/// <summary>#456: one colour in Settings › Appearance › Accent colour: the fill with text on it.</summary>
public static class AccentSwatch
{
    public static FrameworkElement Draw(AccentInfo accent) => new Border
    {
        Width = 160, Height = 80, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Accent.Rgb(accent.Fill)),
        Child = new TextBlock
        {
            Text = "Aa", FontFamily = TypeScale.UiFont, FontSize = 36, Foreground = new SolidColorBrush(Accent.Rgb(accent.Ink)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };
}
