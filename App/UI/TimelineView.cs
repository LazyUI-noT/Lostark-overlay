using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>전투 기록's timeline (spec § D Timeline view): the fight opened, one chart with each player's DPS (solid, left scale)
/// and 누적 피해 (dashed, right scale), mine gold and on top; fights picked for 비교 (the same raid) add my curves on the same
/// chart, lined up at their offsets, thinner and in their own colours (user, 2026-11-03). Below it one row of my skill casts in
/// time order (my skill icon where I have one, else its key; each from its cast, 1 s wide at the zoom between 24 px and 36 px,
/// in 3 lanes zoomed out and 2 fully zoomed, the ones under the line on top: Timeline.IconSize / IconLanes / IconsUnder); then a line per buff
/// (공증 red, 아덴 피증 yellow, 초각스 피증 blue) lit while it was up, with its share of the fight (and of the seconds shown when
/// zoomed). The skill row and the buff lines (with the 암수 line) each fold to one row by a click on their label (user,
/// 2026-11-22). Phase markers dashed. Hovering shows each figure beside what it reads at that second; dragging marks a range
/// (my figures in it; any click or Esc lets it go). Compared fights keep their own seconds on the chart (<see cref="ChartMap"/>,
/// TimelineView.Compare.cs). Text and rows follow <see cref="FontScale"/>. Wheel or +/− zooms around the cursor, dragging or ←/→ scrubs. Draws
/// only while shown.</summary>
sealed partial class TimelineView : FrameworkElement
{
    const double CurveH = 150, Gap = 12;
    double _font = 1;
    double LabelW => 96 * _font;
    double RightW => Math.Max(52 * _font, _totalW + 6);   // the right scale's labels, and the 전체 column of the figures
    double HeadH => 20 * _font;
    double LegendH => 18 * _font;
    double BuffH => 16 * _font;
    /// <summary>A left-out band this wide or wider is named ("제외").</summary>
    double LeftOutLabelW => 28 * _font;
    double AxisH => Comparing ? _fights.Count * ClockRowH + 4 : 20 * _font;
    const string UnhittableLabel = "보스 타격 불가";
    static readonly Brush UnhittableBand = Frozen(new SolidColorBrush(Color.FromArgb(52, 0x5A, 0x8F, 0xE6))), UnhittableInk = Frozen(new SolidColorBrush(Color.FromRgb(0x7F, 0xB0, 0xF5)));
    static readonly Color BossBad = Color.FromRgb(0xE2, 0x4B, 0x4A);   // a heal or a shield on the boss: bad news for the player
    static readonly Brush BossBadInk = Frozen(new SolidColorBrush(BossBad)), BossShieldFill = Frozen(new SolidColorBrush(Color.FromArgb(90, BossBad.R, BossBad.G, BossBad.B)));
    static readonly Pen HealPen = Frozen(new Pen(BossBadInk, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }), ShieldPen = Frozen(new Pen(BossBadInk, 1.4));
    // A cast's icon: 1 s wide at the zoom (Timeline.IconSize), 24 px in 3 lanes zoomed out up to 36 px in 2 fully zoomed (user,
    // 2026-11-22, was 16 to 25; the largest caps the zoom); the row holds 3 lanes of 24.
    const double MinIcon = 24, MaxIcon = 36, IconGap = 2, LanesH = 3 * MinIcon + 2 * IconGap;
    static double SkillH => LanesH + 4;
    double FoldH => 18 * _font;   // a folded row: its label only
    // The opened fight's lanes and, comparing, the followed fight's (second: true).
    double SkillRowH(bool second) => (second ? _skills2Folded : _skillsFolded) ? FoldH : SkillH;
    double BuffsH(int f) => (f > 0 ? _buffs2Folded : _buffsFolded) ? FoldH : Lanes(f) * BuffH;
    double LaneBlockH(int f) => SkillRowH(f > 0) + 4 + BuffsH(f);
    double AllLanesH => _fights.Count == 0 ? 0 : LaneBlockH(0) + (Followed is { } s ? 6 + LaneBlockH(s) : 0);
    // Folds last for the app's run, across fights, not saved (user, 2026-11-22): 내 스킬 folded, 버프 open at start.
    static bool _skillsFolded = true, _buffsFolded, _skills2Folded = true, _buffs2Folded;

    double PxPerSecond => PlotW / Math.Max(1e-9, _window.Span);
    double IconPx => Timeline.IconSize(PxPerSecond, MinIcon, MaxIcon);
    double NarrowestSpan => Timeline.NarrowestSpan(PlotW, MaxIcon);
    double? LineX => _hover;   // the hover line, under the mouse
    double StripH => _regions.Count > 0 ? 50 * _font : 0;   // the regions' names and figures, over the curves
    double BlockHeight => HeadH + LegendH + StripH + PhaseH + CurveH + 8 + AllLanesH;   // the chart's natural height
    double _curveH = CurveH;   // its curves: taller when the view is taller than the chart (the full page)
    double Block => HeadH + LegendH + StripH + PhaseH + _curveH + 8 + AllLanesH;
    double Natural => _fights.Count == 0 ? AxisH : BlockHeight + Gap + AxisH;
    static readonly Color[] Compared = [Color.FromRgb(0xFF, 0x7A, 0x59), Color.FromRgb(0x4F, 0xD1, 0xC5), Color.FromRgb(0xB7, 0x94, 0xF4)];
    static readonly Color[] ImportedColours = [Color.FromRgb(0xE8, 0xC5, 0x47), Color.FromRgb(0xD4, 0xA3, 0x73), Color.FromRgb(0xF2, 0xE3, 0x94)];   // their own family
    // Darker variants for a light card (3:1 or better on white and #F3F3F3); the dark theme keeps the yellows above.
    static readonly Color[] ImportedColoursLight = [Color.FromRgb(0x7F, 0x6A, 0x00), Color.FromRgb(0x8A, 0x5A, 0x2B), Color.FromRgb(0x74, 0x65, 0x0F)];
    // Dark text means a light card. Read when asked, so a theme switch shows from the first frame (review 2026-11-12).
    bool _lightBg => TextElement.GetForeground(this) is SolidColorBrush { Color: var ink } && ink.R + ink.G + ink.B < 3 * 128;
    static readonly Color[] ComparedLight = [.. Compared.Select(OnLight)];
    Color[] OthersNow => _lightBg ? OthersLight : Others;
    (Bomb Kind, Pen Glow, Pen Lit)[] BombsNow => _lightBg ? BombsLight : Bombs;

