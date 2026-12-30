using System.Globalization;

namespace GameAtlas.Core.Analytics;

/// <summary>#459: one day of Stage Left's "Last 7 days".</summary>
public sealed record PlayDay(int Minutes, string Letter, bool Today);

/// <summary>#459: how long a game was played on each of the last seven days, from the sessions recorded on this device.</summary>
public static class PlayWeek
{
    /// <summary>The seven days, today last. A session past midnight is shared out by the clock.</summary>
    public static IReadOnlyList<PlayDay> Days(string gameId, IEnumerable<PlaySession> log, DateTime now, CultureInfo? culture = null)
    {
        var mine = log.Where(s => s.GameId == gameId && s.Length >= YourSessions.Minimum)
            .Select(s => (From: s.Start.ToLocalTime().DateTime, To: s.End.ToLocalTime().DateTime)).ToList();
        var names = (culture ?? CultureInfo.CurrentCulture).DateTimeFormat;
        return Enumerable.Range(0, 7).Select(i =>
        {
            var day = now.Date.AddDays(i - 6);
            var next = day.AddDays(1);
            var minutes = mine.Sum(s => Math.Max(0, ((s.To < next ? s.To : next) - (s.From > day ? s.From : day)).TotalMinutes));
            return new PlayDay((int)Math.Round(minutes), names.GetShortestDayName(day.DayOfWeek) is { Length: > 0 } n ? n[..1].ToUpper(culture ?? CultureInfo.CurrentCulture) : "", i == 6);
        }).ToList();
    }

    /// <summary>Why there's nothing to show. A store also knows of play on another device, or before Game Atlas.</summary>
    public static string Why(int? minutes, DateTimeOffset? lastPlayed, DateTime now) =>
        lastPlayed is null && (minutes ?? 0) <= 0 ? "Play to see your play time"
        : lastPlayed is { } at && at.ToLocalTime().DateTime >= now.Date.AddDays(-6) ? "Nothing recorded here"
        : "No play in the last 7 days";

    /// <summary>"45 min", "1.4 h", "12 h".</summary>
    public static string Time(int minutes) => minutes < 60 ? $"{minutes} min"
        : minutes < 600 ? (minutes / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + " h"
        : $"{Math.Round(minutes / 60.0):0} h";
}
