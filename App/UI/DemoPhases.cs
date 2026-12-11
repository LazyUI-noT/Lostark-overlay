using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Demo `--phases` (구간 비교, for shot.ps1): the two made-up fights set in a gate with lines (4막 1관: 280, 240, 150, 30), with
/// the boss bar coming down through them, place changes and cutscenes of each kind. `--phases=off` keeps the switch off.</summary>
static class DemoPhases
{
    const string Gate = "4막: 파멸의 성채 · 1관문";
    const long Max = 905_014_093_444;
    const int Lines = 300;

    public static IReadOnlyList<FightRecord> Of(IReadOnlyList<FightRecord> records) => [.. records.Select((r, i) => i == 0 ? Newest(r) : Older(r))];

    static FightRecord Newest(FightRecord r) => Shape(r, endLines: 22, places: [new(0, "파멸의 성채"), new(46, "욕망의 시험장")], cutscenes:
    [
        new(21, 29, CutsceneKind.게임, 8),
        new(70, 74, CutsceneKind.초각성기, 4),
        new(118, 126, CutsceneKind.게임, 8),
        new(118, 118, CutsceneKind.초각성기, 4, CutOff: true),   // cut off by the game cutscene beside it
        new(150, 154, CutsceneKind.모름, 4),
    ]);

    static FightRecord Older(FightRecord r) => Shape(r, endLines: 30, places: [new(0, "파멸의 성채"), new(52, "욕망의 시험장")], cutscenes: [new(30, 38, CutsceneKind.게임, 8), new(80, 84, CutsceneKind.초각성기, 4)]);

    static FightRecord Shape(FightRecord r, int endLines, IReadOnlyList<RecordPlace> places, IReadOnlyList<RecordCutscene> cutscenes) => r with
    {
        Gate = Gate,
        Places = places,
        Cutscenes = cutscenes,
        Boss = [.. r.Boss.Select(b =>
        {
            double left = Lines - (Lines - endLines) * Math.Min(1, b.T / r.Duration);
            return b with { Current = (long)(Max * (left - 0.5) / Lines), Max = Max };
        })],
    };
}
