using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.InGame;
using GameAtlas.Core.Models;
using GameAtlas.Core.Notifications;
using Windows.Graphics;

namespace GameAtlas.App;

/// <summary>
/// #379: the pause screen replaces this drawer: the hold opens that (MainWindow.PauseScreen.cs), and the drawer is only
/// opened by --demo-ingame-drawer. It goes once the pause screen has passed its device test (#380). The message over
/// a game that didn't close, below, is shared.
/// #366-#370: the in-game drawer. While a game started from Game Atlas runs, one press of the Library button (ROG Xbox Ally),
/// or View + Menu held for half a second on other devices, opens it over the game; B or the same again closes it and the game has the front again. The Game Atlas window only comes
/// forward for Minimise and after the game has closed. What the spike has to answer on a device (which way saw the hold,
/// whether the drawer got the front, the kind of full screen, whether the game got the front back) goes in the log under
/// "In-game drawer".
/// </summary>
public sealed partial class MainWindow
{
    private HoldWatcher? _holds;
    private OverGameWindow? _overGame;
    private InGameDrawerView? _drawerView;
    private QuitMessageCard? _quitCard;
    private Game? _drawerGame;
    /// <summary>The window that was in front when the drawer opened: it gets the front back.</summary>
    private nint _drawerOver;
    private bool _drawerClosing;
    private bool _drawerHintShown;
    private int _looks;

    private void InitInGameDrawer()
    {
        _holds = new HoldWatcher(_dispatcher, () => GameAtlas.Core.Updates.Handhelds.IsXboxAlly(_services.Device.Value.HandheldName),
            () => _settings.InGameShortcuts);
        _holds.Held += OnMenuHold;
        _holds.Looked += OnHoldLook;
        _foreground.ForegroundWindowChanged += OnFrontAfterLibrary;
        InitPauseScreen();
        QuitAsk.Sound += sound => _services.Sounds.Play(sound);
        Closed += (_, _) =>
        {
            _holds.Dispose();
            _overGame?.Dispose();
            _overGame = null;
        };
    }

    private readonly LibraryTakeover _takeover = new();

    /// <summary>
    /// Another window came to the front right after a Library press the drawer used: the button's own action. It goes
    /// away again, and the drawer, or the game when the press closed it, has the front.
    /// </summary>
    private async void OnFrontAfterLibrary(nint window)
    {
        try
        {
            if (IsDemo || _drawerLeaving || window == 0 || window == _hwnd || window == _overGame?.Hwnd || window == _drawerOver) return;
            if (GetForegroundWindow() != window || !IsWindow(_drawerOver)) return; // gone again, or the game has closed
            var name = ProcessTools.NameOf(window);
            if (name is not null && (name.Equals("GameAtlas", StringComparison.OrdinalIgnoreCase)
                || !LibraryTakeover.IsItsApp(name) && IsPlayingWindow(window))) return;
            var step = _takeover.Front(name, DateTimeOffset.Now);
            if (step == TakeoverStep.Nothing) return;
            // The front first: minimising the window that has it would hand it to whatever is next.
            var back = FrontToDrawerOrGame();
            if (step == TakeoverStep.SendAway) ShowWindowAsync(window, 7 /* SW_SHOWMINNOACTIVE */);
            if (!back)
            {
                await Task.Delay(100);
                if (_drawerLeaving || _windowActive) return;
                back = FrontToDrawerOrGame();
            }
            CrashLog.Note("In-game drawer", $"The Library button also opened {name}: {(step == TakeoverStep.SendAway ? "minimised" : "put behind")}{(back ? "" : ", but it kept the front")}");
        }
        catch (Exception ex) { CrashLog.Write("Library button", ex); }
    }

    private bool FrontToDrawerOrGame()
    {
        if (_overGame is { IsOpen: true } drawer) return drawer.TakeFront();
        if (_paused is not null && !_resuming) return OverGameWindow.ForceFront(_hwnd);
        if (IsIconic(_drawerOver)) ShowWindowAsync(_drawerOver, 9 /* SW_RESTORE */); // exclusive full screen
        return OverGameWindow.ForceFront(_drawerOver);
    }

