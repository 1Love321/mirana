using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GameAtlas.Core.Details;

/// <summary>#459: a game's latest update.</summary>
public sealed record GameUpdateNews(string Title, DateTimeOffset At);

/// <summary>What's kept for a game; <see cref="News"/> is null when Steam has none.</summary>
public sealed record KeptNews(GameUpdateNews? News, DateTimeOffset AskedAt);

/// <summary>
/// #459: a Steam game's latest update, from Steam's public news. Only the game's app ID is sent, nothing about the player.
/// Kept in a file: what's kept shows at once, also offline, and is asked again when it's six hours old.
/// </summary>
public sealed partial class UpdateNews(HttpClient http, string path)
{
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(6);
    private const int Most = 500;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, KeptNews>? _kept;

    public static string Url(string appId) =>
        $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={appId}&count=50&maxlength=1&feeds=steam_community_announcements&format=json";

    // Makers mark their patch notes; those who don't mostly say it in the title. Sales, events and contests are no updates.
    [GeneratedRegex(@"\b(updates?|updated|patch(es|ed)?|patch ?notes|hot ?fix(es)?|bug ?fix(es)?|change ?log|release notes|version|build)\b|\bv?\d+\.\d+(\.\d+)*\b", RegexOptions.IgnoreCase)]
    private static partial Regex Update();
    [GeneratedRegex(@"\b(dev\w*|status|community|merch\w*|production|progress) updates?\b|\bdev (dive|diary|log)|\broad ?map\b", RegexOptions.IgnoreCase)]
    private static partial Regex Talk();

    /// <summary>The newest item that's about an update; null when there's none. Throws <see cref="JsonException"/> when it isn't a list of news.</summary>
    public static GameUpdateNews? Latest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("appnews", out var app) || app.ValueKind != JsonValueKind.Object
            || !app.TryGetProperty("newsitems", out var items) || items.ValueKind != JsonValueKind.Array) throw new JsonException("not a list of news");
        GameUpdateNews? newest = null;
        foreach (var n in items.EnumerateArray())
        {
            if (n.ValueKind != JsonValueKind.Object || StoreJson.Text(n, "title") is not { } title
                || !n.TryGetProperty("date", out var d) || !d.TryGetInt64(out var at) || at <= 0) continue;
            var marked = n.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                && tags.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && t.GetString() == "patchnotes");
            if (!marked && (!Update().IsMatch(title) || Talk().IsMatch(title))) continue;
            var when = DateTimeOffset.FromUnixTimeSeconds(at);
            if (newest is null || when > newest.At) newest = new GameUpdateNews(StoreText.Plain(title), when);
        }
        return newest;
    }

    /// <summary>What's kept for the game; null when it was never asked.</summary>
    public KeptNews? Kept(string appId) => (_kept ??= Load()).GetValueOrDefault(appId);

    public bool Needs(string appId, DateTimeOffset now) => Kept(appId) is not { } k || now - k.AskedAt >= Fresh || k.AskedAt > now;

    /// <summary>Asks Steam when what's kept is old. Without an answer, what's kept.</summary>
    public async Task<GameUpdateNews?> GetAsync(string appId, DateTimeOffset now, CancellationToken ct = default)
    {
        if (!Needs(appId, now)) return Kept(appId)?.News;
        await _gate.WaitAsync(ct);
        try
        {
            if (!Needs(appId, now)) return Kept(appId)?.News;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var answer = await http.GetAsync(Url(appId), timeout.Token);
            GameUpdateNews? news = null;
            if (answer.StatusCode != System.Net.HttpStatusCode.Forbidden) // Steam has no news of this game
            {
                answer.EnsureSuccessStatusCode();
                news = Latest(await answer.Content.ReadAsStringAsync(timeout.Token));
            }
            _kept![appId] = new KeptNews(news, now);
            Save();
            return news;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException && !ct.IsCancellationRequested) { return Kept(appId)?.News; }
        finally { _gate.Release(); }
    }

    /// <summary>The demo's: kept in memory only.</summary>
    public void Seed(string appId, GameUpdateNews news) => (_kept ??= Load())[appId] = new KeptNews(news, DateTimeOffset.Now);

    private Dictionary<string, KeptNews> Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), NewsJson.Default.DictionaryStringKeptNews) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void Save()
    {
        if (_kept!.Count > Most) foreach (var old in _kept.OrderBy(k => k.Value.AskedAt).Take(_kept.Count - Most).Select(k => k.Key).ToList()) _kept.Remove(old);
        try { File.WriteAllText(path, JsonSerializer.Serialize(_kept, NewsJson.Default.DictionaryStringKeptNews)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>"today", "12d", "3mo", "2y".</summary>
    public static string Age(DateTimeOffset at, DateTime now)
    {
        var days = (now.Date - at.ToLocalTime().Date).Days;
        return days <= 0 ? "today" : days < 30 ? $"{days}d" : days < 365 ? $"{Math.Max(1, (int)(days / 30.5))}mo" : $"{days / 365}y";
    }
}

[JsonSerializable(typeof(Dictionary<string, KeptNews>))]
internal sealed partial class NewsJson : JsonSerializerContext;
