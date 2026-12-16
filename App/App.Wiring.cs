using System.Diagnostics;
using System.IO;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    void StartApp()
    {
        Trace.Listeners.Add(new TextWriterTraceListener(LogPath()));
        Trace.AutoFlush = true;
        CleanExtractFolders();

        new AppSession(this).Start();
    }

    /// <summary>The running app: what start-up builds (settings, engine, party, records) and every event between them, one file per
    /// area (App.Wiring.*.cs). The constructor builds the services; <see cref="Start"/> wires and shows them.</summary>
    sealed partial class AppSession
    {
        readonly App _app;
        readonly SettingsStore _store, _testStore;
        readonly Settings _settings;
        readonly bool _wasReset;
        readonly CharacterService _characters;
        readonly IReadOnlyList<RaidGate> _raidGates;   // 설정 → 레이드's gates and their boss names, read once
        readonly IReadOnlyList<(string GateId, Image Template)> _bossNames;
        readonly BuffCapRules _buffCaps;   // the buff lock's cap per raid
        readonly Engine _engine;
        readonly ForegroundWatcher _foreground;
        readonly PartyService _party;
        readonly RecordStore _records, _testRecords;   // _testRecords: 테스트 모드's fights, apart, own count
        readonly HomeworkService _homework;
        readonly ApiService _api;
        readonly bool _recordTest;

        public AppSession(App app)
        {
            _app = app;
            _store = new SettingsStore(SettingsStore.DefaultPath, ScreenShots.Dir);   // moves the old shared image slots to each profile once
            _settings = _store.Load(out _wasReset);
            BuffUnlock.Start(_settings);
            _testStore = new SettingsStore(SettingsStore.TestPath);
            _characters = new CharacterService(_settings, CharacterService.DefaultProfilesDir);
            _raidGates = RaidData.Load(CharacterService.DefaultProfilesDir);   // 설정 → 레이드's gates and their boss names, read once
            PhaseLinesMigration.Run(_settings, _raidGates, _testStore);   // once: an older file's tier switches into each line's 타임라인
            _bossNames = BossName.LoadTemplates(CharacterService.DefaultProfilesDir, _raidGates);
            _app._raidGates = _raidGates;
            _buffCaps = RaidData.LoadBuffCaps(CharacterService.DefaultProfilesDir);   // the buff lock's cap per raid
            UpgradeSettings();
            UpgradeLayout();

            _engine = new Engine();
            _foreground = new ForegroundWatcher();
            var device = DeviceKeyFile.Load(DeviceKeyFile.DefaultPath);
            _party = new PartyService(device);
            _app._partyService = _party;
            _app._owned.AddRange([_party, device, _foreground, _engine]);
            WireGameState();
            WireScreenshot();

            _records = new RecordStore(RecordStore.DefaultDir);
            _testRecords = new RecordStore(Path.Combine(RecordStore.DefaultDir, "test"));   // 테스트 모드's fights: apart, own count
            SaveHeldFights();
            // 숙제 and who is being played (homework.plan.md): the game menu names the character; the game's fights count, 테스트 모드's don't.
            _homework = new HomeworkService(_settings, _raidGates, HomeworkData.Load(CharacterService.DefaultProfilesDir), [.. _characters.Classes.Select(c => c.Name)],
                new HomeworkStore(HomeworkStore.DefaultPath), _records, _app.Dispatcher, () => Save(now: false), () => _app._settingsWindow.RefreshRecords(), () => CredentialVault.Saved,
                new PortraitNameStore(Path.GetDirectoryName(SettingsStore.DefaultPath)!));
            // 로아 API (lostark-api.plan.md): the 원정대 looked up on a 게임 메뉴 read (ApiPace) or on 새로고침; before the fights it stamps (Named).
            _api = new ApiService(_settings, _homework, _app.Dispatcher, () => Save(now: false));
            StartRecorderTimer();
            // --record-test (dev): with no 전분 reader yet, a stand-in clock (seconds since start) runs the recorder over what the
            // overlay reads while 테스트 모드 is on (footage), one record per test-mode run, saved when it is turned off. No figures,
            // so the DPS lines stay empty.
            _recordTest = Environment.GetCommandLineArgs().Contains("--record-test");
            if (_recordTest) StartRecordTest();
            (_colorsFor, _colorsProfile) = (_settings.ActiveCharacter, _settings.ActiveProfile);
        }

        /// <summary>Wires every area in this order, shows the windows and starts the engine.</summary>
        public void Start()
        {
            BuildUi();
            WireSettingsWindow();
            WireReadingShots();
            WireRecords();
            WireHomework();
            StartHomeworkFallback();
            WireSettingsLookups();
            _app._flush = FlushOnExit;
            _wrongClassTimer.Tick += (_, _) => BackToDefaultClass();
            WireSnapshots();
            WireGameEvents();
            WireFit();
            WireLearned();
            WireClassFinder();
            WireDiagnostics();
            WireForeground();
            WireTestMode();
            WireRefit();
            WireSubclass();
            WireMenu();
            WireHotkeys();
            WireGuide();
            WireStatus();
            WireNotices();
            WireSkillInfo();
            WireParty();
            StartTimers();
            ShowWindows();
            if (_wasReset) _app.Tell(NoticeTopic.App, $"설정 파일을 읽지 못해 기본값으로 시작했습니다. 읽지 못한 파일은 {AppPaths.Roaming}에 settings.json.broken-…으로 남겨 두었습니다.", kind: NoticeKind.Problem);
            if (!_settings.FirstRunDone || Environment.GetCommandLineArgs().Contains("--guide")) OpenGuide();   // --guide (dev): as at a first start
            WireData();
            StartUpdates();
        }
    }
}
