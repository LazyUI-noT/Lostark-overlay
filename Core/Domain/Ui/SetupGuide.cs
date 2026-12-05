using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>시작하기's steps, in order (auto-fit.plan.md, phase 4).</summary>
public enum GuideStep { Fit, Class, ApiKey, Guardian }

public enum GuideMark { Todo, Unsure, Wrong, Done }

/// <summary>What the guide's bar offers for the step it stands on.</summary>
public enum GuideAction { AutoFit, OpenApi, OpenSizes, Skip }

/// <summary>What the app knows now. <paramref name="Fit"/>: the fit in use, null before one; <paramref name="Character"/>: the class and
/// 직업각인, null for 기본; <paramref name="KeyStatus"/>: the last 로아 API lookup, null before the first.</summary>
public sealed record GuideFacts(bool GameRunning, string? Fit = null, string? Character = null, bool ClassMismatch = false,
    bool KeySaved = false, ApiStatus? KeyStatus = null, SizeMarks? Sizes = null);

public sealed record GuideRow(GuideStep Step, GuideMark Mark, string Title, string Detail);

/// <summary>시작하기 (user, 2026-11-24): a short list over the game, each step ticked by what the app sees, reopened from the tray. Steps
/// already true are done at once; a guardian fight seen and a skipped step are kept (<see cref="Settings.GuideDone"/>). Pure.</summary>
public static class SetupGuide
{
    const string GuardianKey = nameof(GuideStep.Guardian);

    public static string SkipKey(GuideStep step) => $"skip:{step}";

    public static IReadOnlyList<GuideRow> Rows(GuideFacts f, IReadOnlySet<string> done) =>
        [.. Enum.GetValues<GuideStep>().Select(step =>
        {
            var (mark, detail) = Look(step, f);
            bool open = mark is GuideMark.Todo or GuideMark.Unsure;   // a wrong one stays wrong, skipped or not
            if (open && step == GuideStep.Guardian && done.Contains(GuardianKey)) (mark, detail) = (GuideMark.Done, "버프 크기와 타겟 UI 버프 크기를 확인했습니다.");
            else if (open && done.Contains(SkipKey(step))) (mark, detail) = (GuideMark.Done, "건너뛰었습니다.");
            return new GuideRow(step, mark, Title(step), detail);
        })];

    static string Title(GuideStep step) => step switch
    {
        GuideStep.Fit => FitList.AutoFit,
        GuideStep.Class => "직업 인식",
        GuideStep.ApiKey => "로아 API 키",
        _ => "가디언 토벌",
    };

    public static bool Finished(IReadOnlyList<GuideRow> rows) => rows.All(r => r.Mark == GuideMark.Done);

    /// <summary>The first step not done; null when all are.</summary>
    public static GuideStep? Current(IReadOnlyList<GuideRow> rows) => rows.FirstOrDefault(r => r.Mark != GuideMark.Done)?.Step;

    public static IReadOnlyList<GuideAction> Actions(GuideStep step, GuideMark mark) => (step, mark) switch
    {
        (GuideStep.Fit, _) or (GuideStep.Class, GuideMark.Wrong) => [GuideAction.AutoFit],
        (GuideStep.Class, _) => [GuideAction.AutoFit, GuideAction.Skip],
        (GuideStep.ApiKey, GuideMark.Wrong) => [GuideAction.OpenApi],
        (GuideStep.ApiKey, _) => [GuideAction.OpenApi, GuideAction.Skip],
        (_, GuideMark.Wrong) => [GuideAction.OpenSizes],
        _ => [GuideAction.Skip],
    };

    /// <summary>Keeps what only a fight shows; true when it is new (to be saved).</summary>
    public static bool Keep(HashSet<string> done, GuideFacts f) => Look(GuideStep.Guardian, f).Mark == GuideMark.Done && done.Add(GuardianKey);

    /// <summary>Over the game or 설정, and over anything while the game isn't running yet; never in 테스트 모드.</summary>
    public static bool Shown(bool gameRunning, bool gameSeen, bool ownForeground, bool testMode) =>
        !testMode && (!gameRunning || gameSeen || ownForeground);

