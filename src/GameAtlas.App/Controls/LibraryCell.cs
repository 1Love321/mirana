using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace GameAtlas.App.Controls;

/// <summary>#371, #383: one game in the Library's grid: its poster alone. Its name is on the poster, or read by Narrator.</summary>
public sealed partial class LibraryCell : UserControl
{
    public LibraryCell()
    {
        IsTabStop = false;
        var grid = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        Tile = new GameTile { DecodeWidth = 300, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        grid.Children.Add(Tile);
        Content = grid;
    }

    public GameTile Tile { get; }

    public void Focus(TileFocus level)
    {
        Tile.FocusLevel = level;
        Canvas.SetZIndex(this, level == TileFocus.None ? 0 : 1); // the focused poster's glow draws over its neighbours (#350)
    }

    public void SetSize(double width, double height)
    {
        (Width, Height) = (width, height);
        (Tile.Width, Tile.Height) = (width, height);
    }
}
