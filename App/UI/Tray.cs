using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Notification-area icon and menu (ARCHITECTURE.md §5). Raises one event per action and calls no services.
/// The icon is drawn at runtime: normal, dimmed (game not running), with a dot while a party session is active.</summary>
public sealed class Tray : IDisposable
{
    readonly NotifyIcon _icon;
    readonly ContextMenuStrip _menu = new();
    readonly ToolStripMenuItem _overlay, _edit, _test, _character, _refit, _detectSubclass, _rereadIcons, _skillInfo, _party, _host, _join, _copyToken, _leave;
    readonly ToolStripMenuItem _profiles, _raid, _raidCount, _testFront, _testOff, _parts, _hideCapture, _autoAsAlways, _guide, _statusCard, _showCard, _notices;
    readonly Dictionary<OverlayPart, ToolStripMenuItem> _partItems = [];
    readonly List<(ToolStripMenuItem Item, string Ko)> _labels = [];
    readonly HashSet<ToolStripMenuItem> _switches;   // on/off items that keep the menu open (KeepOpen); 표시할 창's are _partItems

    /// <summary>표시할 창 ▸'s names, in menu order (as 설정 → 기능 맵).</summary>
    internal static readonly (OverlayPart Part, string Name)[] PartNames =
        [(OverlayPart.Skills, "스킬 칸"), (OverlayPart.Gauge, "아덴 게이지"), (OverlayPart.Buffs, "버프 막대"), (OverlayPart.Debuffs, "디버프 창"),
         (OverlayPart.Judgment, "단심 창"), (OverlayPart.Amsu, "암수 창"), (OverlayPart.Durability, "내구도 창"), (OverlayPart.Meter, "DPS 미터기"), (OverlayPart.BarCount, "줄 수 창"), (OverlayPart.Party, "파티원 창"),
         (OverlayPart.NonCombat, "캐릭 정보 오버레이")];
    readonly ToolStripMenuItem[] _profileItems;
    bool _gameRunning = true, _partyActive;

    public event Action? ToggleOverlay, ToggleEditMode, ToggleTestMode, ToggleGuide, HostParty, JoinParty, CopyToken, LeaveParty, Refit, DetectSubclass, RereadIcons, SkillInfo, ShowSettingsCard, OpenSettings, OpenDiagnostics, Exit;
    /// <summary>직업군, 클래스, 직업각인 picked from the 캐릭터 menu.</summary>
    public event Action<string, string, string>? CharacterPicked;
    /// <summary>기본 (no class) picked from the 캐릭터 menu.</summary>
    public event Action? DefaultPicked;
    /// <summary>표시할 창 ▸: a part turned on (true) or off.</summary>
    public event Action<OverlayPart, bool>? PartToggled;
    /// <summary>오버레이 프로필 picked (0-based).</summary>
    public event Action<int>? ProfileChosen;
    /// <summary>The 테스트 모드 submenu is opening: answer with <see cref="SetTestWindows"/>.</summary>
    public event Action? TestMenuOpening;
    /// <summary>A window picked from the 테스트 모드 list.</summary>
    public event Action<IntPtr>? TestWindowPicked;
    /// <summary>테스트 모드 → 끄기.</summary>
    public event Action? TestOff;
    /// <summary>레이드 → 자동 인식 (null) or a gate picked by hand (its id).</summary>
    public event Action<string?>? RaidPicked;
    /// <summary>레이드 → 줄 수 읽기 (모든 레이드) turned on (true) or off.</summary>
    public event Action<bool>? CountToggled;
    /// <summary>방송·캡처에서 숨김 turned on (true) or off.</summary>
    public event Action<bool>? CaptureHiddenToggled;
    /// <summary>세팅 정보 자동 표시 turned on (true) or off.</summary>
    public event Action<bool>? StatusCardToggled;
    /// <summary>알림 오버레이 켜기 (notice-overlay.plan.md).</summary>
    public event Action<bool>? NoticesToggled;
    /// <summary>오버레이 항상 표시 (자동 outside a dungeon too; Alt+Tab still follows the app's own setting) turned on (true) or off.</summary>
    public event Action<bool>? AutoAsAlwaysToggled;

