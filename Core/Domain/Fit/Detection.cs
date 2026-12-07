using System.Collections.Immutable;

namespace GaugeOverlay.Core.Domain;

/// <summary>감지 중's mark (pyosi-map.plan.md): ✓ read for certain, ? nothing found yet, ! should have read but didn't.</summary>
public enum DetectMark { Waiting, Concrete, Failed }

/// <summary>Why a reader can't read at all now (settings-card.plan.md): no fit for the skill bar, the boss debuff icons too small,
/// the 전분 open without a damage column. None: nothing blocks it (it may still be unseen, like a closed 전분).</summary>
public enum ReadBlock { None, NoFit, TooSmall, NoColumn }

/// <summary>One reader's 감지 중: its mark since <paramref name="At"/>, since when it has found without a break, since when it has
/// missed where it should read, and why it failed.</summary>
public sealed record Detection(DetectMark Mark, TimeSpan At, TimeSpan? FoundSince = null, TimeSpan? MissSince = null, string? Why = null, int Sightings = 0,
    bool Past = false,   // ✓ from an earlier time (MapMemory): the map's own marks only, never the engine's
    ReadBlock Block = ReadBlock.None,   // this step's reason it can't read (settings-card.plan.md)
    TimeSpan? LastFound = null);   // the last step it found, kept over misses: 세팅 정보's green R

/// <summary>What the engine knows each step, from reads it already makes: no capture of its own.</summary>
public sealed record DetectInputs(bool Seen, bool HasFit, bool? HudVisible, bool AnyBuff, bool GaugeRead, bool InDungeon, bool BossUp,
    bool PanelFound, bool BossHpRead, bool DungeonKnown, bool AmsuReadable, bool AmsuFound, bool JudgmentSeen, bool CharacterNamed = false,
    bool BossRowFilled = false,   // any debuff in the boss debuff row, read by 암수 or 낙인
    bool PanelSeen = false,   // the 전분 panel there (its green row) though it didn't read: covered, not closed
    bool PanelNoColumn = false,   // ...and its titles read, none of them 피해량 / 조력 피해량 / DPS (JeonbunMiss.NoColumn)
    bool PartyPanelRead = false);   // the game's 파티 창: a fresh read of my party's panel (not the copy kept while the HUD hides)

/// <summary>A picture of a reader's area plus a margin (<see cref="DetectBoard.Around"/>): kept from the moment its mark
/// turned (✓ or !), or Live. Shown once on the 감지 page, never compared as a reference (detection.md).</summary>
/// <summary>One grid line inside a 읽는 자리 box (<c>ReadingGrid</c>), in screen pixels.</summary>
public readonly record struct GridLine(int X1, int Y1, int X2, int Y2);

public sealed record DetectPicture(Image Picture, PixelRect Area, TimeSpan At, string? Id = null, DateTime? Taken = null);   // Id: the box it was taken for; Taken: the clock time, for its tag

/// <summary>Every reader's 감지 중, keyed by its 표시 map box (<see cref="FeatureMap.Boxes"/>). Pure: the engine steps it with
/// <see cref="DetectInputs"/> and puts it in the snapshot.</summary>
public static class DetectBoard
{
    /// <summary>How long a reader must keep finding before it is certain. Time, not steps: most inputs are held reads (boss HP
    /// 1.5 s, the dungeon name, buffs), so one read stays true for many steps and counting steps would trust one misread.</summary>
    public static readonly TimeSpan AgreeFor = TimeSpan.FromSeconds(1);
    /// <summary>Or this many separate sightings (found, lost, found again): short buffs like 공증 (0.2–0.4 s) never last a second.</summary>
    public const int SightingsNeeded = 2;
    /// <summary>How long a reader may miss where it should read before it turns red.</summary>
    public static readonly TimeSpan FailAfter = TimeSpan.FromSeconds(5);

    public static readonly ImmutableDictionary<string, Detection> Empty = ImmutableDictionary<string, Detection>.Empty;

    /// <summary>One step for every reader in <paramref name="on"/>; readers switched off drop out. While the game isn't seen
    /// (another app over it), marks hold.</summary>
    public static ImmutableDictionary<string, Detection> Step(ImmutableDictionary<string, Detection> board, DetectInputs i, IReadOnlySet<string> on, TimeSpan t)
    {
        var next = Empty.ToBuilder();
        foreach (var (id, seen) in Observe(i))
        {
            if (!on.Contains(id)) continue;
            var d = board.GetValueOrDefault(id) ?? new Detection(DetectMark.Waiting, t);
            next[id] = i.Seen ? Step(d, seen, t) : d;
        }
        return next.ToImmutable();
    }

