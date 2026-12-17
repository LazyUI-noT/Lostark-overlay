using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>The scene of 설정 → 기능 Map: the canvas read-only, every window drawn (the DPS 미터기 too) on a copy of the settings,
/// a window that's off in the real settings faint with a dashed outline and its name. A click names the window
/// (<see cref="ScenePicked"/>); nothing drags, pans, zooms or nudges.</summary>
public sealed partial class OverlayCanvas
{
    const double FaintOpacity = 0.3;
    const double FrameStroke = 3;   // screen px: the screen's edge, where the zoom shows it
    // In view pixels, whatever the zoom: an off window's name and outline.
    const double FaintFont = 13, FaintStroke = 0.85;
    // Screen px round the windows in the zoomed scene (user, 2026-11-01: the windows, not the whole screen).
    const double SceneMargin = 60;
    const double PreviewMargin = 16, PreviewMaxScale = 3;   // a page's preview: close round its windows, up to 3×
    bool _sceneFitted;
    Rectangle? _frame;   // the scene's screen: its fill is the backdrop (ShowColour paints it)

    /// <summary>Zooms the scene to the box round every window shown, plus <see cref="SceneMargin"/> (EditorView.Around).</summary>
    void FitScene(IReadOnlyCollection<OverlayRenderer> all)
    {
        var shown = all.Where(r => r.Visibility == Visibility.Visible && r.DesiredSize.Width > 0 && !Dimmed(r)).ToList();
        // A page's preview fits round the windows that are on: 레이드's 줄 수 창 (top) and an off 디버프 창 (bottom) zoomed out to specks.
        if (Only is not null && IsOn is { } isOn && shown.Where(r => WindowOn(r) || r == _mine && isOn(OverlayPart.Gauge)).ToList() is { Count: > 0 } on)
            shown = on;
        if (shown.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        double l = shown.Min(Canvas.GetLeft), t = shown.Min(Canvas.GetTop);
        double r = shown.Max(w => Canvas.GetLeft(w) + w.DesiredSize.Width), b = shown.Max(w => Canvas.GetTop(w) + w.DesiredSize.Height);
        // A page's preview zooms in close on its windows (user, 2026-11-10); the 기능 맵 scene keeps its room and 100%.
        var view = Only is null ? EditorView.Around(ActualWidth, ActualHeight, l, t, r - l, b - t, SceneMargin)
            : EditorView.Around(ActualWidth, ActualHeight, l, t, r - l, b - t, PreviewMargin, PreviewMaxScale);
        (_v, _sceneFitted) = (view, true);
        ShowView();
    }

    /// <summary>The game screen's edge, so the scene shows where each window stands on it.</summary>
    /// <summary>Behind the windows when no game shot is saved: a dim game-like scene (muted sky into darker ground), mid-tone
    /// so a window's dark tracks and its white text both read as they do over the game (user, 2026-11-09: near-black hid them).</summary>
    static readonly LinearGradientBrush GameBackdrop = Frozen(new LinearGradientBrush(
        [new(Color.FromRgb(0x6A, 0x6C, 0x6E), 0), new(Color.FromRgb(0x58, 0x55, 0x4E), 0.55), new(Color.FromRgb(0x3C, 0x36, 0x2E), 1)], 90));


    Rectangle ScreenFrame() => new()
    {
        Width = _screen.Width, Height = _screen.Height, Fill = GameBackdrop,
        Stroke = new SolidColorBrush(Color.FromRgb(0x4A, 0x4C, 0x55)), StrokeThickness = FrameStroke, IsHitTestVisible = false,
    };

    /// <summary>Whether a window is on in the real settings (the copy drawn has every window on).</summary>
    public Func<OverlayPart, bool>? IsOn { get; set; }
    /// <summary>A window not shown whose read goes on (표시 안 함): named so, not 꺼짐 (TrayToggles.Reads).</summary>
    public Func<OverlayPart, bool>? Reads { get; set; }

    /// <summary>A window of the scene was clicked.</summary>
    public event Action<OverlayPart>? ScenePicked;

    /// <summary>The window under the mouse (null: none), so its look can hold while hovered.</summary>
    public event Action<OverlayPart?>? SceneHover;

    /// <summary>The outlines and names of windows that are off, over every window (added last to the world).</summary>
    // Hit-testable (user, 2026-12-08): with it off, no name or arrow could take a click and the box under it was picked instead.
    // It has no background, so only its handles take clicks; the outlines are off one by one.
    readonly Canvas _faint = new();

    /// <summary>The window's part; the 기력·충격 창 counts as the gauge (the 아덴 게이지 page sets it).</summary>
    OverlayPart WindowPart(OverlayRenderer r) =>
        r == _buffs ? OverlayPart.Buffs : r == _gauge || r == _ring ? OverlayPart.Gauge : r == _debuffs ? OverlayPart.Debuffs : r == _judgment ? OverlayPart.Judgment : r == _amsu ? OverlayPart.Amsu
        : r == _raid ? OverlayPart.BarCount : r == _meter ? OverlayPart.Meter : r == _support ? OverlayPart.Support : r == _durability ? OverlayPart.Durability : r == _noncombat ? OverlayPart.NonCombat : r.Peer >= 0 ? OverlayPart.Party : OverlayPart.Skills;

    /// <summary>My window draws three parts: the gauge, the buff bars (not detached) and the skill boxes.</summary>
    OverlayPart ScenePart(OverlayRenderer r, Point at) => r != _mine ? WindowPart(r) : r.PartAt(at)?.Part switch
    {
        Part.게이지 => OverlayPart.Gauge,
        >= FreeLayout.FirstBuff => OverlayPart.Buffs,
        _ => OverlayPart.Skills,
    };

    /// <summary>A 설정 page's preview: a click moves the animation on (<see cref="PlayClick"/>) instead of raising
    /// <see cref="ScenePicked"/> (user, 2026-11-10; 위치 조정 is a button under it).</summary>
    public bool ClickPlays { get => _clickPlays; set => (_clickPlays, Focusable) = (value, value); }
    bool _clickPlays;

    void OnSceneDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || PreviewDown(e)) return;   // at actual size: played on release, unless dragged
        e.Handled = SceneClick(e.OriginalSource, e.GetPosition(this));
    }

    /// <summary>A click on <paramref name="source"/> at <paramref name="at"/> (this canvas's px); true when it was used.</summary>
    bool SceneClick(object source, Point at)
    {
        if (ClickPlays && source is not OverlayRenderer)   // the backdrop: every window moves on, even one drawing nothing now (암수)
        {
            Focus();
            StepAll();
            return true;
        }
        if (source is not OverlayRenderer r) return false;
        var inR = TranslatePoint(at, r);
        if (ClickPlays) { Focus(); PlayClick(r, inR); }
        else ScenePicked?.Invoke(ScenePart(r, inR));
        return true;
    }

    /// <summary>A box (skill, buff, gauge) acts as if used: ready starts its cooldown, cooling jumps to its end. A looping
    /// window (디버프, 단심, 암수) jumps to its next phase. With 재생 (<see cref="PreviewPlayer.Once"/>) each plays its whole
    /// cycle from its start instead.</summary>
    void PlayClick(OverlayRenderer r, Point at)
    {
        if (r == _gauge) Play.Click(Part.게이지, PreviewPlayer.Gauge(_s, _chars, _previewTarget));
        else if ((r == _mine || r == _buffs) && r.PartAt(at)?.Part is { } part) Play.Click(part, PreviewPlayer.Gauge(_s, _chars, _previewTarget));
        else Play.Skip(WindowPart(r));
    }

    /// <summary>What a click on <paramref name="r"/> does something to: my window and the buff window (their boxes) and the
    /// looping ones; with 재생 (<see cref="PreviewPlayer.Once"/>) the 체력 창 too. The 미터기, 줄 수 창 and 파티원 창 only show the sample.</summary>
    bool PlaysOnClick(OverlayRenderer r) => r == _mine || r == _buffs || r == _gauge || r == _debuffs || r == _judgment || r == _amsu || r == _durability
        || r == _support && Play.Once;

    /// <summary>Space or Enter on a focused preview: each of its windows moves on, as a click would (the first skill box, the
    /// gauge, the first buff bar, a loop's next phase).</summary>
    void OnSceneKey(object sender, KeyEventArgs e)
    {
        if (!ClickPlays || e.Key is not (Key.Space or Key.Enter)) return;
        StepAll();
        e.Handled = true;
    }

    /// <summary>Space, Enter or a click on the backdrop: every window of the preview moves on.</summary>
    void StepAll()
    {
        var gauge = PreviewPlayer.Gauge(_s, _chars, _previewTarget);
        foreach (var part in Only ?? [])
        {
            switch (part)
            {
                case OverlayPart.Skills: Play.Click(Part.일반1, gauge); break;
                case OverlayPart.Gauge: Play.Click(Part.게이지, gauge); break;
                case OverlayPart.Buffs: Play.Click(FreeLayout.FirstBuff, gauge); break;
                default: Play.Skip(part); break;
            }
        }
    }

    void OnSceneMove(object sender, MouseEventArgs e)
    {
        PreviewMove(e);
        if (_dragging) return;
        var r = e.OriginalSource as OverlayRenderer;
        Cursor = ClickPlays ? (r is null || PlaysOnClick(r) ? Cursors.Hand : null) : r is null ? null : Cursors.Hand;
        SceneHover?.Invoke(r is null ? null : ScenePart(r, e.GetPosition(r)));
    }

    /// <summary>Only these windows drawn (a 설정 page's preview, <see cref="SettingsPreview.PartsOf"/>); null: every window.</summary>
    public IReadOnlyCollection<OverlayPart>? Only { get; set; }

    /// <summary>My window holds the skills, the gauge and the buff bars while they aren't detached (합쳐서 / 따로).</summary>
    bool InScene(OverlayRenderer r, IReadOnlyCollection<OverlayPart>? only) => only is null || (r == _mine
        ? only.Contains(OverlayPart.Skills) || only.Contains(OverlayPart.Gauge) && !_s.Apart || only.Contains(OverlayPart.Buffs) && !_s.Buffs.Detached
        : r == _ring ? only.Contains(OverlayPart.Gauge) && !only.Contains(OverlayPart.Skills)   // the 아덴 게이지 page, not 스킬창's
        : only.Contains(WindowPart(r)));

    /// <summary>Every window shown (the buffs' own window only while detached), before they are measured.</summary>
    void SceneVisibility(IEnumerable<OverlayRenderer> all)
    {
        foreach (var r in all)
        {
            r.Visibility = Shown((r != _buffs || _s.Buffs.Detached) && (r != _gauge || _s.Apart) && (r != _ring || RingShown)
                && (InScene(r, Only) || Others is not null && InScene(r, Others)));
            r.IsHitTestVisible = !Dimmed(r);   // 다른 오버레이 can't be picked or moved here
        }
    }

    /// <summary>Whether the window is on in the real settings; mine is faint only when the skills and the gauge are both off.</summary>
    bool WindowOn(OverlayRenderer r) => r == _ring ? _s.Ring.On   // its own switch, not the gauge's
        : (IsOn?.Invoke(WindowPart(r)) ?? true) || r == _mine && (IsOn?.Invoke(OverlayPart.Gauge) ?? true);

    /// <summary>A window is drawn when it applies (<paramref name="exists"/>) and is on, or off with 꺼진 창 shown.</summary>
    Visibility Drawn(OverlayRenderer r, bool exists) => Shown(exists && (_showOff || WindowOn(r)));

    /// <summary>Windows off in the real settings: faint, outlined, named. Party windows: one name on the first.</summary>
    void ShowFaint(IEnumerable<OverlayRenderer> all)
    {
        _faint.Children.Clear();
        _world.Children.Remove(_faint);
        _world.Children.Add(_faint);   // last: over the windows
        foreach (var g in new[] { _grip, _gripRight, _gripBottom })   // the white squares over the names, so a name never takes their click
        {
            _world.Children.Remove(g);
            _world.Children.Add(g);
        }
        foreach (var r in all)
        {
            var part = WindowPart(r);
            bool on = WindowOn(r);
            r.Opacity = !on ? FaintOpacity : Dimmed(r) ? OthersOpacity : 1;
            if (r.Visibility != Visibility.Visible) continue;
            var (l, t, size) = (Canvas.GetLeft(r), Canvas.GetTop(r), r.DesiredSize);
            double perView = 1 / (_v?.Scale ?? 1);   // view px to screen px at this zoom
            if (on)
            {
                // The skill window is named while on too: users couldn't find 스킬창 in the picture (user, 2026-11-13). So is the
                // meter: over a busy picture it reads as the game's own UI (user, 2026-12-03). On the editor every window is named,
                // and the name is its handle: a drag on it moves the whole window (user, 2026-12-06).
                if (!_scene && Named(r)) AddName($" {NameOf(r)} ", l, t, perView, r);
                else if (r == _mine || r == _meter) AddName($" {NameOf(r)} ", l, t, perView, null);
                continue;
            }
            var outline = new Rectangle
            {
                Width = size.Width, Height = size.Height, Stroke = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = FaintStroke * perView, StrokeDashArray = [4, 3], IsHitTestVisible = false,
            };
            Add(outline, l, t);
            if (!Named(r)) continue;
            AddName($" {NameOf(r)} · {(r != _support && Reads?.Invoke(part) == true ? "표시 안 함" : "꺼짐")} ", l, t, perView, _scene ? null : r);
        }
    }

    /// <summary>Bound party windows carry one name, on the first (they move as one).</summary>
    bool Named(OverlayRenderer r) => r.Peer <= 0 || !_s.Party.Together;

    string NameOf(OverlayRenderer r) =>
        r == _mine ? "스킬창" : r == _support ? "체력 창"
        : Tray.PartNames.First(n => n.Part == WindowPart(r)).Name + (r.Peer >= 0 && !_s.Party.Together ? $" {r.Peer + 1}" : "");

    /// <summary>A name's place (its window's top and left) and, on the editor, the window a drag on it moves (null: not a handle).</summary>
    sealed record NameTag(double Top, OverlayRenderer? R, double Left = 0);

    /// <summary>A window's name just above its top-left corner (<see cref="ZoomFaint"/> keeps it there). On the editor the
    /// four-way arrow stands apart in a white box before it (user, 2026-12-08): a drag on it moves the whole window.</summary>
    void AddName(string text, double l, double t, double perView, OverlayRenderer? handle)
    {
        var name = new TextBlock
        {
            Foreground = Brushes.White, FontSize = FaintFont * perView, FontWeight = FontWeights.SemiBold,
            IsHitTestVisible = handle is { IsHitTestVisible: true }, ToolTip = handle is null ? null : "끌어서 창 전체를 옮깁니다.",
            Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), Tag = new NameTag(t, handle, l),
        };
        name.Inlines.Add(new System.Windows.Documents.Run(text));
        if (handle is not null)
        {
            var grip = new Border
            {
                BorderBrush = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), Tag = new NameTag(t, handle, l),
                IsHitTestVisible = handle.IsHitTestVisible, ToolTip = "끌어서 창 전체를 옮깁니다.", Cursor = System.Windows.Input.Cursors.SizeAll,
                Child = new TextBlock
                {
                    Text = MoveGlyph, FontFamily = IconFont, Foreground = Brushes.White, IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            SizeGrip(grip, perView);
            Add(grip, l, NameTop(t, perView));
        }
        Add(name, NameLeft(l, handle, perView), NameTop(t, perView));
    }

    // The arrow's box: taller than the name, so it is easy to grab; the name starts a gap after it.
    static double GripSide(double perView) => FaintFont * perView * 1.9;
    static double NameTop(double t, double perView) => t - FaintFont * perView * 1.6;
    static double NameLeft(double l, OverlayRenderer? handle, double perView) => handle is null ? l : l + GripSide(perView) * 1.3;

    static void SizeGrip(Border grip, double perView)
    {
        grip.Width = grip.Height = GripSide(perView);
        grip.BorderThickness = new(1.5 * perView);
        grip.CornerRadius = new(2 * perView);
        if (grip.Child is TextBlock arrow) arrow.FontSize = FaintFont * perView;
    }

    const string MoveGlyph = "\uE7C2";   // Segoe Fluent Icons / MDL2 "Move": the four-way arrow
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>The name tag under the pointer: the arrow's box, or the name (its text is runs, so a click can come from a run).</summary>
    static NameTag? TagAt(object source) => source switch
    {
        FrameworkElement { Tag: NameTag tag } => tag,
        System.Windows.Documents.Run run => (run.Parent as TextBlock)?.Tag as NameTag,
        _ => null,
    };

    /// <summary>The faint outlines and names at a new zoom: only their stroke, font and the name's lift change, so a wheel
    /// tick doesn't rebuild them (<see cref="ShowFaint"/>).</summary>
    void ZoomFaint()
    {
        double perView = 1 / (_v?.Scale ?? 1);
        foreach (var e in _faint.Children)
        {
            if (e is Rectangle outline) outline.StrokeThickness = FaintStroke * perView;
            else if (e is TextBlock { Tag: NameTag tag } name)
            {
                name.FontSize = FaintFont * perView;
                Canvas.SetTop(name, NameTop(tag.Top, perView));
                Canvas.SetLeft(name, NameLeft(tag.Left, tag.R, perView));
            }
            else if (e is Border { Tag: NameTag gripTag } grip)
            {
                SizeGrip(grip, perView);
                Canvas.SetTop(grip, NameTop(gripTag.Top, perView));
            }
        }
        foreach (var line in _guides) line.StrokeThickness = perView;
    }

    void Add(UIElement e, double left, double top)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        _faint.Children.Add(e);
    }
}
