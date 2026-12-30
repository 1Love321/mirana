using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

public enum GameMenuAction { Play, Install, Favourite, Collection, HideFromHome, Uninstall }

/// <param name="On">Favourites and Hide from Home: already done, so the row undoes it.</param>
/// <param name="StartsGroup">A line above it.</param>
public sealed record GameMenuRow(GameMenuAction Action, string Label, bool On = false, bool StartsGroup = false);

/// <summary>#448: the short menu on a game (Menu, a right-click or a long press): what's done most, in a fixed order.</summary>
public static class GameMenu
{
    public static IReadOnlyList<GameMenuRow> Rows(Game game, GameAtlasSettings settings)
    {
        var favourite = settings.Favourites.Contains(game.Id);
        var hidden = settings.HiddenFromHome.Contains(game.Id);
        var rows = new List<GameMenuRow>
        {
            game.IsInstalled ? new(GameMenuAction.Play, "Play") : new(GameMenuAction.Install, "Install"),
            new(GameMenuAction.Favourite, favourite ? "Remove from favourites" : "Add to favourites", favourite),
            new(GameMenuAction.Collection, "Add to collection"),
            new(GameMenuAction.HideFromHome, hidden ? "Show on Home" : "Hide from Home", hidden),
        };
        // A game that isn't a store's (added from its program, a shortcut, Other platforms) has nothing to uninstall here.
        if (game is { IsInstalled: true, Other: null, Shortcut: null }) rows.Add(new(GameMenuAction.Uninstall, "Uninstall", StartsGroup: true));
        return rows;
    }

    /// <summary>#464: the cover's badge in words, for the game menu, the game page and the narrator; null for a game that's ready.</summary>
    public static string? State(Game game) => game.Install switch
    {
        InstallState.Updating => Percent("Updating", game.InstallProgress),
        InstallState.Installing => Percent("Installing", game.InstallProgress),
        InstallState.UpdateAvailable => "Update available",
        InstallState.NotInstalled => "Not installed",
        _ => null,
    };

    private static string Percent(string verb, double? progress) => progress is { } p ? $"{verb} {Math.Round(p * 100)}%" : verb;
}
