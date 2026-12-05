using System.IO;
using System.Windows;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>스킬창 맞추기, 직업각인 읽기, 화면 캡처 and 스킬 등록: what the user asks the engine to read once.</summary>
    sealed partial class AppSession
    {
        int _capturing;   // one at a time: the engine holds a single screenshot request, shared with 화면 캡처
        DispatcherTimer? _skillsWait;
        (ClassInfo Class, string Sub)? _skillsInto;   // whose pool the capture goes to: 설정's 편집할 직업각인, else the played one

        void WireScreenshot()
        {
            // 게임 화면 찍기 (설정's canvas): 설정 and the overlays (unless kept out of capture) step aside for the picture.
            _engine.ScreenshotCaptured += (token, img, area) => ((TaskCompletionSource<(Image?, PixelRect)>)token).TrySetResult((img, area));
            _app._takeShot = TakeShot;
        }

        async Task<(Image?, PixelRect)> TakeShot()
        {
            bool hide = !_settings.Overlay.ExcludeFromCapture, settingsShown = _app._settingsWindow.IsVisible;
            if (settingsShown) _app._settingsWindow.Hide();
            if (hide) foreach (var w in _app.Others.Append(_app._overlay)) w.Visibility = Visibility.Hidden;
            try
            {
                await Task.Delay(ShotSettle);   // until they are off the screen
                // Continuations run here (the UI thread), not on the engine thread that answers.
                var answer = new TaskCompletionSource<(Image?, PixelRect)>(TaskCreationOptions.RunContinuationsAsynchronously);
                _engine.RequestScreenshot(answer);
                return await answer.Task.WaitAsync(ShotTimeout);
            }
            catch (TimeoutException) { return (null, default); }
            finally
            {
                if (settingsShown) _app._settingsWindow.Show();
                _app.UpdateVisibility();
            }
        }

        // UI → settings / engine.
        // 스킬창 다시 맞추기 (tray, 설정, hotkey): fit again, since the 아덴 keys may have moved, then detect the character, even
        // when the fit fails. A fit needs the game in front: from the tray or 설정 the taskbar covers the skill bar (Engine.FitNow waits).
        // With a 수동 조정 applied to this game area it asks first: drop it and fit (자동), or keep it and only detect the class.
        void Refit()
        {
            _characters.ForgetRequests();   // a 직업각인 read asked for earlier and never captured isn't this refit's
            if (_engine.GameAreaKey is { } key && _settings.AdjustActive(key))
            {
                if (MessageBox.Show("수동 조정을 버리고 스킬창을 다시 맞출까요?\n\n아니요: 수동 조정은 그대로 두고 클래스와 직업각인만 다시 확인합니다.",
                        "GaugeOverlay", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    FrontForRead(_engine);
                    _engine.RequestDetect();
                    return;
                }
                _settings.DiscardAdjust(key);
                Configure();
                Save(now: true);
                _app._settingsWindow.Reload();
            }
            FrontForRead(_engine); _engine.RequestFit(); _engine.RequestDetect();
        }

        void WireRefit()
        {
            _app._settingsWindow.RefitRequested += Refit;
            _app._settingsWindow.RevertFitRequested += () => { FrontForRead(_engine); _engine.RevertTestFit(); };   // recalibrated off the video in front
            _app.WireAdjust(_engine, _settings, Configure, () => Save(now: true));
            _app.PlayingClass(GameWindow.TestMode ? null : _characters.Active?.Class);
            _app.WireSkills(_engine);   // the fight's skill map (App.Skills)
            _app._overlay.LayoutCommitted += () => { Save(now: true); _app._settingsWindow.Reload(); };   // 숫자 크기 range follows the box size
            foreach (var w in _app.Others) w.LayoutCommitted += () => Save(now: true);
            _app._settingsWindow.DiagnosticsShownChanged += Configure;   // the table's rows are sent only while it is on screen
            _app._settingsWindow.IsVisibleChanged += (_, _) => Configure();
            _app._tray.Refit += Refit;
        }

        // 직업각인 다시 읽기 (tray, 설정, hotkey): the 초각스 is read again past the history (CharacterService.RedetectSubclass).
        void RedetectSubclass()
        {
            if (_characters.RedetectSubclass() is { } why) { _app._tray.Notify(why, kind: NoticeKind.Problem); return; }
            FrontForRead(_engine);
            _engine.RequestSubclass();
            _app._tray.Notify("직업각인을 다시 읽습니다. 게임에서 초각스가 준비되면 읽습니다.");
        }

        void WireSubclass()
        {
            _app._tray.DetectSubclass += RedetectSubclass;
            _app._settingsWindow.SubclassRedetectRequested += RedetectSubclass;
            // 직업각인 등록 (설정 → 직업 인식): the next ready 초각스 is saved as the 직업각인's icon (CharacterService.RegisterSubclass).
            _app._settingsWindow.SubclassRegisterRequested += () =>
            {
                if (_characters.RegisterSubclass() is { } why) { _app._tray.Notify(why, kind: NoticeKind.Problem); return; }
                FrontForRead(_engine);
                _engine.RequestSubclass();
                _app._tray.Notify("초각스가 준비되면 그 아이콘을 지금 직업각인으로 등록합니다.");
            };
        }

        void WireHotkeys()
        {
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.DetectSubclass)) _app.Dispatcher.BeginInvoke(RedetectSubclass); };
            _app._tray.RereadIcons += RereadIcons;
            _app._settingsWindow.IconRereadRequested += RereadIcons;
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.RereadIcons)) _app.Dispatcher.BeginInvoke(RereadIcons); };
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.CaptureNow)) _app.Dispatcher.BeginInvoke(CaptureNow); };
        }

        // 즉시 화면 캡처: the game window at once into 새 캡처, no countdown and no window; the PNG is encoded and written off the UI thread.
        async void CaptureNow()
        {
            if (_app._settingsWindow.IsTaking || Interlocked.CompareExchange(ref _capturing, 1, 0) != 0) return;
            if (GameWindow.Find() == 0) { _app._tray.Notify("즉시 화면 캡처 못 함: 로스트아크 실행 중에만 찍을 수 있습니다.", kind: NoticeKind.Problem); return; }
            try
            {
                var answer = new TaskCompletionSource<(Image?, PixelRect)>(TaskCreationOptions.RunContinuationsAsynchronously);
                _engine.RequestScreenshot(answer);
                var (picture, area) = await answer.Task.WaitAsync(ShotTimeout);
                if (picture is null) { _app._tray.Notify("즉시 화면 캡처 못 함: 게임 창이 보이는 상태에서 다시 누르세요.", kind: NoticeKind.Problem); return; }
                await Task.Run(() => _app._newShots.Add(Png.Encode(picture), area));
                _app._tray.Notify("즉시 화면 캡처: 새 캡처에 담았습니다.");
            }
            catch (TimeoutException) { _app._tray.Notify("즉시 화면 캡처 못 함: 게임 창이 보이는 상태에서 다시 누르세요.", kind: NoticeKind.Problem); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _app._tray.Notify("즉시 화면 캡처 못 함: 저장할 수 없습니다.", kind: NoticeKind.Problem); }
            finally { Volatile.Write(ref _capturing, 0); }
        }

        // 스킬 등록 (설정 and the tray): the ready 일반 slots of the next frame the bar is on screen; nothing within 3 s is no bar.
        void SkillsResult(string text) { _engine.CancelSkills(); _skillsWait?.Stop(); _skillsWait = null; _app._settingsWindow.SetSkillsResult(text); _app._tray.Notify(text); }

        void SubmitSkills((ClassInfo Class, string Sub)? into)
        {
            if (CharacterService.SkillsBlockedFor(into) is { } why) { SkillsResult(why); return; }
            _skillsInto = into;
            _skillsWait?.Stop();
            _skillsWait = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Normal,
                (_, _) => SkillsResult("스킬창이 보이지 않습니다. 게임 화면에 스킬창이 보일 때 다시 누르세요."), _app.Dispatcher);
            FrontForRead(_engine);
            _engine.RequestSkills();
        }

        void WireSkillCapture()
        {
            _engine.SkillsCaptured += ready => _app.Dispatcher.BeginInvoke(() => { if (_skillsWait is not null) SkillsResult(_characters.SubmitSkills(ready, _skillsInto)); });
            _app._settingsWindow.SkillsSubmitRequested += into => SubmitSkills(into ?? _characters.ActiveSkillTarget);
            _app._tray.SubmitSkills += () => SubmitSkills(_characters.ActiveSkillTarget);
            _app._settingsWindow.SkillsClearRequested += into => SkillsResult(_characters.ClearSkills(into));
        }
    }
}
