namespace GaugeOverlay.Core.Domain;

/// <summary>프로필 모두 적용 (user, 2026-12-06): while on, the picked windows of the 직업각인 being edited are copied to every
/// 직업각인 of the profile after each change (<see cref="Settings.SyncProfile"/>, a 복사 into 모든 직업각인). Turning it on warns
/// that the others are overwritten, then copies at once. Saved per profile (<see cref="OverlayProfile.Sync"/>).</summary>
public sealed class ProfileSync
{
    public bool On { get; set; }
    [System.Text.Json.Serialization.JsonObjectCreationHandling(System.Text.Json.Serialization.JsonObjectCreationHandling.Replace)]   // the file's set, not added to the default
    public HashSet<CopyWindow> Windows { get => _windows; set => _windows = value ?? []; }   // a hand-edited null: none
    HashSet<CopyWindow> _windows = [CopyWindow.스킬칸];

    /// <summary>위치와 크기 too.</summary>
    public bool Places { get; set; }

    /// <summary>The windows offered: those kept per 직업각인. 디버프 창 and 줄 수 창 are one per profile already.</summary>
    public static IReadOnlyList<CopyWindow> Offered { get; } =
        [.. Enum.GetValues<CopyWindow>().Where(w => WindowCopy.Usable(w) && w is not (CopyWindow.디버프창 or CopyWindow.줄수창))];

    /// <summary>The 복사 it runs: <paramref name="fromClass"/> (a picker entry, the template for 기본) into every 직업각인 of
    /// <paramref name="profile"/>.</summary>
    public WindowCopyRequest Request(int profile, string fromClass) =>
        new(profile, fromClass, false, profile, null, false, Windows.Where(Offered.Contains).ToHashSet(), Places);

    /// <summary>The warning before it turns on: what gets overwritten, from which 직업각인.</summary>
    public static string Warning(int profile, string fromClass, IEnumerable<CopyWindow> windows, bool places)
    {
        var picked = windows.Where(Offered.Contains).Order().Select(WindowCopy.Name).ToList();
        if (picked.Count == 0) return "적용할 창을 고르세요.";
        string from = fromClass == ClassProfiles.Template ? "기본" : fromClass;
        string what = string.Join(", ", picked) + (places ? ", 창 위치와 크기" : "");
        return $"켜면 프로필 {profile + 1}의 모든 직업각인을 {from}의 설정으로 덮어씁니다: {what}. "
            + "켜 둔 동안 바꾼 내용은 모든 직업각인에 같이 들어갑니다.";
    }
}
