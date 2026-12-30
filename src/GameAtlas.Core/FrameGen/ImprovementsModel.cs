namespace GameAtlas.Core.FrameGen;

public enum ImprovementRowKind { Toggle, Choice, Stepper }

/// <summary>One row of a game's Lossless Scaling settings, as the pause screen draws it.</summary>
/// <param name="Id">Stable id: framegen, mode, multiplier, target, flow, performance and the scaling rows.</param>
/// <param name="Choices">For a Choice row, every option; <paramref name="Value"/> is the selected one.</param>
/// <param name="Dimmed">Shown dimmed (frame generation off) but still focusable.</param>
/// <param name="HoldToTurnOn">Frame generation on an anti-cheat game: A must be held for 1 s (#135).</param>
public sealed record ImprovementRow(
    string Id,
    ImprovementRowKind Kind,
    string Label,
    string Value,
    string Help,
    bool Dimmed = false,
    IReadOnlyList<string>? Choices = null,
    bool HoldToTurnOn = false,
    bool ReadOnly = false);

/// <summary>What A did on a row.</summary>
public enum ImprovementPress { None, Changed, NeedsHold }

/// <summary>
/// The Lossless Scaling settings of one running game (#168): the saved profile (null when the game has none), the
/// values shown now, and the rules the rows follow. No UI and no I/O: the pause screen draws <see cref="Rows"/> and
/// sends presses here, and each change is stored as the game's profile at once (<see cref="MarkSaved"/>).
/// </summary>
public sealed class ImprovementsModel
{
    public const string FrameGenId = "framegen", ModeId = "mode", MultiplierId = "multiplier", TargetId = "target",
        FlowId = "flow", PerformanceId = "performance",
        // #258: LS's upscaling fields.
        ScalingId = "scaling", SharpnessId = "sharpness", ScalingPerformanceId = "scaleperf", ScalingModeId = "scalemode",
        ScalingFitId = "scalefit";

    public ImprovementsModel(string gameTitle, FrameGenSettings? saved, bool antiCheat, bool readOnly = false, int? refreshHz = null,
        LsScalingChoices? scaling = null, LsScalingValues? lsScaling = null)
    {
        Scaling = scaling ?? LsScalingChoices.Known;
        LsScalingNow = lsScaling;
        GameTitle = gameTitle;
        Saved = saved is null ? null : LsScaling.Fill(saved, lsScaling).Normalized();
        AntiCheat = antiCheat;
        ReadOnly = readOnly;
        RefreshHz = refreshHz;
        Current = Baseline;
    }

    public string GameTitle { get; }
    /// <summary>The game's saved profile; null until the first change.</summary>
    public FrameGenSettings? Saved { get; private set; }
    public FrameGenSettings Current { get; private set; }
    public bool AntiCheat { get; }
    /// <summary>
    /// An untested Lossless Scaling version (#169): values shown, nothing that needs a write to LS's settings changes.
    /// Frame generation On/Off still works (#202): it's LS's Scale hotkey, which writes nothing.
    /// </summary>
    public bool ReadOnly { get; }
    /// <summary>#258: what each upscaling field offers (known spellings plus those already in the player's Settings.xml).</summary>
    public LsScalingChoices Scaling { get; }
    /// <summary>#258: the upscaling values LS has for this game now (its Atlas profile, else LS's default profile).</summary>
    public LsScalingValues? LsScalingNow { get; }
    /// <summary>The screen's refresh rate, for the Target fps help line.</summary>
    public int? RefreshHz { get; }

    /// <summary>What the rows start from: the saved profile, else the defaults for this game.</summary>
    private FrameGenSettings Baseline => Saved ?? LsScaling.Fill(FrameGenSettings.DefaultFor(AntiCheat), LsScalingNow).Normalized();

    public IReadOnlyList<ImprovementRow> Rows
    {
        get
        {
            var fg = Current;
            var off = !fg.IsOn;
            var rows = new List<ImprovementRow>
            {
                fg.State == FrameGenState.NotRecommended
                    ? new(FrameGenId, ImprovementRowKind.Toggle, "Frame generation", "Hold A",
                        "Not recommended. Lossless Scaling may not work with this game’s anti-cheat, and its safety can’t be guaranteed.",
                        HoldToTurnOn: true)
                    : new(FrameGenId, ImprovementRowKind.Toggle, "Frame generation", fg.IsOn ? "On" : "Off",
                        "Uses Lossless Scaling to add generated frames."),
                new(ModeId, ImprovementRowKind.Choice, "Mode", fg.Mode.ToString(),
                    "Fixed multiplies every frame. Adaptive aims for a target frame rate.", off, ["Fixed", "Adaptive"], ReadOnly: ReadOnly),
                fg.Mode == FrameGenMode.Adaptive
                    ? new(TargetId, ImprovementRowKind.Stepper, "Target fps", fg.AdaptiveTargetFps.ToString(), TargetHelp, off, ReadOnly: ReadOnly)
                    : new(MultiplierId, ImprovementRowKind.Choice, "Multiplier", $"{fg.Multiplier}x",
                        "Higher feels smoother but adds input lag.", off,
                        FrameGenSettings.Multipliers.Select(m => $"{m}x").ToList(), ReadOnly: ReadOnly),
                new(FlowId, ImprovementRowKind.Stepper, "Flow scale", fg.FlowScale.ToString(),
                    "Lower is lighter on the GPU at high resolutions; 100 is the most accurate.", off, ReadOnly: ReadOnly),
                new(PerformanceId, ImprovementRowKind.Toggle, "Performance mode", fg.PerformanceMode ? "On" : "Off",
                    "A lighter frame generation model: faster, slightly softer.", off, ReadOnly: ReadOnly),
            };
            rows.AddRange(ScalingRows(fg, off));
            return rows;
        }
    }

