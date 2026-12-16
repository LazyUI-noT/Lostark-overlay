using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>전투 기록's timeline page (records-timeline.design.md): a top bar (← 목록, the character and the fight, 보관 or
/// 비교 맞추기, 내보내기) and the timeline filling the rest of the page: the opened fight, and the ones its side list's 비교 adds.</summary>
public partial class SettingsWindow
{
    const double PageSpare = 40;   // the page's padding and the cards' edges below the timeline

    void FillTimeline(IReadOnlyList<(string File, FightRecord Record)> all)
    {
        if (all.FirstOrDefault(x => x.File == _opened) is not { File: not null } opened) { FillList(all); return; }
        var demo = DemoPhases.Take();
        if (demo is not null) DemoCompare(demo, opened, all);
        _compare.RemoveAll(f => all.FirstOrDefault(x => x.File == f) is not { File: not null } c || !Timeline.SameRaid(opened.Record, c.Record));
        var compared = _compare.Select(f => all.First(x => x.File == f)).ToList();
        var picked = new List<(string File, FightRecord Record)> { opened };
        picked.AddRange(compared);
        if (compared.Count > 0) _comparePhase = Math.Min(_comparePhase, picked.Max(x => x.Record.Phases.Count));
        ShowRecords(opened, compared, all);
        _secRecords.Children.Clear();
        foreach (var line in BestLines(all, opened)) _secRecords.Children.Add(line);
        _secRecords.Children.Add(TimelineBar(picked));
        if (_s.Phases.On && HasGateLines) _secRecords.Children.Add(PhaseClockRow());
        if (compared.Count == 0 && !opened.File.StartsWith(BinKey) && StoreOf(opened.File) is ({ } noteStore, var noteName) && !RecordStore.IsHeld(noteName))
            _secRecords.Children.Add(NoteBox(noteStore, noteName, opened.Record.Note));   // 메모, one fight only (user, 2026-12-07)
        var checks = ChartChecks(opened.Record);
        AddSkillRate(checks, opened, compared);
        _secRecords.Children.Add(checks);
        _secRecords.Children.Add(TimelineWithList(all, opened, compared));
        if (demo?.Card is { } card) _timeline.DemoCard(card);
        if (demo?.Zoom is var (from, to)) _timeline.DemoZoom(from, to);
        if (!_recordsHooked) { _recordsHooked = true; Body.SizeChanged += (_, _) => FitTimeline(); _timeline.IconsPicked += SetIcons; }
        Dispatcher.BeginInvoke(FitTimeline, DispatcherPriority.Loaded);
    }

    // Demo --phases-case and the switches beside it (DemoPhases): the others compared and the clock.
    void DemoCompare(DemoPhases.Ask ask, (string File, FightRecord Record) opened, IReadOnlyList<(string File, FightRecord Record)> all)
    {
        _s.Phases.ClockPerPhase = ask.Clock;
        if (RaidGates.FirstOrDefault(g => RaidData.Label(g) == DemoPhases.Gate) is { } gate)
            foreach (var (key, on) in ask.Lines) GateLines.SetTimeline(_s.Raids, gate, key, on);
        foreach (var (key, number) in ask.Moves) _movedLines[key] = number;
        foreach (var x in all) ClassProfiles.EditWindows(_s, RecordCharacter.ClassOf(x.Record)).TimelineSkill ??= SlotId.일반1;   // figures with a skill
        if (!ask.Compare) return;
        (_otherChars, _together) = (true, true);
        _compare.Clear();
        _compare.AddRange(all.Where(x => x.File != opened.File && Timeline.SameRaid(opened.Record, x.Record)).OrderByDescending(x => x.Record.StartedAt).Select(x => x.File));
    }

    // The side list's switches, for the app's run (user, 2026-12-08): 다른 캐릭터 adds the other characters' and the imported fights
    // of the opened one's raid; 동일관문 shows only that raid's fights; 동시 비교 lets more than one be compared at once.
    bool _otherChars, _sameGateOnly = true, _together;

