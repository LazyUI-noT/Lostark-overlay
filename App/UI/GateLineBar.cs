using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiBuild;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>One gate's lines on its HP bar (설정 → 레이드 and 타임라인): a marker per line. Drag or arrow keys move it, a
/// click on an empty spot adds one, a double click or Enter edits its memo, the right click or Menu key opens its menu. A drag is
/// saved on release. Core decides (<see cref="GateBar"/>, <see cref="GateLines"/>); this draws.</summary>
internal sealed class GateLineBar : StackPanel
{
    readonly Func<RaidSettings> _raids;
    readonly RaidGate _gate;
    readonly string _focusKey;   // prefix of a marker's focus key, one per page and gate
    readonly Action _changed;    // saves (and may rebuild the whole page)
    readonly Track _track;
    readonly StackPanel _editor = new() { Orientation = Orientation.Horizontal, Margin = new(0, Tokens.Space.Tight, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Hair, 0, 0), Visibility = Visibility.Collapsed };
    readonly Button _reset = new() { Content = "기본값으로", HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "이 관문의 줄을 모두 처음 상태로 되돌립니다. 직접 추가한 줄은 지워집니다." };
    Action<bool>? _close;   // closes the open memo box, saving its text or not
    IReadOnlyList<GateLine> _shown = [];

    internal string GateId => _gate.Id;