    /// <summary>A dark card's line colour, darkened to 3:1 on the light card (Contrast.OnLight).</summary>
    static Color OnLight(Color c)
    {
        var (r, g, b) = Contrast.OnLight(c.R, c.G, c.B);
        return Color.FromRgb(r, g, b);
    }
    IReadOnlyList<ComparedFight> _fights = [];   // the opened fight first, then the compared ones in the order pressed
    IReadOnlyList<(double From, double To)> _unhittable = [];
    IReadOnlyList<BossHpBar> _bossHp = [];
    Func<long, double?> _hpPerLine = _ => null;
    IReadOnlyList<(double T, bool Enter)> _gimmicks = [];
    IReadOnlyList<(double From, double To)> _gimmickZones = [];
    static readonly Brush GimmickZone = Frozen(new SolidColorBrush(Color.FromArgb(40, 0xE2, 0x4B, 0x4A)));
    ChartParts _parts = ChartParts.All;
    readonly HashSet<string> _hiddenPlayers = [];
    IReadOnlyList<FightRegion> _regions = [];   // the opened fight's (user, 2026-11-04): a compared fight's curves stay as they are

    /// <summary>A compared fight's colour: the imported ones in a family of their own.</summary>
    internal Color ColourOf(int i) => _fights[i + 1].Look == CompareLook.Imported ? (_lightBg ? ImportedColoursLight : ImportedColours)[i % ImportedColours.Length] : (_lightBg ? ComparedLight : Compared)[i % Compared.Length];

    /// <summary>Fight <paramref name="f"/>'s colour: mine for the opened one.</summary>
    Color FightColour(int f) => f == 0 ? Mine : ColourOf(f - 1);

    /// <summary>A compared fight's DPS line (user, 2026-11-04): solid for the opened character's, dashed for my other characters',
    /// dotted for an imported one.</summary>
    static DashStyle? DpsDash(CompareLook look) => look switch
    {
        CompareLook.OtherCharacter => OtherDash,
        CompareLook.Imported => ImportedDash,
        _ => null,
    };
    static readonly DashStyle OtherDash = Frozen(new DashStyle([6, 3], 0)), ImportedDash = Frozen(new DashStyle([0.5, 2.5], 0));
    /// <summary>A fight's buff lines, and its 암수 line when it had 암수 on.</summary>
    int Lanes(int f) => BuffRows.Length + (_fights[f].Record.AmsuOn ? 1 : 0);

    /// <summary>The buff lanes drawn: all four (under the buff lock 아덴 and 초각스 wait 10 min: BuffLock.LineShown).</summary>
    (BuffKind Kind, string Name, Color Color)[] BuffRows => [.. Buffs.Select(b => !_lightBg ? b : b.Kind == BuffKind.아덴피증 ? b with { Color = AdenLight } : b.Kind == BuffKind.낙인 ? b with { Color = NakinLight } : b)];
    static readonly Color AmsuColour = Color.FromRgb(0x9B, 0x6B, 0xFF), BitamColour = Color.FromRgb(0xD8, 0xA8, 0xFF);
    static readonly (Bomb Kind, Pen Glow, Pen Lit)[] Bombs = [BombPens(Bomb.암수, AmsuColour), BombPens(Bomb.빛암, BitamColour)];
    static readonly (Bomb Kind, Pen Glow, Pen Lit)[] BombsLight = [BombPens(Bomb.암수, OnLight(AmsuColour)), BombPens(Bomb.빛암, OnLight(BitamColour))];

