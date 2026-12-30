using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.ForYou;

/// <summary>
/// #460: games the player owns and hasn't installed, for the free spots in Stage Left: the best matches with what they
/// played first, then other unplayed games A–Z. Matching goes by the stores' genre tags, on this device.
/// </summary>
public static class InstallPicks
{
    /// <param name="statuses">Where each game stands, by game id.</param>
    /// <param name="genres">A game's genres as Steam's tag numbers.</param>
    /// <param name="notForMe">Titles the player said "Not for me" to.</param>
    public static IReadOnlyList<Game> For(IReadOnlyList<Game> games, IReadOnlyDictionary<string, PlayStatus> statuses, Func<Game, IReadOnlyList<int>> genres,
        IReadOnlyCollection<string> favourites, IReadOnlyCollection<string> hidden, IEnumerable<string> notForMe, int count, DateTimeOffset now)
    {
        if (count <= 0) return [];
        PlayStatus Status(Game g) => statuses.GetValueOrDefault(g.Id, PlayStatus.NotStarted);
        var no = notForMe.Select(Key).ToHashSet();
        var free = games.Where(g => g.Install == InstallState.NotInstalled && g.Other is null && !(g.PlaytimeMinutes > 0) && g.LastPlayed is null
            && Status(g) == PlayStatus.NotStarted && !hidden.Contains(g.Id) && !no.Contains(Key(g.Title))).ToList();
        if (free.Count == 0) return [];

        var likes = new Dictionary<int, double>();
        var basis = 0;
        foreach (var g in games)
        {
            var seen = new OwnedGame(g.Title, [], [], [], g.PlaytimeMinutes ?? 0, g.LastPlayed, Status(g), favourites.Contains(g.Id));
            var against = seen.Status == PlayStatus.Abandoned;
            if (!against && !Recommender.Qualifies(seen)) continue;
            if (!against) basis++;
            var weight = against ? -0.6 * (1 + Math.Log(1 + seen.Minutes / 60.0)) : Recommender.Weight(seen, now);
            foreach (var t in genres(g).Distinct()) likes[t] = likes.GetValueOrDefault(t) + weight;
        }
        var most = Math.Max(1, likes.Values.DefaultIfEmpty(0).Max());
        // With too few games to go by, all are "other unplayed games".
        double Score(Game g) => basis < Recommender.MinQualifying ? 0 : Math.Max(0, genres(g).Distinct().Sum(t => likes.GetValueOrDefault(t)) / most);
        return free.Select(g => (Game: g, Score: Score(g))).OrderByDescending(x => x.Score > 0.5 ? x.Score : 0)
            .ThenBy(x => x.Game.Title, StringComparer.CurrentCultureIgnoreCase).Select(x => x.Game).Take(count).ToList();
    }

    private static string Key(string title) => new(title.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}

/// <summary>#460: how Stage Left's tiles sit in the space they have.</summary>
public static class StageFit
{
    /// <summary>The whole rows that fit, at least one.</summary>
    public static int Rows(double room, double tile, double gap) => Math.Max(1, (int)Math.Floor((room + gap) / (tile + gap) + 0.001));

    /// <summary>
    /// How far the tiles move right and down so they sit in the middle: only when every row fits, and across only for a
    /// single row.
    /// </summary>
    public static (double X, double Y, bool Fits) Centre(int tiles, int columns, double width, double room, double tileWidth, double tileHeight, double gap)
    {
        var rows = (tiles + columns - 1) / columns;
        if (rows == 0 || rows > Rows(room, tileHeight, gap)) return (0, 0, false);
        var y = Math.Max(0, Math.Round((room - rows * tileHeight - (rows - 1) * gap) / 2));
        var x = rows == 1 ? Math.Max(0, Math.Round((width - tiles * tileWidth - (tiles - 1) * gap) / 2)) : 0;
        return (x, y, true);
    }
}