    /// <summary>The game is in front: from now on the hold is looked for. Stopped again once Game Atlas is, or the game has ended.</summary>
    private void WatchForDrawer()
    {
        if (IsDemo || _lastLaunched is null || !_launchedSinceActive || _windowActive) return;
        _looks = 0;
        _holds?.Start();
    }

    private void OnHoldLook()
    {
        if (++_looks % (_paused is null ? 100 : 20) != 0) return; // every 10 seconds, or 2 while it's paused
        if (_paused is not null)
        {
            if (!_pauseMoving && !_quitting && !GameStillRunning()) PausedGameEnded();
            return;
        }
        if (_playingProcess is not { Length: > 0 } || GameStillRunning() || LooksLikeTheGame(GetForegroundWindow())) return;
        _holds?.Stop();
        if (_overGame?.IsOpen == true && !_quitting) _ = CloseDrawerAsync(toGame: false);
    }

    private void OnMenuHold(string source)
    {
        if (_paused is not null)
        {
            if (!_windowActive || QuitAsk.IsOpen) return;
            if (source == HoldWatcher.LibrarySource) _takeover.Pressed(DateTimeOffset.Now);
            _ = ResumeFromPauseAsync(source);
            return;
        }
        if (_pauseMoving) return;
        if (_overGame?.IsOpen == true)
        {
            if (_holds?.UsesLibrary == true) _takeover.Pressed(DateTimeOffset.Now);
            if (_quitCard is { } card) card.Dismiss();
            else _ = CloseDrawerAsync(toGame: true);
            return;
        }
        if (_quitting || GetForegroundWindow() == _hwnd || _lastLaunched is not { } game)
        {
            CrashLog.Note("In-game drawer", $"Held ({source}): nothing opened, {(_quitting ? "the game is closing" : _lastLaunched is null ? "no game was started here" : "Game Atlas is in front")}");
            return;
        }
        var front = GameToPause(source);
        if (front == 0)
        {
            var other = ProcessTools.NameOf(GetForegroundWindow());
            CrashLog.Note("In-game drawer", $"Held ({source}), but the game isn't in front: nothing opened (in front: {other ?? "unknown"}, game: {_playingProcess ?? "not known yet"}, {(GameStillRunning() ? "running" : "not running")})");
            // Over another program or the desktop the button is that one's; while the game runs, say why nothing opens.
            if (GameStillRunning() && other is not null && !NotTheGame.Contains(other) && !LibraryTakeover.IsItsApp(other)) OverToast($"Go back to {game.Title} to pause it", ToastKind.Attention);
            return;
        }
        CrashLog.Note("In-game drawer", $"Held ({source}) over {game.Title}; {ScreenMode(front)}, screen state {(SHQueryUserNotificationState(out var state) == 0 ? state : -1)}");
        if (source == HoldWatcher.LibrarySource)
        {
            _takeover.Pressed(DateTimeOffset.Now);
            // The button's own app was quicker than the press.
            if (GetForegroundWindow() is var its && its != front && ProcessTools.NameOf(its) is { } app && LibraryTakeover.IsItsApp(app)) ShowWindowAsync(its, 7 /* SW_SHOWMINNOACTIVE */);
        }
        _ = PauseGameAsync(game, front);
    }

    /// <summary>Windowed, borderless, or Direct3D exclusive full screen as Windows reports it.</summary>
    private static GameScreenMode ScreenMode(nint window)
    {
        var screen = OverGameWindow.ScreenOf(window);
        return GetWindowRect(window, out var r)
            ? GameScreen.Mode(InExclusiveFullScreen(), r.Right - r.Left, r.Bottom - r.Top, screen.Width, screen.Height) : GameScreenMode.Borderless;
    }

    private static bool InExclusiveFullScreen() => SHQueryUserNotificationState(out var state) == 0 && state == QunsRunningD3dFullScreen;

    /// <summary>Games that minimised themselves under the drawer in this run.</summary>
    private readonly HashSet<string> _minimisesItself = [];

    private bool NeedsCover(Game game, nint window) => GameScreen.NeedsCover(ScreenMode(window), _minimisesItself.Contains(game.Id));

