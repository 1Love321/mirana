namespace GameAtlas.Core.FrameGen;

/// <summary>What stands in the way of Lossless Scaling for the running game, if anything (#169).</summary>
public enum ImprovementState
{
    /// <summary>Nothing: the rows (<see cref="ImprovementsModel"/>).</summary>
    Controls,
    NotInstalled,
    NeedsSetup,
    /// <summary>The rows, read-only, under the message.</summary>
    UnsupportedVersion,
    SettingsDamaged,
    UserProfile,
    /// <summary>The rows stay usable under the message.</summary>
    ExeUnknown,
}

/// <param name="ShowsControls">The rows still show under the message.</param>
public sealed record ImprovementMessage(ImprovementState State, string Title, string Text, bool ShowsControls = false);

/// <summary>What Game Atlas knows about Lossless Scaling and the running game.</summary>
public sealed record ImprovementFacts(
    LsAvailability Availability,
    bool SettingsDamaged,
    string? LsVersion,
    string? UserProfileName,
    bool ExeKnown,
    LsManualState? Manual = null,
    string? Filter = null,
    string? ManualProfile = null);

/// <summary>Picks the one state the pause screen shows (#169), most important first.</summary>
public static class ImprovementStates
{
    public static ImprovementMessage Resolve(ImprovementFacts f)
    {
        if (f.Availability == LsAvailability.NotInstalled)
            return new(ImprovementState.NotInstalled, "Lossless Scaling not installed",
                "Frame generation uses Lossless Scaling, sold separately.");
        if (f.SettingsDamaged)
            return new(ImprovementState.SettingsDamaged, "Settings file damaged",
                "Lossless Scaling’s settings file is damaged. Restore it from Game Atlas.");
        if (f.Availability == LsAvailability.SetupNeeded)
            return new(ImprovementState.NeedsSetup, "Needs setup",
                "Set up Lossless Scaling in Game Atlas so it runs hidden. Windows asks for permission once, so do it outside the game.");
        if (f.Availability == LsAvailability.UnsupportedVersion)
        {
            var untested = $"Game Atlas hasn’t been tested with Lossless Scaling {f.LsVersion ?? "this version"} yet.";
            // #253: the player can set auto scale up in LS by hand; Game Atlas only reads the result.
            if (f.Manual == LsManualState.Done)
                return new(ImprovementState.UnsupportedVersion, "Lossless Scaling: Auto ✓",
                    $"{untested} Your profile “{f.ManualProfile}” scales this game; change it in Lossless Scaling.", ShowsControls: true);
            if (f.Filter is { } filter)
                return new(ImprovementState.UnsupportedVersion, "Set up auto scale in Lossless Scaling",
                    $"{untested} In Lossless Scaling, add a profile with the application filter {filter} and turn on Auto scale. The steps are in Game Atlas › Game options.",
                    ShowsControls: true);
            return new(ImprovementState.UnsupportedVersion, "Unsupported version",
                $"{untested} Your settings are shown read-only.", ShowsControls: true);
        }
        if (f.UserProfileName is { } name)
            return new(ImprovementState.UserProfile, "Your Lossless Scaling profile",
                $"Using your Lossless Scaling profile “{name}”. Change it in Lossless Scaling, or let Game Atlas take over.");
        if (!f.ExeKnown)
            return new(ImprovementState.ExeUnknown, "Exe not learned yet",
                "Game Atlas is still learning which window is the game. Your settings apply from the next launch.",
                ShowsControls: true);
        return new(ImprovementState.Controls, "", "", ShowsControls: true);
    }
}
