using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The 복사 page's form (copy-merge.plan.md): 창 골라 복사 (가져올 곳 → 대상 → 복사할 창) or 프로필 전체, the confirm line,
/// 복사 and 되돌리기. What a window brings, what is refused and what gets overwritten is <see cref="WindowCopy"/>'s and
/// <see cref="Settings.CopyWindows"/>'s; this file only asks and shows.</summary>
public partial class SettingsWindow
{
    bool _copyWhole;                                     // 프로필 전체
    int? _copyFromProfile, _copyToProfile;               // null: the active one, and the one after it
    string? _copyFromClass, _copyToClass;                // null: 편집 중, and the same one
    bool _copyFromMembers, _copyToMembers, _copyPlaces;
    readonly HashSet<CopyWindow> _copyPicked = [CopyWindow.스킬칸];

    static IEnumerable<int> ProfileNumbers => Enumerable.Range(0, OverlayProfile.Count);

    /// <summary>The 복사 the form shows now (sides defaulted, clamped to what exists).</summary>
    WindowCopyRequest CopyNow()
    {
        int from = _copyFromProfile ?? _s.ActiveProfile;
        int to = _copyToProfile ?? (from + 1) % OverlayProfile.Count;
        if (_copyWhole && to == from) to = (from + 1) % OverlayProfile.Count;
        string fromClass = ClassPicker.Normalize(_copyFromClass, ShownClass, PickerEntries);
        string? toClass = _copyToClass == AllClasses ? null : ClassPicker.Normalize(_copyToClass, fromClass, PickerEntries);
        return new(from, fromClass, _copyFromMembers, to, toClass, _copyToMembers, _copyPicked.ToHashSet(), _copyPlaces);
    }

    void FillCopyForm(Panel p)
    {
        var r = CopyNow();
        p.Children.Add(CopyModes());
        if (_copyWhole)
        {
            p.Children.Add(Row("가져올 프로필", ProfileCombo(ProfileNumbers, r.FromProfile, v => { _copyFromProfile = v; RefillCopy(); })));
            p.Children.Add(Row("대상 프로필", ProfileCombo(ProfileNumbers.Where(i => i != r.FromProfile), r.ToProfile, v => { _copyToProfile = v; RefillCopy(); })));
        }
        else
        {
            CopyWhat(p, r);
            CopySide(p, "가져올 곳", r.FromProfile, v => _copyFromProfile = v, r.FromClass, v => _copyFromClass = v, [], r.FromMembers, v => _copyFromMembers = v);
            CopySide(p, "대상", r.ToProfile, v => _copyToProfile = v, r.ToClass ?? AllClasses, v => _copyToClass = v, [AllClasses], r.ToMembers, v => _copyToMembers = v);
        }
    }