    /// <summary>What each reader shows this step: found, whether it should have read, why not, and whether a miss fails at once.</summary>
    static IEnumerable<(string Id, (bool Found, bool Should, string? Why, bool AtOnce, ReadBlock Block) Seen)> Observe(DetectInputs i)
    {
        yield return ("skill", i.HasFit ? (i.HudVisible == true, false, null, false, ReadBlock.None) : (false, true, "자동 맞추기가 필요합니다.", true, ReadBlock.NoFit));
        yield return ("buff", (i.AnyBuff, false, null, false, ReadBlock.None));
        // ponytail: aden counts any number read while the HUD shows (the reader keeps its last value); a reader stuck on a
        // wrong number stays ✓. Feed a "changed lately" signal if that ever shows up.
        yield return ("aden", (i.GaugeRead && i.HudVisible == true, false, null, false, ReadBlock.None));
        yield return ("g-jeonbun", (i.PanelFound, i.InDungeon && i.BossUp, (i.PanelSeen, i.PanelNoColumn) switch
        {
            (true, true) => "전투 분석기에 피해량, 조력 피해량, DPS 칸이 하나도 없어 읽을 수 없습니다. 게임의 전투 분석기 설정에서 그중 하나를 고르세요.",
            (true, false) => "전투 분석기는 보이지만 숫자를 읽을 수 없습니다. 다른 창이 가리고 있으면 전투 분석기를 옮기세요.",
            _ => "보스와 싸우는데 전투 분석기가 안 보입니다. 게임에서 전투 분석기를 열어 두세요.",
        }, false, i.PanelSeen && i.PanelNoColumn ? ReadBlock.NoColumn : ReadBlock.None));
        yield return ("boss", (i.BossHpRead, false, null, false, ReadBlock.None));
        yield return ("dungeon", (i.DungeonKnown, false, null, false, ReadBlock.None));
        // The boss debuff row (암수 or 낙인 on): any debuff of the row's size counts, a bomb or not (user, 2026-11-17).
        yield return ("amsu", i.AmsuReadable ? (i.AmsuFound || i.BossRowFilled, false, null, false, ReadBlock.None)
            : (false, true, "보스 디버프 아이콘이 너무 작아 읽을 수 없습니다. 게임의 타겟 UI 버프 크기를 키우세요.", true, ReadBlock.TooSmall));
        yield return ("judg", (i.JudgmentSeen, false, null, false, ReadBlock.None));
        yield return ("char", (i.CharacterNamed, false, null, false, ReadBlock.None));   // only while the ESC menu is open: ✓ then stays
        // Solo play has no 파티 창, so a miss never fails: ? until a party's panel reads.
        yield return ("partypanel", (i.PartyPanelRead, false, null, false, ReadBlock.None));
    }

    static Detection Step(Detection d, (bool Found, bool Should, string? Why, bool AtOnce, ReadBlock Block) o, TimeSpan t) =>
        Mark(d, o, t) with { Block = o.Block, LastFound = o.Found ? t : d.LastFound };

    static Detection Mark(Detection d, (bool Found, bool Should, string? Why, bool AtOnce, ReadBlock Block) o, TimeSpan t)
    {
        if (o.Found)
        {
            var foundSince = d.FoundSince ?? t;
            int sightings = d.FoundSince is null ? d.Sightings + 1 : d.Sightings;
            var mark = t - foundSince >= AgreeFor || sightings >= SightingsNeeded || d.Mark == DetectMark.Concrete ? DetectMark.Concrete : DetectMark.Waiting;
            return d with { Mark = mark, At = mark != d.Mark ? t : d.At, FoundSince = foundSince, MissSince = null, Why = null, Sightings = sightings };
        }
        if (!o.Should)   // nothing to read here: ✓ stays, ! goes back to ? (it no longer should read)
            return d.Mark == DetectMark.Failed ? new Detection(DetectMark.Waiting, t) : d with { FoundSince = null, MissSince = null };
        var since = d.MissSince ?? t;
        bool fail = o.AtOnce || t - since >= FailAfter;
        return fail && d.Mark != DetectMark.Failed ? d with { Mark = DetectMark.Failed, At = t, FoundSince = null, MissSince = since, Why = o.Why }
            : d with { FoundSince = null, MissSince = since, Why = d.Mark == DetectMark.Failed ? o.Why : d.Why };   // a red one's why follows (전분 covered later)
    }

