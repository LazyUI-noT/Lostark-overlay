using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>테스트 모드: which window is read, and the tray and hotkey that switch it.</summary>
    sealed partial class AppSession
    {
        IntPtr _closedTold;

        // 테스트 모드 (tray or hotkey): a window (a video of the game) is watched instead of LOSTARK: the one picked from the tray's
        // list, or (picked zero: the hotkey, 맨 앞 창 따라가기) whichever was last in front.
        void SetTest(bool on, IntPtr picked, string? notice = null)
        {
            if (on && !GameWindow.TestMode) EnterTestSettings();
            else if (!on && GameWindow.TestMode) LeaveTestSettings();
            GameWindow.Picked = on ? picked : 0;
            GameWindow.TestMode = on;
            if (on && picked != 0 && _settings.Screens.ReadBehind) GameWindow.Restore(picked);   // read as it is: the user keeps working
            else if (on && picked != 0) GameWindow.Show(picked);   // the overlay and the fit need it in front
            if (on && picked != 0) _engine.RequestTestRefind(picked);   // a video's own sizes, not the last one's (user, 2026-12-05)
            _foreground.Recheck();
            _app.ApplyDisplay();   // after the mode and pick: "the game's display" is the picked window's now
            if (on) _engine.RequestDetect();   // the video's character
            _app._tray.SetTestMode(on, GameWindow.Picked);
            _app.Tell(NoticeTopic.App, notice ?? (!on ? "테스트 모드 꺼짐: 로스트아크 창을 다시 찾습니다."
                : picked != 0 ? "테스트 모드 켜짐: 고른 창을 게임 화면처럼 읽습니다. 저장된 세팅에 영향을 주지 않습니다."
                : "테스트 모드 켜짐: 맨 앞 창을 게임 화면처럼 읽습니다. 저장된 세팅에 영향을 주지 않습니다."));
        }

        void ToggleTestMode()
        {
            var (on, window) = TestModeSwitch.ByTray(GameWindow.TestMode, GameWindow.Picked, _settings.Screens.ReadBehind, () => GameWindow.Front);
            SetTest(on, window);
        }

        void WireTestMode()
        {
            _app._tray.ToggleTestMode += ToggleTestMode;
            _app._tray.TestWindowPicked += hwnd =>
            {
                if (GameWindow.Exists(hwnd)) SetTest(true, hwnd);
                else _app.Tell(NoticeTopic.App, "테스트 모드: 고른 창이 이미 닫혔습니다. 트레이 → 동영상 (테스트 모드)에서 다른 창을 고르세요.", kind: NoticeKind.Problem);
            };
            _app._tray.TestOff += () => SetTest(false, 0);
            _app._settingsWindow.TestOffRequested += () => SetTest(false, 0);
            if (Environment.GetEnvironmentVariable("GAUGE_TEST_PROCESS") is { Length: > 0 } testProcess)   // dev: 테스트 모드 follows that process, no keys (replay.ps1 -Background)
            {
                // dev: with GAUGE_TEST_TITLE only the player window of that title (parallel-replays.plan.md: one player per copy)
                var testTitle = Environment.GetEnvironmentVariable("GAUGE_TEST_TITLE") is { Length: > 0 } t ? t : null;
                var watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                watch.Tick += (_, _) =>
                {
                    var hwnd = GameWindow.MainWindowOf(testProcess, testTitle);
                    if (hwnd != 0 && (!GameWindow.TestMode || GameWindow.Picked != hwnd)) SetTest(true, hwnd);
                };
                watch.Start();
            }
            if (Environment.GetEnvironmentVariable("GAUGE_REINFORCED") is "0") GameWindow.Reinforced = false;   // dev: a replay of the game's own reads
            _app._tray.TestMenuOpening += () => _app._tray.SetTestWindows(GameWindow.Choices(), GameWindow.TestMode, GameWindow.Picked);
            _app._hotkeys.Pressed += action =>
            {
                if (action != nameof(HotkeySettings.TestMode)) return;
                var (on, window) = TestModeSwitch.ByHotkey(GameWindow.TestMode, _settings.Screens.ReadBehind, () => GameWindow.Front);
                SetTest(on, window);
            };
            // The picked window closed: 테스트 모드 stays on, nothing read until another is picked (user, 2026-11-05: it never turns
            // itself off). Told once: the engine raises this each step, and the user may have picked another window meanwhile.
            _engine.PickedWindowClosed += hwnd => _app.Dispatcher.BeginInvoke(() =>
            {
                if (_closedTold == hwnd || !GameWindow.TestMode || GameWindow.Picked != hwnd || GameWindow.Exists(hwnd)) return;
                _closedTold = hwnd;
                _app.Tell(NoticeTopic.App, "테스트 모드: 고른 창이 닫혔습니다. 트레이 → 동영상 (테스트 모드)에서 다른 창을 고르거나 테스트 모드를 끄세요.", kind: NoticeKind.Problem);
            });
        }
    }
}
