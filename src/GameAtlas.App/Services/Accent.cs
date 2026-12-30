using GameAtlas.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>
/// #232, #456: the player's accent colour (<see cref="AccentColours"/>). <see cref="Fill"/> is for surfaces (toggles when
/// on, slider and progress fills, primary buttons, the focus glow) with <see cref="Ink"/> on it, and the lighter
/// <see cref="Line"/> for thin lines, small icons, dots and small text, where the fill is too dim on the dark
/// background. The white focus ring and the status colours don't change. Never keep one of these in a field: it changes
/// while Game Atlas runs. App.xaml's AccentFillBrush and AccentLineBrush are recoloured with it.
/// </summary>
public static class Accent
{
    private static AccentInfo _now = AccentColours.All[0];

    public static Color Fill { get; private set; } = Rgb(AccentColours.All[0].Fill);
    public static Color Line { get; private set; } = Rgb(AccentColours.All[0].Line);
    /// <summary>Text and icons on <see cref="Fill"/>.</summary>
    public static Color Ink { get; private set; } = Rgb(AccentColours.All[0].Ink);
    /// <summary>The accent as small text on white: the fill, or dark where that can't be read.</summary>
    public static Color OnWhite => _now.Ink == AccentColours.Light ? Fill : Ink;

    /// <summary>The fill accent at <paramref name="alpha"/> (0–255): the Settings pane icon box at about 18 %.</summary>
    public static Color FillAt(byte alpha) => Color.FromArgb(alpha, Fill.R, Fill.G, Fill.B);

    /// <summary>True when it changed; the caller has the pages drawn again.</summary>
    public static bool Set(AccentColour id)
    {
        var next = AccentColours.Get(id);
        if (next == _now) return false;
        _now = next;
        (Fill, Line, Ink) = (Rgb(next.Fill), Rgb(next.Line), Rgb(next.Ink));
        // Everything in XAML shares these two brushes, so it follows at once.
        if (Application.Current.Resources["AccentFillBrush"] is SolidColorBrush fill) fill.Color = Fill;
        if (Application.Current.Resources["AccentLineBrush"] is SolidColorBrush line) line.Color = Line;
        return true;
    }

    public static Color Rgb(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
