using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Windows.Security.Credentials;

namespace GameAtlas.App;

/// <summary>
/// #468: each game's details and an Xbox game's artwork, from its own store, filled in quietly after a sync. #466, #467:
/// what taking SteamGridDB, Epic and GOG out leaves to do once on a device that had them.
/// </summary>
public sealed partial class MainWindow
{
    private bool _filling, _fillAgain;
    private volatile bool _fillPaused;

    private void SetupStoreData()
    {
        _services.Synopses.ArtFound += game => _dispatcher.TryEnqueue(() => _ = ApplyStoreArtAsync(game));
        GameOptions.DescriptionRequested += game => _ = EditDescriptionAsync(game);
        GameOptions.FoundDescriptionRequested += game => { _services.Synopses.SetOwn(game, null); DescriptionChanged(); };
    }

    /// <summary>One game at a time, installed ones first; waits while a game (or anything else) is in front of Game Atlas.</summary>
    private async Task FillStoreDetailsAsync()
    {
        if (IsDemo) return;
        if (_filling) { _fillAgain = true; return; }
        _filling = true;
        try
        {
            do
            {
                _fillAgain = false;
                var games = _services.Library.Current.Games;
                await Task.Run(() => _services.Synopses.FillAsync(games, () => _fillPaused, OnStoreAnswer));
            }
            while (_fillAgain);
        }
        catch (Exception ex) { CrashLog.Write("Store details", ex); }
        finally { _filling = false; }
    }

    private bool _genresWaiting;

    private void OnStoreAnswer(Game game) => _dispatcher.TryEnqueue(() =>
    {
        // #383: the genre row follows, at most every five seconds while many games are looked up.
        if (!_genresWaiting) { _genresWaiting = true; _ = RefreshGenresLaterAsync(); }
        if (ReferenceEquals(_current, Home) && Home.Selected?.Id == game.Id) Home.RefreshSynopsis();
        if (GameOptions.IsOpen && GameOptions.Game?.Id == game.Id) GameOptions.Refresh(null);
    });

    private async Task RefreshGenresLaterAsync()
    {
        try { await Task.Delay(5000); _genresWaiting = false; Library.RefreshGenres(); }
        catch (Exception ex) { _genresWaiting = false; CrashLog.Write("Genres", ex); }
    }

    /// <summary>The store gave a poster or background: saved on this PC and shown, unless the player picked their own.</summary>
    private async Task ApplyStoreArtAsync(Game game)
    {
        try
        {
            if (IsDemo || _services.Library.Find(game.Id) is not { } now) return;
            var updated = await _services.Artwork.ApplyKnownAsync([now], CancellationToken.None);
            if (updated[0].Art == now.Art && updated[0].DefaultArt == now.DefaultArt) return;
            await Task.Run(() => _services.Artwork.SaveStoreArtAsync(updated, CancellationToken.None));
            await _services.Library.UpdateArtAsync(updated);
        }
        catch (Exception ex) { CrashLog.Write("Store artwork", ex); }
    }

    /// <summary>#332: Game options › Description: the player's own words replace the store's for this game.</summary>
    private async Task EditDescriptionAsync(Game game)
    {
        var own = _services.Synopses.Own(game);
        if (await PromptTextAsync("Description", $"A sentence or two about {game.Title}. Home shows it in place of the store's.", own ?? "") is not { } text) return;
        _services.Synopses.SetOwn(game, text);
        DescriptionChanged();
    }

    private void DescriptionChanged()
    {
        Home.RefreshSynopsis();
        if (GameOptions.IsOpen) GameOptions.Refresh(null);
    }

    // ---------------------------------------------------------------- Taken out for now (#466, #467)

    private bool _storesNoticeWaiting;

    /// <summary>#467: once, after the first sync that let Epic's or GOG's games go: both logos and one line, on a quiet Home or Library.</summary>
    private async Task ShowStoresOutAsync()
    {
        try
        {
            if (IsDemo || _storesNoticeWaiting || !_services.Library.HadTakenOutGames || OnceMarker.Has(_services.DataDir, OnceMarker.StoresOut)) return;
            _storesNoticeWaiting = true;
            for (var i = 0; i < 120 && !IsQuiet; i++) await Task.Delay(1000);
            if (!IsQuiet) return; // the next sync tries again
            var logos = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
            logos.Children.Add(StoreIcons.Logo(StoreId.Epic, 56));
            logos.Children.Add(StoreIcons.Logo(StoreId.Gog, 56));
            var panel = new StackPanel { Spacing = 20 };
            panel.Children.Add(logos);
            panel.Children.Add(new TextBlock { Text = "These stores aren't supported for now. Your games are still installed.", TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
            _dialog = new ContentDialog { XamlRoot = Shell.XamlRoot, Content = panel, CloseButtonText = "OK", DefaultButton = ContentDialogButton.Close };
            OnceMarker.Set(_services.DataDir, OnceMarker.StoresOut, DateTimeOffset.Now);
            try { await Fitted(_dialog).ShowAsync(); }
            finally
            {
                _dialog = null;
                Shell.Focus(FocusState.Programmatic);
            }
        }
        catch (Exception ex) { CrashLog.Write("Stores notice", ex); }
        finally { _storesNoticeWaiting = false; }
    }

    /// <summary>#466: the player's own SteamGridDB key, kept encrypted by Windows until now, is deleted once.</summary>
    private void RemoveOldArtKey()
    {
        if (IsDemo || OnceMarker.Has(_services.DataDir, OnceMarker.ArtKeyGone)) return;
        var vault = new PasswordVault();
        PasswordCredential? key = null;
        try { key = vault.Retrieve("GameAtlas.SteamGridDB", "api-key"); }
        catch (Exception) { } // none was saved
        if (key is not null)
        {
            vault.Remove(key);
            CrashLog.Note("Artwork", "The saved SteamGridDB key was deleted");
        }
        OnceMarker.Set(_services.DataDir, OnceMarker.ArtKeyGone, DateTimeOffset.Now);
    }
}
