using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>A read's R on 세팅 정보: seen working lately (filled green), not seen yet (outlined yellow), can't read (white with a red slash).</summary>
public enum ReadMark { Seen, NotYet, Blocked }

/// <summary>One read on 세팅 정보: its R, whether it is on (✓), on but its window hidden (표시 안 함), and the fix for a red R.</summary>
public sealed record ReadRow(string Name, ReadMark Mark, bool On, bool Hidden, string? Fix);

/// <summary>What the engine and the class know that the settings don't: which rows the class has, which reads it wants, and
/// whether the boss row's seconds are read at today's sizes (<see cref="Amsu.Timed(Viewport, int)"/>, <see cref="BrandWatch.Timed(Viewport, int)"/>).</summary>
public sealed record CardFacts(bool HasGauge, bool HasJudgment, bool PartyPanelWanted, bool AmsuTimed, bool BrandTimed);

/// <summary>What 세팅 정보 shows: the character line, the event's title, the game sizes, the reads and every fix line once.</summary>
public sealed record CardView(string Who, string Title, IReadOnlyList<CardRow> Sizes, IReadOnlyList<ReadRow> Reads)
{
    /// <summary>The size rows' hint, then each read's fix once.</summary>
    public IReadOnlyList<string> Fixes => [.. new[] { StatusCard.Hint(Sizes) }.OfType<string>().Concat(SettingsCard.Fixes(Reads))];

    public bool Same(CardView? o) => o is not null && o.Who == Who && o.Title == Title && o.Sizes.SequenceEqual(Sizes) && o.Reads.SequenceEqual(Reads);
}

/// <summary>The fix line under a red R, one per cause. A wrong size has none here: the size rows' <see cref="StatusCard.Hint"/> tells it.</summary>
public static class CardFixes
{
    public const string NoFit = "자동 맞추기로 스킬창을 맞추세요.";
    public const string TooSmall = "보스 디버프 아이콘이 작아 읽지 못합니다. 게임에서 타겟 UI 버프 크기를 키우세요.";
    public const string AmsuUntimed = "암수 남은 시간은 타겟 UI 버프 크기를 키우면 읽습니다.";
    public const string BrandUntimed = "낙인 남은 시간은 타겟 UI 버프 크기를 더 키우면 읽습니다.";
    public const string NoColumn = "전분에 피해량, 조력 피해량, DPS 칸이 없습니다. 게임의 전투 분석기 설정에서 하나를 고르세요.";
    public const string MeterMissing = "보스와 싸울 때 전분을 열어 두세요.";
}

/// <summary>세팅 정보 (settings-card.plan.md, was 상태 카드): the character played, the game sizes (<see cref="StatusCard.Rows"/>) and one row
/// per read: its R from the 감지 board (<see cref="DetectBoard"/>), its ✓ from the settings, 표시 안 함 when its window is hidden. Pure.</summary>
public static class SettingsCard
{
    public const string Title = "앱 설정 오버레이";   // was 세팅 정보 (user, 2026-12-06)
    public const string Unknown = "캐릭터 불명";
    /// <summary>A read found this recently is green.</summary>
    public static readonly TimeSpan SeenFor = TimeSpan.FromSeconds(10);
    /// <summary>A 전분 found this recently is open: above <see cref="DetectBoard.FoundEvery"/>, the most a still-open one's
    /// LastFound can lag in a snapshot, so the card doesn't come up between two republishes.</summary>
    public static readonly TimeSpan JeonbunShownFor = DetectBoard.FoundEvery + TimeSpan.FromSeconds(1.5);

