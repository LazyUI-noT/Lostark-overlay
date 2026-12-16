using System.Collections.Immutable;

namespace GaugeOverlay.Core.Domain;

/// <summary>A notice the app may show on 알림 오버레이 (notice-overlay.plan.md). Saved by name: keep the names.</summary>
public enum NoticeTopic
{
    Character, Subclass, ClassReset,
    Sizes, NoFit, FitResult,
    RaidEntered, Gate, HomeworkDone,
    Party, PartyPanel,
    Profile, Capture, Reread,
    App,
    BestRecord,   // picked by its own switch, never in the saved set (NoticeOverlaySettings.BestRecord)
}

/// <param name="AfterFight">Fight-related: kept through a fight (with 전투 중에도 표시 off) and shown at its end; else dropped.</param>
/// <param name="InFight">Shown during a fight even with 전투 중에도 표시 off (user, 2026-12-07: 게임 설정 값 다름 · 바꿈).</param>
public sealed record NoticeTopicInfo(NoticeTopic Topic, string Group, string Name, bool Default, bool AfterFight, bool InFight = false);

/// <summary>설정 → 알림 오버레이 → 표시할 알림, in page order (user, 2026-12-07).</summary>
public static class NoticeTopics
{
    public static readonly IReadOnlyList<NoticeTopicInfo> All =
    [
        new(NoticeTopic.Character, "캐릭터", "캐릭터 변경", true, false),
        new(NoticeTopic.Subclass, "캐릭터", "직업각인 변경", true, false),
        new(NoticeTopic.ClassReset, "캐릭터", "클래스가 맞지 않음", true, true),
        new(NoticeTopic.Sizes, "게임 설정", "게임 설정 값 다름 · 바꿈", true, true, InFight: true),
        new(NoticeTopic.NoFit, "게임 설정", "맞춘 스킬창 없음", true, true),
        new(NoticeTopic.FitResult, "게임 설정", "자동 맞추기 결과", true, false),
        new(NoticeTopic.RaidEntered, "레이드", "레이드 입장", true, false),
        new(NoticeTopic.Gate, "레이드", "관문 인식", true, true),
        new(NoticeTopic.HomeworkDone, "레이드", "숙제 완료", true, true),
        new(NoticeTopic.BestRecord, "레이드", "최고 DPS 기록 바뀜", true, true),
        new(NoticeTopic.Party, "파티", "파티 공유", false, false),
        new(NoticeTopic.PartyPanel, "파티", "파티 창 못 찾음", false, true),
        new(NoticeTopic.Profile, "기타", "프로필 전환", true, false),
        new(NoticeTopic.Capture, "기타", "즉시 화면 캡처", true, false),
        new(NoticeTopic.Reread, "기타", "아이콘 · 직업각인 다시 읽기", true, false),
        // Every other notice of the app (user, 2026-12-07: no Windows 알림 any more): errors, 업데이트, 단축키, 테스트 모드, results.
        new(NoticeTopic.App, "기타", "앱 알림 (오류 · 업데이트 · 단축키 · 테스트 모드)", true, true),
    ];

    /// <summary>What the saved set starts from; not <see cref="NoticeTopic.BestRecord"/>, which has its own switch.</summary>
    public static IEnumerable<NoticeTopic> Defaults => All.Where(t => t.Default && t.Topic != NoticeTopic.BestRecord).Select(t => t.Topic);

    public static NoticeTopicInfo Of(NoticeTopic topic) => All.First(t => t.Topic == topic);
}

/// <summary>One line on 알림 오버레이. <paramref name="Key"/>: a later notice with the same key replaces it (a size mismatch).
/// <paramref name="OnScreen"/>: time shown so far.</summary>
public sealed record NoticeItem(long Id, NoticeTopic Topic, string Text, bool Problem, string? Key, TimeSpan Posted, TimeSpan OnScreen, bool Held);

/// <summary>알림 오버레이's queue (user, 2026-12-07). A notice shows for 보이는 시간 of time on screen; up to <see cref="MaxShown"/> at
/// once, newest first. In a fight with 전투 중에도 표시 off, a notice shown in fights (<see cref="NoticeTopicInfo.InFight"/>) shows,
/// a fight-related or 문제 notice is held for the fight's end, the rest are dropped. One waiting off screen longer than
/// <see cref="Stale"/> is dropped. Pure.</summary>
public sealed record NoticeFeed(ImmutableList<NoticeItem> Items, long NextId, TimeSpan? LastStep)
{
    public static readonly NoticeFeed Empty = new([], 1, null);
    public const int MaxShown = 3;
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(60);
    /// <summary>A step longer than this (the app asleep, a breakpoint) counts as this much on screen.</summary>
    static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(1);
    /// <summary>The default spot (user, 2026-12-07: bottom right): the panel's right edge and bottom edge at these shares of the game
    /// view, left of the screen edge and above the menu buttons under the skill bar's right end.</summary>
    public const double DefaultRight = 0.985, DefaultBottom = 0.86;

    public bool Busy => !Items.IsEmpty;

    /// <summary>The panel's rect in <paramref name="view"/> (the game area): its top left at the saved shares, inside the view;
    /// NaN: bottom right (<see cref="DefaultRight"/>, <see cref="DefaultBottom"/>).</summary>
    public static PixelRect Place(PixelRect view, int width, int height, double left, double top)
    {
        double x = double.IsNaN(left) ? DefaultRight * view.Width - width : left * view.Width;
        double y = double.IsNaN(top) ? DefaultBottom * view.Height - height : top * view.Height;
        int l = (int)Math.Round(Math.Clamp(x, 0, Math.Max(0, view.Width - width))), t = (int)Math.Round(Math.Clamp(y, 0, Math.Max(0, view.Height - height)));
        return new PixelRect(view.X + l, view.Y + t, width, height);
    }

