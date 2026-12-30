using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;

namespace GameAtlas.App;

/// <summary>
/// #379: the pause screen. The hold (or the Library button) over a game started from Game Atlas brings Game Atlas to the
/// front on it and minimises the game; Resume, B or the same again puts the game back. No window is drawn over the game.
/// #381: the sound shortcut, which leaves the game in front. What the device test (#380) needs is in the log under "Pause
/// screen": the game's screen mode and size before and after, how long each step took and what had the front.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The game the pause screen is open for, its window, how it was shown before, and
    /// whether the change of places is hidden behind the curtain (any game that isn't borderless).</summary>
    private sealed record PausedGame(Game Game, nint Window, string Before, bool Behind = false);

    private PausedGame? _paused;
    /// <summary>On the way to the pause screen or back to the game: another press waits until that's done.</summary>
    private bool _pauseMoving;
    private bool _resuming;

    private void InitPauseScreen()
    {
        PauseScreen.Status = () => string.Join(" · ", new[] { BatteryPanel.Visibility == Microsoft.UI.Xaml.Visibility.Visible ? BatteryText.Text : "", ClockText.Text }.Where(t => t.Length > 0));
        PauseScreen.ResumeRequested += () => _ = ResumeFromPauseAsync("Resume");
        PauseScreen.QuitRequested += () => { if (_paused is { } p) _ = QuitGameAsync(p.Game, 0); };
        PauseScreen.Sound += sound => _services.Sounds.Play(sound);
        _holds!.Shortcut += s => _ = OnShortcutAsync(s);
    }

    /// <summary>"Exclusive 1920x1080 at 0,0": compared before and after.</summary>
    private static string Shape(nint window) => GetWindowRect(window, out var r)
        ? $"{ScreenMode(window)} {r.Right - r.Left}x{r.Bottom - r.Top} at {r.Left},{r.Top}" : "gone";

    /// <summary>The window that last had the front as the game, and when something else took it (null: it still has it).</summary>
    private nint _gameFront;
    private DateTimeOffset? _gameLeft;
    private static readonly TimeSpan JustLeft = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The game's window for a press, or 0. Also when its program isn't known yet, or the one stored isn't what runs, and when
    /// the Library button's own app got to the front before the press got here.
    /// </summary>
    private nint GameToPause(string source)
    {
        var front = GetForegroundWindow();
        var running = GameStillRunning();
        if (running && IsPlayingWindow(front)) return front;
        if (!running && LooksLikeTheGame(front) && ProcessTools.NameOf(front) is { } name)
        {
            CrashLog.Note("Pause screen", $"The game's program was {(_playingProcess is { Length: > 0 } was ? $"stored as {was}, which isn't running" : "not known")}: using {name}, which is in front");
            _playingProcess = name;
            return front;
        }
        return running && source == HoldWatcher.LibrarySource && _gameFront != 0 && IsWindow(_gameFront)
            && (_gameLeft is not { } left || DateTimeOffset.Now - left < JustLeft) ? _gameFront : 0;
    }

    /// <summary>Not a launcher or Windows itself; when another program was expected, it also has to fill the screen.</summary>
    private bool LooksLikeTheGame(nint window) => window != 0 && window != _hwnd && ProcessTools.NameOf(window) is { } name
        && !NotTheGame.Contains(name) && !LibraryTakeover.IsItsApp(name)
        && (_playingProcess is not { Length: > 0 } || ScreenMode(window) != GameScreenMode.Windowed);

    private async Task PauseGameAsync(Game game, nint window)
    {
        if (_pauseMoving || _paused is not null) return;
        _pauseMoving = true;
        try
        {
            var since = DateTimeOffset.Now;
            var curtain = NeedsCover(game, window);
            _paused = new PausedGame(game, window, Shape(window), curtain); // before the front is taken: that can end exclusive full screen
            (_drawerGame, _drawerOver) = (game, window);
            _front.PlayerLeft();
            if (_launching) EndLaunch();
            if (GameOptions.IsOpen) CloseGameOptions();
            GameMenuPanel.Close();
            ListWindow.Close();
            PauseScreen.Open(_services.Library.Find(game.Id) ?? game, _services.Analytics.SessionStart(game.Id) ?? _playStarted,
                _holds?.UsesLibrary == true, _settings.InGameShortcuts);
            if (curtain)
            {
                // Exclusive full screen or windowed: the game goes first, in one step. Taking the front from it makes it leave
                // full screen by itself while Game Atlas comes up, which is seen as flicker.
                PauseScreen.DrawCurtain();
                ShowWindowAsync(window, 6 /* SW_MINIMIZE */);
                for (var i = 0; i < 30 && !IsIconic(window) && IsWindow(window); i++) await Task.Delay(33);
            }
            else PauseScreen.Reveal();
            // Borderless: Game Atlas takes the front while the game still has a window up; then the game goes without taking it back.
            BringToFront();
            for (var i = 0; i < 10 && GetForegroundWindow() != _hwnd; i++)
            {
                await Task.Delay(100);
                if (GetForegroundWindow() != _hwnd) OverGameWindow.ForceFront(_hwnd);
            }
            if (GetForegroundWindow() != _hwnd)
            {
                // The game won't let go of the front: minimised, it has to.
                CrashLog.Note("Pause screen", $"{ProcessTools.NameOf(GetForegroundWindow()) ?? "Another window"} kept the front: minimising the game first");
                ShowWindowAsync(window, 6 /* SW_MINIMIZE */);
                for (var i = 0; i < 20 && GetForegroundWindow() != _hwnd; i++)
                {
                    await Task.Delay(100);
                    OverGameWindow.ForceFront(_hwnd);
                }
            }
            if (GetForegroundWindow() != _hwnd)
            {
                _foreground.StopTaking();
                CrashLog.Note("Pause screen", $"Windows kept the front with {ProcessTools.NameOf(GetForegroundWindow()) ?? "another window"}: the game stays as it was");
                EndPause();
                if (IsIconic(window)) ShowWindowAsync(window, 9 /* SW_RESTORE */);
                OverToast("The pause screen couldn't open", ToastKind.Attention);
                return;
            }
            var front = DateTimeOffset.Now - since;
            if (!IsIconic(window)) ShowWindowAsync(window, 7 /* SW_SHOWMINNOACTIVE */);
            else if (!curtain) _minimisesItself.Add(game.Id); // some games in exclusive full screen look borderless: the curtain next time
            for (var i = 0; i < 20 && !IsIconic(window) && IsWindow(window); i++) await Task.Delay(50);
            if (GetForegroundWindow() != _hwnd) OverGameWindow.ForceFront(_hwnd);
            if (curtain) await ScreenSettledAsync();
            PauseScreen.Reveal();
            CrashLog.Note("Pause screen", $"{game.Title} paused from {_paused?.Before}: Game Atlas in front after {front.TotalMilliseconds:0} ms, " +
                (IsIconic(window) ? $"page shown {(curtain ? "from the curtain " : "")}after {(DateTimeOffset.Now - since).TotalMilliseconds:0} ms" : "the game didn't minimise"));
        }
        catch (Exception ex)
        {
            CrashLog.Write("Pause screen", ex);
            EndPause();
            return;
        }
        finally { _pauseMoving = false; }
    }

    /// <summary>The display is back from the game's own mode: Game Atlas's window has kept one size for a moment. At most 1.5 s.</summary>
    private async Task ScreenSettledAsync()
    {
        var (last, same) = ((0.0, 0.0, 0), 0);
        for (var i = 0; i < 30 && same < 4; i++)
        {
            await Task.Delay(50);
            GetWindowRect(_hwnd, out var r);
            var now = (Shell.ActualWidth, Shell.ActualHeight, r.Right - r.Left);
            same = now == last ? same + 1 : 0;
            last = now;
        }
    }

    /// <summary>The game back in front as it was. If it doesn't come, the pause screen stays and says so.</summary>
    private async Task ResumeFromPauseAsync(string how)
    {
        if (_paused is not { } paused) return;
        if (_pauseMoving || _quitting || IsDemo) { _services.Sounds.Play(UiSound.Bump); return; }
        _pauseMoving = _resuming = true;
        _foreground.StopTaking(); // or its next try would take the front from the game again
        _services.Sounds.Play(UiSound.Confirm);
        PauseScreen.SetProblem(null);
        nint window = 0;
        var back = false;
        try
        {
            // The press is let go first, so the game doesn't get it as its own.
            for (var i = 0; i < 40 && (_input.IsDown(GameAction.A) || _input.IsDown(GameAction.B) || _holds?.AnyDown == true); i++) await Task.Delay(25);
            var since = DateTimeOffset.Now;
            window = IsWindow(paused.Window) ? paused.Window : PlayingWindow(); // some games make a new one
            if (window == 0 && !GameStillRunning()) { PausedGameEnded(); return; }
            if (window != 0)
            {
                if (paused.Behind) PauseScreen.DrawCurtain(); // nothing changes behind the game once it's back
                if (IsIconic(window)) ShowWindowAsync(window, 9 /* SW_RESTORE */); // never waits for a game that's busy
                // Restoring gives it the front. Asked for again only if that didn't happen: a game on its way into full
                // screen would start over.
                var held = 0;
                for (var i = 1; i <= 50 && !back; i++)
                {
                    await Task.Delay(100);
                    held = !IsIconic(window) && IsPlayingWindow(GetForegroundWindow()) ? held + 1 : 0;
                    back = held >= (paused.Behind ? 3 : 1); // some games drop out once on the way
                    if (held == 0 && i % 5 == 0 && !IsIconic(window)) OverGameWindow.ForceFront(window);
                }
            }
            if (!back)
            {
                CrashLog.Note("Pause screen", $"{how}: {paused.Game.Title} didn't come back ({(window == 0 ? "no window" : IsIconic(window) ? "still minimised" : $"{ProcessTools.NameOf(GetForegroundWindow()) ?? "nothing"} has the front")})");
                _takeover.End();
                BringToFront();
                PauseScreen.Reveal();
                PauseScreen.SetProblem($"Couldn't bring {paused.Game.Title} back. Try Resume again, or open it from the taskbar.");
                return;
            }
            var took = DateTimeOffset.Now - since;
            await Task.Delay(300); // full screen settles
            var after = Shape(GetForegroundWindow());
            CrashLog.Note("Pause screen", $"{how}: {paused.Game.Title} in front after {took.TotalMilliseconds:0} ms, {(after == paused.Before ? $"as before ({after})" : $"was {paused.Before}, now {after}")}");
            EndPause();
        }
        catch (Exception ex) { CrashLog.Write("Pause screen", ex); PauseScreen.Reveal(); return; }
        finally { _pauseMoving = _resuming = false; }
    }

    /// <summary>The pause screen goes.</summary>
    private void EndPause()
    {
        if (_paused is null) return;
        _paused = null;
        PauseScreen.Close(curtain: !_windowActive);
        if (_windowActive) Backdrop.SetActive(!_launching);
    }

    /// <summary>The game closed or crashed while it was paused.</summary>
    private void PausedGameEnded()
    {
        if (_paused is not { } paused) return;
        CrashLog.Note("Pause screen", $"{paused.Game.Title} ended while paused");
        EndPause();
        _holds?.Stop();
        if (!_windowActive) return; // noticed when the player comes back
        BackInFront();
        ShowToast($"{paused.Game.Title} has closed");
    }

    /// <summary>Game Atlas lost the front with the pause screen up: when it's the game, picked in the taskbar or with Alt+Tab, that's Resume too.</summary>
    private async void OnLeftPauseScreen()
    {
        try
        {
            await Task.Delay(400); // the Library button's own app comes and goes
            var front = GetForegroundWindow();
            if (_pauseMoving || _windowActive || _paused is not { } paused || !IsPlayingWindow(front)) return;
            CrashLog.Note("Pause screen", $"{paused.Game.Title} came to the front by itself: {Shape(front)}, was {paused.Before}");
            EndPause();
        }
        catch (Exception ex) { CrashLog.Write("Pause screen", ex); }
    }

    // ---- Shortcuts (#381) ---------------------------------------------------------------------------------------------------

    private bool _shortcutBusy;

    private async Task OnShortcutAsync(InGameShortcut shortcut)
    {
        var front = GetForegroundWindow();
        if (_shortcutBusy || !_settings.InGameShortcuts || _windowActive || _paused is not null || _pauseMoving || _quitting || _overGame?.IsOpen == true
            || _lastLaunched is null || !IsPlayingWindow(front)) return;
        _shortcutBusy = true;
        try
        {
            if (shortcut == InGameShortcut.Mute) await ToggleMuteAsync();
        }
        catch (Exception ex) { CrashLog.Write("In-game shortcut", ex); }
        finally { _shortcutBusy = false; }
    }

    private async Task ToggleMuteAsync()
    {
        var muted = SystemSound.ToggleMute();
        CrashLog.Note("In-game shortcut", $"Sound: {muted switch { true => "muted", false => "on", null => "no sound device" }}");
        // Muted, nothing can be heard: the silence says it, and the toast when it can be seen.
        await AnswerAsync(muted switch { true => "Sound off", false => "Sound on", null => "No sound device found" }, muted is false ? UiSound.Confirm : UiSound.Bump, muted is not null);
    }

    /// <summary>A sound, which also reaches a game in exclusive full screen, and a toast that never takes the front.</summary>
    private async Task AnswerAsync(string message, UiSound sound, bool done)
    {
        OverToast(message, done ? ToastKind.Info : ToastKind.Attention);
        _services.Sounds.SetActive(true);
        await _services.Sounds.PlayWhenReadyAsync(sound);
        await Task.Delay(700);
        if (!_windowActive && _overGame?.IsOpen != true) _services.Sounds.SetActive(false); // the sound device is let go while a game runs
    }
}
