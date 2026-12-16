using System.Globalization;
using System.Text.Json.Serialization;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A line's kind (user, 2026-12-11), about the map: A 맵 변화, B 컷신, C 기믹 only, 없음 nothing happens there.</summary>
public enum LineKind { 없음, A, B, C }

/// <summary>One shipped line of a gate (raids.json "phases"). <paramref name="Line"/>: the bar count it is crossed at, null for a
/// place-only line (종막 2-1 → 명멸의 땅, HP not related). <paramref name="Tier"/>: the default 단계, 1 form change, 2 pattern
/// upgrade (<paramref name="Terrain"/>: the arena changes instead), 3 no change, 4 event; T0 (a fresh bar) is never a line.
/// <paramref name="Flash"/>: the 줄 수 창 glows at it by default. <paramref name="Place"/>: an A line's target place
/// (4막 1관 240 → 욕망의 시험장).</summary>
public sealed record GatePhase(int? Line, LineKind Kind, int Tier, bool Terrain = false, bool Flash = true, string? Place = null)
{
    /// <summary>The key a tier override is saved under: "240", or "place:명멸의 땅" for a place-only line.</summary>
    public string Key => Line is { } l ? l.ToString(System.Globalization.CultureInfo.InvariantCulture) : "place:" + Place;
}

/// <summary>The user's own changes to one line, saved under its key (<see cref="GateSettings.LineEdits"/>). <paramref name="Line"/>:
/// the number it was moved to, or an own line's number. <paramref name="Timeline"/>: its 타임라인 switch, null for the default
/// (<see cref="GateLines.SplitsByDefault"/>). 알림 is in <see cref="GateSettings.Alerts"/>, where older versions read it.</summary>
public sealed class GateLineEdit
{
    public int? Line { get; set; }
    public bool? Timeline { get; set; }
    /// <summary>A build before <see cref="Timeline"/> saved the switch only as off; read, never written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), JsonInclude]
    public bool? TimelineOff { get => null; set { if (value == true) Timeline = false; } }
    public string? Memo { get; set; }
    /// <summary>A line moved for the fight on screen only (<see cref="LineTrial"/>): it cuts at the line itself. Never saved.</summary>
    [JsonIgnore] public bool AtLine { get; set; }
}

/// <summary>A gate's line as the user sees it: the shipped facts with the user's changes applied. <paramref name="Line"/>: its number
/// now, null for a place-only line. <paramref name="ShippedLine"/>: the number it shipped at, null for a place-only or an own line.
/// <paramref name="Flash"/>: 알림. <paramref name="Timeline"/>: it splits the fight there; off, it is only marked. <paramref name="Own"/>: the
/// user's line, not a shipped one. <paramref name="Edited"/>: something differs from what shipped.</summary>
public sealed record GateLine(string Key, int? Line, LineKind Kind, int Tier, int ShippedTier, bool Terrain, bool Flash, string? Place,
    int? ShippedLine, bool Timeline, string? Memo, bool Own, bool Edited)
{
    public bool TierEdited => Tier != ShippedTier;
    /// <summary>The cut is where the bar crosses the line, not at the place change an A line waits for (<see cref="LineTrial"/>).</summary>
    public bool AtLine { get; init; }
}

/// <summary>Why a change to a line was not made. <see cref="Taken"/>: another line has that number. <see cref="OutOfRange"/>: the
/// number is off the bar (1 to <see cref="GateLines.MaxLine"/>). <see cref="PlaceOnly"/>: the line has no number.
/// <see cref="Shipped"/>: only the user's own lines are deleted. <see cref="Own"/>: an own line has nothing to reset to.</summary>
public enum LineRefusal { Unknown, Taken, OutOfRange, PlaceOnly, Shipped, Own }

