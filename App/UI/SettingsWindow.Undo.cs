using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Ctrl+Z / Ctrl+Y on 전투 캔버스 (canvas-quick-menu.plan.md 2): canvas changes only (<see cref="CanvasHistory"/>): a
/// drag, a nudge, the card's switches, 배치 and quick-menu picks. Changes on other pages make no step, and an undo leaves them as
/// they are. A canvas change copies the settings when it starts (<see cref="BeginCanvas"/>) and becomes a step when it ends: a
/// drag at the release, nudges once the keys rest, a switch at once.</summary>
public partial class SettingsWindow
{
    readonly CanvasHistory _history = new();
    Settings? _baseline;   // the settings before the canvas change in progress; null: none in progress
    int _canvasEditing;   // inside CanvasEdit: its Changed() is part of the step
    DispatcherTimer? _stepTimer;   // nudges: the step is taken once the keys rest

    void BuildUndo()
    {
        // A press or key anywhere but the canvas starts an edit elsewhere: a canvas change and the 프로필 모두 적용 copy still
        // waiting for it are finished first, so the copy holds only the canvas change and joins its step.
        AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, e) => SettleCanvas(e.OriginalSource)), handledEventsToo: true);
        AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) => SettleCanvas(e.OriginalSource)), handledEventsToo: true);
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBox || UiBuild.KeyFieldCapturing()) return;   // a text box keeps its own undo
            var mods = Keyboard.Modifiers;
            bool redo = e.Key == Key.Y && mods == ModifierKeys.Control || e.Key == Key.Z && mods == (ModifierKeys.Control | ModifierKeys.Shift);
            if (e.Key == Key.Z && mods == ModifierKeys.Control)
            {
                if (PlaceBack()) e.Handled = true;   // placing on the 감지 page: its own steps
                else if (CanvasShown) { Step(undo: true); e.Handled = true; }   // off the canvas: nothing
            }
            else if (redo && CanvasShown && !_placeWanted)
            {
                Step(undo: false);
                e.Handled = true;
            }
        };
    }

    void SettleCanvas(object source)
    {
        if (_canvas is null || source is DependencyObject d && OnCanvas(d)) return;
        FlushCanvas();
        FlushSync();
    }

    bool OnCanvas(DependencyObject d)
    {
        for (; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, _canvas)) return true;
        return false;
    }

    /// <summary>The canvas's own changes: copied at the gesture's start, a step at its end.</summary>
    void WireCanvasUndo(OverlayCanvas canvas)
    {
        canvas.GestureStarted += BeginCanvas;
        canvas.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(FlushCanvas, DispatcherPriority.Background);   // after the drop's Changed
        canvas.LostKeyboardFocus += (_, _) => FlushCanvas();
    }

    /// <summary>A canvas change starts: the settings as they are now are its state before (kept while it goes on).</summary>
    void BeginCanvas() => _baseline ??= SettingsStore.Copy(_s);

    /// <summary>A canvas change made through a row or switch (the card, 배치, a quick pick): <paramref name="change"/> runs and is one step.</summary>
    void CanvasEdit(Action change)
    {
        FlushCanvas();
        BeginCanvas();
        _canvasEditing++;
        try { change(); }
        finally { _canvasEditing--; }
        CommitCanvas();
    }

    /// <summary>After a change of a row: on another page it is no step, and the canvas's last step takes nothing more.</summary>
    void RecordChange()
    {
        if (_canvasEditing > 0) return;
        FlushCanvas();
        _history.Separate();
    }

    /// <summary>Before a switch of profile, 편집 중 or [Test], a 복사 or a reset: a canvas step still open is taken now.</summary>
    void RecordStep() => FlushCanvas();

    /// <summary>The settings were rebuilt or edited from elsewhere: a canvas step still open is taken now.</summary>
    void ResetBaseline() => FlushCanvas();

    /// <summary>A drag or nudge on the canvas changed the settings: its step is taken at the release, or once the keys rest.</summary>
    void QueueCanvasStep()
    {
        if (_stepTimer is null)
        {
            _stepTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _stepTimer.Tick += (_, _) =>
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) return;   // still dragging
                FlushCanvas();
            };
        }
        _stepTimer.Stop();
        _stepTimer.Start();
    }

    void FlushCanvas()
    {
        _stepTimer?.Stop();
        if (_baseline is not null) CommitCanvas();
    }

    void CommitCanvas()
    {
        if (_baseline is not null) _history.Record(_baseline, _s);
        _baseline = null;
        RefreshUndoBars();
    }

    /// <summary>A canvas change still open belongs to settings that are gone ([Test] on or off).</summary>
    void DropCanvas()
    {
        _stepTimer?.Stop();
        _baseline = null;
    }

    void Step(bool undo)
    {
        FlushCanvas();
        CancelSync();   // a sync still waiting belongs to the state being left
        if ((undo ? _history.Undo(_s) : _history.Redo(_s)) is not { } target) return;
        _s.CopyFrom(target);
        _lastCopy = null;   // its snapshot no longer matches what the step put back
        BuildAll();   // keeps 편집 중's pick
        RefreshUndoBars();
        SettingsChanged?.Invoke();
        LayoutChanged?.Invoke();   // the spots and sizes as they were
    }
}
