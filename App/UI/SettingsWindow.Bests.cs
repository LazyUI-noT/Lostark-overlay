using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>타임라인's two helps for comparing (user, 2026-12-15): a line when the highest-DPS clear changed (Core BestRecord), and the
/// compared fights' copies locked above the side list.</summary>
public partial class SettingsWindow
{
    const int MaxBestLines = 3;

    /// <summary>A new highest-DPS clear, once a session each; the ones already waiting at the start are not told again.</summary>
    public event Action<BestChange>? BestRecordChanged;

    IReadOnlyList<BestChange> _bests = [];   // not opened yet, newest first
    HashSet<string>? _bestsTold;
    BestChange? _bestOpen;   // the one opened now: seen, its line stays until the fight is left

    /// <summary>The changes again from the saved fights; the game's own only (no 테스트, no 가져옴).</summary>
    void StepBests()
    {
        if (Records is not { } store) return;
        IReadOnlyList<(string File, FightRecord Record)> fights;
        try { fights = store.List(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] bests: {ex.Message}"); return; }   // unread is not deleted
        var (seen, changes) = BestRecord.Step(_s.SeenBests, fights, store.Skipped);
        bool moved = !changes.Select(c => c.Id).SequenceEqual(_bests.Select(c => c.Id));
        _bests = changes;
        if (!BestRecord.Same(_s.SeenBests, seen)) KeepBests(seen);
        bool first = _bestsTold is null;
        _bestsTold ??= [];
        foreach (var change in changes)
            if (_bestsTold.Add(change.Id) && !first) BestRecordChanged?.Invoke(change);
        if (moved) Dispatcher.BeginInvoke(RefreshRailOrbs);
    }

    void KeepBests(Dictionary<string, SeenBest> seen)
    {
        _s.SeenBests = seen;
        Dispatcher.BeginInvoke(() => SettingsChanged?.Invoke());   // saved; not from inside a page being built
    }

    /// <summary><paramref name="file"/> was opened: if it is a new best, that is seen now and its line stays while the fight is open.</summary>
    void OpenBest(string file)
    {
        _bestOpen = _bests.FirstOrDefault(b => b.File == file);
        if (_bestOpen is { } change) KeepBests(BestRecord.Seen(_s.SeenBests, change));
    }

    /// <summary>The lines for the top of the page. The list: every change; an opened fight: its own and its raid's.</summary>
    IEnumerable<UIElement> BestLines(IReadOnlyList<(string File, FightRecord Record)> all, (string File, FightRecord Record)? opened)
    {
        if (opened is not { } fight) return _bests.Take(MaxBestLines).Select(b => BestLine(b, all, open: false));
        var mine = IsImported(fight.File) || !MeterCompare.CanChoose(fight.Record) ? null : MeterCompare.Key(fight.Record.Character!, fight.Record.Gate!, fight.Record.Difficulty);
        var waiting = _bests.Where(b => b.Key == mine && b.File != fight.File).Select(b => BestLine(b, all, open: false));
        return _bestOpen is { } now && now.File == fight.File ? waiting.Prepend(BestLine(now, all, open: true)) : waiting;
    }

    UIElement BestLine(BestChange change, IReadOnlyList<(string File, FightRecord Record)> all, bool open)
    {
        bool oldThere = change.OldFile is { } old && all.Any(x => x.File == old);
        var row = new DockPanel { LastChildFill = true };
        var close = new Button { Content = "✕", Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "이 알림을 닫습니다." };
        AutomationProperties.SetName(close, "최고 DPS 알림 닫기");
        close.Click += (_, _) =>
        {
            if (open) _bestOpen = null;
            else KeepBests(BestRecord.Seen(_s.SeenBests, change));
            FillRecords();
        };
        DockPanel.SetDock(close, Dock.Right);
        row.Children.Add(close);
        if (BestAction(change, open, oldThere) is { } action)
        {
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }
        var dot = new Ellipse { Width = 8, Height = 8, Margin = new(0, 0, Tokens.Space.Gap, 0), Fill = LegibleBrush(AppColor, UiPalette.Background), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(dot);
        string what = $"{change.Character} · {change.Gate}{(change.Difficulty is { } d ? $" {d}" : "")} · {change.At:MM-dd HH:mm}" + (oldThere ? "" : " · 이전 기록은 남아 있지 않습니다.");
        row.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = $"최고 DPS 기록이 바뀌었습니다: {change.Amounts}", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
                Muted(new TextBlock { Text = what, FontSize = Tokens.Font.Hint, TextWrapping = TextWrapping.Wrap }),
            },
        });
        var box = new Border { Child = row, Padding = new(Tokens.Space.Block, Tokens.Space.Gap, Tokens.Space.Gap, Tokens.Space.Gap), Margin = new(0, 0, 0, Tokens.Space.Gap), CornerRadius = new(Tokens.Radius.Control) };
        box.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        CardStack.SetBreak(box, true);   // a notice, not a setting: between the cards
        return box;
    }

    /// <summary>새 기록 열기, or on the opened new record 이전 기록과 비교: pressed by the user, never by the app. None while the old one
    /// is compared already or no longer saved.</summary>
    Button? BestAction(BestChange change, bool open, bool oldThere)
    {
        if (open && (!oldThere || _compare.Contains(change.OldFile!))) return null;
        var button = new Button { Content = open ? "이전 기록과 비교" : "새 기록 열기", Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) =>
        {
            if (open) PressCompare(change.OldFile!);
            else OpenRecord(change.File);
        };
        return button;
    }

    /// <summary>비교 pressed on a fight, in the list or on its locked copy.</summary>
    void PressCompare(string file)
    {
        var next = TimelineCompare.Click(_compare, file, _together);
        _compare.Clear();
        _compare.AddRange(next);
        FillRecords();
    }

    /// <summary>비교 중: a copy of each compared fight above the side list, in its graph colour, with how far it is from the opened one.
    /// ✕ ends its comparison; the fight also stays in its place in the list.</summary>
    Border LockedCopies((string File, FightRecord Record) opened, IReadOnlyList<(string File, FightRecord Record)> compared)
    {
        var rows = new StackPanel { Children = { Muted(new TextBlock { Text = "비교 중", FontSize = Tokens.Font.Hint, Margin = new(0, 0, 0, Tokens.Space.Hair) }) } };
        foreach (var (x, i) in compared.Select((x, i) => (x, i))) rows.Children.Add(LockedCopy(opened, x, i));
        var box = new Border
        {
            Child = rows, Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Tight, Tokens.Space.Tight), Margin = new(0, 0, 0, Tokens.Space.Gap),
            BorderThickness = new(1), CornerRadius = new(Tokens.Radius.Control),
        };
        box.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        box.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        return box;
    }

    DockPanel LockedCopy((string File, FightRecord Record) opened, (string File, FightRecord Record) x, int i)
    {
        var r = x.Record;
        string label = LabelOf(x, opened);
        var bar = new Border { Width = 4, CornerRadius = new(Tokens.Radius.Mark), Background = Frozen(new SolidColorBrush(_timeline.ColourOf(i))), Margin = new(0, 0, Tokens.Space.Gap, 0) };
        var stop = new Button { Content = "✕", Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), VerticalAlignment = VerticalAlignment.Center, ToolTip = "비교를 끕니다." };
        AutomationProperties.SetName(stop, $"비교 끄기 {label}");
        stop.Click += (_, _) => PressCompare(x.File);
        DockPanel.SetDock(stop, Dock.Right);
        var first = new StackPanel { Orientation = Orientation.Horizontal, Children = { ResultBadge.Of(r.Cleared, size: 10), new TextBlock { Text = $"{r.StartedAt:MM-dd HH:mm}", VerticalAlignment = VerticalAlignment.Center } } };
        if (Timeline.MyDps(r) is { } dps) first.Children.Add(Muted(new TextBlock { Text = $" · {AmountText.Dps(dps)}", VerticalAlignment = VerticalAlignment.Center }));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (LookOf(x, opened) != TimelineView.CompareLook.Same)   // whose it is, when not the opened character's
            text.Children.Add(Muted(new TextBlock
            {
                Text = LookOf(x, opened) == TimelineView.CompareLook.Imported ? $"{ImportChip} {RecordCharacter.ClassOf(r)}" : RecordCharacter.Of(r),
                FontSize = Tokens.Font.Hint, TextTrimming = TextTrimming.CharacterEllipsis,
            }));
        text.Children.Add(first);
        var gap = TimelineCompare.Gap(opened.Record, r, _fightsShown[0].Duration, _fightsShown[i + 1].Duration);
        if (GapLine(gap) is { } line) text.Children.Add(line);
        var row = new DockPanel { Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        foreach (var e in new UIElement[] { bar, stop, text }) row.Children.Add(e);
        return row;
    }

    /// <summary>"+4.3억 · 8초 빠름": the compared fight against the opened one; null with nothing to compare.</summary>
    static TextBlock? GapLine(FightGap gap)
    {
        if (gap is { DpsText: null, TimeText: null }) return null;
        var line = Muted(new TextBlock { FontSize = Tokens.Font.Hint, ToolTip = "열린 전투와의 차이입니다." });
        if (gap.DpsText is { } dps)
        {
            var run = new System.Windows.Documents.Run(dps);
            if (gap.Side != 0) run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, gap.Side > 0 ? "SystemFillColorSuccessBrush" : "SystemFillColorCriticalBrush");
            line.Inlines.Add(run);
            if (gap.TimeText is not null) line.Inlines.Add(" · ");
        }
        if (gap.TimeText is { } time) line.Inlines.Add(time);
        return line;
    }
}