/// <summary>A gate's one list of lines (user, 2026-12-13): each has a 줄 수, 종류, 단계 (internal: it only sets the 타임라인
/// default, user 2026-12-14), 알림 (the 줄 수 창 glows there,
/// <see cref="RaidSettings.AlertsOf"/>), 타임라인 (구간 비교 splits there) and a memo. One for all profiles. A shipped line is
/// keyed by what it shipped as, so a move keeps the key; an own line is "own:…". The edits are pure changes to
/// <see cref="RaidSettings"/> and return why they refused, or null. A number in the alert list that no line holds (an older file or
/// version) is an own line off the timeline.</summary>
public static class GateLines
{
    public const int MinTier = 1, MaxTier = 4, OwnTier = 3, MemoLength = 30;
    const int MaxNumber = 99_999;
    const string OwnPrefix = "own:";

    public static LineKind KindOf(string? kind) => kind?.Trim().ToUpperInvariant() switch { "A" => LineKind.A, "B" => LineKind.B, "C" => LineKind.C, _ => LineKind.없음 };

    /// <summary>T1 to T3 split unless the user says otherwise; a T4 line (an event) does not.</summary>
    public static bool SplitsByDefault(int tier) => tier != MaxTier;

    /// <summary>The top of the gate's bar: 100 % where the HP shows ??? (종막 2-3), else its lines at full HP.</summary>
    public static int MaxLine(RaidGate gate) => gate.Hidden ? 100 : gate.Lines ?? MaxNumber;

    /// <summary>The shipped lines in file order, then the user's own from high to low.</summary>
    public static IReadOnlyList<GateLine> Of(RaidGate gate, RaidSettings raids)
    {
        var alerts = raids.AlertsOf(gate);
        var g = raids.Gates.GetValueOrDefault(gate.Id);
        var shipped = new List<GateLine>();
        foreach (var p in gate.Phases)
        {
            var edit = g?.LineEdits?.GetValueOrDefault(p.Key);
            int? at = p.Line is null ? null : edit?.Line ?? p.Line;
            bool flash = at is { } n && alerts.Contains(n), timeline = edit?.Timeline ?? SplitsByDefault(p.Tier);
            bool edited = at != p.Line || timeline != SplitsByDefault(p.Tier) || edit?.Memo is not null || flash != (p.Line is not null && p.Flash);
            shipped.Add(new(p.Key, at, p.Kind, p.Tier, p.Tier, p.Terrain && p.Tier == 2, flash, p.Place, p.Line, timeline, edit?.Memo, false, edited) { AtLine = edit?.AtLine == true });
        }

        GateLine OwnLine(string key, int n, bool timeline, string? memo) =>
            new(key, n, LineKind.없음, OwnTier, OwnTier, false, alerts.Contains(n), null, null, timeline, memo, true, true);
        var added = new List<GateLine>();
        foreach (var (key, edit) in g?.LineEdits ?? [])
            if (key.StartsWith(OwnPrefix, StringComparison.Ordinal) && edit.Line is { } n)
                added.Add(OwnLine(key, n, edit.Timeline ?? SplitsByDefault(OwnTier), edit.Memo));

        // A later release's line on a number the user's line already has: the user's line stands.
        var used = added.Concat(shipped.Where(l => l.Line != l.ShippedLine)).Select(l => l.Line).ToHashSet();
        shipped.RemoveAll(l => l.Line is not null && l.Line == l.ShippedLine && used.Contains(l.Line));

        var held = shipped.Concat(added).Select(l => l.Line).ToHashSet();
        foreach (int n in alerts.Where(a => !held.Contains(a)).Distinct())
            added.Add(OwnLine(FreeKey(n, g, added), n, timeline: false, memo: null));

        return [.. shipped, .. added.OrderByDescending(l => l.Line)];
    }

