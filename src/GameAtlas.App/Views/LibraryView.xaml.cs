using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// The Library section (#383): the stores' own 2:3 posters under one row of genres. ▲ from the first row goes to the
/// genres; A there shows one and the focus stays. The categories (All games, Installed, each store, the player's
/// collections…), the sort and Update all are in a menu that A on Library in the sidebar opens. Posters come from the
/// player's pick, the store's files on this PC, or the art saved by the last sync, and otherwise the title on a
/// generated colour. X opens the game's page, Menu its short menu, Y Search and B goes Home (#448). A new ◀ from the
/// first column goes to the sidebar; a held one stops there. The category and the focused game are kept for next time.
/// </summary>
public sealed partial class LibraryView : UserControl, IInputView, IGameMenuPage
{
    /// <summary>What has the focus. Only one does; B goes from the genres and the menu back to the grid.</summary>
    private enum Zone { Grid, Genres, AddGames, Menu }

    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _shown = [];
    private IReadOnlyList<RailItem> _items = [];
    private IReadOnlyDictionary<string, PlayStatus> _statuses = new Dictionary<string, PlayStatus>();
    private string _filterKey = LibraryFilter.All.Key;
    private LibrarySort _sort = LibrarySort.RecentlyPlayed;
    /// <summary>The genre chosen; null for All genres. It stays when the category changes.</summary>
    private int? _genre;
    private IReadOnlyList<GenreItem> _genres = [GenreRow.All];
    /// <summary>A cover's height, without the gap under it.</summary>
    private double _posterHeight;
    private Zone _zone = Zone.Grid;
    private int _genreFocus;
    private int _index;
    private bool _covered;
    private const double _scale = PageLayout.Scale; // #463

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;
    /// <summary>#310: A on a game in Library › Updates: update it without starting it.</summary>
    public event Action<Game>? UpdateRequested;
    /// <summary>#310, #383: Update all in the menu: every game with an update.</summary>
    public event Action<IReadOnlyList<Game>>? UpdateAllRequested;
    /// <summary>#339: A on the "Add a game" tile at the end of Installed.</summary>
    public event Action? AddGameRequested;
    /// <summary>#448: Y.</summary>
    public event Action? SearchRequested;
    /// <summary>#448: a right-click or a long press on a game: its short menu.</summary>
    public event Action<Game>? MenuRequested;
    /// <summary>#372: New collection in the menu.</summary>
    public event Action? CreateCollectionRequested;
    /// <summary>#372: X on one of the player's collections in the menu (its id).</summary>
    public event Action<string>? EditCollectionRequested;
    /// <summary>#372: Add games in an empty collection (its id).</summary>
    public event Action<string>? AddToCollectionRequested;

    /// <summary>#383: a game's genres, from what's on the device (MainWindow sets it).</summary>
    internal Func<Game, IReadOnlyList<int>> GenresOf { get; set; } = g => GameAtlas.Core.Details.GameGenres.Of(g.Tags);

    private static bool IsAdd(Game g) => GameAtlas.Core.OtherPlatforms.AddedGames.IsAddTile(g);

    private static int Columns => TileSizes.Columns(TileGrid.Size); // #447

    private RailItem? Current => _items.Count == 0 ? null : _items[LibraryRail.IndexOf(_items, _filterKey)];

    /// <summary>#310: in Updates, A updates the focused game.</summary>
    private bool OnUpdates => _filterKey == LibraryFilter.Updates.Key;

    public LibraryView()
    {
        InitializeComponent();
        EdgeFade.Attach(Scroller, top: EdgeFade.GridFade, bottom: EdgeFade.GridFade, eased: true); // soft edges instead of hard cuts (#108); like Home's wall (#359)
        Scrim.OpacityTransition = new ScalarTransition { Duration = LibraryMenuView.OpenTime };
        Menu.Chosen += i => { Menu.FocusOn(i); ChooseInMenu(); };
        Menu.EditRequested += i => { Menu.FocusOn(i); UpdateHints(); EditFocused(); };
        PageLayout.Changed += PlaceRows;
        Loaded += (_, _) => PlaceRows();
        // Sized after the layout pass, never inside it (#34): changing the grid's item size from SizeChanged can
        // start a layout cycle, which WinUI ends with a fail-fast.
        Scroller.SizeChanged += (_, e) => { if (e.NewSize.Width != e.PreviousSize.Width) DispatcherQueue.TryEnqueue(PlaceRows); };
        ApplyType();
        TypeScale.Changed += () => { ApplyType(); _tileSize = 0; PlaceRows(); BuildGenres(); };
        ControllerGlyphs.Changed += () => { if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection(); };
        UpdateHints();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        _games = games;
        Apply(keepSelection: true);
    }

