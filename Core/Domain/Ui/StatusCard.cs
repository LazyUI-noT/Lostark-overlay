using System.Collections.Immutable;

namespace GaugeOverlay.Core.Domain;

public enum CardCause { Fit, Wrong, Switched }

public sealed record CardRow(SizeMark Mark, string Text);

/// <summary>The status card: what it waits to tell (<paramref name="Due"/>), what it shows and until when, the size switched, and the
/// wrong sizes told this session ("Buff:110").</summary>
public sealed record CardState(CardCause? Due = null, CardCause? Now = null, TimeSpan Until = default, SizeOffer? Change = null)
{
    public ImmutableHashSet<string> Told { get; init; } = [];
    public bool Shown => Now is not null;
    /// <summary>Something to show or showing: it is stepped.</summary>
    public bool Busy => Due is not null || Now is not null;
}

/// <summary>The status card over the game (user, 2026-11-24): <see cref="ShowFor"/> after a fit, on a size newly ✗ (each value once a
/// session, so it never nags) and after a switch; never in a fight (<see cref="FightGate.MayShowCard"/>): it waits. Pure.</summary>
public static class StatusCard
{
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(8);
    static readonly GameSize[] Sizes = Enum.GetValues<GameSize>();

    public static CardState Fitted(CardState s) => s with { Due = CardCause.Fit };

    public static CardState Switched(CardState s, SizeOffer change) => s with { Due = CardCause.Switched, Change = change };

    /// <summary>The marks as they are: a new ✗ is to be told, one put right before it could be told is not.</summary>
    public static CardState Seen(CardState s, SizeMarks? marks)
    {
        if (s.Due != CardCause.Wrong && (marks is null || Array.TrueForAll(Sizes, z => marks[z].Mark != SizeMark.Wrong))) return s;   // each snapshot: no ✗, nothing built
        List<string> wrong = marks is null ? [] : [.. Sizes.Where(z => marks[z].Mark == SizeMark.Wrong).Select(z => $"{z}:{marks[z].Rival}")];
        if (s.Due == CardCause.Wrong && wrong.Count == 0) s = s with { Due = null };
        return wrong.TrueForAll(s.Told.Contains) ? s : s with { Due = s.Due ?? CardCause.Wrong, Told = s.Told.Union(wrong) };
    }

    /// <param name="may">The game is seen and no fight runs.</param>
    public static CardState Step(CardState s, bool may, TimeSpan now)
    {
        if (may && s.Due is { } due) return s with { Due = null, Now = due, Until = now + ShowFor };
        return s.Now is not null && (!may || now >= s.Until) ? s with { Now = null } : s;
    }

    public static string Title(CardState s) => s.Now switch
    {
        CardCause.Switched when s.Change is { } c => $"{GameSizes.Name(c.Size)}를 {c.Value}%로 바꿨습니다.",
        CardCause.Wrong => "게임 설정과 값이 다릅니다.",
        _ => "스킬창을 맞췄습니다.",
    };

    /// <summary>What to do about a ✗ on it; null with none.</summary>
    public static string? Hint(IReadOnlyList<CardRow> rows) => rows.Any(r => r.Mark == SizeMark.Wrong) ? "설정 → 인게임 설정에서 값을 맞추세요." : null;

    /// <param name="fit">The fit in use (<see cref="FitList.FitText"/>); null before one.</param>
    public static IReadOnlyList<CardRow> Rows(string? fit, SizeMarks? marks)
    {
        var screen = fit is null ? new CardRow(SizeMark.Unsure, "맞춘 스킬창이 없습니다.")
            : marks?.Hud is { Mark: SizeMark.Wrong } hud ? new CardRow(SizeMark.Wrong, fit + (hud.Rival is { } r ? $": 게임 화면은 HUD {r}%로 보입니다." : ": 게임과 다릅니다."))
            : new CardRow(SizeMark.Confirmed, fit);
        return marks is null ? [screen] : [screen, Row(GameSize.Buff, marks.Buff), Row(GameSize.Boss, marks.Boss)];
    }

    static CardRow Row(GameSize size, SizeState s) => new(s.Mark, $"{GameSizes.Name(size)} {s.Current}%" + s.Mark switch
    {
        SizeMark.Confirmed => "",
        SizeMark.Wrong => s.Rival is { } r ? $": 게임 화면은 {r}%로 보입니다." : ": 게임과 다릅니다.",
        _ => ": 전투에서 확인합니다.",
    });
}
