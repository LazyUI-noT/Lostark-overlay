using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Demo `--phases` (구간 비교, for shot.ps1): made-up fights set in a gate with lines (4막 1관: 280, 240, 150, 30), with
/// the boss bar coming down through them, place changes and cutscenes of each kind. `--phases=off` keeps the switch off. Its
/// value takes comma-separated options: a case (faster, slower, failed, class, imported, four, narrow) opens the newest with the
/// others compared (late: the other record starts at 270줄, under the 280 line; late-mine: the opened one does); `clock`
/// (구간마다 0:00부터), `card=n` and `zoom=from-to` set the rest. `off=240+30` / `on=30` set those lines' 타임라인 switch on the fight opened; `move=240:200` drags them there. `dip` gives the opened fight two near-empty boss HP reads, `stop` a 대난투 with a timer stop 2 s
/// off each of its marks.</summary>
static class DemoPhases
{
    public const string Gate = "4막: 파멸의 성채 · 1관문";
    const long Max = 905_014_093_444;
    const int Lines = 300;

    /// <summary>What the flags ask of the timeline page, taken once when it first opens.</summary>
    public sealed record Ask(bool Compare, bool Clock, int? Card, (double From, double To)? Zoom, IReadOnlyList<(string Key, bool On)> Lines,
        IReadOnlyList<(string Key, int To)> Moves);

    static Ask? _ask;
    static readonly HashSet<DateTime> Imports = [];

    public static Ask? Take()
    {
        var ask = _ask;
        _ask = null;
        return ask;
    }

    /// <summary>A made-up fight the page shows as imported (no file in the user's imports).</summary>
    public static bool Imported(FightRecord r) => Imports.Contains(r.StartedAt);

    static readonly string[] Cases = ["faster", "slower", "failed", "class", "imported", "four", "narrow", "late", "late-mine"];

    public static IReadOnlyList<FightRecord> Of(IReadOnlyList<FightRecord> records)
    {
        string[] options = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--phases=", StringComparison.Ordinal))?["--phases=".Length..].Split(',') ?? [];
        string? Value(string name) => options.FirstOrDefault(o => o.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
        static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        string? which = options.FirstOrDefault(Cases.Contains);
        var zoom = Value("zoom")?.Split('-') is [var a, var b] ? (Number(a), Number(b)) : ((double, double)?)null;
        IEnumerable<(string, bool)> Set(string name, bool on) => (Value(name)?.Split('+') ?? []).Select(key => (key, on));
        _ask = new(which is not null, options.Contains("clock"), int.TryParse(Value("card"), out int card) ? card : null, zoom,
            [.. Set("off", false), .. Set("on", true)],
            [.. (Value("move")?.Split('+') ?? []).Select(m => m.Split(':')).Select(m => (m[0], int.Parse(m[1], System.Globalization.CultureInfo.InvariantCulture)))]);

        FightRecord slow = Newest(records[0]), fast = Older(records[1]);
        if (options.Contains("dip")) slow = Dipped(slow);
        if (options.Contains("stop")) slow = Stopped(slow);
        if (which is null) return [slow, fast];
        // The first is opened: the newest of them.
        var now = slow.StartedAt;
        FightRecord Opened(FightRecord r) => r with { StartedAt = now.AddMinutes(1) };
        FightRecord Before(FightRecord r, int days) => r with { StartedAt = now.AddDays(-days) };
        var other = Before(fast, 1) with { Character = "다른캐릭", MyClassName = "바드", MySubclass = "절실한구원" };
        switch (which)
        {
            case "faster": return [Opened(fast), Before(slow, 1)];
            case "failed": return [Opened(slow), Failed(Before(fast, 1), 110)];
            case "class": return [Opened(slow), other];
            case "imported":
                Imports.Add(other.StartedAt);
                return [Opened(slow), other];
            case "four": return [Opened(slow), Before(fast, 1), Failed(Before(fast, 2), 130), Before(Stretched(slow, 1.12), 3)];
            case "narrow": return [Opened(Rushed(slow)), Before(fast, 1)];
            case "late": return [Opened(slow), Late(Before(fast, 1), 270)];
            case "late-mine": return [Opened(Late(slow, 270)), Before(fast, 1)];
            default: return [Opened(slow), Before(fast, 1)];
        }
    }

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
        Cleared = true,
        Places = places,
        Cutscenes = cutscenes,
        Boss = [.. r.Boss.Select(b => Bar(b, Lines - (Lines - endLines) * Math.Min(1, b.T / r.Duration)))],
    };