    /// <summary>The top line: the character's name and its 클래스 · 직업각인; <see cref="Unknown"/> when neither is known.</summary>
    public static string Who(Settings s, string? name)
    {
        string? cls = s.ActiveCharacter is { } k && s.Characters.TryGetValue(k, out var c) && c.Class.Length > 0
            ? c.Subclass.Length > 0 ? $"{c.Class} · {c.Subclass}" : c.Class : null;
        string[] parts = [.. new[] { name, cls }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!)];
        return parts.Length == 0 ? Unknown : string.Join(" · ", parts);
    }

    /// <param name="MapId">Its box on the 표시 map, for which size ✗ turns it red (<see cref="FeatureMap.Edges"/>).</param>
    /// <param name="MapLabel">Only the map's lines with this label (낙인 rides the buff box's line from 타겟 UI).</param>
    sealed record Spec(string Name, string BoardId, string MapId, Func<Settings, CardFacts, bool> On, Func<Settings, bool> Hidden,
        Func<CardFacts, bool>? Has = null, Func<CardFacts, string?>? Untimed = null, string? MapLabel = null);

    static readonly Spec[] Specs =
    [
        new("스킬창", "skill", "skill", (s, _) => s.Overlay.SkillRead, s => FeatureMap.State(s, "skillview") == BoxState.Hidden),
        new("버프", "buff", "buff", (s, _) => TrayToggles.Reads(s, OverlayPart.Buffs), s => FeatureMap.State(s, "buff") == BoxState.Hidden),
        new("아덴 게이지", "aden", "aden", (s, _) => TrayToggles.Reads(s, OverlayPart.Gauge), s => FeatureMap.State(s, "aden") == BoxState.Hidden, f => f.HasGauge),
        new("단심", "judg", "judg", (s, _) => s.Judgment.On(s.ActiveCharacter), s => TrayToggles.State(s, OverlayPart.Judgment) == BoxState.Hidden, f => f.HasJudgment),
        new("전분", "g-jeonbun", "g-jeonbun", (s, _) => s.Meter.On, s => FeatureMap.State(s, "meter") == BoxState.Hidden),
        new("보스 HP", "boss", "boss", (s, _) => s.Raids.BossHpRead, s => !s.Raids.BossHpEasy),
        new("콘텐츠", "dungeon", "dungeon", (s, _) => s.Meter.On, _ => false),
        new("암수", "amsu", "amsu", (s, _) => s.Amsu.On, s => TrayToggles.State(s, OverlayPart.Amsu) == BoxState.Hidden,
            Untimed: f => f.AmsuTimed ? null : CardFixes.AmsuUntimed),
        new("낙인", "amsu", "buff", (s, _) => MeterSettings.BrandRead(s), s => !ClassProfiles.BuffShown(s, BuffKind.낙인),
            Untimed: f => f.BrandTimed ? null : CardFixes.BrandUntimed, MapLabel: "낙인"),
        new("파티 창", "partypanel", "partypanel", (_, f) => f.PartyPanelWanted, _ => false),
        // 캐릭터 이름 is not on the card (user, 2026-12-06): it reads only while the game menu is open, so after every character
        // change it was not ✓, 모두 정상이면 보이지 않기 never held and the card showed at each change.
    ];

    /// <summary>The size each map frame stands for.</summary>
    static readonly (GameSize Size, string Frame)[] Frames = [(GameSize.Hud, "g-hud"), (GameSize.Buff, "g-buff"), (GameSize.Boss, "g-debuff")];

    /// <summary>Every read the class has, in the card's order. A read that is off is never red: its R is green when the engine reads it
    /// anyway (보스 HP for the meter, user 2026-12-06), else outlined.</summary>
    /// <param name="sizes">The game sizes' marks; null before they are known (nothing turns red by size).</param>
    /// <param name="remembered">Reads seen before under the same fit and sizes (<see cref="CardMemory"/>): green too.</param>
    public static IReadOnlyList<ReadRow> Reads(Settings s, IReadOnlyDictionary<string, Detection> board, SizeMarks? sizes, CardFacts facts, TimeSpan now,
        IReadOnlySet<string>? remembered = null) =>
        [.. Specs.Where(p => p.Has?.Invoke(facts) ?? true).Select(p => Row(p, s, board.GetValueOrDefault(p.BoardId), sizes, facts, now, remembered))];

    static ReadRow Row(Spec p, Settings s, Detection? d, SizeMarks? sizes, CardFacts facts, TimeSpan now, IReadOnlySet<string>? remembered)
    {
        bool on = p.On(s, facts);
        bool seen = d?.LastFound is { } at && now - at <= SeenFor || remembered?.Contains(p.BoardId) == true;
        var (blocked, fix) = on ? Blocked(p, d, sizes, facts) : (false, null);
        var mark = blocked ? ReadMark.Blocked : seen ? ReadMark.Seen : ReadMark.NotYet;
        return new ReadRow(p.Name, mark, on, on && p.Hidden(s), fix);
    }

    /// <summary>Why it can't read, first cause first: the reader's own block, a wrong size on its map line, its seconds unread.</summary>
    static (bool, string?) Blocked(Spec p, Detection? d, SizeMarks? sizes, CardFacts facts)
    {
        switch (d?.Block)
        {
            case ReadBlock.NoFit: return (true, CardFixes.NoFit);
            case ReadBlock.TooSmall: return (true, CardFixes.TooSmall);
            case ReadBlock.NoColumn: return (true, CardFixes.NoColumn);
        }
        if (sizes is not null && Frames.Any(f => sizes[f.Size].Mark == SizeMark.Wrong && FeatureMap.Edges.Any(e =>
                e.From == f.Frame && e.To == p.MapId && e.Label == p.MapLabel)))
            return (true, null);
        if (p.Untimed?.Invoke(facts) is { } untimed) return (true, untimed);
        return d?.Mark == DetectMark.Failed && p.BoardId == "g-jeonbun" ? (true, CardFixes.MeterMissing) : (false, null);
    }

    /// <summary>Where the card sits (user, 2026-12-06): on the 전분's spot, <paramref name="panel"/> when found or saved, else
    /// <see cref="Geometry.UsualPanel"/>; its bottom right on the spot's, kept inside <paramref name="view"/>. Follows the resolution and
    /// the ratio through the view; HUD and the in-game sizes don't move the 전분.</summary>
    /// <param name="seen">The reads see the card (Desktop Duplication with 방송·캡처에서 숨김 off): it goes off the 전분's spot,
    /// above it, or to its left when there is no room above.</param>
    /// <param name="left">The user's spot on 정보 캔버스 (<see cref="Settings.CardLeft"/>, a share of the view; NaN: the 전분's).</param>
    public static PixelRect Place(PixelRect view, int width, int height, PixelRect? panel, double left = double.NaN, double top = double.NaN, bool seen = false)
    {
        var spot = panel ?? Geometry.UsualPanel(new Viewport(view.X, view.Y, view.Width, view.Height));
        double wantX = double.IsFinite(left) ? view.X + left * view.Width : spot.Right - width;
        double wantY = double.IsFinite(top) ? view.Y + top * view.Height : spot.Bottom - height;
        int x = Math.Clamp((int)Math.Round(wantX), view.X, Math.Max(view.X, view.Right - width));
        int y = Math.Clamp((int)Math.Round(wantY), view.Y, Math.Max(view.Y, view.Bottom - height));
        if (seen && x < spot.Right && spot.X < x + width && y < spot.Bottom && spot.Y < y + height)
        {
            int gap = Math.Max(1, (int)Math.Round(8 * view.Height / 1080.0));
            if (spot.Y - gap - height >= view.Y) y = spot.Y - gap - height;
            else x = Math.Max(view.X, spot.X - gap - width);
        }
        return new PixelRect(x, y, width, height);
    }

    /// <summary>A saved share back in 0–1; anything else (a hand edit, NaN) is "not placed".</summary>
    public static double Share(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : double.NaN;

    /// <summary>The card hides (user, 2026-12-06): the 전분 showed up where it sits, or, with the 전분 read off (nothing sees it), a
    /// fight runs, when it would normally show. With the read on, a fight alone is <see cref="FightGate.MayShowCard"/>'s.</summary>
    /// <param name="bossSeen">A boss HP bar showed up: taken as being in a dungeon, like the 전분 (user, 2026-12-06).</param>
    public static bool Yields(bool jeonbunSeen, bool bossSeen, bool fightRunning, bool meterOn) => jeonbunSeen || bossSeen || (!meterOn && fightRunning);

    /// <summary>Every read that is on is green and no size is ✗: a loading screen doesn't show the card (user, 2026-12-06). Asking still does.</summary>
    public static bool AllSeen(CardView v) =>
        v.Reads.Where(r => r.On).All(r => r.Mark == ReadMark.Seen) && v.Sizes.All(r => r.Mark != SizeMark.Wrong);

    /// <summary>The fix lines under the rows, each cause once.</summary>
    public static IReadOnlyList<string> Fixes(IReadOnlyList<ReadRow> rows) => [.. rows.Select(r => r.Fix).OfType<string>().Distinct()];
}
