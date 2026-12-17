using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>How long an alert glows: <see cref="RaidSettings.GlowSeconds"/> seconds, or until the count is
/// <see cref="RaidSettings.GlowBars"/> bars past it.</summary>
public enum GlowUntil { Seconds, Bars }

/// <summary>One gate's row in the 레이드 table.</summary>
public sealed class GateSettings
{
    /// <summary>Old (to 0.22): 줄 수 창 on for this gate. No longer read: the main <see cref="RaidSettings.CountEnabled"/>
    /// switch turns the window on for every gate. Still written, so an older version reads the same file.</summary>
    public bool CountWindow { get; set; }
    /// <summary>자동: the 줄 수 창 shows only while this gate's boss is recognised (or picked by hand).</summary>
    public bool CountAuto { get; set; } = true;
    /// <summary>The counts the window glows at; null = the gate's defaults (Profiles/raids.json). An emptied list is kept empty.</summary>
    public List<int>? Alerts { get; set; }
    /// <summary>Old (0.13–0.16.0): this gate's debuff window. No longer read; kept so an older file loads.</summary>
    public bool DebuffWindow { get; set; }
    /// <summary>Old (0.13–0.16.0): with <see cref="DebuffWindow"/>, auto (true) or always (false). No longer read.</summary>
    public bool DebuffAuto { get; set; } = true;
    /// <summary>This gate's ± bars, used when <see cref="RaidSettings.OffsetPerGate"/> is on.</summary>
    public int Offset { get; set; }
    /// <summary>HP 변경 감지: max HP learned per difficulty (<see cref="HpChange"/>), used instead of raids.json's.</summary>
    public Dictionary<string, LearnedHp>? LearnedHp { get; set; }
    /// <summary>The user's own 단계 for a line (구간 비교), by line key ("240", "place:명멸의 땅", <see cref="GatePhase.Key"/>); only lines that differ from raids.json. A game fact, one for all profiles.</summary>
    public Dictionary<string, int>? Tiers { get; set; }
    /// <summary>The user's changes to lines (moved, added, off the timeline, memo), by line key (<see cref="GateLines"/>). An older
    /// version doesn't know it and drops it when it saves; it reads <see cref="Alerts"/> and <see cref="Tiers"/> as before.</summary>
    public Dictionary<string, GateLineEdit>? LineEdits { get; set; }
    /// <summary>HP 변경 감지: first values seen in one raid, waiting for a later raid to read them again (<see cref="HpChange.Keep"/>).</summary>
    public Dictionary<string, PendingHp>? PendingHp { get; set; }
}

/// <summary>설정 → 레이드 (spec § B): boss recognition (자동, or a gate picked by hand), the gates' rows, the alert offset and
/// glow, and the 줄 수 창's look and place (NaN = next to the overlay until first placed).</summary>
public sealed class RaidSettings : IWindowPlace
{
    /// <summary>The Mordum gate's id.</summary>
    public const string MordumGate = "act3-g3";
    public const int MaxGlowSeconds = 600, MaxGlowBars = 200, MaxOffset = 999;

    /// <summary>자동 인식: the boss name above the HP bar picks the gate; off = <see cref="ManualGate"/>.</summary>
    public bool Auto { get; set; } = true;
    public string? ManualGate { get; set; }
    /// <summary>줄 수 읽기 for every raid, one for all (scope-list.plan.md 2d): on reads the bar count (X 494) at every gate (no
    /// per-gate switch), off stops it and hides the 줄 수 창. The 디버프 창 doesn't follow it. An older file: on where any profile had
    /// <see cref="CountEnabled"/> on (Data.SettingsStore.ShareReads).</summary>
    public bool CountRead { get; set; } = true;
    /// <summary>줄 수 창 표시, one per profile (<see cref="RaidShow"/>): off hides the window and keeps the read. Before 2d it was the
    /// read and the window in one, so an older version still reads it as both.</summary>
    public bool CountEnabled { get; set; } = true;
    public Dictionary<string, GateSettings> Gates { get; set; } = [];
    /// <summary>디버프 창 자동, for every raid (user, 2026-11-03: no per-gate switch): a raid's debuff window shows while its gate
    /// is recognised (or picked by hand). A raid turned on in the tray (<see cref="DebuffSettings.Raid"/>) shows in any dungeon
    /// and wins over this.</summary>
    public bool DebuffsAuto { get; set; } = true;
    /// <summary>Kept so an older version doesn't migrate again (the 0.16.1 debuff table move).</summary>
    public bool DebuffsMigrated { get; set; } = true;
    /// <summary>± bars added to every alert ("전 관문 공통"); per gate when <see cref="OffsetPerGate"/>. Target 750, +5 → 755.</summary>
    public int Offset { get; set; }
    public bool OffsetPerGate { get; set; }
    /// <summary>Old (to 0.19.0-beta.1) per-raid 대난투 체력 (ShadowHp): the raids (RaidGate.Raid) it was off for. Still written
    /// (every 대난투 raid when <see cref="ShadowHp"/> is off, none when on) so an older version reads the same meaning.</summary>
    public List<string> ShadowHpOff { get; set; } = [];
    /// <summary>대난투 체력 for every raid with 대난투, all or none (user, 2026-11-08). Null: a file from before it, read
    /// from <see cref="ShadowHpOff"/>.</summary>
    public bool? ShadowHp { get; set; }
    public bool ShadowHpOn(string raid) => ShadowHp ?? !ShadowHpOff.Contains(raid);

    static List<string> ShadowRaids(IEnumerable<RaidGate> gates) => [.. gates.Where(g => g.IsShadow).Select(g => g.Raid).Distinct()];