    /// <summary>A notice the overlay takes (<see cref="NoticeOverlaySettings.Wants"/> checked by the caller).</summary>
    /// <param name="inFight">A fight runs now (<c>FightGate.MayShowCard</c> false).</param>
    public NoticeFeed Post(NoticeTopic topic, string text, bool problem, string? key, TimeSpan now, bool inFight, NoticeOverlaySettings s)
    {
        var info = NoticeTopics.Of(topic);
        bool held = inFight && !s.InFight && !info.InFight;
        if (held && !problem && !info.AfterFight) return this;   // dropped: stale once the fight ends
        var rest = key is null ? Items : Items.RemoveAll(i => i.Key == key);
        return this with { Items = rest.Add(new(NextId, topic, text, problem, key, now, TimeSpan.Zero, held)), NextId = NextId + 1 };
    }

    /// <summary>Each tick. <paramref name="canShow"/>: the overlay may be on screen now (오버레이 표시, the game in front or
    /// 게임 창이 앞에 없어도 표시). Returns the lines on screen, newest first.</summary>
    public (NoticeFeed Next, IReadOnlyList<NoticeItem> Shown) Step(TimeSpan now, bool inFight, bool canShow, NoticeOverlaySettings s)
    {
        var step = LastStep is { } last && now > last ? (now - last < MaxStep ? now - last : MaxStep) : TimeSpan.Zero;
        bool hold = inFight && !s.InFight;
        var limit = TimeSpan.FromSeconds(s.Seconds);
        var items = Items.Select(i => i.Held && !hold ? i with { Held = false, Posted = now } : i)   // the fight ended: told now
            .Where(i => i.Held || i.OnScreen < limit && (i.OnScreen > TimeSpan.Zero || now - i.Posted < Stale)).ToImmutableList();
        var shown = canShow ? items.Where(i => !i.Held && (!hold || NoticeTopics.Of(i.Topic).InFight)).OrderByDescending(i => i.Id).Take(MaxShown).ToList() : [];
        if (step > TimeSpan.Zero && shown.Count > 0)
        {
            var ids = shown.Select(i => i.Id).ToHashSet();
            items = items.Select(i => ids.Contains(i.Id) ? i with { OnScreen = i.OnScreen + step } : i).ToImmutableList();
        }
        return (new(items, NextId, now), shown);
    }
}

/// <summary>알림 오버레이's size lines from the size marks (user, 2026-12-07). Pure.</summary>
public static class NoticeSizes
{
    public static string Key(GameSize size) => $"size:{size}";

    /// <summary>A size newly ✗ (<paramref name="told"/>: "Buff:110" already told this session, filled here). A size read right since
    /// <paramref name="before"/> (a read at the set value: <see cref="SizeState.LastAt"/> moved, no rival) clears its told keys, so a
    /// mismatch that comes back after the game was set right is told again.</summary>
    public static IReadOnlyList<(GameSize Size, string Text)> Changes(SizeMarks? before, SizeMarks? after, ISet<string> told)
    {
        if (after is null) return [];
        var wrong = new List<(GameSize, string)>();
        foreach (var size in new[] { GameSize.Hud, GameSize.Buff, GameSize.Boss })
        {
            var (was, now) = (before?[size], after[size]);
            if (now.LastAt != was?.LastAt && now.Rival is null && now.Agreed > 0)
                foreach (var key in told.Where(k => k.StartsWith($"{size}:", StringComparison.Ordinal)).ToList()) told.Remove(key);
            if (now is { Mark: SizeMark.Wrong, Rival: { } r } && told.Add($"{size}:{r}"))
                wrong.Add((size, $"{GameSizes.Name(size)} 다름: 게임 화면은 {r}%인데 앱 설정은 {now.Current}%입니다."));
        }
        return wrong;
    }
}

/// <summary>Gate-checked (관문 인식) deduplication (user, 2026-12-16): each gate is notified once and never repeated after a
/// cutscene drops and re-recognises it, until the gate changes, the player is confirmed in town / outside, or the character
/// changes. Pure.</summary>
public readonly record struct GateNotice(string? LastGate, TimeSpan? LastOutSeen, string? LastActiveChar, string? LastRosterChar)
{
    public static readonly GateNotice Empty = default;

    /// <summary>Ignores <c>null</c> (cutscene drop) and returns <c>true</c> only when <paramref name="gateId"/> is non-null and
    /// differs from <see cref="LastGate"/>.</summary>
    public (GateNotice Next, bool Notify) ObserveGate(string? gateId) =>
        gateId is null || gateId == LastGate ? (this, false) : (this with { LastGate = gateId }, true);

    /// <summary>Confirmed in town / outside via channel box or outside tabs (<see cref="RaidPresence.OutSeen"/> advanced).</summary>
    public GateNotice ObserveOutSeen(TimeSpan? outSeen) =>
        outSeen is { } t && t != LastOutSeen ? this with { LastGate = null, LastOutSeen = t } : this;

    /// <summary>Left a dungeon stay (loading screen to town, non-raid place, or confirmed outside).</summary>
    public GateNotice LeftDungeon() => this with { LastGate = null };

    /// <summary>Character changed (class/subclass profile or named roster alt): clears <see cref="LastGate"/> when changing
    /// from an already-known character to a different one.</summary>
    public GateNotice ObserveCharacter(string? activeChar, string? rosterChar)
    {
        bool changed = (LastActiveChar is not null && activeChar != LastActiveChar)
            || (LastRosterChar is not null && rosterChar != LastRosterChar);
        return new(changed ? null : LastGate, LastOutSeen, activeChar, rosterChar);
    }
}
