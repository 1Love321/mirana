using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

/// <summary>One icon in the Library's genre row; a null tag is All genres.</summary>
public sealed record GenreItem(int? Tag, string Name, int Count);

/// <summary>
/// #383: the genres at the top of the Library: All genres, then the ones the player has most games of. They come from
/// every game, so the row stays the same in every category. Sizes are design px (<see cref="DesignBoard"/>).
/// </summary>
public static class GenreRow
{
    /// <summary>Icons in the row, All genres included.</summary>
    public const int Most = 11;
    public const double Top = PageSides.Space, Size = 70, Gap = 10, GridTop = 162;

    public static readonly GenreItem All = new(null, "All genres", 0);

    public static IReadOnlyList<GenreItem> Items(IReadOnlyCollection<Game> games, Func<Game, IReadOnlyList<int>> genresOf) =>
        [All with { Count = games.Count }, .. games.SelectMany(g => genresOf(g).Distinct()).GroupBy(t => t)
            .Where(g => GameGenres.Name(g.Key) is not null)
            .Select(g => new GenreItem(g.Key, GameGenres.Name(g.Key)!, g.Count()))
            .OrderByDescending(g => g.Count).ThenBy(g => g.Name, StringComparer.Ordinal).Take(Most - 1)];

    /// <summary>The games of a genre, in the order they came; all of them for All genres.</summary>
    public static IReadOnlyList<Game> Narrow(IReadOnlyList<Game> games, int? tag, Func<Game, IReadOnlyList<int>> genresOf) =>
        tag is not { } t ? games : games.Where(g => genresOf(g).Contains(t)).ToList();

    /// <summary>The words beside the icons: the genre, after the category when that isn't All games.</summary>
    public static string Heading(RailItem? category, GenreItem genre) =>
        category is null or { Kind: RailKind.All } ? genre.Name : $"{category.Name} · {genre.Name}";
}
