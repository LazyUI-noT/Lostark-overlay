using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Net;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

/// <summary>Composition root: builds the few services by hand and wires them (integration step).</summary>
public partial class App : Application
{
    /// <summary>The Store copy's folders, before anything reads AppPaths: a static constructor runs before the instance
    /// fields (<c>_newShots</c> reads <see cref="ScreenShots.Dir"/>), which run before OnStartup (App.Store.cs). A static field
    /// of App that reads AppPaths would still run first: keep such fields out of App. A failure here comes before
    /// <see cref="OnUnhandled"/> is hooked, so it is shown here; never the zip copy's folders as a fallback.</summary>
    static App()
    {
        if (!PackageIdentity.IsPackaged) { UsePortableFolder(); return; }   // the zip copy's data folder beside the exe (App.Data.cs)
        try { UsePackageFolders(); }
        catch (Exception ex)
        {
            Trace.WriteLine($"[store] package folders: {ex}");
            MessageBox.Show($"GaugeOverlay를 시작하지 못했습니다: 앱 데이터 폴더를 열지 못했습니다.\n\n{ex.Message}", "GaugeOverlay",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(1);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        UI.HandCursor.Register();
        DispatcherUnhandledException += OnUnhandled;

        if (e.Args.Contains("--demo")) { StartDemo(e.Args); return; }   // it checks its flags itself, after its log is open
        if (DevModes.Any(e.Args.Contains) && CommandLine.Unknown(e.Args) is { Count: > 0 } unknown)   // a typo is an error, not a silent default (user, 2026-11-29)
        {
            Trace.WriteLine($"[dev] unknown flag(s): {string.Join(" ", unknown)}");
            Shutdown(2);
            return;
        }
        if (e.Args.Contains("--party-test")) { PartySelfTest.Run(this); return; }
        if (e.Args.Contains("--party-punch-test")) { PartyPunchTest.Run(this); return; }
        if (e.Args.Contains("--build-gauge")) { BuildGauge(e.Args); Shutdown(); return; }
        if (e.Args.Contains("--check-submission")) { CheckSubmission(e.Args); Shutdown(); return; }
        if (e.Args.Contains("--trace-gauge")) { TraceGauge(e.Args); Shutdown(); return; }
        if (e.Args.Contains("--read-menu")) { ReadMenu(e.Args); Shutdown(); return; }

        // --updated: started by the old version after an update, which may still be exiting: wait for its lock.
        if (!AcquireSingleInstance(e.Args.Contains("--updated") ? UpdateHandover : TimeSpan.Zero)) { TellAlreadyRunning(); Shutdown(); return; }
        ApplyPendingImport();   // a 백업 가져오기 left for this start, before anything loads (App.Data.cs)
        if (PackageIdentity.IsPackaged) OfferImport();
        StartApp();
    }

    /// <summary>The developer modes that check their flags like --demo; a normal start (or --updated) never refuses one.</summary>
    static readonly string[] DevModes = ["--party-test", "--party-punch-test", "--build-gauge", "--check-submission", "--trace-gauge", "--read-menu"];

    static readonly TimeSpan UpdateHandover = TimeSpan.FromSeconds(30);
    static readonly TimeSpan SaveOnExit = TimeSpan.FromSeconds(3);   // a fight record still being written when the app closes

    /// <summary>An intake folder's gauge_&lt;kind&gt;.png (_NEED.md), else the older &lt;kind&gt;.png.</summary>
    static string Shot(string dir, string kind) =>
        File.Exists(Path.Combine(dir, $"gauge_{kind}.png")) ? Path.Combine(dir, $"gauge_{kind}.png") : Path.Combine(dir, $"{kind}.png");

    /// <summary>The logs folder: %APPDATA%\GaugeOverlay\logs, or the Store copy's own (AppPaths).</summary>
    static string LogDir => Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "logs");

    Mutex? _instance;
    readonly List<IDisposable> _owned = [];
    Action? _flush;   // final save on exit
    bool _errorShown;

    /// <summary>A second start, of this copy or the other one (zip and Store share the lock): said, not a silent exit.</summary>
    static void TellAlreadyRunning() =>
        MessageBox.Show("GaugeOverlay가 이미 켜져 있습니다: 트레이 아이콘을 더블클릭하면 설정이 열립니다.\n\nzip으로 받은 판과 Microsoft Store 판은 함께 켤 수 없습니다.",
            "GaugeOverlay", MessageBoxButton.OK, MessageBoxImage.Information);

    bool AcquireSingleInstance(TimeSpan wait)
    {
        if (_earlyLock is { } early) { _instance = early; return true; }   // taken for a portable move (App.Data.cs)
        var mutex = new Mutex(true, Core.Data.AppPaths.InstanceName(Core.Data.AppPaths.DataDir), out bool created);
        if (!created && wait > TimeSpan.Zero)
        {
            try { created = mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { created = true; }   // the old process ended without releasing it: ours now
        }
        if (created) _instance = mutex; else mutex.Dispose();   // released on exit only if owned
        return created;
    }

    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Trace.WriteLine($"[app] unhandled: {e.Exception}");
        e.Handled = true;
        if (_tray is null)
        {
            // Failed before any UI exists: without this the process would run invisibly and hold the single-instance mutex.
            MessageBox.Show($"GaugeOverlay를 시작하지 못했습니다.\n\n{e.Exception.Message}\n\n로그: {LogDir}", "GaugeOverlay", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        if (_errorShown) return;
        _errorShown = true;
        // Showing it builds a window: if that is what failed, the handler must not throw again (WPF would end the app).
        try { Tell(NoticeTopic.App, $"오류가 생겼지만 GaugeOverlay는 계속 실행됩니다. 자세한 내용은 로그 파일({LogDir})에 있습니다.", kind: NoticeKind.Problem); }
        catch (Exception ex) { Trace.WriteLine($"[app] error notice failed: {ex}"); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _flush?.Invoke(); }
        catch (Exception ex) { Trace.WriteLine($"[app] save on exit failed: {ex}"); }
        foreach (var d in _owned)
            try { d.Dispose(); }
            catch (Exception ex) { Trace.WriteLine($"[app] dispose failed: {ex}"); }
        _instance?.ReleaseMutex();
        base.OnExit(e);
    }

    // ── UI shared by the app and --demo: windows, tray, hotkeys, visibility ─────────────

    Settings _settings = null!;
    CharacterService _characters = null!;
    OverlayWindow _overlay = null!;
    OverlayWindow[] _peers = [];   // one per party slot
    OverlayWindow _gauge = null!;  // 따로: your 아덴 게이지 on its own
    OverlayWindow _buffs = null!;  // 버프 막대 따로 두기: your buff bars on their own
    OverlayWindow _debuffs = null!;   // 디버프: the chosen raid's debuffs and the swap count
    OverlayWindow _judgment = null!;   // 단심 (설정 → 기타): 심판's cycle
    OverlayWindow _amsu = null!;   // 암수 창: the bomb on the boss
    OverlayWindow _raid = null!;   // 설정 → 레이드: the boss bar count
    OverlayWindow _meter = null!;   // DPS 미터기
    OverlayWindow _support = null!;   // 체력 창: my party's HP
    OverlayWindow _durability = null!;   // 내구도 창: weapon durability warning over the character
    OverlayWindow _ring = null!;   // 기력·충격 창: 브레이커's ring
    OverlayWindow _noncombat = null!;   // 비전투 오버레이: the chosen skills' numbers outside dungeons
    bool _noncombatShows;   // NonCombatVisibility's answer now (AppSession steps it with each snapshot)
    bool _skillInfoOpen;   // the tray's 스킬 정보 (or its hotkey) shows 캐릭 정보 오버레이 for 보이는 시간 or until pressed again
    OverlayTextWindow _shadow = null!;   // 그림자 레이드 기믹 체력, in the gimmick's fill bar
    OverlayTextWindow _shadowDealt = null!;   // 대난투's damage, easy to read, beside its number
    OverlayTextWindow _bossHp = null!;   // 보스 체력 쉽게 보기, beside the boss's name
    HomeworkWindow _homeworkTags = null!;   // 숙제 tags under the 다른 캐릭터 접속 grid's cards
    PartyService? _partyService;   // set by StartApp (null in the demo)
    IReadOnlyList<RaidGate> _raidGates = [];   // Profiles/raids.json
    string? _raidSeen;   // the gate 자동 인식 recognises now
    /// <summary>The windows besides yours that follow it: the party slots and the buff bars'.</summary>
    IEnumerable<OverlayWindow> Others => [.. _peers, _buffs, _gauge, _debuffs, _judgment, _amsu, _raid, _meter, _ring, _support, _durability, _noncombat];
    bool AnyDragging => _overlay.Dragging || Others.Any(w => w.Dragging);
    SettingsWindow _settingsWindow = null!;
    AdjustLayer _layer = null!;
    Tray _tray = null!;
    Hotkeys _hotkeys = null!;
    Action _changed = null!;
    bool _inDungeon;   // 오버레이 표시's 던전 안에서
    // The tray's 자동 → 항상 test (user, 2026-11-18, for 수련장): every 자동 (the overlay's 던전 안에서, the parts' 레이드 안에서만)
    // shows and reads as 항상. Memory only: off at every start, never in settings.json.
    bool _autoAsAlways;
    bool _gameBehind;   // 창 밖에서도 읽기: another app in front, the game seen
    bool _gameForeground = true, _hudVisible = true, _ownForeground;   // own: one of the app's windows (설정) is in front
    // The DPS 미터기 and the 줄 수 창 show only while a boss is read, and 10 s after (WindowLinger); they read all the time.
    TimeSpan? _meterReadAt, _countReadAt;
    TimeSpan? _dungeonReadAt;   // the last new dungeon-name read: the 미터기 waits only in a confirmed dungeon (WindowLinger.Confirmed)
    DungeonInfo? _dungeonWas;   // the panel of the last step, to tell a new read from a remembered one (WindowLinger.DungeonRead)
    bool? _nameReadable;   // Windows has Korean OCR: without it no dungeon name is read, and the 미터기 keeps the old rule (WindowLinger.NameRead)

    /// <summary>The dungeon-name read the 미터기 goes by (WindowLinger.NameRead); OCR support asked once (the engine's own test, Engine.Dungeon).</summary>
    TimeSpan? DungeonNameRead() => WindowLinger.NameRead(_dungeonReadAt,
        _nameReadable ??= global::Windows.Media.Ocr.OcrEngine.IsLanguageSupported(new global::Windows.Globalization.Language("ko")), _presence);
    RaidPresence _presence = RaidPresence.None;
    bool _meterInUse, _countInUse;
    // A read starting them fades them in, a linger ending fades them out (overlay-motion.plan.md); the last inputs decide which.
    WindowFade _meterFade = null!, _raidFade = null!;
    ReadShown _meterWas, _raidWas;

    /// <summary>Re-shows or hides the 미터기 and 줄 수 창 when their last read comes into or goes out of <see cref="WindowLinger.For"/>.</summary>
    void CheckInUse()
    {
        var now = Clock.Now();
        var (meter, count) = (WindowLinger.MeterInUse(_meterReadAt, DungeonNameRead(), _presence, now), WindowLinger.InUse(_countReadAt, now));
        if ((meter, count) == (_meterInUse, _countInUse)) return;
        (_meterInUse, _countInUse) = (meter, count);
        UpdateVisibility();
    }

    /// <param name="changed">Runs after any edit of the settings object (settings window, tray).</param>
    void BuildUi(Settings settings, CharacterService characters, Action changed)
    {
        (_settings, _characters) = (settings, characters);
        Strings.Current = settings.Language;
        _changed = changed;
        WindowStyles.HideFromCapture = () => settings.Overlay.ExcludeFromCapture;   // every overlay window's (FollowCapture)
        _overlay = new OverlayWindow(settings);
        OverlayWindow.GameAreaNow = FollowedArea;   // window-anchor.plan.md: placed windows keep their share of the game area
        OverlayWindow.ScaleNow = FollowScale;   // and are drawn at its share of its monitor's height
        _peers = [.. Enumerable.Range(0, Membership.PartySize - 1).Select(i => new OverlayWindow(settings, i))];
        _buffs = new OverlayWindow(settings, buffs: true);
        _gauge = new OverlayWindow(settings, gauge: true);
        _debuffs = new OverlayWindow(settings, debuffs: true);
        _judgment = new OverlayWindow(settings, judgment: true);
        _amsu = new OverlayWindow(settings, amsu: true);
        _raid = new OverlayWindow(settings, raid: true);
        _meter = new OverlayWindow(settings, meter: true);
        _ring = new OverlayWindow(settings, ring: true);
        _support = new OverlayWindow(settings, support: true);
        _durability = new OverlayWindow(settings, durability: true);
        _noncombat = new OverlayWindow(settings, noncombat: true);
        _shadow = OverlayTextWindow.InBar(settings);
        _shadowDealt = OverlayTextWindow.Label(settings, textShare: 0.6, OverlayTextWindow.ShadowPart);   // about the size of the gimmick's number
        _bossHp = OverlayTextWindow.Label(settings, textShare: 0.5, OverlayTextWindow.BossHpPart);   // about the size of the boss's name
        _meterFade = new WindowFade(_meter, _meter.Renderer, settings, () => _meter.Visibility = Visibility.Visible, () => _meter.Visibility = Visibility.Hidden);
        _raidFade = new WindowFade(_raid, _raid.Renderer, settings, () => _raid.Visibility = Visibility.Visible, () => _raid.Visibility = Visibility.Hidden);
        _homeworkTags = new HomeworkWindow();
        _settingsWindow = new SettingsWindow(settings, characters);
        _layer = new AdjustLayer();
        _tray = new Tray();
        _settingsWindow.LanguageChanged += () => _tray.RefreshLanguage();
        _hotkeys = new Hotkeys();
        _owned.AddRange([_tray, _hotkeys]);

        _settingsWindow.SettingsChanged += changed;
        _settingsWindow.EditModeRequested += () => SetEditMode(!_overlay.EditMode);
        _settingsWindow.IsVisibleChanged += (_, _) => UpdateVisibility();   // 설정 acts as in front or closed, no 미리보기
        _settingsWindow.CanvasShownChanged += UpdateVisibility;             // the canvas draws the windows: the real ones hide
        foreach (var w in Others.Prepend(_overlay))
        {
            w.Closed += (_, _) => _quitting = true;   // they close only when the app quits
            var shown = w;
            w.QuickMenuRequested += (kind, part) => _settingsWindow.OpenGameQuickMenu(kind, part, shown);   // 편집 모드's right-click
            w.PreviewMouseLeftButtonDown += (_, _) => _settingsWindow.CloseQuickMenu();
        }
        SessionEnding += (_, _) => _quitting = true;
        _hotkeys.Pressed += action => Dispatcher.BeginInvoke(() =>
        {
            if (action == nameof(HotkeySettings.EditMode)) SetEditMode(!_overlay.EditMode);
            else if (action == nameof(HotkeySettings.ToggleOverlay)) ToggleOverlay();
            else if (HotkeySettings.ProfileOf(action) is { } profile) SwitchProfile(profile);
        });
        _tray.ProfileChosen += SwitchProfile;

        _tray.ToggleOverlay += ToggleOverlay;
        _tray.ToggleEditMode += () => SetEditMode(!_overlay.EditMode);
        _tray.OpenSettings += () => { _settingsWindow.Show(); _settingsWindow.Activate(); };
        _tray.OpenDiagnostics += _settingsWindow.ShowDiagnostics;
        _tray.PartToggled += (part, on) => { TrayToggles.Show(_settings, part, on); _settingsWindow.Reload(); changed(); };
        _settingsWindow.ProfileRequested += SwitchProfile;
        _settingsWindow.ProfileOverwritten += ApplyProfile;
        _settingsWindow.DisplayChosen += ApplyDisplay;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(ApplyDisplay);
        _settingsWindow.LayoutChanged += () =>
        {
            _overlay.Replace();
            foreach (var w in Others) w.Replace();
            StackParty();
        };
        _tray.CharacterPicked += (family, cls, sub) => { characters.Pick(family, cls, sub); _settingsWindow.Reload(); changed(); };
        _tray.DefaultPicked += () => { characters.PickDefault(); _settingsWindow.Reload(); changed(); };
        _tray.RaidPicked += id =>
        {
            (_settings.Raids.Auto, _settings.Raids.ManualGate) = (id is null, id ?? _settings.Raids.ManualGate);
            _settingsWindow.Reload();
            changed();
        };
        _tray.CountToggled += on =>
        {
            _settings.Raids.CountRead = on;   // 레이드 → 줄 수 읽기; 표시할 창 → 줄 수 창 hides only (TrayToggles)
            _settingsWindow.Reload();
            changed();
        };
        _tray.CaptureHiddenToggled += on =>
        {
            _settings.Overlay.ExcludeFromCapture = on;
            _settingsWindow.ShowCaptureHidden();   // not Reload: that closes the zoom window mid-placement
            changed();
        };
        _tray.AutoAsAlwaysToggled += SetAutoAsAlways;
        _settingsWindow.AutoAsAlwaysOff += () => SetAutoAsAlways(false);
        _tray.Exit += Quit;
    }

    void SetAutoAsAlways(bool on)
    {
        _autoAsAlways = on;
        _tray.SetAutoAsAlways(on);
        _settingsWindow.SetAutoAsAlways(on);
        UpdateVisibility();
        _changed();   // the engine reads and publishes with it (Configure)
    }

    /// <summary>Applies the settings to the UI side: overlay, hotkeys, tray.</summary>
    void ApplyUi()
    {
        _overlay.Refresh();
        foreach (var w in Others) w.Refresh();
        WindowStyles.ApplyCapture();   // 방송·캡처에서 숨김: every overlay window, open ones at once
        StackParty();
        var failed = string.Join(", ", _hotkeys.Apply(_settings.Hotkeys));
        if (failed != _failedHotkeys && failed != "")
        {
            Trace.WriteLine($"[app] hotkey not registered: {failed}");
            Tell(NoticeTopic.App, $"단축키를 쓸 수 없음({failed}): 다른 단축키나 다른 프로그램이 이미 쓰거나 지원하지 않는 조합입니다. 마우스 옆 버튼도 쓸 수 없습니다.", kind: NoticeKind.Problem);
        }
        _failedHotkeys = failed;
        _tray.SetHotkeys(_settings.Hotkeys);
        _tray.SetTheme(_settings.Theme);
        _tray.SetProfile(_settings.ActiveProfile);
        _tray.SetRaid(_settings.Raids, _raidGates, _raidSeen);
        _tray.SetCaptureHidden(_settings.Overlay.ExcludeFromCapture);
        _tray.SetStatusCard(_settings.StatusCard);
        _tray.SetNotices(_settings.Notices.On);
        _tray.SetCharacters(_characters.ClassTree, _settings.ActiveCharacter, _settings.FavoriteClasses);
        _tray.SetParts(part => TrayToggles.IsShown(_settings, part));
        UpdateVisibility();   // 오버레이 표시
    }

    /// <summary>오버레이 프로필 (hotkey, tray): the windows go to that profile's spots and sizes, and it is saved.</summary>
    void SwitchProfile(int profile)
    {
        if (GameWindow.TestMode) { Tell(NoticeTopic.App, "테스트 모드: 테스트 프로필을 쓰는 동안 프로필을 바꿀 수 없습니다. 테스트 모드를 끄면 전에 쓰던 프로필로 돌아갑니다."); return; }
        // mid-drag, the drop would land in the other profile's spots
        if (profile == _settings.ActiveProfile || AnyDragging) return;
        _settings.SwitchProfile(profile);
        ApplyProfile();
        Tell(NoticeTopic.Profile, $"{Josa.By($"프로필 {profile + 1}")} 바꿨습니다.");
    }

    /// <summary>The windows go to the active profile's spots and sizes (after a switch, or a copy into it from 설정 → 복사).</summary>
    void ApplyProfile()
    {
        _overlay.Replace();
        foreach (var w in Others) w.Replace();
        ApplyDisplay();
        StackParty();
        _settingsWindow.Reload();
        _changed();
    }

    readonly NewShots _newShots = new(NewShots.DefaultDir);   // 새 캡처 (즉시 화면 캡처)
    string _failedHotkeys = "";   // told once, not on every change
    Func<Task<(Image?, PixelRect)>>? _takeShot;   // 게임 화면 찍기; none in the demo
    static readonly TimeSpan ShotSettle = TimeSpan.FromMilliseconds(150), ShotTimeout = TimeSpan.FromSeconds(5);

    /// <summary>종료 and an update's restart.</summary>
    void Quit() { _quitting = true; Shutdown(); }   // set first: 시작하기 may close before the overlay windows do

    void SetEditMode(bool on)
    {
        _overlay.SetEditMode(on);
        foreach (var w in Others) w.SetEditMode(on);
        _tray.SetEditMode(on);
        _settingsWindow.SetEditMode(on);
        UpdateVisibility();
        // Dragging boxes gave the overlay the foreground, which hides it (the game isn't in front): give it back to the game.
        if (!on) ReturnToGame();
    }

    void ToggleOverlay()
    {
        _settings.Overlay.Visible = !_settings.Overlay.Visible;
        _settingsWindow.Reload();   // its 오버레이 표시 box
        _changed();
        if (_settings.Overlay.Visible && !_overlay.EditMode) ReturnToGame();   // from the tray: the taskbar has the foreground
    }

    /// <summary>The game back in front (so the overlay shows), unless 설정 is open. Done a moment later: closing the tray menu
    /// hands the foreground back to the taskbar, which would undo a switch made from its click.</summary>
    void ReturnToGame()
    {
        // ponytail: fixed 200 ms for the menu to close; wait on its Closed event if that proves too short on slow PCs.
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        later.Tick += (_, _) => { later.Stop(); if (!_settingsWindow.IsVisible) GameWindow.TakeBackForeground(); };
        later.Start();
    }

    /// <summary>Each party member to its slot's window by 파티원 순서 (<see cref="PartySlots.Assign"/>); a slot nobody is
    /// in shows nothing. The settings window hears who is where.</summary>
    void ShowPeers(IReadOnlyList<Player> peers)
    {
        var party = _settings.Party;
        bool iAmSupport = _characters.Role == Role.서포터;
        bool Support(Player p) => Emblems.Class(p.Snapshot.ClassId)?.Role == Role.서포터;
        int support = PartySlots.SupportSlot(party, iAmSupport);
        var placed = party is { FollowGameOrder: true, GameNumber: { } mySlot } && _gameSlots.Count > 0
            ? PartySlots.AssignByGame(peers, _gameSlots, mySlot, party.SlotNames, support, Support, _peers.Length)
            : PartySlots.Assign(peers, party.SlotNames, support, Support, _peers.Length);
        for (int i = 0; i < _peers.Length; i++) _peers[i].Update(placed[i]);
        StackParty();
        _settingsWindow.SetPartyOrder([.. placed.Select(p => p?.Name)]);
        if (_partyService is { } ps) _settingsWindow.SetPartyMembers(ps.Members, ps.IsHost);
    }

    /// <summary>파티 묶기: the party windows one under another from the first one's spot, plates meeting, as one plate.</summary>
    void StackParty()
    {
        if (!_settings.Party.Together) return;
        for (int i = 1; i < _peers.Length; i++)
        {
            _peers[i - 1].UpdateLayout();
            var (left, top) = (_peers[0].Left, _peers[i - 1].Top + _peers[i - 1].PlateHeight);
            if ((_peers[i].Left, _peers[i].Top) != (left, top)) (_peers[i].Left, _peers[i].Top) = (left, top);
        }
    }

    /// <summary>표시 화면: every overlay window onto the chosen display. Stateless, so it runs whenever the answer may differ:
    /// the choice, a profile or 직업각인's places, the displays, the game's monitor.</summary>
    void ApplyDisplay()
    {
        if (_overlay.Dragging || Others.Any(w => w.Dragging)) return;
        var displays = Displays.All();
        var target = DisplayMap.Target(_settings.Screens.Display, displays, Displays.DeviceOf(GameWindow.Find()));
        Displays.UseWorkAreaOf(target?.Device);
        if (target is null) return;
        _overlay.MoveInto(displays, target);
        foreach (var w in Others) w.MoveInto(displays, target);
        StackParty();
    }

    /// <summary>The game is on screen to read: in front, or behind another app with Alt+Tab 중에도 항상 표시 on.</summary>
    bool GameSeen => _gameForeground || _gameBehind;

    /// <summary>Dev (replay.ps1 on the main screen, user 2026-12-03): with GAUGE_OVERLAYS_FOCUS_ONLY=1 the overlays show over the
    /// player only while it is in front; behind another app they hide and every read goes on (창 밖에서도 읽기).</summary>
    static readonly bool FocusOnly = Environment.GetEnvironmentVariable("GAUGE_OVERLAYS_FOCUS_ONLY") == "1";

    /// <summary>The overlays may show: always, but with <see cref="FocusOnly"/> only with the game (the player) in front.</summary>
    bool FocusAllows => !FocusOnly || _gameForeground || _overlay.EditMode;

    /// <summary>오버레이 표시's rule for 앱 설정 오버레이 (user, 2026-12-06: the 정보 overlays follow it, as 캐릭 정보 오버레이 does in
    /// UpdateVisibility): 끄기 never, 자동 with the game (or 설정) in front, 항상 표시 whatever is in front; hidden while 설정's canvas
    /// draws the windows itself.</summary>
    internal bool InfoOverlaysMayShow => OverlayVisibility.Show(editMode: false, mode: _settings.Overlay.Mode(), ownForeground: _ownForeground,
        gameForeground: GameSeen, hudVisible: true, auto: OverlayAuto.게임앞, inDungeon: true, firstRunDone: _settings.FirstRunDone,
        canvasShown: _settingsWindow.CanvasShown && _ownForeground) && FocusAllows;

    /// <summary>Shows the last 숙제 tags again (null when none are up): set by ShowTags, run when the game is seen again.</summary>
    Action? _replayTags;

    bool? _shownWas;   // the overlays' last shown state, logged on each change
    bool _quitting;   // an overlay window closed: the app is quitting, and 설정 hiding after it must not touch the closed ones

    void UpdateVisibility()
    {
        if (_quitting) return;
        var o = _settings.Overlay;
        bool canvas = _settingsWindow.CanvasShown && _ownForeground;   // 설정's 전투 캔버스 page draws the windows itself, while it is in front (minimized or behind the game it stays IsVisible)
        bool show = OverlayVisibility.Show(editMode: _overlay.EditMode, mode: o.Mode(), ownForeground: _ownForeground,
            gameForeground: _gameForeground || _gameBehind, hudVisible: _hudVisible, auto: o.Auto(), inDungeon: _inDungeon || !_settings.Meter.On || _autoAsAlways, firstRunDone: _settings.FirstRunDone,
            canvasShown: canvas) && FocusAllows;
        if (show != _shownWas) Trace.WriteLine($"[vis] overlays {(show ? "shown" : "hidden")}: game in front {_gameForeground}, behind {_gameBehind}, 설정 {_ownForeground}, hud {_hudVisible}");
        _shownWas = show;
        _overlay.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        foreach (var w in _peers) w.Visibility = _settings.Party.ShowMembers || _overlay.EditMode ? _overlay.Visibility : Visibility.Hidden;   // edit mode places them
        _buffs.Visibility = _settings.Buffs.Detached ? _overlay.Visibility : Visibility.Hidden;
        _gauge.Visibility = _settings.Apart ? _overlay.Visibility : Visibility.Hidden;
        _gauge.PlaceAtHome(_overlay);
        _debuffs.Visibility = _settings.Raids.DebuffShown(_settings.Debuffs) ? _overlay.Visibility : Visibility.Hidden;
        bool placing = _overlay.EditMode;   // 편집 모드: shown to be placed, read or not (설정 places on its canvas)
        var raid = new ReadShown(_settings.Raids.CountShown() && show, _countInUse, placing);
        _raidFade.Apply(raid.Shown, OverlayMotion.Change(_raidWas, raid, lingerEnded: _countReadAt is not null));
        _raidWas = raid;
        // The meter reads the 전분 panel, not the skill bar: a flash that hides the bar (HUD unseen) mustn't blink it out.
        bool meter = OverlayVisibility.Show(editMode: _overlay.EditMode, mode: o.Mode(), ownForeground: _ownForeground,
            gameForeground: _gameForeground || _gameBehind, hudVisible: true, auto: OverlayAuto.게임앞, inDungeon: true, firstRunDone: _settings.FirstRunDone,
            canvasShown: canvas) && FocusAllows;
        var shownMeter = new ReadShown(ClassProfiles.MeterShown(_settings) && meter, _meterInUse, placing);
        _meterFade.Apply(shownMeter.Shown, OverlayMotion.Change(_meterWas, shownMeter, WindowLinger.LingerEnded(_meterReadAt, _presence)));
        _meterWas = shownMeter;
        _judgment.Visibility = TrayToggles.IsShown(_settings, OverlayPart.Judgment) ? _overlay.Visibility : Visibility.Hidden;   // 표시 안 함 keeps the read
        _amsu.Visibility = TrayToggles.IsShown(_settings, OverlayPart.Amsu) ? _overlay.Visibility : Visibility.Hidden;   // 표시 안 함 keeps the read
        _support.Visibility = _overlay.EditMode || _settings.SupportHp.Shows(_settings.ActiveCharacter, _characters.Role == Role.서포터, _inDungeon || _autoAsAlways) ? _overlay.Visibility : Visibility.Hidden;
        _ring.Visibility = _settings.Ring.On && _characters.Ring is not null ? _overlay.Visibility : Visibility.Hidden;   // only a class with a ring
        // 비전투 오버레이 shows outside dungeons, where 오버레이 표시's 던전 안에서 hides the rest: so its own check, as the meter's,
        // with the HUD as for the others (noncombat-overlay.plan.md).
        bool outside = OverlayVisibility.Show(editMode: _overlay.EditMode, mode: o.Mode(), ownForeground: _ownForeground,
            gameForeground: _gameForeground || _gameBehind, hudVisible: _hudVisible, auto: OverlayAuto.게임앞, inDungeon: true, firstRunDone: _settings.FirstRunDone,
            canvasShown: canvas) && FocusAllows;
        _durability.Visibility = outside && TrayToggles.IsShown(_settings, OverlayPart.Durability) ? Visibility.Visible : Visibility.Hidden;
        // Opened from the tray (스킬 정보) it shows anywhere, in a dungeon or with the HUD hidden too, under 오버레이 표시's rule.
        var noncombat = outside && _settings.NonCombat.On && (_noncombatShows || _overlay.EditMode) || _skillInfoOpen && InfoOverlaysMayShow ? Visibility.Visible : Visibility.Hidden;
        if (noncombat != _noncombat.Visibility) Trace.WriteLine($"[vis] 캐릭 정보 {(noncombat == Visibility.Visible ? "shown" : "hidden")}: game in front {_gameForeground}, behind {_gameBehind}, 설정 {_ownForeground}, loading timer {_noncombatShows}, 스킬 정보 {_skillInfoOpen}");
        _noncombat.Visibility = noncombat;
        // 숙제 tags: only over the game (in front, or seen behind with Alt+Tab 중에도 항상 표시); an Alt+Tab hides them at once,
        // since no menu read comes while the game is behind to do it (user, 2026-11-08).
        bool tagsSeen = GameSeen && FocusAllows;
        if (!tagsSeen && _homeworkTags is { IsVisible: true } tags) tags.Hide();
        else if (tagsSeen && _homeworkTags is { IsVisible: false }) _replayTags?.Invoke();
        if (show) { _overlay.BringToFront(); foreach (var w in Others) w.BringToFront(); }
        else
        {
            if (_meter.Visibility == Visibility.Visible) _meter.BringToFront();
            if (_durability.Visibility == Visibility.Visible) _durability.BringToFront();
        }
        // No snapshot comes with the game gone or away: the labels over the game must not stay behind.
        if (!show && _meter.Visibility != Visibility.Visible) { _shadow.Update(null, false); _shadowDealt.Update(null, false); _bossHp.Update(null, false); }
        _tray.SetOverlayVisible(_settings.Overlay.Visible);
        _notesVisibility?.Invoke();
    }

    /// <summary>시작하기 and the status card follow the overlays' visibility (none in the demo).</summary>
    Action? _notesVisibility;

    static string FitText(Viewport vp, Fit? fit, string message) =>
        fit is null ? message : $"맞춤 완료: {vp.Width}×{vp.Height}, HUD {fit.Hud:0}%";

    // ── normal startup: the composition root (ARCHITECTURE.md §3) ───────────────────────

    static string LogPath()
    {
        var dir = LogDir;
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "GaugeOverlay.log");
        if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", overwrite: true);
        return path;
    }

    /// <summary>Deletes earlier builds' native-library folders under %TEMP%\.net\GaugeOverlay (ExtractFolders), off the UI thread.
    /// A folder goes only if it can be renamed first: a copy still running from it keeps it whole.</summary>
    static void CleanExtractFolders() => Task.Run(() =>
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), ".net", "GaugeOverlay");
            if (!Directory.Exists(root)) return;
            // Another copy running (an older build, a demo) may not have loaded every library it unpacked, so its folder could
            // be renamed away under it: then nothing is touched until this copy is the only one.
            if (Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Length > 1) return;
            var folders = new DirectoryInfo(root).GetDirectories().Select(d => (d.FullName, d.LastWriteTime));
            int gone = 0;
            foreach (var dir in ExtractFolders.Stale(folders, AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string, DateTime.Now))
            {
                string moved = dir + ".old";
                try { Directory.Move(dir, moved); Directory.Delete(moved, recursive: true); gone++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // in use, or half gone: next start
            }
            if (gone > 0) Trace.WriteLine($"[app] {gone} old build folder(s) removed from {root}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Trace.WriteLine($"[app] old build folders not checked: {ex.Message}"); }
    });

    // ── --demo: the real UI driven by DemoSnapshots; no capture, no party, nothing saved ──────
    // Flags: --settings, --first-run, --debug, --edit, --hide-off (꺼진 창 off on 전투 캔버스), --pick=<Part>|plate|copy (a part's box options in 설정), --tab=<settings tab header>, --cooldown=<CooldownStyle>, --fill=<FillFrom>,
    // --theme=<UiTheme>, --peer-colors=<ColorSource>, --support=<number 1–4>, --my-number=<1–4>, --name-length=<2–14>,
    // --glow (계속 빛남 in chosen colours and 쿨 돈 뒤 지난 시간 on 일반스킬 and 초각스), --icons (아이콘으로 표시 on 일반스킬 and 초각스),
    // --unseen=<클래스> (설정 → 직업 인식 shows that class as newly added),
    // --cores (코어 빌드 applied to 워로드 · 고독한기사: 해 3, 버스트 캐넌 in 일반3),
    // --edit-as=<클래스 · 직업각인> (설정 → 편집 중 picks that 직업각인, so the overlay shows its sample; with --settings),
    // --duelist (the debuff window shows the 결투자 from each loop's start; implies --debuffs), --reduced (the debuff window drawn as under 애니메이션 끔),
    // --tray-menu (the tray menu opened), --join (파티 참가 dialog), --token (파티 호스트 token dialog).
}
