namespace GaugeOverlay.Core.Domain;

/// <summary>The marks beside the three game sizes 설정 keeps (auto-fit.plan.md, phase 1): HUD, 버프 크기 and 타겟 UI 버프 크기.</summary>
public sealed record SizeMarks(SizeState Hud, SizeState Buff, SizeState Boss)
{
    public static SizeMarks Of(int hud, int buff, int boss) => new(new SizeState(hud), new SizeState(buff), new SizeState(boss));

    /// <summary>Every size ✓ with no reading of another value since (<see cref="SizeCheck.SettledSpacing"/>).</summary>
    public bool Settled => Sure(Hud) && Sure(Buff) && Sure(Boss);

    static bool Sure(SizeState s) => s.Mark == SizeMark.Confirmed && s.Rival is null;

    public SizeState this[GameSize size] => size switch
    {
        GameSize.Hud => Hud,
        GameSize.Buff => Buff,
        _ => Boss,
    };

    /// <summary>The settings as they are now: a changed one is judged anew, the others keep what was seen.</summary>
    public SizeMarks At(int hud, int buff, int boss)
    {
        var next = new SizeMarks(SizeCheck.At(Hud, hud), SizeCheck.At(Buff, buff), SizeCheck.At(Boss, boss));
        return next == this ? this : next;
    }
}

/// <summary>One look at the three sizes on screen, every <see cref="SizeCheck.Spacing"/>: the HUD from a skill bar solve, the two rows from
/// their icons' frames (<see cref="Vision.IconRowSize"/>). Pure.</summary>
public static class SizeWatch
{
    /// <summary>The rows are placed by the HUD: only a solve within <see cref="AutoFitHud.Same"/> of the fit places them well enough to read
    /// (a fit 5 off gave clear wrong sizes, 1 off none; scenario sweep 2026-11-24).</summary>
    public static bool RowsReadable(double? solvedHud, double fitHud) => solvedHud is { } h && Math.Abs(h - fitHud) <= AutoFitHud.Same;

    /// <param name="solvedHud">The skill bar's HUD this look, null when no bar was solved (hidden, loading).</param>
    /// <param name="buff">The buff row's size, null when none was clear or the rows weren't readable.</param>
    /// <param name="picture">Tells frames apart: a frozen one counts once.</param>
    public static SizeMarks Step(SizeMarks m, double? solvedHud, int? buff, int? boss, ulong picture, TimeSpan at) => new(
        SizeCheck.Step(m.Hud, solvedHud is { } h && AutoFitHud.Preset(h) is { } p ? new(p, picture, at) : null),
        SizeCheck.Step(m.Buff, buff is { } b ? new(b, picture, at) : null),
        SizeCheck.Step(m.Boss, boss is { } s ? new(s, picture, at) : null));

    /// <summary>The mark as 설정 shows it beside the value.</summary>
    public static string Text(SizeState s) => s.Mark switch
    {
        SizeMark.Confirmed => "✓ 게임과 같음",
        SizeMark.Wrong when s.Rival is { } other => $"✗ 게임은 {other}%",
        SizeMark.Wrong => "✗ 게임과 다름",
        _ => "? 확인 전",
    };

    /// <summary>The mark's tooltip: how it was decided and what to do.</summary>
    public static string Why(GameSize size, SizeState s) => s.Mark switch
    {
        SizeMark.Confirmed => "게임 화면이 이 값으로 그려진 것을 확인했습니다.",
        SizeMark.Wrong => $"게임 화면은 {(s.Rival is { } r ? $"{r}%" : "다른 값")}로 보입니다. 게임 설정 → 화면의 값과 같게 맞추세요.",
        _ => size == GameSize.Hud ? "스킬창이 보이면 확인합니다." : "전투에서 아이콘이 2개 이상 보이면 확인합니다.",
    };
}
