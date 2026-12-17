using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>What 복사 copies, one by one (copy-merge.plan.md; user, 2026-11-25): a picked window brings its whole setting.</summary>
public enum CopyWindow { 스킬칸, 배경판, 아덴게이지, 버프막대, 디버프창, 미터기, 암수, 단심, 줄수창, 비전투 }

/// <summary>A 복사 of windows. <paramref name="FromClass"/> is a picker entry (<see cref="ClassPicker.PickerEntries"/>, "" = 기본);
/// <paramref name="ToClass"/> too, null = 모든 직업각인. <paramref name="FromMembers"/> / <paramref name="ToMembers"/>: the party
/// members' boxes instead of yours. <paramref name="Places"/>: 위치와 크기 too.</summary>
public sealed record WindowCopyRequest(int FromProfile, string FromClass, bool FromMembers, int ToProfile, string? ToClass, bool ToMembers,
    IReadOnlySet<CopyWindow> Windows, bool Places);

/// <summary>What 되돌리기 puts back: the whole target profile as it was, as JSON (its hidden buff bars and 미터기 표시 too, per profile
/// since 2026-12-02), and the 직업각인 the 복사 turned 개별 (<see cref="Followed"/>).</summary>
public sealed record CopyUndo(int Profile, byte[] Before, IReadOnlyList<FollowedBefore>? Followed = null);

/// <summary>A 직업각인 that followed 기본 before a 복사 made it 개별: its <see cref="Settings.Classes"/> entry as it was, as JSON;
/// null when it had none.</summary>
public sealed record FollowedBefore(string Key, byte[]? Entry);

/// <summary>The rules and texts of 복사 (the work is <see cref="Settings.CopyWindows"/>).</summary>
public static class WindowCopy
{
    /// <summary>The look a window keeps in <see cref="ProfileEntry"/>.</summary>
    public static LookGroup Look(CopyWindow window) => window switch
    {
        CopyWindow.스킬칸 => LookGroup.스킬칸,
        CopyWindow.배경판 => LookGroup.판,
        CopyWindow.아덴게이지 => LookGroup.게이지,
        CopyWindow.버프막대 => LookGroup.버프막대,
        CopyWindow.디버프창 => LookGroup.디버프,
        CopyWindow.미터기 => LookGroup.미터기,
        CopyWindow.암수 => LookGroup.암수,
        CopyWindow.단심 => LookGroup.단심,
        CopyWindow.줄수창 => LookGroup.줄수창,
        CopyWindow.비전투 => throw new ArgumentOutOfRangeException(nameof(window), window, "one for all: not copied (Usable)"),
        _ => throw new ArgumentOutOfRangeException(nameof(window), window, null),
    };

    /// <summary>The boxes' settings a window covers (<see cref="ClassProfiles.Copy"/>). 크기 is the party members' box size.</summary>
    public static CopyParts Parts(CopyWindow window, bool places) => window switch
    {
        CopyWindow.스킬칸 => CopyParts.Color | CopyParts.Layout | CopyParts.Display | CopyParts.Effects | CopyParts.Progress | CopyParts.Timer
            | (places ? CopyParts.Size : 0),
        CopyWindow.아덴게이지 => CopyParts.Aden,
        _ => 0,
    };

    /// <summary>The windows a party member has too (<see cref="MemberProfile"/>).</summary>
    /// <summary>What 복사 and 프로필 모두 적용 offer: not 비전투, kept in the enum so a file saved on 2026-12-06 still opens; 캐릭 정보
    /// 오버레이 is one for all (user, 2026-12-06), so there is nothing to copy.</summary>
    public static bool Usable(CopyWindow window) => window != CopyWindow.비전투;

    public static bool HasMembers(CopyWindow window) => Parts(window, places: false) != 0;

    /// <summary>The windows <paramref name="r"/> copies: with 파티원 on a side, only those a party member has.</summary>
    public static IReadOnlySet<CopyWindow> Picked(WindowCopyRequest r) =>
        r.Windows.Where(w => HasMembers(w) || (!r.FromMembers && !r.ToMembers)).ToHashSet();

    /// <summary>One per profile: a copy reaches every 직업각인 of the target profile (<see cref="ProfileEntry.TakeProfileWide"/>).</summary>
    public static bool ProfileWide(CopyWindow window) => window is CopyWindow.버프막대 or CopyWindow.디버프창 or CopyWindow.줄수창;

    /// <summary>The window's name in 복사할 창.</summary>
    public static string Name(CopyWindow window) => window switch
    {
        CopyWindow.스킬칸 => "스킬 칸",
        CopyWindow.배경판 => "배경판",
        CopyWindow.아덴게이지 => "아덴 게이지",
        CopyWindow.버프막대 => "버프 막대",
        CopyWindow.디버프창 => "디버프 창",
        CopyWindow.미터기 => "DPS 미터기",
        CopyWindow.암수 => "암수",
        CopyWindow.단심 => "단심",
        CopyWindow.줄수창 => "줄 수 창",
        CopyWindow.비전투 => "캐릭 정보 오버레이",
        _ => throw new ArgumentOutOfRangeException(nameof(window), window, null),
    };

