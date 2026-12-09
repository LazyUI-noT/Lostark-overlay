using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Net;
using Forms = System.Windows.Forms;

namespace GaugeOverlay.App.UI;

/// <summary>Transparent, topmost, click-through window hosting <see cref="OverlayRenderer"/>: yours, or one per party
/// slot, each with its own spot and size (<see cref="IWindowPlace"/>).
/// Edit mode makes it clickable: drag to move (8 px snapping to screen edges and centre lines, Shift disables),
/// the corner handle scales it, and sample data fills every box.</summary>
public partial class OverlayWindow : Window
{
    const double SnapDistance = 8;
    internal const double StripHeight = 20;   // label row, excluded from snapping (as is the renderer's bleed)
    const double Bleed = OverlayRenderer.Bleed;

    readonly Settings _settings;
    readonly int _peer;
    readonly bool _buffs;   // the buff bars' own window (버프 막대 따로 두기)
    readonly bool _gauge;   // the 아덴 게이지's own window (따로)
    readonly bool _debuffs;   // the debuff window (디버프)
    readonly bool _judgment;   // the 단심 window (설정 → 기타)
    readonly bool _noncombat;   // the 캐릭 정보 오버레이 panel (noncombat-overlay.plan.md)
    readonly bool _amsu;   // the 암수 창
    readonly bool _raid;   // the 줄 수 창 (설정 → 레이드)
    readonly bool _meter;   // the DPS 미터기
    readonly bool _ring;   // the 기력·충격 창 (브레이커)
    readonly bool _support;   // the 체력 창 (my party's HP)
    readonly bool _durability;   // the 내구도 창 (weapon durability warning)
    Player? _player, _shown;   // live data; what is drawn (sample data in edit mode)
    bool _editMode;
    enum Drag { None, Move, Scale }
    Drag _drag;
    System.Drawing.Point _dragFrom;
    double _startLeft, _startTop;
    (double W, double H) _startSize, _startPlate, _lastSize = (double.NaN, double.NaN);

    /// <summary>The game's area in DIP while a game (or a replay's video) has been seen, else null: windows then keep their pixel
    /// spots (window-anchor.plan.md). Set by the app.</summary>
    public static Func<GameArea?> GameAreaNow { get; set; } = () => null;
    /// <summary>The size every overlay is drawn at (<see cref="GameAnchor.ScaleOf"/>, user 2026-12-05): the followed game area's
    /// height over its monitor's, 1 with no game seen. Set by the app.</summary>
    public static Func<double> ScaleNow { get; set; } = () => 1;

    /// <summary>The scale this window is drawn at now (a LayoutTransform on its content): sizes read from the renderer are times it
    /// on screen, a mouse move over it divided by it.</summary>
    double _scale = 1;

    /// <summary>Raised when edit mode ends; position and scale are already written to the settings.</summary>
    public event Action? LayoutCommitted;

    /// <param name="peer">The party slot shown (0 = "party member 1"), or -1 for yourself.</param>
    /// <param name="buffs">Your buff bars alone, in a window of their own (버프 막대 따로 두기).</param>
    /// <param name="debuffs">The debuff window: your raid debuffs and the swap count (PLAN §4 디버프).</param>
    /// <param name="judgment">The 단심 window: 심판's 30 s cycle, or its icon while ready.</param>
    /// <param name="raid">The 줄 수 창: the boss bar count, glowing at the gate's alerts (설정 → 레이드).</param>
    public OverlayWindow(Settings settings, int peer = -1, bool buffs = false, bool debuffs = false, bool judgment = false, bool raid = false, bool meter = false, bool amsu = false, bool gauge = false, bool ring = false, bool support = false, bool noncombat = false, bool durability = false)
    {
        _settings = settings;
        _peer = peer;
        InitializeComponent();
        (_buffs, _debuffs, _judgment, _raid, _meter, _amsu, _gauge, _ring) = (buffs, debuffs, judgment, raid, meter, amsu, gauge, ring);
        (_support, _noncombat, _durability) = (support, noncombat, durability);
        if (peer >= 0) Title = $"GaugeOverlay - 파티원 {peer + 1}";
        if (buffs) Title = "GaugeOverlay - 버프";
        if (gauge) Title = "GaugeOverlay - 아덴 게이지";
        if (debuffs) Title = "GaugeOverlay - 디버프";
        if (judgment) Title = "GaugeOverlay - 단심";
        if (amsu) Title = "GaugeOverlay - 암수";
        if (raid) Title = "GaugeOverlay - 레이드";
        if (meter) Title = "GaugeOverlay - DPS 미터기";
        if (ring) Title = "GaugeOverlay - 전투자원";
        if (support) Title = "GaugeOverlay - 체력 창";
        if (noncombat) Title = "GaugeOverlay - 캐릭 정보 오버레이";
        if (durability) Title = "GaugeOverlay - 내구도";
        Renderer.Settings = settings;
        Renderer.Peer = peer;
        Renderer.BuffsOnly = buffs;
        Renderer.GaugeOnly = gauge;
        Renderer.DebuffsOnly = debuffs;
        Renderer.JudgmentOnly = judgment;
        Renderer.AmsuOnly = amsu;
        Renderer.RaidOnly = raid;
        Renderer.MeterOnly = meter;
        Renderer.RingOnly = ring;
        Renderer.SupportOnly = support;
        Renderer.NonCombatOnly = noncombat;
        Renderer.DurabilityOnly = durability;
        Renderer.SizeChanged += (_, _) => FitLabel();
        ApplyScale();
        Loaded += (_, _) => PlaceInitially();
    }