    /// <summary>The one switch as 설정 shows it: unmigrated, on when any 대난투 raid's own switch was on.</summary>
    public bool ShadowHpAll(IEnumerable<RaidGate> gates) =>
        ShadowHp ?? (ShadowRaids(gates) is var raids && !(raids.Count > 0 && raids.All(ShadowHpOff.Contains)));

    public void SetShadowHp(bool on, IEnumerable<RaidGate> gates) => (ShadowHp, ShadowHpOff) = (on, on ? [] : ShadowRaids(gates));

    /// <summary>보스 체력 간소화 (was 쉽게 보기): the boss's HP (and shield) in 조 · 억 beside its name, in every raid (user, 2026-11-05).</summary>
    public bool BossHpEasy { get; set; } = true;
    /// <summary>보스 체력 간소화 and 대난투 체력 불투명도 (user, 2026-12-17), one per profile (<see cref="ProfileShows"/>); 1 in an older file.</summary>
    public double BossHpOpacity { get; set; } = 1.0;
    public double ShadowHpOpacity { get; set; } = 1.0;
    /// <summary>보스 체력 읽기: the boss bar's text read for 쉽게 보기 and 그림자 기믹 체력 with the DPS 미터기 off (<see cref="BossHpPlan"/>).</summary>
    public bool BossHpRead { get; set; } = true;
    public bool Glow { get; set; } = true;
    /// <summary>빛날 때만 표시: the 줄 수 창 draws nothing unless it is glowing (needs <see cref="Glow"/>).</summary>
    public bool OnlyWhenGlowing { get; set; } = true;
    public GlowUntil GlowUntil { get; set; } = GlowUntil.Seconds;
    public int GlowSeconds { get; set; } = 20;
    public int GlowBars { get; set; } = 5;
    public string Background { get; set; } = "#CC101418";
    public double Opacity { get; set; } = 1.0;
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    public double Width { get; set; } = 0.91;
    public double Height { get; set; } = 1.08;
    /// <summary>Kept so an older version doesn't migrate again (the old debuff switch's move).</summary>
    public bool Migrated { get; set; } = true;
    /// <summary><see cref="Data.PhaseLinesMigration"/> has run: <see cref="GateSettings.Tiers"/> is spent.</summary>
    public bool LinesMoved { get; set; }

    /// <summary>Gate <paramref name="id"/>'s row, added with everything off the first time.</summary>
    public GateSettings Gate(string id)
    {
        if (!Gates.TryGetValue(id, out var g)) Gates[id] = g = new();
        return g;
    }

    /// <summary>A deep copy, for the engine's thread (설정 edits this one on the UI thread).</summary>
    public RaidSettings Clone() =>
        System.Text.Json.JsonSerializer.Deserialize<RaidSettings>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this, SettingsStore.Json), SettingsStore.Json)!;

    /// <summary>The 줄 수 창 is on (the window exists; what it shows waits for recognition).</summary>
    public bool CountShown() => CountRead && CountEnabled;
    /// <summary>Gate <paramref name="id"/>'s count is read, with the main switch (whether or not the window shows).</summary>
    public bool CountOn(string id) => CountRead;

    /// <summary>The status to publish: null under 빛날 때만 표시 while it isn't glowing (the count tracking goes on).
    /// With 빛나기 off nothing glows, so the option (greyed out in 설정, its value kept) hides nothing.</summary>
    public RaidStatus? Shown(RaidStatus? status) => OnlyWhenGlowing && Glow && status is { Glow: false } ? null : status;
    /// <summary>The 디버프 창 may show: 자동 or a raid picked in the tray (what it shows waits for a dungeon).</summary>
    public bool DebuffShown(DebuffSettings debuffs) => DebuffsAuto || debuffs.Raid != Raid.없음;

    public int OffsetOf(string id) => OffsetPerGate ? (Gates.TryGetValue(id, out var g) ? g.Offset : 0) : Offset;

    /// <summary>The counts <paramref name="gate"/>'s window glows at: the user's list once edited, else the shipped defaults.</summary>
    public IReadOnlyList<int> AlertsOf(RaidGate gate) =>
        Gates.TryGetValue(gate.Id, out var g) && g.Alerts is { } own ? own : gate.Alerts;

    /// <summary>Load-time repairs (SettingsStore.Normalize): hand-edited numbers clamped.</summary>
    internal void Normalize()
    {
        Gates ??= [];
        foreach (var (key, g) in Gates.ToList())
            if (g is null) Gates.Remove(key);
            else
            {
                g.Tiers = g.Tiers is null ? null : g.Tiers.Where(t => !string.IsNullOrEmpty(t.Key)).ToDictionary(t => t.Key, t => Math.Clamp(t.Value, GateLines.MinTier, GateLines.MaxTier)) is { Count: > 0 } ok ? ok : null;
                g.LineEdits = GateLines.Repair(g.LineEdits);
                g.Alerts = g.Alerts is null ? null : [.. g.Alerts.Where(a => a is > 0 and < 100_000).Distinct().OrderDescending()];
            }
        (GlowSeconds, GlowBars) = (Math.Clamp(GlowSeconds, 1, MaxGlowSeconds), Math.Clamp(GlowBars, 1, MaxGlowBars));
        Offset = Math.Clamp(Offset, -MaxOffset, MaxOffset);
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, 0.1, 1) : 1;
        (BossHpOpacity, ShadowHpOpacity) = (Settings.ClampOpacity(BossHpOpacity), Settings.ClampOpacity(ShadowHpOpacity));
    }
}
