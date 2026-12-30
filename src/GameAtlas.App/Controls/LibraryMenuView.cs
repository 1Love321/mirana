using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #383: the Library's category menu, 600 design px wide beside the sidebar: Sort, the categories with their number of
/// games, Update all and New collection (<see cref="LibraryRail.Menu"/>). Stores are their logo and count, never their
/// name. It scrolls with the focus and fades where it's cut off. No input is taken here: the Library passes it on while
/// the menu is open. Built in code.
/// </summary>
public sealed partial class LibraryMenuView : UserControl
{
    public static readonly TimeSpan OpenTime = TimeSpan.FromMilliseconds(180);
    public const double PanelWidth = 600;
    private const double RowHeight = 76, TileSize = 52;
    private static readonly Color PanelFill = C(0x151A25), FocusFill = C(0x222836), CountColor = C(0x9AA3B2), Line = C(0x2A313C);

    private readonly Border _panel = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch };
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled };
    private readonly StackPanel _rows = new();
    private readonly List<(Border Glow, Border Frame)> _frames = [];
    private IReadOnlyList<MenuRow> _menu = [];
    private string _current = "", _sort = "", _update = "";

    /// <summary>A row was tapped or clicked.</summary>
    public event Action<int>? Chosen;
    /// <summary>Right-click (or a long press) on one of the player's collections.</summary>
    public event Action<int>? EditRequested;

    public bool IsOpen { get; private set; }
    /// <summary>The focused row while the menu is open.</summary>
    public int Index { get; private set; }
    internal MenuRow? Focused => Index >= 0 && Index < _menu.Count ? _menu[Index] : null;

    public LibraryMenuView()
    {
        IsTabStop = false;
        _scroller.Content = _rows;
        _panel.Child = _scroller;
        Content = _panel;
        EdgeFade.Attach(_scroller, top: 48, bottom: 72, eased: true);
        TypeScale.Changed += () => { if (IsOpen) Build(); };
        Visibility = Visibility.Collapsed;
    }

    /// <param name="sort">The order in use, on the Sort row.</param>
    /// <param name="update">Beside Update all: how much there is to download.</param>
    public void SetRows(IReadOnlyList<MenuRow> menu, string current, string sort, string update)
    {
        var same = _menu.Count == menu.Count && _sort == sort && _update == update && _current == current && _menu.Zip(menu).All(p => Same(p.First, p.Second));
        var focused = Focused;
        (_menu, _current, _sort, _update) = (menu, current, sort, update);
        // The focus stays on its row when one above it comes or goes.
        if (focused?.Item is { } item) Index = LibraryRail.RowOf(menu, item.Key);
        else if (focused is not null && menu.ToList().FindIndex(r => r.Kind == focused.Kind) is var at and >= 0) Index = at;
        Index = Math.Clamp(Index, 0, Math.Max(0, menu.Count - 1));
        if (IsOpen && !same) Build();
    }

    /// <summary>The same row on screen: name, count and posters (the filters' id sets are never compared).</summary>
    private static bool Same(MenuRow a, MenuRow b) => a.Kind == b.Kind && a.StartsGroup == b.StartsGroup && (a.Item, b.Item) switch
    {
        ({ } x, { } y) => x.Key == y.Key && x.Name == y.Name && x.Count == y.Count && x.Covers.Select(g => g.Art.Cover).SequenceEqual(y.Covers.Select(g => g.Art.Cover)),
        (null, null) => true,
        _ => false,
    };

    /// <summary>Opens with the focus on the category in use.</summary>
    public void Open(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) return;
        Index = LibraryRail.RowOf(_menu, _current);
        Build();
        Announce();
        FadeIn();
    }

    /// <summary>▲▼: false at either end.</summary>
    public bool Move(int by)
    {
        var next = Math.Clamp(Index + by, 0, _menu.Count - 1);
        if (next == Index) return false;
        FocusOn(next);
        return true;
    }

    public void FocusOn(int index)
    {
        Index = Math.Clamp(index, 0, Math.Max(0, _menu.Count - 1));
        Paint();
        Announce();
        BringIntoView(animate: true);
    }

    private static double K(double px) => Math.Round(px * PageLayout.Scale);

    private void Build()
    {
        _rows.Children.Clear();
        _frames.Clear();
        _panel.Width = K(PanelWidth);
        _panel.CornerRadius = new CornerRadius(K(22));
        _panel.Background = new SolidColorBrush(PanelFill);
        _panel.Padding = new Thickness(K(14), 0, K(14), 0);
        _rows.Padding = new Thickness(0, K(18), 0, K(18));
        for (var i = 0; i < _menu.Count; i++)
        {
            if (_menu[i].StartsGroup) _rows.Children.Add(new Border { Height = 1, Margin = new Thickness(K(14), K(10), K(14), K(10)), Background = new SolidColorBrush(Line) });
            _rows.Children.Add(Row(_menu[i], i));
        }
        Paint();
        BringIntoView(animate: false);
    }

    private string Value(MenuRow row) => row.Kind switch
    {
        MenuRowKind.Sort => _sort,
        MenuRowKind.UpdateAll => _update,
        MenuRowKind.Category => $"{row.Item!.Count:N0}",
        _ => "",
    };

    private static string Name(MenuRow row) => row.Kind switch
    {
        MenuRowKind.Sort => "Sort",
        MenuRowKind.UpdateAll => "Update all",
        MenuRowKind.NewCollection => "New collection",
        _ => row.Item!.Name,
    };

    private string Spoken(MenuRow row) => row.Item is { } item ? $"{item.Name}, {item.CountText}{(item.Key == _current ? ", selected" : "")}"
        : Value(row) is { Length: > 0 } value ? $"{Name(row)}, {value}" : Name(row);

    private FrameworkElement Row(MenuRow row, int index)
    {
        var grid = new Grid { Padding = new Thickness(K(8), 0, K(12), 0), ColumnSpacing = K(18), Background = new SolidColorBrush(Colors.Transparent), MinHeight = K(RowHeight) - 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = row.Item is { } item ? Tile(item, K(TileSize)) : Action(row.Kind switch { MenuRowKind.Sort => "\uE8CB", MenuRowKind.UpdateAll => "\uE896", _ => "\uE710" });
        tile.VerticalAlignment = VerticalAlignment.Center;
        if (row.Item?.Kind == RailKind.Platform) tile.Margin = new Thickness(K(28), 0, 0, 0); // inside Other platforms
        grid.Children.Add(tile);
        // A store is its logo (the tile) and its count, never its name.
        if (row.Item?.Kind != RailKind.Store)
        {
            var name = Words(Name(row), 30, TypeScale.Primary);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
        }
        var value = Words(Value(row), 28, CountColor);
        TypeScale.Tabular(value);
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);
        // The white focus ring with the accent's glow round it; both clear until the row has the focus.
        var frame = new Border { Child = grid, CornerRadius = new CornerRadius(K(16) + 3), BorderThickness = new Thickness(3) };
        var glow = new Border { Child = frame, CornerRadius = new CornerRadius(K(16) + 7), BorderThickness = new Thickness(4) };
        _frames.Add((glow, frame));
        AutomationProperties.SetName(glow, Spoken(row));
        glow.Tapped += (_, e) => { e.Handled = true; Chosen?.Invoke(index); };
        if (row.Item is { CanEdit: true }) glow.RightTapped += (_, e) => { e.Handled = true; EditRequested?.Invoke(index); };
        return glow;
    }

    private static TextBlock Words(string text, double size, Color ink) => new()
    {
        Text = text, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(size * PageLayout.Scale),
        Foreground = new SolidColorBrush(ink), VerticalAlignment = VerticalAlignment.Center,
    };

    private static Grid Action(string glyph)
    {
        var size = K(TileSize);
        var tile = new Grid { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(FocusFill) };
        tile.Children.Add(new FontIcon { Glyph = glyph, FontSize = Math.Round(size * 0.46), Foreground = new SolidColorBrush(TypeScale.Primary) });
        return tile;
    }

    private void Paint()
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            var (glow, frame) = _frames[i];
            var focused = IsOpen && i == Index;
            frame.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
            glow.BorderBrush = new SolidColorBrush(focused ? Accent.FillAt(0x73) : Colors.Transparent);
            frame.Background = new SolidColorBrush(focused ? FocusFill : _menu[i].Item?.Key == _current ? Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF) : Colors.Transparent);
        }
    }

    /// <summary>The focus here isn't a XAML focus, so Narrator is told the row as it moves.</summary>
    private void Announce() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            if (!IsOpen || !IsLoaded || Focused is not { } row) return;
            var peer = FrameworkElementAutomationPeer.FromElement(this) ?? FrameworkElementAutomationPeer.CreatePeerForElement(this);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, Spoken(row), "GameAtlasCategories");
        }
        catch (Exception ex) { CrashLog.Write("Categories", ex); }
    });

    /// <summary>The category's art: a store's logo, a collection's four posters, or a gradient with an icon.</summary>
    private static Grid Tile(RailItem item, double size)
    {
        var (from, to, glyph) = item.Kind switch
        {
            RailKind.Installed => (0x1F7A6B, 0x5FD6B4, "\uE896"),
            RailKind.Updates => (0x1F5A9A, 0x5FA8E6, "\uE895"),
            RailKind.Favourites => (Rgb(Accent.Fill), 0xF06BB0, "\uEB52"),
            RailKind.OtherPlatforms => (0x5A3B86, 0x5A3B86, "\uE7FC"),
            RailKind.Platform => (0x3A2E57, 0x3A2E57, "\uE7FC"),
            RailKind.Progress => item.Name == LibraryRail.Label(LibraryProgress.Beaten) ? (0x8A6A1F, 0xE8C15F, "\uE73E")
                : item.Name == LibraryRail.Label(LibraryProgress.InProgress) ? (0x2F6FA8, 0x6BC4F0, "\uE768") : (0x3A4252, 0x6B7688, "\uE823"),
            RailKind.Collection => Shade(item.Name),
            RailKind.Store => (StoreFill(item.Filter.Store), StoreFill(item.Filter.Store), ""),
            _ => (Rgb(Accent.Fill), Rgb(Accent.Line), "\uE80A"),
        };
        var tile = new Grid
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(Math.Round(size * 14 / 96)), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops = { new GradientStop { Color = C(from), Offset = 0 }, new GradientStop { Color = C(to), Offset = 1 } },
            },
        };
        if (item.Kind == RailKind.Store && item.Filter.Store is { } store)
        {
            var logo = StoreIcons.Logo(store, Math.Round(size * 0.46));
            logo.HorizontalAlignment = HorizontalAlignment.Center;
            logo.VerticalAlignment = VerticalAlignment.Center;
            tile.Children.Add(logo);
            return tile;
        }
        tile.Children.Add(new FontIcon
        {
            Glyph = glyph, FontSize = Math.Round(size * 0.38), Foreground = new SolidColorBrush(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        if (item.Covers.Count == GameAtlas.Core.Library.GameCollections.Posters)
        {
            tile.RowDefinitions.Add(new RowDefinition());
            tile.RowDefinitions.Add(new RowDefinition());
            tile.ColumnDefinitions.Add(new ColumnDefinition());
            tile.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var child in tile.Children.OfType<FrameworkElement>()) { Grid.SetRowSpan(child, 2); Grid.SetColumnSpan(child, 2); }
            _ = PostersAsync(tile, item.Covers, (int)Math.Ceiling(size));
        }
        return tile;
    }

    /// <summary>Four posters over the gradient, once all four are there (never three and a gap).</summary>
    private static async Task PostersAsync(Grid tile, IReadOnlyList<Game> games, int decode)
    {
        try
        {
            var art = await Task.WhenAll(games.Select(g => ImageLoader.LoadAsync(g.Art.Cover, decode)));
            if (art.Any(a => a is null)) return;
            tile.Children.Clear();
            for (var i = 0; i < art.Length; i++)
            {
                var image = new Image { Source = art[i], Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
                Grid.SetRow(image, i / 2);
                Grid.SetColumn(image, i % 2);
                tile.Children.Add(image);
            }
        }
        catch (Exception ex) { CrashLog.Write("Collection posters", ex); } // the gradient stays
    }

    /// <summary>A collection's own colours, from its name, so two collections don't look the same.</summary>
    private static (int From, int To, string Glyph) Shade(string name)
    {
        (int, int)[] pairs = [(0x7A3FA8, 0xD68CF0), (0xA8452F, 0xF0A06B), (0x2F6FA8, 0x6BC4F0), (0x8A6A1F, 0xE8C15F), (0x2F8A5A, 0x8CE0A8), (0xA82F62, 0xF08CB4)];
        var h = 17;
        foreach (var c in name) h = unchecked(h * 31 + c);
        var (from, to) = pairs[(int)((uint)h % (uint)pairs.Length)];
        return (from, to, "\uE8B7");
    }

    private static int StoreFill(StoreId? store) => store switch
    {
        StoreId.Steam => 0x2A4A78,
        StoreId.Xbox => 0x2F6B3A,
        StoreId.Epic => 0x2B2F3A,
        _ => 0x4A3B6B,
    };

    /// <summary>After the layout pass (#34), so a list that was just built has sizes.</summary>
    private void BringIntoView(bool animate) =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || Index >= _frames.Count) return;
            _frames[Index].Glow.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = animate && Motion.Allowed });
        });

    private void FadeIn()
    {
        if (!Motion.Allowed) return;
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(_panel);
            var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, Motion.Ease(visual.Compositor));
            fade.Duration = OpenTime;
            visual.StartAnimation("Opacity", fade);
        }
        catch (Exception ex) { CrashLog.Write("Categories", ex); } // cosmetic only
    }

    private static int Rgb(Color c) => c.R << 16 | c.G << 8 | c.B;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
