namespace GameAtlas.Core.Services;

/// <summary>
/// #378: what the Game Bar widget and its helper (Atlas Broker) left behind on an install that had them. Windows removes
/// the programs with the update; their files in Game Atlas's data folder are deleted here. Never settings.json
/// or the copies of Lossless Scaling's settings in ls-backups, which are the player's.
/// </summary>
public static class WidgetLeftovers
{
    public static readonly IReadOnlyList<string> Processes = ["GameAtlas.Widget", "GameAtlas.Broker"];

    public static readonly IReadOnlyList<string> Files =
        ["widget.log", "broker.log", "widget-request.json", "overlay-notice.json", "overlay-notice.json.tmp", "ls-focus.txt"];

    /// <summary>In a toast, so it's short. Said once, only where the widget was.</summary>
    public const string Note = "The Game Bar widget is gone. Use the pause screen while you play";
    public const string NoteDetail = "Hold View and Menu (Create and Options) in a game";

    /// <summary>
    /// Whether this install had the widget: one of its files is still there, or the card that offered it was shown
    /// (<paramref name="offered"/>). Ask before <see cref="Delete"/>.
    /// </summary>
    public static bool WereHere(string dataDir, bool offered) => offered || Files.Any(f => File.Exists(Path.Combine(dataDir, f)));

    /// <summary>Deletes the files that are there. One still in use stays until the next start. Returns those deleted.</summary>
    public static IReadOnlyList<string> Delete(string dataDir)
    {
        var deleted = new List<string>();
        foreach (var name in Files)
        {
            var file = Path.Combine(dataDir, name);
            try
            {
                if (!File.Exists(file)) continue;
                File.Delete(file);
                deleted.Add(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return deleted;
    }
}
