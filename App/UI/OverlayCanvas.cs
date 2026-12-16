using System.Windows;
using GaugeOverlay.App.Platform;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>What was picked on the canvas. <c>Kind</c>: "Skills", "BuffBar", "Gauge", "Judgment", "Debuff", "Party" or
/// "Meter", "Plate" (a window's plate, not a box); <c>Debuff</c> is the debuff box's index.</summary>
public readonly record struct CanvasBox(string Kind, Part? Part, int? Debuff);

/// <summary>The game screen (a screenshot) with every overlay drawn where it stands. The wheel zooms around the cursor, a
/// drag on the picture (or a right or middle drag anywhere) pans; a window's name above it, or the plate around the boxes,
/// moves the window; a box swaps (칸 맞춤) or moves (자유 배치); only the white squares of what is picked resize it; arrow
/// keys nudge what is picked (Shift: 10 px). Every edit goes straight into the <see cref="Settings"/> it was given.</summary>
public sealed partial class OverlayCanvas : Border
{
    const double Grip = 10, ZoomStep = 1.15;
    const double Strip = OverlayWindow.StripHeight, Bleed = OverlayRenderer.Bleed;

    /// <summary>Said when a box of my window is grabbed while 편집 중 shows another 직업각인 and it can't move
    /// or resize alone (칸 맞춤's swaps still work).</summary>
    public const string PreviewNote = "다른 직업각인을 편집하는 중입니다. 칸 하나씩 옮기거나 크기를 바꾸려면 그 캐릭터로 접속하세요. 창은 지금도 옮길 수 있습니다.";

    /// <summary>Said when a box of a member drawn from a received layout is grabbed: it can't move.</summary>
    public const string ReceivedNote = "이 파티원은 보내 준 칸 배치 그대로 그려집니다. 직접 옮기려면 파티 공유 → 보내기·받기에서 '배치 받기'를 끄세요.";

