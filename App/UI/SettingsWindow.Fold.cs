using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The redesign's shared pieces on the window (settings-redesign.plan.md): a page of folding sections for an area with
/// several, the scope marks (on a section's header and on rows that differ from it), and the folding skill group cards. A page
/// adds its data in one place each: <see cref="SectionSummaries"/> for the one-line summaries, <c>Core/Domain/Settings/ScopeMarks.cs</c>
/// for the marks.</summary>
public partial class SettingsWindow
{
    /// <summary>The one-line summary of a section while it is folded: (area, section) → text from the live settings. A section
    /// with no entry shows none.</summary>
    readonly Dictionary<(string Area, string Section), Func<string>> _sectionSummaries = [];

    /// <summary>The page on screen when the area has several sections; null otherwise.</summary>
    SectionFold? _fold;

    // Marks built so far; <see cref="RefreshBadges"/> brings them to the picked profile and 편집 중. Weak: a rebuilt panel drops its marks.
    readonly List<WeakReference<ScopeMarkView>> _scopeMarks = [];
    bool _scopeRowsQueued;

    void AddSummary(string area, string section, Func<string> text) => _sectionSummaries[(area, section)] = text;

    /// <summary>The summaries of the pages ported so far, built from the live settings (the mock's sum: lines). A page that
    /// folds adds its own here.</summary>
    void RegisterSummaries()
    {
        RegisterOnStates();
        RegisterOtherSummaries();
        AddSummary(AreaSkills, "창 구성", () => $"{(_s.Apart ? "따로" : "합쳐서")} · 빈 칸 줄이기 {(Target.Overlay.CloseGaps ? "켬" : "끔")}");
        AddSummary(AreaSkills, "내 스킬", () =>
        {
            if (!TrayToggles.IsShown(_s, OverlayPart.Skills)) return "스킬 칸 꺼짐";
            var mine = ClassProfiles.Of(_s, ShownClass).Mine;
            string style = mine.CooldownStyle switch { CooldownStyle.Sweep => "회전", CooldownStyle.Fill => "채움", _ => "채움 + 빗금" };
            int groups = Enum.GetValues<SlotGroup>().Count(g => mine.Groups.GetValueOrDefault(g, true));
            return $"{style} · 남은 쿨 {(mine.ShowTimer ? "표시" : "숨김")} · {groups}그룹";
        });
        AddSummary(AreaSkills, "칸 모양", () =>
        {
            double gold = Target.Overlay.GoldThickness;
            return $"불투명도 {Target.Overlay.BoxOpacity * 100:0}% · 쿨 숫자 {Target.Overlay.TimerFont:0.#} · 금테 {(gold == 0 ? "끔" : $"{gold:0.#} px")}";
        });
        AddSummary(AreaGauge, AreaGauge, () =>
        {
            if (!ClassProfiles.Of(_s, ShownClass).Mine.Gauge) return "꺼짐";
            string read = _s.Gauge.ReadMode switch { GaugeReadMode.SteadyRise => "작은 상승", GaugeReadMode.Predicted => "스킬별 예측", _ => "기본 읽기" };
            return $"{(_s.Gauge.RaidOnly ? "자동" : "항상")} · {Target.Gauge.Thickness:0} px · {read}";
        });
        AddSummary(AreaGauge, SecGaugeBar, () =>
            !ClassProfiles.Of(_s, ShownClass).Mine.Gauge ? "꺼짐"
            : ShownSubclass is { } picked ? $"{picked.Class.Name} · {picked.Sub}" : "편집할 직업각인을 고르면 나옵니다");
    }

    /// <summary>The sections that follow a switch outside their own header: what turns their title bright or dimmed. A section
    /// with a header switch and an isOn needs nothing here (<see cref="CardStack.IsOn"/>).</summary>
    void RegisterOnStates()
    {
        bool Gauge() => ClassProfiles.Of(_s, ShownClass).Mine.Gauge;
        GaugeBox.Follows(Gauge);
        GaugeBox.KeepOpenWhile(() => EditedHasRing() && _s.Ring.On);   // 전투자원 창 is in this section, with its own switch
        GaugeBarBox.Follows(Gauge);
        _secSkillLook.Follows(() => TrayToggles.IsShown(_s, OverlayPart.Skills));
        _secBuffs.Follows(() => BuffOrder.Shown.Any(_s.Buffs.Shows));
        _secDebuffs.Follows(() => _s.Debuffs.Raid != Raid.없음 || _s.Raids.DebuffsAuto);
    }

    /// <summary>The page was just entered: its open section starts folded while off (<see cref="SectionDefault"/>).</summary>
    void FoldOffSection()
    {
        var cards = _area.Sections.FirstOrDefault(s => s.Name == _area.Shown).Panel as CardStack;
        (_area.AllFolded, _area.FoldedForOff) = SectionDefault.OnEntry(_area.AllFolded, _area.FoldedForOff,
            cards is null || cards.IsOn || cards.KeepsOpen, _sectionAsked);
    }

    /// <summary>A mark for <paramref name="scope"/>, kept current with the profile and 편집 중.</summary>
    ScopeMarkView NewScopeMark(Scope scope, bool small)
    {
        var mark = new ScopeMarkView(scope, small);
        mark.Update(_s.ActiveProfile, ShownClass);
        _scopeMarks.Add(new(mark));
        return mark;
    }

    void RefreshScopeMarks()
    {
        _scopeMarks.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var w in _scopeMarks)
            if (w.TryGetTarget(out var mark)) mark.Update(_s.ActiveProfile, ShownClass);
    }