    /// <summary>Adds an own line, 알림 and 타임라인 on, T3. <paramref name="key"/>: its key, null when refused.</summary>
    public static LineRefusal? Add(RaidSettings raids, RaidGate gate, int number, out string? key)
    {
        key = null;
        if (number < 1 || number > MaxLine(gate)) return LineRefusal.OutOfRange;
        var lines = Of(gate, raids);
        if (lines.Any(l => l.Line == number)) return LineRefusal.Taken;
        var g = raids.Gate(gate.Id);
        key = FreeKey(number, g, lines);
        (g.LineEdits ??= [])[key] = new() { Line = number };
        SetAlerts(raids, gate, remove: null, add: number);
        return null;
    }

    /// <summary>Gives a line another number; its key stays, and its 알림 goes with it.</summary>
    public static LineRefusal? Move(RaidSettings raids, RaidGate gate, string key, int number)
    {
        var lines = Of(gate, raids);
        if (lines.FirstOrDefault(l => l.Key == key) is not { } line) return LineRefusal.Unknown;
        if (line.Line is not { } was) return LineRefusal.PlaceOnly;
        if (number == was) return null;
        if (number < 1 || number > MaxLine(gate)) return LineRefusal.OutOfRange;
        if (lines.Any(l => l.Line == number)) return LineRefusal.Taken;
        var g = raids.Gate(gate.Id);
        Edit(g, line).Line = number == line.ShippedLine ? null : number;
        Prune(g, key);
        if (line.Flash) SetAlerts(raids, gate, remove: was, add: number);
        return null;
    }

    /// <summary>Removes an own line.</summary>
    public static LineRefusal? Delete(RaidSettings raids, RaidGate gate, string key)
    {
        if (Find(raids, gate, key) is not { } line) return LineRefusal.Unknown;
        if (!line.Own) return LineRefusal.Shipped;
        var g = raids.Gate(gate.Id);
        Remove(g, key);
        SetAlerts(raids, gate, remove: line.Line, add: null);
        return null;
    }

    /// <summary>A shipped line back to how it shipped: number, 단계, 알림, 타임라인 on, no memo.</summary>
    public static LineRefusal? Reset(RaidSettings raids, RaidGate gate, string key)
    {
        var lines = Of(gate, raids);
        if (lines.FirstOrDefault(l => l.Key == key) is not { } line) return LineRefusal.Unknown;
        if (line.Own) return LineRefusal.Own;
        if (line.ShippedLine is { } home && lines.Any(l => l.Key != key && l.Line == home)) return LineRefusal.Taken;
        var g = raids.Gate(gate.Id);
        Remove(g, key);
        bool flash = gate.Phases.First(p => p.Key == key).Flash;
        SetAlerts(raids, gate, remove: line.Line, add: flash ? line.ShippedLine : null);
        return null;
    }

    public static LineRefusal? SetAlert(RaidSettings raids, RaidGate gate, string key, bool on)
    {
        if (Find(raids, gate, key) is not { } line) return LineRefusal.Unknown;
        if (line.Line is not { } n) return LineRefusal.PlaceOnly;
        if (line.Own) Edit(raids.Gate(gate.Id), line);   // before the number leaves the alert list
        SetAlerts(raids, gate, remove: on ? null : n, add: on ? n : null);
        return null;
    }

    public static LineRefusal? SetTimeline(RaidSettings raids, RaidGate gate, string key, bool on)
    {
        if (Find(raids, gate, key) is not { } line) return LineRefusal.Unknown;
        var g = raids.Gate(gate.Id);
        Edit(g, line).Timeline = on == SplitsByDefault(line.ShippedTier) ? null : on;
        Prune(g, key);
        return null;
    }

    /// <summary>The line's memo, one line of <see cref="MemoLength"/> characters at most (the rest is cut); blank removes it.</summary>
    public static LineRefusal? SetMemo(RaidSettings raids, RaidGate gate, string key, string? memo)
    {
        if (Find(raids, gate, key) is not { } line) return LineRefusal.Unknown;
        var g = raids.Gate(gate.Id);
        Edit(g, line).Memo = Memo(memo);
        Prune(g, key);
        return null;
    }

