using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #448: the short menu on a game: Menu (☰), a right-click or a long press. A 640 design px window in the middle over
/// the dimmed page: the cover, the name, the store's logo and the game's state, then <see cref="GameMenu.Rows"/>. Add to
/// collection opens its tick list in the same window. ▲▼ move, A chooses, B closes (or goes back from the list) and the
/// focus is still on the game. Built in code.
/// </summary>
public sealed partial class GameMenuView : UserControl
{
    private const double WindowWidth = 640, RowHeight = 88;
    private static readonly Color Card = C(0x141820), FocusFill = C(0x222836), Second = C(0xAEB8C4), Line = C(0x2A313C);

    /// <param name="Announce">What Narrator says.</param>
    private sealed record Row(string Label, string Glyph, Action Run, string Announce, bool On = false, bool StartsGroup = false);

    private readonly DialogChrome _chrome;
    private readonly HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly List<Border> _frames = [];
    private List<Row> _rows = [];
    private ScrollViewer? _scroller;
    private int _focus, _mainFocus;
    private bool _collections;

    public event Action<UiSound>? Sound;
    /// <summary>A row of the menu, except Add to collection.</summary>
    public event Action<Game, GameMenuAction>? Chosen;
    /// <summary>A tick in the list; a null id is Favourites.</summary>
    public event Action<Game, string?>? CollectionToggled;
    public event Action<Game>? NewCollectionRequested;
    /// <summary>Opened or closed.</summary>
    public event Action? OpenChanged;

    public GameMenuView()
    {
        _chrome = new DialogChrome(this, (float)Math.Round(28 * PageLayout.Scale), () => OnAction(GameAction.B));
        ((Grid)Content).Children.Add(_hints);
    }

    public bool IsOpen => _chrome.IsOpen;
    internal Game? Game { get; private set; }

    public void Open(Game game)
    {
        Game = game;
        (_collections, _focus) = (false, 0);
        _chrome.Show();
        Build();
        Announce();
        OpenChanged?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        _chrome.Hide();
        Game = null;
        OpenChanged?.Invoke();
    }

    /// <summary>The settings or the library changed while it's open.</summary>
    public void Refresh(Game? now)
    {
        if (!IsOpen) return;
        if (now is not null) Game = now;
        Build();
    }

