namespace GaugeOverlay.Core.Domain;

/// <summary>A notice's kind: a 문제 shows a red ! on 알림 오버레이 and waits through a fight (the Windows 알림 by kind and their
/// switches on 설정 → 경고 are gone: user, 2026-12-07).</summary>
public enum NoticeKind
{
    /// <summary>What the app did or is about to do (a fit result, a mode switched, a tip).</summary>
    Guide,
    /// <summary>파티 공유: joined, left, refused, kicked.</summary>
    Party,
    /// <summary>Something failed or needs fixing (an error, a missing fit, a hotkey that can't be used).</summary>
    Problem,
}
