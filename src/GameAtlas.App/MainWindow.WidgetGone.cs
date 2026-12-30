using System.Diagnostics;
using GameAtlas.App.Services;
using GameAtlas.Core.Notifications;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>#378: an install that had the Game Bar widget: its leftovers go, and the player is told once what replaces it.</summary>
public sealed partial class MainWindow
{
    private async Task CleanUpWidgetAsync()
    {
        if (IsDemo) return;
        try
        {
            var dir = _services.DataDir;
            var hadWidget = WidgetLeftovers.WereHere(dir, _settings.InGameControlsAsked);
            var (stopped, deleted) = await Task.Run(() => (StopWidgetProcesses(), WidgetLeftovers.Delete(dir)));
            if (stopped > 0 || deleted.Count > 0)
                CrashLog.Note("Game Bar widget", $"Removed: {stopped} program(s) stopped; {(deleted.Count == 0 ? "no files" : string.Join(", ", deleted))}");
            if (OnceMarker.Has(dir, OnceMarker.WidgetGone)) return;
            OnceMarker.Set(dir, OnceMarker.WidgetGone, DateTimeOffset.Now); // also on a new install, which is never told
            if (hadWidget) ShowToast(new Toast(WidgetLeftovers.Note, ToastKind.Info, WidgetLeftovers.NoteDetail));
        }
        catch (Exception ex) { CrashLog.Write("Game Bar widget leftovers", ex); }
    }

    /// <summary>Windows closes them for the update; this is for one that stayed. Its log is still open until it has gone.</summary>
    private static int StopWidgetProcesses()
    {
        var stopped = 0;
        foreach (var name in WidgetLeftovers.Processes)
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                    try { p.Kill(); p.WaitForExit(2000); stopped++; }
                    catch (Exception ex) { CrashLog.Note("Game Bar widget", $"{name} couldn't be stopped: {ex.GetType().Name}"); }
        return stopped;
    }
}
