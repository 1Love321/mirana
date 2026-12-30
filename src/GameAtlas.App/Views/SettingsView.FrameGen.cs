using GameAtlas.App.Controls;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>Settings › Frame Generation (#129 availability card, #136 attribution).</summary>
public sealed partial class SettingsView
{
    /// <summary>#136: the exact wording, also in the README and the release notes. Never "official", "partnered" or "powered by".</summary>
    public const string LsAttribution =
        "Works with Lossless Scaling (sold separately). Game Atlas isn't affiliated with or endorsed by Lossless Scaling's developer.";

    private LsStatus _ls = LsStatus.NotInstalled;
    private DateTime? _lsRestoreFrom;
    private bool _lsBusy;

    /// <summary>Shows the developer toggle (#124) for writing on an untested LS version.</summary>
    public bool DeveloperMode { get; set; }

    public event Action? LsStoreRequested;
    public event Action? LsSetupRequested;
    public event Action? LsRestoreRequested;
    public event Action? LsRemoveSetupRequested;
    /// <summary>Settings › Frame Generation opened: work out LS's state again (#122).</summary>
    public event Action? LsRefreshRequested;
    /// <summary>Demo only: step through the LS states for screenshots.</summary>
    public event Action<int>? LsPreviewRequested;
    /// <summary>Demo only: Game options opened on the frame generation panel.</summary>
    public event Action? FrameGenPreviewRequested;

    /// <summary>Settings › Game improvements › Start Lossless Scaling with every game (#241): on or off.</summary>
    public event Action<bool>? LsWithEveryGameToggled;

    /// <summary>Settings › Game improvements: where to change them while playing (#379).</summary>
    private static IEnumerable<OptionRow> GameImprovementsRows(bool libraryButton)
    {
        const string section = "Game improvements";
        yield return new OptionRow("improvements-while-playing", "While you play: the pause screen")
        {
            Section = section, Glyph = "\uE7FC",
            Detail = (libraryButton ? "Press Library, or hold View and Menu for half a second" : "Hold View and Menu (Create and Options on PlayStation) for half a second")
                + ", in a game started from Game Atlas. Change its frame generation and scaling there, then Resume game.",
        };
        // #337: Auto SR is Windows' own, set per game in Windows' Graphics settings; shown only where it's supported.
        if (GameAtlas.Core.Ai.AutoSr.Supported(App.Services.Device.Value.HandheldName))
            yield return new OptionRow("auto-sr", GameAtlas.Core.Ai.AutoSr.Title)
            {
                Section = section, Glyph = "\uE8A7", Opens = true,
                Detail = "Windows can upscale games with the AI chip. Opens Windows' Graphics settings, where each game is set.",
                Activate = () => _ = Windows.System.Launcher.LaunchUriAsync(new Uri(GameAtlas.Core.Ai.AutoSr.SettingsUri)),
            };
    }

    public void SetLossless(LsStatus status, DateTime? restoreFrom, bool busy)
    {
        _ls = status;
        _lsRestoreFrom = restoreFrom;
        _lsBusy = busy;
        if (IsLoaded) Rebuild();
    }

    private IEnumerable<OptionRow> FrameGenRows(GameAtlasSettings s)
    {
        const string section = "Frame Generation";
        var ls = _ls;
        if (ls.Corrupt)
        {
            yield return new OptionRow("ls-card", _lsRestoreFrom is { } when
                ? $"Lossless Scaling's settings file is damaged. Restore the copy from {when:d MMM, HH:mm}?"
                : "Lossless Scaling's settings file is damaged.")
            {
                Section = section, Glyph = "",
                Value = _lsRestoreFrom is null ? null : "Restore",
                Enabled = _lsRestoreFrom is not null,
                Reason = _lsRestoreFrom is null ? "No backup copy yet. Open Lossless Scaling once to reset it." : null,
                Activate = () => LsRestoreRequested?.Invoke(),
            };
        }
        else switch (ls.Availability)
        {
            case LsAvailability.NotInstalled:
                yield return new OptionRow("ls-card", "Frame generation uses Lossless Scaling, sold separately on")
                {
                    Section = section, Glyph = "", TrailingStore = StoreId.Steam, Value = "View",
                    Detail = "Smoother motion in games, made by generating extra frames.",
                    Activate = () => LsStoreRequested?.Invoke(),
                };
                break;
            case LsAvailability.SetupNeeded:
                yield return new OptionRow("ls-card", "Set up Lossless Scaling so it runs hidden in the background. Windows will ask for permission once.")
                {
                    Section = section, Glyph = "", Value = _lsBusy ? null : "Set up", Busy = _lsBusy,
                    Detail = ls.Version is { } v ? $"Lossless Scaling {v} found" : null,
                    Activate = _lsBusy ? null : () => LsSetupRequested?.Invoke(),
                };
                break;
            case LsAvailability.UnsupportedVersion:
                yield return new OptionRow("ls-card", $"Game Atlas hasn't been tested with this Lossless Scaling version ({ls.Version}) yet. Your settings are shown read-only.")
                {
                    Section = section, Glyph = "", Value = "Check for update",
                    Help = "Y  Check for Game Atlas update",
                    Activate = ShowUpdates,
                };
                break;
            default:
                var on = s.FrameGenByGame.Count(kv => kv.Value.IsOn);
                yield return new OptionRow("ls-card", $"Lossless Scaling {ls.Version} is ready")
                {
                    Section = section, Glyph = "", Value = "Ready",
                    Detail = on == 0
                        ? "Runs hidden in the background. Turn on frame generation for a game in its Game options (X on its tile)."
                        : $"Runs hidden in the background · frame generation is on for {on} {(on == 1 ? "game" : "games")}",
                };
                break;
        }

        if (ls.Install is not null && !ls.Corrupt)
            yield return new OptionRow("ls-every-game", "Start Lossless Scaling with every game")
            {
                Section = section, Glyph = "\uE768", Value = OnOff(s.InGameControlsEnabled),
                Detail = s.InGameControlsEnabled
                    ? "It starts hidden when you press Play, so frame generation turned on from the pause screen doesn't wait for it."
                    : "Only games with frame generation on start it. Turned on from the pause screen, it takes a few seconds longer the first time.",
                Activate = () => LsWithEveryGameToggled?.Invoke(!s.InGameControlsEnabled),
                Adjust = _ => LsWithEveryGameToggled?.Invoke(!s.InGameControlsEnabled),
            };
        if (ls.Install is not null && s.LsSetupVersion > 0)
            yield return new OptionRow("ls-remove", "Remove the Lossless Scaling setup")
            {
                Section = section, Glyph = "",
                Detail = "Deletes the hidden start task. Do this before uninstalling Game Atlas. Windows asks for permission.",
                Activate = () => LsRemoveSetupRequested?.Invoke(),
            };
        if (ls.Install is not null && !ls.Corrupt && _lsRestoreFrom is { } backup)
            yield return new OptionRow("ls-restore", "Restore Lossless Scaling's settings")
            {
                Section = section, Glyph = "",
                Detail = $"Game Atlas keeps a copy before every change. Latest: {backup:d MMM, HH:mm}",
                Activate = () => LsRestoreRequested?.Invoke(),
            };
        if (DeveloperMode && ls.Install is not null && !LsSchema.IsTested(ls.Install.FileVersion))
            yield return new OptionRow("ls-untested", "Developer: write to this untested version")
            {
                Section = section, Value = s.LsAllowUntested ? "On" : "Off",
                Detail = "Can lose Lossless Scaling settings. A backup is kept before every write.",
                Activate = () => Change(s with { LsAllowUntested = !s.LsAllowUntested }),
                Adjust = _ => Change(s with { LsAllowUntested = !s.LsAllowUntested }),
            };
        yield return new OptionRow("ls-about", LsAttribution) { Section = section };
        if (App.Services.Analytics.Demo is not null)
            yield return new OptionRow("ls-preview", "Preview: Lossless Scaling state")
            {
                Section = section, Value = ls.Corrupt ? "Damaged" : ls.Availability switch
                {
                    LsAvailability.NotInstalled => "Not installed",
                    LsAvailability.SetupNeeded => "Setup needed",
                    LsAvailability.UnsupportedVersion => "Untested version",
                    _ => "Ready",
                },
                Detail = "Demo only. Shows each card.",
                Adjust = d => LsPreviewRequested?.Invoke(d),
                Activate = () => LsPreviewRequested?.Invoke(1),
            };
        if (App.Services.Analytics.Demo is not null)
            yield return new OptionRow("ls-preview-panel", "Preview: a game's frame generation panel")
            {
                Section = section, Opens = true,
                Detail = "Demo only. Game options opened on Frame generation.",
                Activate = () => FrameGenPreviewRequested?.Invoke(),
            };
    }
}
