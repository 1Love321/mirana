using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <param name="Key">Keeps the focus on the row when the list changes.</param>
/// <param name="Value">At the row's end.</param>
/// <param name="Game">Its cover before the name.</param>
/// <param name="Held">Picked up: lifted out of the list until it's dropped.</param>
/// <param name="Grip">A handle at the end that does what X does, for touch and mouse.</param>
public sealed record ListWindowRow(string Key, string Label, string Value = "", string? Glyph = null, Game? Game = null, bool Dim = false, bool Held = false, bool Grip = false);

/// <param name="Rows">The rows as they are now; read again after every press.</param>
/// <param name="Hints">The prompts for the focused row (null: no rows).</param>
/// <param name="Act">A press on the row (▲▼ too): true when it was used. ▲▼ move and B closes otherwise.</param>
public sealed record ListWindowContent(string Title, string Note, Func<IReadOnlyList<ListWindowRow>> Rows, Func<ListWindowRow?, (string, string)[]> Hints, Func<GameAction, ListWindowRow?, bool> Act);

/// <summary>
/// #457, #462: a list in a window in the middle over the dimmed page, on the dim layer and shadow every dialog uses (#290).
/// What the rows do is the caller's (<see cref="ListWindowContent"/>). Built in code.
/// </summary>
public sealed partial class ListWindowView : UserControl
{
    private const double WindowWidth = 900, RowHeight = 92;
    private static readonly Color Card = C(0x141820), FocusFill = C(0x222836), HeldFill = C(0x2E3648), Second = C(0xAEB8C4), Line = C(0x2A313C);

    private readonly DialogChrome _chrome;
    private readonly HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly List<Border> _frames = [];
    private ListWindowContent? _content;
    private IReadOnlyList<ListWindowRow> _rows = [];
    private ScrollViewer? _scroller;
    private int _focus;

    public event Action<UiSound>? Sound;

    public ListWindowView()
    {
        _chrome = new DialogChrome(this, (float)K(28), () => OnAction(GameAction.B));
        ((Grid)Content).Children.Add(_hints);
        TypeScale.Changed += () => { if (IsOpen) Build(); };
        ControllerGlyphs.Changed += () => { if (IsOpen) Build(); };
    }

    public bool IsOpen => _chrome.IsOpen;

    public void Open(ListWindowContent content)
    {
        (_content, _focus, _rows) = (content, 0, []);
        _chrome.Show();
        Build();
        Announce();
    }

    public void Close() => _chrome.Hide();