    /// <summary>세팅 정보's green R lasts <see cref="SettingsCard.SeenFor"/>: a reader still finding is published this often, not every step.</summary>
    public static readonly TimeSpan FoundEvery = TimeSpan.FromSeconds(2);

    /// <summary>Whether a reader's <see cref="Detection.LastFound"/> moved on <see cref="FoundEvery"/> since it was last published
    /// (<paramref name="sent"/>), and the published times with this step's taken in.</summary>
    public static (bool Due, ImmutableDictionary<string, TimeSpan> Sent) Republish(ImmutableDictionary<string, TimeSpan> sent, IReadOnlyDictionary<string, Detection> board)
    {
        var moved = board.Where(kv => kv.Value.LastFound is { } at && (!sent.TryGetValue(kv.Key, out var was) || at - was >= FoundEvery))
            .Select(kv => (kv.Key, kv.Value.LastFound!.Value)).ToList();
        return moved.Count == 0 ? (false, sent) : (true, sent.SetItems(moved.Select(m => KeyValuePair.Create(m.Key, m.Value))));
    }

    /// <summary>The margin round a reader's area in its pictures: a quarter of its size, at least <see cref="MinMargin"/> px.</summary>
    public const int MinMargin = 16;

    /// <summary><paramref name="area"/> grown by its margin, kept inside the game area; null when nothing of it is.</summary>
    public static PixelRect? Around(PixelRect area, Viewport vp)
    {
        int mx = Math.Max(MinMargin, area.Width / 4), my = Math.Max(MinMargin, area.Height / 4);
        return new PixelRect(area.X - mx, area.Y - my, area.Width + 2 * mx, area.Height + 2 * my).Intersect(new PixelRect(vp.X, vp.Y, vp.Width, vp.Height));
    }

    /// <summary>The readers whose picture to keep this step: their mark just turned ✓ or !.</summary>
    public static IEnumerable<string> Moments(IReadOnlyDictionary<string, Detection> before, IReadOnlyDictionary<string, Detection> after) =>
        after.Where(kv => kv.Value.Mark != DetectMark.Waiting && before.GetValueOrDefault(kv.Key)?.Mark != kv.Value.Mark).Select(kv => kv.Key);

    /// <summary>The map's lights on <paramref name="id"/>'s lines: from ✓ on, also with nothing to read now or 설정 in front of the game (user, 2026-11-06).</summary>
    public static bool Flowing(IReadOnlyDictionary<string, Detection> board, string id) => board.GetValueOrDefault(id)?.Mark == DetectMark.Concrete;

    /// <summary>The boxes whose kept picture no longer shows where they read (moved by 위치 조정, a size setting): each gets one new
    /// picture (detect-pictures.plan.md). A box with no area now, or one off the game area (nothing to take), is left alone.</summary>
    public static IReadOnlyList<string> Stale(IReadOnlyDictionary<string, DetectPicture> pictures, IReadOnlyDictionary<string, PixelRect> areas, Viewport vp) =>
        [.. pictures.Where(kv => areas.TryGetValue(kv.Key, out var area) && Around(area, vp) is { } now && now != kv.Value.Area).Select(kv => kv.Key)];

    /// <summary>The ✓ boxes among <see cref="Stale"/> that get a new picture. A ! box keeps the picture of what failed, tagged
    /// 옮기기 전 (<see cref="Tag"/>), until its mark changes and takes a new moment.</summary>
    public static IReadOnlyList<string> Retakes(IReadOnlyDictionary<string, DetectPicture> pictures, IReadOnlyDictionary<string, PixelRect> areas, Viewport vp,
        IReadOnlyDictionary<string, Detection> board) =>
        [.. Stale(pictures, areas, vp).Where(id => board.GetValueOrDefault(id)?.Mark == DetectMark.Concrete)];

    /// <summary>The text after a box's title on 화면 인식 설정: its mark and what its picture is (Live, 일시정지, the time of the
    /// kept moment, 옮기기 전 when the box moved since, or 다시 찍는 중 after a move). Off: (꺼짐); ?: no picture.</summary>
    public static string Tag(Detection? d, DateTime? taken, bool retaking, bool live, bool paused, bool moved = false)
    {
        if (d is null) return " (꺼짐)";
        if (d.Mark == DetectMark.Waiting) return " ?";
        string mark = d.Mark == DetectMark.Concrete ? " ✓" : " !";
        if (live) return mark + (paused ? " · 일시정지" : " · Live");
        if (taken is { } at) return $"{mark} {at.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}{(moved ? " · 옮기기 전" : "")}";
        return retaking ? mark + " · 다시 찍는 중" : mark;
    }
}