    /// <summary>#258: LS's Scaling panel: Type, then Sharpness and Performance where the type has them, Mode, Aspect ratio.</summary>
    private IEnumerable<ImprovementRow> ScalingRows(FrameGenSettings fg, bool off)
    {
        var type = fg.ScalingType ?? LsScaling.Off;
        yield return new(ScalingId, ImprovementRowKind.Choice, "Scaling type", LsScaling.Label(type),
            "Upscales the game while Lossless Scaling runs. LS1 is Lossless Scaling's own; Off keeps the game's resolution.",
            off, With(Scaling.Types, type).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly);
        if (LsScaling.HasSharpness(type))
            yield return new(SharpnessId, ImprovementRowKind.Stepper, "Sharpness", (fg.Sharpness ?? DefaultSharpness(type)).ToString(),
                "Higher is crisper; too high can look grainy.", off, ReadOnly: ReadOnly);
        if (LsScaling.HasPerformance(type))
            yield return new(ScalingPerformanceId, ImprovementRowKind.Toggle, "Scaling performance", fg.ScalingPerformance == true ? "On" : "Off",
                "A lighter LS1: faster, slightly softer.", off, ReadOnly: ReadOnly);
        if (type == LsScaling.Off) yield break;
        var mode = fg.ScalingMode ?? Scaling.Modes[0];
        yield return new(ScalingModeId, ImprovementRowKind.Choice, "Scaling mode", LsScaling.Label(mode),
            "Auto picks the scale from the game's window and the screen.", off,
            With(Scaling.Modes, mode).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly || With(Scaling.Modes, mode).Count < 2);
        var fit = fg.ScalingFit ?? Scaling.Fits[0];
        yield return new(ScalingFitId, ImprovementRowKind.Choice, "Aspect ratio", LsScaling.Label(fit),
            "How the picture fills the screen.", off,
            With(Scaling.Fits, fit).Select(LsScaling.Label).ToList(), ReadOnly: ReadOnly || With(Scaling.Fits, fit).Count < 2);
    }

    private static int DefaultSharpness(string type) => LsScaling.DefaultSharpness(type);

    private static IReadOnlyList<string> With(IReadOnlyList<string> choices, string value) => LsScaling.With(choices, value);

    private FrameGenSettings? ScalingChange(FrameGenSettings fg, string rowId, int direction, bool wrap) => rowId switch
    {
        ScalingId => LsScaling.Change(fg, LsScalingField.Type, direction, wrap, Scaling),
        SharpnessId => LsScaling.Change(fg, LsScalingField.Sharpness, direction, wrap, Scaling),
        ScalingPerformanceId => LsScaling.Change(fg, LsScalingField.Performance, direction, wrap, Scaling),
        ScalingModeId => LsScaling.Change(fg, LsScalingField.Mode, direction, wrap, Scaling),
        ScalingFitId => LsScaling.Change(fg, LsScalingField.Fit, direction, wrap, Scaling),
        _ => null,
    };

    private string TargetHelp => RefreshHz is { } hz && hz >= 100
        ? $"Pick a target that matches your screen: 60 or {Math.Min(120, hz)} on this device."
        : "Pick a target that matches your screen: 60 on this device.";

    /// <summary>◀ (-1) or ▶ (+1) on a row. True when a value changed.</summary>
    public bool Adjust(string rowId, int direction)
    {
        if (direction == 0 || ReadOnly && rowId != FrameGenId) return false;
        var fg = Current;
        FrameGenSettings? next = rowId switch
        {
            FrameGenId when fg.State == FrameGenState.NotRecommended => null, // only a held A turns it on
            FrameGenId => Toggled(fg, direction > 0),
            ModeId => fg with { Mode = direction > 0 ? FrameGenMode.Adaptive : FrameGenMode.Fixed },
            MultiplierId => fg with { Multiplier = Step(FrameGenSettings.Multipliers, fg.Multiplier, direction) },
            TargetId => fg with { AdaptiveTargetFps = Step(FrameGenSettings.TargetFpsChoices, fg.AdaptiveTargetFps, direction) },
            FlowId => fg with
            {
                FlowScale = Math.Clamp(fg.FlowScale + direction * FrameGenSettings.FlowScaleStep,
                    FrameGenSettings.FlowScaleMin, FrameGenSettings.FlowScaleMax),
            },
            PerformanceId => fg with { PerformanceMode = direction > 0 },
            _ => ScalingChange(fg, rowId, direction, wrap: false),
        };
        return Set(next);
    }

