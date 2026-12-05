using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>게임 설정 값 확인 (auto-fit.plan.md, phase 1): every <see cref="SizeCheck.Spacing"/> (<see cref="SizeCheck.SettledSpacing"/> once settled) while the skill bar shows, the HUD from
/// a solve of the bar and the two icon rows' sizes from their frames, judged against the sizes 설정 has (<see cref="SizeWatch"/>, Core).
/// Marks only: nothing is changed here. Not while 위치 조정's preview runs (its sizes are on trial).</summary>
public sealed partial class Engine
{
    SizeMarks? _sizes;

    /// <summary>테스트 모드 settled the video's own 타겟 UI 버프 크기 (two looks in a row agree, <see cref="TestFits.NoteBossSize"/>):
    /// the boss rows are read at it from now on, in memory only.</summary>
    public event Action<int>? TestBossSizeFound;

    /// <summary>The 타겟 UI 버프 크기 the boss rows (debuffs, 암수 · 빛암, 모르둠) are read at: 테스트 모드's found on the video, else
    /// 설정's. The marks below still judge 설정's value.</summary>
    int BossSizeRead(Config config) => _testMode ? _testFits.BossSizeOr(config.BossSize) : config.BossSize;
    TimeSpan _lastSizes = TimeSpan.MinValue;

    (PixelRect? Band, PixelRect? Buffs, PixelRect? Boss) SizeRects(Config config, in StepView v)
    {
        // 위치 조정's preview tries sizes out: the marks keep what was judged before it.
        if (_fit is not { } fit || _previewing) return (null, null, null);
        int hud = Settings.NearestHud(fit.Hud), buffSize = config.DebuffSize, bossSize = config.BossSize;
        if (_sizes is not { } was || was.Hud.Current != hud || was.Buff.Current != buffSize || was.Boss.Current != bossSize)
        {
            _sizes = (_sizes ?? SizeMarks.Of(hud, buffSize, bossSize)).At(hud, buffSize, bossSize);   // a setting changed: judged anew
            Publish(v.Due);
        }
        return SizeCheck.Areas(v, _lastSizes, _sizes.Settled);
    }

    bool ReadSizes((Image Img, PixelRect Rect) band, (Image Img, PixelRect Rect) buffs, (Image Img, PixelRect Rect) boss, TimeSpan t)
    {
        _lastSizes = t;
        if (_fit is not { } fit || _sizes is not { } was) return false;
        double? hud = FitSolver.Solve(band.Img, band.Rect, _vp, _testMode)?.Hud;
        bool rows = SizeWatch.RowsReadable(hud, fit.Hud);
        int? buff = rows ? IconRowSize.Buffs(buffs.Img, buffs.Rect, _vp, fit)?.Size : null;
        int? bossSize = rows ? IconRowSize.Boss(boss.Img, boss.Rect, _vp, fit)?.Size : null;
        if (_testMode && bossSize is { } seen && _testFits.NoteBossSize(seen))
        {
            System.Diagnostics.Trace.WriteLine($"[engine] 테스트 모드: the video's 타겟 UI 버프 크기 is {seen}%");
            if (seen != _config.BossSize) TestBossSizeFound?.Invoke(seen);   // the notice only when it changes what is read (review)
        }
        _sizes = SizeWatch.Step(was, hud, buff, bossSize, Picture(buffs.Img, boss.Img), t);
        if (_sizes == was) return false;
        foreach (var size in Enum.GetValues<GameSize>())
            if (_sizes[size].Mark != was[size].Mark)
                System.Diagnostics.Trace.WriteLine($"[sizes] {size} {_sizes[size].Current}: {was[size].Mark} -> {_sizes[size].Mark}" + (_sizes[size].Rival is { } r ? $" (screen {r})" : ""));
        return true;
    }

    /// <summary>Tells two captures of the rows apart: a frozen frame counts once.</summary>
    static ulong Picture(Image buffs, Image boss)
    {
        var h = new HashCode();
        h.AddBytes(buffs.Bgra);
        h.AddBytes(boss.Bgra);
        return (uint)h.ToHashCode();
    }
}
