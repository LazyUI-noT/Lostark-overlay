using System.Collections.Immutable;
using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

public enum DungeonKind { Raid, Guardian, NonRaid }

/// <summary>What the top-left panel says: a raid (its gate name after "N막 :" and the difficulty line, either may be null when
/// unread), a guardian raid, or non-raid content with no 전분 panel (천상, 지옥, 나락, 카던).</summary>
public sealed record DungeonInfo(DungeonKind Kind, string? Title, string? Difficulty);

/// <summary>The dungeon as settled over several reads: what to show, and how often each name was read in this dungeon.</summary>
public sealed record DungeonState(DungeonInfo? Shown, ImmutableDictionary<string, int> Votes)
{
    public static readonly DungeonState None = new(null, ImmutableDictionary<string, int>.Empty);
}

/// <summary>How often the dungeon panel is read with Windows OCR (its biggest steady cost): every <see cref="Fast"/>, and every
/// <see cref="Slow"/> once the same panel (or none) was read <see cref="SettleAfter"/> times running. Another read, or
/// <see cref="Wake"/> (the HUD back after a loading screen), is fast again. Pure.</summary>
// ponytail: a new dungeon can wait up to Slow to be named; the HUD wake covers entering one through a loading screen.
public sealed record DungeonPace(DungeonInfo? Last, int Same)
{
    public static readonly TimeSpan Fast = TimeSpan.FromSeconds(3), Slow = TimeSpan.FromSeconds(10);
    public const int SettleAfter = 3;
    public static readonly DungeonPace Start = new(null, 0);

    public TimeSpan Every => Same >= SettleAfter ? Slow : Fast;
    public DungeonPace Read(DungeonInfo? d) => d == Last ? this with { Same = Same + 1 } : new(d, 0);
    public DungeonPace Wake() => this with { Same = 0 };

    /// <summary>The dungeon panel to capture this step (<see cref="Geometry.DungeonPanel"/>, from the fit and the game area), or
    /// null: only in a dungeon (지옥 and the field show none), every <paramref name="every"/> (<see cref="Every"/>) since
    /// <paramref name="last"/>, and only inside the game area (outside, it would fail the shared capture and every read in it).
    /// Whether OCR is there and a read still runs is the engine's.</summary>
    public static PixelRect? Area(in StepView v, TimeSpan last, TimeSpan every) =>
        v.InDungeon && StepDue.Elapsed(v.Due, last, every) && Geometry.DungeonPanel(v.Vp, v.Fit!) is var r && r.Inside(v.Vp) ? r : null;
}

/// <summary>The top-left dungeon panel from its OCR lines (spec § D): a raid shows "N막 : name", a difficulty in brackets
/// ([싱글 모드] / [노말] / [하드] / [나이트메어], EX in front for EX raids) and 재시작; a guardian raid shows 목표 가디언 and
/// 토벌 중단 instead. OCR misreads Korean now and then ("심글", "니이트에어"), so the difficulty is the word sharing the most
/// letters with the bracket line. Pure.</summary>
public static class DungeonPanel
{
    static readonly (string Name, string Letters)[] Difficulties =
        [("싱글", "싱글모드"), ("매칭", "매칭"), ("노말", "노말"), ("하드", "하드"), ("나이트메어", "나이트메어")];

    // Non-raid contents with no in-game 전분 panel (천상, 지옥, 나락, 카던): matched with spaces removed so OCR spacing noise
    // doesn't miss them, and checked before the raid heuristics so stray brackets or colons never trigger raid/전분 logic.
    static readonly (string Label, string[] Cues)[] NonRaidCues =
    [
        ("천상", ["천상", "도전가능횟수", "현재단계자동반복"]),
        ("지옥", ["지옥", "중단하고보상"]),
        ("나락", ["나락"]),
        ("낙원", ["낙원"]),   // shared button beside 천상 / 지옥 / 나락 panels
        ("카던", ["심연의역류", "정화진행도", "안정화제한시간", "쿠르잔전선", "카오스던전", "혼돈의균열"]),
    ];

