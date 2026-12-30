using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App;

/// <summary>#448: the short menu on the focused game of Home, the Library and Search. X opens the game's page instead.</summary>
public sealed partial class MainWindow
{
    private void InitGameMenu()
    {
        _input.MenuPressed += OnMenuButton;
        Home.MenuRequested += OpenGameMenu;
        Library.MenuRequested += OpenGameMenu;
        Search.MenuRequested += OpenGameMenu;
        GameMenuPanel.Sound += sound => _services.Sounds.Play(sound);
        GameMenuPanel.OpenChanged += () => CoverPage(GameMenuPanel.IsOpen);
        GameMenuPanel.CollectionToggled += (game, id) => _ = ToggleCollectionAsync(game, id);
        GameMenuPanel.NewCollectionRequested += game => _ = CreateCollectionAsync(game);
        GameMenuPanel.Chosen += (game, action) =>
        {
            switch (action)
            {
                case GameMenuAction.Play or GameMenuAction.Install: Launch(game); break;
                case GameMenuAction.Favourite: _ = ToggleFavouriteAsync(game); break;
                case GameMenuAction.HideFromHome: _ = ToggleHiddenAsync(game); break;
                case GameMenuAction.Uninstall: MeasureInstallSize(game); _ = UninstallAsync(game); break;
            }
        };
    }

    /// <summary>☰ (or M): opens the menu on the focused game, or closes it.</summary>
    private void OnMenuButton()
    {
        if (Collections.IsOpen) { Collections.OnMenu(); return; }
        if (GameMenuPanel.IsOpen) { GameMenuPanel.OnAction(GameAction.B); return; }
        if (InputTaken || Sidebar.IsOpen) return;
        if ((_current as IGameMenuPage)?.MenuGame is { } game) { _services.Sounds.Play(UiSound.Open); OpenGameMenu(game); }
    }

    private void OpenGameMenu(Game game)
    {
        if (InputTaken) return;
        MeasureInstallSize(game); // Uninstall says how much it frees
        GameMenuPanel.Open(_services.Library.Find(game.Id) ?? game);
    }
}
