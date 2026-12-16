using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The canvas's mouse and keys: pan, move a window, scale it, move or resize a box, resize a debuff box, drag a
/// fixed-grid buff bar's end, nudge.</summary>
public sealed partial class OverlayCanvas
{
    const double NudgeStep = 1, BigNudgeStep = 10;

    enum Drag { None, Pan, Move, Scale, Box, BoxSize, DebuffSize, BarLength, Arrange }
    Drag _drag;
    bool _gestureRaised;   // GestureStarted already said for this drag
    Point _from;
    OverlayRenderer? _target;
    (double L, double T) _startSpot;
    (double W, double H) _startSize, _startPlate;
    Part _part;
    Dictionary<Part, Cell> _startCells = [];   // the fixed grid stays null until the box really moves
    SizeHandle _handle;                        // Scale: the outline handle grabbed
    Part? _still;                            // Box, BoxSize: a box the drag doesn't move, kept where it was on screen
    Point _stillAt;
    int _debuffIndex;                                       // DebuffSize: the box dragged
    (double W, double H) _startBox, _startDrawn;           // its size setting and drawn size when the drag began
    (BuffKind Kind, Rect Rect, bool Upright) _bar;          // BarLength: the bar, as drawn when the drag began
    double _startLength, _barFull;                          // and its 길이 then, and its length drawn at 길이 1
    Cell _startPlateOnCanvas;                               // Move: the window's (or bound party stack's) plate on _world
    readonly List<Line> _guides = [];

    bool Snapping => Snap && !Keyboard.IsKeyDown(Key.LeftShift) && !Keyboard.IsKeyDown(Key.RightShift);

    IWindowPlace SizeOf(OverlayRenderer r) => r == _buffs ? _s.Buffs : r == _gauge ? _s.Gauge : r == _debuffs ? _s.Debuffs : r == _judgment ? _s.Judgment : r == _amsu ? _s.Amsu : r == _support ? _s.SupportHp : r == _durability ? _s.Durability : r == _noncombat ? _s.NonCombat : r == _raid ? _s.Raids : r == _ring ? _s.Ring : _s.Overlay;

    /// <summary>The window sized by its outline here (null: its size is set elsewhere).</summary>
    double MinScaleOf(OverlayRenderer r) => r == _support ? SupportHpSettings.MinScale : r == _durability ? DurabilitySettings.MinScale : r == _noncombat ? NonCombatSettings.MinScale : OverlayRenderer.MinScale;

    SizedWindow? Sizing(OverlayRenderer r) => r == _gauge ? SizedWindow.Gauge : r == _judgment ? SizedWindow.Judgment : r == _amsu ? SizedWindow.Amsu : r == _raid ? SizedWindow.Raid : r == _ring ? SizedWindow.Ring : null;