    public static DungeonInfo? Parse(IReadOnlyList<string> lines)
    {
        if (lines.Any(l => l.Contains("가디언") || l.Contains("토벌"))) return new(DungeonKind.Guardian, null, null);
        if (NonRaid(lines) is { } nonRaid) return new(DungeonKind.NonRaid, nonRaid, null);
        int bracket = lines.ToList().FindIndex(l => l.Contains('[') || l.Contains(']'));
        // Some raids (벨가르딘) show the name alone, without "N막 :": then it's the line just above the difficulty.
        string? title = lines.Select(Title).FirstOrDefault(t => t is not null)
            ?? (bracket > 0 && !lines[bracket - 1].Contains("재시작") ? Name(lines[bracket - 1]) : null);
        string? difficulty = lines.Where(l => l.Contains('[') || l.Contains(']')).Select(Difficulty).FirstOrDefault(d => d is not null);
        return title is null && difficulty is null && !lines.Any(l => l.Contains("재시작")) ? null
            : new(DungeonKind.Raid, title, difficulty);
    }

    static string? NonRaid(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return null;
        string[] compact = [.. lines.Select(l => string.Concat(l.Where(c => !char.IsWhiteSpace(c))))];
        foreach (var (label, cues) in NonRaidCues)
            if (compact.Any(l => cues.Any(l.Contains))) return label;
        if (compact.Any(l => (l.Contains("지하") && l.Contains('층')) || (l.Contains("강하") && l.Contains("가능")))) return "지옥";
        return null;
    }

    /// <summary>Adds a read: the name read most in this dungeon wins over an odd misread ("질혹" for "칠흑"), a line a read
    /// missed keeps the earlier one, and a name sharing under half its letters with the one shown (or a guardian raid) is
    /// another dungeon, so the count starts over.</summary>
    public static DungeonState Next(DungeonState s, DungeonInfo d)
    {
        bool same = s.Shown is { } was && was.Kind == d.Kind && (d.Title is null || was.Title is null || Shared(d.Title, was.Title) >= 0.5);
        var votes = same ? s.Votes : ImmutableDictionary<string, int>.Empty;
        if (d.Title is { } t) votes = votes.SetItem(t, votes.GetValueOrDefault(t) + 1);
        string? shown = same ? s.Shown!.Title : null;   // a tie keeps the name shown, so two readings don't take turns
        string? title = votes.IsEmpty ? null
            : shown is not null && votes.GetValueOrDefault(shown) >= votes.Values.Max() ? shown : votes.MaxBy(v => v.Value).Key;
        // OCR drops "EX" now and then but never makes it up: an EX difficulty stays over the same one read without it.
        string? difficulty = same && s.Shown!.Difficulty is { } had && (d.Difficulty is null || had == "EX " + d.Difficulty) ? had : d.Difficulty;
        return new(same ? new(d.Kind, title ?? s.Shown!.Title, difficulty) : d with { Title = title }, votes);
    }

    /// <summary>The share of <paramref name="a"/>'s letters (spaces aside) found in <paramref name="b"/>.</summary>
    internal static double Shared(string a, string b)
    {
        var letters = a.Where(c => !char.IsWhiteSpace(c)).Distinct().ToList();
        return letters.Count == 0 ? 0 : letters.Count(b.Contains) / (double)letters.Count;
    }

    // "3막 : name" (the act's digit is often misread, or lost with the 막): the name after the colon, when it has Hangul;
    // marks no name has (a stray ' or |) are dropped.
    static string? Title(string line)
    {
        int colon = line.IndexOf(':');
        if (colon < 0 || !(line[..colon].Contains('막') || line[..colon].Trim().Length == 0)) return null;
        return Name(line[(colon + 1)..]);
    }

    static string? Name(string text)
    {
        string name = string.Join(' ', new string([.. text.Where(c => char.IsLetterOrDigit(c) || c is ' ' or ',')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Any(c => c is >= '가' and <= '힣') ? name : null;
    }

    static string? Difficulty(string line)
    {
        // 구원의 종탑: "[1단계]" … "[3단계]" (the digit and 단계, spaces aside)
        var step = System.Text.RegularExpressions.Regex.Match(line, @"(\d)\s*단\s*계");
        if (step.Success) return $"{step.Groups[1].Value}단계";
        var (name, score) = Difficulties.Select(d => (d.Name, Score: d.Letters.Count(line.Contains) / (double)d.Letters.Length))
            .MaxBy(d => d.Score);
        if (score < 0.5) return null;
        return line.Contains("EX", StringComparison.OrdinalIgnoreCase) ? "EX " + name : name;
    }
}