    public Tray()
    {
        ToolStripMenuItem Track(ToolStripMenuItem item, string ko)
        {
            item.Text = Strings.T(ko);
            _labels.Add((item, ko));
            return item;
        }
        ToolStripMenuItem Item(string text, Action raise)
        {
            var i = Track(new ToolStripMenuItem(), text);
            i.Click += (_, _) => raise();
            return i;
        }

        _overlay = Item("오버레이 표시", () => ToggleOverlay?.Invoke());
        _overlay.Checked = true;
        _autoAsAlways = Item("오버레이 항상 표시", () => AutoAsAlwaysToggled?.Invoke(!_autoAsAlways!.Checked));
        _autoAsAlways.ToolTipText = "자동으로 둔 오버레이와 창을 던전 밖에서도 보여 주고 읽습니다. 게임 창이 뒤에 있을 때는 Alt+Tab 중에도 항상 표시를 따릅니다. 다시 누르거나 앱을 다시 켜면 자동으로 돌아갑니다.";
        _edit = Item("편집 모드", () => ToggleEditMode?.Invoke());
        _test = Track(new ToolStripMenuItem(), "동영상 (테스트 모드)");
        _testFront = Item("맨 앞 창 따라가기", () => ToggleTestMode?.Invoke());
        _testOff = Item("끄기", () => TestOff?.Invoke());
        // The window list is filled each time the submenu opens (App answers TestMenuOpening with SetTestWindows).
        _test.DropDownItems.AddRange([_testFront, new ToolStripSeparator(), _autoAsAlways]);
        _test.DropDownOpening += (_, _) => TestMenuOpening?.Invoke();
        _profileItems = [.. Enumerable.Range(0, OverlayProfile.Count).Select(i => Item($"프로필 {i + 1}", () => ProfileChosen?.Invoke(i)))];
        _profiles = Track(new ToolStripMenuItem(), "프로필");
        _profiles.DropDownItems.AddRange(_profileItems);
        _parts = Track(new ToolStripMenuItem(), "표시할 창");
        foreach (var (part, name) in PartNames)
        {
            var item = Track(new ToolStripMenuItem(), name);
            item.Click += (_, _) => PartToggled?.Invoke(part, !item.Checked);
            _partItems[part] = item;
            _parts.DropDownItems.Add(item);
        }
        // 표시할 창 stays open after a tick (user, 2026-11-18: several windows at once); a click outside or Esc closes it.
        // The click closes the whole menu chain, so both the list and the menu above it keep open for a click on the list.
        foreach (var list in new[] { _menu, _parts.DropDown, _test.DropDown }) list.Closing += KeepOpen;
        _hideCapture = Item("방송·캡처에서 숨김", () => CaptureHiddenToggled?.Invoke(!_hideCapture!.Checked));
        _hideCapture.ToolTipText = "스크린샷, OBS 방송, 디스코드 화면 공유에 오버레이가 찍히지 않습니다. 내 화면에는 그대로 보입니다. Windows 10에서는 인식 방법 때문에 '숨김 켬' 권장(끌 경우 읽는 데 오류가 있을 수 있음).";
        _character = new ToolStripMenuItem("직업 인식: 기본");
        _raid = new ToolStripMenuItem();
        _raidCount = Item("줄 수 읽기 (모든 레이드)", () => CountToggled?.Invoke(!_raidCount!.Checked));
        _raid.DropDownItems.AddRange([_raidCount, new ToolStripSeparator(), Item("자동 인식", () => RaidPicked?.Invoke(null))]);
        SetRaid(new RaidSettings(), [], null);
        _refit = Item("자동 맞추기 (직업 확인 포함)", () => Refit?.Invoke());
        _guide = Item("튜토리얼 시작하기", () => ToggleGuide?.Invoke());
        _guide.ToolTipText = "게임 화면 위에 처음 맞출 것을 차례로 보여 줍니다. 다시 누르면 닫습니다.";
        _statusCard = Item("앱 설정 오버레이 자동 표시", () => StatusCardToggled?.Invoke(!_statusCard!.Checked));
        _statusCard.ToolTipText = "스킬창을 맞추거나 게임 설정과 값이 다르면 앱 설정 오버레이을 5초 동안 보여 줍니다. 전투 중이나 전분이 보일 때는 나오지 않습니다.";
        _showCard = Item("앱 설정 오버레이 보기", () => ShowSettingsCard?.Invoke());   // settings-card.plan.md: 5 s now, the automatic switch on or off
        _showCard.ToolTipText = "읽는 것들이 잘 읽히는지 게임 화면 위에 5초 동안 보여 줍니다.";
        _notices = Item("알림 오버레이", () => NoticesToggled?.Invoke(!_notices!.Checked));
        _notices.ToolTipText = "앱 알림을 게임 화면 위에 보여 줍니다. 끄면 앱 알림이 어디에도 나오지 않습니다.";
        _detectSubclass = Item("직업각인 다시 읽기", () => DetectSubclass?.Invoke());
        _rereadIcons = Item("아이콘 다시 읽기", () => RereadIcons?.Invoke());
        _skillInfo = Item("스킬 정보", () => SkillInfo?.Invoke());   // shows or hides 캐릭 정보 오버레이 (user, 2026-12-06: one window), checked while shown
        _host = Item("호스트 시작", () => HostParty?.Invoke());
        _join = Item("참가…", () => JoinParty?.Invoke());
        _copyToken = Item("참가 코드 복사", () => CopyToken?.Invoke());
        _leave = Item("나가기", () => LeaveParty?.Invoke());
        _party = new ToolStripMenuItem("파티 공유: 꺼짐");
        _party.DropDownItems.AddRange([_host, _join, _copyToken, _leave]);

        // Grouped by when they are used (user, 2026-12-07: too many at the top): 전투, 비전투, 인식, 파티 공유. The top keeps
        // 설정 열기, the overlay's own switch and the app-wide ones.
        _switches = [_overlay, _autoAsAlways, _raidCount, _skillInfo, _statusCard, _hideCapture, _notices];
        var fight = Track(new ToolStripMenuItem(), "전투");
        fight.DropDownItems.AddRange([_edit, _parts, _profiles, _raid]);
        var outside = Track(new ToolStripMenuItem(), "비전투");
        outside.DropDownItems.AddRange([_skillInfo, _showCard, _statusCard]);
        foreach (var list in new[] { fight.DropDown, outside.DropDown, _raid.DropDown }) list.Closing += KeepOpen;
        var reading = Track(new ToolStripMenuItem(), "인식");
        reading.DropDownItems.AddRange([_character, _refit, new ToolStripSeparator(), _detectSubclass, _rereadIcons,
            new ToolStripSeparator(), Item("진단", () => OpenDiagnostics?.Invoke())]);
        // 설정 열기 first and bold: it is what double-clicking the icon does (Windows' default-item convention).
        var settings = Item("설정 열기", () => OpenSettings?.Invoke());
        settings.Font = _bold = new Font(settings.Font, FontStyle.Bold);
        // Windows' dark mode or high contrast switched while running: redraw the menu for it.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemColors;
        _fade = new System.Windows.Forms.Timer { Interval = FadeStep };
        _fade.Tick += (_, _) => FadeTick();
        _menu.Opening += (_, _) => FadeStart();
        _menu.Opened += (_, _) => _fadeClock.Restart();   // the 120 ms count from the first frame, not from before the layout
        _menu.Closed += (_, _) => FadeStop();

        _menu.Items.AddRange(
        [
            settings,
            new ToolStripSeparator(),
            _overlay,
            _test,
            new ToolStripSeparator(),
            fight,
            outside,
            reading,
            _party,
            new ToolStripSeparator(),
            _hideCapture,
            _guide,
            _notices,
            new ToolStripSeparator(),
            Item("종료", () => Exit?.Invoke()),
        ]);
        SetParty(null);
        TrayRenderer.Shape(_menu);

        _icon = new NotifyIcon { Text = "GaugeOverlay", ContextMenuStrip = _menu, Visible = true };
        // Left click opens the menu too (Windows convention); NotifyIcon only does that for the right button.
        _icon.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) ShowContextMenu?.Invoke(_icon, null); };
        _icon.DoubleClick += (_, _) => { _menu.Close(); OpenSettings?.Invoke(); };
        UpdateIcon();
    }

    /// <summary>Updates tray menu labels live when KO | EN is toggled.</summary>
    public void RefreshLanguage()
    {
        foreach (var (item, ko) in _labels) item.Text = Strings.T(ko);
        for (int i = 0; i < _profileItems.Length; i++) _profileItems[i].Text = Strings.T($"프로필 {i + 1}", $"Profile {i + 1}");
    }

    /// <summary>The menu drawn in 설정's theme: dark for 딥 틸 and 어둡게 (and Windows' dark mode), Windows' own otherwise.</summary>
    public void SetTheme(UiTheme theme)
    {
        if (theme == _theme) return;   // ApplyUi runs on every change; the renderer only when the theme does
        _theme = theme;
        _menu.Renderer = TrayRenderer.For(theme);
    }
    UiTheme? _theme;
    readonly Font _bold;

    void OnSystemColors(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Accessibility
            or Microsoft.Win32.UserPreferenceCategory.Color) || _theme is not { } theme) return;
        _menu.Renderer = TrayRenderer.For(theme);
    }

    /// <summary>Checkmark on "오버레이 표시".</summary>
    public void SetOverlayVisible(bool visible) => _overlay.Checked = visible;

    /// <summary>표시할 창 ▸'s ticks as the settings say.</summary>
    public void SetParts(Func<OverlayPart, bool> shown)
    {
        foreach (var (part, item) in _partItems) item.Checked = shown(part);
    }

    /// <summary>Checkmark on the active 오버레이 프로필.</summary>
    public void SetProfile(int active)
    {
        for (int i = 0; i < _profileItems.Length; i++)
        {
            _profileItems[i].Checked = i == active;
            _profileItems[i].Font = i == active ? (_boldFont ??= new Font(_menu.Font, FontStyle.Bold)) : _menu.Font;
        }
        _profile = active;
        if (_icon is not null) UpdateIcon();
    }

    int _profile;
    Font? _boldFont;

    /// <summary>The 레이드 line: 자동 with what it recognises now (<paramref name="seen"/>, a gate id), or the gate picked by hand;
    /// the gates are listed under 자동 인식 the first time they are known.</summary>
    public void SetRaid(RaidSettings raids, IReadOnlyList<RaidGate> gates, string? seen)
    {
        _raidCount.Checked = raids.CountRead;
        if (_raid.DropDownItems.Count == 3 && gates.Count > 0)
        {
            _raid.DropDownItems.Add(new ToolStripSeparator());
            foreach (var tab in gates.GroupBy(g => g.TabName))   // 카제로스 레이드 › 종막: 최후의 날 · 1관문 …
            {
                var group = new ToolStripMenuItem(tab.Key);
                foreach (var g in tab)
                {
                    var item = new ToolStripMenuItem(RaidData.Label(g)) { Tag = g.Id };
                    item.Click += (_, _) => RaidPicked?.Invoke(g.Id);
                    group.DropDownItems.Add(item);
                }
                _raid.DropDownItems.Add(group);
            }
        }
        var manual = RaidData.Find(gates, raids.ManualGate);
        _raid.Text = raids.Auto || manual is null
            ? $"레이드: 자동 ({(RaidData.Find(gates, seen) is { } g0 ? RaidData.Label(g0) : "인식 안 됨")})"
            : $"레이드: {RaidData.Label(manual)}";
        foreach (var item in _raid.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i != _raidCount))
        {
            if (item.HasDropDownItems)   // a tab: checked when the gate picked by hand is in it
            {
                foreach (var gate in item.DropDownItems.OfType<ToolStripMenuItem>()) gate.Checked = !raids.Auto && (string?)gate.Tag == raids.ManualGate;
                item.Checked = item.DropDownItems.OfType<ToolStripMenuItem>().Any(x => x.Checked);
            }
            else item.Checked = raids.Auto || manual is null;   // 자동 인식
        }
    }

    /// <summary>Checkmark on "방송·캡처에서 숨김".</summary>
    public void SetCaptureHidden(bool on) => _hideCapture.Checked = on;

    /// <summary>Checkmark on 오버레이 항상 표시.</summary>
    public void SetAutoAsAlways(bool on) => _autoAsAlways.Checked = on;

    /// <summary>Checkmark on 세팅 정보 자동 표시.</summary>
    public void SetStatusCard(bool on) => _statusCard.Checked = on;
    public void SetNotices(bool on) => _notices.Checked = on;

    /// <summary>Checkmark on 튜토리얼 시작하기 while it is open.</summary>
    public void SetGuide(bool open) => _guide.Checked = open;

    /// <summary>On/off switches keep the menu open (user, 2026-12-08: several at once); opening a window, running something or
    /// picking one of several closes it. A click closes the whole chain, so every list on the way keeps open for a switch.</summary>
    void KeepOpen(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && SwitchUnderCursor()) e.Cancel = true;
    }

    bool SwitchUnderCursor()
    {
        foreach (var list in OpenLists())
        {
            if (!list.Bounds.Contains(Cursor.Position)) continue;
            return list.GetItemAt(list.PointToClient(Cursor.Position)) is ToolStripMenuItem item
                && (_switches.Contains(item) || _partItems.ContainsValue(item));
        }
        return false;
    }

    /// <summary>The menu and every list open under it, deepest last.</summary>
    IEnumerable<ToolStripDropDown> OpenLists()
    {
        static IEnumerable<ToolStripDropDown> Walk(ToolStripDropDown list)
        {
            yield return list;
            foreach (var sub in list.Items.OfType<ToolStripMenuItem>().Where(i => i.HasDropDownItems && i.DropDown.Visible))
                foreach (var l in Walk(sub.DropDown)) yield return l;
        }
        return Walk(_menu);
    }

    /// <summary>Checkmark on "편집 모드".</summary>
    public void SetEditMode(bool on) => _edit.Checked = on;

    /// <summary>Checkmark on "테스트 모드", and on 맨 앞 창 따라가기 while no window is picked.</summary>
    public void SetTestMode(bool on, IntPtr picked)
    {
        _test.Checked = on;
        _testFront.Checked = on && picked == 0;
    }

    const int MaxTitle = 50;

    /// <summary>The 테스트 모드 submenu: 맨 앞 창 따라가기, the open windows (the picked one checked), 끄기 while on.</summary>
    public void SetTestWindows(IReadOnlyList<GameWindow.Choice> windows, bool on, IntPtr picked)
    {
        _test.DropDownItems.Clear();
        _test.DropDownItems.Add(_testFront);
        _test.DropDownItems.Add(new ToolStripSeparator());
        if (windows.Count == 0) _test.DropDownItems.Add(new ToolStripMenuItem("열린 창 없음") { Enabled = false });
        foreach (var w in windows)
        {
            var title = w.Title.Length > MaxTitle ? w.Title[..MaxTitle] + "…" : w.Title;
            var item = new ToolStripMenuItem(title.Replace("&", "&&")) { Checked = on && w.Hwnd == picked, ToolTipText = w.Title };
            item.Click += (_, _) => TestWindowPicked?.Invoke(w.Hwnd);
            _test.DropDownItems.Add(item);
        }
        _test.DropDownItems.Add(new ToolStripSeparator());
        _testOff.Enabled = on;
        _test.DropDownItems.AddRange([_testOff, new ToolStripSeparator(), _autoAsAlways]);
    }

    /// <summary>스킬 정보 shown (checked) or not.</summary>
    public void SetSkillInfo(bool shown) => _skillInfo.Checked = shown;

    /// <summary>Shows the user's hotkeys next to the items.</summary>
    public void SetHotkeys(HotkeySettings keys)
    {
        // A shortcut not set reads (미지정) (user, 2026-12-07), so every item that can have one says so.
        _overlay.ShortcutKeyDisplayString = KeyNames.Shown(keys.ToggleOverlay);
        _edit.ShortcutKeyDisplayString = KeyNames.Shown(keys.EditMode);
        _refit.ShortcutKeyDisplayString = KeyNames.Shown(keys.DetectCharacter);   // 스킬창 다시 맞추기, which detects too
        _detectSubclass.ShortcutKeyDisplayString = KeyNames.Shown(keys.DetectSubclass);
        _rereadIcons.ShortcutKeyDisplayString = KeyNames.Shown(keys.RereadIcons);
        _skillInfo.ShortcutKeyDisplayString = KeyNames.Shown(keys.SkillInfo);
        _showCard.ShortcutKeyDisplayString = KeyNames.Shown(keys.SettingsCard);
        _testFront.ShortcutKeyDisplayString = KeyNames.Shown(keys.TestMode);
        string[] profiles = [keys.Profile1, keys.Profile2, keys.Profile3, keys.Profile4, keys.Profile5];
        for (int i = 0; i < _profileItems.Length; i++) _profileItems[i].ShortcutKeyDisplayString = KeyNames.Shown(profiles[i]);
    }

    /// <summary>Dims the icon while the game isn't running.</summary>
    public void SetGameRunning(bool running)
    {
        _gameRunning = running;
        UpdateIcon();
    }

    /// <summary>Character submenu: 기본 (no class), then every class (직업군 apart by separators) with its 직업각인; the
    /// active one checked.</summary>
    /// <param name="favorites">★ in 설정 (a class, or "클래스 · 직업각인"): listed again at the top for a quick pick.</param>
    public void SetCharacters(IEnumerable<(string Family, IEnumerable<(string Class, IReadOnlyList<string> Subclasses)> Classes)> tree,
        string? active, IReadOnlyCollection<string> favorites)
    {
        _character.Text = $"직업 인식: {active ?? "기본"}";
        _character.DropDownItems.Clear();
        var none = new ToolStripMenuItem("기본 (클래스 없음)") { Checked = active is null };
        none.Click += (_, _) => DefaultPicked?.Invoke();
        _character.DropDownItems.Add(none);
        var starred = tree.SelectMany(f => f.Classes.SelectMany(c => c.Subclasses.Select(sub => (f.Family, c.Class, Sub: sub))))
            .Where(x => ClassPicker.Starred(Settings.CharacterKey(x.Class, x.Sub), favorites)).ToList();
        if (starred.Count > 0) _character.DropDownItems.Add(new ToolStripSeparator());
        foreach (var (family, cls, sub) in starred)
        {
            var s = new ToolStripMenuItem($"★ {cls} · {sub}") { Checked = active == $"{cls} · {sub}" };
            s.Click += (_, _) => CharacterPicked?.Invoke(family, cls, sub);
            _character.DropDownItems.Add(s);
        }
        foreach (var (family, classes) in tree)
        {
            _character.DropDownItems.Add(new ToolStripSeparator());
            foreach (var (cls, subs) in classes)
            {
                var c = new ToolStripMenuItem(favorites.Contains(cls) ? $"★ {cls}" : cls) { Checked = active?.StartsWith($"{cls} · ", StringComparison.Ordinal) == true };
                foreach (var sub in subs)
                {
                    var s = new ToolStripMenuItem(ClassPicker.Starred(Settings.CharacterKey(cls, sub), favorites) ? $"★ {sub}" : sub) { Checked = active == $"{cls} · {sub}" };
                    s.Click += (_, _) => CharacterPicked?.Invoke(family, cls, sub);
                    c.DropDownItems.Add(s);
                }
                _character.DropDownItems.Add(c);
            }
        }
    }

    /// <summary>Party line, e.g. "호스트 중 (3/4)"; null when not in a session. Also sets the icon's dot.</summary>
    public void SetParty(string? status)
    {
        _partyActive = status is not null;
        _party.Text = $"파티 공유: {status ?? "꺼짐"}";
        _host.Visible = _join.Visible = !_partyActive;
        _copyToken.Visible = _leave.Visible = _partyActive;
        if (_icon is not null) UpdateIcon();
    }

    void UpdateIcon()
    {
        var old = _icon.Icon;
        _icon.Icon = Draw(SystemInformation.SmallIconSize.Width, !_gameRunning, _partyActive, _profile + 1);
        old?.Dispose();
        _icon.Text = TrayTip.Text(_profile + 1, _gameRunning, _partyActive);
    }

    /// <summary>A tiny version of the overlay: 각성기 column, 2×2 skills, 아덴 column.</summary>
    static Icon Draw(int n, bool dimmed, bool dot, int profile)
    {
        using var bmp = new Bitmap(n, n);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = n / 16f;
            using var plate = new SolidBrush(Color.FromArgb(dimmed ? 150 : 235, 12, 13, 16));
            g.FillRectangle(plate, 0, 2 * u, n, 12 * u);
            Color C(int r, int gr, int b) => dimmed ? Color.FromArgb(110, 110, 110) : Color.FromArgb(r, gr, b);
            void Box(Color c, float x, float y, float w, float h) { using var br = new SolidBrush(c); g.FillRectangle(br, x * u, y * u, w * u, h * u); }
            Box(C(164, 216, 43), 1, 3, 3, 10);
            Box(C(255, 107, 112), 5, 3, 3, 4.5f);
            Box(C(255, 107, 112), 9, 3, 3, 4.5f);
            Box(C(255, 107, 112), 5, 8.5f, 3, 4.5f);
            Box(C(110, 40, 44), 9, 8.5f, 3, 4.5f);
            Box(C(128, 152, 255), 13, 3, 2, 10);
            // The picked profile's number, bottom left on a dark tile.
            using (var tile = new SolidBrush(Color.FromArgb(235, 12, 13, 16)))
                g.FillRectangle(tile, 0, 8 * u, 8 * u, 8 * u);
            using (var font = new Font("Segoe UI", 8 * u * 0.9f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(dimmed ? Color.FromArgb(170, 170, 170) : Color.White))
                g.DrawString(profile.ToString(), font, ink, -0.5f * u, 7.5f * u);
            if (dot)
            {
                using var ring = new SolidBrush(Color.FromArgb(12, 13, 16));
                using var fill = new SolidBrush(Color.FromArgb(63, 185, 80));
                g.FillEllipse(ring, 9 * u, 9 * u, 7 * u, 7 * u);
                g.FillEllipse(fill, 10 * u, 10 * u, 5 * u, 5 * u);
            }
        }
        nint h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        return icon;
    }

    // NotifyIcon's own right-click path: it foregrounds the menu so it closes when you click elsewhere.
    static readonly MethodInfo? ShowContextMenu = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(nint handle);

    /// <summary>system.md "Motion", the tray menu opens: the top menu fades in 120 ms <c>Out</c> through UiMotion's gate (user,
    /// 2026-11-17, decisions.md); submenus open still. WinForms has no animation, so a timer steps the menu's opacity.</summary>
    static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(120);
    const int FadeStep = 15;   // about one frame at 60 Hz; WinForms' timer ticks at ~15.6 ms anyway
    readonly System.Windows.Forms.Timer _fade;
    readonly System.Diagnostics.Stopwatch _fadeClock = new();

    void FadeStart()
    {
        if (!UiMotion.On) { FadeStop(); return; }
        _menu.Opacity = 0;
        _fadeClock.Restart();
        _fade.Start();
    }

    void FadeTick()
    {
        var t = _fadeClock.Elapsed / FadeTime;
        if (t >= 1) { FadeStop(); return; }
        _menu.Opacity = Motion.Out(t);
    }

    /// <summary>The end state at once: closed mid-fade, or motion off. Opacity below 1 made the menu a layered window, and
    /// Opacity = 1 doesn't undo that: AllowTransparency off does, so later opens (motion off) draw as a plain window.</summary>
    void FadeStop()
    {
        _fade.Stop();
        if (_menu.IsDisposed) return;
        _menu.Opacity = 1;
        _menu.AllowTransparency = false;
    }

    /// <summary>--demo --motion=tray: the menu, to grab its frames.</summary>
    internal ContextMenuStrip DemoMenu => _menu;

    /// <summary>--demo --tray-menu: the menu opened near the top left of the screen, for screenshots. With
    /// --tray-shot=&lt;png&gt; it is also drawn into that file once the fade is over (a popup that PrintWindow on the 설정 window
    /// doesn't catch, so shot.ps1's capture of it was black).</summary>
    /// <param name="open">--tray-open=<name>: that top item's list opened too, drawn into &lt;shot&gt;-sub.png.</param>
    internal void DemoShowMenu(string? shot, string? open = null)
    {
        _menu.Show(new Point(40, 40));
        if (open == "") open = null;
        var sub = open is null ? null : _menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text?.StartsWith(open, StringComparison.Ordinal) == true);
        if (open is not null && sub is null) System.Diagnostics.Trace.WriteLine($"[tray] --tray-open: no top item starts with '{open}'");
        sub?.ShowDropDown();
        if (shot is null) return;
        var wait = new System.Windows.Forms.Timer { Interval = 600 };
        wait.Tick += (_, _) =>
        {
            wait.Dispose();
            // Closed already (focus lost), or the path can't be written: say so, a demo mustn't crash over its picture.
            if (!_menu.Visible) { System.Diagnostics.Trace.WriteLine("[tray] --tray-shot: menu closed before the capture"); return; }
            try
            {
                using var bmp = new Bitmap(_menu.Width, _menu.Height);
                _menu.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));   // without DWM's rounded corners
                bmp.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
                if (sub?.DropDown is { Visible: true } list)
                {
                    using var bmp2 = new Bitmap(list.Width, list.Height);
                    list.DrawToBitmap(bmp2, new Rectangle(Point.Empty, bmp2.Size));
                    bmp2.Save(System.IO.Path.ChangeExtension(shot, null) + "-sub.png", System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or System.IO.IOException or UnauthorizedAccessException or ArgumentException)
            {
                System.Diagnostics.Trace.WriteLine($"[tray] --tray-shot failed: {ex.Message}");
            }
        };
        wait.Start();
    }

    public void Dispose()
    {
        _fade.Stop();   // disposed after the menu, whose Closed may still call FadeStop
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemColors;
        _icon.Visible = false;
        _icon.Icon?.Dispose();
        _boldFont?.Dispose();
        _icon.Dispose();
        _menu.Dispose();
        _fade.Dispose();
        _bold.Dispose();
    }
}
