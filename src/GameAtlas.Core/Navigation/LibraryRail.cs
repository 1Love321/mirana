using GameAtlas.Core.Analytics;
using GameAtlas.Core.Library;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

public enum RailKind { All, Installed, Updates, Favourites, Progress, Store, OtherPlatforms, Platform, Collection }

/// <summary>One category in the Library's menu (#371, #383).</summary>
/// <param name="Name">What it's called. For a store it's the accessible name only: the menu shows its logo.</param>
/// <param name="Covers">A collection's four posters; empty with fewer than four games.</param>
public sealed record RailItem(string Key, RailKind Kind, string Name, int Count, LibraryFilter Filter, IReadOnlyList<Game> Covers)
{
    public string CountText => Count == 1 ? "1 game" : $"{Count:N0} games";
    /// <summary>Only the player's own collections can be renamed, changed or deleted.</summary>
    public bool CanEdit => Kind == RailKind.Collection;
    /// <summary>The collection's id, for <see cref="RailKind.Collection"/>.</summary>
    public string? CollectionId => Kind == RailKind.Collection ? Key[LibraryRail.CollectionPrefix.Length..] : null;
}

/// <summary>#383: the categories by how far the player is.</summary>
public enum LibraryProgress { NotPlayed, InProgress, Beaten }

/// <summary>#383: a row of the category menu: a category, or one of its three actions.</summary>
public enum MenuRowKind { Sort, Category, UpdateAll, NewCollection }

/// <param name="Item">The category, for <see cref="MenuRowKind.Category"/>.</param>
/// <param name="StartsGroup">A line above it.</param>
public sealed record MenuRow(MenuRowKind Kind, RailItem? Item = null, bool StartsGroup = false);

/// <summary>The Library's categories in order (#371), and the menu they're in (#383).</summary>
public static class LibraryRail
{
    public const string CollectionPrefix = "collection:";
    public const string FavouritesKey = "favourites";

    /// <summary>
    /// All games, Installed, Updates (only with one waiting), Favourites; Not played, In progress and Beaten; each store
    /// with games, Other platforms and its platforms (when there's more than one kind); then the player's collections in
    /// the order they were made.
    /// </summary>
    /// <param name="statuses">Each game's progress, by id; a game without one goes by its play time.</param>
    public static IReadOnlyList<RailItem> Items(IReadOnlyCollection<Game> games, IReadOnlyCollection<string> favourites,
        IReadOnlyCollection<GameCollection> collections, IReadOnlyDictionary<string, PlayStatus>? statuses = null)
    {
        var items = new List<RailItem>();
        var filters = LibraryGrid.Filters(games);
        void Add(LibraryFilter f, int count, RailKind kind, string? name = null) => items.Add(new(f.Key, kind, name ?? f.Label, count, f, []));

        foreach (var (f, count) in filters.Where(f => f.Filter.Store is null))
            Add(f, count, f.UpdatesOnly ? RailKind.Updates : f.InstalledOnly ? RailKind.Installed : RailKind.All, f.Key == LibraryFilter.All.Key ? "All games" : null);
        var pinned = new LibraryFilter(FavouritesKey, "Favourites") { Ids = favourites.ToHashSet() };
        Add(pinned, games.Count(pinned.Matches), RailKind.Favourites);
        foreach (var progress in Enum.GetValues<LibraryProgress>())
        {
            var ids = games.Where(g => ProgressOf(g, statuses is not null && statuses.TryGetValue(g.Id, out var s) ? s : null) == progress).Select(g => g.Id).ToHashSet();
            Add(new LibraryFilter("progress:" + progress, Label(progress)) { Ids = ids }, ids.Count, RailKind.Progress);
        }
        foreach (var (f, count) in filters.Where(f => f.Filter.Store is not null))
        {
            Add(f, count, f.Store == StoreId.Other ? RailKind.OtherPlatforms : RailKind.Store);
            if (f.Store != StoreId.Other) continue;
            foreach (var (platform, label, n) in OtherPlatforms.OtherPlatformsLibrary.PlatformFilters(games).Where(p => p.Platform is not null && p.Count < count))
                Add(new LibraryFilter("platform:" + platform!.ToLowerInvariant(), label, StoreId.Other) { Platform = platform }, n, RailKind.Platform);
        }
        foreach (var c in collections)
        {
            var filter = new LibraryFilter(CollectionPrefix + c.Id, c.Name) { Ids = c.Games.ToHashSet() };
            var inside = LibraryGrid.Apply(games, filter, LibrarySort.RecentlyPlayed);
            items.Add(new(filter.Key, RailKind.Collection, c.Name, inside.Count, filter,
                inside.Count >= GameCollections.Posters ? inside.Take(GameCollections.Posters).ToList() : []));
        }
        return items;
    }

