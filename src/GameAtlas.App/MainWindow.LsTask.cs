using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>#465: a device that had Lossless Scaling set up still has its start task. Asked about at most three times, once per start; after that
/// a row in Settings › System until it's gone.</summary>
public sealed partial class MainWindow
{
    private bool _lsTaskAsking;

    private async Task LookForLsTaskAsync()
    {
        try
        {
            if (IsDemo || OnceMarker.Has(_services.DataDir, OnceMarker.LsTaskGone)) return;
            var state = await Task.Run(LsStartTask.FindAsync);
            CrashLog.Note("Lossless Scaling", $"Start task: {state}; asked {_settings.LsStartTaskAsked} time(s)");
            if (state == LsStartTask.State.Gone) OnceMarker.Set(_services.DataDir, OnceMarker.LsTaskGone, DateTimeOffset.Now);
            Settings.LsTaskThere = state == LsStartTask.State.Found;
            if (!LsStartTask.ShouldAsk(state, _settings.LsStartTaskAsked)) return;
            // On a quiet Home or Library: never over a game, a page or another question. Not in this run otherwise.
            for (var i = 0; i < 120 && !IsQuiet; i++) await Task.Delay(1000);
            if (!IsQuiet) return;
            await ChangeSettingsAsync(_settings with { LsStartTaskAsked = _settings.LsStartTaskAsked + 1 });
            await RemoveLsTaskAsync();
        }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling start task", ex); }
    }

    /// <summary>Home or the Library with nothing over it: a question or notice can come up.</summary>
    private bool IsQuiet => !TermsOpen && !_launching && !_launchedSinceActive && _windowActive && _dialog is null
        && _current is HomeView or LibraryView && !GameOptions.IsOpen;

    private async Task RemoveLsTaskAsync()
    {
        if (_lsTaskAsking) return;
        _lsTaskAsking = true;
        try
        {
            if (!await ConfirmAsync(LsStartTask.Title, LsStartTask.Text, "Remove", "Later")) return;
            var removed = await LsStartTask.RemoveAsync();
            CrashLog.Note("Lossless Scaling", removed ? "Start task removed" : "The start task wasn't removed");
            if (removed)
            {
                OnceMarker.Set(_services.DataDir, OnceMarker.LsTaskGone, DateTimeOffset.Now);
                Settings.LsTaskThere = false;
            }
            ShowToast(removed ? "Removed the Lossless Scaling start task" : "The start task wasn't removed. It's in Settings › System.");
        }
        catch (Exception ex) { CrashLog.Write("Lossless Scaling start task", ex); }
        finally { _lsTaskAsking = false; }
    }
}
