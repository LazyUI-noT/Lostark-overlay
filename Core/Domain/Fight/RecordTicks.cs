namespace GaugeOverlay.Core.Domain;

/// <summary>What the ticked fights do on the 타임라인 list (user, 2026-12-07, timeline-list.plan.md): 최근 and 보관 side by side, one
/// tick per fight across both. 선택 보관 keeps the ticked ones not kept yet (none: dimmed); 선택 삭제 in 최근 skips kept fights (a kept
/// fight is taken out of 보관 first); in 보관 삭제 takes a fight out of 보관 (it stays in 최근 while among the newest). A row's
/// 내보내기 is lit when it is ticked, and with 2+ ticked any lit one saves them all. Pure.</summary>
public static class RecordTicks
{
    /// <summary>선택 보관's count in 최근: the ticked fights there not kept yet (0: dimmed).</summary>
    public static int ToKeep<T>(IEnumerable<T> rows, Func<T, bool> ticked, Func<T, bool> kept) => rows.Count(x => ticked(x) && !kept(x));

    /// <summary>선택 삭제's count in 최근: the ticked fights there that are not kept (0: dimmed).</summary>
    public static int ToDelete<T>(IEnumerable<T> rows, Func<T, bool> ticked, Func<T, bool> kept) => ToKeep(rows, ticked, kept);

    /// <summary>A row's 삭제 in 최근: only a fight not kept (user: a kept one is taken out of 보관 first).</summary>
    public static bool CanDeleteInRecent(bool kept) => !kept;

    /// <summary>A row's 내보내기: lit when the row is ticked, and how many fights it saves (2+ ticked: all of them).</summary>
    public static (bool Lit, int Count) Export(int tickedAll, bool rowTicked) => (rowTicked, rowTicked ? Math.Max(1, tickedAll) : 0);
}