    /// <summary>#371: each game's progress, for the menu (Not played, In progress, Beaten).</summary>
    public void SetStatuses(IReadOnlyDictionary<string, PlayStatus> statuses)
    {
        _statuses = statuses;
        Apply(keepSelection: true);
    }

    /// <summary>Favourites or a collection changed: the menu, the counts and the games shown.</summary>
    public void RefreshCategories() => Apply(keepSelection: true);

    /// <summary>#383: more games' genres are known: the row, and the games of the chosen genre.</summary>
    public void RefreshGenres()
    {
        var now = GenreRow.Items(_games, GenresOf);
        if (now.SequenceEqual(_genres)) return;
        if (_genre is not null) { Apply(keepSelection: true); return; }
        SetGenres(now);
        BuildGenres();
    }

    /// <summary>#372: opens a category from outside, with the focus on its first game (or Add games).</summary>
    public void OpenCollection(string id) => ShowCategory(LibraryRail.CollectionPrefix + id, sound: false);

    /// <summary>#372: after a collection is deleted, the focus is on the row above it, in the open menu.</summary>
    public string? KeyAbove(string id) => _items.Count == 0 ? null : LibraryRail.KeyAbove(_items, LibraryRail.CollectionPrefix + id);

    public void FocusMenu(string? key)
    {
        OpenCategories();
        Menu.FocusOn(key is null ? 0 : LibraryRail.RowOf(LibraryRail.Menu(_items), key));
        UpdateHints();
    }

    public void OnShown()
    {
        if (_zone == Zone.Menu) SetZone(Home()); // back from another section: the grid, not a menu left open
        PlaceRows();
        Select(_index, scroll: true);
        if (Motion.FirstVisit("library"))
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    /// <summary>
    /// The Library's entrance (#101): posters rise 14 px over 260 ms, row by row (80 ms a row, 25 ms a tile). Only the
    /// first screen (three rows); the rest appear as you scroll.
    /// </summary>
    private void PlayEntrance()
    {
        var tiles = new List<UIElement>();
        for (var i = 0; i < Math.Min(_shown.Count, Columns * 3); i++)
            if (Repeater.TryGetElement(i) is { } e) tiles.Add(e);
        Motion.Entrance(tiles, EntranceKind.Rise, TimeSpan.Zero, TimeSpan.FromMilliseconds(260), distance: 14,
            delay: i => TimeSpan.FromMilliseconds(80 * (i / Columns) + 25 * (i % Columns)));
    }

    private LibraryCell? CellAt(int index) => index >= 0 && index < _shown.Count ? Repeater.TryGetElement(index) as LibraryCell : null;

    /// <summary>The tile a launch flies out of (#32), when it's on screen.</summary>
    internal GameTile? TileFor(Game game) => CellAt(_shown.ToList().FindIndex(g => g.Id == game.Id))?.Tile;

    /// <summary>The highlighted game (Game options apply to it).</summary>
    internal Game? Selected => SelectionFollow.At(_shown, _index) is { } g && !IsAdd(g) ? g : null;

    Game? IGameMenuPage.MenuGame => _zone == Zone.Grid ? Selected : null; // #448

    /// <summary>A drawer is open: the focused tile drops to a faint outline (#18).</summary>
    public void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        SetTileFocus(_index, true);
        BuildGenres();
        if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection();
    }

