using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Details;

/// <summary>
/// #332: a short, spoiler-free synopsis from Wikipedia's plot section, as plain text. Kept apart from the lookup, so it
/// can be tested: which section to use, how much of it, and whether an article is the game at all.
/// </summary>
public static partial class SynopsisText
{
    /// <summary>About how long the synopsis may be: whole sentences up to this, never cut mid-sentence.</summary>
    public const int MaxLength = 180;

    /// <summary>A sentence longer than this on its own is too long for two lines: no synopsis rather than a cut one.</summary>
    public const int LongestSentence = 260;

    private static readonly string[] Preferred = ["Premise", "Setting"];
    private static readonly string[] Story = ["Plot", "Story", "Synopsis"];

    /// <summary>
    /// The text to trim from a plain-text article ("== Plot ==" headings, as Wikipedia's extracts give them): the
    /// Premise or Setting section when there is one (at any level), else the first paragraph of Plot, Story or
    /// Synopsis. Null when there's none of them.
    /// </summary>
    public static string? Section(string extract)
    {
        var sections = Sections(extract);
        foreach (var names in new[] { Preferred, Story })
            foreach (var (title, body) in sections)
                if (names.Any(n => title.Equals(n, StringComparison.OrdinalIgnoreCase)) && FirstParagraph(body) is { } p)
                    return p;
        return null;
    }

    /// <summary>
    /// #342: what Home shows: the story's start (<see cref="Section"/>) when the article has one, else the article's
    /// opening paragraph (what the game is), with notes in brackets ("(Japanese: …)", "(stylized as …)") taken out.
    /// </summary>
    public static string? Description(string extract) =>
        Trim(Section(extract)) ?? Trim(Lead(extract) is { } lead ? Parenthetical().Replace(lead, "") : null);