    static (Bomb, Pen, Pen) BombPens(Bomb kind, Color c) =>
        (kind, Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B))), 9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }),
         Frozen(new Pen(Frozen(new SolidColorBrush(c)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }));
    bool _useIcons = true;
    static readonly Pen GoldRing = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xF0, 0xA8, 0x00)), 2));
    IReadOnlyList<SlotId?> _picks = [];

    /// <summary>The skill picked to average, per fight (its class's pick): its casts wear a gold ring, drawn over the others.</summary>
    public IReadOnlyList<SlotId?> Picks
    {
        get => _picks;
        set { _picks = value; MakeSlotButtons(); InvalidateFigures(); InvalidateMeasure(); }
    }

    SlotId? PickOf(int f) => f < _picks.Count ? _picks[f] : null;

    /// <summary>A slot as the user's own key settings name it (user, 2026-12-13): no skill names on the timeline.</summary>
    public Func<SlotId, string> KeyName { get; set; } = s => s.ToString();
    internal static readonly (BuffKind Kind, string Name, Color Color)[] Buffs =
    [
        (BuffKind.공증, "공증", Color.FromRgb(0xE0, 0x52, 0x52)),
        (BuffKind.아덴피증, "아덴 피증", Color.FromRgb(0xF5, 0xC5, 0x42)),
        (BuffKind.초각스피증, "초각스 피증", Color.FromRgb(0x4A, 0x90, 0xE2)),
        (BuffKind.낙인, "낙인", Color.FromRgb(0xE6, 0xE6, 0xE6)),
    ];
    static readonly Color MineDark = Color.FromRgb(0xFF, 0xC8, 0x3C), MineLight = Color.FromRgb(0x9A, 0x6B, 0x00), AdenLight = Color.FromRgb(0x9A, 0x73, 0x00), NakinLight = Color.FromRgb(0x80, 0x80, 0x80);
    Color Mine => _lightBg ? MineLight : MineDark;
    static readonly Color[] Others =
    [
        Color.FromRgb(0x5B, 0x8D, 0xEF), Color.FromRgb(0x5B, 0xD1, 0x8B), Color.FromRgb(0xE0, 0x6C, 0x75), Color.FromRgb(0xC6, 0x78, 0xDD),
        Color.FromRgb(0x56, 0xB6, 0xC2), Color.FromRgb(0xD1, 0x9A, 0x66), Color.FromRgb(0x98, 0xC3, 0x79),
    ];
    static readonly Color[] OthersLight = [.. Others.Select(OnLight)];
    static readonly Pen PhasePen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(160, 0xE0, 0x60, 0x60))), 1) { DashStyle = DashStyles.Dash });
    static readonly DashStyle Dashed = Frozen(new DashStyle([4, 3], 0));
    const double TimeGap = 70;   // px between the time labels (and so the time lines)

    TimeWindow _window = TimeWindow.Whole(0);
    double _length;
    Point? _drag;
    double _pressedAt;
    bool _dragged, _panning;
    (double From, double To)? _span;   // a dragged range, on the chart's seconds (user, 2026-12-06): my figures in it
    (FightRecord Record, double From, double To, SpanFigures? Figures)? _spanFigures;   // the last range's, so a redraw doesn't recount
    double _curveTop, _dpsTop, _dmgTop, _bossTop = 1;
    double _skillTop, _buffTop, _skill2Top, _buff2Top;
    const double TagH = 17, TagGap = 2, TagSample = 14, FlipAfter = 0.6, DragStart = 3;
    double? _hover;   // the cursor's x while over the view and not dragging: values at that second

    public TimelineView() => (Focusable, ClipToBounds, Cursor) = (true, true, Cursors.Cross);

    /// <summary>The chart's parts the page can switch off.</summary>
    [Flags]
    public enum ChartParts { None = 0, Dps = 1, Damage = 2, BossHp = 4, Unhittable = 8, All = Dps | Damage | BossHp | Unhittable }

    /// <summary>Whose a compared fight is: the opened character's, another of mine, or imported from another user.</summary>
    public enum CompareLook { Same, OtherCharacter, Imported }

    /// <summary>What a slot's casts draw: an icon (saved or downloaded), else, for a skill the fight knows, a chip with its key.</summary>
    public sealed record SlotFace(ImageSource? Image, RecordSkill? Skill);

    /// <summary>A fight on the chart, in its own seconds: drawn per <paramref name="Look"/>, named <paramref name="Label"/> in the
    /// legend, the lanes and the hover; <paramref name="Cap"/>: its own buff lock's cap (null: unlocked).</summary>
    public sealed record ComparedFight(FightRecord Record, CompareLook Look, string Label, IReadOnlyDictionary<SlotId, SlotFace> Icons, double? Cap);

    /// <summary>The fights to draw, the opened one first, and where each one's seconds sit (<paramref name="map"/>). The rest is the
    /// opened fight's, in its own seconds; the whole length shows, unless <paramref name="keepView"/> (the same fights drawn again, split
    /// elsewhere): then the zoom and the dragged range stay if every second still sits where it did (<see cref="ChartMap.SameAs"/>);
    /// compared fights whose axis moved show whole, with no range.</summary>
    public void Show(IReadOnlyList<ComparedFight> fights, ChartMap map, IReadOnlyList<FightRegion> regions,
        IReadOnlyList<(double From, double To)> unhittable, Func<long, double?> hpPerLine, IReadOnlyList<(double T, bool Enter)> gimmicks,
        bool keepView = false)
    {
        keepView = keepView && map.SameAs(_map);
        var (window, span) = (_window, _span);
        bool zoomed = keepView && (window.From > 0 || window.To < _length);
        var opened = fights[0].Record;
        (_hpPerLine, _gimmicks, _gimmickZones) = (hpPerLine, gimmicks, Timeline.GimmickZones(opened));
        _zoneFigures = [.. _gimmickZones.Select(z => PhaseView.Gimmick(opened, z))];
        _span = null;
        (_fights, _map, _regions, _unhittable, _bossHp) = (fights, map, regions, unhittable, BossHpGraph.Of(opened));
        _length = map.Total;
        _window = TimeWindow.Whole(_length);
        if (zoomed)
        {
            double width = Math.Min(window.Span, _length), from = Math.Clamp(window.From, 0, _length - width);
            _window = new(from, from + width);
        }
        if (keepView) _span = span;
        (_comparison, _gaps) = (null, []);   // the old fights': the caller hands the new comparison next
        MakeSlotButtons();
        InvalidateMeasure();
        InvalidateFigures();
    }

    /// <summary>What the chart draws (the page's checkboxes).</summary>
    public ChartParts Parts
    {
        get => _parts;
        set { _parts = value; InvalidateVisual(); }
    }

    /// <summary>Whether a player's curves are drawn (the page's checkboxes); the choice stays from fight to fight.</summary>
    public bool Shows(string player) => !_hiddenPlayers.Contains(player);

    public void SetShown(string player, bool on)
    {
        if (on) _hiddenPlayers.Remove(player); else _hiddenPlayers.Add(player);
        InvalidateVisual();
    }

    /// <summary>버프 적용률 isn't off (MeterSettings.BuffShare): the buff lines show their %.</summary>
    public bool BuffShareShown { get; set; } = true;

    /// <summary>Set null when 설정's key unlocks the buffs (SettingsWindow.BuffLock): no fight on the chart is capped any more.</summary>
    public double? BuffCap
    {
        set { if (value is null) _fights = [.. _fights.Select(f => f with { Cap = null })]; }
    }

    /// <summary>The header's 서포터 확인 state for a record (support-proof.plan.md phase 5); null: none shown (a dealer's).</summary>
    public Func<FightRecord, string?> ProofNote { get; set; } = _ => null;

    /// <summary>The opened fight is a 4-man raid: each buff line shows the party's share too (Timeline.PartyBuffShare).</summary>
    public bool SmallParty { get; set; }

    /// <summary>내 스킬 folded to its label.</summary>
    public bool SkillsFolded
    {
        get => _skillsFolded;
        set { if (value == _skillsFolded) return; _skillsFolded = value; InvalidateMeasure(); InvalidateVisual(); }
    }

    /// <summary>The buff lines and the 암수 line folded to one row.</summary>
    public bool BuffsFolded
    {
        get => _buffsFolded;
        set { if (value == _buffsFolded) return; _buffsFolded = value; InvalidateMeasure(); InvalidateVisual(); }
    }

    /// <summary>글자 크기: the text and the rows around it, 1 = as designed.</summary>
    public double FontScale
    {
        get => _font;
        set { if (value == _font) return; _font = value; InvalidateMeasure(); InvalidateFigures(); }
    }

    /// <summary>My lane shows my skill icons (아이콘) where there are any, else the keys (키).</summary>
    public bool UseIcons
    {
        get => _useIcons;
        set { _useIcons = value; InvalidateVisual(); }
    }

    /// <summary>The fight has icons: the [아이콘|키] switch shows under the 내 스킬 label (user, 2026-12-08: moved from the top bar).</summary>
    public bool HasIcons
    {
        get => _hasIcons;
        set { _hasIcons = value; InvalidateVisual(); }
    }

    bool _hasIcons;
    Rect _laneSwitch = Rect.Empty;   // where the switch was drawn, for the click

    /// <summary>A half of the switch clicked: true for 아이콘, false for 키.</summary>
    public event Action<bool>? IconsPicked;

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 600 : available.Width, Natural);

    double _arranging = double.NaN;   // the width being arranged: ActualWidth is the last one until the arrange returns
    double ViewW => double.IsNaN(_arranging) ? ActualWidth : _arranging;
    double PlotW => Math.Max(1, ViewW - LabelW - RightW);
    double X(double t, double offset) => LabelW + _window.X(t - offset, PlotW);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // the whole area takes the wheel and drags
        _curveH = CurveH + Math.Max(0, ActualHeight - Natural);   // spare height goes to the curves
        var fg = TextElement.GetForeground(this) ?? Brushes.Gray;
        _hoverAt = null;
        if (_fights.Count == 0) return;
        DrawAxis(dc, DrawChart(dc, fg) + Gap, fg);
    }

    double Xc(double chart) => LabelW + _window.X(chart, PlotW);
    double X(int f, double t) => Xc(_map.X(f, t));
    double XEnd(int f, double t) => Xc(_map.XEnd(f, t));
    double ChartAt(double x) => _window.From + (x - LabelW) / PlotW * _window.Span;
    /// <summary>Fight <paramref name="f"/>'s own seconds now in view (an empty stretch when none are).</summary>
    TimeWindow SeenOf(int f) => _map.Own(f, _window.From, _window.To) is var (from, to) ? new TimeWindow(from, to) : new TimeWindow(0, 0);

    /// <summary>A stretch of fight <paramref name="f"/> (its own seconds) in the plot, one piece per unbroken run: nothing lies over a gap.</summary>
    IEnumerable<(double X0, double X1)> Stretch(int f, double from, double to) =>
        _map.Spans(f, from, to).Select(s => (X0: Math.Max(LabelW, Xc(s.X0)), X1: Math.Min(LabelW + PlotW, Xc(s.X1)))).Where(s => s.X1 > s.X0);

    double DrawChart(DrawingContext dc, Brush fg)
    {
        var r = _fights[0].Record;
        var seen = SeenOf(0);
        bool zoomed = _window.From > 0 || _window.To < _length;
        double y = 0, bottom = Block;
        // date · [logo] raid [difficulty] · length (user, 2026-11-10; RaidBadgeView)
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double x = Text(dc, $"{r.StartedAt:MM-dd HH:mm} · ", new(0, y + 2), 12, fg, bold: true, width: ActualWidth);
        x += RaidBadgeView.Draw(dc, new(x, y + 1), r.Gate, null, 11 * _font, HeadH - 2, dpi);
        x += Text(dc, $"{r.Gate ?? "알 수 없음"} ", new(x, y + 2), 12, fg, bold: true, width: Math.Max(1, ActualWidth - x));
        x += RaidBadgeView.Draw(dc, new(x, y + 1), null, r.Difficulty, 11 * _font, HeadH - 2, dpi);
        x += Text(dc, $" · {Clock(r.Duration)}", new(x, y + 2), 12, fg, bold: true, width: Math.Max(1, ActualWidth - x));
        if (ProofNote(r) is { } proof) Text(dc, $" · {proof}", new(x, y + 2), 12, fg, opacity: 0.7, width: Math.Max(1, ActualWidth - x));
        y += HeadH;
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        foreach (double p in Timeline.PhaseStops(r, _gimmicks)) { double px = X(0, p); dc.DrawLine(PhasePen, new(px, y), new(px, bottom)); }
        dc.Pop();

        // Who, in what colour, with their average DPS over the seconds shown.
        var players = Timeline.DpsAverages(r, seen);
        var colours = new Dictionary<string, Color>();
        int other = 0;
        foreach (var (name, _) in players) colours[name] = name == r.Me ? Mine : OthersNow[other++ % Others.Length];
        Text(dc, "평균 DPS", new(0, y + 2), 11, fg, opacity: 0.7);
        double lx = LabelW;
        foreach (var (name, dps) in players)
        {
            // Mine also has my share of the boss's damage over the fight (내 몫, as the list shows it).
            string share = name == r.Me && r.MyShare is { } s ? $" · 기여 {s * 100:0.0}%" : "";
            dc.DrawRectangle(Frozen(new SolidColorBrush(colours[name])), null, new(lx, y + 5, 8, 8));
            string rate = SpanMath.IsSupport(r, name) ? $"{SpanMath.RateWord(true)} " : "";   // a support's figure is 조피/s (user, 2026-12-06)
            lx += 11 + Text(dc, $"{name} {rate}{AmountText.Dps(dps)}{share}", new(lx + 11, y + 1), 11, fg, bold: name == r.Me) + 12;
        }
        for (int i = 1; i < _fights.Count; i++)   // the fights compared: who and when, my average DPS and share
        {
            var c = _fights[i].Record;
            double dps = Timeline.DpsAverages(c, SeenOf(i)).FirstOrDefault(p => p.Name == c.Me).Dps;
            string share = c.MyShare is { } s ? $" · 기여 {s * 100:0.0}%" : "";
            string rate = SpanMath.IsSupport(c, c.Me) ? $"{SpanMath.RateWord(true)} " : "";
            dc.DrawRectangle(Frozen(new SolidColorBrush(FightColour(i))), null, new(lx, y + 5, 8, 8));
            lx += 11 + Text(dc, $"{_fights[i].Label} {rate}{AmountText.Dps(dps)}{share}", new(lx + 11, y + 1), 11, fg) + 12;
        }
        y += LegendH;
        DrawRegions(dc, r, y, bottom, fg);
        y += StripH;
        DrawPhases(dc, y, bottom, fg);
        DrawFigures(dc, fg);
        y += PhaseH;
        (_curveTop, _dpsTop, _dmgTop) = (y, 0, 0);
        DrawGimmickZones(dc, y, bottom);
        if (_parts.HasFlag(ChartParts.Unhittable)) DrawUnhittable(dc, y, bottom);
        DrawCurves(dc, colours, y, fg);
        if (_parts.HasFlag(ChartParts.BossHp)) DrawBossHp(dc, seen, y, fg);
        DrawGimmicks(dc, y, bottom);
        DrawEndFlags(dc, y, fg);
        y += _curveH + 8;
        y = DrawLanes(dc, 0, seen, zoomed, y, fg);
        if (Followed is { } f) DrawLanes(dc, f, SeenOf(f), zoomed, y + 6, fg);
        DrawSpan(dc, r, _curveTop, bottom, fg);
        DrawHeld(dc, bottom);
        if (_hover is { } hx && hx >= LabelW && hx <= LabelW + PlotW) DrawHover(dc, colours, hx, HeadH, bottom);
        return bottom;
    }

    /// <summary>A fight's skill row and buff lines; returns the y under them.</summary>
    double DrawLanes(DrawingContext dc, int f, TimeWindow seen, bool zoomed, double y, Brush fg)
    {
        bool second = f > 0;
        if (second) _skill2Top = y; else _skillTop = y;
        if (second ? _skills2Folded : _skillsFolded) DrawFolded(dc, second ? "비교 스킬" : "내 스킬", f, y, fg);
        else DrawSkills(dc, f, seen, y, fg);
        y += SkillRowH(second) + 4;
        if (second) _buff2Top = y; else _buffTop = y;
        string name = (second ? "비교 " : "") + (_fights[f].Record.AmsuOn ? "버프 · 암수" : "버프");
        if (second ? _buffs2Folded : _buffsFolded) DrawFolded(dc, name, f, y, fg);
        else DrawBuffs(dc, f, seen, zoomed, y, fg);
        y += BuffsH(f);
        DrawGaps(dc, f, _skillTopOf(second), y - _skillTopOf(second));
        DrawUnrecorded(dc, f, _skillTopOf(second), y - _skillTopOf(second), words: true);
        return y;
    }

    double _skillTopOf(bool second) => second ? _skill2Top : _skillTop;

    // Which fight a lane is, when more than one is on the chart: its colour and name under the label.
    void DrawWhose(DrawingContext dc, int f, double y, Brush fg)
    {
        if (!Comparing) return;
        dc.DrawRectangle(Frozen(new SolidColorBrush(FightColour(f))), null, new(0, y + 4, 8, 8));
        Text(dc, f == 0 ? "열린 전투" : _fights[f].Label, new(11, y), 10, fg, width: LabelW - 14);
    }

    // DPS solid on the left scale, 누적 피해 dashed on the right; mine drawn last, on top. Each fight's line breaks at its gaps.
    void DrawCurves(DrawingContext dc, Dictionary<string, Color> colours, double y, Brush fg)
    {
        var r = _fights[0].Record;
        var grid = Faint(fg, 0.12);
        if (r.Samples.Count == 0)   // no 전분 figures this fight: no scale to show
        {
            dc.DrawLine(grid, new(LabelW, y + _curveH - 4), new(LabelW + PlotW, y + _curveH - 4));
            Text(dc, "전분 수치 없음 (피해량 · 초당 피해량이 기록되지 않았습니다)", new(LabelW + 8, y + _curveH / 2 - 8), 11, fg, opacity: 0.6, width: PlotW - 16);
            return;
        }
        bool dps = _parts.HasFlag(ChartParts.Dps), damage = _parts.HasFlag(ChartParts.Damage);
        var (dpsPeak, dmgPeak) = Timeline.Peaks(r with { Samples = [.. r.Samples.Where(s => Shows(s.Name))] }, SeenOf(0));   // the scales fit the seconds shown, both of them, and the fights compared
        for (int i = 1; i < _fights.Count; i++)
        {
            var c = _fights[i].Record;
            var (cDps, cDmg) = Timeline.Peaks(c with { Samples = [.. c.Samples.Where(s => s.Name == c.Me)] }, SeenOf(i));
            (dpsPeak, dmgPeak) = (Math.Max(dpsPeak, cDps), Math.Max(dmgPeak, cDmg));
        }
        var (dpsStep, dpsTop) = GridScale.Values(dpsPeak);
        var (dmgStep, dmgTop) = GridScale.Values(dmgPeak);
        (_dpsTop, _dmgTop) = (dpsTop, dmgTop);
        if (dps) DrawScaleLines(dc, grid, fg, y, dpsStep, dpsTop, "/초", right: false);   // 초당 피해량 on the left
        if (damage) DrawScaleLines(dc, grid, fg, y, dmgStep, dmgTop, "", right: true);   // 피해량 on the right
        DrawTimeLines(dc, grid, y);
        Text(dc, string.Join("   ", new[] { dps ? "— 초당 피해량" : "", damage ? "┄ 피해량 (오른쪽)" : "", _parts.HasFlag(ChartParts.BossHp) ? "— 보스 HP (맨 위 100%, 빨강: 회복 · 실드)" : "" }.Where(t => t != "")),
            new(LabelW + 4, y + 2), 10, fg, opacity: 0.6, width: PlotW - 8);
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, _curveH)));
        void Curves(IEnumerable<RecordSample> samples, int f, Color colour, double dpsWidth, double dmgWidth, double opacity, DashStyle? dpsDash = null)
        {
            var mine = samples.ToList();
            var brush = Frozen(new SolidColorBrush(colour) { Opacity = opacity });
            var dpsPen = new Pen(brush, dpsWidth) { DashStyle = dpsDash ?? DashStyles.Solid, DashCap = PenLineCap.Round };
            foreach (var run in _map.Runs(f))
            {
                if (run.X > _window.To || run.End < _window.From) continue;
                double from = Math.Max(run.From, run.From + _window.From - run.X - 1), to = Math.Min(run.To, run.From + _window.To - run.X + 1);
                var near = mine.Where(s => s.T >= from && s.T <= to).ToList();
                if (near.Count < 2) continue;
                if (dps) Line(dc, near.Select(s => new Point(Xc(run.X + s.T - run.From), y + _curveH - 4 - (_curveH - 8) * s.Dps / dpsTop)), dpsPen);
                if (damage) Line(dc, near.Select(s => new Point(Xc(run.X + s.T - run.From), y + _curveH - 4 - (_curveH - 8) * s.Damage / dmgTop)), new Pen(brush, dmgWidth) { DashStyle = Dashed });
            }
        }
        foreach (var g in r.Samples.GroupBy(s => s.Name).Where(g => g.Key != r.Me && Shows(g.Key)))
            Curves(g, 0, colours.GetValueOrDefault(g.Key, OthersNow[0]), 1.2, 1, Comparing ? 0.35 : 1);
        for (int i = 1; i < _fights.Count; i++)
        {
            var (c, look, _, _, _) = _fights[i];
            Curves(c.Samples.Where(s => s.Name == c.Me), i, FightColour(i),
                look == CompareLook.Same ? 1.4 : 1.8, 1.1, 0.9, DpsDash(look));   // a dashed or dotted line a little thicker, to stay readable
        }
        if (Shows(r.Me)) Curves(r.Samples.Where(s => s.Name == r.Me), 0, colours.GetValueOrDefault(r.Me, Mine), Comparing ? 2.8 : 2, Comparing ? 2 : 1.6, 1);   // on top
        dc.Pop();
    }

    /// <summary>My casts in time order: the skill row's icons.</summary>
    static List<RecordEvent> MyCasts(FightRecord r) =>
        [.. r.Events.Where(e => e.Name == r.Me && e.Kind == RecordEventKind.사용 && Enum.IsDefined((SlotId)e.What)).OrderBy(e => e.T)];

    static void Line(DrawingContext dc, IEnumerable<Point> points, Pen pen)
    {
        var pts = points.ToList();
        var line = new StreamGeometry();
        using (var c = line.Open()) { c.BeginFigure(pts[0], false, false); c.PolyLineTo(pts.Skip(1).ToList(), true, false); }
        line.Freeze();
        dc.DrawGeometry(null, pen, line);
    }

    // My casts on one row in time order (user, 2026-11-05): each icon from its cast, 2 s wide at the zoom, over the ones before it;
    // the one under the line is drawn last, on top, so its skill can be seen.
    void DrawSkills(DrawingContext dc, int f, TimeWindow seen, double y, Brush fg)
    {
        var (r, _, _, icons, _) = _fights[f];
        bool second = f > 0;
        Text(dc, $"{Open} {(second ? "비교 스킬" : "내 스킬")}", new(0, y + 12), 11, fg, opacity: 0.8);
        DrawWhose(dc, f, y + 28 * _font, fg);
        // A [Test] fight's skills come from a class proposed from its icons, not yet confirmed in 편집 (plan, decided 3).
        bool proposedShown = !second && r.MyClassName == RecordCharacter.TestClass && r.ProposedClass is not null;
        if (proposedShown) Text(dc, $"추천 {r.ProposedClass}", new(0, y + (Comparing ? 42 : 28) * _font), 9, fg, opacity: 0.6, width: LabelW - 4);
        if (!second) DrawLaneSwitch(dc, y + (32 + (Comparing ? 14 : 0) + (proposedShown ? 12 : 0)) * _font, fg);
        dc.DrawLine(Faint(fg, 0.12), new(LabelW, y + SkillH), new(LabelW + PlotW, y + SkillH));
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, SkillH)));
        var chip = Faint(fg, 0.25).Brush;
        var casts = MyCasts(r);
        var lefts = casts.Select(e => X(f, e.T)).ToList();
        double size = IconPx;
        var places = Timeline.IconLanes(lefts, size, IconGap, LanesH);
        var hovered = LineX is { } hx ? Timeline.IconsUnder(lefts, size, hx) : [];
        var ring = PickOf(f);
        void Draw(int i)
        {
            var at = new Rect(lefts[i], y + 2 + places[i].Top, size, size);
            var slot = (SlotId)casts[i].What;
            Face(at, slot);
            if (slot == ring) dc.DrawRoundedRectangle(null, GoldRing, at, 3, 3);
        }
        void Face(Rect at, SlotId slot)
        {
            var face = _useIcons ? icons.GetValueOrDefault(slot) : null;
            if (face?.Image is { } img) { dc.DrawImage(img, at); return; }
            if (face?.Skill is { } skill)   // a key chip, coloured by kind (user, 2026-11-05; keys, 2026-12-13)
            {
                dc.DrawRoundedRectangle(KindChip(skill.Kind), null, at, 3, 3);
                Text(dc, KeyName(slot), new(at.X + 1, at.Y + 1), ChipFont(size), Brushes.White, bold: true, width: Math.Max(1, size - 2));
                return;
            }
            dc.DrawRoundedRectangle(chip, null, at, 3, 3);
            Text(dc, KeyName(slot), new(at.X + 1, at.Y + 1), ChipFont(size), fg, bold: true, width: Math.Max(1, size - 2));
        }
        var shown = Enumerable.Range(0, casts.Count).Where(i => !hovered.Contains(i) && casts[i].T >= seen.From - Timeline.IconSeconds - 1 && casts[i].T <= seen.To + 1);
        foreach (int i in shown.OrderBy(i => casts[i].What == (int?)ring)) Draw(i);   // stable: time order, the ringed ones on top
        foreach (int i in hovered) Draw(i);
        dc.Pop();
    }

    /// <summary>[아이콘|키] under the 내 스킬 label, the picked half filled; only where the fight has icons.</summary>
    void DrawLaneSwitch(DrawingContext dc, double y, Brush fg)
    {
        _laneSwitch = Rect.Empty;
        if (!_hasIcons) return;
        double left = 40 * _font, right = 24 * _font, h = 16 * _font;   // 아이콘 · 키: each half fits its word
        var box = new Rect(Tokens.Space.Gap, y, left + right, h);
        var on = Frozen(new SolidColorBrush(Mine));
        var picked = _useIcons ? new Rect(box.X, y, left, h) : new Rect(box.X + left, y, right, h);
        dc.DrawRoundedRectangle(on, null, picked, 4, 4);
        dc.DrawRoundedRectangle(null, Faint(fg, 0.45), box, 4, 4);
        var ink = _lightBg ? Brushes.White : Brushes.Black;
        void Label(string text, double x, double w, double wide, bool lit) =>
            Text(dc, text, new(x + Math.Max(0, (w - wide * _font) / 2), y + 1), 9, lit ? ink : fg, bold: lit, opacity: lit ? 1 : 0.75, width: w);
        Label("아이콘", box.X, left, 30, _useIcons);
        Label("키", box.X + left, right, 10, !_useIcons);
        _laneSwitch = box;
    }

    /// <summary>The switch's half under <paramref name="at"/>: true for 아이콘, false for 키, null off it.</summary>
    bool? LaneSwitchAt(Point at) => !_skillsFolded && _laneSwitch.Contains(at) ? at.X < _laneSwitch.X + 40 * _font : null;

    const string Open = "▾", Shut = "▸";

    /// <summary>A chip's text grows with its icon (about 10 at 24 px, 15 at 36); icons don't follow 글자 크기, so neither does it.</summary>
    double ChipFont(double size) => size * 0.42 / _font;

    // A folded part: its label after ▸, and a faint dashed line where its rows were.
    void DrawFolded(DrawingContext dc, string label, int f, double y, Brush fg)
    {
        if (Comparing) dc.DrawRectangle(Frozen(new SolidColorBrush(FightColour(f))), null, new(LabelW - 10, y + 5, 8, 8));
        Text(dc, $"{Shut} {label}", new(0, y + 1), 11, fg, opacity: 0.8);
        var pen = Faint(fg, 0.25);
        pen.DashStyle = Dashed;
        dc.DrawLine(pen, new(LabelW, y + FoldH / 2), new(LabelW + PlotW, y + FoldH / 2));
    }

    // A line per buff, lit (with a soft glow) while it was up; the label has the share of my damage dealt under it, capped by
    // this fight's own lock.
    void DrawBuffs(DrawingContext dc, int f, TimeWindow seen, bool zoomed, double y, Brush fg)
    {
        var r = _fights[f].Record;
        double? cap = _fights[f].Cap;
        bool locked = cap is not null;
        var spans = Timeline.BuffSpans(r);
        var track = new Pen(Faint(fg, 0.12).Brush, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        double top = y;
        var now = DateTime.Now;
        bool first = true;
        foreach (var (kind, buffName, color) in BuffRows)
        {
            string name = first ? $"{Open} {buffName}" : buffName;   // the first carries the ▾ that folds them all
            first = false;
            double cy = y + BuffH / 2;
            bool lineShown = BuffLock.LineShown(kind, locked, r, now), percent = BuffShareShown && BuffLock.PercentShown(kind, locked);
            string Share(TimeWindow w) => Timeline.BuffShare(r, kind, w) is { } share ? BuffLock.Figure(share, BuffLock.CapOf(kind, cap)) : BrandRecord.NotRead;
            // 낙인 not read through the fight: one N/A, no second figure for the zoomed window.
            Text(dc, !lineShown ? $"{name} (10분 뒤)" : percent ? $"{name} {Share(new TimeWindow(0, r.Duration))}" + (zoomed && BrandRecord.Shown(r, kind) ? $" ({Share(seen)})" : "") : name,
                new(0, y), 11, fg, opacity: lineShown ? 1 : 0.6);
            // A 4-man raid: the party's share (the boss HP lost under it) at the line's right end, for the window shown.
            if (percent && SmallParty && Timeline.PartyBuffShare(r, kind, zoomed ? seen : new TimeWindow(0, r.Duration)) is { } party)
                Text(dc, $"파티 {BuffLock.Figure(party, BuffLock.CapOf(kind, cap))}", new(LabelW + PlotW + 4, y), 10, fg, opacity: 0.8, width: RightW - 4);
            dc.DrawLine(track, new(LabelW, cy), new(LabelW + PlotW, cy));
            if (!lineShown) { y += BuffH; continue; }
            var glow = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B))), 9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            var lit = Frozen(new Pen(Frozen(new SolidColorBrush(color)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            foreach (var (from, to, _) in spans.Where(s => s.Kind == kind))
                foreach (var (x0, x1) in Stretch(f, from, to))
                {
                    dc.DrawLine(glow, new(x0, cy), new(x1, cy));
                    dc.DrawLine(lit, new(x0, cy), new(x1, cy));
                }
            y += BuffH;
        }
        DrawLeftOut(dc, f, top, fg);
        if (r.AmsuOn) DrawBombs(dc, f, seen, zoomed, y, fg, track);
    }

    // Left out of 버프 적용률 (Timeline.LeftOut: the boss bar unread, dead or disabled): one band in front of the buff lines,
    // the background laid over them and slashed like a disabled skill box (user, 2026-12-08), named where it is wide enough.
    void DrawLeftOut(DrawingContext dc, int f, double y, Brush fg)
    {
        var veil = LeftOutVeil;
        var hatch = _lightBg ? LeftOutHatchLight : LeftOutHatchDark;
        foreach (var (from, to) in Timeline.LeftOut(_fights[f].Record))
            foreach (var (x0, x1) in Stretch(f, from, to))
            {
                var band = new Rect(x0, y, x1 - x0, BuffRows.Length * BuffH);
                dc.PushOpacity(0.55);
                dc.DrawRectangle(veil, null, band);
                dc.Pop();
                dc.DrawRectangle(hatch, null, band);
                if (x1 - x0 >= LeftOutLabelW) Text(dc, "제외", new(x0 + 2, y), 9, fg, opacity: 0.9, width: x1 - x0 - 2);
            }
    }

    /// <summary>The page's background, for the 제외 band's veil (the theme's, else a plain light or dark).</summary>
    Brush LeftOutVeil => TryFindResource("ApplicationBackgroundBrush") as Brush ?? (_lightBg ? VeilLight : VeilDark);
    static readonly Brush VeilLight = Frozen(new SolidColorBrush(Color.FromRgb(0xF3, 0xF3, 0xF3))), VeilDark = Frozen(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)));
    static readonly Brush LeftOutHatchDark = OverlayRenderer.MakeHatch(6, Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)),
        LeftOutHatchLight = OverlayRenderer.MakeHatch(6, Color.FromArgb(0x59, 0, 0, 0));

    // The 암수 line: lit while a bomb was on the boss (암수 and 빛암 in their own shades); the label has the share of the time a
    // bomb was up and, in brackets, what the bombs added as a share of my damage (the top bar's 암수 이득 %), for the part shown.
    void DrawBombs(DrawingContext dc, int f, TimeWindow seen, bool zoomed, double y, Brush fg, Pen track)
    {
        var r = _fights[f].Record;
        var spans = Timeline.AmsuSpans(r);
        double cy = y + BuffH / 2;
        double Gain(TimeWindow w) => Timeline.BombShare(r, w) * Timeline.AmsuShare;
        var shown = zoomed && seen.Span > 0 ? seen : new TimeWindow(0, r.Duration);
        Text(dc, $"암수 {Timeline.AmsuUptime(r, shown) * 100:0}% ({Gain(shown) * 100:0.0}%)", new(0, y), 11, fg);
        dc.DrawLine(track, new(LabelW, cy), new(LabelW + PlotW, cy));
        foreach (var (from, to, kind) in spans)
            foreach (var (x0, x1) in Stretch(f, from, to))
            {
                var (_, glow, lit) = BombsNow.First(b => b.Kind == kind);
                dc.DrawLine(glow, new(x0, cy), new(x1, cy));
                dc.DrawLine(lit, new(x0, cy), new(x1, cy));
            }
    }

    static readonly Brush TipBack = Frozen(new SolidColorBrush(Color.FromArgb(235, 0x16, 0x18, 0x20)));
    static readonly Brush TipText = Frozen(new SolidColorBrush(Color.FromRgb(0xE8, 0xEA, 0xF0)));
    static readonly Pen CrossPenDark = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(150, 0xFF, 0xFF, 0xFF))), 1)), CrossPenLight = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0))), 1));
    Pen CrossPen => _lightBg ? CrossPenLight : CrossPenDark;

    enum TagLine { None, Solid, Dashed }

    /// <summary>A figure beside the line (user, 2026-11-04): its text, its ink and the style of the curve it reads.</summary>
    readonly record struct LineTag(double Y, string Text, Brush Ink, TagLine Line = TagLine.None, double? Dot = null);

    (double X, double T)? _hoverAt;   // the line's place and second this render, for its time on the axis

    // The clock under the chart: one row, or, comparing, one per fight in its own fight time (user's row 11b A).
    void DrawAxis(DrawingContext dc, double y, Brush fg)
    {
        double step = TimeStep();
        for (int f = 0; f < _fights.Count; f++)
        {
            double row = y + f * ClockRowH;
            var ink = Comparing ? Frozen(new SolidColorBrush(FightColour(f))) : fg;
            if (Comparing)
            {
                Text(dc, f == 0 ? "열린 전투" : _fights[f].Label, new(0, row + 1), 10, ink, width: LabelW - 14);
                DrawGaps(dc, f, row, ClockRowH - 1);
                DrawUnrecorded(dc, f, row, ClockRowH - 1, words: false);
            }
            foreach (var tick in _map.Ticks(f, step, ClockRestarts))
            {
                if (tick.X < _window.From || tick.X > _window.To) continue;
                Text(dc, Clock(tick.Time), new(Xc(tick.X) - 14, row + 1), Comparing ? 10.5 : AxisFont, ink, opacity: Comparing ? 1 : 0.7);
            }
        }
        if (_hoverAt is not var (hx, chart)) return;
        // The line's time on each clock row, over the labels it passes.
        for (int f = 0; f < _fights.Count; f++)
        {
            var text = Format(ClockAt(f, chart), (Comparing ? 10.5 : AxisFont) * _font, TipText, false, 200);
            double w = text.WidthIncludingTrailingWhitespace + 10, h = text.Height + 2, row = y + f * ClockRowH;
            var pen = Comparing ? new Pen(Frozen(new SolidColorBrush(FightColour(f))), 1) : new Pen(TipText, 1);
            dc.DrawRoundedRectangle(TipBack, pen, new Rect(hx - w / 2, row, w, h), 4, 4);
            dc.DrawText(text, new(hx - w / 2 + 5, row + 1));
        }
    }

    const double AxisFont = 11.5;   // the time labels (user, 2026-11-05: a little bigger than the 10 before)

    /// <summary>The seconds between the time lines and labels: the finest round step that keeps them apart.</summary>
    double TimeStep() => GridScale.Seconds(_window.Span, PlotW, TimeGap);

    // A vertical line at each time label of the opened fight, through the curves.
    void DrawTimeLines(DrawingContext dc, Pen grid, double y)
    {
        foreach (var tick in _map.Ticks(0, TimeStep(), ClockRestarts))
        {
            if (tick.X < _window.From || tick.X > _window.To) continue;
            double x = Xc(tick.X);
            dc.DrawLine(grid, new(x, y), new(x, y + _curveH));
        }
    }

    // Horizontal lines at each round step up to the scale's top, labelled on their side in the game's units (the baseline reads 0).
    void DrawScaleLines(DrawingContext dc, Pen grid, Brush fg, double y, double step, double top, string suffix, bool right)
    {
        int lines = (int)Math.Round(top / step);
        for (int k = 0; k <= lines; k++)
        {
            double v = k * step, gy = y + _curveH - 4 - (_curveH - 8) * v / top;
            dc.DrawLine(grid, new(LabelW, gy), new(LabelW + PlotW, gy));
            string label = k == 0 ? "0" : (suffix.Length > 0 ? GridScale.Label(v) : AmountText.Damage(v)) + suffix;   // DPS in 억, 피해량 as damage
            if (right) Text(dc, label, new(LabelW + PlotW + 4, gy - 7), 10, fg, opacity: 0.6, width: RightW - 4);
            else Text(dc, label, new(0, gy - 7), 10, fg, opacity: 0.6, width: LabelW - 6, right: true);
        }
    }

    static Pen Faint(Brush fg, double opacity)
    {
        var b = fg.CloneCurrentValue();
        b.Opacity = opacity;
        return new Pen(b, 1);
    }

    static string Clock(double seconds) => PhaseView.Clock(seconds);

    static readonly Brush ChipNormal = Frozen(new SolidColorBrush(Color.FromRgb(0x6B, 0x70, 0x78))),
        ChipTechnique = Frozen(new SolidColorBrush(Color.FromRgb(0x3A, 0x6F, 0xC9))), ChipAwakening = Frozen(new SolidColorBrush(Color.FromRgb(0xB8, 0x8A, 0x2E)));

    /// <summary>A name chip's fill: 일반 grey, 초각스 blue, 각성기 gold.</summary>
    static Brush KindChip(SlotGroup kind) => kind switch { SlotGroup.초각스 => ChipTechnique, SlotGroup.각성기 => ChipAwakening, _ => ChipNormal };

    /// <summary>Draws one line of text; returns its width.</summary>
    double Text(DrawingContext dc, string text, Point at, double size, Brush fg, bool bold = false, double opacity = 1, double? width = null,
        bool right = false)
    {
        var ft = Format(text, size * _font, fg, bold, width ?? (at.X < LabelW ? LabelW - 4 : 240 * _font));
        if (right) ft.TextAlignment = TextAlignment.Right;
        dc.PushOpacity(opacity);
        dc.DrawText(ft, at);
        dc.Pop();
        return ft.WidthIncludingTrailingWhitespace;
    }

    FormattedText Format(string text, double size, Brush fg, bool bold, double width) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Malgun Gothic"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, fg, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(1, width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
}
