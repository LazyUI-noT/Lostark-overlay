namespace GaugeOverlay.Core.Domain;

/// <summary>One pennant on the timeline for a cutscene: where (fight seconds), what, how it is drawn and its tooltip.
/// <paramref name="Left"/>: drawn left of the mark at the same second; <paramref name="Faded"/> and <paramref name="Hollow"/> (the star outlined): a 초각성기
/// a game cutscene cut off, so its own scene isn't seen whole.</summary>
public sealed record CutsceneTag(double T, CutsceneKind Kind, double Seconds, bool Left, bool Faded, bool Hollow, string Tip);

/// <summary>The pennants of a fight's cutscenes (phase-timeline.plan.md): one per cutscene; a cut-off 초각성기 at the same second as a 게임 pennant
/// goes left of it, faded, with a hollow star. Pure.</summary>
public static class CutsceneTags
{
    /// <summary>Two marks closer than this share a spot.</summary>
    const double SameSpot = 0.5;

    public static IReadOnlyList<CutsceneTag> Of(IReadOnlyList<RecordCutscene>? cutscenes)
    {
        if (cutscenes is not { Count: > 0 }) return [];
        var game = cutscenes.Where(c => c.Kind == CutsceneKind.게임).ToList();
        return [.. cutscenes.OrderBy(c => c.From).Select(c =>
        {
            bool beside = c.CutOff && game.Any(g => Math.Abs(g.From - c.From) <= SameSpot);
            return new CutsceneTag(c.From, c.Kind, c.Seconds, Left: beside, Faded: c.CutOff, Hollow: c.CutOff, Tip(c));
        })];
    }

    static string Tip(RecordCutscene c) => c.Kind switch
    {
        CutsceneKind.초각성기 when c.CutOff => $"초각성기 컷신을 게임 컷신이 끊었습니다 ({c.Seconds:0.#}초)",
        CutsceneKind.초각성기 => $"초각성기 컷신 {c.Seconds:0.#}초",
        CutsceneKind.모름 => $"컷신 {c.Seconds:0.#}초: 초각기 표시를 읽지 않아 종류를 모릅니다",
        _ => $"게임 컷신 {c.Seconds:0.#}초",
    };
}
