namespace GameAtlas.Core.InGame;

/// <summary>The buttons looked at while a game is in front, on one controller (Create, Options, L1 and R1 on PlayStation).</summary>
[Flags]
public enum PadButtons { None = 0, View = 1, Menu = 2, LB = 4, RB = 8 }

/// <summary>#381: what a shortcut does without leaving the game. Never anything that can't be undone.</summary>
public enum InGameShortcut { Mute }

/// <summary>
/// #381: View + LB held for half a second turns the sound on or off. Exactly those two buttons on one controller: with
/// Menu it's the pause screen's hold, and with both bumpers it's the game's. It fires once per hold.
/// </summary>
public sealed class ShortcutHold
{
    private readonly MenuHold _mute = new();

    public static string Button(InGameShortcut shortcut) => "LB";

    public static string Label(InGameShortcut shortcut) => "Sound on or off";

    /// <param name="pads">What's down on each controller.</param>
    public InGameShortcut? Update(IReadOnlyCollection<PadButtons> pads, DateTimeOffset now) =>
        _mute.Update(pads.Contains(PadButtons.View | PadButtons.LB), now) ? InGameShortcut.Mute : null;
}