    /// <summary>The window's spot in <paramref name="view"/>: where it is (<paramref name="now"/>) while that stays free, else the first
    /// spot of the right and left sides nothing is read in, else the least covered one.</summary>
    public static PixelRect Place(PixelRect view, int width, int height, IReadOnlyCollection<PixelRect> reads, PixelRect? now)
    {
        long Covered(PixelRect r) => reads.Sum(x => r.Intersect(x) is { } i ? (long)i.Width * i.Height : 0);
        bool Fits(PixelRect r) => r.X >= view.X && r.Y >= view.Y && r.Right <= view.Right && r.Bottom <= view.Bottom;
        if (now is { } n && n.Width == width && n.Height == height && Fits(n) && Covered(n) == 0) return n;
        int edge = view.Width / 100, left = view.X + edge, right = Math.Max(view.X, view.Right - width - edge);
        // Below the minimap, above the chat; the right side first (the party's frames are at the left).
        var spots = new[] { 0.34, 0.5, 0.24 }.SelectMany(y => new[] { right, left }.Select(x =>
            new PixelRect(x, view.Y + Math.Clamp((int)(view.Height * y), 0, Math.Max(0, view.Height - height)), width, height)));
        return spots.MinBy(Covered);   // the first of equals
    }

    static (GuideMark Mark, string Detail) Look(GuideStep step, GuideFacts f) => step switch
    {
        GuideStep.Fit => f.Fit is { } fit ? (GuideMark.Done, fit)
            : (GuideMark.Todo, f.GameRunning ? "모든 스킬이 준비되면 자동 맞추기를 누르세요." : "로스트아크를 켜고 캐릭터로 접속하세요."),
        GuideStep.Class => f.ClassMismatch ? (GuideMark.Wrong, "게임과 다른 직업입니다. 자동 맞추기를 다시 누르세요.")
            : f.Character is { } who ? (GuideMark.Done, who)
            : (GuideMark.Todo, "초각스가 준비되면 자동 맞추기를 누르세요."),
        GuideStep.ApiKey => Key(f),
        _ => Guardian(f.Sizes),
    };

    static (GuideMark, string) Key(GuideFacts f) => (f.KeySaved, f.KeyStatus) switch
    {
        (false, _) => (GuideMark.Todo, "키를 저장하면 원정대와 전투력을 받아 옵니다."),
        (_, ApiStatus.정상) => (GuideMark.Done, "원정대 정보를 받았습니다."),
        (_, ApiStatus.키오류) => (GuideMark.Wrong, LostArkApi.Message(ApiStatus.키오류)),
        (_, { } failed) => (GuideMark.Unsure, LostArkApi.Message(failed)),
        _ => (GuideMark.Unsure, "ESC로 게임 메뉴를 열면 정보를 받아 옵니다."),
    };

    static (GuideMark, string) Guardian(SizeMarks? sizes)
    {
        (GuideMark, string) todo = (GuideMark.Todo, "토벌 중에 버프 크기와 타겟 UI 버프 크기를 확인합니다.");
        if (sizes is null) return todo;
        if ((Wrong("버프 크기", sizes.Buff) ?? Wrong("타겟 UI 버프 크기", sizes.Boss)) is { } wrong) return (GuideMark.Wrong, wrong);
        return (sizes.Buff.Mark, sizes.Boss.Mark) switch
        {
            (SizeMark.Confirmed, SizeMark.Confirmed) => (GuideMark.Done, $"버프 크기 {sizes.Buff.Current}%, 타겟 UI 버프 크기 {sizes.Boss.Current}%"),
            (SizeMark.Confirmed, _) => (GuideMark.Unsure, "버프 크기를 확인했습니다. 타겟 UI 버프 크기가 남았습니다."),
            (_, SizeMark.Confirmed) => (GuideMark.Unsure, "타겟 UI 버프 크기를 확인했습니다. 버프 크기가 남았습니다."),
            _ => todo,
        };
    }

    static string? Wrong(string name, SizeState s) => s.Mark != SizeMark.Wrong ? null
        : s.Rival is { } r ? $"{name}: 게임 화면은 {r}%로 보입니다." : $"{name}가 게임과 다릅니다.";
}
