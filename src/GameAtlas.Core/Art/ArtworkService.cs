using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

/// <summary>
/// #466/#468: a game's artwork: its own store's, then what earlier versions looked up and saved (only where the store has
/// nothing; never fetched again), then the player's own picks over it. <see cref="Game.DefaultArt"/> is the first two;
/// <see cref="Game.Art"/> adds the picks.
/// </summary>
/// <param name="fromStore">The poster and background the store's catalogue gave for a game (Xbox), or null.</param>
public sealed class ArtworkService(ArtCache cache, ArtStore store, Func<Game, GameArt?>? fromStore = null) : ILibraryEnricher
{
    /// <summary>
    /// #64: the store's own poster, background and logo saved on this PC, so Home and the Library
    /// open without the network. Store servers only, a few at a time; files already saved are skipped.
    /// Posters for every game, backgrounds and logos for installed games.
    /// </summary>
    public async Task<int> SaveStoreArtAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        var urls = games.SelectMany(g => (g.IsInstalled ? new[] { g.Art.Cover, g.Art.Hero, g.Art.Logo } : [g.Art.Cover])
                .Where(u => u is not null && u.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                            && !u.Contains("steamgriddb", StringComparison.OrdinalIgnoreCase))
                .Select(u => u!))
            .Distinct()
            .Where(u => !File.Exists(cache.PathFor(u)))
            .ToList();
        var saved = 0;
        await Parallel.ForEachAsync(urls, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (url, token) =>
        {
            if (await cache.GetAsync(url, token) is not null) Interlocked.Increment(ref saved);
        });
        return saved;
    }

    /// <summary>
    /// Settings › Library › Clear saved artwork (#64): deletes the saved images, which the next sync saves again. The
    /// player's picks and what earlier versions looked up stay: nothing fetches those again (#466).
    /// </summary>
    public async Task<int> ClearSavedAsync()
    {
        var keep = (await store.OverridesAsync()).Values.Concat((await store.AutoAsync()).Values.Select(a => a.Art))
            .SelectMany(a => new[] { a.Cover, a.Hero, a.Logo, a.Icon, a.Square })
            .Where(p => p is not null && !p.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetFullPath(p!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var deleted = 0;
        if (!Directory.Exists(cache.Folder)) return 0;
        foreach (var file in Directory.EnumerateFiles(cache.Folder, "*", SearchOption.AllDirectories))
        {
            if (keep.Contains(Path.GetFullPath(file))) continue;
            try { File.Delete(file); deleted++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: stays until next time
        }
        return deleted;
    }

    public async Task<IReadOnlyList<Game>> ApplyKnownAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        await store.FixNonPosterCoversAsync(MeasureLocal);
        var auto = await store.AutoAsync();
        var overrides = await store.OverridesAsync();
        return games.Select(g => Compose(g, auto, overrides)).ToList();
    }

    /// <summary>Width / height of a local image file, or null for a web address or an unreadable file.</summary>
    private static double? MeasureLocal(string path) =>
        path.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ? null : ImageSize.Aspect(path);

    public async Task<Game> ResetAsync(Game game, ArtKind? kind = null)
    {
        await store.ResetAsync(game.Id, kind);
        if (kind == ArtKind.Cover) await store.ResetAsync(game.Id, ArtKind.Square);
        return Compose(game, await store.AutoAsync(), await store.OverridesAsync());
    }

    public async Task<bool> HasOverrideAsync(string gameId) => (await store.OverridesAsync()).ContainsKey(gameId);

    /// <summary>
    /// #294: whether the player changed this slot (what <see cref="ResetAsync"/> with the same kind puts back). The
    /// cover counts the square art too, as resetting the cover resets both.
    /// </summary>
    public async Task<bool> HasOverrideAsync(string gameId, ArtKind kind)
    {
        if ((await store.OverridesAsync()).GetValueOrDefault(gameId) is not { } art) return false;
        return art.Get(kind) is not null || (kind == ArtKind.Cover && art.Get(ArtKind.Square) is not null);
    }

    private Game Compose(Game g, IReadOnlyDictionary<string, AutoArt> auto, IReadOnlyDictionary<string, GameArt> overrides)
    {
        var defaults = (auto.GetValueOrDefault(g.Id)?.Art ?? new GameArt()).Overlay(StoreArt(g).Overlay(fromStore?.Invoke(g)));
        return g with { DefaultArt = defaults, Art = defaults.Overlay(overrides.GetValueOrDefault(g.Id)) };
    }

    /// <summary>Store + automatic art: a fresh scan has only Art; a composed game has DefaultArt.</summary>
    private static GameArt StoreArt(Game g) => g.DefaultArt ?? g.Art;
}
