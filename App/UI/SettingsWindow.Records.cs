using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using GaugeOverlay.App.Services;

using static GaugeOverlay.App.UI.UiBuild;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>전투 기록 (spec § D, records-timeline.design.md): the saved fights of one character (a chip each), 자동 저장 and 보관
/// apart, with 보관, 실시간 비교 (the meter's pick) and 삭제 per row. Opening a row swaps the page to its timeline
/// (SettingsWindow.RecordView.cs).</summary>
public partial class SettingsWindow
{
    const string AreaRecords = "타임라인";   // one page with 원정대 from 2026-12-07 to 2026-12-15 (user)
    const string TestChip = RecordCharacter.TestClass;   // the 테스트 모드 fights' chip, "[Test]" (user, 2026-11-05): no character is named that
    const string TestKey = "test/";   // a test record's key in the list (_opened, _compare): its own file names may repeat the game's
    const string RecordsLead = "DPS 미터기가 따라간 전투를 저장합니다. 캐릭터마다 최근 기록을 정한 개수까지 남기고 오래된 것부터 지웁니다. 보관한 기록도 최근 개수에 들지만 밀려나도 보관 탭에 남습니다. 밀려난 기록과 삭제한 기록은 휴지통으로 갑니다. 휴지통은 매주 정한 시각에 비웁니다. " +
        "캐릭터마다 따로 저장합니다. ESC 게임 메뉴에서 이름을 읽기 전에는 '캐릭터 불명'에 저장합니다. 기록을 열면 파티원 모두의 DPS · 누적 피해, 내 스킬 사용, 내 공증 · 아덴피증 · 초각스 피증 구간, 페이즈 경계를 시간 순으로 보여 줍니다. 휠이나 +/−로 확대하고 끌거나 ←/→로 옮깁니다." +
        "\n\n레이드·던전에서 기록합니다(가디언 토벌 제외). 콘텐츠 이름을 못 읽으면 '알 수 없음'으로 저장되고, 줄의 편집에서 콘텐츠 · 난이도 · 결과 · 클래스를 고칠 수 있습니다." +
        "\n\n전분이 새로 시작되면 앞 전투를 저장합니다. 새 보스가 같으면(재도전) 실패, 다르면(다음 관문) 클리어입니다." +
        "\n\n다음 기록이 없으면, 보스의 마지막 HP가 500억(작은 보스는 최대 HP의 5%) 아래이거나 보스 체력바가 3초 넘게 사라졌을 때 클리어입니다.";
    const string TimelineLead = "저장된 전투를 봅니다. 캐릭터를 고르고 전투를 누르면 시간 순으로 열립니다.";
    readonly CardStack _secRecords = new();
    readonly TimelineView _timeline = new() { Margin = new(0, Tokens.Space.Gap, 0, Tokens.Space.Tight) };
    readonly List<string> _compare = [];
    string? _opened, _timelineShows, _recordChar;
    string? _recordWanted;   // the character a 원정대 card opens this page on
    int _comparePhase;
    bool _keptTab, _hasIcons, _recordsHooked;
    bool? _useIcons;   // 아이콘 / 키 as picked on this fight; null: icons when the fight has any
    double _listScroll;
    const double RecordTextWidth = 640;   // the fight's two lines; was 520 before the share moved beside the clear time

    /// <summary>Where the fights are saved; null: none (the area says so).</summary>
    public RecordStore? Records { get; set; }

    /// <summary>테스트 모드's records, kept apart (own folder, own count): listed after the game's, under the 테스트 chip.</summary>
    public RecordStore? TestRecords { get; set; }

    (RecordStore? Store, string File) StoreOf(string key)
    {
        if (key.StartsWith(BinKey))   // a 휴지통 fight: the bin of the store its key names
        {
            var (home, file) = StoreOf(key[BinKey.Length..]);
            return (home?.Bin, file);
        }
        return key.StartsWith(TestKey) ? (TestRecords, key[TestKey.Length..]) : key.StartsWith(ImportKey) ? (ImportedRecords, key[ImportKey.Length..]) : (Records, key);
    }

    static bool IsImported(string key) => key.StartsWith(ImportKey);