    /// <summary>
    /// A game in exclusive full screen can minimise itself a moment after it loses the front, also one Windows calls
    /// borderless: what's behind the drawer is hidden from then on, and next time from the start.
    /// </summary>
    private async Task WatchForMinimiseAsync(Game game, nint over, InGameDrawerView view, Windows.Graphics.RectInt32 screen)
    {
        for (var i = 0; i < 30 && ReferenceEquals(_drawerView, view); i++)
        {
            if (IsIconic(over))
            {
                _minimisesItself.Add(game.Id);
                CrashLog.Note("In-game drawer", "The game minimised itself: covered behind the drawer");
                _overGame?.Cover(screen);
                return;
            }
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// The front fell to the Game Atlas window while the drawer is open (a game that minimises itself hands it to whatever is
    /// next). That isn't the player coming back: the drawer takes it again. False when Game Atlas should come forward.
    /// </summary>
    private bool DrawerKeepsFront()
    {
        if (IsDemo || _drawerLeaving || _drawerClosing || _overGame is not { IsOpen: true } window || _keptFront >= 5) return false;
        _keptFront++;
        CrashLog.Note("In-game drawer", $"The front fell to Game Atlas: {(window.TakeFront() ? "taken back" : "couldn't be taken back")}");
        return true;
    }

    private int _keptFront;
    /// <summary>Minimise game: Game Atlas is meant to come forward while the drawer is still there.</summary>
    private bool _drawerLeaving;

    private async Task OpenDrawerAsync(Game game, nint over)
    {
        try
        {
            _drawerGame = game;
            _drawerOver = over;
            _drawerClosing = false;
            var window = OverWindow();
            var screen = OverGameWindow.ScreenOf(over);
            var scale = OverGameWindow.ScaleOf(over);
            var width = Math.Min(640, screen.Width / scale * 0.42);
            var view = new InGameDrawerView(_services.Library.Find(game.Id) ?? game, _services.Analytics.SessionStart(game.Id) ?? _playStarted, width, screen.Height / scale);
            view.ResumeRequested += () => _ = CloseDrawerAsync(toGame: true);
            view.MinimiseRequested += MinimiseGame;
            view.QuitRequested += () => _ = QuitFromDrawerAsync(game);
            view.Sound += sound => _services.Sounds.Play(sound);
            _drawerView = view;
            _services.Sounds.SetActive(true);
            _input.SetCapture(view.OnAction);
            var w = (int)Math.Round(width * scale);
            var exclusive = InExclusiveFullScreen(); // asked before the front is taken: it ends that
            _keptFront = 0;
            window.Show(view, new RectInt32(screen.X + screen.Width - w, screen.Y, w, screen.Height), slide: true, cover: !IsDemo && NeedsCover(game, over) ? screen : null);
            if (!IsDemo) _ = WatchForMinimiseAsync(game, over, view, screen);
            // Without the front the controller would still be the game's, so the drawer doesn't stay up without it.
            for (var i = 0; i < 4 && !window.HasFront && !IsDemo; i++)
            {
                await Task.Delay(120);
                if (!ReferenceEquals(_drawerView, view)) return;
                window.TakeFront();
            }
            var front = window.HasFront;
            CrashLog.Note("In-game drawer", front ? "Opened with the front" : "Opened, but Windows kept the front with the game: closed again");
            if (!front && !IsDemo)
            {
                HideDrawer(IsIconic(over) ? over : 0);
                OverToast("The drawer can't open over this game", ToastKind.Attention);
                return;
            }
            if (!IsDemo && !_drawerHintShown && exclusive)
            {
                _drawerHintShown = true;
                OverToast("Set the game to Borderless to see it behind the drawer.", ToastKind.Attention);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("In-game drawer", ex);
            HideDrawer(over);
        }
    }

    private OverGameWindow OverWindow()
    {
        if (_overGame is { } had) return had;
        var window = new OverGameWindow("Game Atlas in game");
        window.Key += (key, repeat) => _input.HandleKey(key, repeat);
        window.LostFront += () => _ = OnDrawerLostFrontAsync();
        return _overGame = window;
    }

    /// <summary>Alt+Tab, Game Bar or the Task Switcher over the drawer: it goes, and whatever is in front stays there.</summary>
    private async Task OnDrawerLostFrontAsync()
    {
        if (IsDemo) return;
        await Task.Delay(300); // something can take the front for a moment
        if (_overGame is not { IsOpen: true } window || window.HasFront || _drawerClosing) return;
        if (GetForegroundWindow() == _hwnd && DrawerKeepsFront()) return;
        if (ProcessTools.NameOf(GetForegroundWindow()) is null && window.TakeFront()) return;
        CrashLog.Note("In-game drawer", $"Another window ({ProcessTools.NameOf(GetForegroundWindow()) ?? "unknown"}) came to the front: closed");
        if (_quitCard is { } card) { card.Dismiss(); return; }
        await CloseDrawerAsync(toGame: false);
    }

    /// <summary>Resume, B or the hold. The press is let go first, so the game doesn't see it as its own.</summary>
    private async Task CloseDrawerAsync(bool toGame)
    {
        if (_drawerClosing || _drawerView is null) return;
        _drawerClosing = true;
        for (var i = 0; toGame && i < 20 && (_input.IsDown(GameAction.B) || _input.IsDown(GameAction.A)); i++) await Task.Delay(25);
        var (game, over) = (_drawerGame, _drawerOver);
        HideDrawer(toGame ? over : 0);
        if (game is null || IsDemo) return;
        if (toGame)
        {
            await Task.Delay(200);
            var back = GetForegroundWindow() == over;
            if (!back) { SetForegroundWindow(over); await Task.Delay(100); back = GetForegroundWindow() == over; }
            CrashLog.Note("In-game drawer", back ? "Closed; the game has the front again" : "Closed; the game didn't get the front back");
            if (!back) CameForwardUnderDrawer();
        }
    }

    private void HideDrawer(nint to)
    {
        _input.SetCapture(null);
        _drawerView = null;
        _overGame?.Hide(to);
        _drawerClosing = _drawerLeaving = false;
        if (to == 0) CameForwardUnderDrawer(); // else once the game has had time to come back
        if (!_windowActive) _services.Sounds.SetActive(false);
    }

    /// <summary>Game Atlas got the front while the drawer was open and still has it: from now on that counts.</summary>
    private void CameForwardUnderDrawer()
    {
        if (!IsDemo && !_windowActive && GetForegroundWindow() == _hwnd) SetActive(true);
    }

    private void OverToast(string message, ToastKind kind)
    {
        try { (_overlay ??= new()).Show(message, kind, _settings.NotificationPosition, TimeSpan.FromSeconds(4)); }
        catch (Exception ex) { CrashLog.Write("Overlay toast", ex); }
    }

    // ---- Minimise ---------------------------------------------------------------------------------------------------------

    /// <summary>#368: the game keeps running, minimised, and Game Atlas comes forward on Now playing.</summary>
    private void MinimiseGame()
    {
        var (game, over) = (_drawerGame, _drawerOver);
        CrashLog.Note("In-game drawer", $"Minimise {game?.Title}");
        _front.PlayerLeft();
        _drawerLeaving = true;
        _takeover.End();
        // Game Atlas takes the front while it's still ours to give; the game then goes without taking it back.
        BringToFront();
        if (over != 0 && IsWindow(over) && !IsDemo) ShowWindow(over, 7 /* SW_SHOWMINNOACTIVE */);
        HideDrawer(0);
    }

    // ---- Demo (CI screenshots) ----------------------------------------------------------------------------------------------

    /// <summary>
    /// --demo-ingame: the pause screen. --demo-ingame-quit: the
    /// message for a game that didn't close, on the pause screen. --demo-ingame-drawer: the drawer it replaces.
    /// </summary>
    private async Task DemoInGameAsync(Game game)
    {
        static bool Has(string flag) => Environment.GetCommandLineArgs().Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
        await Task.Delay(2500); // Home behind it is drawn
        _drawerGame = game;
        _drawerOver = _hwnd;
        _playStarted = DateTimeOffset.Now - new TimeSpan(1, 12, 9);
        if (Has("--demo-ingame-drawer")) { await OpenDrawerAsync(game, _hwnd); return; }
        _paused = new PausedGame(game, _hwnd, "");
        PauseScreen.Open(game, _playStarted, library: false, shortcuts: true);
        PauseScreen.Reveal();
        if (Has("--demo-ingame-quit")) await QuitAsk.AskAsync(new QuitMessageCard(QuitMessage.For(QuitResult.StillRunning, game.Title)!));
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out WindowRect rect);
}