    /// <summary>What a window brings, as the 설정 rows call it.</summary>
    public static string Covers(CopyWindow window) => window switch
    {
        CopyWindow.스킬칸 => "스킬 칸 표시, 그룹과 칸마다 표시, 색, 배치, 쿨 진행 표시, 남은 쿨 (초), 아이콘, 반짝임 같은 효과, 칸 모양입니다. 파티원 모양의 모든 파티원 설정도 복사합니다. 아덴스킬 칸의 표시는 아덴 게이지에 있습니다.",
        CopyWindow.배경판 => "배경판 표시, 색, 불투명도입니다.",
        CopyWindow.아덴게이지 => "아덴 게이지 표시, 아덴스킬 칸 표시, 색, 두께, 불투명도입니다. 다른 프로필의 같은 직업각인에는 막대 설정도 복사합니다.",
        CopyWindow.버프막대 => "직업각인마다 숨긴 막대, 움직임, 비었을 때, 막대마다 색 · 남은 초 · 깜빡임, 불투명도입니다. 숨긴 막대를 뺀 나머지는 프로필의 모든 직업각인이 같이 씁니다.",
        CopyWindow.디버프창 => "디버프 없을 때 숨김, 불투명도입니다. 프로필의 모든 직업각인이 같이 씁니다.",
        CopyWindow.미터기 => "직업각인마다 숨김, 표시 방식, DPS 그래프, 색, 배경, 불투명도, 버프 적용률 막대 불투명도입니다.",
        CopyWindow.암수 => "암수 창 표시, 표시 방식, 색, 경고, 불투명도입니다.",
        CopyWindow.단심 => "단심 켜기, 표시 방식, 색, 불투명도입니다.",
        CopyWindow.줄수창 => "줄 수 창 표시, 빛나기, 빛날 때만 표시, 빛나는 동안, 배경 색, 불투명도입니다. 프로필의 모든 직업각인이 같이 씁니다.",
        CopyWindow.비전투 => "캐릭 정보 오버레이 켜기, 언제 보일지, 보여 줄 값, 표시할 스킬, 크기입니다.",
        _ => throw new ArgumentOutOfRangeException(nameof(window), window, null),
    };

    /// <summary>Why <paramref name="r"/> can't run on <paramref name="profiles"/> profiles; null when it can.</summary>
    public static string? Refusal(WindowCopyRequest r, int profiles, IEnumerable<ClassInfo> classes)
    {
        if (r.FromProfile < 0 || r.FromProfile >= profiles || r.ToProfile < 0 || r.ToProfile >= profiles) return "복사할 수 없습니다.";
        if (Picked(r).Count == 0) return NonePicked;
        return r.FromProfile == r.ToProfile && ClassPicker.SameEntry(r.FromClass, r.FromMembers, r.ToClass, r.ToMembers, classes)
            ? "같은 설정에는 복사할 수 없습니다. 가져올 곳이나 대상을 바꾸세요." : null;
    }

    const string NonePicked = "복사할 창을 고르세요.";

    /// <summary>Why 프로필 전체 can't copy <paramref name="from"/> into <paramref name="to"/>; null when it can
    /// (<see cref="Settings.CopyWholeProfile"/>).</summary>
    public static string? RefusalWhole(int from, int to, int profiles) =>
        from < 0 || from >= profiles || to < 0 || to >= profiles ? "복사할 수 없습니다."
        : from == to ? "같은 프로필에는 복사할 수 없습니다. 대상 프로필을 바꾸세요." : null;

    /// <summary>The confirm line: what gets overwritten, and where a window reaches past the target.</summary>
    public static string Confirm(WindowCopyRequest r)
    {
        var picked = Picked(r);
        if (picked.Count == 0) return NonePicked;
        string target = r.ToClass switch { null => "모든 직업각인", ClassProfiles.Template => "기본", var c => c } + (r.ToMembers ? " 파티원" : "");
        var lines = new List<string>
        {
            $"프로필 {r.ToProfile + 1} · {target}에 덮어쓸 창: {Names(picked)}.",
            r.Places ? "창 위치와 크기도 덮어씁니다." : "창 위치와 크기는 그대로입니다.",
        };
        if (r.ToClass is not null && picked.Where(ProfileWide).ToList() is { Count: > 0 } wide)
            lines.Add($"프로필 {r.ToProfile + 1}의 모든 직업각인에서 바뀌는 창: {Names(wide)}.");
        return string.Join(" ", lines);
    }

    /// <summary>프로필 전체's confirm line.</summary>
    public static string ConfirmWhole(int toProfile) => $"프로필 {toProfile + 1}의 모든 설정과 창 위치를 덮어씁니다.";

    static string Names(IEnumerable<CopyWindow> windows) => string.Join(", ", windows.Order().Select(Name));
}