    /// <summary>Turns 알림 at the line with this number on or off; a number no line has does nothing.</summary>
    public static void ToggleFlash(RaidSettings raids, RaidGate gate, int line)
    {
        if (Of(gate, raids).FirstOrDefault(l => l.Line == line) is { } found) SetAlert(raids, gate, found.Key, !found.Flash);
    }

    /// <summary>Load-time repairs of the saved edits (hand-edited files).</summary>
    internal static Dictionary<string, GateLineEdit>? Repair(Dictionary<string, GateLineEdit>? edits)
    {
        if (edits is null) return null;
        var kept = new Dictionary<string, GateLineEdit>();
        foreach (var (key, e) in edits)
        {
            if (string.IsNullOrEmpty(key) || e is null) continue;
            (e.Line, e.Memo) = (e.Line is > 0 and <= MaxNumber ? e.Line : null, Memo(e.Memo));
            bool own = key.StartsWith(OwnPrefix, StringComparison.Ordinal);
            if (own ? e.Line is not null : !Empty(e)) kept[key] = e;
        }
        return kept.Count > 0 ? kept : null;
    }

    static string? Memo(string? text)
    {
        var one = string.Join(' ', (text ?? "").Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        var chars = new StringInfo(one);
        if (chars.LengthInTextElements > MemoLength) one = chars.SubstringByTextElements(0, MemoLength).TrimEnd();
        return one.Length == 0 ? null : one;
    }

    static GateLine? Find(RaidSettings raids, RaidGate gate, string key) => Of(gate, raids).FirstOrDefault(l => l.Key == key);

    /// <summary>"own:150", or "own:150-2" when a moved line still has that key.</summary>
    static string FreeKey(int number, GateSettings? g, IEnumerable<GateLine> lines)
    {
        string first = OwnPrefix + number.ToString(CultureInfo.InvariantCulture), key = first;
        for (int i = 2; g?.LineEdits?.ContainsKey(key) == true || lines.Any(l => l.Key == key); i++) key = first + "-" + i.ToString(CultureInfo.InvariantCulture);
        return key;
    }

    /// <summary>The line's saved edit, made the first time. An own line known only from the alert list is stored from here on.</summary>
    static GateLineEdit Edit(GateSettings g, GateLine line)
    {
        g.LineEdits ??= [];
        if (!g.LineEdits.TryGetValue(line.Key, out var e))
            g.LineEdits[line.Key] = e = line.Own ? new() { Line = line.Line, Timeline = line.Timeline ? null : false } : new();
        return e;
    }

    static bool Empty(GateLineEdit e) => e.Line is null && e.Timeline is null && e.Memo is null;

    /// <summary>Drops a shipped line's edit once it says nothing (an own line's is the line itself).</summary>
    static void Prune(GateSettings g, string key)
    {
        if (!key.StartsWith(OwnPrefix, StringComparison.Ordinal) && g.LineEdits?.GetValueOrDefault(key) is { } e && Empty(e)) g.LineEdits.Remove(key);
        if (g.LineEdits is { Count: 0 }) g.LineEdits = null;
    }

    static void Remove(GateSettings g, string key)
    {
        g.LineEdits?.Remove(key);
        if (g.LineEdits is { Count: 0 }) g.LineEdits = null;
    }

    /// <summary>Writes the alert list, which goes back to the shipped defaults (null) when it equals them again, so a later release's
    /// lines still arrive.</summary>
    static void SetAlerts(RaidSettings raids, RaidGate gate, int? remove, int? add)
    {
        var list = raids.AlertsOf(gate).Where(a => a != remove).ToList();
        if (add is { } n) list.Add(n);
        list = [.. list.Distinct().OrderDescending()];
        raids.Gate(gate.Id).Alerts = list.SequenceEqual(gate.Alerts) ? null : list;
    }
}