    public void OnAction(GameAction action)
    {
        if (!IsOpen) return;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_focus + (action == GameAction.Up ? -1 : 1), 0, _rows.Count - 1);
                Sound?.Invoke(next == _focus ? UiSound.Bump : UiSound.Move);
                if (next == _focus) break;
                _focus = next;
                Paint();
                Announce();
                break;
            case GameAction.A: _rows[_focus].Run(); break;
            case GameAction.B when _collections:
                Sound?.Invoke(UiSound.Back);
                (_collections, _focus) = (false, _mainFocus);
                Build();
                Announce();
                break;
            case GameAction.B: Sound?.Invoke(UiSound.Back); Close(); break;
            default: break;
        }
    }

    private List<Row> Main(Game game) => GameMenu.Rows(game, App.Services.CurrentSettings).Select(r => new Row(r.Label, r.Action switch
    {
        GameMenuAction.Play => "\uE768",
        GameMenuAction.Install => "\uE896",
        GameMenuAction.Favourite => r.On ? "\uEB52" : "\uEB51",
        GameMenuAction.Collection => "\uE8F4",
        GameMenuAction.HideFromHome => r.On ? "\uE7B3" : "\uED1A",
        _ => "\uE74D",
    }, () => Run(r.Action), r.Label, r.On, r.StartsGroup)).ToList();

    private void Run(GameMenuAction action)
    {
        if (Game is not { } game) return;
        if (action == GameMenuAction.Collection)
        {
            Sound?.Invoke(UiSound.Open);
            (_collections, _mainFocus, _focus) = (true, _focus, 0);
            Build();
            Announce();
            return;
        }
        if (action is not (GameMenuAction.Play or GameMenuAction.Install)) Sound?.Invoke(UiSound.Confirm); // Play has its own sound
        Close();
        Chosen?.Invoke(game, action);
    }

    /// <summary>#372: Favourites, the player's collections and New collection. Each tick is saved at once.</summary>
    private List<Row> Collections(Game game)
    {
        var settings = App.Services.CurrentSettings;
        Row Tick(string name, bool on, string? id) => new(name, on ? "\uE73E" : "\uE710",
            () => { Sound?.Invoke(UiSound.Confirm); CollectionToggled?.Invoke(game, id); }, $"{name}, {(on ? "added" : "not added")}", on);
        return [Tick("Favourites", settings.Favourites.Contains(game.Id), null),
            .. settings.Collections.Select(c => Tick(c.Name, c.Games.Contains(game.Id), c.Id)),
            new Row("New collection", "\uE8F4", () => { Sound?.Invoke(UiSound.Open); NewCollectionRequested?.Invoke(game); }, "New collection", StartsGroup: true)];
    }

    private static double K(double px) => Math.Round(px * PageLayout.Scale);

    private void Build()
    {
        if (Game is not { } game) return;
        _rows = _collections ? Collections(game) : Main(game);
        _focus = Math.Clamp(_focus, 0, _rows.Count - 1);
        _frames.Clear();
        var list = new StackPanel { Spacing = 2 };
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].StartsGroup) list.Children.Add(new Border { Height = 1, Margin = new Thickness(K(16), K(10), K(16), K(10)), Background = new SolidColorBrush(Line) });
            list.Children.Add(Draw(_rows[i], i));
        }
        _scroller = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled, MaxHeight = Math.Max(200, PageLayout.Board.Height - K(480)) };
        var panel = new StackPanel { Spacing = K(24) };
        panel.Children.Add(Header(game));
        panel.Children.Add(_scroller);
        _chrome.SetCard(new Border
        {
            Width = K(WindowWidth), Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(K(28)), Padding = new Thickness(K(24), K(28), K(24), K(24)),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Line), Child = panel,
        });
        _hints.SetHints(("B", _collections ? "Back" : "Close"), ("A", _collections ? "Add or remove" : "Select"));
        Paint();
    }

    private FrameworkElement Header(Game game)
    {
        var row = new Grid { ColumnSpacing = K(24), Padding = new Thickness(K(8), 0, K(8), 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var cover = new GameTile { Width = K(108), Height = K(162), DecodeWidth = (int)Math.Ceiling(K(108) * PageLayout.Raster), Shape = TileShape.Poster, ShowStoreIcon = false, ShowState = false, IsHitTestVisible = false };
        cover.SetGame(game);
        row.Children.Add(cover);
        var words = new StackPanel { Spacing = K(12), VerticalAlignment = VerticalAlignment.Center };
        if (_collections) words.Children.Add(Words("Add to collection", 28, Second));
        var title = Words(game.Title, 40, TypeScale.Primary);
        title.FontFamily = TypeScale.TitleFont;
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.MaxLines = 2;
        words.Children.Add(title);
        var facts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(14) };
        facts.Children.Add(StoreIcons.Logo(game.Store, K(32)));
        if (GameMenu.State(GameTile.WithLiveProgress(game)) is { } state) facts.Children.Add(Words(state, 28, Second)); // #464: the badge in words
        words.Children.Add(facts);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        return row;
    }

    private Border Draw(Row row, int index)
    {
        var grid = new Grid { ColumnSpacing = K(22), Padding = new Thickness(K(20), 0, K(20), 0), Background = new SolidColorBrush(Colors.Transparent) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new FontIcon { Glyph = row.Glyph, FontSize = K(34), Foreground = new SolidColorBrush(row.On ? Accent.Line : TypeScale.Primary), VerticalAlignment = VerticalAlignment.Center });
        var label = Words(row.Label, 32, TypeScale.Primary);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        var frame = new Border { Child = grid, MinHeight = K(RowHeight), CornerRadius = new CornerRadius(K(18)), BorderThickness = new Thickness(3) };
        AutomationProperties.SetName(frame, row.Announce);
        frame.Tapped += (_, e) => { e.Handled = true; _focus = index; Paint(); row.Run(); };
        frame.PointerEntered += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast || _focus == index) return;
            _focus = index;
            Paint(scroll: false);
        };
        _frames.Add(frame);
        return frame;
    }

    private void Paint(bool scroll = true)
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            _frames[i].BorderBrush = new SolidColorBrush(i == _focus ? Colors.White : Colors.Transparent);
            _frames[i].Background = new SolidColorBrush(i == _focus ? FocusFill : Colors.Transparent);
        }
        if (!scroll) return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (IsOpen && _focus < _frames.Count && _scroller is { ScrollableHeight: > 0 })
                _frames[_focus].StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
        });
    }

    /// <summary>The focus here isn't a XAML focus, so Narrator is told the row as it moves.</summary>
    private void Announce() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            if (!IsOpen || _focus >= _rows.Count) return;
            FrameworkElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                AutomationNotificationProcessing.MostRecent, _rows[_focus].Announce, "GameAtlasGameMenu");
        }
        catch (Exception ex) { CrashLog.Write("Game menu", ex); }
    });

    private static TextBlock Words(string text, double size, Color ink) => new()
    {
        Text = text, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(size * PageLayout.Scale), Foreground = new SolidColorBrush(ink),
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