    /// <summary>The two modes, one filled (the same toggle as the profile buttons).</summary>
    WrapPanel CopyModes()
    {
        var modes = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Gap) };
        foreach (var (whole, text) in new[] { (false, "창 골라 복사"), (true, "프로필 전체") })
        {
            var b = Toggle(text, "copyMode", whole == _copyWhole);
            b.Checked += (_, _) => { if (_copyWhole != whole) { (_copyWhole, _copyResult) = (whole, null); RefillCopy(); } };
            modes.Children.Add(b);
        }
        return modes;
    }

    /// <summary>One side in a row: 프로필, 나 / 파티원, 직업각인 with its 직업 검색 (as 편집 중 has).</summary>
    void CopySide(Panel p, string name, int profile, Action<int> setProfile, string cls, Action<string> setClass, string[] first, bool members, Action<bool> setMembers)
    {
        var favorites = first.Length > 0 ? ClassPicker.CopyFavorites(_s.FavoriteClasses, _s.Characters) : _s.FavoriteClasses;
        var pick = PickCombo(first.Concat(ClassPicker.FavoritesFirst(PickerEntries, favorites)), cls, v => { setClass(v); RefillCopy(); }, favorites);
        var number = ProfileCombo(ProfileNumbers, profile, v => { setProfile(v); RefillCopy(); });
        var side = SideCombo(members, v => { setMembers(v); RefillCopy(); });
        AutomationProperties.SetName(number, $"{name} 프로필");
        AutomationProperties.SetName(pick, $"{name} 직업각인");
        AutomationProperties.SetName(side, $"{name} 쪽");
        p.Children.Add(Row(name, number, side, pick, PickSearch(pick, name)));
    }

    /// <summary>복사할 창 and 위치와 크기. With 파티원 on a side, a window it doesn't have is off, with the reason.</summary>
    void CopyWhat(Panel p, WindowCopyRequest r)
    {
        bool members = r.FromMembers || r.ToMembers;
        var usable = Enum.GetValues<CopyWindow>().Where(w => WindowCopy.Usable(w) && (!members || WindowCopy.HasMembers(w))).ToList();
        var all = Check("모두", usable.All(_copyPicked.Contains), v => { if (v) _copyPicked.UnionWith(usable); else _copyPicked.ExceptWith(usable); }, RefillCopy);
        var boxes = new List<UIElement> { all };
        foreach (var window in Enum.GetValues<CopyWindow>().Where(WindowCopy.Usable))
        {
            bool on = usable.Contains(window);
            var box = CopyMark(Check(WindowCopy.Name(window), on && _copyPicked.Contains(window),
                v => _ = v ? _copyPicked.Add(window) : _copyPicked.Remove(window), RefillCopy, WindowCopy.Covers(window)), ScopeMarks.Window(window), small: true);
            box.IsEnabled = on;
            boxes.Add(box);
        }
        p.Children.Add(Row("복사할 창", [.. boxes]));
        if (members) p.Children.Add(Why("파티원 쪽에는 스킬 칸과 아덴 게이지만 있습니다.", off: true));
        p.Children.Add(Check("위치와 크기", _copyPlaces, v => _copyPlaces = v, RefillCopy,
            members ? "켜면 파티원 칸의 크기도 복사합니다." : "켜면 고른 창의 위치, 크기, 방향도 복사합니다. 배경판은 스킬 칸을 따라갑니다."));
    }

    /// <summary>The confirm line, 복사 (a second click runs it), 되돌리기 for the latest one, and what came of it.</summary>
    void CopyActions(StackPanel p)
    {
        p.Children.Clear();
        string Text() => _copyWhole ? WindowCopy.ConfirmWhole(CopyNow().ToProfile) : WindowCopy.Confirm(CopyNow());
        var copy = CopyButton("복사", () => Refusal(CopyNow()), () => ("정말 복사", Text()), text => { _copyResult = text; RefillCopy(); }, RunCopy);
        Themes.Primary(copy);
        copy.ToolTip = _copyWhole ? "한 번 더 눌러야 복사합니다. 고른 스크린샷 번호도 복사합니다." : "한 번 더 눌러야 복사합니다. 대상 프로필의 화면(스크린샷)은 남습니다.";
        var actions = new List<UIElement> { copy };
        if (_lastCopy is { } undo) actions.Add(UndoButton(undo));
        p.Children.Add(ConfirmNote(Text()));
        var buttons = Wrap([.. actions]);
        buttons.Margin = new(0, Tokens.Space.Tight, 0, 0);
        p.Children.Add(buttons);
        if (_copyResult is { } result) p.Children.Add(ConfirmNote(result));
    }

    string? Refusal(WindowCopyRequest r) =>
        _copyWhole ? WindowCopy.RefusalWhole(r.FromProfile, r.ToProfile, _s.Profiles.Count) : WindowCopy.Refusal(r, _s.Profiles.Count, _chars.Classes);

    string RunCopy()
    {
        var r = CopyNow();
        if (Refusal(r) is { } why) return why;   // no undo step for a 복사 that doesn't run
        RecordStep();
        var undo = _copyWhole ? _s.CopyWholeProfile(r.FromProfile, r.ToProfile) : _s.CopyWindows(r, _chars.Classes);
        if (undo is null) return "복사할 수 없습니다.";
        _lastCopy = undo;
        // 프로필 전체 takes the picture too (a file: 되돌리기 leaves it, base-image.plan.md)
        bool picture = !_copyWhole || Core.Data.ProfilePictures.CopyPicture(Core.Data.ScreenShots.Dir, r.FromProfile, r.ToProfile, _s);
        AfterCopy(r.ToProfile);
        if (_copyWhole) ShowCanvasShot();
        return picture ? $"프로필 {r.ToProfile + 1}에 복사했습니다." : $"프로필 {r.ToProfile + 1}에 복사했습니다. 이미지는 복사하지 못했습니다.";
    }

    /// <summary>--pick=copy --copy-demo=windows|members|all|whole|run: the 복사 page with these picks (run: after a 복사, 되돌리기
    /// shown), for screenshots.</summary>
    internal void DemoCopy(string demo)
    {
        (_copyWhole, _copyToMembers) = (demo == "whole", demo == "members");
        if (demo == "all") (_copyToClass, _copyPlaces) = (AllClasses, true);
        if (demo is "all" or "members" or "run") _copyPicked.UnionWith(Enum.GetValues<CopyWindow>().Where(WindowCopy.Usable));
        if (demo == "run") _copyResult = RunCopy();
        FillCopyPage();
    }
}
