using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The DPS 미터기 window (spec § C Display): a header (전분 timer, boss damage), then the members as 행 (a row per member,
/// its share as the row's background bar, ▲▼ over 10 s, the number, DPS), 세로 막대, 선 그래프, 한 줄 막대 or 파티 비교 (1파티
/// from the left, 2파티 from the right); 서포터 · 찬조 and 기타 under the dealers, an optional DPS graph, and 버프 적용률 (how much
/// of my damage fell under 공증 / 아덴 피증 / 초각스 피증) as three bars at the bottom. The panel keeps one
/// size per scope (4 rows, 8 for the 공대), so rows coming and going don't move the window.</summary>
public sealed partial class OverlayRenderer
{
    const double MeterWidth = 6.2, MeterRow = 0.5, MeterGraph = 1.4;   // × a skill box, × the window's 너비 / 높이
    const double MeterSkillRow = 0.7;   // × a row
    static readonly Color MeterMine = Color.FromRgb(0xFF, 0xC8, 0x3C), MeterDealer = Color.FromRgb(0x5B, 0x8D, 0xEF),
        MeterSupport = Color.FromRgb(0x5B, 0xD1, 0x8B), MeterOtherColor = Color.FromRgb(0x6B, 0x72, 0x80),
        MeterParty1 = MeterSupport, MeterParty2 = Color.FromRgb(0xA7, 0x8B, 0xFA);   // 게임 순서 따르기: 1파티 green, 2파티 purple (user, 2026-11-22)

    /// <summary>The DPS 미터기 alone.</summary>
    public bool MeterOnly { get; set; }

    /// <summary>My row's id (drawn in my colour); 0 alone.</summary>
    public ulong MeterMe { get => _meterMe; set { if (value != _meterMe) (_meterMe, _meterScene) = (value, null); } }
    ulong _meterMe;

    (double W, double Row) MeterUnit => (BoxSize(Settings.Meter.Width, MeterWidth), BoxSize(Settings.Meter.Height, MeterRow));

    int MeterRows => Settings.Meter.Scope switch { MeterScope.나 => 1, MeterScope.파티 => 4, _ => 8 };

    Size MeterPanelSize()
    {
        var (w, row) = MeterUnit;
        var m = Settings.Meter;
        double body = m.ShownLook switch
        {
            MeterLook.한줄막대 or MeterLook.파티비교 => row * 3,
            MeterLook.세로막대 or MeterLook.선그래프 => row * 6,
            _ => row * (MeterRows + (m.Support ? 1 : 0) + (m.Other ? 1 : 0)),
        };
        double graph = m.Graph && m.ShownLook == MeterLook.행 ? BoxSize(m.Height, MeterGraph) : 0;
        return new(w + 2 * Bleed, MeterHeadHeight(row) + MeterSkillHeight(row) + body + graph + BuffBarsHeight(row) + 2 * Bleed);
    }

    /// <summary>The header's two rows (user, 2026-12-03): the timer and my share, then the boss and its difficulty, a smaller row.</summary>
    static double MeterHeadHeight(double row) => row * (1 + MeterNameRow);
    const double MeterNameRow = 0.62;

    /// <summary>스킬 사용 횟수 has a skill picked for the character played, and no DPS graph to hold it: with one, it sits in the
    /// graph's bottom-left corner (user, 2026-12-06), so it takes no row.</summary>
    double MeterSkillHeight(double row) => _player?.Snapshot.MeterView?.Skill is null || MeterSkillInGraph ? 0 : row * MeterSkillRow;

    /// <summary>A DPS graph is drawn (선 그래프, or 행 with DPS 그래프): 스킬 사용 횟수 goes in its corner (<see cref="MeterSkillCorner"/>).</summary>
    bool MeterSkillInGraph => Settings.Meter.ShownLook is var look && (look == MeterLook.선그래프 || look == MeterLook.행 && Settings.Meter.Graph);

    /// <summary>스킬 사용 횟수 under the header in a look with no graph: mine alone, "—" dimmed with nothing to count from.</summary>
    void MeterSkillDraw(MeterScene dc, Rect r, MeterSkillLine skill)
    {
        string rate = skill.PerMinute is { } n ? $"{n:0.0}회/분" : "—";
        double size = r.Height * 0.68 * FontRows;
        MeterTextRight(dc, new(r.Right, r.Y), rate, size, skill.PerMinute is null ? 0.45 : 1);
        MeterTextFit(dc, new(r.X, r.Y), skill.Name, size, r.Width - Text(rate, size).Width - size * 0.6, 0.85);   // a big 글자 크기 cuts the name, never the rate
    }

    /// <summary>The meter as it was drawn once a draw, recorded (<see cref="MeterScene"/>): null until the next draw records it.</summary>
    MeterScene? _meterScene;
    /// <summary>Each bar's value easing to its latest (overlay-motion.plan.md phase 6), by the bar's key.</summary>
    readonly Dictionary<object, Glide> _meterBars = [];

    /// <summary>A frame of the meter: recorded again when its data, the settings or anything else asked for a draw (not a loop
    /// frame), then drawn with each bar at its eased value. The text is drawn once per record; a frame between redraws the bars.</summary>
    void DrawMeterFrame(DrawingContext dc, double ms)
    {
        if (_meterScene is null || !_frameAsked) RecordMeter(ms);
        else Services.Perf.Count("그리기: 미터기 창 · 막대만");
        if (_meterScene!.Draw(dc, _meterBars, ms, OverlayMotion.MeterBarMs)) _animating = true;
    }

    // The text is recorded at the window's DPI: a new DPI records it again at the next draw, loop frame or not. (The size
    // needs nothing of its own: MeterPanelSize reads only the settings and the view, which drop the recording themselves,
    // and a size-changed callback comes after the arrange that already drew.)
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        _meterScene = null;
        base.OnDpiChanged(oldDpi, newDpi);
    }

    void RecordMeter(double ms)
    {
        var scene = new MeterScene();
        DrawMeter(scene);
        scene.End();
        bool motion = NewMotion;   // bars ease 240 ms to a new value (overlay-motion.plan.md phase 6); edit mode and previews don't
        var seen = new HashSet<object>();
        foreach (var b in scene.Bars)
        {
            seen.Add(b.Key);
            // A bar new to the meter (a row joining) stands at its value; numbers are never eased, only the bars.
            _meterBars[b.Key] = _meterBars.TryGetValue(b.Key, out var g) ? g.Toward(b.Value, ms, OverlayMotion.MeterBarMs, motion) : Glide.At(b.Value);
        }
        foreach (var gone in _meterBars.Keys.Where(k => !seen.Contains(k)).ToList()) _meterBars.Remove(gone);
        _meterScene = scene;
    }

    void DrawMeter(MeterScene dc)
    {
        var m = Settings.Meter;
        var size = MeterPanelSize();
        var (w, row) = MeterUnit;
        var panel = new Rect(Bleed, Bleed, w, size.Height - 2 * Bleed);
        dc.Section(MeterSettings.ClampOpacity(m.Opacity));
        dc.DrawRoundedRectangle(Solid(UiColor.Parse(m.Background, Color.FromArgb(0xCC, 0x10, 0x14, 0x18))), null, panel, 4, 4);
        var view = _player?.Snapshot.MeterView;
        _ghostShown = null;
        double bars = BuffBarsHeight(row), skill = MeterSkillHeight(row);
        double head = MeterHeadHeight(row);
        if (skill > 0 && view is { Waiting: false, Skill: { } line }) MeterSkillDraw(dc, new Rect(panel.X + 6, panel.Y + head, w - 12, skill), line);   // with a graph: its corner
        var body = new Rect(panel.X + 6, panel.Y + head + skill, w - 12, panel.Height - head - skill - 4 - bars);
        if (view is { Waiting: true })   // the entrance, before the first hit: no figures yet (support-hp.plan.md item 9)
            MeterPrepDraw(dc, body, view, row);
        else if (view is null || !view.PanelFound && view.Rows.Count == 0)
            MeterText(dc, body.TopLeft, "전분 없음 · 전투 중에 전분 창을 찾습니다", row * 0.42, 0.75);
        else
            switch (m.ShownLook)
            {
                case MeterLook.세로막대: MeterColumns(dc, body, view); break;
                case MeterLook.선그래프: MeterLines(dc, body, view); break;
                case MeterLook.한줄막대: MeterStrip(dc, body, view); break;
                case MeterLook.파티비교: MeterTug(dc, body, view); break;
                default: MeterRowsDraw(dc, body, view, row); break;
            }
        // Finished fight outcome > 전분 가려짐 > gate mismatch warning > 비교 line.
        bool outcomeNote = view is { Waiting: false, Running: false, OutcomeText: not null };
        bool lostPanelNote = !outcomeNote && view is { Waiting: false, PanelFound: false, Rows.Count: > 0 };
        bool gateNote = !outcomeNote && !lostPanelNote && view is { Waiting: false, GateMismatchText: not null };
        string? note = view is { Waiting: true } ? null
            : outcomeNote ? view!.OutcomeText
            : lostPanelNote ? "전분 가려짐"
            : gateNote ? view!.GateMismatchText
            : _ghostShown is { } how ? MeterCompare.Label(how) : null;
        Color? noteColor = outcomeNote && view!.Outcome is { } o ? OutcomeColor(o)
            : gateNote ? GateMismatchColor : null;
        MeterHeader(dc, new Rect(panel.X + 6, panel.Y, w - 12, head), view is { Waiting: true } ? null : view, note, noteColor, waiting: view is { Waiting: true });
        if (bars <= 0 || view is { Waiting: true }) return;   // waiting: the buff shares held are an earlier fight's too
        // Their own 투명도 (profile-looks.plan.md), outside the panel's; on the panel's background, under none of the body.
        dc.Section(MeterSettings.ClampOpacity(m.BarOpacity ?? m.Opacity));
        MeterBuffBars(dc, new Rect(body.X, body.Bottom + 2, body.Width, bars - 2), view);
    }

    /// <summary>글자 크기 (MeterFonts): each part's text size as a factor.</summary>
    double FontHeader => MeterFonts.Scale(Settings.Meter.Fonts?.Header ?? MeterFonts.Default);
    double FontRows => MeterFonts.Scale(Settings.Meter.Fonts?.Rows ?? MeterFonts.Default);
    double FontGraph => MeterFonts.Scale(Settings.Meter.Fonts?.Graph ?? MeterFonts.Default);
    double FontBuff => MeterFonts.Scale(Settings.Meter.Fonts?.Buff ?? MeterFonts.Default);
    double FontPrep => MeterFonts.Scale(Settings.Meter.Fonts?.Prep ?? MeterFonts.Default);

    /// <summary>The entrance, before the first hit (전분 at --:--): no figures, which would be an earlier fight's; the raid ·
    /// difficulty and the class · 직업각인 to check before the pull (MeterPrep), each cut with "…" to the window's width.</summary>
    void MeterPrepDraw(MeterScene dc, Rect body, MeterView view, double row)
    {
        double f = FontPrep, note = row * 0.38 * f, big = row * 0.6 * f;
        MeterText(dc, body.TopLeft, view.PanelFound ? "전투 대기 중 · 전분 찾음" : "전투 대기 중 · 전분 못 찾음", note, 0.65);
        if (view.Prep is not { } prep) return;
        double y = body.Y + note * 1.6;
        // A line that would run past the body (a short window, a big 글자 크기) is left out, the class first.
        if (y + big * 1.2 > body.Bottom) return;
        DrawPrepRow(dc, body, y, prep.Raid, big, prep.DungeonState == PrepState.Detected ? 1 : 0.65, prep.DungeonState);
        y += big * 1.3;
        // The difficulty on its own row in its capsule colour, as the game's dungeon panel ("[나메]" in purple; user, 2026-12-02);
        // when unread in a raid, still show its 미인식 status so the user knows before the pull.
        if (prep.Raid != MeterPrep.Guardian)
        {
            double small = big * 0.75;
            if (y + small * 1.2 > body.Bottom) return;
            if (small >= MinTimerFont)
            {
                if (prep.DifficultyText is { } level)
                    DrawPrepRow(dc, body, y, level, small, 1, prep.DifficultyState, RaidBadgeView.Fill(RaidBadge.Tier(prep.Difficulty)));
                else
                    DrawPrepRow(dc, body, y, "난이도", small, 0.55, prep.DifficultyState);
                y += small * 1.45;
            }
            else y += big * 0.15;
        }
        else y += big * 0.15;
        if (y + big * 0.85 * 1.2 > body.Bottom) return;
        DrawPrepRow(dc, body, y, prep.Character, big * 0.85, prep.CharacterState == PrepState.Detected ? 0.85 : 0.6, prep.CharacterState);
    }

    static Color PrepStateColor(PrepState state) => state switch
    {
        PrepState.Detected => Color.FromRgb(0x4A, 0xDE, 0x80),
        PrepState.Estimated => Color.FromRgb(0xFB, 0xBF, 0x24),
        _ => Color.FromRgb(0x9C, 0xA3, 0xAF),
    };

    static readonly Color GateMismatchColor = Color.FromRgb(0xFB, 0xBF, 0x24);

    static Color? OutcomeColor(MeterOutcome outcome) => outcome switch
    {
        MeterOutcome.Cleared => Color.FromRgb(0x4A, 0xDE, 0x80),
        MeterOutcome.Failed => Color.FromRgb(0xF8, 0x71, 0x71),
        _ => null,
    };

    void DrawPrepRow(MeterScene dc, Rect body, double y, string text, double size, double opacity, PrepState state, Brush? textBrush = null)
    {
        double badgeSize = Math.Max(MinTimerFont, size * 0.72);
        var badge = Text(MeterPrep.StateLabel(state), badgeSize);
        badge.SetForegroundBrush(Solid(PrepStateColor(state)));
        double gap = size * 0.4, room = Math.Max(1, body.Width - badge.Width - gap);
        var t = Text(text, size);
        if (textBrush is not null) t.SetForegroundBrush(textBrush);
        (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (room, 1, TextTrimming.CharacterEllipsis);
        dc.PushOpacity(opacity);
        dc.DrawText(t, new(body.X, y));
        dc.Pop();
        dc.DrawText(badge, new(body.Right - badge.Width, y + Math.Max(0, (t.Height - badge.Height) * 0.5)));
    }

    /// <summary>How the 비교 line drawn this frame was picked; null when none was drawn.</summary>
    CompareMode? _ghostShown;

    /// <summary>Two rows (user, 2026-12-03): the boss · gate and its difficulty ("[나메]" in its capsule colour, as on the waiting
    /// screen), the note (전분 가려짐, 비교) at the right; under them the timer, my character and my share (else the boss damage). The
    /// boss and the character are cut with "…" so the difficulty and the figure stay whole. <paramref name="r"/> is both rows.</summary>
    void MeterHeader(MeterScene dc, Rect r, MeterView? v, string? note, Color? noteColor = null, bool waiting = false)
    {
        double row = r.Height / (1 + MeterNameRow), top = r.Y + row * MeterNameRow;
        string timer = v?.Timer is { } t ? $"{t / 60:00}:{t % 60:00}" : waiting ? "00:00" : "--:--";
        string state = v is null ? "" : v.Running ? "▶" : "■";
        string left = $"{state} {timer}";
        double y = top + row * 0.2, timerSize = row * 0.5 * FontHeader, size = row * 0.45 * FontHeader;
        MeterText(dc, new(r.X, y), left, timerSize, 1);
        if (v is null) return;
        double small = row * MeterNameRow * 0.66 * FontHeader, y1 = r.Y + row * MeterNameRow * 0.12;
        if (small >= MinTimerFont) MeterTitle(dc, new Rect(r.X, y1, r.Width, small * 1.3), v, note, small, noteColor);
        if (v.Header(MeterMe, d => AmountText.Damage(d)) is not var (_, after) || size < MinTimerFont) return;
        double afterWidth = Text(after, size).Width;
        MeterTextRight(dc, new(r.Right, y), after, size, 1);
        double from = r.X + Text(left, timerSize).Width + size * 0.6, room = r.Right - afterWidth - size * 0.6 - from;
        if (v.Character is { Length: > 0 } who && room >= Text("…", size).Width) MeterTextFit(dc, new(from, y), who, size, room, 0.75);
    }

    /// <summary>The header's title row: the boss · gate (dimmed a little), its difficulty in colour, the note at the right.</summary>
    void MeterTitle(MeterScene dc, Rect r, MeterView v, string? note, double size, Color? noteColor = null)
    {
        // user, 2026-12-03: the boss, gate and difficulty sit at the right; the note (클리어/실패, 비교 · 자동, 전분 가려짐) at the left
        double gap = size * 0.5, left = r.X;
        if (note is not null)   // never dropped: 전분 가려짐 says the figures are stale; a wide one is cut to half the row
        {
            double nw = Math.Min(Text(note, size).Width, r.Width / 2 - gap);
            if (noteColor is { } nc)
            {
                var nt = Text(note, size);
                nt.SetForegroundBrush(Solid(nc));
                (nt.MaxTextWidth, nt.MaxLineCount, nt.Trimming) = (Math.Max(1, nw), 1, TextTrimming.CharacterEllipsis);
                dc.DrawText(nt, new(r.X, r.Y));
            }
            else MeterTextFit(dc, new(r.X, r.Y), note, size, nw, 0.7);
            left += nw + gap;
        }
        var level = v.LevelText is { } lt ? Text(lt, size) : null;
        double levelRoom = level is null ? 0 : level.Width + size * 0.4;
        double room = r.Right - left - levelRoom;
        if (room < Text("…", size).Width) (room, level, levelRoom) = (r.Right - left, null, 0);   // too narrow for both: the boss alone
        var boss = Text(v.Title, size);
        (boss.MaxTextWidth, boss.MaxLineCount, boss.Trimming) = (Math.Max(1, room), 1, TextTrimming.CharacterEllipsis);
        double x = r.Right - levelRoom - Math.Min(boss.Width, room);
        dc.PushOpacity(0.85);
        dc.DrawText(boss, new(x, r.Y));
        dc.Pop();
        if (level is null) return;
        level.SetForegroundBrush(RaidBadgeView.Fill(RaidBadge.Tier(v.BossLevel)));
        dc.DrawText(level, new(r.Right - level.Width, r.Y));
    }

    /// <summary>The 선그래프's colours for the other players, apart from each other and from gold (mine).</summary>
    static readonly Color[] GraphColors =
    [
        Color.FromRgb(0x4C, 0x8D, 0xFF), Color.FromRgb(0x2E, 0xC4, 0xB6), Color.FromRgb(0xE0, 0x5F, 0xD0), Color.FromRgb(0xFF, 0x7A, 0x45),
        Color.FromRgb(0x7B, 0xD3, 0x4F), Color.FromRgb(0xFF, 0x5A, 0x6E), Color.FromRgb(0xD0, 0xD5, 0xDD),   // not 2파티's purple (A78BFA), which the followed order uses
    ];

    /// <param name="ordered">The meter follows the game's party order (<see cref="MeterView.Order"/>): party colours.</param>
    Color MeterColor(MeterRow r, bool ordered)
    {
        var m = Settings.Meter;
        if (r.Id == MeterMe) return UiColor.TryParse(m.MyColor) ?? MeterMine;
        if (ordered) return PartyColor(r.Party);
        return r.Role == MeterRole.서포터 ? UiColor.TryParse(m.SupportColor) ?? MeterSupport : UiColor.TryParse(m.DealerColor) ?? MeterDealer;
    }

    static Color PartyColor(int party) => party == 2 ? MeterParty2 : MeterParty1;

    void MeterRowsDraw(MeterScene dc, Rect body, MeterView v, double row)
    {
        var m = Settings.Meter;
        double y = body.Y;
        var supports = v.Rows.Where(r => r.Role == MeterRole.서포터).ToList();
        int slot = 0;
        foreach (var r in v.Rows.Where(r => r.Role == MeterRole.딜러).Take(MeterRows))
        {
            MeterRowDraw(dc, new Rect(body.X, y, body.Width, row - 2), r, row, slot++, v.Order?.SlotOf(r.Id), v.Order is not null);
            y += row;
        }
        if (m.Support && supports.Count > 0)
        {
            MeterText(dc, new(body.X, y + row * 0.15), "서포터 · 찬조", row * 0.38 * FontRows, 0.6);
            double each = body.Width * 0.62 / supports.Count;
            for (int i = 0; i < supports.Count; i++)
            {
                var s = supports[i];
                var cell = new Rect(body.X + body.Width * 0.38 + i * each, y + row * 0.15, each - 4, row * 0.7);
                dc.DrawRectangle(Solid(Color.FromArgb(0x60, 0, 0, 0)), null, cell);
                if (s.Share is { } sh) dc.Add(("서포터", i), sh, v => cell with { Width = cell.Width * Math.Clamp(v, 0, 1) }, Solid(MeterColor(s, v.Order is not null)));
                MeterText(dc, new(cell.X + 3, cell.Y), Value(s), row * 0.36 * FontRows, 1);
            }
            y += row;
        }
        if (m.Other && v.Other is { } o)
        {
            var cell = new Rect(body.X, y, body.Width, row - 2);
            dc.Add("기타", o, v => cell with { Width = cell.Width * Math.Clamp(v, 0, 1) }, Solid(UiColor.TryParse(m.OtherColor) ?? MeterOtherColor));
            MeterText(dc, new(cell.X + 4, cell.Y + row * 0.18), "기타", row * 0.45 * FontRows, 0.85);
            MeterTextRight(dc, new(cell.Right - 4, cell.Y + row * 0.18), $"{o * 100:0.0}%", row * 0.45 * FontRows, 0.85);
            y += row;
        }
        if (m.Graph) MeterLines(dc, new Rect(body.X, y + 2, body.Width, Math.Max(0, body.Bottom - y - 2)), v);
    }

    /// <param name="slot">The row's place from the top: its bar's key (an id can repeat; a rank change eases the slot's bar).</param>
    /// <param name="gameSlot">The game's slot number when the order is followed and it was read; drawn small at the left.</param>
    void MeterRowDraw(MeterScene dc, Rect cell, MeterRow r, double row, int slot, int? gameSlot, bool ordered)
    {
        var c = MeterColor(r, ordered);
        dc.DrawRectangle(Solid(Color.FromArgb(0x50, 0, 0, 0)), null, cell);
        if (r.Share is { } s) dc.Add(("행", slot), s, v => cell with { Width = cell.Width * Math.Clamp(v, 0, 1) }, Solid(Color.FromArgb(0xB0, c.R, c.G, c.B)));
        // No names (user, 2026-11-13): colour and class tell rows apart.
        if (ordered) MeterRowWho(dc, cell, r, row, gameSlot);
        else
        {
            string party = r.Party == 2 && Settings.Meter.Scope == MeterScope.파티별 ? "2 · " : "";
            MeterText(dc, new(cell.X + 4, cell.Y + row * 0.16), party, row * 0.46 * FontRows, 1);
            if (Emblems.Class(r.ClassId)?.Name is { } cls) MeterText(dc, new(cell.X + cell.Width * 0.36, cell.Y + row * 0.24), cls, row * 0.34 * FontRows, 0.6);
        }
        string arrow = r.Trend > 0 ? "▲ " : r.Trend < 0 ? "▼ " : "";
        MeterTextRight(dc, new(cell.Right - 4, cell.Y + row * 0.1), arrow + Value(r), row * 0.55 * FontRows, 1);
        if (r.Damage >= MeterMath.DashUnder)
            MeterTextRight(dc, new(cell.Right - cell.Width * 0.3, cell.Y + row * 0.24), $"{AmountText.Dps(r.Dps)}/초", row * 0.32 * FontRows, 0.65);
    }

    /// <summary>The followed order's left side: the game slot, then the class icon (the class name where it has no emblem).</summary>
    void MeterRowWho(MeterScene dc, Rect cell, MeterRow r, double row, int? gameSlot)
    {
        double x = cell.X + 4;
        if (gameSlot is { } n) MeterText(dc, new(x, cell.Y + row * 0.2), n.ToString(System.Globalization.CultureInfo.InvariantCulture), row * 0.36 * FontRows, 0.6);
        x += row * 0.3;
        double icon = cell.Height * 0.8;
        if (Emblems.For(r.ClassId) is { } emblem) dc.DrawImage(emblem, new Rect(x, cell.Y + (cell.Height - icon) / 2, icon, icon));
        else if (Emblems.Class(r.ClassId)?.Name is { } cls) MeterText(dc, new(x, cell.Y + row * 0.24), cls, row * 0.34 * FontRows, 0.6);
    }

    /// <summary>The row's number as 수치 says: % with one decimal, or 피해량 / DPS in 억; "–" under the dash rule.</summary>
    string Value(MeterRow r) => Settings.Meter.Value switch
    {
        MeterValue.피해량 => r.Damage >= MeterMath.DashUnder ? AmountText.Damage(r.Damage) : "–",
        MeterValue.DPS => r.Damage >= MeterMath.DashUnder ? AmountText.Dps(r.Dps) : "–",
        _ => r.Share is { } s ? $"{s * 100:0.0}%" : "–",
    };

    void MeterColumns(MeterScene dc, Rect body, MeterView v)
    {
        var rows = v.Rows.Take(MeterRows).ToList();
        if (rows.Count == 0) return;
        double each = body.Width / rows.Count, label = body.Height * 0.25;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            int at = i;   // the loop's i is one variable: the rectangle keeps this bar's
            dc.Add(("세로", at), r.Share ?? 0, v =>
            {
                double h = (body.Height - label) * Math.Clamp(v, 0, 1);
                return new Rect(body.X + at * each + 2, body.Bottom - label - h, Math.Max(0, each - 4), h);
            }, Solid(MeterColor(r, v.Order is not null)));
            MeterText(dc, new(body.X + i * each + 2, body.Bottom - label * 0.5), Value(r), label * 0.38 * FontRows, 0.8);
            if (v.Order is not null) MeterColumnMark(dc, body, each, label, i, r, v.Order?.SlotOf(r.Id));
        }
    }

    /// <summary>Over a bar of the followed order: its game slot, or the green + the game's party window gives a support
    /// (user, 2026-11-22: a support takes its party's colour and shows the +).</summary>
    void MeterColumnMark(MeterScene dc, Rect body, double each, double label, int at, MeterRow r, int? gameSlot)
    {
        string mark = r.Role == MeterRole.서포터 ? "+" : gameSlot?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        if (mark.Length == 0) return;
        double size = label * 0.5 * FontRows, top = body.Bottom - label - (body.Height - label) * Math.Clamp(r.Share ?? 0, 0, 1);
        var text = Text(mark, size);
        double x = body.X + at * each + (each - text.Width) / 2, y = Math.Max(body.Y, top - size * 1.3);
        if (r.Role == MeterRole.서포터) text.SetForegroundBrush(Solid(MeterSupport));
        dc.PushOpacity(r.Role == MeterRole.서포터 ? 1 : 0.7);
        dc.DrawText(text, new(x, y));
        dc.Pop();
    }

    void MeterStrip(MeterScene dc, Rect body, MeterView v)
    {
        double x = body.X, h = body.Height * 0.45;
        foreach (var r in v.Rows.Where(r => r.Role == MeterRole.딜러 && r.Share is not null))
        {
            double w = body.Width * Math.Clamp(r.Share!.Value, 0, 1);
            dc.DrawRectangle(Solid(MeterColor(r, v.Order is not null)), new Pen(Solid(Colors.Black), 1), new Rect(x, body.Y, w, h));
            if (w > h * 2) MeterText(dc, new(x + 3, body.Y + h * 0.2), Value(r), h * 0.4 * FontRows, 1);
            x += w;
        }
        if (v.Other is { } o)
            dc.DrawRectangle(Solid(UiColor.TryParse(Settings.Meter.OtherColor) ?? MeterOtherColor), null, new Rect(x, body.Y, Math.Max(0, Math.Min(body.Right - x, body.Width * o)), h));
    }

    /// <summary>파티 비교: 1파티 from the left, 2파티 from the right, in % or 피해량.</summary>
    void MeterTug(MeterScene dc, Rect body, MeterView v)
    {
        double Sum(int party) => v.Rows.Where(r => r.Party == party && r.Role == MeterRole.딜러)
            .Sum(r => Settings.Meter.CompareAsShare ? r.Share ?? 0 : r.Damage);
        double a = Sum(1), b = Sum(2), total = a + b, h = body.Height * 0.45;
        if (total <= 0) return;
        double split = body.Width * a / total;
        dc.DrawRectangle(Solid(v.Order is not null ? MeterParty1 : MeterDealer), null, new Rect(body.X, body.Y, split, h));
        dc.DrawRectangle(Solid(v.Order is not null ? MeterParty2 : MeterSupport), null, new Rect(body.X + split, body.Y, body.Width - split, h));
        string Fmt(double x) => Settings.Meter.CompareAsShare ? $"{x * 100:0.0}%" : AmountText.Damage(x);
        MeterText(dc, new(body.X + 4, body.Y + h * 0.2), $"1파티 {Fmt(a)}", h * 0.42 * FontRows, 1);
        MeterTextRight(dc, new(body.Right - 4, body.Y + h * 0.2), $"{Fmt(b)} 2파티", h * 0.42 * FontRows, 1);
    }

    /// <summary>Each dealer's DPS over this 전분 record (그래프 범위: or its last minute), one line each, and always mine (alone, or as a support). The scale is a
    /// round step (GridScale), labelled at the left in 억/초; the time lines fall on round steps, labelled m:ss below. A graph
    /// too small for its labels draws its lines alone.</summary>
    void MeterLines(MeterScene dc, Rect area, MeterView v)
    {
        if (area.Height < 8) return;
        dc.DrawRectangle(Solid(Color.FromArgb(0x40, 0, 0, 0)), null, area);
        var lines = v.Lines(MeterMe, MeterRows).Select(r => (Row: r, Points: v.History.Series(r.Id))).ToList();
        var latest = lines.Where(s => s.Points.Count > 0).Select(s => s.Points[^1].At).DefaultIfEmpty().Max();
        var series = lines.Select(s => (s.Row, Points: MeterHistory.Shown(s.Points, Settings.Meter.GraphSpan, latest))).Where(s => s.Points.Count > 1).ToList();
        if (series.Count == 0)
        {
            double empty = Math.Min(area.Height * 0.3, 14) * FontGraph;
            MeterText(dc, new(area.X + 4, area.Y + 4), "DPS 그래프: 전투가 시작되면 그립니다", empty, 0.6);
            if (v.Skill is { } waiting) MeterSkillCorner(dc, area, waiting, empty, backed: false);
            return;
        }
        var t0 = series.Min(s => s.Points[0].At);
        var tEnd = series.Max(s => s.Points[^1].At);
        double span = Math.Max(1, (tEnd - t0).TotalSeconds);
        double font = Math.Min(area.Height / (series.Count * 1.3 + 0.5), 12) * FontGraph;   // the names fit the graph's height
        // 비교 (lostark-api.plan.md phase 6): the saved fight's my-DPS on the seconds shown, the scale fitting it too.
        var ghost = v.Ghost?.Points.Where(p => p.At >= t0 && p.At <= tEnd).ToList() ?? [];
        // 최근 1분 (user, 2026-11-11): the scale sits around my own line's lowest and highest, so its swing shows instead of
        // lying flat on a scale from 0; the other lines are cut at the plot's edge.
        var around = Settings.Meter.GraphSpan is not null ? series.FirstOrDefault(s => s.Row.Id == MeterMe).Points : null;
        bool zoomed = around is { Count: > 1 };
        double step, bottom = 0, top;
        if (zoomed) (step, bottom, top) = GridScale.Around(around!.Min(p => (double)p.Dps), around!.Max(p => (double)p.Dps));
        else (step, top) = GridScale.Values(Math.Max(series.Max(s => s.Points.Max(p => (double)p.Dps)), ghost.Select(p => (double)p.Dps).DefaultIfEmpty().Max()));
        double labelW = Text(GridScale.Label(top) + "/초", font).Width;   // the widest label is the top's
        bool labels = GridScale.LabelsFit(area.Height, area.Width, font, labelW);
        var plot = labels ? new Rect(area.X + labelW + 6, area.Y, Math.Max(1, area.Width - labelW - 6), Math.Max(0, area.Height - font * 1.3)) : area;
        var grid = new Pen(Solid(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);   // round DPS steps, and round time steps
        double lastLabel = double.MaxValue;   // labels from the bottom up; one too close to the last is left out (its line stays)
        double Y(double value) => plot.Bottom - plot.Height * (value - bottom) / (top - bottom);
        foreach (double value in GridScale.Lines(step, bottom, top))
        {
            double gy = Math.Round(Y(value)) + 0.5;
            dc.DrawLine(grid, new(plot.X, gy), new(plot.Right, gy));
            double ly = Math.Max(area.Y, gy - font * 0.6);   // the top one stays inside: the skill line is above it
            if (!labels || lastLabel - ly < font * 1.2) continue;
            MeterTextRight(dc, new(plot.X - 4, ly), GridScale.Label(value) + "/초", font, 0.6);
            lastLabel = ly;
        }
        // 스킬 사용 횟수 in the corner under the scale, on the time labels' row (user, 2026-12-06); a time label under it is left out.
        double skillRight = v.Skill is { } skillLine ? MeterSkillCorner(dc, area, skillLine, font, backed: !labels) : double.MinValue;
        double timeStep = GridScale.Seconds(span, plot.Width, 6 * font);
        foreach (double sec in GridScale.Ticks(t0.TotalSeconds, span, timeStep))
        {
            double gx = Math.Round(plot.X + plot.Width * (sec - t0.TotalSeconds) / span) + 0.5;
            dc.DrawLine(grid, new(gx, plot.Y), new(gx, plot.Bottom));
            string at = $"{(int)sec / 60}:{(int)sec % 60:00}";
            if (labels && gx + 2 + Text(at, font).Width <= plot.Right && gx + 2 >= skillRight + font * 0.6) MeterText(dc, new(gx + 2, plot.Bottom + 1), at, font, 0.6);
        }
        Point At(TimeSpan at, long dps) => new(plot.X + plot.Width * (at - t0).TotalSeconds / span, Y(dps));
        dc.PushClip(new RectangleGeometry(plot));   // a line off the scale (최근 1분 follows mine) stops at the plot's edge
        if (v.Ghost is { } compare)
        {
            if (ghost.Count > 1)   // under the live lines, dashed in my colour
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    // Off the 최근 1분 scale it runs flat along the plot's top or bottom edge, which says where it went
                    // (user, 2026-11-11); a pixel inside, so the clip doesn't halve it.
                    Point Held(TimeSpan at, long dps) { var p = At(at, dps); return new(p.X, Math.Clamp(p.Y, plot.Y + 1, Math.Max(plot.Y + 1, plot.Bottom - 1))); }
                    g.BeginFigure(Held(ghost[0].At, ghost[0].Dps), false, false);
                    foreach (var p in ghost.Skip(1)) g.LineTo(Held(p.At, p.Dps), true, false);
                }
                var mine = series.FirstOrDefault(s => s.Row.Id == MeterMe).Row;
                var color = mine is null ? Colors.White : MeterColor(mine, v.Order is not null);
                dc.DrawGeometry(null, new Pen(Solid(Color.FromArgb(0xB0, color.R, color.G, color.B)), 1.2) { DashStyle = DashStyles.Dash }, geo);
                _ghostShown = compare.How;   // its label goes in the header (DrawMeter): the plot's corners hold the scale and the names
            }
        }
        var names = new List<(double Y, string Name, Color Edge)>();
        // Each other player's line has its own colour (user, 2026-11-12), picked by id among the whole 전분 record's members
        // (not only the lines drawn), so it stays put while ranks change or a line comes and goes. Mine keeps my colour. Only
        // the graph: the rows keep the role colours.
        var others = v.Rows.Select(r => r.Id).Concat(series.Select(s => s.Row.Id)).Where(id => id != MeterMe).Distinct().Order().ToList();
        Color LineColor(MeterRow r) => r.Id == MeterMe ? MeterColor(r, v.Order is not null) : GraphColors[others.IndexOf(r.Id) % GraphColors.Length];
        foreach (var (r, points) in series)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
                for (int i = 0; i < points.Count; i++)
                {
                    double value = points[i].Dps;
                    var pt = new Point(plot.X + plot.Width * (points[i].At - t0).TotalSeconds / span, Y(value));
                    if (i == 0) g.BeginFigure(pt, false, false); else g.LineTo(pt, true, false);
                }
            dc.DrawGeometry(null, new Pen(Solid(LineColor(r)), 1.5), geo);
            // The line's current DPS is written at its end, after the name: in 최근 1분 (user, 2026-11-11), and in 전체 too
            // (user, 2026-11-12). Written as the rows write it, so the two read the same.
            string name = AmountText.Dps(points[^1].Dps);
            // Its backing's outline says whose it is: gold for mine (the boxes' 골드 colour), the line's colour for the others
            // (user, 2026-11-12).
            var edge = r.Id == MeterMe ? Parse(Settings.Overlay.GoldColor) : LineColor(r);
            names.Add((Math.Clamp(Y(points[^1].Dps), plot.Y, plot.Bottom), name, edge));
        }
        dc.Pop();
        if (font < MinTimerFont) return;   // too small to draw: no empty backings
        // Whose line: names just above the line ends (not on them), kept apart and inside the plot (GridScale.Stack).
        var sorted = names.OrderBy(n => n.Y).ToList();
        var tops = GridScale.Stack([.. sorted.Select(n => n.Y)], plot.Y, plot.Bottom, font * 1.25, font * 1.3);
        for (int i = 0; i < sorted.Count; i++)
        {
            // Pushed by the names around it, a name can land on another line: a dark backing keeps it readable.
            double nameW = Text(sorted[i].Name, font).Width;
            dc.DrawRoundedRectangle(Solid(Color.FromArgb(0xB0, 0x10, 0x14, 0x18)), new Pen(Solid(sorted[i].Edge), 1), new Rect(plot.Right - 5 - nameW, tops[i], nameW + 4, font * 1.25), 2, 2);
            MeterTextRight(dc, new(plot.Right - 3, tops[i]), sorted[i].Name, font, 0.85);
        }
    }

    /// <summary>스킬 사용 횟수 in the graph's bottom-left corner: the name, then the count ("—" dimmed with nothing to count
    /// from). <paramref name="backed"/>: no axis row to sit in (labels too big for the graph), so it sits on the plot with a dark
    /// backing. A long name is cut, never the count; at most half the graph wide. Returns its right edge.</summary>
    double MeterSkillCorner(MeterScene dc, Rect area, MeterSkillLine skill, double font, bool backed)
    {
        string rate = skill.PerMinute is { } n ? $"{n:0.0}회/분" : "—";
        double rateW = Text(rate, font).Width, gap = font * 0.4;
        double nameW = Math.Min(Text(skill.Name, font).Width, Math.Max(0, area.Width * 0.5 - rateW - gap));
        double x = area.X + 2, y = area.Bottom - font * 1.3 + 1, right = x + nameW + gap + rateW;
        if (backed) dc.DrawRoundedRectangle(Solid(Color.FromArgb(0xB0, 0x10, 0x14, 0x18)), null, new Rect(x - 2, y - 1, right - x + 4, font * 1.3), 2, 2);
        if (nameW > 0) MeterTextFit(dc, new(x, y), skill.Name, font, nameW, 0.75);
        MeterText(dc, new(x + nameW + (nameW > 0 ? gap : 0), y), rate, font, skill.PerMinute is null ? 0.45 : 1);
        return right;
    }

    const double BuffBarRow = 0.8;   // × a row, per buff bar

    /// <summary>버프 적용률 is on with a row ticked, and there is a figure for it (the view says not: a support with nothing to
    /// show).</summary>
    bool BuffBarsShown => Settings.Meter.BuffShare() == ThreeWay.켜기 && MeterBuffRows.Count > 0
        && (_player?.Snapshot.MeterView is not { ShowBuffBars: false } v || v.BrandUnread && BrandRowDrawn);   // a support still sees 낙인 N/A
    bool BrandRowDrawn => MeterBuffRows.Any(i => MeterBuffKinds[i] == BuffKind.낙인);

    /// <summary>The buff bars' rows (BuffLock.MeterKinds): the four buffs, or 공증 and 낙인 under the buff lock (BuffLock.Apply).</summary>
    // Before the first view: the lock as it is now, so the panel doesn't open at four rows and shrink.
    IReadOnlyList<BuffKind> MeterBuffKinds => BuffLock.MeterKinds(_player?.Snapshot.MeterView?.BuffLocked ?? Services.BuffUnlock.Locked);
    /// <summary>The rows drawn (BuffLock.MeterRows): the ticked ones. With 낙인 not read and no figure for any buff (the row
    /// isn't read), only 낙인's N/A: the others would be blank lines.</summary>
    IReadOnlyList<int> MeterBuffRows
    {
        get
        {
            var v = _player?.Snapshot.MeterView;
            var rows = BuffLock.MeterRows(v?.BuffLocked ?? Services.BuffUnlock.Locked, Settings.Meter.RowTicked);
            if (v is not { BrandUnread: true, BuffCover: null, BuffParty: null, BuffTime: null, BuffSplit: null }) return rows;
            var brand = rows.Where(i => MeterBuffKinds[i] == BuffKind.낙인).ToList();
            return brand.Count > 0 ? brand : rows;
        }
    }

    double BuffBarsHeight(double row) => BuffBarsShown ? row * BuffBarRow * MeterBuffRows.Count : 0;

    static (BuffKind Kind, string Name, Color Color) MeterBuff(BuffKind k) => TimelineView.Buffs.First(b => b.Kind == k);

    /// <summary>버프 적용률: the share of my damage dealt while each of my three buffs was on (TimelineView's colours); with two
    /// or more dealers sharing, 버프 분배 instead: each buff's bar is 100% of the damage dealt under it, split by dealer (who
    /// made the most of it). A support in 8인 with nobody sharing gets each buff's share of the fight time instead, its figure
    /// marked 시간 (the window is click-through, so no tooltip can say it). A note while the buff row isn't read (설정 → 버프
    /// off). Under the buff lock: 공증's and 낙인's rows only, figures and bars capped at the fight's cap (BuffLock.CapFor;
    /// 공증 5 under it, BuffLock.CapOf).</summary>
    void MeterBuffBars(MeterScene dc, Rect r, MeterView? v)
    {
        double each = r.Height / MeterBuffRows.Count, font = each * 0.75 * FontBuff, label = r.Width * 0.3;
        double? cap = v?.BuffCap;
        if (v?.BuffSplit is { } split) { MeterBuffSplit(dc, r, v, split, each, font, label); return; }
        // A 4-man raid: the party's share (boss HP lost under the buff) in brackets after mine; a support sees the party's alone.
        var party = v?.BuffParty;
        var time = v?.BuffTime;
        var kinds = MeterBuffKinds;
        var rows = MeterBuffRows;
        var cover = v?.BuffCover ?? party ?? time;
        // 낙인 not read now: its row says N/A with no fill, also when nothing else is read to give a figure.
        bool unread = v?.BrandUnread == true;
        if (cover is null && !(unread && BrandRowDrawn)) { MeterText(dc, r.TopLeft, "버프 적용률: 설정 → 버프 줄을 켜면 보입니다", font, 0.6); return; }
        bool mine = v!.BuffCover is not null;
        double text = font * (mine && party is not null ? 6 : time is not null ? 4.6 : 3.2);
        for (int n = 0; n < rows.Count; n++)
        {
            int i = rows[n];
            var (_, name, color) = MeterBuff(kinds[i]);
            bool brandUnread = unread && kinds[i] == BuffKind.낙인;
            if (!brandUnread && (cover is null || i >= cover.Count)) continue;
            double y = r.Y + n * each, share = brandUnread ? 0 : cover![i];
            double? rowCap = BuffLock.CapOf(kinds[i], cap);   // 공증 5 under 낙인
            MeterText(dc, new(r.X, y), name, font, 0.8);
            var bar = new Rect(r.X + label, y + each * 0.15, Math.Max(0, r.Width - label - text), each * 0.7);
            dc.DrawRectangle(Solid(Color.FromArgb(0x50, 0, 0, 0)), null, bar);
            if (!brandUnread) dc.Add(("버프", i), share, v => bar with { Width = bar.Width * BuffLock.Bar(v, rowCap) }, Solid(color));
            string figure = brandUnread ? BrandRecord.NotRead
                : time is not null ? $"시간 {BuffLock.Figure(share, rowCap)}"
                : !mine ? $"({BuffLock.Figure(share, rowCap)})"
                : party is not null && i < party.Count ? $"{BuffLock.Figure(share, rowCap)} ({BuffLock.Figure(party[i], rowCap)})" : BuffLock.Figure(share, rowCap);
            MeterTextRight(dc, new(r.Right, y), figure, font, 0.9);
        }
    }

    void MeterBuffSplit(MeterScene dc, Rect r, MeterView v, IReadOnlyList<IReadOnlyList<(ulong Id, string Name, double Share)>> split,
        double each, double font, double label)
    {
        var kinds = MeterBuffKinds;
        var rows = MeterBuffRows;
        for (int n = 0; n < rows.Count && rows[n] < split.Count; n++)
        {
            int i = rows[n];
            var (_, name, color) = MeterBuff(kinds[i]);
            double y = r.Y + n * each;
            MeterText(dc, new(r.X, y), name, font, 0.8);
            var bar = new Rect(r.X + label, y + each * 0.1, r.Width - label, each * 0.8);
            dc.DrawRectangle(Solid(Color.FromArgb(0x50, 0, 0, 0)), new Pen(Solid(Color.FromArgb(0x90, color.R, color.G, color.B)), 1), bar);
            double x = bar.X;
            if (v.BrandUnread && kinds[i] == BuffKind.낙인) { MeterText(dc, new(x + 2, y + each * 0.05), BrandRecord.NotRead, font * 0.9, 1); continue; }
            foreach (var (id, who, share) in split[i])
            {
                double w = bar.Width * share;
                var c = v.Rows.FirstOrDefault(row => row.Id == id) is { } row ? MeterColor(row, v.Order is not null) : MeterDealer;
                dc.DrawRectangle(Solid(c), new Pen(Solid(Color.FromArgb(0xC0, 0, 0, 0)), 1), new Rect(x, bar.Y, w, bar.Height));
                string text = $"{who} {share * 100:0}%";
                if (w > font * text.Length * 0.6) MeterText(dc, new(x + 2, y + each * 0.05), text, font * 0.9, 1);
                else if (w > font * 1.8) MeterText(dc, new(x + 2, y + each * 0.05), $"{share * 100:0}", font * 0.9, 1);
                x += w;
            }
        }
    }

    void MeterText(MeterScene dc, Point at, string s, double size, double opacity)
    {
        if (size < MinTimerFont) return;
        dc.PushOpacity(opacity);
        dc.DrawText(Text(s, size), at);
        dc.Pop();
    }

    /// <summary>Text cut with "…" to <paramref name="width"/>.</summary>
    void MeterTextFit(MeterScene dc, Point at, string s, double size, double width, double opacity)
    {
        if (size < MinTimerFont || width <= 0) return;
        var t = Text(s, size);
        (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (width, 1, TextTrimming.CharacterEllipsis);
        dc.PushOpacity(opacity);
        dc.DrawText(t, at);
        dc.Pop();
    }

    void MeterTextRight(MeterScene dc, Point topRight, string s, double size, double opacity)
    {
        if (size < MinTimerFont) return;
        var t = Text(s, size);
        dc.PushOpacity(opacity);
        dc.DrawText(t, new Point(topRight.X - t.Width, topRight.Y));
        dc.Pop();
    }
}