    /// <summary>
    /// #383: the menu: Sort, the categories in their groups, Update all under Updates, and New collection at the end.
    /// </summary>
    public static IReadOnlyList<MenuRow> Menu(IReadOnlyList<RailItem> items)
    {
        var rows = new List<MenuRow> { new(MenuRowKind.Sort) };
        int? before = null;
        foreach (var item in items)
        {
            var group = Group(item.Kind);
            rows.Add(new(MenuRowKind.Category, item, StartsGroup: group != before));
            before = group;
            if (item.Kind == RailKind.Updates) rows.Add(new(MenuRowKind.UpdateAll));
        }
        rows.Add(new(MenuRowKind.NewCollection, StartsGroup: before != Group(RailKind.Collection)));
        return rows;
    }

    private static int Group(RailKind kind) => kind switch
    {
        RailKind.Progress => 1,
        RailKind.Store or RailKind.OtherPlatforms or RailKind.Platform => 2,
        RailKind.Collection => 3,
        _ => 0,
    };

    /// <summary>The menu's row for a category: where the focus starts.</summary>
    public static int RowOf(IReadOnlyList<MenuRow> rows, string key)
    {
        for (var i = 0; i < rows.Count; i++) if (rows[i].Item?.Key == key) return i;
        return Math.Min(1, rows.Count - 1); // All games
    }

    /// <summary>Where a category is; one that's gone (its last update finished) falls back to All games.</summary>
    public static int IndexOf(IReadOnlyList<RailItem> items, string key)
    {
        for (var i = 0; i < items.Count; i++) if (items[i].Key == key) return i;
        return 0;
    }

    /// <summary>#372: after a collection is deleted, the focus goes to the row above it.</summary>
    public static string KeyAbove(IReadOnlyList<RailItem> items, string key) => items[Math.Max(0, IndexOf(items, key) - 1)].Key;

    public static string Label(LibraryProgress progress) => progress switch
    {
        LibraryProgress.InProgress => "In progress",
        LibraryProgress.Beaten => "Beaten",
        _ => "Not played",
    };

    /// <summary>
    /// How far a game is. Beaten includes Completed. An abandoned game, or an online one whose
    /// progress isn't tracked, is in none of them once it has been played.
    /// </summary>
    public static LibraryProgress? ProgressOf(Game game, PlayStatus? status)
    {
        var played = game.PlaytimeMinutes is > 0 || game.LastPlayed is not null;
        return status switch
        {
            PlayStatus.Beaten or PlayStatus.Completed => LibraryProgress.Beaten,
            PlayStatus.Playing => LibraryProgress.InProgress,
            PlayStatus.NotStarted => played ? LibraryProgress.InProgress : LibraryProgress.NotPlayed,
            PlayStatus.Abandoned => null,
            PlayStatus.NotTracked => played ? null : LibraryProgress.NotPlayed,
            _ => played ? LibraryProgress.InProgress : LibraryProgress.NotPlayed,
        };
    }
}