    /// <summary>Dev (replay.ps1 on the main screen, user 2026-12-03): GAUGE_OVERLAYS_SCALE=k draws every overlay k times its size,
    /// the share the player shrinks the video by, so the overlays sit on a smaller video at the game's proportions. Places already
    /// follow the game area (window anchors); this adds the size. Unset, 1 or out of 0.1-1.5: as set. Debug builds with a data folder of
    /// the run's own only (GAUGE_DATA_DIR, as replay.ps1 sets), so a scaled window's spot is never saved to the user's settings.</summary>
    static readonly double? DevScale =
#if DEBUG
        Environment.GetEnvironmentVariable(GaugeOverlay.Core.Data.AppPaths.DataDirVariable) is { Length: > 0 } &&
#else
        false &&
#endif
        double.TryParse(Environment.GetEnvironmentVariable("GAUGE_OVERLAYS_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k)
        && k is >= 0.1 and <= 1.5 && k != 1 ? k : null;

    /// <summary>The windows whose size follows WindowSizing (two sizes, upright swaps); the rest scale as plates.</summary>
    SizedWindow? Sized => _ring ? SizedWindow.Ring : _gauge ? SizedWindow.Gauge : _amsu ? SizedWindow.Amsu : _judgment ? SizedWindow.Judgment : null;

    /// <summary>This window's spot and size. Looked up each time: a reset replaces the settings objects. A party
    /// member's window stands where its slot's does, at the size set for the class of whoever is shown in it.</summary>
    IWindowPlace Place => _durability ? _settings.Durability : _noncombat ? _settings.NonCombat : _support ? _settings.SupportHp : _ring ? _settings.Ring : _gauge ? _settings.Gauge : _amsu ? _settings.Amsu : _meter ? _settings.Meter : _raid ? _settings.Raids : _judgment ? _settings.Judgment : _debuffs ? _settings.Debuffs : _buffs ? _settings.Buffs : _peer < 0 ? _settings.Overlay : new MemberPlace(_settings, _peer, ShownClass);

    /// <summary>The class of the member drawn here (sample data included); null while unknown or for yourself.</summary>
    string? ShownClass => _peer < 0 ? null : Emblems.Class(_shown?.Snapshot.ClassId ?? 0)?.Name;

    /// <summary>A member window's place: the spot is the slot's, the size the member profile's (yours with 내 설정 적용
    /// 크기). Resizing the window sets the profile's own size.</summary>
    /// With 파티 묶기 the first slot's window stands at the bound spot (the others stack under it, <see cref="PlateHeight"/>).
    sealed class MemberPlace(Settings s, int peer, string? cls) : IWindowPlace
    {
        MemberProfile Read => ClassProfiles.Of(s, cls).Members;
        bool Bound => s.Party.Together && peer == 0;
        PeerDisplay Spot => s.Party.ShowOthersBySlot[peer];
        public double Left { get => Bound ? s.Party.Left : Spot.Left; set { if (Bound) s.Party.Left = value; else Spot.Left = value; } }
        public double Top { get => Bound ? s.Party.Top : Spot.Top; set { if (Bound) s.Party.Top = value; else Spot.Top = value; } }
        public WindowAnchor? At { get => Bound ? s.Party.At : Spot.At; set { if (Bound) s.Party.At = value; else Spot.At = value; } }
        public double Width { get => Read.UseMineSize ? s.Overlay.Width : Read.Width; set => Write().Width = value; }
        public double Height { get => Read.UseMineSize ? s.Overlay.Height : Read.Height; set => Write().Height = value; }

        MemberProfile Write()
        {
            var m = ClassProfiles.EditShown(s, cls).Members;
            if (m.UseMineSize) (m.UseMineSize, m.Width, m.Height) = (false, s.Overlay.Width, s.Overlay.Height);
            return m;
        }
    }

    /// <summary>The plate's height: with 파티 묶기 the next party window starts this far under this one, so the plates meet.</summary>
    public double PlateHeight => Math.Max(0, Renderer.ActualHeight - 2 * Bleed) * _scale;

    /// <summary>A plate is being moved or scaled with the mouse.</summary>
    public bool Dragging => _drag != Drag.None;

    /// <summary>True while edit mode is on.</summary>
    public bool EditMode => _editMode;

    /// <summary>New live data: yourself, or the member now in this party slot (null = nobody). Ignored on screen while
    /// edit mode shows sample data, and drawn when it ends.</summary>
    public void Update(Player? player)
    {
        _player = player;
        if (_editMode) return;
        Renderer.Update(_shown = player);
    }

    /// <summary>Call after the settings object changed.</summary>
    public void Refresh()
    {
        // The boxes stay put on screen when the gauge above them changes thickness, or a box is dragged past the others'
        // edge: the window moves by the change of the renderer's anchor, so the gauge grows upwards. Not while the size
        // changes (that resizes everything from the top-left corner), nor between the fixed grid and a free layout (the
        // anchor is a different point in each, and the switch itself leaves the boxes where they are).
        var (before, free) = (Renderer.Anchor, Renderer.IsFree);
        var size = (Place.Width, Place.Height);
        Renderer.Refresh();
        Renderer.UpdateLayout();
        var after = Renderer.Anchor;
        double dx = after.X - before.X, dy = after.Y - before.Y;
        if (free == Renderer.IsFree && IsLoaded && size == _lastSize && !double.IsNaN(dx + dy) && (dx, dy) != (0, 0))
        {
            (Left, Top) = (Left - dx * _scale, Top - dy * _scale);
            (Place.Left, Place.Top) = (Left, Top);
            UpdateLayout();   // the window's own size (SizeToContent) before the share is taken (review)
            Anchor();
            // Moved while it grew, a layered window gets a new blank surface and WPF sends it only what changed, leaving
            // the rest of the plate unpainted; a new (still transparent) background redraws the whole window.
            Background = new SolidColorBrush(Colors.Transparent);
        }
        _lastSize = size;
    }

    /// <summary>Instant switch, no animation. Leaving edit mode commits position and scale and restores click-through.</summary>
    public void SetEditMode(bool on)
    {
        if (on == _editMode) return;
        _editMode = on;
        EditChrome.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ShowLabel();
        SetClickThrough(!on);
        Redraw();
        if (on) return;
        _drag = Drag.None;
        ReleaseMouseCapture();
        Place.Left = Left;
        Place.Top = Top;
        Anchor();
        // The timer font was only capped while resizing, so a shrink and grow restores it; now the cap sticks.
        // Never below MinTimerFont: at the smallest sizes the cap is under it, and committing that would hide the
        // timer for good. Party members' boxes have no timer.
        if (_peer < 0 && !_buffs && !_gauge && !_debuffs && !_judgment && !_raid && !_meter && !_amsu && !_ring && !_support && !_noncombat && !_durability)
            _settings.Overlay.TimerFont = Math.Min(_settings.Overlay.TimerFont,
                Math.Max(OverlayRenderer.MinTimerFont, OverlayRenderer.MaxTimerFont(_settings.Overlay.Width, _settings.Overlay.Height)));
        LayoutCommitted?.Invoke();
    }

    void ShowLabel()
    {
        EditLabel.Visibility = _editMode ? Visibility.Visible : Visibility.Collapsed;
        string who = _durability ? " (내구도)" : _noncombat ? " (캐릭 정보 오버레이)" : _support ? " (체력 창)" : _ring ? " (전투자원)" : _amsu ? " (암수)" : _meter ? " (DPS 미터기)" : _raid ? " (레이드 줄 수)" : _judgment ? " (단심)" : _debuffs ? " (디버프)" : _buffs ? " (버프 막대)" : _gauge ? " (아덴 게이지)" : _peer < 0 ? "" : $" (파티원 {PartySlots.Label(_peer, _settings.Party.EffectiveNumber)} · {ShownClass ?? "기본"} 파티원 설정)";
        string end = _settings.Hotkeys.EditMode == "" ? $"단축키 ({KeyNames.Unset}) · 트레이 → 전투 → 편집 모드로 끝내기" : $"{KeyNames.Display(_settings.Hotkeys.EditMode)}로 끝내기";
        EditLabelText.Text = $"편집 중{who} · {end} · Shift: 자석 끄기";
        EditLabel.ToolTip = EditLabelText.Text;
    }

    void Redraw()
    {
        Renderer.ShowHidden = _editMode;   // sample data: a box that hides on cooldown stays faint, to be seen and dragged
        if (_editMode)
        {
            var (self, peers) = DemoSnapshots.Sample(Clock.Now(), _player?.Snapshot.AdenSlots);
            var sample = _peer < 0 ? self : peers[_peer % peers.Count];
            Renderer.Update(_shown = sample, frozenAt: sample.Snapshot.At);
        }
        else Renderer.Update(_shown = _player);
        ShowLabel();   // names the class whose settings are edited
    }

    void PlaceInitially() => Replace();

    /// <summary>Moves the window to its spot in the settings (the default spot while unset) and redraws: after the
    /// settings were replaced from outside (레이아웃 편집기 적용, a profile switch).</summary>
    public void Replace()
    {
        ApplyScale();
        var p = Place;
        var area = Displays.WorkArea;
        var (left, top) = WindowDefaults.Place(area.Left, area.Width, area.Bottom, ActualWidth, ActualHeight, _peer, _buffs || _gauge || _debuffs || _judgment || _raid || _meter || _amsu || _ring || _support || _noncombat || _durability);
        if (_gauge) left += WindowDefaults.GaugeRight;
        if (_debuffs) left += WindowDefaults.DebuffsRight;
        if (_judgment) left += WindowDefaults.JudgmentRight;
        if (_amsu) left += WindowDefaults.AmsuRight;
        if (_support) left -= WindowDefaults.AmsuRight;   // left of yours, where the 암수 창 stands on the right
        if (_ring) (left, top) = (left + WindowDefaults.GaugeRight, top + WindowDefaults.RingBelow);
        if (_meter) (left, top) = (area.Left + area.Width - ActualWidth - WindowDefaults.MeterFromRight,
            area.Bottom - WindowDefaults.AboveBottom - ActualHeight - WindowDefaults.MeterAbove);
        if (_raid) (left, top) = (area.Left + (area.Width - ActualWidth) / 2 + WindowDefaults.RaidRight, area.Top + WindowDefaults.RaidTop);
        if (_noncombat) (left, top) = (area.Left + WindowDefaults.NonCombatLeft, area.Top + area.Height * WindowDefaults.NonCombatTop);   // left side, clear of the minimap and the chat
        if (_durability) (left, top) = (area.Left + (area.Width - ActualWidth) / 2, area.Top + area.Height * WindowDefaults.DurabilityTopRatio - ActualHeight / 2);   // centred over the character
        // A placed window keeps its spot in the game: its middle's share of the game area (user, 2026-11-30), not the pixel.
        var (l, t, at) = GameAnchor.Place(p.Left, p.Top, p.At, ActualWidth, ActualHeight, GameAreaNow(), DisplayOf(p.Left, p.Top), _scale, StripHeight);
        if (!double.IsNaN(l)) (p.Left, p.Top, p.At) = (l, t, at);
        Left = double.IsNaN(l) ? left : l;
        Top = double.IsNaN(t) ? top : t;
        _lastSize = (double.NaN, double.NaN);   // not a gauge change: don't shift the window
        Refresh();
    }

    /// <summary>Draws the window at today's scale (<see cref="ScaleNow"/>; the replays' <see cref="DevScale"/> first). Not while it
    /// is being edited: a drag or a resize works at one scale.</summary>
    void ApplyScale()
    {
        double k = DevScale ?? ScaleNow();
        if (k == _scale || _drag != Drag.None) return;
        _scale = k;
        ((FrameworkElement)Content).LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k);
        // 편집 모드's label and corner handle stay their own size, to be read and grabbed over a small video (review, 2026-12-05).
        var back = k == 1 ? Transform.Identity : new ScaleTransform(1 / k, 1 / k);
        (EditLabel.LayoutTransform, ScaleHandle.LayoutTransform) = (back, back);
        ((System.Windows.Controls.Grid)Content).RowDefinitions[0].Height = new GridLength(StripHeight / k);
        FitLabel();
        UpdateLayout();
    }

    /// <summary>The label is never wider than the plate drawn (trimmed, the full text in its tooltip), so it doesn't widen the window.</summary>
    void FitLabel() => EditLabel.MaxWidth = Math.Max(0, Renderer.ActualWidth * _scale - EditLabel.Margin.Left);

    /// <summary>The monitor a window at this spot stands on (its middle), as a game area: what a spot saved before anchors was placed for.</summary>
    GameArea? DisplayOf(double left, double top)
    {
        if (double.IsNaN(left) || double.IsNaN(top)) return null;
        var (x, y) = (left + ActualWidth / 2, top + ActualHeight / 2);
        return Displays.All().FirstOrDefault(d => d.Holds(x, y)) is { } d ? new GameArea(d.Left, d.Top, d.Width, d.Height) : null;
    }

    /// <summary>The spot just moved to, as its share of the game area (no game seen: kept as pixels, anchored when one is). A drop
    /// off the game or the video is pulled back over it (user, 2026-12-05: the overlays always stand over what they read).</summary>
    void Anchor()
    {
        if (GameAreaNow() is not { Usable: true } game || double.IsNaN(Place.Left) || ActualWidth <= 0) return;
        var (l, t, at) = GameAnchor.Kept(Left, Top, ActualWidth, ActualHeight, game, _scale);
        if (l != Left || t != Top) (Left, Top, Place.Left, Place.Top) = (l, t, l, t);
        Place.At = at;
    }

    /// <summary>The gauge window, never placed (NaN): stands where the gauge was drawn on <paramref name="plate"/>, at the size it had
    /// there, and keeps that as its own spot from now on. Nothing while the plate draws no gauge (the default spot serves).</summary>
    public void PlaceAtHome(OverlayWindow plate)
    {
        if (!_gauge || !double.IsNaN(Place.Left) || !plate.IsLoaded) return;
        plate.Renderer.UpdateLayout();
        if (plate.Renderer.GaugeHome is not { } home || plate.Renderer.GaugeHomeScales is not { } scales) return;
        var p = Place;
        (p.Left, p.Top) = (plate.Left + (home.X - Bleed) * plate._scale, plate.Top + (home.Y - Bleed) * plate._scale);
        (p.Width, p.Height) = scales;
        // Where the gauge stood is a spot in the game, not a monitor's share (Replace reads a spot without a share as one).
        ApplyScale();   // at the scale it is drawn at, so its centre is the gauge's on the plate (review)
        if (GameAreaNow() is { Usable: true } game) p.At = GameAnchor.Of(p.Left, p.Top, ActualWidth, ActualHeight, game, _scale);
        Replace();
    }

    /// <summary>표시 화면: this window onto <paramref name="target"/>. Twice: crossing to a monitor of another scale, the first
    /// move lands by the old scale.</summary>
    public void MoveInto(IReadOnlyList<DisplayArea> displays, DisplayArea target)
    {
        var p = Place;
        (p.Left, p.Top) = DisplayMap.Into(p.Left, p.Top, ActualWidth, ActualHeight, displays, target);
        Replace();
        Replace();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.Set(Hwnd, ExStyle.ToolWindow | ExStyle.NoActivate, true);
        SetClickThrough(!_editMode);
        ApplyCaptureExclusion();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        // 파티 묶기: the stack moves with the first party window; the others follow it (App.StackParty).
        if (!_editMode || (_peer > 0 && _settings.Party.Together)) return;
        _drag = e.OriginalSource == ScaleHandle ? Drag.Scale : Drag.Move;
        _dragFrom = Forms.Cursor.Position;
        (_startLeft, _startTop) = (Left, Top);
        _startSize = (Place.Width, Place.Height);
        _startPlate = (Renderer.ActualWidth - 2 * Bleed, Renderer.ActualHeight - 2 * Bleed);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag == Drag.None) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var p = Forms.Cursor.Position;
        double dx = (p.X - _dragFrom.X) / dpi.DpiScaleX, dy = (p.Y - _dragFrom.Y) / dpi.DpiScaleY;
        double rx = dx / _scale, ry = dy / _scale;   // the drawn plate's own units
        switch (_drag)
        {
            case Drag.Move:
                (Left, Top) = Snap(_startLeft + dx, _startTop + dy, dpi);
                break;
            case Drag.Scale:
                // Across changes the drawn width, down the drawn height; an upright window's sizes swap (WindowSizing.Swapped).
                var place = Place;
                (place.Width, place.Height) = Sized is { } sized
                    ? WindowSizing.Resize(_settings, sized, SizeHandle.Free, _startSize, _startPlate, rx, ry)
                    : _durability
                        ? OverlayRenderer.ResizedUniform(_startSize, _startPlate, rx, ry, DurabilitySettings.MinScale, DurabilitySettings.MaxScale)
                        : OverlayRenderer.Resized(_startSize, _startPlate, rx, ry, _support ? SupportHpSettings.MinScale : OverlayRenderer.MinScale);
                Refresh();   // records the new size, so the next Refresh doesn't mistake it for a gauge change
                break;
        }
    }

