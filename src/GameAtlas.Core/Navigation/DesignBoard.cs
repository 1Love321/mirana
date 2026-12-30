namespace GameAtlas.Core.Navigation;

/// <summary>
/// #463: one scale for the layout and the text. The design is drawn on a board of 1920 × 1200; the app lays itself out
/// on that board and is scaled once to the window, so a page is the same picture at any resolution and at any Windows
/// display scaling. In code the board is 1280 × 800 units (one unit is 1.5 design px), which are the sizes the pages
/// were built with on the handheld.
/// </summary>
/// <param name="Width">The board's width in units: 1280, or more on a screen wider than 16:10 (1422 at 16:9).</param>
/// <param name="Height">The board's height in units: 800, or more on a taller screen.</param>
/// <param name="Zoom">How much bigger the window draws a unit, in Windows' logical px.</param>
public readonly record struct DesignBoard(double Width, double Height, double Zoom)
{
    public const double DesignWidth = 1920, DesignHeight = 1200, UnitWidth = 1280, UnitHeight = 800;
    /// <summary>A size in design px times this is its size in units: 24 px is 16 units.</summary>
    public const double Unit = UnitWidth / DesignWidth;
    /// <summary>The smallest text, in design px: 25 screen px on a 1080p screen. Only the letters in button glyphs are smaller (24).</summary>
    public const double SmallestText = 28, GlyphLetter = 24;

    public static readonly DesignBoard Default = new(UnitWidth, UnitHeight, 1);

    /// <summary>The board for a window of this size: the smaller of width ÷ 1920 and height ÷ 1200 decides, and the rest of the window is board too.</summary>
    public static DesignBoard For(double width, double height)
    {
        if (!(width > 0) || !(height > 0)) return Default;
        var zoom = Math.Min(width / UnitWidth, height / UnitHeight);
        return new(width / zoom, height / zoom, zoom);
    }
}
