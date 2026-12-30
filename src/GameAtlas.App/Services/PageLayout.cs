using GameAtlas.Core.Navigation;

namespace GameAtlas.App.Services;

/// <summary>
/// One page layout for the main pages (#152, #153, #384), in design px, on the one board the whole app is drawn on (#463, <see cref="DesignBoard"/>):
/// <list type="bullet">
/// <item>the sidebar (#382) at 56 px, 128 px wide, and content from 240 px to 66 px from the right edge (<see cref="PageSides"/>);</item>
/// <item>Wi-Fi, battery and clock 24 px from the top, in a 48 px band;</item>
/// <item>view pills (Library, For You) at 96 px from the top, 44 px tall;</item>
/// <item>content from 164 px, with or without a pill row, so pills and the first content line never move;</item>
/// <item>a 4-column grid: 384 px columns, 32 px gutters.</item>
/// </list>
/// Page-relative values (<see cref="PillsY"/>, <see cref="ContentY"/>) are measured from the top bar's bottom edge,
/// where the pages start.
/// </summary>
public static class PageLayout
{
    /// <summary>#463: design px to the board's units, always 2 ÷ 3. The window scales the finished board (MainWindow's Viewbox).</summary>
    public const double Scale = DesignBoard.Unit;

    /// <summary>The board the pages are laid out on: use its size, never the window's.</summary>
    public static DesignBoard Board { get; private set; } = DesignBoard.Default;

    /// <summary>Screen px in one unit of the board: decode pictures at this times their size.</summary>
    public static double Raster { get; private set; } = 1;

    /// <summary>The sidebar's left edge.</summary>
    public static double SidebarLeft => Math.Round(PageSides.Space * Scale);

    /// <summary>#384: where every main page's content starts, beside the sidebar.</summary>
    public static double Left => Math.Round(PageSides.Left * Scale);

    /// <summary>#415: Stage Left's details, and where its tiles start.</summary>
    public static double StageInfo => Math.Round(PageSides.StageInfo * Scale);
    public static double StageTiles => Math.Round(PageSides.StageTiles * Scale);

    /// <summary>Raised when the window's size changes the board. UI thread.</summary>
    public static event Action? Changed;

    /// <summary>The page's right margin, and both margins of pages without the sidebar.</summary>
    public static double Margin => Math.Round(PageSides.Right * Scale);
    public static double Gutter => Math.Round(32 * Scale);
    public static double TabsTop => Math.Round(24 * Scale);
    public const double BarHeight = 48;
    public const double PillHeight = 44;
    /// <summary>The space between the top bar, the pills and the content: 24 px at 1080p.</summary>
    public static double Gap => Math.Round(24 * Scale);

    /// <summary>The top bar's height: the pages start here (72 px at 1080p).</summary>
    public static double BarBottom => TabsTop + BarHeight;
    /// <summary>Where the view pills start, from the top of the page (96 px from the window's top at 1080p).</summary>
    public static double PillsY => Gap;
    /// <summary>Where content starts, from the top of the page (164 px from the window's top at 1080p).</summary>
    public static double ContentY => Gap + PillHeight + Gap;

    /// <summary>The window's size in Windows' logical px, and Windows' display scaling.</summary>
    public static void Update(double width, double height, double display)
    {
        if (width <= 0 || height <= 0) return;
        var board = DesignBoard.For(width, height);
        var raster = board.Zoom * (display > 0 ? display : 1);
        if (board == Board && Math.Abs(raster - Raster) < 0.001) return;
        (Board, Raster) = (board, raster);
        Changed?.Invoke();
    }
}