    /// <summary>What my lane draws per slot (skill-icons.plan.md, Core SkillFaces): this PC's saved icon (아이콘 다시 읽기, by the record's
    /// class and 직업각인) when it shows the fight's skill, else that skill's icon fetched from Smilegate's CDN (requested here when
    /// missing; the face swaps when it lands), else a name chip; slots the fight doesn't know keep the saved icon, else the key.</summary>
    Dictionary<SlotId, TimelineView.SlotFace> RecordIcons(FightRecord r)
    {
        var saved = new Dictionary<SlotId, Core.Domain.Image>();
        string? cls = _chars.Classes.FirstOrDefault(c => c.Id == r.MyClass)?.Name;
        if (cls is not null && r.MySubclass is { } sub)
            try { saved = new IconStore(IconStore.DefaultDir).Load(cls, sub); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] icons: {ex.Message}"); }
        var faces = new Dictionary<SlotId, TimelineView.SlotFace>();
        foreach (var slot in SlotInfo.All)
        {
            var img = saved.GetValueOrDefault(slot);
            var skill = r.Skills?.GetValueOrDefault(slot);
            string? savedName = img is not null && skill is not null && cls is not null && FightSkills.KindOf(slot) is { } kind
                ? SkillMatch.Identify(IconPrint.Framings(img), SkillLibrary.Shipped.Pool(cls, kind)).Skill?.Name : null;
            string? local = skill is null ? null : SkillIconDownloader.Local(skill.Icon);
            switch (SkillFaces.Of(r, slot, img is not null, savedName, local is not null))
            {
                case SkillFaceKind.Saved: faces[slot] = new(Bitmap(img!), skill); break;
                case SkillFaceKind.Library: faces[slot] = new(Png(local!), skill); break;
                case SkillFaceKind.Chip:
                    faces[slot] = new(null, skill);
                    SkillIconDownloader.Request(skill!.Icon);
                    break;
            }
        }
        if (!_iconsHooked)
        {
            _iconsHooked = true;
            SkillIconDownloader.Landed += (icon, path) => Dispatcher.BeginInvoke(() => IconLanded(icon, path));
        }
        _faces = faces;
        return faces;
    }

    Dictionary<SlotId, TimelineView.SlotFace>? _faces;   // the opened timeline's faces
    bool _iconsHooked;

    /// <summary>A downloaded icon: the chips of the opened timeline that show its skill become the icon.</summary>
    void IconLanded(string icon, string path)
    {
        if (_faces is not { } faces) return;
        var chips = faces.Where(f => f.Value.Image is null && f.Value.Skill?.Icon == icon).Select(f => f.Key).ToList();
        if (chips.Count == 0 || Png(path) is not { } png) return;
        foreach (var slot in chips) faces[slot] = faces[slot] with { Image = png };
        _timeline.InvalidateVisual();
    }

    static ImageSource Bitmap(Core.Domain.Image img) => img.ToBitmap(alpha: true);

    /// <summary>A downloaded icon; null when its file can't be read (the chip stays).</summary>
    static ImageSource? Png(string path)
    {
        try
        {
            using var file = File.OpenRead(path);   // not a Uri: a '#' or '%' in the folder would break one
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 64;   // an icon's size, whatever the file says
            bmp.StreamSource = file;
            bmp.EndInit();
            return Frozen(bmp);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException)
        {
            Trace.WriteLine($"[skillicons] {path}: {ex.Message}");
            return null;
        }
    }


    /// <summary>A fight was saved: the list again (from any thread).</summary>
    public void RefreshRecords() => Dispatcher.BeginInvoke(FillRecords);

    /// <summary>타임라인 or 원정대 was entered: the list, with the current character's chip picked, or the one whose 원정대 card was pressed.</summary>
    void EnterRecords()
    {
        if (_recordWanted is not null) _allChars = false;
        (_recordChar, _opened, _editing) = (_recordWanted, null, null);   // back from another page: an unapplied edit is 취소
        (_recordWanted, _rosterChar) = (null, null);
        _compare.Clear();
        ResetListPicks();
        FillRecords();
    }