    public void OnAction(GameAction action)
    {
        if (!IsOpen || _content is not { } content) return;
        var row = _focus < _rows.Count ? _rows[_focus] : null;
        if (content.Act(action, row)) { if (IsOpen) { Build(); Announce(); } return; }
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_focus + (action == GameAction.Up ? -1 : 1), 0, Math.Max(0, _rows.Count - 1));
                Sound?.Invoke(next == _focus ? UiSound.Bump : UiSound.Move);
                if (next == _focus) break;
                _focus = next;
                Paint();
                Announce();
                break;
            case GameAction.B: Sound?.Invoke(UiSound.Back); Close(); break;
            default: break;
        }
    }

    private static double K(double px) => Math.Round(px * PageLayout.Scale);

    private void Build()
    {
        if (_content is not { } content) return;
        var key = _focus < _rows.Count ? _rows[_focus].Key : null;
        _rows = content.Rows();
        var at = _rows.ToList().FindIndex(r => r.Key == key);
        _focus = at >= 0 ? at : Math.Clamp(_focus, 0, Math.Max(0, _rows.Count - 1)); // one that went hands over to its neighbour
        _frames.Clear();
        var list = new StackPanel { Spacing = 4 };
        for (var i = 0; i < _rows.Count; i++) list.Children.Add(Draw(_rows[i], i));
        var offset = _scroller?.VerticalOffset ?? 0;
        _scroller = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled, MaxHeight = Math.Max(200, PageLayout.Board.Height - K(500)) };
        var again = _scroller;
        again.Loaded += (_, _) => { again.ChangeView(null, offset, null, disableAnimation: true); BringIntoView(); };
        var heading = Words(content.Title, 40, TypeScale.Primary);
        heading.FontFamily = TypeScale.TitleFont;
        var note = Words(content.Note, 28, Second);
        note.TextWrapping = TextWrapping.WrapWholeWords;
        var panel = new StackPanel { Spacing = K(20) };
        panel.Children.Add(new StackPanel { Spacing = K(8), Padding = new Thickness(K(20), 0, K(20), 0), Children = { heading, note } });
        panel.Children.Add(_scroller);
        _chrome.SetCard(new Border
        {
            Width = K(WindowWidth), Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(K(28)), Padding = new Thickness(K(24), K(32), K(24), K(24)),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Line), Child = panel,
        });
        Paint();
    }

    private Border Draw(ListWindowRow row, int index)
    {
        var grid = new Grid { ColumnSpacing = K(22), Padding = new Thickness(K(20), K(6), K(20), K(6)), Background = new SolidColorBrush(Colors.Transparent) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ink = row.Dim ? TypeScale.SecondaryColor : TypeScale.Primary;
        if (row.Game is { } game)
        {
            var cover = new GameTile { Width = K(52), Height = K(78), DecodeWidth = (int)Math.Ceiling(K(52) * PageLayout.Raster), Shape = TileShape.Poster, ShowStoreIcon = false, ShowState = false, IsHitTestVisible = false };
            cover.SetGame(game);
            grid.Children.Add(cover);
        }
        else if (row.Glyph is { } glyph)
            grid.Children.Add(new FontIcon { Glyph = glyph, FontSize = K(36), Foreground = new SolidColorBrush(ink), VerticalAlignment = VerticalAlignment.Center });
        var label = Words(row.Label, 32, ink);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        var value = Words(row.Value, 28, row.Dim ? TypeScale.SecondaryColor : Second);
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);
        if (row.Grip)
        {
            var grip = new Border
            {
                Width = K(72), Height = K(72), Background = new SolidColorBrush(Colors.Transparent),
                Child = new FontIcon { Glyph = "\uE700", FontSize = K(30), Foreground = new SolidColorBrush(row.Held ? Accent.Line : Second) },
            };
            AutomationProperties.SetName(grip, row.Held ? $"Drop {row.Label}" : $"Move {row.Label}");
            grip.Tapped += (_, e) => { e.Handled = true; _focus = index; OnAction(row.Held ? GameAction.A : GameAction.X); };
            Grid.SetColumn(grip, 3);
            grid.Children.Add(grip);
        }
        var frame = new Border { Child = grid, MinHeight = K(RowHeight), CornerRadius = new CornerRadius(K(18)), BorderThickness = new Thickness(3), Tag = row };
        AutomationProperties.SetName(frame, Spoken(row));
        frame.Tapped += (_, e) => { e.Handled = true; _focus = index; Paint(); OnAction(GameAction.A); };
        frame.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast || _focus == index || _rows.Any(r => r.Held)) return;
            _focus = index;
            Paint(scroll: false);
        };
        _frames.Add(frame);
        return frame;
    }

    private static string Spoken(ListWindowRow row) => $"{row.Label}{(row.Value.Length > 0 ? $", {row.Value}" : "")}{(row.Held ? ", picked up" : "")}";

    private void Paint(bool scroll = true)
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            var held = _rows[i].Held;
            _frames[i].BorderBrush = new SolidColorBrush(held ? Accent.Line : i == _focus ? Colors.White : Colors.Transparent);
            _frames[i].Background = new SolidColorBrush(held ? HeldFill : i == _focus ? FocusFill : Colors.Transparent);
        }
        if (_content is { } content) _hints.SetHints(content.Hints(_focus < _rows.Count ? _rows[_focus] : null));
        if (scroll) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, BringIntoView);
    }

    private void BringIntoView()
    {
        if (IsOpen && _focus < _frames.Count && _scroller is { ScrollableHeight: > 0 })
            _frames[_focus].StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
    }

    /// <summary>The focus here isn't a XAML focus, so Narrator is told the row as it moves.</summary>
    private void Announce() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            if (!IsOpen || _focus >= _rows.Count) return;
            FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                AutomationNotificationProcessing.MostRecent, Spoken(_rows[_focus]), "GameAtlasList");
        }
        catch (Exception ex) { CrashLog.Write("List window", ex); }
    });

    private static TextBlock Words(string text, double size, Color ink) => new()
    {
        Text = text, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(size * PageLayout.Scale), Foreground = new SolidColorBrush(ink),
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
