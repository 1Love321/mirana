using GameAtlas.App.Services;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App.Controls;

/// <summary>
/// The one grid every artwork grid uses (#61, #447): as many columns as the tile size asks for, 24 design px apart both
/// ways, filling the page. Posters are 2:3, apps square. Focus is the same everywhere: 1.04× scale, a 4 px white ring and
/// a soft glow in the accent, and every container that clips tiles keeps <see cref="FocusPad"/> of room inside its edge
/// so the ring is never cut off.
/// </summary>
public static class TileGrid
{
    /// <summary>A tile at the design's reference size: what Apps' icon plate and names are drawn against.</summary>
    public const double Column = 224;
    /// <summary>#447: the size in use on this screen. MainWindow sets it at start, when the setting changes and on docking.</summary>
    public static TileSize Size { get; set; } = TileSize.Large;
    /// <summary>Between columns and rows, on the board.</summary>
    public static double Gap => Math.Round(TileSizes.Gap * PageLayout.Scale);
    /// <summary>Scale of the focused tile.</summary>
    public const float Focus = 1.04f;
    /// <summary>The white focus ring.</summary>
    public const double Ring = 4; // #354
    /// <summary>The glow outside the ring: its blur (#93).</summary>
    public const double Glow = 22; // #354: tight, in the accent purple
    /// <summary>How much of the glow and the shadow is kept, so they don't spill onto the next tile 24 px away.</summary>
    public const float GlowFactor = 0.8f;
    /// <summary>How far the glow's shape reaches past the card (#93).</summary>
    public const float GlowSpread = 2;
    /// <summary>Room a clipping container leaves inside its edge: ring + glow + scale growth is about 14 px.</summary>
    public const double FocusPad = 16;

    /// <summary>Poster height for a column width (2:3).</summary>
    public static double PosterHeight(double column) => Math.Round(column * 1.5);

    /// <summary>The width of each of <paramref name="columns"/> tiles across <paramref name="width"/>.</summary>
    public static double Fit(double width, int columns) => TileSizes.Tile(width, columns, Gap, PageLayout.Raster);

    /// <summary>Focus padding for a layout factor: never under 16 px.</summary>
    public static double Pad(double factor) => Math.Max(FocusPad, Math.Round(FocusPad * factor));
}