    /// <param name="off">Why the bar can't be used (greyed, with this line), or null.</param>
    public GateLineBar(Func<RaidSettings> raids, RaidGate gate, string page, Action changed, string? off = null)
    {
        (_raids, _gate, _changed) = (raids, gate, changed);
        _focusKey = $"line:{page}:{gate.Id}:";
        _track = new(this);
        AutomationProperties.SetName(this, $"{RaidData.Label(gate)} 줄");
        Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Gap);
        _reset.Click += (_, _) => { _close?.Invoke(false); GateBar.ResetAll(_raids(), _gate); Say(null); Saved(null); };
        Children.Add(_track);
        Children.Add(_editor);
        Children.Add(_note);
        Children.Add(_reset);
        if (off is not null)
        {
            (_track.IsEnabled, _reset.IsEnabled, _track.Opacity) = (false, false, 0.45);
            Children.Insert(0, Muted(new TextBlock { Text = off, TextWrapping = TextWrapping.Wrap }));
        }
        _off = off is not null;
        Fill();
        // Edited on the other page meanwhile: what is shown is what is saved.
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) Fill(); };
        // A rebuilt page: the old bar saves its open memo box after this one was filled (Unloaded), so look once more.
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => { if (!_shown.SequenceEqual(Lines())) Fill(); }, DispatcherPriority.Background);
    }

    readonly bool _off;

    IReadOnlyList<GateLine> Lines() => GateLines.Of(_gate, _raids());

    void Fill()
    {
        var lines = _shown = Lines();
        _track.Fill(lines);
        _reset.IsEnabled = !_off && GateBar.Edited(_raids(), _gate);
        if (lines.Count == 0) Say("아직 줄이 없습니다. 막대를 눌러 추가하세요.");
    }

    void Say(string? text)
    {
        _note.Text = text ?? "";
        _note.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>After a change: redraw, give the marker <paramref name="focus"/> the keyboard again, save.</summary>
    void Saved(string? focus)
    {
        focus ??= _track.Focused;   // tabbed to a marker meanwhile: it keeps the keyboard through the redraw
        if (focus is not null) FocusAfterRebuild(_focusKey + focus);
        Fill();
        _changed();
    }

    /// <summary>Runs a change; a refusal is told under the bar.</summary>
    bool Apply(LineRefusal? refusal, string? focus, int? number = null)
    {
        Say(refusal is { } r ? GateBar.Why(r, _gate, number) : null);
        if (refusal is null) Saved(focus);
        return refusal is null;
    }

    void Move(string key, int number)
    {
        if (Lines().FirstOrDefault(l => l.Key == key)?.Line == number) { Say(null); Fill(); return; }
        if (!Apply(GateLines.Move(_raids(), _gate, key, number), key, number)) Fill();   // the dragged marker goes back
    }

    void Add(int number)
    {
        var refusal = GateLines.Add(_raids(), _gate, number, out var key);
        Apply(refusal, key, number);
    }

    void EditMemo(string key)
    {
        _close?.Invoke(true);
        if (Lines().FirstOrDefault(l => l.Key == key) is not { } line) return;
        var box = new TextBox { Text = line.Memo ?? "", MaxLength = GateLines.MemoLength, MinWidth = 260, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = $"{GateLines.MemoLength}자까지. Enter로 저장, Esc로 취소." };
        string name = $"{GateBar.Name(_gate, line.Line, line.Place)} 메모";
        AutomationProperties.SetName(box, name);
        bool done = false;
        void Close(bool save, bool refocus = false)
        {
            if (done) return;
            done = true;
            if (_editor.Children.Contains(box))
            {
                _close = null;
                _editor.Visibility = Visibility.Collapsed;
                _editor.Children.Clear();
            }
            if (save && (box.Text.Trim() is var text) && text != (line.Memo ?? "")) Apply(GateLines.SetMemo(_raids(), _gate, key, text), refocus ? key : null);
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            Close(e.Key == Key.Enter, refocus: true);
            _track.Focus(key);
        };
        // Another window in front and the box's own menu (붙여넣기) keep it open.
        box.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not null && !OwnMenu(e.NewFocus, box)) AfterClick(() => Close(true)); };
        box.Unloaded += (_, _) => Close(true);   // the page was rebuilt or left mid-typing
        _editor.Children.Clear();
        _editor.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        _editor.Children.Add(box);
        _editor.Visibility = Visibility.Visible;
        _close = save => Close(save);
        // After the double click or the menu has closed, so it keeps the keyboard.
        Dispatcher.BeginInvoke(() => { box.Focus(); box.SelectAll(); }, DispatcherPriority.Input);
    }

    /// <summary>Runs it once the mouse button that took the keyboard is up: saving rebuilds the markers or the page, which
    /// would swallow that click.</summary>
    void AfterClick(Action act)
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed) { Dispatcher.BeginInvoke(act, DispatcherPriority.Background); return; }
        var wait = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        wait.Tick += (_, _) =>
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed) return;
            wait.Stop();
            act();
        };
        wait.Start();
    }

    static bool OwnMenu(IInputElement focus, TextBox box)
    {
        for (var d = focus as DependencyObject; d is not null; d = LogicalTreeHelper.GetParent(d))
            if (d is ContextMenu menu) return menu.PlacementTarget == box;
        return false;
    }

    ContextMenu Menu(GateLine line)
    {
        var menu = new ContextMenu();
        string key = line.Key;
        MenuItem Item(string header, Action? click, bool? check = null, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled, IsCheckable = check is not null, IsChecked = check == true };
            if (click is not null) item.Click += (_, _) => click();
            return item;
        }
        menu.Items.Add(Item("알림", () => Apply(GateLines.SetAlert(_raids(), _gate, key, !line.Flash), key), line.Flash, line.Line is not null));
        menu.Items.Add(Item("타임라인", () => Apply(GateLines.SetTimeline(_raids(), _gate, key, !line.Timeline), key), line.Timeline));
        menu.Items.Add(Item("메모 쓰기", () => EditMemo(key)));
        menu.Items.Add(new Separator());
        menu.Items.Add(line.Own
            ? Item("삭제", () => Apply(GateLines.Delete(_raids(), _gate, key), null))
            : Item("기본값", () => Apply(GateLines.Reset(_raids(), _gate, key), key, line.ShippedLine), enabled: line.Edited));
        return menu;
    }

    /// <summary>What a marker says when hovered and to a screen reader.</summary>
    string Tip(GateLine l)
    {
        string kind = l.Kind switch { LineKind.A => " · 맵 변화", LineKind.B => " · 컷신", LineKind.C => " · 기믹", _ => "" };
        string alert = l.Line is null ? "" : $" · 알림 {(l.Flash ? "켜짐" : "꺼짐")}";
        string memo = l.Memo is null ? "" : $"\n메모: {l.Memo}";
        return $"{GateBar.Name(_gate, l.Line, l.Place)}{kind}{alert} · 타임라인 {(l.Timeline ? "켜짐" : "꺼짐")}{(l.Own ? " · 직접 추가" : "")}{memo}";
    }

    internal void DemoMenu(int number) => _track.DemoMenu(number);
    internal void DemoEdit(int number) { if (Lines().FirstOrDefault(l => l.Line == number) is { } line) EditMemo(line.Key); }

    /// <summary>The bar itself: the HP track with its ticks, and the markers laid out under it so they don't overlap.</summary>
    sealed class Track : Panel
    {
        const double PlaceRow = 22, Top = 4, TrackH = 14, Leader = 8, RowH = 22, EndRow = 16, Gap = 4, DragStart = 3, HotWidth = 5.5, HotGrow = 3;
        static readonly Brush Hp = Frozen(new SolidColorBrush(Color.FromRgb(0xB8, 0x3B, 0x3B))), Gold = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x3C))),
            GoldInk = Frozen(new SolidColorBrush(Color.FromRgb(0x21, 0x18, 0x00))), TickInk = Frozen(new SolidColorBrush(Colors.White));
        static readonly Pen TickPen = Frozen(new Pen(TickInk, 2)), TickOffPen = Frozen(new Pen(TickInk, 1) { DashStyle = DashStyles.Dash }),
            TickHotPen = Frozen(new Pen(TickInk, HotWidth)), TickOffHotPen = Frozen(new Pen(TickInk, HotWidth) { DashStyle = new DashStyle([0.7, 0.4], 0) });

        const string TextKey = "TextFillColorPrimaryBrush";
        sealed record Marker(GateLine Line, Button Button, TextBlock Text);

        readonly GateLineBar _bar;
        readonly List<Marker> _markers = [];
        readonly int _max;
        Marker? _drag, _hot;   // _hot: the numbered marker whose tick or label is under the mouse, its tick drawn grown
        UIElement? _capture;
        double _downX;
        int? _preview;   // the number under the pointer while dragging

        public Track(GateLineBar bar)
        {
            _bar = bar;
            _max = GateLines.MaxLine(bar._gate);
            Background = Brushes.Transparent;
        }

        double PlaceH => _markers.Any(m => m.Line.Line is null) ? PlaceRow : 0;
        double TrackTop => PlaceH + Top;

        public void Fill(IReadOnlyList<GateLine> lines)
        {
            Cancel();
            SetHot(null);
            Children.Clear();
            _markers.Clear();
            // High to low, the order the fight crosses them: Tab walks the fight.
            foreach (var line in lines.OrderByDescending(l => l.Line ?? int.MaxValue)) Add(line);
            InvalidateMeasure();
            InvalidateVisual();
            // Rebuilt under a still mouse: looked up again once the new markers are laid out.
            if (IsMouseOver) Dispatcher.BeginInvoke(() => { if (_drag is null) SetHot(Under(Mouse.GetPosition(this))); }, DispatcherPriority.Input);
        }

        void Add(GateLine line)
        {
            var text = new TextBlock { Text = Caption(line, line.Line), FontSize = Tokens.Font.Hint, Margin = new(5, 1, 5, 2) };
            var back = new Rectangle { RadiusX = 4, RadiusY = 4, StrokeThickness = 1 };
            if (line.Flash) { back.Fill = Gold; back.Stroke = Gold; text.Foreground = GoldInk; }
            else { back.Fill = Brushes.Transparent; back.SetResourceReference(Shape.StrokeProperty, MutedKey); text.SetResourceReference(TextBlock.ForegroundProperty, TextKey); }
            if (!line.Timeline) { back.StrokeDashArray = [3, 2]; if (line.Flash) back.SetResourceReference(Shape.StrokeProperty, TextKey); }
            var look = new Grid { Children = { back, text } };
            string tip = _bar.Tip(line);
            var b = Bare<Button>(look, tip, _bar._focusKey + line.Key);
            b.ToolTip = tip;
            b.ContextMenu = _bar.Menu(line);
            b.Cursor = line.Line is null ? Cursors.Arrow : Cursors.SizeWE;
            b.IsKeyboardFocusedChanged += (_, _) => back.StrokeThickness = b.IsKeyboardFocused ? 3 : 1;
            var marker = new Marker(line, b, text);
            b.PreviewKeyDown += (_, e) => Keyed(marker, e);
            b.PreviewMouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                b.Focus();
                if (e.ClickCount == 2) _bar.EditMemo(line.Key);
                else Press(marker, b, e);
            };
            _markers.Add(marker);
            Children.Add(b);
        }

        string Caption(GateLine line, int? number) =>
            (number is null ? GateBar.Name(_bar._gate, null, line.Place) : number.Value.ToString(CultureInfo.InvariantCulture) + (_bar._gate.Hidden ? "%" : ""))
            + (line.Memo is null ? "" : " ✎");

        public string? Focused => _markers.FirstOrDefault(m => m.Button.IsKeyboardFocused)?.Line.Key;

        public void Focus(string key) => _markers.FirstOrDefault(m => m.Line.Key == key)?.Button.Focus();

        public void DemoMenu(int number)
        {
            if (_markers.FirstOrDefault(m => m.Line.Line == number) is not { } m) return;
            (m.Button.ContextMenu!.PlacementTarget, m.Button.ContextMenu.Placement) = (m.Button, System.Windows.Controls.Primitives.PlacementMode.Bottom);
            m.Button.ContextMenu.IsOpen = true;
        }

        void Keyed(Marker m, KeyEventArgs e)
        {
            int delta = e.Key switch { Key.Left or Key.Up => 1, Key.Right or Key.Down => -1, _ => 0 };   // as the bar reads: more HP to the left
            if (e.Key == Key.Enter) { e.Handled = true; _bar.EditMemo(m.Line.Key); return; }
            if (delta == 0) return;
            e.Handled = true;
            if (m.Line.Line is not { } from) { _bar.Say(GateBar.Why(LineRefusal.PlaceOnly, _bar._gate)); return; }
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) delta *= 10;
            var taken = _markers.Where(x => x != m && x.Line.Line is not null).Select(x => x.Line.Line!.Value).ToHashSet();
            if (GateBar.Step(taken, from, delta, _max) is { } to) _bar.Move(m.Line.Key, to);
            else _bar.Say(GateBar.Why(LineRefusal.OutOfRange, _bar._gate));
        }

        // ── Drag: previewed while held, saved on release ───────────────────────────

        void Press(Marker m, UIElement capture, MouseButtonEventArgs e)
        {
            if (m.Line.Line is null) { _bar.Say(GateBar.Why(LineRefusal.PlaceOnly, _bar._gate)); return; }
            (_drag, _capture, _downX, _preview) = (m, capture, e.GetPosition(this).X, null);
            SetHot(m);
            capture.MouseMove += Dragged;
            capture.PreviewMouseLeftButtonUp += Released;
            capture.LostMouseCapture += Lost;
            if (!capture.CaptureMouse()) Cancel();   // the marker was rebuilt under the pointer
        }

        void Dragged(object sender, MouseEventArgs e)
        {
            double x = e.GetPosition(this).X;
            if (_drag is null || (_preview is null && Math.Abs(x - _downX) < DragStart)) return;
            int n = GateBar.NumberAt(x, ActualWidth, _max);
            if (n == _preview) return;
            _preview = n;
            _drag.Text.Text = Caption(_drag.Line, Math.Clamp(n, 0, _max));
            InvalidateMeasure();   // a label may need another row
            InvalidateArrange();
            InvalidateVisual();
        }

        void Released(object sender, MouseButtonEventArgs e)
        {
            var (marker, to) = (_drag, _preview);
            e.Handled = true;
            Cancel();
            if (marker is not null && to is { } n) _bar.Move(marker.Line.Key, n);
        }

        void Lost(object sender, MouseEventArgs e)
        {
            if (_drag is not { } m) return;
            m.Text.Text = Caption(m.Line, m.Line.Line);
            Cancel();
        }

        void Cancel()
        {
            if (_capture is not { } c) return;
            c.MouseMove -= Dragged;
            c.PreviewMouseLeftButtonUp -= Released;
            c.LostMouseCapture -= Lost;
            (_drag, _capture, _preview) = (null, null, null);
            c.ReleaseMouseCapture();
            SetHot(Under(Mouse.GetPosition(this)));   // the drag may have ended away from the bar
            InvalidateArrange();
            InvalidateVisual();
        }

        // ── Hover: the tick under the mouse grows ──────────────────────────────────

        /// <summary>The numbered marker whose tick is in reach of <paramref name="x"/>.</summary>
        Marker? TickAt(double x) =>
            GateBar.Near(_markers.Where(m => m.Line.Line is not null).Select(m => m.Line.Line!.Value), x, ActualWidth, _max) is { } n
                ? _markers.First(m => m.Line.Line == n) : null;

        bool OnTrack(double y) => y >= TrackTop - Top && y <= TrackTop + TrackH + Top;

        /// <summary>The numbered marker under <paramref name="at"/>, by its label or its tick; a place-only line's is none.</summary>
        Marker? Under(Point at)
        {
            if (!new Rect(RenderSize).Contains(at)) return null;
            if (_markers.FirstOrDefault(m => new Rect(m.Button.TranslatePoint(default, this), m.Button.RenderSize).Contains(at)) is { } label)
                return label.Line.Line is null ? null : label;
            return OnTrack(at.Y) ? TickAt(at.X) : null;
        }

        void SetHot(Marker? m)
        {
            if (m == _hot) return;
            _hot = m;
            Cursor = m is null ? null : Cursors.SizeWE;
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag is null) SetHot(Under(e.GetPosition(this)));
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_drag is null) SetHot(null);
        }

        // A press on the track: the tick under it is that line's handle, an empty spot adds a line.
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var at = e.GetPosition(this);
            if (e.OriginalSource != this || !OnTrack(at.Y)) return;
            e.Handled = true;
            var near = TickAt(at.X);
            if (near is null) _bar.Add(GateBar.NumberAt(at.X, ActualWidth, _max));
            else if (e.ClickCount == 2) _bar.EditMemo(near.Line.Key);
            else { near.Button.Focus(); Press(near, this, e); }
        }

        // ── Layout ─────────────────────────────────────────────────────────────────

        /// <summary>The numbered markers' spots under the track, at this width.</summary>
        (List<Marker> Numbered, IReadOnlyList<LabelSpot> Spots) Place(double width)
        {
            var numbered = _markers.Where(m => m.Line.Line is not null).ToList();
            var labels = numbered.Select(m => (GateBar.XOf(m == _drag && _preview is { } p ? p : m.Line.Line!.Value, _max, width), m.Button.DesiredSize.Width)).ToList();
            return (numbered, GateBar.Layout(labels, width, Gap));
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsFinite(available.Width) ? available.Width : 480;
            foreach (var m in _markers) m.Button.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            var spots = Place(width).Spots;
            int rows = spots.Count == 0 ? 0 : spots.Max(s => s.Row) + 1;
            return new(width, TrackTop + TrackH + Leader + Math.Max(rows * RowH, EndRow) + EndRow);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var (numbered, spots) = Place(final.Width);
            for (int i = 0; i < numbered.Count; i++)
                numbered[i].Button.Arrange(new(new(spots[i].Left, TrackTop + TrackH + Leader + spots[i].Row * RowH), numbered[i].Button.DesiredSize));
            double x = 0;
            foreach (var m in _markers.Where(m => m.Line.Line is null))
            {
                m.Button.Arrange(new(new(x, 0), m.Button.DesiredSize));
                x += m.Button.DesiredSize.Width + Gap;
            }
            InvalidateVisual();
            return final;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);   // the transparent background takes the presses
            double width = ActualWidth, top = TrackTop;
            var ink = TryFindResource(TextKey) as Brush ?? Brushes.Gray;
            dc.DrawRoundedRectangle(Hp, null, new Rect(0, top, width, TrackH), 3, 3);
            var (numbered, spots) = Place(width);
            var leader = new Pen(ink, 0.6);
            for (int i = 0; i < numbered.Count; i++)
            {
                var m = numbered[i];
                double x = GateBar.XOf(m == _drag && _preview is { } p ? p : m.Line.Line!.Value, _max, width);
                x = Math.Clamp(x, 1, Math.Max(1, width - 1));
                bool hot = m == _hot || m == _drag;
                var pen = hot ? m.Line.Timeline ? TickHotPen : TickOffHotPen : m.Line.Timeline ? TickPen : TickOffPen;
                double grow = hot ? HotGrow : 0;
                dc.DrawLine(pen, new(x, top - grow), new(x, top + TrackH + grow));
                double cx = spots[i].Left + m.Button.DesiredSize.Width / 2, cy = top + TrackH + Leader + spots[i].Row * RowH;
                dc.PushOpacity(0.55);
                dc.DrawLine(leader, new(x, top + TrackH), new(cx, cy));
                dc.Pop();
            }
            double bottom = ActualHeight - EndRow;
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText Small(string s) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Tokens.Font.Hint, ink, dpi);
            dc.PushOpacity(0.7);
            dc.DrawText(Small(GateBar.Name(_bar._gate, _max)), new(0, bottom));
            var zero = Small("0");
            dc.DrawText(zero, new(width - zero.Width, bottom));
            dc.Pop();
        }
    }
}