    readonly Settings _live;
    Settings _s;   // what the windows draw and drags write: the live settings or 편집 중's copy (SetEdit)
    readonly CharacterService _chars;
    readonly Canvas _world = new();
    readonly System.Windows.Controls.Image _shot = new() { Stretch = Stretch.UniformToFill, ClipToBounds = true };   // placed by ShowPicture: cropped to its rect, never stretched (base-image.plan.md)
    readonly OverlayRenderer _mine, _buffs, _gauge, _debuffs, _judgment, _amsu, _raid, _ring, _support, _durability, _noncombat;
    readonly OverlayRenderer _meter;   // the DPS 미터기 as the overlay draws it; moved as a whole, never sized here (편집 모드's corner)
    readonly OverlayRenderer[] _peers;
    readonly bool _scene;
    // ponytail: the primary screen stands for the game's; take the game window's monitor when a screenshot is linked (phase D)
    readonly Rect _screen = new(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
    readonly Rectangle _grip = Handle();   // the pick's white squares: the only things a mouse drag resizes by (ShowPick)
    readonly Rectangle _gripRight = Handle(), _gripBottom = Handle();   // a picked window's edge handles, where it has two sizes
    static Rectangle Handle() => new() { Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1, Visibility = Visibility.Collapsed };
    // The picked box in the accent gold, as its chip in the inspector (user, 2026-11-12); the box under the pointer dashed white.
    readonly Rectangle _pick = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly Rectangle _hover = new() { Stroke = Brushes.White, StrokeDashArray = [6, 4], Opacity = 0.8, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    (OverlayRenderer R, Part? Part)? _picked;
    int? _pickedDebuff;   // a debuff box picked instead
    EditorView? _v, _beforeFull;
    bool _showMine = true, _showParty = true, _showOff = true;

    /// <summary>Something was picked (null: nothing), by a click or <see cref="Select"/>.</summary>
    public event Action<CanvasBox?>? Selected;

    /// <summary>A drag or nudge changed the settings.</summary>
    public event Action? Changed;

    /// <summary>Raised once per drag or nudge, before its first change: the moment to record an undo step.</summary>
    public event Action? GestureStarted;

    /// <summary>A line for the note under the canvas (<see cref="ReceivedNote"/>); null: that refusal is over.</summary>
    public event Action<string?>? Note;

    /// <summary>The ▶ preview player over the canvas's own boxes.</summary>
    internal PreviewPlayer Play { get; }

    /// <param name="scene">설정 → 기능 Map's read-only scene (OverlayCanvas.Scene.cs): <paramref name="live"/> is then a copy.</param>
    public OverlayCanvas(Settings live, CharacterService chars, bool scene = false)
    {
        (_s, _live, _chars, _scene) = (live, live, chars, scene);
        ClipToBounds = true;
        Focusable = true;   // arrow keys nudge the pick
        Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1B, 0x1F));
        _world.Children.Add(_shot);
        Panel.SetZIndex(_shot, PictureZ);
        _mine = Renderer(-1, buffs: false);
        _buffs = Renderer(-1, buffs: true);
        _gauge = Renderer(-1, buffs: false);
        _gauge.GaugeOnly = true;
        _debuffs = Renderer(-1, buffs: false);
        _debuffs.DebuffsOnly = true;
        _judgment = Renderer(-1, buffs: false);
        _judgment.JudgmentOnly = true;
        _amsu = Renderer(-1, buffs: false);
        _amsu.AmsuOnly = true;
        _support = Renderer(-1, buffs: false);
        _support.SupportOnly = true;
        _durability = Renderer(-1, buffs: false);
        _durability.DurabilityOnly = true;
        _noncombat = Renderer(-1, buffs: false);
        _noncombat.NonCombatOnly = true;
        _raid = Renderer(-1, buffs: false);
        _raid.RaidOnly = true;
        _ring = Renderer(-1, buffs: false);
        _ring.RingOnly = true;
        _peers = [.. Enumerable.Range(0, _s.Party.ShowOthersBySlot.Count).Select(i => Renderer(i, buffs: false))];
        _meter = Renderer(-1, buffs: false);   // drawn where it is saved: the editor and the previews
        _meter.MeterOnly = true;
        if (scene) _world.Children.Insert(0, _frame = ScreenFrame());   // under the screenshot and the windows
        if (_frame is not null) Panel.SetZIndex(_frame, PictureZ);
        _pick.SetResourceReference(Shape.StrokeProperty, "AccentFillColorDefaultBrush");
        _world.Children.Add(_hover);
        _world.Children.Add(_pick);
        BuildArrange();
        _world.Children.Add(_grip);
        _world.Children.Add(_gripRight);
        _world.Children.Add(_gripBottom);
        Play = new PreviewPlayer(_mine, _buffs, _gauge, _debuffs, _judgment, _amsu, _support, _durability, _raid, _ring, _meter, _noncombat);
        if (scene)   // previews play at 초당 그리기 횟수, as the overlays do (user, 2026-11-10; was a fixed 15 fps)
        {
            double frameMs = DrawSteps.FrameMs(live.DrawsPerSecond, fadeOnly: false);
            foreach (var r in _world.Children.OfType<OverlayRenderer>()) r.MinFrameMs = frameMs;
            Play.Every = TimeSpan.FromMilliseconds(frameMs);
        }
        Child = _world;
        ShowSample();

        SizeChanged += (_, _) =>
        {
            if (_v is not null && !scene || ActualWidth <= 0) return;
            if (scene)   // the scene fits round its windows at every size
            {
                _v ??= EditorView.Whole(ActualWidth, ActualHeight, _screen.Width, _screen.Height);
                _sceneFitted = false;
                Relayout();
                return;
            }
            _v = FirstView();
            ShowView();
        };
        Unloaded += (_, _) => Play.Stop();   // a running ▶ timer would keep ticking (and the canvas alive)
        WireQuickMenu();
        if (scene)
        {
            MouseDown += OnSceneDown;
            MouseMove += OnSceneMove;
            KeyDown += OnSceneKey;
            MouseLeave += (_, _) => SceneHover?.Invoke(null);
            MouseUp += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.Left) PreviewUp(play: true); };
            LostMouseCapture += (_, _) => PreviewUp(play: false);
            MouseWheel += (_, e) => { if (_pv is null) return; ZoomPreview(e.Delta > 0 ? PreviewView.ZoomStep : 1 / PreviewView.ZoomStep); e.Handled = true; };
            return;
        }
        MouseWheel += (_, e) => { var at = e.GetPosition(this); _v?.ZoomAt(at.X, at.Y, e.Delta > 0 ? ZoomStep : 1 / ZoomStep); ShowView(); };
        MouseDown += OnDown;
        MouseMove += OnMove;
        MouseLeave += (_, _) => { ShowHover(null); Cursor = null; };
        MouseUp += (_, _) => OnUp();
        LostMouseCapture += (_, _) => { ClearGuides(); if (_drag == Drag.Arrange) EndArrange(); _drag = Drag.None; };   // released, or taken away (Alt+Tab): no drag on hover
        KeyDown += OnKey;
    }

    public bool ShowMine { get => _showMine; set { _showMine = value; Relayout(); } }
    public bool ShowParty { get => _showParty; set { _showParty = value; Relayout(); } }

    /// <summary>꺼진 창: windows that are off in 설정 are drawn faint (on), or not at all and not pickable (off). Not saved.</summary>
    public bool ShowOff { get => _showOff; set { _showOff = value; Relayout(); } }

    /// <summary>정보 캔버스 (user, 2026-12-06): only the windows shown outside fights (캐릭 정보 오버레이); off, 전투 캔버스: every
    /// fight window and not those. The 기능 맵 scene draws both. A change fits the view round what is drawn now.</summary>
    public bool InfoOnly
    {
        get => _infoOnly;
        set
        {
            if (_infoOnly == value) return;
            _infoOnly = value;
            Pick(null, null);
            Relayout();
            if (!_scene && ActualWidth > 0) { _v = FirstView(); ShowView(); }
        }
    }
    bool _infoOnly;
    public bool Snap { get => _live.Overlay.LayoutSnap; set => _live.Overlay.LayoutSnap = value; }

    /// <summary>배치 = 자유 배치 (slot-layout.plan.md §5): a drag, nudge or Ctrl+arrow on a 내 스킬창 box moves or sizes that box
    /// (<see cref="BoxDragRule"/>); 칸 맞춤 swaps or inserts blocks instead.</summary>
    public bool Free => ClassProfiles.IsFree(_s, _previewTarget?.Key ?? ClassProfiles.ActiveKey(_s));

    bool MovesBox(OverlayRenderer r) => BoxDragRule.MovesBox(r == _mine || r == _buffs, Free);
    public bool LinkSizes { get => _live.Overlay.LayoutLinkSizes; set => _live.Overlay.LayoutLinkSizes = value; }

    /// <summary>크기 조절 (<see cref="OverlaySettings.LayoutResize"/>): off, no grip, handle or bar end resizes by mouse.</summary>
    public bool Resizable { get => _live.Overlay.LayoutResize; set { _live.Overlay.LayoutResize = value; ShowPick(); } }

    /// <summary>The picked box's frame and grips drawn again (크기 조절 changed by an undo or a profile switch).</summary>
    public void RefreshPick() => ShowPick();

    OverlayRenderer Renderer(int peer, bool buffs)
    {
        var r = new OverlayRenderer { Settings = _s, Peer = peer, BuffsOnly = buffs, ShowHidden = true };
        Panel.SetZIndex(r, BackZ);
        r.SizeChanged += (_, _) => { if (_picked?.R == r || _pickedDebuff is not null && r == _debuffs) ShowPick(); };   // the gold frame follows the window's size
        _world.Children.Add(r);
        return r;
    }

    PreviewTarget? _previewTarget;

    /// <summary>The 기력·충격 창 is drawn only while 편집 중 (else the character) is a class with a ring (브레이커; user, 2026-11-14).</summary>
    bool RingShown => (_previewTarget?.Class ?? _chars.ActiveClass?.Name) is { } cls && _chars.HasRing(cls);

    /// <summary>My overlay drawn as <paramref name="target"/> (편집 중's 직업각인; null: the character's), with its sample.</summary>
    public void SetTarget(PreviewTarget? target)
    {
        _previewTarget = target;
        _mine.SetTarget(target);
        _gauge.SetTarget(target);   // the gauge window draws the pick's bar too
        ShowSample();
    }

    /// <summary>Draws and drags the windows of <paramref name="target"/>: 편집 중's copy (<see cref="Settings.EditTarget"/>,
    /// which shares the live 버프 막대 and party windows) or the live settings (edit-follows-pick.plan.md, phase 4).</summary>
    public void SetEdit(Settings target)
    {
        if (ReferenceEquals(target, _s)) return;
        ReleaseMouseCapture();   // a drag must not carry on into another 직업각인's spots
        _s = target;
        foreach (var r in _world.Children.OfType<OverlayRenderer>()) r.Settings = target;
        Relayout();
    }

    /// <summary>Every box in a state worth judging (some ready, some cooling), frozen; again after the class changes.</summary>
    public void ShowSample()
    {
        var (self, peers) = DemoSnapshots.Sample(Clock.Now());
        Play.Show(PreviewPlayer.SampleFor(_chars, _previewTarget, _s.Party.FollowGameOrder));   // the meter in game order when 게임 순서 따르기 is on
        for (int i = 0; i < _peers.Length; i++) _peers[i].Update(peers[i % peers.Count], self.Snapshot.At);
    }

    // The pick's and hover's outlines: thin, but never under a floor on screen when the view is zoomed far out.
    const double PickStroke = 1.5, PickFloor = 1, HoverStroke = 0.75, HoverFloor = 0.5;

    /// <summary>An outline's width in world px: <paramref name="world"/>, at least <paramref name="floor"/> view px at this zoom.</summary>
    double Line(double world, double floor) => Math.Max(world, floor / (_v?.Scale ?? 1));

    double _shownScale = 1;   // the scale names, outlines and grips were last sized for; 1 with no view yet (ShowFaint)

    void ShowView()
    {
        if (_v is { } v) _world.RenderTransform = new MatrixTransform(v.Scale, 0, 0, v.Scale, v.OffsetX, v.OffsetY);
        _pick.StrokeThickness = Line(PickStroke, PickFloor);
        if (_shownScale != Zoom)   // they are sized in view px: every new scale sizes them again, a pan doesn't
        {
            _shownScale = Zoom;
            ZoomFaint();
            ShowPick();
        }
        ViewChanged?.Invoke();
    }

    /// <summary>The view's scale (1 = the game screen at 100%), for the zoom % pinned beside the canvas.</summary>
    public double Zoom => _v?.Scale ?? 1;
    public event Action? ViewChanged;

    /// <summary>원래 크기: the game screen at 100%, around the middle of the canvas.</summary>
    public void ActualSize()
    {
        _v?.ActualSize(ActualWidth / 2, ActualHeight / 2);
        ShowView();
    }

    /// <summary>전체 화면: the screen at 100% from the top-left (the host fills the monitor); off: the view before.</summary>
    public void FullScreen(bool on)
    {
        if (on) (_beforeFull, _v) = (_v, EditorView.FullScreen());
        else _v = _beforeFull ?? FirstView();   // none yet: the first view
        ShowView();
    }

    // ── where each overlay stands ──────────────────────────────────────────────────

    /// <summary>The window's spot (its top-left, the label strip included) on screen, the default one while unset.
    /// Bound party windows (파티 묶기) stand one under another from the first one's spot, their plates meeting.</summary>
    (double L, double T) Spot(OverlayRenderer r)
    {
        var area = Displays.WorkArea;
        static (double L, double T) Or((double L, double T) at, double left, double top) =>
            (double.IsNaN(left) ? at.L : left, double.IsNaN(top) ? at.T : top);
        // A window placed by its share (over a video, a windowed game) stands at that share of the monitor shown here.
        (double L, double T) On((double L, double T) at, double left, double top, WindowAnchor? anchor)
        {
            var (l, t) = GameAnchor.OnMonitor(left, top, anchor, new GameArea(_screen.Left, _screen.Top, _screen.Width, _screen.Height), Strip);
            return Or(at, l, t);
        }
        var def = WindowDefaults.Place(area.Left, area.Width, area.Bottom, r.DesiredSize.Width, r.DesiredSize.Height + Strip, r.Peer, r.BuffsOnly || r.GaugeOnly || r.DebuffsOnly || r.JudgmentOnly || r.AmsuOnly || r.RaidOnly || r.RingOnly || r.SupportOnly || r.DurabilityOnly);
        if (r == _mine) return On(def, _s.Overlay.Left, _s.Overlay.Top, _s.Overlay.At);
        if (r == _buffs) return On(def, _s.Buffs.Left, _s.Buffs.Top, _s.Buffs.At);
        if (r == _gauge) return On(GaugeDefault((def.Left + WindowDefaults.GaugeRight, def.Top)), _s.Gauge.Left, _s.Gauge.Top, _s.Gauge.At);
        if (r == _debuffs) return On((def.Left + WindowDefaults.DebuffsRight, def.Top), _s.Debuffs.Left, _s.Debuffs.Top, _s.Debuffs.At);   // as OverlayWindow.Replace
        if (r == _judgment) return On((def.Left + WindowDefaults.JudgmentRight, def.Top), _s.Judgment.Left, _s.Judgment.Top, _s.Judgment.At);
        if (r == _amsu) return On((def.Left + WindowDefaults.AmsuRight, def.Top), _s.Amsu.Left, _s.Amsu.Top, _s.Amsu.At);
        if (r == _support)
            return On((area.Left + area.Width * WindowDefaults.SupportHpLeftRatio - r.DesiredSize.Width / 2, area.Top + area.Height * WindowDefaults.SupportHpTopRatio - (r.DesiredSize.Height + Strip) / 2), _s.SupportHp.Left, _s.SupportHp.Top, _s.SupportHp.At);
        if (r == _durability)
            return On((area.Left + area.Width * WindowDefaults.DurabilityLeftRatio - r.DesiredSize.Width / 2, area.Top + area.Height * WindowDefaults.DurabilityTopRatio - (r.DesiredSize.Height + Strip) / 2), _s.Durability.Left, _s.Durability.Top, _s.Durability.At);
        if (r == _noncombat)   // as OverlayWindow.Replace
            return On((area.Left + WindowDefaults.NonCombatLeft, area.Top + area.Height * WindowDefaults.NonCombatTop), _s.NonCombat.Left, _s.NonCombat.Top, _s.NonCombat.At);
        if (r == _ring) return On((def.Left + WindowDefaults.GaugeRight, def.Top + WindowDefaults.RingBelow), _s.Ring.Left, _s.Ring.Top, _s.Ring.At);   // as OverlayWindow.Replace
        if (r == _raid)   // as OverlayWindow.Replace
            return On((area.Left + (area.Width - r.DesiredSize.Width) / 2 + WindowDefaults.RaidRight, area.Top + WindowDefaults.RaidTop), _s.Raids.Left, _s.Raids.Top, _s.Raids.At);
        if (r == _meter)   // as OverlayWindow.Replace
            return On((area.Left + area.Width - r.DesiredSize.Width - WindowDefaults.MeterFromRight,
                area.Bottom - WindowDefaults.AboveBottom - r.DesiredSize.Height - Strip - WindowDefaults.MeterAbove), _s.Meter.Left, _s.Meter.Top, _s.Meter.At);
        if (!_s.Party.Together) return On(def, _s.Party.ShowOthersBySlot[r.Peer].Left, _s.Party.ShowOthersBySlot[r.Peer].Top, _s.Party.ShowOthersBySlot[r.Peer].At);
        if (r.Peer == 0) return On(def, _s.Party.Left, _s.Party.Top, _s.Party.At);
        var above = _peers[r.Peer - 1];
        var (l, t) = Spot(above);
        return (l, t + PlateHeight(above));
    }

    /// <summary>Where the gauge window stands while never placed: where the plate drew the gauge (as OverlayWindow.PlaceAtHome), else <paramref name="fallback"/>.</summary>
    (double L, double T) GaugeDefault((double L, double T) fallback)
    {
        if (_mine.GaugeHome is not { } home) return fallback;
        var (l, t) = Spot(_mine);
        return (l + home.X - Bleed, t + home.Y - Bleed);
    }

    /// <summary>A gauge window never placed takes the spot and size the gauge was drawn at, and keeps them (as the game window does).
    /// Not while another 직업각인 is picked: the spot is the active character's, and the plate shows the pick's.</summary>
    void PlaceGaugeAtHome()
    {
        if (_previewTarget is not null || !_s.Apart || !double.IsNaN(_s.Gauge.Left) || _mine.GaugeHome is null || _mine.GaugeHomeScales is not { } scales) return;
        (_s.Gauge.Left, _s.Gauge.Top) = GaugeDefault((double.NaN, double.NaN));
        (_s.Gauge.Width, _s.Gauge.Height) = scales;
        _gauge.Refresh();
        _gauge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    static double PlateHeight(OverlayRenderer r) => Math.Max(0, r.DesiredSize.Height - 2 * Bleed);

    void SetSpot(OverlayRenderer r, double left, double top)
    {
        if (r == _mine) (_s.Overlay.Left, _s.Overlay.Top) = (left, top);
        else if (r == _buffs) (_s.Buffs.Left, _s.Buffs.Top) = (left, top);
        else if (r == _gauge) (_s.Gauge.Left, _s.Gauge.Top) = (left, top);
        else if (r == _debuffs) (_s.Debuffs.Left, _s.Debuffs.Top) = (left, top);
        else if (r == _judgment) (_s.Judgment.Left, _s.Judgment.Top) = (left, top);
        else if (r == _amsu) (_s.Amsu.Left, _s.Amsu.Top) = (left, top);
        else if (r == _raid) (_s.Raids.Left, _s.Raids.Top) = (left, top);
        else if (r == _ring) (_s.Ring.Left, _s.Ring.Top) = (left, top);
        else if (r == _support) (_s.SupportHp.Left, _s.SupportHp.Top) = (left, top);
        else if (r == _durability) (_s.Durability.Left, _s.Durability.Top) = (left, top);
        else if (r == _noncombat) (_s.NonCombat.Left, _s.NonCombat.Top) = (left, top);
        else if (r == _meter) (_s.Meter.Left, _s.Meter.Top) = (left, top);
        else if (_s.Party.Together)
        {
            // the stack moves as one: the first window by as much as this one is dragged
            var (l0, t0) = Spot(_peers[0]);
            var (l, t) = Spot(r);
            (_s.Party.Left, _s.Party.Top) = (l0 + left - l, t0 + top - t);
        }
        else (_s.Party.ShowOthersBySlot[r.Peer].Left, _s.Party.ShowOthersBySlot[r.Peer].Top) = (left, top);
    }

    /// <summary>The lower middle of the screen, widened to every window that is on (the DPS 미터기 stands at the right edge;
    /// user, 2026-12-03: it should show on 전투 캔버스). Windows drawn faint because they are off don't widen it.</summary>
    EditorView FirstView() => EditorView.Initial(ActualWidth, ActualHeight, _screen.Width, _screen.Height,
        All.Where(r => r.Visibility == Visibility.Visible && WindowOn(r) && !Dimmed(r)).Select(Bounds).Concat(CardBounds()));

    /// <summary>Redraws every overlay from the settings and puts it at its spot.</summary>
    public void Relayout()
    {
        bool fight = _showMine && !_infoOnly;
        _mine.Visibility = Drawn(_mine, fight);
        _buffs.Visibility = Drawn(_buffs, fight && _s.Buffs.Detached);
        _gauge.Visibility = Drawn(_gauge, fight && _s.Apart);
        _debuffs.Visibility = Drawn(_debuffs, fight);
        _raid.Visibility = Drawn(_raid, fight);
        _judgment.Visibility = Drawn(_judgment, fight);
        _amsu.Visibility = Drawn(_amsu, fight);
        _support.Visibility = Drawn(_support, fight);
        _durability.Visibility = Drawn(_durability, _infoOnly || _scene && _showMine);   // 정보 캔버스's own (and the map's scene)
        _noncombat.Visibility = Drawn(_noncombat, _infoOnly || _scene && _showMine);   // 정보 캔버스's own (and the map's scene)
        _ring.Visibility = Drawn(_ring, fight && RingShown);
        foreach (var p in _peers) p.Visibility = Drawn(p, _showParty && !_infoOnly);
        _meter.Visibility = Drawn(_meter, _s.Meter.On && !_infoOnly);   // none while 끄기; 표시 안 함 is faint and still moved
        var all = All;
        if (_scene) SceneVisibility(all);
        foreach (var r in all)
        {
            r.Refresh();
            r.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        PlaceGaugeAtHome();
        foreach (var r in all)
        {
            var (l, t) = Spot(r);
            Canvas.SetLeft(r, l - _screen.Left);
            Canvas.SetTop(r, t + Strip - _screen.Top);
        }
        if (_scene && !_sceneFitted)   // once (and on a resize): the looks cycling mustn't move the zoom
        {
            if (_pv is null) FitScene(all);
            else
            {
                _pv.Resize(ActualWidth, ActualHeight);
                _sceneFitted = true;
                ApplyView();
            }
        }
        ShowFaint(all);
        PlaceCard();
        if ((_pickedDebuff is not null ? _debuffs : _picked?.R) is { Visibility: not Visibility.Visible }) Pick(null, null);   // its window turned off or hidden
        ShowPick();
    }

    OverlayRenderer[] All => [_mine, _buffs, _gauge, _debuffs, _judgment, _amsu, _support, _durability, _noncombat, _raid, _ring, _meter, .. _peers];

    static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    // ── picking ────────────────────────────────────────────────────────────────────

    /// <summary>Picks <paramref name="box"/> as if clicked (null: nothing). A buff bar is picked in the buff window while it
    /// is detached; a party box is not picked from outside.</summary>
    public void Select(CanvasBox? box)
    {
        switch (box)
        {
            case null: Pick(null, null); break;
            case { Kind: "Debuff", Debuff: { } d }: PickDebuff(d); break;
            case { Kind: "Judgment" } b: Pick(_judgment, b.Part); break;
            case { Kind: "Amsu" } b: Pick(_amsu, b.Part); break;
            case { Kind: "Raid" } b: Pick(_raid, b.Part); break;
            case { Kind: "Ring" }: Pick(_ring, null); break;   // picked whole, as the gauge's own window
            case { Kind: "Support" }: Pick(_support, null); break;   // picked whole
            case { Kind: "Durability" }: Pick(_durability, null); break;   // picked whole
            case { Kind: "NonCombat" }: Pick(_noncombat, null); break;   // picked whole
            case { Kind: "Meter" }: Pick(_meter, null); break;   // picked whole
            case { Kind: "AppCard" } or { Kind: "Notices" }: (_picked, _pickedDebuff) = (null, null); ShowPick(); break;   // the card has no gold frame (OverlayCanvas.Card.cs)
            case { Kind: "Party" } b when _peers.Length > 0: Pick(_peers[0], b.Part); break;
            case { Kind: "BuffBar" } b when _s.Buffs.Detached: Pick(_buffs, b.Part); break;
            case { Kind: "Gauge" } when _s.Apart: Pick(_gauge, null); break;   // its own window, picked whole
            case { Kind: not "Party" } b: Pick(_mine, b.Part); break;
            default: (_picked, _pickedDebuff) = (null, null); ShowPick(); break;   // party with no member drawn: no old gold frame left
        }
        // picked from the chips or search, it may lie off the view (e.g. 암수 at the screen's left): pan just enough to show it
        // (after layout: a pick while the page opens has no view or window size yet)
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if ((_pickedDebuff is not null ? _debuffs : _picked?.R) is not { Visibility: Visibility.Visible } shown || _v is not { } v) return;
            v.PanInto(Canvas.GetLeft(shown), Canvas.GetTop(shown), shown.ActualWidth, shown.ActualHeight, ActualWidth, ActualHeight, PickMargin);
            ShowView();
        });
    }

    const double PickMargin = 24;   // view px between a window panned into view and the canvas edge

    CanvasBox Box(OverlayRenderer r, Part? part) =>
        r == _gauge ? new("Gauge", Part.게이지, null)
        : r == _judgment ? new("Judgment", part, null)
        : r == _amsu ? new("Amsu", part, null)
        : r == _raid ? new("Raid", part, null)
        : r == _ring ? new("Ring", null, null)
        : r == _support ? new("Support", null, null)
        : r == _durability ? new("Durability", null, null)
        : r == _noncombat ? new("NonCombat", null, null)
        : r == _meter ? new("Meter", null, null)
        : r.Peer >= 0 ? new("Party", part, null)
        : part is null ? new("Plate", null, null)
        : part == Part.게이지 ? new("Gauge", part, null)
        : part >= FreeLayout.FirstBuff ? new("BuffBar", part, null)
        : new("Skills", part, null);

    /// <summary>Picks a box (null part: the plate) of <paramref name="r"/>; null renderer: nothing.</summary>
    void Pick(OverlayRenderer? r, Part? part)
    {
        (_picked, _pickedDebuff) = (r is null ? null : (r, part), null);
        if (r is not null) Front(r);
        ShowPick();
        Selected?.Invoke(r is null ? null : Box(r, part));
    }

    /// <summary>Picks a debuff box (null: nothing).</summary>
    void PickDebuff(int? i)
    {
        if (i is not { } d) { Pick(null, null); return; }
        (_picked, _pickedDebuff) = (null, d);
        Front(_debuffs);
        ShowPick();
        Selected?.Invoke(new("Debuff", null, d));
    }

    /// <summary>What the white squares of the pick resize (<see cref="StartGrip"/>): the window, the picked box, the picked
    /// debuff box, or the fixed-grid bars' shared 길이 at the picked bar's end.</summary>
    enum GripFor { None, Window, Box, Debuff, BarEnd }
    GripFor _gripFor;

    /// <summary>Outlines the pick and puts its white squares (user, 2026-12-06: only they resize, so a drag meant to move never
    /// does): a window picked whole (by its name, its edge, or a one-size window) gets its corner and, with two sizes, its edges;
    /// a box its corner; a fixed-grid bar its far end. None with 크기 조절 off.</summary>
    void ShowPick()
    {
        _gripFor = GripFor.None;
        _pick.StrokeThickness = Line(PickStroke, PickFloor);
        _grip.Visibility = _gripRight.Visibility = _gripBottom.Visibility = Visibility.Collapsed;
        (OverlayRenderer? On, Rect? Rect) shown = _pickedDebuff is { } d ? (_debuffs, _debuffs.DebuffRect(d))
            : _picked is ({ } r, { } part) && !OneSize(r) ? (r, r.PartRect(part))
            : _picked is ({ } w, _) ? (w, Whole(w)) : ((OverlayRenderer?)null, (Rect?)null);   // a window picked as a whole: its plate
        var (on, rect) = shown;
        if (!Outline(_pick, on, rect) || !Resizable || on is null || rect is not { } b || on.ShowsReceivedLayout || on == _meter) return;
        if (_pickedDebuff is not null) { PutGrip(_grip, on, b.Right, b.Bottom, GripSize(b), Cursors.SizeNWSE); _gripFor = GripFor.Debuff; return; }
        if (_picked is not (_, { } picked) || OneSize(on))
        {
            if (on.Peer >= 0) return;   // a member's size is its class's
            ShowPlateHandles(on, b, Sizing(on) is { } sizing && WindowSizing.ModeOf(_s, sizing) == SizeMode.Two);
            _gripFor = GripFor.Window;
            return;
        }
        if (BarEnd(on, picked) is { } bar)
        {
            if (_drag != Drag.BarLength) _bar = bar;   // a 길이 drag keeps the bar as drawn when it began
            var (x, y) = bar.Upright ? (b.X + b.Width / 2, b.Top) : (b.Right, b.Y + b.Height / 2);
            PutGrip(_grip, on, x, y, Math.Min(Grip / (_v?.Scale ?? 1), Math.Min(b.Width, b.Height)), bar.Upright ? Cursors.SizeNS : Cursors.SizeWE);
            _gripFor = GripFor.BarEnd;
        }
        else if (BoxDraggable(on) && on != _ring)
        {
            PutGrip(_grip, on, b.Right, b.Bottom, GripSize(b), Cursors.SizeNWSE);
            _gripFor = GripFor.Box;
        }
    }

    /// <summary>Windows of one size, whose boxes don't size on their own: picking anything in them picks the window.</summary>
    bool OneSize(OverlayRenderer r) => Sizing(r) is not null || r == _support || r == _ring || r == _noncombat;

    /// <summary>The picked fixed-grid buff bar (칸 맞춤, yours): its far end sets every bar's shared 길이; null otherwise.</summary>
    (BuffKind Kind, Rect Rect, bool Upright)? BarEnd(OverlayRenderer r, Part part) =>
        r.Peer < 0 && (r == _mine || r == _buffs) && !Free && !Previewing(r) && part >= FreeLayout.FirstBuff && r.PartRect(part) is { } rect
            ? ((BuffKind)(part - FreeLayout.FirstBuff), rect, r.BuffsUpright) : null;

    /// <summary>A white square of side <paramref name="g"/> centred on (<paramref name="cx"/>, <paramref name="cy"/>) of <paramref name="on"/>.</summary>
    void PutGrip(Rectangle h, OverlayRenderer on, double cx, double cy, double g, Cursor cursor)
    {
        (h.Width, h.Height, h.StrokeThickness, h.Cursor) = (g, g, 1 / (_v?.Scale ?? 1), cursor);
        Canvas.SetLeft(h, Canvas.GetLeft(on) + cx - g / 2);
        Canvas.SetTop(h, Canvas.GetTop(on) + cy - g / 2);
        h.Visibility = Visibility.Visible;
    }

    /// <summary>The white squares on a picked window's outline: the corner, and the middle of the right and bottom edges where it has two sizes.</summary>
    void ShowPlateHandles(OverlayRenderer on, Rect plate, bool edges)
    {
        double g = Math.Min(Grip / (_v?.Scale ?? 1), Math.Min(plate.Width, plate.Height) / 3);
        PutGrip(_grip, on, plate.Right, plate.Bottom, g, Cursors.SizeNWSE);
        if (!edges) return;
        PutGrip(_gripRight, on, plate.Right, plate.Y + plate.Height / 2, g, Cursors.SizeWE);
        PutGrip(_gripBottom, on, plate.X + plate.Width / 2, plate.Bottom, g, Cursors.SizeNS);
    }

    /// <summary>A window's plate, inside its bleed.</summary>
    static Rect Whole(OverlayRenderer r) => new(Bleed, Bleed, Math.Max(0, r.ActualWidth - 2 * Bleed), Math.Max(0, r.ActualHeight - 2 * Bleed));

    /// <summary>Puts <paramref name="frame"/> 2 px round <paramref name="rect"/> of <paramref name="on"/>; hidden with no rect or on
    /// a window turned off (디버프 창). Returns whether it shows.</summary>
    static bool Outline(Rectangle frame, OverlayRenderer? on, Rect? rect)
    {
        bool visible = rect is not null && on?.Visibility == Visibility.Visible;
        frame.Visibility = Shown(visible);
        if (!visible || rect is not { } b || on is null) return false;
        (frame.Width, frame.Height) = (b.Width + 4, b.Height + 4);
        Canvas.SetLeft(frame, Canvas.GetLeft(on) + b.X - 2);
        Canvas.SetTop(frame, Canvas.GetTop(on) + b.Y - 2);
        return true;
    }

    // Layers: the picture, then the windows, the one in front above them; outlines, names, grips and the card stay at 0, over all.
    const int PictureZ = -3, BackZ = -2, FrontZ = -1;
    static readonly SolidColorBrush HoverFill = new(Color.FromArgb(0x55, 0xF2, 0xC0, 0x6B));   // a window lit from its name tag: gold, as the pick

    /// <summary>The hover frame as a lit window (solid, filled) or as the plain dashed "what a click picks" frame.</summary>
    void Light(bool on)
    {
        _hover.Fill = on ? HoverFill : null;
        _hover.StrokeDashArray = on ? null : [6, 4];
        _hover.StrokeThickness = on ? 1.25 / (_v?.Scale ?? 1) : Line(HoverStroke, HoverFloor);
        if (on) _hover.SetResourceReference(Shape.StrokeProperty, "AccentFillColorDefaultBrush");
        else _hover.Stroke = Brushes.White;
    }

    /// <summary>Brings <paramref name="r"/> over the other windows (hovering/clicking the window or its name tag), with the
    /// party windows it moves as one when 파티 묶기 binds them. It stays in front until another comes forward.</summary>
    void Front(OverlayRenderer r)
    {
        bool stack = r.Peer >= 0 && _s.Party.Together;
        foreach (var w in _world.Children.OfType<OverlayRenderer>())
        {
            int z = w == r || stack && w.Peer >= 0 ? FrontZ : BackZ;
            if (Panel.GetZIndex(w) != z) Panel.SetZIndex(w, z);
        }
    }

    /// <summary>Outlines what a click at the pointer would pick (a box, else the window), with a hand: so the canvas reads as
    /// clickable (user, 2026-11-12). Nothing while ▶ runs.</summary>
    void ShowHover(System.Windows.Input.MouseEventArgs? e)
    {
        Rect? rect = null;
        if (e is not null && TagAt(e.OriginalSource) is { R: { } named } && !Play.Running)   // a window's name: the whole window, lit and in front
        {
            Front(named);
            Light(true);
            Outline(_hover, named, Whole(named));
            ShowKeyTip(null, default);
            return;
        }
        Light(false);
        var r = e?.OriginalSource as OverlayRenderer;
        if (r is not null && e is not null && !Play.Running)
        {
            Front(r);
            var at = e.GetPosition(r);
            rect = r == _debuffs ? r.DebuffAt(at) is { } i ? r.DebuffRect(i) : Whole(r)
                : r.PartAt(at) is var (_, box) ? box : Whole(r);
        }
        Outline(_hover, r, rect);
        ShowKeyTip(r, e is null || r is null ? default : e.GetPosition(r));
    }

    /// <summary>The boxes <paramref name="r"/> draws: yours for the class shown, or a party member's for theirs; 기본's
    /// while that class follows 기본.</summary>
    ClassProfile Boxes(OverlayRenderer r) =>
        ClassProfiles.BoxesShown(_s, r.Peer < 0 ? ClassProfiles.ActiveKey(_s) : r.ClassName, member: r.Peer >= 0);

    /// <summary>The free cells a box drag on <paramref name="r"/> reads and writes: the 따로 buff window's own, else its boxes'.</summary>
    /// <remarks>Only box drags call these, and those run under <see cref="BoxDraggable"/>, so the buff window's cells are
    /// written in 자유 배치 only. No clamp: the window refits around its cells and <c>KeepStill</c> keeps the rest in place.</remarks>
    Dictionary<Part, Cell>? Cells(OverlayRenderer r) => r == _buffs ? _s.Buffs.Layout : Boxes(r).Layout;

    void SetCells(OverlayRenderer r, Dictionary<Part, Cell> cells)
    {
        if (r == _buffs) _s.Buffs.Layout = cells;
        else Boxes(r).Layout = cells;
    }
}