    /// <summary>편집 모드: a right-click on this window or one of its boxes asks for its quick menu (canvas-quick-menu.plan.md 3).</summary>
    public event Action<string, Part?>? QuickMenuRequested;

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (!_editMode || _drag != Drag.None || QuickKind(Renderer.PartAt(e.GetPosition(Renderer))?.Part) is not { } kind) return;
        QuickMenuRequested?.Invoke(kind.Kind, kind.Part);
        e.Handled = true;
    }

    /// <summary>The quick menu's kind for this window, as the canvas names its boxes (OverlayCanvas.Box); null: none.</summary>
    (string Kind, Part? Part)? QuickKind(Part? part) =>
        _noncombat || _meter || _ring || _durability ? null
        : _support ? ("Support", null)
        : _gauge ? ("Gauge", Part.게이지)
        : _amsu ? ("Amsu", part)
        : _raid ? ("Raid", part)
        : _judgment ? ("Judgment", part)
        : _debuffs ? ("Debuff", null)
        : _peer >= 0 ? ("Party", part)
        : _buffs || part >= FreeLayout.FirstBuff ? ("BuffBar", part)
        : part is null ? ("Plate", null)
        : part == Part.게이지 ? ("Gauge", part)
        : ("Skills", part);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _drag = Drag.None;
        ReleaseMouseCapture();
    }

    /// <summary>Snaps the plate (not the transparent margins) to the screen's edges and centre lines.</summary>
    (double, double) Snap(double left, double top, DpiScale dpi)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return (left, top);
        var b = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        double sl = b.Left / dpi.DpiScaleX, sr = b.Right / dpi.DpiScaleX, st = b.Top / dpi.DpiScaleY, sb = b.Bottom / dpi.DpiScaleY;
        double k = _scale, w = (Renderer.ActualWidth - 2 * Bleed) * k, h = (Renderer.ActualHeight - 2 * Bleed) * k, b0 = Bleed * k, s0 = StripHeight;   // the label row keeps its size (ApplyScale)
        return (SnapAxis(left + b0, w, sl, sr) - b0, SnapAxis(top + s0 + b0, h, st, sb) - s0 - b0);
    }

    static double SnapAxis(double pos, double size, double min, double max)
    {
        foreach (var (edge, line) in new[] { (pos, min), (pos + size, max), (pos + size / 2, (min + max) / 2) })
            if (Math.Abs(edge - line) <= SnapDistance) return pos + line - edge;
        return pos;
    }

    nint Hwnd => new WindowInteropHelper(this).Handle;

    void SetClickThrough(bool on)
    {
        if (Hwnd != 0) WindowStyles.Set(Hwnd, ExStyle.ClickThrough, on);
    }

    /// <summary>Keeps the overlay out of screen capture (our own Desktop Duplication included) while the setting is on,
    /// so an overlay placed over the skill bar can't corrupt the readings.</summary>
    public void ApplyCaptureExclusion()
    {
        if (Hwnd != 0) WindowStyles.SetExcludeFromCapture(Hwnd, _settings.Overlay.ExcludeFromCapture);
    }

    /// <summary>Re-asserts the always-on-top z-order. A fullscreen game can end up drawn over an already-Topmost
    /// layered window, especially right after launch; call this whenever the overlay is (re)shown.</summary>
    public void BringToFront()
    {
        Topmost = false;
        Topmost = true;
    }
}