    /// <summary>A on a row.</summary>
    public ImprovementPress Press(string rowId)
    {
        if (ReadOnly && rowId != FrameGenId) return ImprovementPress.None;
        var fg = Current;
        switch (rowId)
        {
            case FrameGenId when fg.State == FrameGenState.NotRecommended:
                return ImprovementPress.NeedsHold;
            case FrameGenId:
                return Set(Toggled(fg, !fg.IsOn)) ? ImprovementPress.Changed : ImprovementPress.None;
            case ModeId:
                return Set(fg with { Mode = fg.Mode == FrameGenMode.Fixed ? FrameGenMode.Adaptive : FrameGenMode.Fixed })
                    ? ImprovementPress.Changed : ImprovementPress.None;
            case MultiplierId:
                // A cycles 2x → 3x → 4x → 2x.
                var i = FrameGenSettings.Multipliers.ToList().IndexOf(fg.Multiplier);
                return Set(fg with { Multiplier = FrameGenSettings.Multipliers[(i + 1) % FrameGenSettings.Multipliers.Count] })
                    ? ImprovementPress.Changed : ImprovementPress.None;
            case PerformanceId:
                return Set(fg with { PerformanceMode = !fg.PerformanceMode }) ? ImprovementPress.Changed : ImprovementPress.None;
            case ScalingId or SharpnessId or ScalingPerformanceId or ScalingModeId or ScalingFitId:
                // A cycles a choice (and Sharpness steps up, back to 1 after 10), as the Multiplier row does.
                return Set(ScalingChange(fg, rowId, +1, wrap: true)) ? ImprovementPress.Changed : ImprovementPress.None;
            default:
                return ImprovementPress.None;
        }
    }

    /// <summary>
    /// #202: true when <paramref name="current"/> differs from what LS's profile holds (<paramref name="lsHas"/>, null when
    /// unknown) only in On/Off, and LS's Scale hotkey can do it alone: always for Off, and for On only when LS's profile
    /// already has frame generation (otherwise LS would scale without it, so the profile is written first).
    /// </summary>
    public static bool OnlyOnOff(FrameGenSettings? lsHas, FrameGenSettings current)
    {
        if (lsHas is null) return false;
        var a = lsHas.Normalized();
        var b = current.Normalized();
        if (a with { State = b.State } != b) return false;
        return !b.IsOn || a.IsOn;
    }

    /// <summary>A held for 1 s on an anti-cheat game's Frame generation row: on, with the game's other values.</summary>
    public bool ConfirmHold()
    {
        if (Current.State != FrameGenState.NotRecommended) return false;
        return Set(Current with { State = FrameGenState.On });
    }

    /// <summary>The values were stored as the game's profile.</summary>
    public void MarkSaved(FrameGenSettings stored)
    {
        Saved = stored.Normalized();
        if (Same(Current, Saved)) Current = Saved;
    }

    private bool Set(FrameGenSettings? next)
    {
        if (next is null) return false;
        next = next.Normalized();
        if (Same(next, Current)) return false;
        Current = next;
        return true;
    }

    /// <summary>On/off. Turning an anti-cheat game off goes back to Not recommended, so the hold guards it again.</summary>
    private FrameGenSettings Toggled(FrameGenSettings fg, bool on) => fg with
    {
        State = on ? FrameGenState.On : AntiCheat ? FrameGenState.NotRecommended : FrameGenState.Off,
    };

    private static int Step(IReadOnlyList<int> choices, int value, int direction)
    {
        var i = choices.ToList().IndexOf(value);
        if (i < 0) i = 0;
        return choices[Math.Clamp(i + Math.Sign(direction), 0, choices.Count - 1)];
    }

    /// <summary>The values the rows show (state and tuning); the anti-cheat choice and LS profile key aren't compared.</summary>
    private static bool Same(FrameGenSettings a, FrameGenSettings b) =>
        a.State == b.State && a.Mode == b.Mode && a.Multiplier == b.Multiplier && a.AdaptiveTargetFps == b.AdaptiveTargetFps
        && a.FlowScale == b.FlowScale && a.PerformanceMode == b.PerformanceMode
        && a.ScalingType == b.ScalingType && a.Sharpness == b.Sharpness && a.ScalingPerformance == b.ScalingPerformance
        && a.ScalingMode == b.ScalingMode && a.ScalingFit == b.ScalingFit;
}