    void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (_drag == Drag.Arrange) { CancelArrange(); return; }   // another button mid-drag: the drag is off
        Focus();
        ShowHover(null);   // the gold pick takes over; a drag would leave the dashed frame behind
        Note?.Invoke(null);   // a new click: any refusal is over
        object source = e.OriginalSource;
        if (source is Rectangle grip && (grip == _grip || grip == _gripRight || grip == _gripBottom))
        {
            if (e.ChangedButton == MouseButton.Left && !Play.Running) { StartGrip(grip, e); return; }
            source = (_pickedDebuff is not null ? _debuffs : _picked?.R) ?? source;   // ▶ or another button: as a click on the window under it
        }
        if (e.ChangedButton == MouseButton.Left && !Play.Running && TagAt(source) is { R: { IsHitTestVisible: true } named })
        {
            Pick(named, null);   // its name moves the whole window (user, 2026-12-06)
            BeginDrag(named, e, Drag.Move);
            return;
        }
        // a right or middle drag pans anywhere, a left one on the picture (not on an overlay)
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle || e.ChangedButton == MouseButton.Left && source is not OverlayRenderer)
        {
            ClearGuides();
            (_drag, _from) = (Drag.Pan, e.GetPosition(this));
            CaptureMouse();
            if (e.ChangedButton == MouseButton.Left) Pick(null, null);   // an empty-area click picks nothing
            return;
        }
        if (e.ChangedButton != MouseButton.Left || source is not OverlayRenderer r) return;
        var at = e.GetPosition(r);
        if (r == _debuffs) PickDebuff(r.DebuffAt(at));
        else Pick(r, r.PartAt(at)?.Part);
        if (Play.Running)   // ▶: a click uses the box instead of moving it
        {
            if (_picked is ({ Peer: < 0 }, { } used)) Play.Click(used, PreviewPlayer.Gauge(_s, _chars));
            e.Handled = true;
            return;
        }
        // A drag on a window never resizes it: only the white squares of what is picked do (user, 2026-12-06; StartGrip).
        _drag = Drag.Move;
        if (r.ShowsReceivedLayout)   // a box drag would go into a layout that isn't the one drawn: the window moves
        {
            if (r.PartAt(at) is not null) Note?.Invoke(ReceivedNote);
        }
        else if (r == _debuffs) { }   // the boxes stand in a fixed row: a drag moves the window
        else if (StartArrange(r, at)) _drag = Drag.Arrange;   // 칸 맞춤: a block or bar swaps with, or inserts beside, another (편집 중's order)
        else if (Previewing(r))   // the boxes' own layout is the character's (Boxes): the window moves
        {
            if (r.PartAt(at) is not null) Note?.Invoke(PreviewNote);
        }
        else if (MovesBox(r) && r.PartAt(at) is var (part, _))   // 자유 배치 (and 파티원): the box moves on its own
        {
            _drag = Drag.Box;
            StartBoxDrag(r, part, resize: false);
        }
        BeginDrag(r, e, _drag);
    }

    /// <summary>A drag of <paramref name="r"/> begins: where it stands and its size now, the pointer captured.</summary>
    void BeginDrag(OverlayRenderer r, MouseButtonEventArgs e, Drag drag)
    {
        ClearGuides();
        (_target, _gestureRaised, _drag) = (r, false, drag);
        _from = e.GetPosition(_world);
        _startSpot = Spot(r);
        _startSize = (SizeOf(r).Width, SizeOf(r).Height);
        _startPlate = (r.ActualWidth - 2 * Bleed, r.ActualHeight - 2 * Bleed);
        _startPlateOnCanvas = MovingPlate(r);
        CaptureMouse();
        e.Handled = true;
    }

    /// <summary>A white square of what is picked (<see cref="ShowPick"/>) is grabbed: the only way a mouse drag resizes.</summary>
    void StartGrip(Rectangle grip, MouseButtonEventArgs e)
    {
        ShowPick();   // 배치, the preview or 파티 묶기 may have changed since the squares were put: what they size now
        if (grip.Visibility != Visibility.Visible) return;
        var r = _pickedDebuff is not null ? _debuffs : _picked?.R;
        if (r is null) return;
        switch (_gripFor)
        {
            case GripFor.Window:
                _handle = grip == _gripRight ? SizeHandle.Right : grip == _gripBottom ? SizeHandle.Bottom : WindowSizing.CornerOf(_s, Sizing(r));
                BeginDrag(r, e, Drag.Scale);
                break;
            case GripFor.Box when _picked?.Part is { } part:
                BeginDrag(r, e, Drag.BoxSize);
                StartBoxDrag(r, part, resize: true);
                break;
            case GripFor.Debuff when _pickedDebuff is { } i:
                _debuffIndex = i;
                _startBox = (_s.Debuffs.Box(i).Width, _s.Debuffs.Box(i).Height);
                var drawn = r.DebuffRect(i);
                _startDrawn = (drawn.Width, drawn.Height);
                BeginDrag(r, e, Drag.DebuffSize);
                break;
            case GripFor.BarEnd:
                (_startLength, _barFull) = (BarSizes.Shared(_s.Buffs), r.BarFullOf(_bar.Kind));   // 칸 맞춤: one 길이 for every bar
                BeginDrag(r, e, Drag.BarLength);
                break;
        }
    }

    /// <summary>A box drag (or nudge) of <paramref name="part"/> begins: its cells as they stand, and a box it won't move to
    /// hold the window still by (<see cref="KeepStill"/>).</summary>
    void StartBoxDrag(OverlayRenderer r, Part part, bool resize)
    {
        _part = part;
        var saved = Cells(r);
        _startCells = new(saved ?? (r == _buffs ? r.CellsAsDrawn().Where(c => c.Key >= FreeLayout.FirstBuff) : r.CellsAsDrawn()));   // the buff window keeps bars only
        if (saved is not null && !_startCells.ContainsKey(part))
            _startCells[part] = r.CellsAsDrawn()[part];   // a bar the layout predates (낙인): where FreeLayout.CellOf drew it
        var moving = resize && LinkSizes ? FreeLayout.Linked(part).Parts : [part];
        _still = r.DrawnParts.Where(q => !moving.Contains(q)).Cast<Part?>().FirstOrDefault();
        if (_still is { } p && OnCanvas(r, p) is { } at0) _stillAt = at0;
        else _still = null;
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (_drag == Drag.None)
        {
            ShowHover(e);
            Cursor = Play.Running ? null : e.OriginalSource is OverlayRenderer ? Cursors.Hand
                : TagAt(e.OriginalSource) is { R: not null } ? Cursors.SizeAll : null;   // a white square has its own
            return;
        }
        if (_drag == Drag.Pan)
        {
            var at = e.GetPosition(this);
            _v?.Pan(at.X - _from.X, at.Y - _from.Y);
            _from = at;
            ShowView();
            return;
        }
        if (_target is not { } r) return;
        var now = e.GetPosition(_world);
        double dx = now.X - _from.X, dy = now.Y - _from.Y;
        if ((dx, dy) == (0, 0)) return;
        if (_drag == Drag.Arrange) { UpdateArrange(r, e.GetPosition(r)); return; }   // its undo step is taken at the drop
        if (!_gestureRaised) { _gestureRaised = true; GestureStarted?.Invoke(); }
        switch (_drag)
        {
            case Drag.Move:
                MoveWindow(r, dx, dy);
                Changed?.Invoke();
                return;
            case Drag.DebuffSize or Drag.BarLength or Drag.Scale:
                ResizeOnCanvas(r, dx, dy);
                break;
            default:
                MoveBox(r, dx, dy, resize: _drag == Drag.BoxSize, snap: Snapping, guides: true);
                Changed?.Invoke();
                return;
        }
        Relayout();
        if (_drag == Drag.Scale)
            ShowGuides(AlignGuides.Resize(MovingPlate(r), OtherRects(r), AlignGuides.Distance, snap: false).Guides);
        Changed?.Invoke();
    }

    void ResizeOnCanvas(OverlayRenderer r, double dx, double dy)
    {
        switch (_drag)
        {
            case Drag.DebuffSize:
                var sized = _s.Debuffs.Box(_debuffIndex);
                (sized.Width, sized.Height) = BarSizes.DebuffResized(_startBox, _startDrawn, dx, dy);
                break;
            case Drag.BarLength:
                _s.Buffs.SharedLength = _bar.Upright ? BarSizes.LengthDragged(_startLength, _bar.Rect.Height, _barFull, -dy)
                    : BarSizes.LengthDragged(_startLength, _bar.Rect.Width, _barFull, dx);
                break;
            case Drag.Scale:
                var place = SizeOf(r);
                (place.Width, place.Height) = Sizing(r) is { } sw ? WindowSizing.Resize(_s, sw, _handle, _startSize, _startPlate, dx, dy)
                    : r == _durability ? OverlayRenderer.ResizedUniform(_startSize, _startPlate, dx, dy, DurabilitySettings.MinScale, DurabilitySettings.MaxScale)
                    : OverlayRenderer.Resized(_startSize, _startPlate, dx, dy, MinScaleOf(r));
                break;
        }
    }

    void MoveWindow(OverlayRenderer r, double dx, double dy)
    {
        var moved = _startPlateOnCanvas with { X = _startPlateOnCanvas.X + dx, Y = _startPlateOnCanvas.Y + dy };
        var aligned = AlignGuides.Move(moved, OtherRects(r), AlignGuides.Distance, Snapping);
        SetSpot(r, _startSpot.L + (aligned.Rect.X - _startPlateOnCanvas.X), _startSpot.T + (aligned.Rect.Y - _startPlateOnCanvas.Y));
        Relayout();
        ShowGuides(aligned.Guides);
    }

    /// <summary>The box being dragged, <paramref name="dx"/>, <paramref name="dy"/> from where it started.</summary>
    void MoveBox(OverlayRenderer r, double dx, double dy, bool resize, bool snap, bool guides = false)
    {
        var scale = BoxDragScale(r, resize);
        var cells = FreeLayout.Drag(_startCells, r.DrawnParts, _part, dx, dy, scale, resize, snap, link: LinkSizes);
        SetCells(r, cells);
        Relayout();
        KeepStill(r);
        if (!guides || OnCanvasRect(r, _part) is not { } drawn) return;
        var crossOthers = OtherRects(r);
        if (snap && (resize || _still is not null) && CrossSnapCells(r, dx, dy, scale, resize, cells, ToCell(drawn), crossOthers) is { } snapped)
        {
            SetCells(r, snapped);
            Relayout();
            KeepStill(r);
            if (OnCanvasRect(r, _part) is not { } after) return;
            drawn = after;
        }
        var moving = resize && LinkSizes ? FreeLayout.Linked(_part).Parts : [_part];
        var others = BoxGuideOthers(r, moving, crossOthers);
        var aligned = resize ? AlignGuides.Resize(ToCell(drawn), others, AlignGuides.Distance, snap: false)
            : AlignGuides.Move(ToCell(drawn), others, AlignGuides.Distance, snap: false);
        ShowGuides(aligned.Guides);
    }

    (double X, double Y) BoxDragScale(OverlayRenderer r, bool resize)
    {
        var scale = r.CellScale;
        if (!resize || _part < FreeLayout.FirstBuff || !_startCells.TryGetValue(_part, out var cell)) return scale;
        // The bar is drawn at its cell × 길이 × 두께: grow the cell so the drawn corner follows the pointer.
        var bar = _s.Buffs.Of((BuffKind)(_part - FreeLayout.FirstBuff));
        var (fx, fy) = BarSizes.DragFactors(cell, BarSizes.Length(bar), BarSizes.Thickness(bar));
        return (scale.X * fx, scale.Y * fy);
    }

    /// <summary>Snaps the dragged box across windows on any axis <see cref="FreeLayout.Drag"/> did not already snap inside
    /// <paramref name="r"/> (so a same-window <see cref="FreeLayout.Gap"/> snap is never pulled onto the neighbour's edge).</summary>
    Dictionary<Part, Cell>? CrossSnapCells(OverlayRenderer r, double dx, double dy, (double X, double Y) scale,
        bool resize, Dictionary<Part, Cell> cells, Cell drawn, IReadOnlyList<Cell> others)
    {
        var raw = FreeLayout.Drag(_startCells, r.DrawnParts, _part, dx, dy, scale, resize, snap: false, link: LinkSizes)[_part];
        var cur = cells[_part];
        bool intraX = resize ? cur.W != raw.W : cur.X != raw.X;
        bool intraY = resize ? cur.H != raw.H : cur.Y != raw.Y;
        if (intraX && intraY) return null;
        var cross = resize ? AlignGuides.Resize(drawn, others, AlignGuides.Distance, snap: true)
            : AlignGuides.Move(drawn, others, AlignGuides.Distance, snap: true);
        double sx = intraX ? 0 : resize ? cross.Rect.W - drawn.W : cross.Rect.X - drawn.X;
        double sy = intraY || resize && _part == Part.게이지 ? 0 : resize ? cross.Rect.H - drawn.H : cross.Rect.Y - drawn.Y;
        if ((sx, sy) == (0, 0)) return null;
        if (!resize) return new(cells) { [_part] = cur with { X = cur.X + sx / scale.X, Y = cur.Y + sy / scale.Y } };
        return FreeLayout.Resize(_startCells, _part, cur.W + sx / scale.X, cur.H + sy / scale.Y, LinkSizes);
    }

    void OnUp()
    {
        ClearGuides();
        if (_drag == Drag.Arrange) FinishArrange();
        if (_drag == Drag.DebuffSize) Selected?.Invoke(new("Debuff", null, _debuffIndex));   // its sliders show the new size
        ReleaseMouseCapture();
    }

    bool SameDragWindow(OverlayRenderer moving, OverlayRenderer w) =>
        w == moving || moving.Peer >= 0 && _s.Party.Together && w.Peer >= 0;

    static Cell PlateOnCanvas(OverlayRenderer r) =>
        new(Canvas.GetLeft(r) + Bleed, Canvas.GetTop(r) + Bleed,
            Math.Max(0, r.DesiredSize.Width - 2 * Bleed), Math.Max(0, r.DesiredSize.Height - 2 * Bleed));

    Cell MovingPlate(OverlayRenderer r)
    {
        var plates = All.Where(w => w.Visibility == Visibility.Visible && SameDragWindow(r, w))
            .Select(PlateOnCanvas).Where(p => p.W > 0 && p.H > 0).ToList();
        if (plates.Count == 0) return PlateOnCanvas(r);
        double x = plates.Min(p => p.X), y = plates.Min(p => p.Y);
        return new(x, y, plates.Max(p => p.Right) - x, plates.Max(p => p.Bottom) - y);
    }

    List<Cell> OtherRects(OverlayRenderer moving)
    {
        var rects = new List<Cell>();
        foreach (var w in All)
        {
            if (w.Visibility != Visibility.Visible || SameDragWindow(moving, w)) continue;
            var plate = PlateOnCanvas(w);
            if (plate.W > 0 && plate.H > 0) rects.Add(plate);
            if (w == _debuffs)
            {
                double wl = Canvas.GetLeft(w), wt = Canvas.GetTop(w);
                for (int i = 0; i < _s.Debuffs.Boxes.Count; i++)
                    if (w.DebuffRect(i) is { Width: > 0, Height: > 0 } b) rects.Add(new(wl + b.X, wt + b.Y, b.Width, b.Height));
            }
            else
            {
                foreach (var p in w.DrawnParts)
                    if (OnCanvasRect(w, p) is { Width: > 0, Height: > 0 } b) rects.Add(ToCell(b));
            }
        }
        return rects;
    }

    List<Cell> BoxGuideOthers(OverlayRenderer r, IReadOnlyList<Part> moving, List<Cell> crossOthers)
    {
        var rects = new List<Cell>(crossOthers);
        foreach (var p in r.DrawnParts)
            if (!moving.Contains(p) && OnCanvasRect(r, p) is { Width: > 0, Height: > 0 } b) rects.Add(ToCell(b));
        return rects;
    }

    void ShowGuides(IReadOnlyList<Guide> guides)
    {
        ClearGuides();
        if (guides.Count == 0) return;
        double stroke = 1 / (_v?.Scale ?? 1);
        foreach (var g in guides)
        {
            var line = new Line
            {
                X1 = g.Vertical ? g.At : g.From,
                X2 = g.Vertical ? g.At : g.To,
                Y1 = g.Vertical ? g.From : g.At,
                Y2 = g.Vertical ? g.To : g.At,
                Stroke = Brushes.White,
                StrokeThickness = stroke,
                StrokeDashArray = [4, 3],
                IsHitTestVisible = false,
            };
            _guides.Add(line);
            _world.Children.Add(line);
        }
    }

    void ClearGuides()
    {
        foreach (var line in _guides) _world.Children.Remove(line);
        _guides.Clear();
    }

    /// <summary>Arrow keys nudge the picked box, or the window when its plate is picked (Shift: 10 px). With Ctrl they resize it
    /// instead: ← and ↑ grow it that way, → and ↓ shrink it (<see cref="ResizeByKey"/>); a one-size window as a whole.</summary>
    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _drag == Drag.Arrange) { CancelArrange(); e.Handled = true; return; }
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? BigNudgeStep : NudgeStep;
        var arrow = e.Key switch { Key.Left => ArrowKey.Left, Key.Right => ArrowKey.Right, Key.Up => ArrowKey.Up, Key.Down => ArrowKey.Down, _ => ArrowKey.None };
        (double dx, double dy) = KeyResize.Arrow(arrow, step);
        if ((dx, dy) == (0, 0) || _drag != Drag.None || Play.Running) return;
        e.Handled = true;
        OverlayRenderer? r = _pickedDebuff is not null ? _debuffs : _picked?.R;
        if (r is null || r.Visibility != Visibility.Visible) return;
        GestureStarted?.Invoke();
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ResizeByKey(r, arrow, step);
            Changed?.Invoke();
            return;
        }
        if (_pickedDebuff is null && _picked?.Part is { } part && BoxDraggable(r))
        {
            StartBoxDrag(r, part, resize: false);
            MoveBox(r, dx, dy, resize: false, snap: false);
        }
        else
        {
            var (l, t) = Spot(r);
            SetSpot(r, l + dx, t + dy);
            Relayout();
        }
        Changed?.Invoke();
    }

    /// <summary>Ctrl+arrow (<paramref name="key"/>, <paramref name="step"/> long): the picked debuff box, free-layout box or window
    /// grows towards ← and ↑ and shrinks with → and ↓, its right or bottom edge kept still on that axis (user, 2026-11-13).</summary>
    void ResizeByKey(OverlayRenderer r, ArrowKey key, double step)
    {
        var (gx, gy) = KeyResize.Grow(key, step);   // decision S30: ← and ↑ grow
        if (_pickedDebuff is { } i)
        {
            // the row's boxes stand from the left, tops level: keeping this box's far edge would move the others, so only the sizes follow the arrows
            var drawn = r.DebuffRect(i);
            var box = _s.Debuffs.Box(i);
            (box.Width, box.Height) = BarSizes.DebuffResized((box.Width, box.Height), (drawn.Width, drawn.Height), gx, gy);
            Relayout();
            return;
        }
        if (r.Peer >= 0 || r == _meter) return;   // a member's size is its class's; the 미터기's is 편집 모드's corner
        if (_picked?.Part is { } part && BoxDraggable(r))
        {
            var sized = LinkSizes ? FreeLayout.Linked(part).Parts : [part];   // linked sizes all grow
            var before = sized.Select(p => (p, OnCanvasRect(r, p))).ToList();
            StartBoxDrag(r, part, resize: true);
            MoveBox(r, gx, gy, resize: true, snap: false);
            foreach (var (p, was) in before)   // each grew from its top-left: move it back so its far edge stays
            {
                if (was is not { } b || OnCanvasRect(r, p) is not { } a) continue;
                StartBoxDrag(r, p, resize: false);
                MoveBox(r, gx != 0 ? b.Right - a.Right : 0, gy != 0 ? b.Bottom - a.Bottom : 0, resize: false, snap: false);
            }
            return;
        }
        var place = SizeOf(r);
        var (start, plate) = ((place.Width, place.Height), (r.ActualWidth - 2 * Bleed, r.ActualHeight - 2 * Bleed));
        var (old, (l, t)) = (r.DesiredSize, Spot(r));   // the spot before: a default one moves with the size
        (place.Width, place.Height) = Sizing(r) is { } w ? WindowSizing.ByKey(_s, w, start, plate, gx, gy)
            : r == _durability ? OverlayRenderer.ResizedUniform(start, plate, gx, gy, DurabilitySettings.MinScale, DurabilitySettings.MaxScale)
            : OverlayRenderer.Resized(start, plate, gx, gy, MinScaleOf(r));
        Relayout();
        // the window grew from its top-left: move it back so its far edge stays
        SetSpot(r, l + (gx != 0 ? old.Width - r.DesiredSize.Width : 0), t + (gy != 0 ? old.Height - r.DesiredSize.Height : 0));
        Relayout();
    }

    /// <summary>The plate is drawn from its top-left box, so a box dragged above or left of the others would push them
    /// down or right; the window moves back by as much, as <see cref="OverlayWindow.Refresh"/> does with its anchor.</summary>
    /// <summary>A drag, nudge or grip on <paramref name="r"/> works on one box (not the whole window): 내 칸 and the 따로 buff
    /// window under 자유 배치 (<see cref="MovesBox"/>), never the one-size windows, a received layout or a preview.</summary>
    bool BoxDraggable(OverlayRenderer r) =>
        MovesBox(r) && r != _gauge && r != _judgment && r != _amsu && r != _support && r != _durability && r != _noncombat && r != _raid && !r.ShowsReceivedLayout && !Previewing(r);

    void KeepStill(OverlayRenderer r)
    {
        if (_still is not { } p || OnCanvas(r, p) is not { } at) return;
        double dx = at.X - _stillAt.X, dy = at.Y - _stillAt.Y;
        if ((dx, dy) == (0, 0)) return;
        var (l, t) = Spot(r);
        SetSpot(r, l - dx, t - dy);
        Relayout();
    }

    /// <summary>A white square's size: <see cref="Grip"/> on screen at any zoom, at most half the box.</summary>
    double GripSize(Rect box) => Math.Min(Grip / (_v?.Scale ?? 1), Math.Min(box.Width, box.Height) / 2);


    /// <summary>My window drawn as another 직업각인 (편집 중): its boxes are that one's sample, but a drag would write the
    /// character's layout (<see cref="Boxes"/>), so boxes don't drag; the window still moves.</summary>
    bool Previewing(OverlayRenderer r) => r == _mine && _previewTarget is not null;

    static Point? OnCanvas(OverlayRenderer r, Part p) => OnCanvasRect(r, p)?.TopLeft;

    static Rect? OnCanvasRect(OverlayRenderer r, Part p) =>
        r.PartRect(p) is { } rect ? new Rect(Canvas.GetLeft(r) + rect.X, Canvas.GetTop(r) + rect.Y, rect.Width, rect.Height) : null;
}