    /// <summary>Gives the rows of <paramref name="panel"/> that <see cref="ScopeMarks.Row"/> lists a small mark after their label.
    /// Safe to run again: a label with a mark is left alone.</summary>
    void AddRowScopes(DependencyObject panel, string area, string section, bool inCheck = false)
    {
        if (!ScopeMarks.RowExceptions.ContainsKey((area, section))) return;
        // A main switch moved into the section's header (CardStack.SetHeaderSwitch) is no longer under the panel: its mark too.
        if (panel is CardStack { HeaderSwitch: { } header } && LogicalTreeHelper.GetParent(header) != panel) AddRowScopes(header, area, section, header is CheckBox);
        foreach (var child in LogicalTreeHelper.GetChildren(panel).OfType<DependencyObject>())
        {
            if (child is not TextBlock label) { AddRowScopes(child, area, section, inCheck || child is CheckBox); continue; }
            if (label.Inlines.OfType<InlineUIContainer>().Any(c => c.Child is ScopeMarkView)) continue;
            string text = System.Windows.Automation.AutomationProperties.GetName(label) is { Length: > 0 } named ? named : label.Text;
            if (ScopeMarks.Row(area, section, text, inCheck) is not { } scope) continue;
            var mark = NewScopeMark(scope, small: true);
            mark.Margin = new(Tokens.Space.Gap, 0, 0, 0);
            label.Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Center });
        }
    }

    /// <summary>After the edit that changed a page, once its rows are rebuilt (those run at normal priority): the row marks again.</summary>
    void QueueScopeRows()
    {
        if (_scopeRowsQueued) return;
        _scopeRowsQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _scopeRowsQueued = false;
            _fold?.RefreshLit();
            foreach (var (name, panel) in ShownSections()) AddRowMarks(panel, _area.Name, name);
        }, DispatcherPriority.Loaded);
    }

    IEnumerable<(string Name, StackPanel Panel)> ShownSections() => _fold is not null ? _area.Sections : _area.Sections.Where(s => s.Name == _area.Shown);

    /// <summary>The page of <see cref="_area"/> with several sections: stacked headers, <see cref="Area.Shown"/> open.</summary>
    void ShowFoldedBody()
    {
        string area = _area.Name;
        if (_pageEntered) FoldOffSection();
        (_pageEntered, _sectionAsked) = (false, false);
        if (_demoFold == "all") _area.AllFolded = true;
        else if (_demoFold is { } open && _area.Sections.Any(s => s.Name == open)) (_area.Shown, _area.AllFolded) = (open, false);
        var entries = _area.Sections.Select(s =>
        {
            Detach(s.Panel);
            var scope = ScopeMarks.Of(area, s.Name);
            var summary = _sectionSummaries.GetValueOrDefault((area, s.Name));
            return new SectionFold.Entry(s.Name, s.Panel, scope is { } sc ? NewScopeMark(sc, small: false) : null, summary);
        }).ToList();
        _fold = new SectionFold(entries, _area.AllFolded ? null : _area.Shown, name =>
        {
            (_area.AllFolded, _area.FoldedForOff) = (name is null, false);
            if (name is null) return;   // folded shut: the preview stays on the section last open
            _area.Shown = name;
            _shownPage = (area, name);
            ShowPreview();
            DiagnosticsMaybeChanged();
        });
        _fold.Moving += ClearNewsMarks;   // dots belong to rows on screen: not while a body slides
        _fold.Settled += ShowNews;
        Form.MaxWidth = FormMaxWidth;
        Form.HorizontalAlignment = HorizontalAlignment.Left;
        FitFoldWidth();
        if (!_foldFitHooked) { _foldFitHooked = true; Body.SizeChanged += (_, e) => { if (e.WidthChanged) FitFoldWidth(); }; }
        Form.Children.Add(_fold.Root);
        foreach (var s in _area.Sections) AddRowMarks(s.Panel, area, s.Name);
        ShowCardBadges(_fold.Root, true);
    }

    bool _foldFitHooked;

    /// <summary>A folding page keeps the width its open section gives it (the rows are as wide as the form), also when every
    /// section is folded: left-aligned, the form would shrink to the headers' text (user, 2026-12-03). <see cref="FoldSlide.FormWidth"/>;
    /// the form's MaxWidth still caps it.</summary>
    void FitFoldWidth()
    {
        if (_fold is null) return;
        if (FoldSlide.FormWidth(Body.ActualWidth - ScrollbarRoom, FormSides) is { } width) Form.Width = width;
    }

    /// <summary>The page leaves the window (another page, the inspector): the panels go back to being free.</summary>
    void ReleaseFold()
    {
        _fold?.Release();
        _fold = null;
    }

    // ── folding skill groups (내 스킬) ───────────────────────────────

    /// <summary>Folded skill groups this window session, by group name; not saved. A group not listed starts as its caller says.</summary>
    readonly Dictionary<string, bool> _groupFolded = [];

    /// <summary>A card of rows that folds on its title (settings-redesign.plan.md): the title is a <see cref="FoldHeader"/> at the
    /// top of the card, the rows are added with <see cref="Add"/> and hide while it is folded.</summary>
    sealed class FoldGroup
    {
        readonly List<UIElement> _rows = [];
        readonly FoldHeader _header;
        readonly Panel _panel;
        readonly Dictionary<string, bool> _state;
        readonly string _key;
        bool _folded;

        public FoldGroup(Panel panel, Dictionary<string, bool> state, string key, string title, string summary, bool startFolded)
        {
            (_panel, _state, _key) = (panel, state, key);
            _folded = state.TryGetValue(key, out var kept) ? kept : startFolded;
            _header = new FoldHeader(title, section: false) { Summary = summary, Margin = new(0, 0, 0, Tokens.Space.Gap) };
            CardStack.SetTitle(_header, CardTitle.Fold);
            _header.Click += (_, _) => Toggle();
            panel.Children.Add(_header);
            Apply();
        }

        /// <summary>The group's own switch is on (<see cref="FoldHeader.Lit"/>).</summary>
        public bool Lit { set => _header.Lit = value; }

        /// <summary>The one line on the title while folded.</summary>
        public string Summary { set => _header.Summary = value; }

        /// <summary>Adds a row (or a note) that belongs to the group.</summary>
        public void Add(UIElement row)
        {
            _rows.Add(row);
            _panel.Children.Add(row);
            SettingsRegistry.Unfold.AddOrUpdate(row, () => { if (_folded) Toggle(); });
            row.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        }

        void Toggle()
        {
            _folded = !_folded;
            _state[_key] = _folded;
            Apply();
        }

        void Apply()
        {
            _header.Open = !_folded;
            // Folded, the card is just the title line: no gap under it.
            _header.Margin = new(0, 0, 0, _folded ? 0 : Tokens.Space.Gap);
            foreach (var row in _rows) row.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