    /// <summary>Every saved fight: the game's (newest first), then 테스트 모드's, each under its key.</summary>
    IReadOnlyList<(string File, FightRecord Record)> AllRecords()
    {
        try
        {
            return [.. Records?.List() ?? [], .. (TestRecords?.List() ?? []).Select(x => (TestKey + x.File, x.Record)),
                .. (ImportedRecords?.List() ?? []).Select(x => (ImportKey + x.File, x.Record))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] list failed: {ex.Message}"); return []; }
    }

    /// <summary>The page on screen again, 타임라인 or 원정대 (both while 설정 is built: 설정 검색 needs the rows). The other is filled
    /// when it is entered.</summary>
    void FillRecords()
    {
        StepBests();   // also for a page not on screen: the rail's dot and the notice
        bool roster = _area?.Name == AreaHomework;
        if (_collecting || roster) FillRoster();
        if (roster && !_collecting) return;
        var all = AllRecords();
        if (_opened is not null && all.All(x => x.File != _opened)) _opened = null;
        _compare.RemoveAll(f => all.All(x => x.File != f));
        _meterUses = MeterUses(all);
        KeepMovedLines();
        if (_opened is null) FillList(all);
        else FillTimeline(all);
    }

    /// <summary>The 타임라인 page: a chip per character in the 원정대's order, the picked one's fights, then 설정 folded at the bottom.</summary>
    void FillList(IReadOnlyList<(string File, FightRecord Record)> all)
    {
        var p = Refill(_secRecords, AreaRecords, TimelineLead);
        var chips = ChipsOf(all);
        var bin = BinRecords();
        string? picked = PickedOf(chips, bin.Count);
        _recordChar = picked;
        foreach (var line in BestLines(all, null)) p.Children.Add(line);
        p.Children.Add(CharacterChips(all, chips, picked, bin.Count));
        if (picked == BinChip) FillBin(p, bin);
        else FightsArea(p, all, picked);
        var settings = SettingsBox(p, AreaRecords, "글자 크기 · 멈춤 허용 · 최근 기록 남기기 · 구간 비교");
        settings.Children.Add(SliderRow("글자 크기", Settings.MinRecordFont, Settings.MaxRecordFont,
            Math.Clamp(_s.RecordFontPercent, Settings.MinRecordFont, Settings.MaxRecordFont), 10, v => $"{v:0}%", v => _s.RecordFontPercent = (int)v, Changed));
        settings.Children.Add(SliderRow("멈춤 허용", Settings.MinRecordPause, Settings.MaxRecordPause, Math.Clamp(_s.RecordPauseSeconds, Settings.MinRecordPause, Settings.MaxRecordPause), 10,
            v => $"{v:0}초", v => _s.RecordPauseSeconds = (int)v, Changed,
            "전멸 등으로 타이머가 멈추거나 컷신 · 인벤토리에 가려지면 이 시간만큼 기다렸다가 전투를 끝냅니다."));
        settings.Children.Add(KeepSlider());
        PhaseSettings(settings);
        settings.Children.Add(Note(RecordsLead));
    }

    /// <summary>The character shown: the one picked before while it still has a chip, else the one being played, else the first
    /// listed one, else the first with fights. A hidden character (숨긴 캐릭터 보기 off) is never kept picked: its fights would show
    /// under no highlighted chip.</summary>
    string? PickedOf(IReadOnlyList<RecordChip> chips, int binCount)
    {
        var listed = CardOrder.TabOrder(_s.Homework.Characters, _s.Homework.Order, _s.Homework.FollowGameOrder).Where(c => !c.Hidden || _rosterShowHidden).Select(c => c.Name).ToList();
        var hidden = _rosterShowHidden ? [] : _s.Homework.Characters.Where(c => c.Hidden).Select(c => c.Name).ToHashSet();
        bool Known(string? name) => name is not null && !hidden.Contains(name) && (listed.Contains(name) || chips.Any(c => c.Character == name) || (name == BinChip && binCount > 0));
        if (Known(_recordChar)) return _recordChar;
        if (Known(Homework?.Current)) return Homework!.Current;
        var pinned = _s.RecordPins.FirstOrDefault(listed.Contains);
        return pinned ?? listed.FirstOrDefault() ?? chips.FirstOrDefault()?.Character;
    }

    /// <summary>The picked character's fights: 정렬, the raid filter, then 최근 and 보관 each in its own scrolling box.</summary>
    void FightsArea(StackPanel p, IReadOnlyList<(string File, FightRecord Record)> all, string? picked)
    {
        if (picked is null) { p.Children.Add(SortRow([], [])); p.Children.Add(Note("저장된 기록이 없습니다.")); return; }
        bool everyone = _allChars, imported = !everyone && picked == ImportChip, test = !everyone && picked == TestChip;
        var fights = all.Where(x => everyone ? !x.File.StartsWith(TestKey) && !IsImported(x.File) : ChipOf(x) == picked).ToList();
        var byCharacter = fights.GroupBy(ChipOf).Select(g => g.ToList()).ToList();
        var recent = imported ? fights : [.. byCharacter.SelectMany(RecentOf)];
        int recentCount = recent.Count(x => !Held(x));   // the held fight is not one of the N
        var kept = imported ? [] : KeptTabOf(fights);
        var pool = recent.Concat(kept).DistinctBy(x => x.File).ToList();
        var raids = Homework?.Raids ?? [];
        var raidChips = RecordFilter.Raids(pool, x => x.Record, RaidGates, raids, _s.RecordRaidOrder);
        if (_raidFilter is not null && raidChips.All(c => c.Key != _raidFilter)) _raidFilter = null;
        p.Children.Add(SortRow(raidChips, pool));
        recent = Sorted(RecordFilter.ByRaid(recent, x => x.Record, RaidGates, raids, _raidFilter));
        kept = Sorted(RecordFilter.ByRaid(kept, x => x.Record, RaidGates, raids, _raidFilter));
        bool prunes = !imported && !test;   // 테스트 mixes characters
        _goesNext = prunes ? [.. byCharacter.SelectMany(f => RecordStore.GoesNext(f, Held, x => x.Record.Kept, _s.RecordKeep)).Select(x => x.File)] : [];
        _allRows = all;
        _selected.IntersectWith(recent.Concat(kept).Select(x => x.File));
        _editorPlaced = false;
        int keep = Math.Clamp(_s.RecordKeep, RecordStore.MinKeep, RecordStore.MaxKeep);
        if (imported) { p.Children.Add(Scrolling(Column(RecordColumn.Imported, $"가져온 기록 ({recent.Count})", recent, all), "imported")); return; }
        p.Children.Add(TwoColumns(
            Scrolling(Column(RecordColumn.Recent, everyone ? $"최근 ({recentCount})" : $"최근 ({recentCount}/{keep})", recent, all), "recent"),
            Scrolling(Column(RecordColumn.Kept, $"보관 ({kept.Count})", kept, all), "kept"), Body.ActualWidth));
    }

    List<(string File, FightRecord Record)> Sorted(IEnumerable<(string File, FightRecord Record)> rows) =>
        [.. RecordSort.Sort(rows, x => x.Record, _order, _supportFirst, IsSupport)];

    bool IsSupport(FightRecord r) => MenuPower.RoleIn(_chars.Classes, CombatPowerBook.KeyOf(r.MySubclass)) == Role.서포터;

    /// <summary>A column in its own box that scrolls (user, 2026-12-07: 최근 and 보관 scroll apart, not with the page). Its
    /// place is kept under <paramref name="key"/> while the list shows, so a redraw or ← 목록 brings it back (user, 2026-12-08).</summary>
    ScrollViewer Scrolling(FrameworkElement column, string key)
    {
        var view = new ScrollViewer
        {
            // Not focusable (user, 2026-12-10): a press inside took focus and WPF scrolled the page to show the whole box, a jump
            // on the first click after ← 목록. The wheel and the bar scroll it without focus; its rows open on a click as before.
            Focusable = false, Content = column, MaxHeight = FightsBoxHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly, Padding = new(0, 0, Tokens.Space.Block, 0),   // the bar's room: it lay over the delete button
        };
        // At an end, after a 0.2 s pause (or a fresh scroll at the end), the wheel goes on to the page.
        ChainScrollWheel(view);
        KeepScroll(view, key);
        return view;
    }

    readonly Dictionary<string, double> _boxScroll = [];   // each list box's scroll, by key, for the app's run

    /// <summary>Keeps <paramref name="view"/>'s scroll under <paramref name="key"/> and puts it back when the box is built again.</summary>
    void KeepScroll(ScrollViewer view, string key)
    {
        view.ScrollChanged += (_, _) => { if (_opened is null && view.IsLoaded) _boxScroll[key] = view.VerticalOffset; };
        if (_boxScroll.TryGetValue(key, out double at)) view.Loaded += (_, _) => view.ScrollToVerticalOffset(at);
    }

    /// <summary>At an end, the wheel goes on to the page (user, 2026-12-08). A ScrollViewer takes the wheel even with nowhere to
    /// go, so it is raised again on the box's parent.</summary>
    static void PassWheelAtEnds(ScrollViewer view) => view.PreviewMouseWheel += (_, e) =>
    {
        bool atEnd = e.Delta > 0 ? view.VerticalOffset <= 0 : view.VerticalOffset >= view.ScrollableHeight;
        if (atEnd) PassWheelOn(view, e);
    };

    /// <summary>The wheel <paramref name="e"/>, taken from <paramref name="from"/> and raised on its parent.</summary>
    static void PassWheelOn(FrameworkElement from, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (VisualTreeHelper.GetParent(from) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = from });
    }