    /// <summary>The first paragraph before the first heading.</summary>
    public static string? Lead(string extract) =>
        extract.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).TakeWhile(l => !Heading().IsMatch(l)).FirstOrDefault(l => l.Length > 0);

    /// <summary>#342: ™, ® and © aren't part of the title Wikipedia knows.</summary>
    /// <summary>
    /// #349: a Wikidata genre label shortened for Home's facts line: "action role-playing game" → "Action role-playing",
    /// "platform game" → "Platform", "first-person shooter" → "First-person shooter". Null for nothing, or a label that
    /// is only "video game".
    /// </summary>
    public static string? Genre(string? label)
    {
        var g = (label ?? "").Trim();
        if (g.Equals("video game", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var end in new[] { " video game", " game" })
            if (g.EndsWith(end, StringComparison.OrdinalIgnoreCase)) { g = g[..^end.Length].TrimEnd(); break; }
        if (g.Length == 0 || g.Equals("video game", StringComparison.OrdinalIgnoreCase) || g.Length > 28) return null;
        return char.ToUpperInvariant(g[0]) + g[1..];
    }

    /// <summary>#358: a whole description as plain text: one space between words, paragraphs kept.</summary>
    public static string Plain(string text) =>
        string.Join("\n\n", text.Replace("\r", "").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Spaces().Replace(p, " ").Trim()).Where(p => p.Length > 0));

    public static string SearchTitle(string title) => Spaces().Replace(title.Replace("™", " ").Replace("®", " ").Replace("©", " "), " ").Trim();

    /// <summary>The headings and bodies of a plain-text extract, in order; text before the first heading is left out.</summary>
    public static IReadOnlyList<(string Title, string Body)> Sections(string extract)
    {
        var list = new List<(string, string)>();
        string? title = null;
        var body = new StringBuilder();
        foreach (var raw in extract.Replace("\r\n", "\n").Split('\n'))
        {
            var heading = Heading().Match(raw.Trim());
            if (heading.Success)
            {
                if (title is not null) list.Add((title, body.ToString()));
                title = heading.Groups[1].Value.Trim();
                body.Clear();
            }
            else if (title is not null) body.AppendLine(raw);
        }
        if (title is not null) list.Add((title, body.ToString()));
        return list;
    }

    private static string? FirstParagraph(string body) =>
        body.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    /// <summary>
    /// Whole sentences from the start until about <see cref="MaxLength"/> characters; never past the paragraph given
    /// (that's where twists start), never cut mid-sentence. Null when even the first sentence is too long.
    /// </summary>
    public static string? Trim(string? paragraph, int max = MaxLength)
    {
        if (string.IsNullOrWhiteSpace(paragraph)) return null;
        var text = Bracketed().Replace(paragraph, "");
        text = Spaces().Replace(text, " ").Trim();
        var sentences = SplitSentences(text);
        if (sentences.Count == 0 || sentences[0].Length > LongestSentence) return null;
        var result = sentences[0];
        foreach (var s in sentences.Skip(1))
        {
            if (result.Length + 1 + s.Length > max) break;
            result += " " + s;
        }
        return result;
    }

    /// <summary>Sentences: ends at . ! ? followed by a space and a capital or a quote; "Dr." and initials don't end one.</summary>
    public static List<string> SplitSentences(string text)
    {
        var list = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            // #468: Chinese and Japanese end a sentence with these, and no space follows.
            if (text[i] is '。' or '！' or '？')
            {
                var stop = i + 1;
                while (stop < text.Length && text[stop] is '」' or '』' or '”' or '）') stop++;
                list.Add(text[start..stop].Trim());
                start = stop;
                i = stop - 1;
                continue;
            }
            if (text[i] is not ('.' or '!' or '?')) continue;
            var end = i + 1;
            while (end < text.Length && text[end] is '"' or '\'' or '”' or '’' or ')') end++;
            if (end < text.Length && text[end] != ' ') continue;
            var word = text[start..(i + 1)].Split(' ').Last();
            if (Abbreviation().IsMatch(word)) continue;
            if (end + 1 < text.Length && !char.IsUpper(text[end + 1]) && text[end + 1] is not ('"' or '“' or '\'')) continue;
            list.Add(text[start..end].Trim());
            start = end + 1;
            i = end;
        }
        if (start < text.Length)
        {
            var rest = text[start..].Trim();
            // An unfinished last piece (no full stop) isn't a sentence: leave it out.
            if (rest.Length > 0 && rest[^1] is '.' or '!' or '?' or '"' or '”') list.Add(rest);
        }
        return list;
    }

    /// <summary>
    /// The article is this game, for certain: its title (less a "(video game)" or "(1998 video game)" note) equals the
    /// game's, ignoring case, marks and punctuation.
    /// </summary>
    public static bool SameTitle(string article, string game)
    {
        var bare = Disambiguation().Replace(article, "");
        return Normal(bare) == Normal(game) && Normal(game).Length > 0;
    }

    /// <summary>For Other platforms: the article names the platform somewhere ("released for the PlayStation").</summary>
    public static bool NamesPlatform(string extract, string platform)
    {
        if (!PlatformNames.TryGetValue(platform, out var names)) names = [platform];
        return names.Any(n => extract.Contains(n, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Dictionary<string, string[]> PlatformNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PS1"] = ["PlayStation"], ["PS2"] = ["PlayStation 2"], ["PSP"] = ["PlayStation Portable", "PSP"],
        ["NES"] = ["Nintendo Entertainment System", "NES", "Famicom"], ["SNES"] = ["Super Nintendo", "SNES", "Super Famicom"],
        ["N64"] = ["Nintendo 64"], ["GameCube"] = ["GameCube"], ["Wii"] = ["Wii"], ["Wii U"] = ["Wii U"],
        ["GB"] = ["Game Boy"], ["GBC"] = ["Game Boy Color"], ["GBA"] = ["Game Boy Advance"], ["NDS"] = ["Nintendo DS"],
        ["Genesis"] = ["Genesis", "Mega Drive"], ["Saturn"] = ["Saturn"], ["Dreamcast"] = ["Dreamcast"], ["Arcade"] = ["arcade"],
    };

    public static string Normal(string title)
    {
        var text = title.Replace("&", " and ").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    [GeneratedRegex(@"^={2,}\s*(.+?)\s*={2,}$")]
    private static partial Regex Heading();
    [GeneratedRegex(@"\s*\[[^\]]*\]")]
    private static partial Regex Bracketed();
    [GeneratedRegex(@"\s*\((?:[^()]|\([^()]*\))*\)")]
    private static partial Regex Parenthetical();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"^(?:[A-Z]\.|Dr\.|Mr\.|Mrs\.|Ms\.|St\.|Jr\.|Sr\.|vs\.|e\.g\.|i\.e\.|U\.S\.|c\.)$")]
    private static partial Regex Abbreviation();
    [GeneratedRegex(@"\s*\((?:[^()]*\s)?video game\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Disambiguation();
}

/// <summary>One game's details as remembered: the trimmed text (or none), where it came from, what else the store said, and the player's own words.</summary>
public sealed record SynopsisEntry
{
    /// <summary>The trimmed text; null when the game has no plot section or the match wasn't certain.</summary>
    public string? Text { get; init; }
    /// <summary>The Wikipedia article it came from, for the credit and a later refresh.</summary>
    public string? Article { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
    /// <summary>The player's own description (Game options): replaces the looked-up one for this game.</summary>
    public string? Own { get; init; }
    /// <summary>The title the lookup used; a different title (an added game was renamed) looks up again.</summary>
    public string? ForTitle { get; init; }
    /// <summary>#342: the lookup rules the answer came from; an empty answer from older rules is looked up again.</summary>
    public int Rules { get; init; }
    /// <summary>The main genre as words, when there is no tag for it: Wikidata's, or the Microsoft Store's category.</summary>
    public string? Genre { get; init; }
    /// <summary>Where Text came from: "Steam", "Xbox" or "Wikipedia" (null in older answers: Wikipedia; "IGDB" in answers saved before #468).</summary>
    public string? Source { get; init; }
    /// <summary>#358: the whole description from the same source, for the details sheet (Home shows the short Text).</summary>
    public string? Full { get; init; }
    /// <summary>#358: the year (or a date that starts with it) and the developer.</summary>
    public string? Released { get; init; }
    public string? Developer { get; init; }
    /// <summary>#468: an Xbox game's genres as Steam's tag numbers, and its poster and background on the store's image servers.</summary>
    public IReadOnlyList<int>? Tags { get; init; }
    public string? Cover { get; init; }
    public string? Hero { get; init; }
}

/// <summary>#358: what the details sheet shows: the whole text, its credit, and genre · year · developer.</summary>
public sealed record GameDetails(string? Text, string? Credit, string? Genre, string? Year, string? Developer, StoreId? CreditStore = null)
{
    /// <summary>Genre · year · developer, leaving out what isn't known; empty when none is.</summary>
    public string Facts => string.Join(" · ", new[] { Genre, Year, Developer }.Where(f => !string.IsNullOrWhiteSpace(f)));
}

/// <summary>What Home shows: the text, and the credit under it (null for the player's own words). #468: with a store, its logo follows the credit.</summary>
public sealed record Synopsis(string Text, string? Credit, StoreId? CreditStore = null)
{
    /// <summary>#356: the line under the description, by where it came from.</summary>
    public static string CreditFor(string? source) => source switch
    {
        "Steam" or "Xbox" => "From",
        "IGDB" => "Data from IGDB", // saved by an earlier version; replaced once the store answers
        _ => "From Wikipedia",
    };

    public static StoreId? StoreFor(string? source) => source switch { "Steam" => StoreId.Steam, "Xbox" => StoreId.Xbox, _ => null };
}

/// <summary>
/// #468: looks each game up once with its own store and remembers the answer, refreshed every half year: Steam's public
/// store data for Steam's games, the Microsoft Store's catalogue for Xbox games (with its poster and background). Neither
/// store knows a game from Other platforms, an added game or a shortcut the player made, so those ask Wikipedia (#332):
/// only a certain match is used (the article's title is the game's, Wikidata says it's a video game, and for Other
/// platforms the article names the platform). Nothing is sent but the game's app ID, package name or title, and the
/// language and region; requests to Wikimedia carry a contactable User-Agent, as it asks.
/// </summary>
public sealed class SynopsisService(HttpClient http, string cacheFile, string userAgent, StoreLocale? locale = null)
{
    /// <summary>How long a looked-up answer (text or none) is kept before it's checked again.</summary>
    public static readonly TimeSpan Refresh = TimeSpan.FromDays(180);

    /// <summary>#342: raised when the lookup finds more than before (2: the lead, redirects; 3: the genre, #349).</summary>
    public const int CurrentRules = 6; // #468: everything from the game's own store

    /// <summary>#468: Steam's store allows about 200 requests in 5 minutes.</summary>
    public static readonly TimeSpan Pace = TimeSpan.FromSeconds(1.6), WaitAfterRefusal = TimeSpan.FromMinutes(5);

    /// <summary>#468: a store gave a game a new poster or background. Raised on whatever thread looked it up.</summary>
    public event Action<Game>? ArtFound;

    private readonly Lock _saving = new();
    private readonly StoreLocale _locale = locale ?? StoreLocale.English;
    /// <summary>A store that refused for now, and when it may be asked again.</summary>
    private readonly ConcurrentDictionary<StoreId, DateTimeOffset> _refused = [];

    /// <summary>Wikidata classes taken as "a video game": video game, remake, remaster, expansion.</summary>
    private static readonly HashSet<string> VideoGame = ["Q7889", "Q4393107", "Q65963104", "Q209163"];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private ConcurrentDictionary<string, SynopsisEntry>? _cache;

    public Action<string>? Log { get; init; }

    /// <summary>What Home shows for the game now, from the cache only: the player's own text first.</summary>
    public Synopsis? For(Game game)
    {
        var cache = _cache ??= Load();
        if (!cache.TryGetValue(game.Id, out var e)) return null;
        if (!string.IsNullOrWhiteSpace(e.Own)) return new Synopsis(e.Own.Trim(), null);
        return e.Text is { Length: > 0 } t ? new Synopsis(t, Synopsis.CreditFor(e.Source), Synopsis.StoreFor(e.Source)) : null;
    }

    /// <summary>The player's own description, or null to use the looked-up one again.</summary>
    public void SetOwn(Game game, string? text)
    {
        var cache = _cache ??= Load();
        cache.TryGetValue(game.Id, out var e);
        cache[game.Id] = (e ?? new SynopsisEntry()) with { Own = string.IsNullOrWhiteSpace(text) ? null : text.Trim() };
        Save(cache);
    }

    /// <summary>The demo (CI screenshots): a Wikipedia-style description, kept in memory only, never looked up.</summary>
    public void Seed(Game game, string text, string? genre = null)
    {
        var cache = _cache ??= Load();
        cache[game.Id] = new SynopsisEntry { Text = text, Article = game.Title, CheckedAt = DateTimeOffset.UtcNow, ForTitle = game.Title, Rules = CurrentRules, Genre = genre, Source = "Wikipedia" };
    }

    /// <summary>#358: everything the details sheet shows, from the cache only (the player's own words first, no credit).</summary>
    public GameDetails Details(Game game)
    {
        if (!(_cache ??= Load()).TryGetValue(game.Id, out var e)) return new GameDetails(null, null, Genre(game), null, null);
        var year = e.Released is { Length: >= 4 } r && r[..4].All(char.IsAsciiDigit) ? r[..4] : null;
        var own = string.IsNullOrWhiteSpace(e.Own) ? null : e.Own.Trim();
        var text = own ?? (e.Full is { Length: > 0 } f ? f : e.Text);
        var credit = own is null && text is not null ? Synopsis.CreditFor(e.Source) : null;
        return new GameDetails(text, credit, Genre(game), year, e.Developer, credit is null ? null : Synopsis.StoreFor(e.Source));
    }

    /// <summary>The game's main genre, from what's on the device only; null when unknown.</summary>
    public string? Genre(Game game) => Genres(game) is [var first, ..] ? GameGenres.Name(first)
        : (_cache ??= Load()).TryGetValue(game.Id, out var e) ? e.Genre : null;

    /// <summary>#468: every genre of the game as Steam's tag numbers, from what's on the device only: Steam's files, else what the store said.</summary>
    public IReadOnlyList<int> Genres(Game game) =>
        GameGenres.Of(game.Tags ?? ((_cache ??= Load()).TryGetValue(game.Id, out var e) ? e.Tags : null));

    /// <summary>#468: the store's own poster and background, for a game whose files don't have them (Xbox); null when there are none.</summary>
    public GameArt? Art(Game game) => (_cache ??= Load()).TryGetValue(game.Id, out var e) && (e.Cover ?? e.Hero) is not null ? new GameArt(e.Cover, e.Hero) : null;

    /// <summary>#468: whether the game's own store is asked (not Wikipedia).</summary>
    public static bool FromStore(Game game) => SteamStore.AppId(game) is not null || game.Store == StoreId.Xbox && game.Other is null;

    /// <summary>
    /// #468: looks up every game of a store that needs it, one at a time: installed games first, the last played before the
    /// others. Waits while <paramref name="paused"/> says so (a game runs). While a store refuses, the other store's
    /// games go on. A store that gives no answer three times in a row (offline) is left until next time. <paramref name="found"/> gets each game whose answer is new.
    /// </summary>
    public async Task FillAsync(IReadOnlyList<Game> games, Func<bool> paused, Action<Game> found, CancellationToken ct = default, TimeSpan? pace = null)
    {
        var todo = games.Where(g => FromStore(g) && Needs(g, DateTimeOffset.UtcNow)).OrderByDescending(g => g.IsInstalled)
            .ThenByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ToList();
        var failures = new Dictionary<StoreId, int>();
        while (todo.Count > 0)
        {
            var game = todo.FirstOrDefault(g => !Refused(g.Store));
            if (game is null || paused()) { await Task.Delay(TimeSpan.FromSeconds(5), ct); continue; }
            if (!Needs(game, DateTimeOffset.UtcNow)) { todo.Remove(game); continue; } // the player looked at it meanwhile
            await LookupAsync(game, ct);
            await Task.Delay(pace ?? Pace, ct);
            if (!Needs(game, DateTimeOffset.UtcNow))
            {
                failures[game.Store] = 0;
                todo.Remove(game);
                found(game);
                continue;
            }
            // A refusal keeps the game for after the wait; anything else leaves it for next time.
            if (!Refused(game.Store)) todo.Remove(game);
            if ((failures[game.Store] = failures.GetValueOrDefault(game.Store) + 1) < 3) continue;
            Log?.Invoke($"{game.Store}: no answer three times in a row, the rest next time");
            todo.RemoveAll(g => g.Store == game.Store);
        }
    }

    private bool Refused(StoreId store) => _refused.TryGetValue(store, out var until) && DateTimeOffset.UtcNow < until;

    /// <summary>The player's own description for the game, if any.</summary>
    public string? Own(Game game) => (_cache ??= Load()).TryGetValue(game.Id, out var e) ? e.Own : null;

    /// <summary>Whether the game still needs a lookup: never looked up, its title changed, or the answer is old.</summary>
    public bool Needs(Game game, DateTimeOffset now)
    {
        var cache = _cache ??= Load();
        return !cache.TryGetValue(game.Id, out var e) || e.ForTitle != game.Title || now - e.CheckedAt > Refresh
            || e.Rules < CurrentRules; // newer rules find more, so look again once
    }

    /// <summary>Looks the game up if it needs it. True when the answer changed what Home shows.</summary>
    public async Task<bool> LookupAsync(Game game, CancellationToken ct = default)
    {
        if (!Needs(game, DateTimeOffset.UtcNow)) return false;
        await _gate.WaitAsync(ct);
        try
        {
            if (!Needs(game, DateTimeOffset.UtcNow)) return false;
            var before = For(game);
            var beforeGenre = Genre(game);
            var beforeArt = Art(game);
            var (reached, a, source, article) = FromStore(game) ? await AskStoreAsync(game, ct) : await AskWikipediaAsync(game, ct);
            if (!reached) return false; // no answer: try again later
            var cache = _cache!;
            cache.TryGetValue(game.Id, out var e);
            // A game that left its store keeps the words and pictures saved before.
            var keep = a.Text is null && FromStore(game) && e?.ForTitle == game.Title ? e : null;
            cache[game.Id] = (e ?? new SynopsisEntry()) with
            {
                Text = a.Text ?? keep?.Text, Full = a.Full ?? keep?.Full, Source = a.Text is null && keep?.Text is not null ? keep.Source : source,
                Article = article, CheckedAt = DateTimeOffset.UtcNow, ForTitle = game.Title, Rules = CurrentRules,
                Genre = a.Category ?? keep?.Genre, Released = a.Year ?? keep?.Released, Developer = a.Developer ?? keep?.Developer,
                Tags = a.Tags is { Count: > 0 } ? a.Tags : keep?.Tags, Cover = a.Cover ?? keep?.Cover, Hero = a.Hero ?? keep?.Hero,
            };
            Save(cache);
            Log?.Invoke($"{game.Title}: {(a.Text is null ? "no text" : "text from " + source)}{(Genre(game) is null ? "" : ", genre")}{(a.Cover is null ? "" : ", cover")}{(a.Hero is null ? "" : ", background")}");
            if (Art(game) != beforeArt) ArtFound?.Invoke(game);
            return For(game) != before || Genre(game) != beforeGenre;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            Log?.Invoke($"{game.Title}: lookup failed ({ex.GetType().Name})");
            return false;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// #468: the game's own store. In the player's language and region; then in English when that has no text (Steam answers
    /// in English by itself). Reached is false when it couldn't be asked, so the game is tried again later.
    /// </summary>
    private async Task<(bool Reached, StoreAnswer Answer, string? Source, string? Article)> AskStoreAsync(Game game, CancellationToken ct)
    {
        var steam = SteamStore.AppId(game);
        var source = steam is not null ? "Steam" : "Xbox";
        if (Refused(game.Store)) return (false, new(), null, null);
        async Task<(bool Reached, StoreAnswer? Answer)> Ask(StoreLocale l)
        {
            var (status, json) = await FetchAsync(steam is not null ? SteamStore.Url(steam, l) : MicrosoftCatalogue.Url(game.StoreGameId, l), ct);
            if (status is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden)
            {
                _refused[game.Store] = DateTimeOffset.UtcNow + WaitAfterRefusal;
                Log?.Invoke($"The store asked to wait ({(int)status}); going on in {WaitAfterRefusal.TotalMinutes:0} minutes");
                return (false, null);
            }
            if (status == HttpStatusCode.NotFound) return (true, null);
            // "null" is Steam's answer to a request it doesn't want to serve now.
            if (json is null || json.Trim() is "" or "null") return (false, null);
            return (true, steam is not null ? SteamStore.Parse(json, steam) : MicrosoftCatalogue.Parse(json, game.StoreGameId));
        }
        var (reached, answer) = await Ask(_locale);
        if (reached && steam is null && _locale != StoreLocale.English && answer is not { Text: not null, Cover: not null, Tags.Count: > 0 })
        {
            var (again, english) = await Ask(StoreLocale.English);
            if (again && english is not null)
                answer = answer is null ? english : answer with
                {
                    Text = answer.Text ?? english.Text, Full = answer.Full ?? english.Full, Year = answer.Year ?? english.Year,
                    Developer = answer.Developer ?? english.Developer, Category = english.Category ?? answer.Category,
                    Tags = answer.Tags is { Count: > 0 } ? answer.Tags : english.Tags, Cover = answer.Cover ?? english.Cover, Hero = answer.Hero ?? english.Hero,
                };
            else if (!again && answer is null) reached = false;
        }
        return (reached, answer ?? new(), source, null);
    }

    private async Task<(bool Reached, StoreAnswer Answer, string? Source, string? Article)> AskWikipediaAsync(Game game, CancellationToken ct)
    {
        var wiki = await FindAsync(game, ct);
        return (wiki.Certain || wiki.Text is not null || wiki.Article is not null, new(wiki.Text, Category: wiki.Genre), "Wikipedia", wiki.Article);
    }

    /// <summary>(text, article, certain): certain is true when Wikipedia answered, whether or not there was a synopsis.</summary>
    private async Task<(string? Text, string? Article, bool Certain, string? Genre)> FindAsync(Game game, CancellationToken ct)
    {
        var title = SynopsisText.SearchTitle(game.Title);
        var search = await GetAsync("https://en.wikipedia.org/w/api.php?action=query&list=search&srlimit=5&format=json&formatversion=2&srsearch="
            + Uri.EscapeDataString(title + " (video game)"), ct);
        if (search is null) return (null, null, false, null);
        var titles = search.Value.GetProperty("query").GetProperty("search").EnumerateArray()
            .Select(r => r.GetProperty("title").GetString() ?? "").Where(t => SynopsisText.SameTitle(t, title)).ToList();
        // "Title (video game)" is the surer article when both it and a plain "Title" come back. #342: with no exact
        // title, the title itself is tried as an article (Wikipedia's redirects lead from store titles to the game).
        var candidates = titles.Count > 0
            ? [titles.OrderByDescending(t => t.Contains("video game", StringComparison.OrdinalIgnoreCase)).First()]
            : new List<string> { title + " (video game)", title };

        string? found = null;
        foreach (var candidate in candidates)
        {
            var page = await GetAsync("https://en.wikipedia.org/w/api.php?action=query&prop=extracts%7Cpageprops&explaintext=1&exsectionformat=wiki&redirects=1&format=json&formatversion=2&titles="
                + Uri.EscapeDataString(candidate), ct);
            if (page is null) return (null, null, false, null);
            var p = page.Value.GetProperty("query").GetProperty("pages")[0];
            if (p.TryGetProperty("missing", out _)) continue;
            var article = p.TryGetProperty("title", out var t) ? t.GetString() ?? candidate : candidate;
            found ??= article;
            var extract = p.TryGetProperty("extract", out var x) ? x.GetString() ?? "" : "";
            var item = p.TryGetProperty("pageprops", out var props) && props.TryGetProperty("wikibase_item", out var q) ? q.GetString() : null;
            if (item is null) continue;

            var entity = await GetAsync($"https://www.wikidata.org/wiki/Special:EntityData/{Uri.EscapeDataString(item)}.json", ct);
            if (entity is null) return (null, null, false, null);
            if (!IsVideoGame(entity.Value, item)) continue;
            if (game.Other is { } other && !SynopsisText.NamesPlatform(extract, other.Platform)) return (null, article, true, null);
            return (SynopsisText.Description(extract), article, true, await GenreAsync(entity.Value, item, ct));
        }
        return (null, found, true, null);
    }

    /// <summary>#349: the first genre (P136) on the game's Wikidata item, by its English label; null when none.</summary>
    private async Task<string?> GenreAsync(JsonElement entity, string item, CancellationToken ct)
    {
        if (!entity.GetProperty("entities").TryGetProperty(item, out var e) || !e.TryGetProperty("claims", out var claims)
            || !claims.TryGetProperty("P136", out var p136)) return null;
        var id = p136.EnumerateArray()
            .Select(c => c.TryGetProperty("mainsnak", out var snak) && snak.TryGetProperty("datavalue", out var dv)
                && dv.TryGetProperty("value", out var v) && v.TryGetProperty("id", out var i) ? i.GetString() : null)
            .FirstOrDefault(i => i is { Length: > 1 } && i[0] == 'Q' && i[1..].All(char.IsDigit));
        if (id is null) return null;
        var labels = await GetAsync($"https://www.wikidata.org/w/api.php?action=wbgetentities&props=labels&languages=en&format=json&ids={id}", ct);
        if (labels is null || !labels.Value.TryGetProperty("entities", out var all) || !all.TryGetProperty(id, out var g)
            || !g.TryGetProperty("labels", out var l) || !l.TryGetProperty("en", out var en) || !en.TryGetProperty("value", out var value)) return null;
        return SynopsisText.Genre(value.GetString());
    }

    private static bool IsVideoGame(JsonElement entity, string item)
    {
        if (!entity.GetProperty("entities").TryGetProperty(item, out var e) || !e.TryGetProperty("claims", out var claims)
            || !claims.TryGetProperty("P31", out var p31)) return false;
        foreach (var claim in p31.EnumerateArray())
            if (claim.TryGetProperty("mainsnak", out var snak) && snak.TryGetProperty("datavalue", out var dv)
                && dv.TryGetProperty("value", out var v) && v.TryGetProperty("id", out var id) && VideoGame.Contains(id.GetString() ?? ""))
                return true;
        return false;
    }

    private async Task<(HttpStatusCode Status, string? Body)> FetchAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        using var response = await http.SendAsync(request, ct);
        return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : null);
    }

    private async Task<JsonElement?> GetAsync(string url, CancellationToken ct)
    {
        if ((await FetchAsync(url, ct)).Body is not { } body) return null;
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    private ConcurrentDictionary<string, SynopsisEntry> Load()
    {
        try { return File.Exists(cacheFile) ? new(JsonSerializer.Deserialize(File.ReadAllText(cacheFile), SynopsisJson.Default.DictionaryStringSynopsisEntry) ?? []) : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void Save(ConcurrentDictionary<string, SynopsisEntry> cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            lock (_saving) File.WriteAllText(cacheFile, JsonSerializer.Serialize(new Dictionary<string, SynopsisEntry>(cache), SynopsisJson.Default.DictionaryStringSynopsisEntry));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

[JsonSerializable(typeof(Dictionary<string, SynopsisEntry>))]
internal sealed partial class SynopsisJson : JsonSerializerContext;