    // ---- Input ----------------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        if (action == GameAction.Y && _zone != Zone.Menu) { App.Services.Sounds.Play(UiSound.Open); SearchRequested?.Invoke(); return; } // #448
        switch (_zone)
        {
            case Zone.Menu: OnMenu(action); break;
            case Zone.Genres: OnGenres(action); break;
            case Zone.AddGames: OnEmptyCollection(action); break;
            default: OnGrid(action); break;
        }
    }

    private void OnGrid(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _shown.Count - 1;
        switch (action)
        {
            case GameAction.Left when _index % Columns == 0:
                SidebarFocus.Request(); // #382; a held press stops at the first column
                break;
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up: if (_index - Columns >= 0) Move(_index - Columns); else if (!InputRouter.IsRepeat) FocusGenres(); break; // holding ▲ stops at the first row
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            // X: the game's page (#62, #448).
            case GameAction.X when Selected is { } g:
                sounds.Play(UiSound.Open);
                OptionsRequested?.Invoke(g);
                break;
            case GameAction.X: sounds.Play(UiSound.Bump); break;
            case GameAction.A when _index <= last && last >= 0:
                if (CellAt(_index) is { } pressed) Motion.PressFeedback(pressed.Tile);
                Activate(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    private void FocusGenres()
    {
        _genreFocus = Math.Max(0, _genres.ToList().FindIndex(g => g.Tag == _genre));
        App.Services.Sounds.Play(UiSound.Move);
        SetZone(Zone.Genres);
    }

    /// <summary>The genres: ◀▶ move, A shows one and the focus stays, ▼ and B go back down.</summary>
    private void OnGenres(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Left when _genreFocus == 0: SidebarFocus.Request(); break; // #382
            case GameAction.Left or GameAction.Right:
                var next = Math.Clamp(_genreFocus + (action == GameAction.Left ? -1 : 1), 0, _genres.Count - 1);
                sounds.Play(next == _genreFocus ? UiSound.Bump : UiSound.Move);
                if (next == _genreFocus) break;
                _genreFocus = next;
                BuildGenres();
                break;
            case GameAction.A: ShowGenre(_genres[_genreFocus].Tag); break;
            case GameAction.Up: if (!InputRouter.IsRepeat) sounds.Play(UiSound.Bump); break;
            case GameAction.Down when Home() == Zone.Genres: sounds.Play(UiSound.Bump); break;
            case GameAction.Down: sounds.Play(UiSound.Move); SetZone(Home()); break;
            case GameAction.B when Home() != Zone.Genres: sounds.Play(UiSound.Back); SetZone(Home()); break;
            case GameAction.B when _genre is not null: sounds.Play(UiSound.Back); _genreFocus = 0; ShowGenre(null); break; // nothing of this genre
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: break;
        }
    }

    private void OnEmptyCollection(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.A: AddGames(); break;
            case GameAction.X when Current?.CollectionId is { } id: sounds.Play(UiSound.Open); EditCollectionRequested?.Invoke(id); break;
            case GameAction.Left: SidebarFocus.Request(); break; // #382
            case GameAction.Up: if (!InputRouter.IsRepeat) FocusGenres(); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
            default: sounds.Play(UiSound.Bump); break;
        }
    }

    private void OnMenu(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                sounds.Play(Menu.Move(action == GameAction.Up ? -1 : 1) ? UiSound.Move : UiSound.Bump);
                UpdateHints();
                break;
            case GameAction.A: ChooseInMenu(); break;
            case GameAction.X: EditFocused(); break;
            case GameAction.B or GameAction.Right: CloseMenu(); break;
            default: break;
        }
    }

    /// <summary>A on the menu's row. Sort stays in the menu, showing the next order; the rest close it.</summary>
    private void ChooseInMenu()
    {
        var sounds = App.Services.Sounds;
        switch (Menu.Focused)
        {
            case { Kind: MenuRowKind.Sort }:
                sounds.Play(UiSound.Page);
                _sort = LibraryGrid.Next(_sort);
                Apply(keepSelection: true);
                break;
            case { Kind: MenuRowKind.UpdateAll }:
                sounds.Play(UiSound.Confirm);
                SetZone(Home());
                UpdateAllRequested?.Invoke(_games.Where(LibraryFilter.Updates.Matches).ToList());
                break;
            case { Kind: MenuRowKind.NewCollection }:
                sounds.Play(UiSound.Open);
                CreateCollectionRequested?.Invoke();
                break;
            case { Item: { } item }: ShowCategory(item.Key); break;
        }
    }

    private void EditFocused()
    {
        if (Menu.Focused?.Item?.CollectionId is { } id) { App.Services.Sounds.Play(UiSound.Open); EditCollectionRequested?.Invoke(id); }
        else App.Services.Sounds.Play(UiSound.Bump);
    }

    private void AddGames()
    {
        if (Current?.CollectionId is not { } id) return;
        App.Services.Sounds.Play(UiSound.Open);
        AddToCollectionRequested?.Invoke(id);
    }

    /// <summary>#383: the category menu, beside the sidebar: A on Library there, or a tap on the heading.</summary>
    public void OpenCategories()
    {
        if (_zone == Zone.Menu) return;
        App.Services.Sounds.Play(UiSound.Open);
        SetZone(Zone.Menu);
    }

    private void HeadingRow_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; OpenCategories(); }

    private void CloseMenu()
    {
        App.Services.Sounds.Play(UiSound.Back);
        SetZone(Home());
    }

    private void Scrim_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) { e.Handled = true; CloseMenu(); }

    /// <summary>Where the focus belongs with what's shown: the games, Add games, or the genres when this one has none.</summary>
    private Zone Home() => IsEmptyCollection ? Zone.AddGames : _shown.Count > 0 ? Zone.Grid : Zone.Genres;

    private bool IsEmptyCollection => Current is { Kind: RailKind.Collection, Count: 0 };

    private void SetZone(Zone zone)
    {
        _zone = zone;
        var open = zone == Zone.Menu;
        Scrim.OpacityTransition = Motion.Allowed ? new ScalarTransition { Duration = LibraryMenuView.OpenTime } : null;
        Scrim.Opacity = open ? 1 : 0;
        Scrim.IsHitTestVisible = open;
        Menu.Open(open);
        SetTileFocus(_index, true);
        BuildGenres();
        if (EmptyCollection.Visibility == Visibility.Visible) BuildEmptyCollection();
        UpdateHints();
    }

    /// <summary>A (or a tap on the focused tile): Play, or in Updates (#310) update a game whose update waits.</summary>
    private void Activate(Game game)
    {
        if (IsAdd(game)) { App.Services.Sounds.Play(UiSound.Open); AddGameRequested?.Invoke(); return; }
        if (OnUpdates && game.Install == InstallState.UpdateAvailable) { App.Services.Sounds.Play(UiSound.Confirm); UpdateRequested?.Invoke(game); }
        else LaunchRequested?.Invoke(game);
    }

    // ---- Categories -------------------------------------------------------------------------------------------------------

    /// <summary>A category from the menu: the menu closes and the first game has the focus.</summary>
    private void ShowCategory(string key, bool sound = true)
    {
        if (sound) App.Services.Sounds.Play(UiSound.Page);
        _filterKey = key;
        Apply(keepSelection: false);
        SetZone(Home());
    }

    private void ShowGenre(int? tag)
    {
        App.Services.Sounds.Play(UiSound.Page);
        _genre = tag;
        Apply(keepSelection: false);
    }

    /// <summary>
    /// #383: the genres 56 design px from the window's top and the covers from 162; the page itself starts at the window's
    /// top (MainWindow's PlaceTopBar). The menu is beside the sidebar and as high.
    /// </summary>
    private void PlaceRows()
    {
        var width = Scroller.ActualWidth;
        if (width <= 0) return;
        double K(double px) => Math.Round(px * _scale);
        var left = PageLayout.Left;
        GenreBar.Margin = new Thickness(left - GenreRing, K(GenreRow.Top) - GenreRing, 0, 0);
        GenreBar.Height = K(GenreRow.Size) + 2 * GenreRing;
        Repeater.Margin = new Thickness(left, K(GenreRow.GridTop) - K(GenreRow.Top) - K(GenreRow.Size) - GenreRing, 0, 32);
        Menu.Margin = new Thickness(PageLayout.SidebarLeft + K(AppSidebar.Width) + K(24), K(AppSidebar.Top), 0, K(AppSidebar.Bottom));
        // What's left between the icons and the clock.
        HeadingRow.MaxWidth = Math.Max(0, width - left - _genres.Count * K(GenreRow.Size + GenreRow.Gap) - PageLayout.Margin - K(330));
        HeadingName.MaxWidth = HeadingRow.MaxWidth;
        SizeTiles(width);
    }

    private void Move(int index)
    {
        var next = Math.Clamp(index, 0, Math.Max(0, _shown.Count - 1));
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        if (next != _index) Select(next, scroll: true);
    }

    private void ApplyType()
    {
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        TypeScale.Style(HeadingName, TypeScale.TitleToken);
    }

    private string? _lastFilter;

    private void Apply(bool keepSelection)
    {
        // #119: the highlight follows the game by id, not its old position in a list that has since changed.
        List<string> before = keepSelection ? _shown.Select(g => g.Id).ToList() : new();
        var beforeIndex = _index;
        var settings = App.Services.CurrentSettings;
        _items = LibraryRail.Items(_games, settings.Favourites, settings.Collections, _statuses);
        SetGenres(GenreRow.Items(_games, GenresOf));
        var item = Current!;
        _filterKey = item.Key;
        var changed = _shown.Count > 0 && _lastFilter is not null && item.Key != _lastFilter;
        _lastFilter = item.Key;
        _shown = GenreRow.Narrow(LibraryGrid.Apply(_games, item.Filter, _sort), _genre, GenresOf);
        // #339: Installed ends with the "Add a game" tile.
        if (item.Kind == RailKind.Installed && _genre is null) _shown = [.. _shown, GameAtlas.Core.OtherPlatforms.AddedGames.AddTile];

        // #318: a List<Game> by its own type, so CsWinRT can generate its WinRT interface ahead of time; behind
        // IReadOnlyList<Game> a Native AOT build can't hand it to XAML, and the grid (and everything after) stays empty.
        List<Game> shown = [.. _shown];
        Repeater.ItemsSource = shown;
        // A new category crossfades the grid in 150 ms (#101).
        if (changed) Motion.Entrance([Repeater], EntranceKind.Fade, TimeSpan.Zero, TimeSpan.FromMilliseconds(150));

        var emptyCollection = IsEmptyCollection;
        EmptyText.Text = _genre is { } tag ? $"No {GameAtlas.Core.Details.GameGenres.Name(tag)} games here." : "No games here.";
        if (item.Kind == RailKind.Favourites && _genre is null) EmptyText.Text = $"Nothing here yet. Press {ControllerGlyphs.Label("☰")} on a game to add it to your favourites.";
        EmptyText.Visibility = _shown.Count == 0 && !emptyCollection ? Visibility.Visible : Visibility.Collapsed;
        EmptyCollection.Visibility = emptyCollection ? Visibility.Visible : Visibility.Collapsed;
        if (emptyCollection) BuildEmptyCollection();
        Menu.SetRows(LibraryRail.Menu(_items), _filterKey, LibraryGrid.Label(_sort), UpdateSize());

        var keep = before.Count == 0 ? -1 : SelectionFollow.IndexAfter(before, beforeIndex, _shown.Select(g => g.Id).ToList());
        _index = Math.Max(0, keep);
        if (keep < 0) Scroller.ChangeView(null, 0, null, true);
        // The focus never stays on something that's gone: an emptied grid.
        if (_zone is Zone.Grid or Zone.AddGames) _zone = Home();
        BuildGenres();
        Select(_index, scroll: keep >= 0);
        UpdateHints();
    }

    private void Select(int index, bool scroll)
    {
        if (_shown.Count == 0) return;
        SetTileFocus(_index, false);
        _index = Math.Clamp(index, 0, _shown.Count - 1);
        SetTileFocus(_index, true);
        UpdateHints();
        if (!scroll) return;
        // After the current layout pass (#34): the grid may not be laid out yet when the Library is first shown.
        var target = _index;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (target != _index || target >= _shown.Count || !IsLoaded) return;
            try { ScrollToRow(target / Columns, Motion.Allowed); }
            catch (Exception ex) { CrashLog.Write("Library scroll", ex); }
        });
    }

    /// <summary>
    /// Every row is the same height, so where a row is follows from its number. Asking the repeater for the tile and
    /// bringing that into view could leave the grid with only that tile drawn, when a second move came during the scroll.
    /// </summary>
    private void ScrollToRow(int row, bool animate)
    {
        if (_tileSize <= 0) return;
        Scroller.UpdateLayout(); // the games may have just changed: the scroll can't go past the old end
        var height = _posterHeight;
        var top = Repeater.Margin.Top + row * (height + GridLayout.MinRowSpacing);
        var offset = Math.Clamp(top - 0.4 * (Scroller.ViewportHeight - height), 0, Scroller.ScrollableHeight);
        Scroller.ChangeView(null, offset, null, disableAnimation: !animate);
    }

    /// <summary>The prompts for what has the focus. A on a game that isn't installed hands off to its store's installer (#27).</summary>
    private void UpdateHints()
    {
        switch (_zone)
        {
            case Zone.Menu:
                var open = Menu.Focused?.Kind switch { MenuRowKind.Sort => "Change", MenuRowKind.UpdateAll => "Update all", MenuRowKind.NewCollection => "Create", _ => "Open" };
                if (Menu.Focused?.Item?.CanEdit == true) Hints.SetHints(("X", "Edit collection"), ("B", "Back"), ("A", open));
                else Hints.SetHints(("B", "Back"), ("A", open));
                return;
            case Zone.AddGames: Hints.SetHints(("Y", "Search"), ("X", "Edit collection"), ("B", "Home"), ("A", "Add games")); return;
            case Zone.Genres: Hints.SetHints(("Y", "Search"), ("B", _shown.Count > 0 ? "Back to games" : "Back"), ("A", "Show")); return;
        }
        if (_index < _shown.Count && IsAdd(_shown[_index])) { Hints.SetHints(("Y", "Search"), ("B", "Home"), ("A", "Add a game")); return; }
        var game = _index < _shown.Count ? _shown[_index] : null;
        var hints = new List<(string, string)>();
        // #307: a game from Other platforms says which program it opens with.
        if (game?.Other is { } other) hints.Add(("", GameAtlas.Core.OtherPlatforms.OtherPlatformsLibrary.OpensWith(other)));
        var play = game is { IsInstalled: false } ? "Install" : !OnUpdates ? "Play" : game?.Install == InstallState.Updating ? "Progress" : "Update"; // #310
        hints.AddRange([("☰", "Menu"), ("Y", "Search"), ("X", "Game page"), ("B", "Home"), ("A", play)]);
        Hints.SetHints([.. hints]);
    }

    // ---- Genres and the empty collection --------------------------------------------------------------------------------------

    /// <summary>The focus ring round a genre, inside the 10 px between them.</summary>
    private const double GenreRing = 3;

    /// <summary>The row, with the chosen genre and the focus kept when the row changes; a genre that's gone is All genres.</summary>
    private void SetGenres(IReadOnlyList<GenreItem> now)
    {
        var focused = _genreFocus < _genres.Count ? _genres[_genreFocus].Tag : null;
        _genres = now;
        if (!now.Any(g => g.Tag == _genre)) _genre = null;
        _genreFocus = Math.Max(0, now.ToList().FindIndex(g => g.Tag == focused));
    }

    /// <summary>How much there is to download, beside Update all; empty when a game's size isn't known.</summary>
    private string UpdateSize()
    {
        var waiting = _games.Where(g => g.Install == InstallState.UpdateAvailable).ToList();
        return waiting.Count == 0 || waiting.Any(g => g.UpdateBytes is not > 0) ? "" : GameAtlas.Core.Activity.ActivityBoard.Size(waiting.Sum(g => g.UpdateBytes!.Value));
    }

    private void BuildGenres()
    {
        double K(double px) => Math.Round(px * _scale);
        GenreIcons.Children.Clear();
        GenreIcons.Spacing = K(GenreRow.Gap) - 2 * GenreRing;
        var focus = _zone == Zone.Genres && !_covered ? _genreFocus : -1;
        for (var i = 0; i < _genres.Count; i++)
        {
            var (genre, on, index) = (_genres[i], _genres[i].Tag == _genre, i);
            var size = K(GenreRow.Size);
            var button = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(K(18)),
                Background = new SolidColorBrush(on ? Accent.Fill : Color.FromArgb(0xDB, 0x1C, 0x23, 0x30)),
                Child = GenreIcon.Create(genre.Tag, K(36), on ? Accent.Ink : Color.FromArgb(255, 0xE3, 0xE8, 0xEE)),
            };
            var ring = new Border { Child = button, BorderThickness = new Thickness(GenreRing), CornerRadius = new CornerRadius(K(18) + GenreRing), BorderBrush = new SolidColorBrush(i == focus ? Colors.White : Colors.Transparent) };
            AutomationProperties.SetName(ring, $"{genre.Name}, {(genre.Count == 1 ? "1 game" : $"{genre.Count:N0} games")}{(on ? ", selected" : "")}");
            ToolTipService.SetToolTip(ring, genre.Name);
            ring.Tapped += (_, e) => { e.Handled = true; if (_zone == Zone.Menu) return; _genreFocus = index; ShowGenre(genre.Tag); };
            GenreIcons.Children.Add(ring);
        }
        BuildHeading(_genres[Math.Clamp(focus >= 0 ? focus : _genres.ToList().FindIndex(g => g.Tag == _genre), 0, _genres.Count - 1)]);
        if (focus >= 0 && focus != _announcedGenre) Announce(GenreIcons.Children[focus]);
        _announcedGenre = focus;
    }

    private int _announcedGenre = -1;

    /// <summary>The focus here isn't a XAML focus, so Narrator is told the genre as it moves.</summary>
    private void Announce(UIElement genre) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(this);
            peer?.RaiseNotificationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationKind.Other,
                Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationProcessing.MostRecent, AutomationProperties.GetName(genre), "GameAtlasGenres");
        }
        catch (Exception ex) { CrashLog.Write("Genres", ex); }
    });

    /// <summary>The genre beside the icons, after the category when that isn't All games. A store is its logo, never its name.</summary>
    private void BuildHeading(GenreItem genre)
    {
        var store = Current is { Kind: RailKind.Store } item ? item.Filter.Store : null;
        HeadingLogo.Content = store is { } s ? StoreIcons.Logo(s, TypeScale.Section) : null;
        HeadingLogo.Visibility = store is null ? Visibility.Collapsed : Visibility.Visible;
        HeadingRow.Margin = new Thickness(Math.Round(18 * _scale), 0, 0, 0);
        HeadingName.Text = store is null ? GenreRow.Heading(Current, genre) : $"· {genre.Name}";
        AutomationProperties.SetName(HeadingRow, $"{GenreRow.Heading(Current, genre)}. Opens the categories.");
    }

    /// <summary>#372: "Nothing here yet", where games come from, and one button.</summary>
    private void BuildEmptyCollection()
    {
        EmptyCollection.Children.Clear();
        EmptyCollection.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 64, Foreground = new SolidColorBrush(Accent.Line) });
        TextBlock Line(string text, TypeToken token, Color color)
        {
            var t = TypeScale.Text(text, token);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.TextAlignment = TextAlignment.Center;
            t.TextWrapping = TextWrapping.WrapWholeWords;
            t.Foreground = new SolidColorBrush(color);
            return t;
        }
        EmptyCollection.Children.Add(Line("Nothing here yet", TypeScale.TitleToken, TypeScale.Primary));
        EmptyCollection.Children.Add(Line("Add games here, or from a game's menu.", TypeScale.BodyToken, TypeScale.SecondaryColor));
        var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PadGlyph.Create("A"));
        var label = TypeScale.Text("Add games", TypeScale.SectionToken);
        label.Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14));
        words.Children.Add(label);
        var focused = _zone == Zone.AddGames && !_covered;
        var button = new Border
        {
            Child = new Border { Child = words, Background = new SolidColorBrush(Color.FromArgb(255, 0xF4, 0xF7, 0xFA)), CornerRadius = new CornerRadius(32), Padding = new Thickness(32, 14, 32, 14) },
            CornerRadius = new CornerRadius(38), BorderThickness = new Thickness(5), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
            BorderBrush = new SolidColorBrush(focused ? Accent.Fill : Colors.Transparent),
        };
        AutomationProperties.SetName(button, "Add games");
        button.Tapped += (_, e) => { e.Handled = true; AddGames(); };
        EmptyCollection.Children.Add(button);
    }

    // ---- Tiles ------------------------------------------------------------------------------------------------------------

    private void SetTileFocus(int index, bool focused) => CellAt(index)?.Focus(FocusFor(focused));

    /// <summary>With the focus on the genres or the menu, the game it goes back to keeps a faint outline (#18).</summary>
    private TileFocus FocusFor(bool mine) => !mine ? TileFocus.None : _covered || _zone != Zone.Grid ? TileFocus.Current : TileFocus.Focused;

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not LibraryCell cell || args.Index >= _shown.Count) return;
        var tile = cell.Tile;
        tile.FocusScale = GridFocusScale;
        tile.Shape = TileShape.Poster;
        if (_tileSize > 0) SizeTile(cell);
        tile.SetGame(_shown[args.Index]);
        cell.Focus(FocusFor(args.Index == _index));
        cell.Tapped -= OnTileTapped;
        cell.Tapped += OnTileTapped;
        cell.PointerEntered -= OnTileHovered;
        cell.PointerEntered += OnTileHovered;
        cell.RightTapped -= OnTileRightTapped;
        cell.RightTapped += OnTileRightTapped;
    }

    /// <summary>#292: the mouse moves the focus (only after it moved, never as the grid scrolls under a still pointer).</summary>
    private void OnTileHovered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || !PointerCursor.MovedLast) return;
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index >= 0 && _zone != Zone.Menu && (index != _index || _zone != Zone.Grid)) { _zone = Zone.Grid; BuildGenres(); Select(index, scroll: false); }
    }

    /// <summary>#292: right-click (or a long press) opens the game menu.</summary>
    private void OnTileRightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0 || index >= _shown.Count || IsAdd(_shown[index])) return;
        e.Handled = true;
        if (index != _index) Select(index, scroll: false);
        SetZone(Zone.Grid);
        App.Services.Sounds.Play(UiSound.Open);
        MenuRequested?.Invoke(_shown[index]);
    }

    private void OnTileTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        SetZone(Zone.Grid);
        if (index == _index) Activate(_shown[index]);
        else Select(index, scroll: true);
    }

    private double _tileSize;

    /// <summary>Focused tiles grow by the grid rule's 1.04 (#61).</summary>
    private static float GridFocusScale => TileGrid.Focus;

    /// <summary>#447: the tile size changed: the grid takes the new columns at once. The focused game stays focused and is kept in view.</summary>
    public void SetTileSize()
    {
        _tileSize = 0; // size again even if the tile width rounds the same
        PlaceRows();
        if (_shown.Count > 0) ScrollToRow(_index / Columns, animate: false);
    }

    /// <summary>
    /// #447: the tile size's columns across the page. Only applied when it changes, and set on the tiles themselves, so the
    /// grid never measures them bigger than this (#34).
    /// </summary>
    private void SizeTiles(double width)
    {
        // The grid runs to the window's edge, so rounding can't drop a column; the sizes keep it off the right margin.
        var (size, gap) = (TileGrid.Fit(width - PageLayout.Left - PageLayout.Margin, Columns), TileGrid.Gap);
        if (Math.Abs(size - _tileSize) < 0.5 && GridLayout.MinColumnSpacing == gap && GridLayout.MaximumRowsOrColumns == Columns) return;
        _tileSize = size;
        GridLayout.MaximumRowsOrColumns = Columns;
        GridLayout.MinColumnSpacing = gap;
        GridLayout.MinRowSpacing = gap;
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = _posterHeight = TileGrid.PosterHeight(size);
        for (var i = 0; i < _shown.Count; i++)
            if (CellAt(i) is { } cell) SizeTile(cell);
    }

    private void SizeTile(LibraryCell cell)
    {
        cell.SetSize(_tileSize, TileGrid.PosterHeight(_tileSize));
        cell.Tile.SetDecodeWidth((int)Math.Round(_tileSize * GridFocusScale * PageLayout.Raster));
    }
}