    const double FightsBoxHeight = 560;

    /// <summary>The chip a fight is listed under: its character, 테스트 for a 테스트 모드 fight, [가져옴] for an imported one.</summary>
    static string ChipOf((string File, FightRecord Record) x) =>
        x.File.StartsWith(TestKey) ? TestChip : IsImported(x.File) ? ImportChip : RecordCharacter.Of(x.Record);

    /// <summary>One chip per character with fights (the one being played first, the newest after it, 캐릭터 불명 last), then 테스트
    /// and [가져옴].</summary>
    IReadOnlyList<RecordChip> ChipsOf(IReadOnlyList<(string File, FightRecord Record)> all)
    {
        var chips = RecordCharacter.Chips(all.Where(x => !x.File.StartsWith(TestKey) && !IsImported(x.File)).Select(x => x.Record), Homework?.Current).ToList();
        foreach (var (chip, key) in new[] { (TestChip, TestKey), (ImportChip, ImportKey) })
            if (all.Where(x => x.File.StartsWith(key)).Select(x => x.Record).ToList() is { Count: > 0 } some)
                chips.Add(new RecordChip(chip, some.Count(r => !r.Kept), some.Count(r => r.Kept), some.Max(r => r.StartedAt)));
        return chips;
    }

    const string AllChip = "전체";

