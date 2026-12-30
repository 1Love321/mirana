namespace GameAtlas.Core.Models;

/// <summary>#456: Settings › Appearance › Accent colour. New ones go at the end: the number is what's saved.</summary>
public enum AccentColour { Violet, Teal, Blue, Green, Amber, Rose }

/// <param name="Fill">Surfaces: the page you're on, toggles, bars, buttons, the glow round a game.</param>
/// <param name="Line">Thin lines, small icons and small text on the dark background, where the fill can be too dim.</param>
/// <param name="Ink">Text and icons on the fill.</param>
public sealed record AccentInfo(AccentColour Id, string Name, int Fill, int Line, int Ink);

/// <summary>#456: the six accents, the same fills as the SteamOS version's.</summary>
public static class AccentColours
{
    public const int Light = 0xFFFFFF, Dark = 0x0B0F14;

    public static IReadOnlyList<AccentInfo> All { get; } =
    [
        new(AccentColour.Violet, "Violet", 0x7A5CFF, 0xA893FF, Light),
        new(AccentColour.Teal, "Teal", 0x3DDBC4, 0x7FE9DA, Dark),
        new(AccentColour.Blue, "Blue", 0x3B82F6, 0x8AB4FF, Light),
        new(AccentColour.Green, "Green", 0x4ADE80, 0x86EFAC, Dark),
        new(AccentColour.Amber, "Amber", 0xFFB020, 0xFFC964, Dark),
        new(AccentColour.Rose, "Rose", 0xFF5C8A, 0xFF94B2, Dark),
    ];

    public static IReadOnlyList<string> Names { get; } = [.. All.Select(a => a.Name)];

    /// <summary>A saved colour this version doesn't know is Violet.</summary>
    public static AccentInfo Get(AccentColour id) => All.FirstOrDefault(a => a.Id == id) ?? All[0];

    /// <summary>The contrast between two colours (WCAG): 1 to 21.</summary>
    public static double Contrast(int a, int b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>How bright a colour is, 0 to 1 (WCAG's relative luminance).</summary>
    public static double Luminance(int rgb)
    {
        static double Channel(int v) { var c = (v & 0xFF) / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(rgb >> 16) + 0.7152 * Channel(rgb >> 8) + 0.0722 * Channel(rgb);
    }
}