    static RecordBoss Bar(RecordBoss b, double left) => b with { Current = (long)(Max * (left - 0.5) / Lines), Max = Max };

    // Wiped at `at` seconds: nothing of the fight after it.
    static FightRecord Failed(FightRecord r, double at) => r with
    {
        Cleared = false,
        Duration = at,
        Samples = [.. r.Samples.Where(s => s.T <= at)],
        Boss = [.. r.Boss.Where(b => b.T <= at)],
        Events = [.. r.Events.Where(e => e.T <= at)],
    };

    // The same fight, slower by `by`: every time stretched.
    static FightRecord Stretched(FightRecord r, double by) => r with
    {
        Duration = r.Duration * by,
        Samples = [.. r.Samples.Select(s => s with { T = s.T * by })],
        Boss = [.. r.Boss.Select(b => b with { T = b.T * by })],
        Events = [.. r.Events.Select(e => e with { T = e.T * by })],
        Cutscenes = [],
    };

    // The record begins where the bar first shows less than `left` lines: everything before is cut and second 0 moves there.
    static FightRecord Late(FightRecord r, int left)
    {
        double at = r.Boss.FirstOrDefault(b => b.Current < Max / Lines * left)?.T ?? 0;
        return r with
        {
            Duration = r.Duration - at,
            Phases = [.. r.Phases.Where(t => t >= at).Select(t => t - at)],
            Samples = [.. r.Samples.Where(s => s.T >= at).Select(s => s with { T = s.T - at })],
            Boss = [.. r.Boss.Where(b => b.T >= at).Select(b => b with { T = b.T - at })],
            Events = [.. r.Events.Where(e => e.T >= at).Select(e => e with { T = e.T - at })],
            Places = [.. (r.Places ?? []).Select(p => p with { T = Math.Max(0, p.T - at) })],
            Cutscenes = [.. (r.Cutscenes ?? []).Where(c => c.From >= at).Select(c => c with { From = c.From - at, To = c.To - at })],
        };
    }

    // A false drop halfway: two near-empty reads, back within a second.
    static FightRecord Dipped(FightRecord r)
    {
        int i = r.Boss.Count / 2;
        var at = r.Boss[i];
        var low = at with { Current = Max / 1000 };
        return r with { Boss = [.. r.Boss.Take(i + 1), low with { T = at.T + 0.25 }, low with { T = at.T + 0.5 }, at with { T = at.T + 0.75 }, .. r.Boss.Skip(i + 1)] };
    }

    // A 대난투 from 90 s to 105 s, the 전분 timer stopping 2 s before it and 2 s after.
    static FightRecord Stopped(FightRecord r) => r with
    {
        Phases = [.. r.Phases, 88, 107],
        Events = [.. r.Events, new(90, r.Me, RecordEventKind.대난투입장, 0), new(105, r.Me, RecordEventKind.대난투종료, 0)],
    };

    // 280 → 240 in a few seconds: a 구간 too narrow for its figures.
    static FightRecord Rushed(FightRecord r) => r with
    {
        Boss = [.. r.Boss.Select(b => Bar(b, b.T <= 40 ? 300 - b.T * 0.5 : b.T <= 46 ? 280 - (b.T - 40) * 7 : Math.Max(22, 238 - (b.T - 46) * 1.6)))],
    };
}
