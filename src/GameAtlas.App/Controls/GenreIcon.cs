using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using GameAtlas.Core.Details;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace GameAtlas.App.Controls;

/// <summary>#383: the genres as small line drawings on a 24 px square, the same ones the SteamOS version uses.</summary>
public static class GenreIcon
{
    private const string Everything = "M 4 4h 6v 6H 4z M 14 4h 6v 6h -6z M 4 14h 6v 6H 4z M 14 14h 6v 6h -6z";

    private static readonly Dictionary<int, string> Drawn = new()
    {
        [GameGenres.Action] = "M 13 2L 4 14h 6l -1 8 9 -12h -6z",
        [GameGenres.Adventure] = "M 12 3a 9 9 0 1 0 0 18a 9 9 0 0 0 0 -18zM 15.5 8.5l -2 5 -5 2 2 -5z",
        [GameGenres.Rpg] = "M 19 3h 2v 2L 10 16l -2 -2zM 5 13l 6 6M 7 17l -4 4",
        [GameGenres.ActionRpg] = "M 19 3h 2v 2L 10 16l -2 -2zM 5 13l 6 6M 7 17l -4 4",
        [GameGenres.Strategy] = "M 7 20h 10M 8 20l 1 -8H 7V 5h 2v 2h 2V 5h 2v 2h 2V 5h 2v 7h -2l 1 8",
        [GameGenres.TurnBased] = "M 6 3h 12M 6 21h 12M 7 3v 3l 5 6 -5 6v 3M 17 3v 3l -5 6 5 6v 3",
        [GameGenres.Simulation] = "M 5 4v 16M 12 4v 16M 19 4v 16M 3 9h 4M 10 15h 4M 17 8h 4",
        [GameGenres.Sports] = "M 12 3a 9 9 0 1 0 0 18a 9 9 0 0 0 0 -18zM 12 3v 18M 3 12h 18M 5.6 5.6c 3.5 3.5 3.5 9.3 0 12.8M 18.4 5.6c -3.5 3.5 -3.5 9.3 0 12.8",
        [GameGenres.Racing] = "M 5 21V 4M 5 4h 13l -3 4.5 3 4.5H 5",
        [GameGenres.Puzzle] = "M 4 8h 4a 2.5 2.5 0 1 1 5 0h 4v 4a 2.5 2.5 0 1 1 0 5v 4H 4z",
        [GameGenres.Horror] = "M 5 21V 11a 7 7 0 0 1 14 0v 10l -3 -2 -2 2 -2 -2 -2 2 -2 -2zM 9.5 11v 0.1M 14.5 11v 0.1",
        [GameGenres.Casual] = "M 12 3a 9 9 0 1 0 0 18a 9 9 0 0 0 0 -18zM 8.5 14c 1.8 2.4 5.2 2.4 7 0M 9 9.5v 0.1M 15 9.5v 0.1",
        [GameGenres.Platformer] = "M 3 20h 5v -5h 5v -5h 5V 5h 3",
        [GameGenres.Fighting] = "M 12 3l 7 3v 5c 0 5 -3 8 -7 10 -4 -2 -7 -5 -7 -10V 6z",
        [GameGenres.Shooter] = "M 12 5a 7 7 0 1 0 0 14a 7 7 0 0 0 0 -14zM 12 2v 6M 12 16v 6M 2 12h 6M 16 12h 6",
        [GameGenres.Roguelike] = "M 4 4h 16v 16H 4zM 8.5 8.5v 0.1M 15.5 8.5v 0.1M 12 12v 0.1M 8.5 15.5v 0.1M 15.5 15.5v 0.1",
        [GameGenres.ActionRoguelike] = "M 4 4h 16v 16H 4zM 8.5 8.5v 0.1M 15.5 8.5v 0.1M 12 12v 0.1M 8.5 15.5v 0.1M 15.5 15.5v 0.1",
        [GameGenres.Survival] = "M 12 3c 4.5 4.5 6 7.5 6 11a 6 6 0 0 1 -12 0c 0 -2.2 1 -4.2 2.5 -5.5 0.4 1.7 1.2 2.5 2 2.5C 11.2 8.5 11 5.5 12 3z",
        [GameGenres.VisualNovel] = "M 4 5h 16v 11h -9l -4 4v -4H 4z",
    };

    /// <param name="tag">The genre; null for All genres.</param>
    public static FrameworkElement Create(int? tag, double size, Color ink)
    {
        var path = new Path
        {
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), tag is { } t ? Drawn.GetValueOrDefault(t, Everything) : Everything),
            Stroke = new SolidColorBrush(ink), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        var box = new Canvas { Width = 24, Height = 24 };
        box.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = box, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }
}
