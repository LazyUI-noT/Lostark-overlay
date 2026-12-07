using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>복사 (copy-merge.plan.md): one page on 전투 캔버스, opened from the 전체 view. This file is the page, its buttons and
/// 되돌리기; what is asked is in <c>SettingsWindow.CopyWindows.cs</c>. Off in Test.</summary>
public partial class SettingsWindow
{
    const string AllClasses = "*";   // 복사 → 대상: every 직업각인 and the template
    const string CopyHelp = "고른 창의 설정을 다른 프로필이나 직업각인에 복사합니다. 프로필 전체도 복사할 수 있습니다. 방금 한 복사는 되돌릴 수 있습니다.";
    static readonly TimeSpan ConfirmWindow = TimeSpan.FromSeconds(5);

    readonly CardStack _secCopyLink = new();   // the 전체 view's way in
    readonly StackPanel _copyFoot = new();     // what 복사 does, and its buttons: under the scrolled form, always in view
    CopyUndo? _lastCopy;   // the latest 복사, until the next one or SettingsSwapped (not saved)
    string? _copyResult;

    /// <summary>The active profile's 설정 was overwritten by a copy: App puts the windows on its spots and sizes, as for a switch.</summary>
    public event Action? ProfileOverwritten;

    /// <summary>The 전체 view's 복사 card: a button to the page.</summary>
    void FillCopyLink()
    {
        var p = Refill(_secCopyLink, "복사", "창 설정을 다른 프로필이나 직업각인에 복사합니다.");
        var open = new Button { Content = "복사 열기…", HorizontalAlignment = HorizontalAlignment.Left, ToolTip = CopyHelp };
        open.Click += (_, _) => ShowCopy();
        p.Children.Add(open);
    }

    void FillCopyPage()
    {
        var p = Refill(_secCopy, "복사", CopyHelp);
        p.IsEnabled = !_inTestProfile;
        if (_inTestProfile) p.Children.Add(Note("테스트 모드에서는 복사할 수 없습니다."));
        FillCopyForm(p);
        _copyFoot.IsEnabled = !_inTestProfile;
        CopyActions(_copyFoot);
    }

    /// <summary>The form is filled again after the event that changed it has ended.</summary>
    void RefillCopy() => Dispatcher.BeginInvoke(FillCopyPage);

    /// <summary>Puts a scope mark after <paramref name="label"/>'s text: on the 복사 page it says what kind of setting the block or
    /// the item copies, not the picked profile's (settings-redesign.plan.md: marks go where a scope applies).</summary>
    static T CopyMark<T>(T label, Scope scope, bool small = false) where T : FrameworkElement
    {
        var text = label as TextBlock ?? (label as ContentControl)?.Content as TextBlock;
        if (text is null) return label;
        var mark = new ScopeMarkView(scope, small, ScopeMarks.CopyTip(scope)) { Margin = new(Tokens.Space.Gap, 0, 0, 0) };
        text.Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Center });
        return label;
    }

    static ComboBox ProfileCombo(IEnumerable<int> profiles, int value, Action<int> set)
    {
        var c = Combo();
        c.MinWidth = 120;
        c.ItemsSource = profiles.Select(i => new ComboBoxItem { Content = $"프로필 {i + 1}", Tag = i }).ToList();
        c.SelectedItem = c.Items.Cast<ComboBoxItem>().First(i => (int)i.Tag == value);
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: int v } && v != value) set(v); };
        return c;
    }

    /// <summary>What a copy button's second click is for, right under it (it was in the footer, far from the buttons).</summary>
    static TextBlock ConfirmNote(string text) => UiBuild.Muted(new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Hair, 0, 0) });

    /// <summary>After a 복사 or 되돌리기 into <paramref name="profile"/>: saved, and shown at once when it is the active one.</summary>
    void AfterCopy(int profile)
    {
        if (profile == _s.ActiveProfile) _copy = null;   // 편집 중's copy is stale: Changed must not keep it over the 복사 (Reload takes a new one)
        Changed();
        CancelSync();   // 프로필 모두 적용 must not copy over the 복사 just made
        if (profile == _s.ActiveProfile) ProfileOverwritten?.Invoke();
    }

    /// <summary>되돌리기 for the latest 복사 only: until the next one (not saved). It puts back the whole target profile, edits made
    /// after the copy too, so it asks for a second click (user, 2026-11-24).</summary>
    Button UndoButton(CopyUndo undo)
    {
        var b = CopyButton("되돌리기", () => null, () => ("정말 되돌리기", "undo"), text => { _copyResult = text; RefillCopy(); }, () =>
        {
            _lastCopy = null;
            if (undo.Profile >= _s.Profiles.Count) return "되돌릴 수 없습니다.";
            RecordStep();
            bool done = _s.UndoCopy(undo);
            AfterCopy(undo.Profile);
            return done ? $"프로필 {undo.Profile + 1}: 복사 전으로 되돌렸습니다." : "되돌릴 수 없습니다.";
        });
        b.ToolTip = "방금 한 복사를 취소합니다. 복사 뒤에 그 프로필에서 바꾼 것도 함께 되돌립니다. 이미지는 되돌리지 않습니다.";
        return b;
    }

    /// <summary>A copy button. A click first asks <paramref name="refuse"/> (a note, nothing runs); when <paramref name="confirm"/>
    /// gives a label and a key, the first click only turns the button into that label for 5 s and the next with the same key
    /// runs <paramref name="run"/> (whose result is told by <paramref name="say"/>); no confirm: runs at once.</summary>
    Button CopyButton(string idle, Func<string?> refuse, Func<(string Armed, string Key)?> confirm, Action<string> say, Func<string> run)
    {
        var b = new Button { Content = idle };
        string? armedKey = null;
        var timer = new DispatcherTimer { Interval = ConfirmWindow };
        void Disarm() { timer.Stop(); armedKey = null; b.Content = idle; }
        timer.Tick += (_, _) => Disarm();
        b.Unloaded += (_, _) => Disarm();   // the page is rebuilt often: the timer goes with its button
        b.Click += (_, _) =>
        {
            if (refuse() is { } refusal) { Disarm(); say(refusal); return; }
            if (confirm() is { } c && armedKey != c.Key)
            {
                armedKey = c.Key;
                b.Content = c.Armed;
                timer.Stop();
                timer.Start();
                return;
            }
            Disarm();
            say(run());
        };
        return b;
    }

    /// <summary>복사 열기… (the 전체 view): the page in the inspector, on 전투 캔버스.</summary>
    internal void ShowCopy()
    {
        if (_canvas is null) return;
        _inspected = new("Copy", null, null);
        if (_area.Name != AreaOverlay) Go(AreaOverlay);   // ShowArea fills it
        else FillCopyInspector();
    }

    void FillCopyInspector()
    {
        InspectorHead.Children.Clear();
        var back = new Button { Content = "← 전체", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, Tokens.Space.Block), Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair) };
        back.Click += (_, _) => { _canvas?.Select(null); ShowInspector(null); };
        InspectorHead.Children.Add(back);
        InspectorHead.Children.Add(new TextBlock { Text = "복사", FontSize = Tokens.Font.Section, FontWeight = FontWeights.SemiBold });
        Detach(_secCopy);
        Inspector.Children.Clear();
        Inspector.Children.Add(_secCopy);
        _secCopy.HidesLeadHeading = true;   // the head above names it
        InspectorFoot.Child = _copyFoot;
    }
}
