using System.Collections.Immutable;

namespace GaugeOverlay.Core.Domain;

public enum CardCause { Fit, Wrong, Switched, Asked, Loading }

public sealed record CardRow(SizeMark Mark, string Text);

/// <summary>The status card: what it waits to tell (<paramref name="Due"/>), what it shows and until when, the size switched, and the
/// wrong sizes told this session ("Buff:110").</summary>
public sealed record CardState(CardCause? Due = null, CardCause? Now = null, TimeSpan Until = default, SizeOffer? Change = null)
{
    /// <summary>When an ask waiting for the game (<see cref="StatusCard.Asked"/>) is dropped.</summary>
    public TimeSpan AskedUntil { get; init; }
    public ImmutableHashSet<string> Told { get; init; } = [];
    public bool Shown => Now is not null;
    /// <summary>Something to show or showing: it is stepped.</summary>
    public bool Busy => Due is not null || Now is not null;
}

/// <summary>The status card over the game (user, 2026-11-24): <see cref="ShowFor"/> after a fit, on a size newly ✗ (each value once a
/// session, so it never nags) and after a switch; never in a fight (<see cref="FightGate.MayShowCard"/>): it waits. Pure.</summary>
public static class StatusCard
{
    /// <summary>The default of 보이는 시간 (<see cref="Settings.CardSeconds"/>).</summary>
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(5);   // user, 2026-12-06 (was 8)
    static readonly GameSize[] Sizes = Enum.GetValues<GameSize>();

    public static CardState Fitted(CardState s) => s with { Due = CardCause.Fit };

    /// <summary>The automatic card shows for <paramref name="cause"/> (user, 2026-12-06: 앱 설정 오버레이's 언제 보일지): its own switch,
    /// and a loading screen or a fit stays quiet while everything is read (<paramref name="allSeen"/>) with 모두 정상이면 보이지 않기 on.
    /// An ask always shows; a ✗ or a switched size is never "all fine".</summary>
    public static bool Wants(Settings s, CardCause cause, bool allSeen) => cause switch
    {
        CardCause.Asked => true,
        CardCause.Loading => s.StatusCard && s.CardOnLoading && !(s.CardQuietWhenFine && allSeen),
        CardCause.Fit => s.StatusCard && s.CardOnFit && !(s.CardQuietWhenFine && allSeen),
        _ => s.StatusCard && s.CardOnWrong,
    };

    public static CardState Switched(CardState s, SizeOffer change) => s with { Due = CardCause.Switched, Change = change };

    /// <summary>세팅 정보 asked by the tray or its hotkey (settings-card.plan.md): shown like the others, the automatic switch on or off;
    /// dropped, not kept for later, when it may not show now (a fight, no game, 테스트 모드). A card already waiting shows instead:
    /// its sizes are already in Told, so replacing it would lose its notice for the session.</summary>
    public static CardState Asked(CardState s, bool may) => may ? s with { Due = s.Due ?? CardCause.Asked } : s;

    /// <summary>How long an ask from the tray waits for the game to come back in front: clicking the tray takes it away (user,
    /// 2026-12-06: the card never showed).</summary>
    public static readonly TimeSpan AskWait = TimeSpan.FromSeconds(15);

    /// <summary>An ask made while the game isn't in front: shown when it comes back within <see cref="AskWait"/>, else dropped.</summary>
    public static CardState AskedAway(CardState s, TimeSpan now) => s.Due is null ? s with { Due = CardCause.Asked, AskedUntil = now + AskWait } : s;

    /// <summary>Shown the whole loading screen with the automatic switch on (user, 2026-12-06), at most this long if its end is missed.</summary>
    public static readonly TimeSpan LoadingMax = TimeSpan.FromMinutes(2);

    /// <summary>A loading screen began: shown while it lasts, unless a card already shows or waits.</summary>
    public static CardState LoadingStarted(CardState s) => s.Now is not null ? s : s with { Due = s.Due ?? CardCause.Loading };

    /// <summary>The game is back: a loading card goes (one still waiting too).</summary>
    public static CardState LoadingOver(CardState s) =>
        s.Now == CardCause.Loading ? s with { Now = null } : s.Due == CardCause.Loading ? s with { Due = null } : s;

    /// <summary>The marks as they are: a new ✗ is to be told, one put right before it could be told is not.</summary>
    public static CardState Seen(CardState s, SizeMarks? marks)
    {
        if (s.Due != CardCause.Wrong && (marks is null || Array.TrueForAll(Sizes, z => marks[z].Mark != SizeMark.Wrong))) return s;   // each snapshot: no ✗, nothing built
        List<string> wrong = marks is null ? [] : [.. Sizes.Where(z => marks[z].Mark == SizeMark.Wrong).Select(z => $"{z}:{marks[z].Rival}")];
        if (s.Due == CardCause.Wrong && wrong.Count == 0) s = s with { Due = null };
        return wrong.TrueForAll(s.Told.Contains) ? s : s with { Due = s.Due ?? CardCause.Wrong, Told = s.Told.Union(wrong) };
    }

    /// <param name="may">The game is seen and no fight runs.</param>
    /// <param name="showFor">보이는 시간 (<see cref="Settings.CardSeconds"/>); null: <see cref="ShowFor"/>. A loading card ignores it.</param>
    public static CardState Step(CardState s, bool may, TimeSpan now, TimeSpan? showFor = null)
    {
        if (!may && s.Due == CardCause.Asked && s.AskedUntil > TimeSpan.Zero && now > s.AskedUntil) s = s with { Due = null, AskedUntil = default };
        if (may && s.Due is { } due) return s with { Due = null, Now = due, Until = now + (due == CardCause.Loading ? LoadingMax : showFor ?? ShowFor), AskedUntil = default };
        return s.Now is not null && (!may || now >= s.Until) ? s with { Now = null } : s;
    }

    public static string Title(CardState s) => s.Now switch
    {
        CardCause.Switched when s.Change is { } c => $"{GameSizes.Name(c.Size)}를 {c.Value}%로 바꿨습니다.",
        CardCause.Wrong => "게임 설정과 값이 다릅니다.",
        CardCause.Asked or CardCause.Loading => SettingsCard.Title,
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