    /// <summary>The timeline with this character's fights beside it (user, 2026-11-03): a row opens its fight; 비교 on a fight of
    /// the same raid · gate · difficulty puts its curves on the opened one's chart, one at a time unless 동시 비교
    /// (TimelineCompare). ★ marks the fight the DPS 미터기 compares with, a gold ring the list's 비교 choice.</summary>
    UIElement TimelineWithList(IReadOnlyList<(string File, FightRecord Record)> all, (string File, FightRecord Record) opened,
        IReadOnlyList<(string File, FightRecord Record)> compared)
    {
        string mine = ChipOf(opened);
        var list = new StackPanel();
        bool imported = IsImported(opened.File);   // who played an imported fight isn't known: no "same character" to ring
        string played = RecordCharacter.Of(opened.Record);   // [Test] holds every character's: the ring stays with the one played
        List<(string File, FightRecord Record)> fought = [.. all.Where(x => ChipOf(x) == mine && RecordCharacter.Of(x.Record) == played)];
        string? pick = fought.FirstOrDefault(x => _meterUses.Contains(x.File) && Timeline.SameRaid(opened.Record, x.Record)).File;
        string? ringed = imported ? null : TimelineCompare.Suggest(opened, fought, _s.CompareMode, pick);
        if (ringed is null && _s.CompareMode != CompareMode.선택) list.Children.Add(NoRingNote(imported));
        var switches = new WrapPanel { Margin = new(Tokens.Space.Gap, 0, 0, Tokens.Space.Gap) };
        void Switch(string text, bool on, string tip, Action<bool> set)
        {
            var b = RaisedToggle.Of(text, on, tip);
            b.Margin = new(0, 0, Tokens.Space.Tight, Tokens.Space.Tight);
            b.Click += (_, _) => { set(b.IsChecked == true); FillRecords(); };
            switches.Children.Add(b);
        }
        Switch("다른 캐릭터", _otherChars, "다른 캐릭터와 가져온 기록 중 같은 레이드 · 관문 · 난이도도 보여 줍니다.", on => _otherChars = on);
        Switch("동일관문", _sameGateOnly, "열린 전투와 같은 레이드 · 관문 · 난이도의 기록만 보여 줍니다.", on => _sameGateOnly = on);
        Switch("동시 비교", _together, $"켜면 최대 {TimelineCompare.MaxShown}개 전투를 한 그래프에 겹칩니다. 끄면 하나씩 비교합니다.", on =>
        {
            _together = on;
            var kept = TimelineCompare.Together(_compare, on);
            _compare.Clear();
            _compare.AddRange(kept);
        });
        list.Children.Add(switches);
        foreach (var x in all.Where(x => ChipOf(x) == mine && (!_sameGateOnly || x.File == opened.File || Timeline.SameRaid(opened.Record, x.Record))))
            list.Children.Add(SideRow(x, opened, x.File == ringed));
        if (_otherChars)
            foreach (var x in all.Where(x => ChipOf(x) is var chip && chip != mine && chip != TestChip && Timeline.SameRaid(opened.Record, x.Record)))
                list.Children.Add(SideRow(x, opened));
        var side = new ScrollViewer { Focusable = false, Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        PassWheelAtEnds(side);
        KeepSideScroll(side, list, $"{opened.File}|{ringed}");
        var column = new DockPanel { Width = 270, Margin = new(0, Tokens.Space.Gap, Tokens.Space.Gap, Tokens.Space.Tight) };
        if (compared.Count > 0)   // above the scrolling list, so it stays in view (user, 2026-12-15)
        {
            var locked = LockedCopies(opened, compared);
            DockPanel.SetDock(locked, Dock.Top);
            column.Children.Add(locked);
        }
        column.Children.Add(side);
        column.SetBinding(HeightProperty, new System.Windows.Data.Binding(nameof(ActualHeight)) { Source = _timeline });
        if (_timeline.Parent is Panel old) old.Children.Remove(_timeline);
        if (_timeline.MarkLayer.Parent is Panel was) was.Children.Remove(_timeline.MarkLayer);
        _timeline.MarkLayer.Margin = _timeline.Margin;
        var grid = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new GridLength(1, GridUnitType.Star) } } };
        Grid.SetColumn(_timeline, 1);
        Grid.SetColumn(_timeline.MarkLayer, 1);
        grid.Children.Add(column);
        grid.Children.Add(_timeline.MarkLayer);   // before the view: the circles come first in the tab order
        grid.Children.Add(_timeline);
        return grid;
    }

    const double RingWidth = 2;
    const string RingTag = "ring";

    string RingTip() => _s.CompareMode switch
    {
        CompareMode.최고DPS => "자동 비교 (최고 DPS): 이 캐릭터의 클리어 중 DPS가 가장 높은 전투입니다.",
        CompareMode.선택 => "선택 비교: DPS 미터기와 비교하도록 고른 전투입니다.",
        _ => "자동 비교 (최근): 이 캐릭터가 가장 최근에 클리어한 전투입니다.",
    } + " 비교를 누르면 그래프에 겹칩니다.";

    /// <summary>A 자동 비교 with no clear to ring says why.</summary>
    static TextBlock NoRingNote(bool imported)
    {
        var note = Muted(new TextBlock
        {
            Text = imported ? "가져온 기록에는 표시하지 않습니다." : "같은 캐릭터의 클리어 기록이 없습니다.", FontSize = Tokens.Font.Hint,
            TextWrapping = TextWrapping.Wrap, Margin = new(Tokens.Space.Gap, 0, 0, Tokens.Space.Gap),
        });
        return note;
    }

    double _sideScroll;
    string? _sideShows;   // the opened fight and the ring the side list was last built for

    /// <summary>The side list is built again on every press: it stays where it was. Another fight opened or another ring: the ringed
    /// row is scrolled in when it is out of view (the list only, never the page).</summary>
    void KeepSideScroll(ScrollViewer side, StackPanel list, string shows)
    {
        bool same = shows == _sideShows;
        double at = same ? _sideScroll : 0;
        _sideShows = shows;
        side.Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>   // once FitTimeline gave the list its height
        {
            side.ScrollToVerticalOffset(at);
            if (!same && list.Children.OfType<Border>().FirstOrDefault(b => b.Tag is RingTag) is { } ring)
            {
                double top = ring.TranslatePoint(new(0, 0), list).Y;
                if (top + ring.ActualHeight > side.ViewportHeight) side.ScrollToVerticalOffset(top - (side.ViewportHeight - ring.ActualHeight) / 2);
            }
            side.ScrollChanged += (_, _) => _sideScroll = side.VerticalOffset;
        });
    }

    /// <summary>One fight in the side list: the opened one marked, the same raid lit with a raised 비교, the rest dimmed; ★ on the
    /// fight the DPS 미터기 compares with, a gold ring round the 비교 choice's (<paramref name="ringed"/>).</summary>
    UIElement SideRow((string File, FightRecord Record) x, (string File, FightRecord Record) opened, bool ringed = false)
    {
        var r = x.Record;
        bool isOpened = x.File == opened.File, same = !isOpened && Timeline.SameRaid(opened.Record, r);
        var text = new StackPanel { Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent };
        string whose = ChipOf(x) == ChipOf(opened) ? "" : IsImported(x.File) ? $"{ImportChip} " : $"{RecordCharacter.Of(r)} · ";
        var first = new StackPanel { Orientation = Orientation.Horizontal };
        if (_meterUses.Contains(x.File))
        {
            var star = new TextBlock
            {
                Text = "★ ", VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Help,
                ToolTip = "실시간 비교: DPS 미터기가 이 레이드 · 관문 · 난이도에서 이 전투와 비교합니다. 타임라인 목록의 비교에서 바꿉니다.",
            };
            star.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
            first.Children.Add(star);
        }
        first.Children.Add(ResultBadge.Of(r.Cleared, size: 10));
        first.Children.Add(new TextBlock { Text = $"{whose}{r.StartedAt:MM-dd HH:mm}", VerticalAlignment = VerticalAlignment.Center, FontWeight = isOpened ? FontWeights.SemiBold : FontWeights.Normal });
        if (_s.CompareMode == CompareMode.최고DPS && (isOpened || same) && Timeline.MyDps(r) is { } dps)   // what the pick goes by
            first.Children.Add(Muted(new TextBlock { Text = $" · {AmountText.Dps(dps)}", VerticalAlignment = VerticalAlignment.Center }));
        text.Children.Add(first);
        // [logo] raid [difficulty] (user, 2026-11-10); a long raid name shortens, the capsule stays
        var logo = RaidBadgeView.Of(r.Gate, null, size: 10);
        var gate = Muted(new TextBlock { Text = r.Gate ?? "알 수 없음", FontSize = Tokens.Font.Hint, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        var difficulty = RaidBadgeView.Of(null, r.Difficulty, size: 10);
        difficulty.Margin = new(Tokens.Space.Gap, 0, 0, 0);
        var line = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (e, i) in new UIElement[] { logo, gate, difficulty }.Select((e, i) => (e, i)))
        {
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(e, i);
            line.Children.Add(e);
        }
        text.Children.Add(line);
        if (x.File == _bestOpen?.OldFile) text.Children.Add(Muted(new TextBlock { Text = "이전 최고 DPS", FontSize = Tokens.Font.Hint }));
        if (!isOpened) text.MouseLeftButtonUp += (_, _) => OpenRecord(x.File);
        var row = new DockPanel { Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair), Opacity = isOpened || same ? 1 : 0.45 };
        if (same)
        {
            var compare = RaisedToggle.Of("비교", _compare.Contains(x.File), "이 전투를 열린 전투의 그래프에 겹칩니다.");
            compare.Margin = new(Tokens.Space.Gap, 0, 0, 0);
            compare.Click += (_, _) => PressCompare(x.File);
            if (ringed) System.Windows.Automation.AutomationProperties.SetHelpText(compare, RingTip());
            DockPanel.SetDock(compare, Dock.Right);
            row.Children.Add(compare);
        }
        row.Children.Add(text);
        var box = new Border   // every row has the ring's room, so it moves nothing
        {
            Child = row, Padding = new(Tokens.Space.Gap - RingWidth, Tokens.Space.Tight - RingWidth, Tokens.Space.Gap - RingWidth, Tokens.Space.Tight - RingWidth),
            BorderThickness = new(RingWidth), BorderBrush = ringed ? RingGold() : Brushes.Transparent, CornerRadius = new(Tokens.Radius.Control), Background = Brushes.Transparent,
        };
        if (ringed) (box.Tag, box.ToolTip) = (RingTag, RingTip());
        if (isOpened) box.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");   // the theme's, light or dark
        return box;
    }

    /// <summary>Gives the timeline its fights, each in its own seconds, and where they sit. They are handed over again only when
    /// they changed, so the same ones keep their zoom.</summary>
    void ShowRecords((string File, FightRecord Record) opened, IReadOnlyList<(string File, FightRecord Record)> compared, IReadOnlyList<(string File, FightRecord Record)> all)
    {
        // The whole run on one chart, whichever of its files was opened: from this character's list only, so imported ones join only each other.
        IReadOnlyList<FightRecord> RunOf((string File, FightRecord Record) x) =>
            FightRegions.Chain(x.Record, all.Where(o => o.File is not null && ChipOf(o) == ChipOf(x)).Select(o => o.Record));
        var run = RunOf(opened);
        var whole = FightRegions.Join(run);
        FightRecord[] fights = [whole, .. compared.Select(x => FightRegions.Join(RunOf(x)))];   // a compared fight's parts are one fight too
        var scene = MakePhaseScene(whole, fights[1..]);
        double?[] caps = [CapOf(whole, imported: false), .. compared.Select((x, i) => CapOf(fights[i + 1], IsImported(x.File)))];
        bool lines = HasGateLines;
        var comparison = compared.Count > 0 || lines && _s.Phases.On
            ? PhaseCompare.Of([.. fights.Select((f, i) => new CompareFight(f, caps[i], _s.Meter.SkillRateExcludes ? UnhittableOf(f) : null))], _phaseGate, _lineRaids ?? _s.Raids, _s.Phases)
            : null;
        _verdict = comparison is null ? null : PhaseView.Verdict(FightNames(compared, opened), [.. fights.Select(f => f.Cleared)], comparison.Winner, [.. fights.Select(f => f.Duration)]);
        _fightsShown = fights;
        int phase = compared.Count > 0 && !lines ? _comparePhase : 0;   // 비교 맞추기: only where the gate has no lines to match by
        string same = string.Join("|", compared.Prepend(opened).Select(x => x.File + "#" + x.Record.StartedAt.Ticks)) + "@" + phase + "+" + string.Join(",", run.Select(f => f.StartedAt.Ticks));
        string shows = same + "~" + scene.Key + (lines && comparison is not null ? "|lines:" + string.Join(",", comparison.Slots.Select(s => $"{s.Key}:{s.Start:0.##}")) : "") + "|" + string.Join(",", caps);
        if (shows != _timelineShows)
        {
            bool again = _timelineShows?.StartsWith(same + "~", StringComparison.Ordinal) == true;   // only the split changed
            _timelineShows = shows;
            var faces = compared.Select((_, i) => RecordIcons(fights[i + 1])).ToList();
            var icons = RecordIcons(opened.Record);   // last: the chips a download swaps are the opened fight's
            _hasIcons = icons.Count > 0 || faces.Any(f => f.Count > 0);
            var map = lines && comparison is not null ? ChartMap.Of(comparison.Axis, fights)
                : ChartMap.Offsets([.. compared.Prepend(opened).Select((x, i) => (fights[i].Duration, compared.Count > 0 ? Timeline.Offset(x.Record, phase) : 0))]);
            _timeline.Show([new(whole, TimelineView.CompareLook.Same, "", icons, caps[0]),
                    .. compared.Select((x, i) => new TimelineView.ComparedFight(fights[i + 1], LookOf(x, opened), LabelOf(x, opened), faces[i], caps[i + 1]))],
                map, FightRegions.Of(whole, RaidGates), UnhittableOf(whole), max => RaidData.HpPerLine(RaidGates, whole.Gate, max), MarksOf(whole), keepView: again);
        }
        _timelineWhole = whole;
        _timeline.Phases = scene;
        _timeline.Comparison = lines ? comparison : null;
        // A 4-man gate (by the fight's boss HP, else its name): the party's buff share too. Set before KeyName, which redraws.
        var r = opened.Record;
        _timeline.BuffShareShown = _s.Meter.BuffShare() != ThreeWay.끄기;
        var named = RaidGates.FirstOrDefault(g => RaidData.Label(g) == r.Gate);
        // 서포터 확인 (support-proof.plan.md): a support's fight says whether it was proven (A) or stays locked (B); a dealer's says nothing.
        _timeline.ProofNote = f => f.Members.FirstOrDefault(m => m.Name == f.Me)?.Role != MeterRole.서포터 ? null
            : ProofSigner.Valid(f, Platform.ProofKey.Key) ? "서포터 확인됨" : Services.BuffUnlock.Locked ? "서포터 확인 안 됨 · 잠김" : "서포터 확인 안 됨";
        _timeline.SmallParty = (RaidData.ByHp(RaidGates, BossBook.FightHp(r.Boss))?.Gate ?? named)?.SmallParty == true;
        _timeline.KeyName = SlotKeyName;
        _timeline.UseIcons = _useIcons ?? _hasIcons;
        _timeline.HasIcons = _hasIcons;
        _timeline.FontScale = Math.Clamp(_s.RecordFontPercent, Settings.MinRecordFont, Settings.MaxRecordFont) / 100.0;
    }

    // Lines switched off count too: the fights still start a 구간, so the figures stay and 비교 맞추기 is for gates with no line at all.
    bool HasGateLines => _phaseGate is { } gate && GateLines.Of(gate, _s.Raids).Count > 0;

    /// <summary>A fight's own buff lock cap (null: unlocked): 서포터 확인 lifts it, on this PC's fights only.</summary>
    double? CapOf(FightRecord f, bool imported)
    {
        var named = RaidGates.FirstOrDefault(g => RaidData.Label(g) == f.Gate);
        return PhaseView.CapOfFight(Services.BuffUnlock.Locked, imported, ProofSigner.Valid(f, Platform.ProofKey.Key),
            BuffLock.CapFor(RaidGates, BuffCaps, BossBook.FightHp(f.Boss), named, f.Difficulty));
    }

    /// <summary>The fights as the header names them, the opened one first; each ends in 전투.</summary>
    static string[] FightNames(IReadOnlyList<(string File, FightRecord Record)> compared, (string File, FightRecord Record) opened) =>
        ["열린 전투", .. compared.Select(x => compared.Count == 1 ? "비교 전투" : $"{LabelOf(x, opened)} 전투")];

    /// <summary>Demo `--timeline-hover=`: the hover line at a second of the opened fight, for shot.ps1.</summary>
    internal void SetTimelineHover(double second) => _timeline.DemoHover(second);

    FightRecord? _timelineWhole;   // the run on the chart: what the skill average counts
    IReadOnlyList<FightRecord> _fightsShown = [];   // the fights on the chart, the opened one first
    string? _verdict;   // who was faster, for the top bar

    IReadOnlyList<(double T, bool Enter)> MarksOf(FightRecord f) =>
        Timeline.GimmickMarks(f, (RaidData.ByHp(RaidGates, BossBook.FightHp(f.Boss))?.Gate ?? RaidGates.FirstOrDefault(g => RaidData.Label(g) == f.Gate))?.IsShadow == true);

    IReadOnlyList<(double From, double To)> UnhittableOf(FightRecord f) =>
        Timeline.Outside(Timeline.BossUnhittable(f, max => RaidData.HpPerLine(RaidGates, f.Gate, max)), Timeline.GimmickSpans(f, MarksOf(f)));

    /// <summary>Beside the chart's checks: a skill to ring and average, picked per class · 직업각인 whatever the meter counts (with none
    /// saved, the first skill used: no fallback to the meter's, decisions meter-timeline), 보스 타격 불가 제외, and the average of the opened fight and each compared one of its class.</summary>
    void AddSkillRate(Panel row, (string File, FightRecord Record) opened, IReadOnlyList<(string File, FightRecord Record)> compared)
    {
        var whole = _timelineWhole ?? opened.Record;
        string key = RecordCharacter.ClassOf(opened.Record);
        var used = whole.Events.Where(e => e.Name == whole.Me && e.Kind == RecordEventKind.사용).Select(e => (SlotId)e.What).ToHashSet();
        if (ClassProfiles.WindowsOf(_s, key).TimelineSkill is { } pick) used.Add(pick);
        var skill = Combo();
        skill.MinWidth = 110;
        skill.VerticalAlignment = VerticalAlignment.Center;
        skill.ItemsSource = SkillChoices(SlotKeyName, SlotInfo.All.Where(used.Contains), aden: used);   // an 아덴 slot the record shows cast is that class's 아덴 skill
        skill.SelectedItem = skill.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (SlotId?)i.Tag == ClassProfiles.WindowsOf(_s, key).TimelineSkill) ?? skill.Items[0];
        var exclude = new CheckBox
        {
            Content = "보스 타격 불가 제외", IsChecked = _s.Meter.SkillRateExcludes, VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, Tokens.Space.Block, 0),
            ToolTip = "평균을 낼 때 보스 타격 불가 시간과 그 사이에 쓴 스킬을 뺍니다."
        };
        var rate = BarText("", bold: true);
        var sameClass = compared.Where(x => RecordCharacter.ClassOf(x.Record) == RecordCharacter.ClassOf(opened.Record)).ToList();   // a slot is another skill in another class
        void Update()
        {
            var slot = ClassProfiles.WindowsOf(_s, key).TimelineSkill;
            _timeline.Picks = [.. _fightsShown.Select(f => ClassProfiles.WindowsOf(_s, RecordCharacter.ClassOf(f)).TimelineSkill)];
            exclude.Visibility = slot is null ? Visibility.Collapsed : Visibility.Visible;
            rate.Text = slot is { } s ? $"{SlotKeyName(s)} {PageRate(whole, s)}" + string.Concat(sameClass.Select(x => $" · {LabelOf(x, opened)} {PageRate(x.Record, s)}")) : "";
        }
        skill.SelectionChanged += (_, _) =>
        {
            if (skill.SelectedItem is not ComboBoxItem item) return;
            ClassProfiles.EditWindows(_s, key).TimelineSkill = (SlotId?)item.Tag;
            Changed();
            Update();
        };
        exclude.Click += (_, _) =>
        {
            _s.Meter.SkillRateExcludes = exclude.IsChecked == true;
            Changed();
            _levelFocus = "exclude";
            FillRecords();   // the 구간 figures and the card leave that time out too
        };
        if (_levelFocus == "exclude")
        {
            _levelFocus = null;
            Dispatcher.BeginInvoke(() => exclude.Focus(), DispatcherPriority.Loaded);
        }
        // One group, so it wraps whole beside the chart's checks (user, 2026-11-09): the skill, its rate, then 제외 for it.
        rate.Margin = new(Tokens.Space.Gap, 0, 0, 0);
        exclude.Margin = new(Tokens.Space.Card, 0, 0, 0);
        exclude.MinWidth = 0;
        var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in new UIElement[] { BarText("스킬"), skill, rate, exclude }) group.Children.Add(e);
        row.Children.Add(group);
        Update();
    }

    /// <summary><see cref="RateOf"/> as the timeline's page writes it: "3.3/m".</summary>
    string PageRate(FightRecord f, SlotId s) => PhaseView.Rate(Timeline.SkillRate(f, s, _s.Meter.SkillRateExcludes ? UnhittableOf(f) : []));

    /// <summary>My casts of <paramref name="s"/> a minute, 보스 타격 불가 taken off when 제외 is on.</summary>
    string RateOf(FightRecord f, SlotId s) =>
        Timeline.SkillRate(f, s, _s.Meter.SkillRateExcludes ? UnhittableOf(f) : []) is { } n ? $"{n:0.0}회/분" : "–";

    /// <summary>A compared fight's look: the opened character's, my other character's, or imported.</summary>
    static TimelineView.CompareLook LookOf((string File, FightRecord Record) x, (string File, FightRecord Record) opened) =>
        IsImported(x.File) || DemoPhases.Imported(x.Record) ? TimelineView.CompareLook.Imported
            : ChipOf(x) == ChipOf(opened) ? TimelineView.CompareLook.Same : TimelineView.CompareLook.OtherCharacter;

    /// <summary>A compared fight in the legend: its date, with its character or [가져옴] and class when not the opened one's.</summary>
    static string LabelOf((string File, FightRecord Record) x, (string File, FightRecord Record) opened) => LookOf(x, opened) switch
    {
        TimelineView.CompareLook.Imported => $"{ImportChip} {RecordCharacter.ClassOf(x.Record)} {x.Record.StartedAt:MM-dd HH:mm}",
        TimelineView.CompareLook.OtherCharacter => $"{RecordCharacter.Of(x.Record)} {x.Record.StartedAt:MM-dd HH:mm}",
        _ => $"{x.Record.StartedAt:MM-dd HH:mm}",
    };

    /// <summary>The top bar: ← 목록, the character and the fight(s), 보관 for one fight or 비교 맞추기 for two, 아이콘 / 키 when
    /// the fight has icons, and 내보내기.</summary>
    UIElement TimelineBar(IReadOnlyList<(string File, FightRecord Record)> picked)
    {
        var first = picked[0];
        // Two rows (user, 2026-11-09): what the fight is, then what can be done with it, on the right. One row wrapped anywhere.
        var bar = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Tight) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 0, 0, Tokens.Space.Tight) };
        var back = new Button { Content = "← 목록", Margin = new(0, 0, Tokens.Space.Block, 0) };
        back.Click += (_, _) => CloseRecord();
        bar.Children.Add(back);
        bar.Children.Add(BarText(ChipOf(first), bold: true));
        foreach (var (x, i) in picked.Select((x, i) => (x, i)))   // each fight: date · gate, its difficulty capsule, its length
        {
            if (i > 0) bar.Children.Add(BarText("vs"));
            bar.Children.Add(BarText($"{x.Record.StartedAt:MM-dd HH:mm} ·"));
            bar.Children.Add(RaidBadgeView.Of(x.Record.Gate, null));   // [logo] raid [difficulty] (user, 2026-11-10)
            bar.Children.Add(new TextBlock { Text = x.Record.Gate ?? "알 수 없음", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
            var difficulty = RaidBadgeView.Of(null, x.Record.Difficulty);
            difficulty.Margin = new(0, 0, Tokens.Space.Block, 0);
            bar.Children.Add(difficulty);
            bar.Children.Add(BarText(PhaseView.Clock(x.Record.Duration)));
            if (RecordPower.Label(x.Record) is { } power)   // item level · 전투력 when saved (lostark-api.plan.md phase 5), in the 직업각인's role colour
            {
                var text = BarText(power);
                text.Foreground = HomeworkWindow.RoleBrush(MenuPower.RoleIn(_chars.Classes, CombatPowerBook.KeyOf(x.Record.MySubclass)));
                bar.Children.Add(text);
            }
        }
        if (picked.Count == 1)
        {
            var slots = PartySlotsView.Of(first.Record, _chars.Classes, StoreOf(first.File).Item1 is null ? null : (i, mate) => PickMate(first.File, i, mate), withMe: true);
            slots.Margin = new(0, 0, Tokens.Space.Block, 0);
            bar.Children.Add(slots);
            if (Timeline.AmsuGain(first.Record) is var (mine, all, share))   // 10.35% of the damage done while a bomb was up
                bar.Children.Add(BarText($"암수 이득: 내 {AmountText.Damage(mine)} ({share * 100:0.0}%) · 전체 {AmountText.Damage(all)}"));
            if (!IsImported(first.File)) actions.Children.Add(KeepButton(first.File, first.Record.Kept, new(0, 0, 12, 0)));   // imported: kept for good, no 보관 (as in the list)
        }
        else
        {
            if (_verdict is { } verdict) bar.Children.Add(BarText(verdict, bold: true));
            if (!HasGateLines) actions.Children.Add(AlignBox(picked));
        }
        AddMovedLines(actions);
        actions.Children.Add(PhasesToggle());
        var lines = LinesButton(_phaseGate);
        lines.Margin = new(0, 0, Tokens.Space.Gap, 0);
        actions.Children.Add(lines);
        var export = new Button { Content = picked.Count > 1 ? $"내보내기 ({picked.Count})" : "내보내기", Margin = new(Tokens.Space.Block, 0, 0, 0), ToolTip = "보이는 전투를 다른 사람에게 보낼 파일로 저장합니다." };
        export.Click += (_, _) => ExportFights([.. picked.Select(x => x.Record)]);
        actions.Children.Add(export);
        return new StackPanel { Children = { bar, actions } };
    }

    /// <summary>What the chart shows: its kinds of line, 보스 HP, 보스 타격 불가, and each player.</summary>
    WrapPanel ChartChecks(FightRecord r)
    {
        var row = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Tight) };
        CheckBox Box(string text, bool on, Action<bool> set)
        {
            // MinWidth 0: Fluent's 120 left a wide gap after a short label (user, 2026-11-09)
            var box = new CheckBox { Content = text, IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Card, 0), MinWidth = 0 };
            box.Click += (_, _) => set(box.IsChecked == true);
            row.Children.Add(box);
            return box;
        }
        void Part(string text, TimelineView.ChartParts part) => Box(text, _timeline.Parts.HasFlag(part), on =>
            _timeline.Parts = on ? _timeline.Parts | part : _timeline.Parts & ~part);
        Part("초당 피해량", TimelineView.ChartParts.Dps);
        Part("피해량", TimelineView.ChartParts.Damage);
        Part("보스 HP", TimelineView.ChartParts.BossHp);
        Part("보스 타격 불가", TimelineView.ChartParts.Unhittable);
        foreach (string name in r.Samples.Select(s => s.Name).Distinct().OrderBy(n => n != r.Me))
            Box(name, _timeline.Shows(name), on => _timeline.SetShown(name, on));
        return row;
    }

    static TextBlock BarText(string text, bool bold = false) => new()
    {
        Text = text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Block, 0),
    };

    /// <summary>보관 as a button, gold (the theme's on colour) and reading 보관 중 while kept (user, 2026-11-10, 2026-12-07). Off on a
    /// fight past the newest <see cref="Settings.RecordKeep"/>, it goes to the 휴지통 at once, after a warning.</summary>
    System.Windows.Controls.Primitives.ToggleButton KeepButton(string file, bool kept, Thickness margin)
    {
        var (store, name) = StoreOf(file);
        var keep = new System.Windows.Controls.Primitives.ToggleButton
        {
            Content = KeepLabel(kept), IsChecked = kept, Margin = margin, Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), VerticalAlignment = VerticalAlignment.Center,
            Style = TryFindResource(typeof(System.Windows.Controls.Primitives.ToggleButton)) as Style,
            ToolTip = kept ? "보관을 풉니다. 최근 기록 수 밖의 기록이면 바로 휴지통으로 갑니다." : "보관하면 최근 기록에서 밀려나도 보관 탭에 남습니다.",
        };
        HookKeep(keep, file);
        System.Windows.Automation.AutomationProperties.SetName(keep, "보관");   // the label is a grid now: screen readers get the word
        return keep;
    }

    /// <summary>보관 on or off by a toggle (the timeline's button, the list's ★): off on a fight past the newest
    /// <see cref="Settings.RecordKeep"/> sends it to the 휴지통 at once, after a warning.</summary>
    void HookKeep(System.Windows.Controls.Primitives.ToggleButton keep, string file)
    {
        var (store, name) = StoreOf(file);
        keep.Click += (_, _) =>
        {
            bool on = keep.IsChecked == true;
            if (!on && store?.UnkeepWouldBin(name, _s.RecordKeep) == true
                && !Warn(WarningKind.UnkeepToBin, "이 기록은 최근 기록 수 밖이라 보관을 풀면 바로 휴지통으로 갑니다. 휴지통에서 복원을 누르면 돌아옵니다."))
            {
                keep.IsChecked = true;
                return;
            }
            RecordAction(() => store?.SetKept(name, on, _s.RecordKeep));
        };
    }

    /// <summary>보관 or 보관 중, both laid in one cell with the unshown one hidden, so the button keeps the width of the longer
    /// and doesn't change size when it lights up (user, 2026-12-07).</summary>
    static Grid KeepLabel(bool kept) => new()
    {
        Children =
        {
            new TextBlock { Text = "보관", HorizontalAlignment = HorizontalAlignment.Center, Visibility = kept ? Visibility.Hidden : Visibility.Visible },
            new TextBlock { Text = "보관 중", HorizontalAlignment = HorizontalAlignment.Center, Visibility = kept ? Visibility.Visible : Visibility.Hidden },
        },
    };

    /// <summary>비교 맞추기: the two fights line up at the start, or at the start of a phase.</summary>
    StackPanel AlignBox(IReadOnlyList<(string File, FightRecord Record)> picked)
    {
        int phases = picked.Max(x => x.Record.Phases.Count);
        var align = Combo();
        align.ItemsSource = Enumerable.Range(0, phases + 1).Select(i => new ComboBoxItem { Content = i == 0 ? "전투 시작" : $"페이즈 {i + 1} 시작", Tag = i }).ToList();
        align.SelectedIndex = _comparePhase;
        align.SelectionChanged += (_, _) => { if (align.SelectedItem is ComboBoxItem { Tag: int i }) { _comparePhase = i; FillRecords(); } };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new(0, 0, Tokens.Space.Block, 0),
            Children = { BarText("비교 맞추기"), align },
        };
    }

    /// <summary>아이콘 / 키: my lane's casts drawn with their icons or with their keys.</summary>
    void SetIcons(bool on)
    {
        _useIcons = on;
        FillRecords();
    }

    /// <summary>The timeline takes the rest of the page under its bar; its curves grow into the room.</summary>
    void FitTimeline()
    {
        if (!_timeline.IsDescendantOf(_secRecords)) return;
        _timeline.MinHeight = Math.Max(0, Body.ActualHeight - (_secRecords.ActualHeight - _timeline.ActualHeight) - PageSpare);
    }
}