    /// <summary>Whose fights the list shows (user, 2026-12-15: icon and name only): 전체, the characters in the 원정대's order, then
    /// with a dashed outline the names only the records know (캐릭터 불명, a deleted one), then [Test], [가져옴] and 휴지통.</summary>
    UIElement CharacterChips(IReadOnlyList<(string File, FightRecord Record)> all, IReadOnlyList<RecordChip> chips, string? picked, int binCount)
    {
        var row = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Gap) };
        RadioButton Chip(object face, string name, bool on, Action press)
        {
            var chip = Toggle("", "recordChip", on);
            chip.Content = face;
            System.Windows.Automation.AutomationProperties.SetName(chip, name);
            chip.Checked += (_, _) => press();
            return chip;
        }
        void Other(string key, string text) => row.Children.Add(Chip(text, text, !_allChars && key == picked, () => PickCharacter(key)));
        var everyone = Chip(AllChip, AllChip, _allChars, PickEveryone);
        everyone.ToolTip = "모든 캐릭터의 전투를 함께 봅니다. 줄마다 캐릭터 이름이 나옵니다.";
        row.Children.Add(everyone);
        var split = RosterOrder(chips.Where(c => c.Character is not (TestChip or ImportChip)).ToDictionary(c => c.Character, c => c.Auto + c.Kept));
        foreach (var c in split.Pinned.Concat(split.Rest))
            row.Children.Add(Chip(NameFace(c.Name, c.ClassName), c.Name, !_allChars && c.Name == picked, () => PickCharacter(c.Name)));
        foreach (var o in split.Orphans)
        {
            int? myClass = all.FirstOrDefault(x => ChipOf(x) == o.Name).Record?.MyClass;
            var chip = Chip(NameFace(o.Name, _chars.Classes.FirstOrDefault(c => c.Id == myClass)?.Name), $"{o.Name}, 원정대에 없음",
                !_allChars && o.Name == picked, () => PickCharacter(o.Name));
            chip.ToolTip = "원정대에 없는 캐릭터입니다. 저장된 전투만 있습니다.";
            row.Children.Add(DashedChip(chip));
        }
        foreach (var c in chips.Where(c => c.Character is TestChip or ImportChip)) Other(c.Character, $"{c.Character} {c.Auto + c.Kept}");
        if (binCount > 0) Other(BinChip, $"휴지통 {binCount}");
        return row;
    }

    /// <summary>A character's chip: the class emblem (none when the class isn't known) and the name.</summary>
    static StackPanel NameFace(string name, string? className)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal };
        if (Emblems.For(className) is { } emblem)
            face.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = 18, Height = 18, Margin = new(0, 0, Tokens.Space.Tight, 0), VerticalAlignment = VerticalAlignment.Center });
        face.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        return face;
    }

    /// <summary>The chip with a dashed outline in place of its border: a character the 원정대 doesn't list.</summary>
    static Grid DashedChip(RadioButton chip)
    {
        var outline = new System.Windows.Shapes.Rectangle
        {
            StrokeThickness = 1, StrokeDashArray = [4, 3], RadiusX = Tokens.Radius.Control, RadiusY = Tokens.Radius.Control, IsHitTestVisible = false, SnapsToDevicePixels = true,
        };
        outline.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextFillColorSecondaryBrush");
        var grid = new Grid { Margin = chip.Margin, Children = { chip, outline } };
        chip.Margin = new(0);
        chip.BorderBrush = Brushes.Transparent;
        return grid;
    }

    void PickCharacter(string name)
    {
        if (name == _recordChar && !_allChars) return;
        (_recordChar, _allChars) = (name, false);
        ShowPicked();
    }

    /// <summary>전체 (user, 2026-12-07 as 모든 캐릭터, 2026-12-15 as the first chip): every character's fights in one list.</summary>
    void PickEveryone()
    {
        if (_allChars) return;
        if (_recordChar is TestChip or ImportChip or BinChip) _recordChar = null;   // not a character: 전체 is of the characters'
        _allChars = true;
        ShowPicked();
    }

    void ShowPicked()
    {
        (_editing, _raidFilter) = (null, null);
        _compare.Clear();
        ResetListPicks();
        FillRecords();
    }

    /// <summary>최근 기록 남기기. Lowered (on release: a drag passes many numbers), every character's unkept fights past the new
    /// number go to the 휴지통 at once, after a warning; 취소 puts the number back (user, 2026-11-10).</summary>
    UIElement KeepSlider()
    {
        int before = Math.Clamp(_s.RecordKeep, RecordStore.MinKeep, RecordStore.MaxKeep), pending = before;
        // The number stays here until release: written live, a fight saved mid-drag would prune at it unwarned.
        var row = SliderRow("최근 기록 남기기", RecordStore.MinKeep, RecordStore.MaxKeep, before, 1, v => $"{v:0}개", v => pending = (int)v, () => { });
        void Apply(int keep) { before = keep; _s.RecordKeep = keep; Changed(); }
        void Commit()
        {
            int now = Math.Clamp(pending, RecordStore.MinKeep, RecordStore.MaxKeep);
            if (now == before) return;
            if (now > before) { Apply(now); return; }   // raised: nothing moves
            var stores = new[] { Records, TestRecords }.OfType<RecordStore>().ToList();
            int moving = stores.Sum(s => s.OverflowCount(now));
            if (moving > 0 && !Warn(WarningKind.PushToBin, $"최근 기록을 {now}개로 줄이면 보관하지 않은 기록 {moving}개가 휴지통으로 갑니다. 휴지통에서 복원을 누르면 돌아옵니다."))
            {
                FillRecords();   // rebuilds the slider at the kept number
                return;
            }
            Apply(now);
            RecordAction(() => { foreach (var s in stores) s.PruneAll(now); });
        }
        row.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => Commit()), handledEventsToo: true);
        row.AddHandler(KeyUpEvent, new KeyEventHandler((_, _) => Commit()), handledEventsToo: true);
        return row;
    }

    bool Held((string File, FightRecord Record) x) => RecordStore.IsHeld(StoreOf(x.File).File);

    /// <summary>The 최근 tab: the held fight, then the newest N saved ones, 보관 or not (RecordStore.Recent).</summary>
    List<(string File, FightRecord Record)> RecentOf(IReadOnlyList<(string File, FightRecord Record)> fights) =>
        [.. RecordStore.Recent(fights, Held, _s.RecordKeep)];

    /// <summary>The 보관 tab: the 보관 fights (an unkept one past the newest N is in the 휴지통 instead).</summary>
    static List<(string File, FightRecord Record)> KeptTabOf(IReadOnlyList<(string File, FightRecord Record)> fights) =>
        [.. fights.Where(x => x.Record.Kept)];

    /// <summary>The listed fights the next save deletes, read once per fill: each row shows a dark orange ! (user, 2026-11-10).</summary>
    HashSet<string> _goesNext = [];

    static readonly SolidColorBrush DeleteRed = new(Color.FromRgb(0xC4, 0x2B, 0x1C));
    /// <summary>The ! in dark orange (<see cref="GoesNextBrushKey"/>, set by <see cref="PaintRail"/>).</summary>
    internal static readonly Color GoesNextColor = Color.FromRgb(0xD9, 0x6A, 0x00);

    void SetKeptTab(bool kept)
    {
        (_keptTab, _editing) = (kept, null);   // leaving an open editor unapplied is 취소 (user, 2026-11-09)
        FillRecords();
    }

    static Button DeleteButton(Thickness margin, string tip, string label = "삭제")
    {
        var delete = new Button { Content = label, Margin = margin, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
        Fill(delete, DeleteRed.Color, Brushes.White);   // user, 2026-11-09
        return delete;
    }

    /// <summary>Each button of a fight's row read with the fight (screen readers): "10-30 21:40 3막 · 3관문 삭제", not a bare 삭제
    /// repeated down the list.</summary>
    static WrapPanel NameButtons(WrapPanel row, FightRecord r)
    {
        foreach (var c in row.Children.OfType<System.Windows.Controls.Primitives.ButtonBase>())
            if ((c.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(c)) is { Length: > 0 } label)   // 보관: a grid, named
                System.Windows.Automation.AutomationProperties.SetName(c, $"{r.StartedAt:MM-dd HH:mm} {r.Gate ?? "알 수 없음"} {label}");
        return row;
    }

    /// <summary>My share, DPS and the timeline's pick after the 투사 tag: "25.5% · DPS 14.9억 · E 2.5회/분".</summary>
    string ShareText(FightRecord r) =>
        (r.MyShare is { } s ? $"{s * 100:0.0}%" : "–") + (Timeline.MyDps(r) is { } dps ? $" · DPS {AmountText.Dps(dps)}" : "")
            + (ClassProfiles.WindowsOf(_s, RecordCharacter.ClassOf(r)).TimelineSkill is { } pick ? $" · {SlotKeyName(pick)} {RateOf(r, pick)}" : ""); // the timeline's pick (user, 2026-11-09)

    /// <summary>A fight's two lines (when, raid, length; whose and my numbers), the same in the list and the 휴지통.</summary>
    StackPanel RecordText(string file, FightRecord r, bool inBin = false)
    {
        string share = ShareText(r);
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Width = RecordTextWidth,   // one width: every row's 보관 · 비교 · buttons line up (user, 2026-11-10)
            Background = Brushes.Transparent,
        };
        var (store, name) = StoreOf(file);
        bool imported = IsImported(file);
        string held = (store == TestRecords ? "[테스트]   " : "") + (imported ? $"{ImportChip} [{RecordCharacter.ClassOf(r)}]   " : "")
            + (RecordStore.IsHeld(name) ? "[저장 안 됨]   " : "");
        // [logo] raid [difficulty] (user, 2026-11-10)
        var logo = RaidBadgeView.Of(r.Gate, null);
        logo.Margin = new(Tokens.Space.Gap, 0, 0, 0);
        var difficulty = RaidBadgeView.Of(null, r.Difficulty);
        difficulty.Margin = new(Tokens.Space.Gap, 0, Tokens.Space.Gap, 0);
        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                ResultBadge.Of(r.Cleared),
                new TextBlock { Text = $"{held}{r.StartedAt:MM-dd HH:mm}", VerticalAlignment = VerticalAlignment.Center },
                logo,
                new TextBlock { Text = r.Gate ?? "알 수 없음", VerticalAlignment = VerticalAlignment.Center },
                difficulty,
                new TextBlock { Text = $"{(int)r.Duration / 60}:{(int)r.Duration % 60:00}", VerticalAlignment = VerticalAlignment.Center },
                ShareLine(r, share),   // beside the clear time (user, 2026-12-06)
            },
        };
        if (!inBin && _goesNext.Contains(file))   // warn before the next save deletes it, so none goes by accident
        {
            var mark = new TextBlock
            {
                Text = "!", FontWeight = FontWeights.Bold, Margin = new(0, 0, Tokens.Space.Gap, 0),
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "다음 전투가 저장되면 휴지통으로 갑니다. 남기려면 보관을 누르세요.",
            };
            mark.SetResourceReference(TextBlock.ForegroundProperty, GoesNextBrushKey);
            top.Children.Insert(0, mark);
        }
        text.Children.Add(top);
        // second line: my class emblem and character, then my numbers (user, 2026-11-10: not the party's names)
        var who = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, Tokens.Space.Hair, 0, 0) };
        if (Emblems.For(r.MyClassName) is { } emblem)
            who.Children.Add(new System.Windows.Controls.Image { Source = emblem, Width = 16, Height = 16, Margin = new(0, 0, Tokens.Space.Tight, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = RecordCharacter.ClassOf(r) });
        who.Children.Add(UiBuild.Muted(new TextBlock
        {
            Text = $"{RecordCharacter.Of(r)}   {RecordCore.Line(r)}", FontSize = Tokens.Font.Hint,   // 직업각인 · 코어 · 전투력 (user, 2026-12-06)
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        }));
        // Not in the 휴지통, and not while the row's 편집 is open: a pick redraws the list, which would drop the unapplied edit.
        var slots = PartySlotsView.Of(r, _chars.Classes, inBin || store is null || _editing == file ? null : (i, mate) => PickMate(file, i, mate));
        slots.Margin = new(Tokens.Space.Block, 0, 0, 0);
        who.Children.Add(slots);
        text.Children.Add(who);
        return text;
    }

    /// <summary>파티 자리 picked by hand (party-mates.plan.md): saved at once onto the fight as stored now (not the row's copy,
    /// which a save meanwhile may have outdated), the list and an open timeline redrawn.</summary>
    void PickMate(string file, int slot, RecordMate? mate)
    {
        var (store, name) = StoreOf(file);
        RecordAction(() =>
        {
            if (store?.List().FirstOrDefault(x => x.File == name).Record is { } now)
                store.Edit(name, now with { Mates = PartyMates.Pick(now.Mates, slot, mate) }, _s.RecordKeep);
        });
    }

    /// <summary>Demo (--record-view): opens a fight (one with 암수 when there is), or one compared with another of its raid.</summary>
    public void DemoOpenRecord(bool compare, bool run = false)
    {
        var all = AllRecords();
        if (all.Count == 0) return;
        if (run && all.FirstOrDefault(x => FightRegions.Chain(x.Record, all.Select(a => a.Record)).Count > 1) is { File: { } joined }) { OpenRecord(joined); return; }
        if (!compare || all.Count < 2) { OpenRecord((all.FirstOrDefault(x => x.Record.AmsuOn) is { File: { } f } ? f : all[0].File)); return; }   // one with 암수 when there is
        // the newest fight with another of its raid and character, compared with that one
        var pair = all.Select(x => (x, other: all.FirstOrDefault(y => y.File != x.File && ChipOf(y) == ChipOf(x) && Timeline.SameRaid(x.Record, y.Record))))
            .FirstOrDefault(p => p.other.File is not null);
        if (pair.other.File is not { } other) { OpenRecord(all[0].File); return; }
        OpenRecord(pair.x.File);
        _compare.Add(other);
        FillRecords();
    }

    /// <summary>Opens a fight: the page becomes its timeline. The list's scroll is kept for ← 목록.</summary>
    void OpenRecord(string file)
    {
        if (_opened is null) _listScroll = Body.VerticalOffset;   // from the list, not from the timeline's side list
        (_opened, _useIcons, _editing) = (file, null, null);
        _compare.Clear();
        OpenBest(file);
        FillRecords();
        Body.ScrollToTop();
    }

    /// <summary>← 목록: the list again, as it was (same chip, tab and scroll).</summary>
    void CloseRecord()
    {
        (_opened, _bestOpen) = (null, null);
        _compare.Clear();
        FillRecords();
        // After layout and focus have settled: an earlier restore was undone when focus went back into the list (user, 2026-12-08).
        Dispatcher.BeginInvoke(() => Body.ScrollToVerticalOffset(_listScroll), DispatcherPriority.ContextIdle);
    }

    /// <summary>Demo `--records-open`: the newest fight's timeline, once `--tab` has opened the page (which closes any fight).</summary>
    internal void OpenNewestRecord() => Dispatcher.BeginInvoke(() =>
    {
        if (Records?.List().MaxBy(x => x.Record.StartedAt) is { } newest) OpenRecord(newest.File);
    }, DispatcherPriority.ApplicationIdle);

    /// <summary>Demo `--timeline-span=from,to`: a dragged range on the opened fight, for shot.ps1.</summary>
    internal void SetTimelineSpan(double from, double to) => _timeline.DemoSpan(from, to);

    /// <summary>Demo `--timeline-fold=`: the timeline's folds for shot.ps1 (the names folded: skills, buffs; none for neither).</summary>

    internal void SetTimelineFolds(string folded) => (_timeline.SkillsFolded, _timeline.BuffsFolded) = (folded.Contains("skills"), folded.Contains("buffs"));

    void RecordAction(Action act)
    {
        try { act(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] {ex.Message}"); }
        FillRecords();
    }
}
