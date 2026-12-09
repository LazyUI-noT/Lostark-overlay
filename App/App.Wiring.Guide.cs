using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>시작하기 over the game (auto-fit.plan.md, phase 4): opened at the first start, from the tray and from 인게임 설정.</summary>
    sealed partial class AppSession
    {
        static readonly TimeSpan GuideEvery = TimeSpan.FromSeconds(1), GuideDoneFor = TimeSpan.FromSeconds(6);
        readonly DispatcherTimer _guideTimer = new() { Interval = GuideEvery };
        SetupGuideWindow? _guide;
        bool _gameUp, _guideFirst;
        bool _guideWasFinished;   // all done already when it opened: it stays until ✕
        TimeSpan? _guideFinishedAt;

        void WireGuide()
        {
            _guideTimer.Tick += (_, _) => StepGuide();
            _app._notesVisibility = () => { StepGuide(); if (_cardState.Busy) StepStatus(); };
            _engine.GameRunningChanged += running => _app.Dispatcher.BeginInvoke(() => { _gameUp = running; StepGuide(); });
            _app._settingsWindow.GuideRequested += OpenGuide;
            _app._tray.ToggleGuide += () => { if (_guide is null) OpenGuide(); else CloseGuide(); };
        }

        void OpenGuide()
        {
            if (_guide is not null) return;
            if (GameWindow.TestMode)   // not the game: nothing to tick, and its steps aren't to be written
            {
                _app.Tell(NoticeTopic.App, "테스트 모드 중: 튜토리얼은 테스트 모드를 끄면 열 수 있습니다.");
                return;
            }
            if (SetupGuide.Finished(SetupGuide.Rows(GuideFacts(), _settings.GuideDone)))   // opened again after it was done: what was skipped shows again
            {
                _settings.GuideDone.Clear();
                Save(now: false);
            }
            _guideFirst = !_settings.FirstRunDone;
            _guideWasFinished = SetupGuide.Finished(SetupGuide.Rows(GuideFacts(), _settings.GuideDone));
            _guideFinishedAt = null;
            _guide = new SetupGuideWindow(_settings);
            _guide.Chosen += GuideAct;
            _guide.CloseRequested += CloseGuide;
            _app._tray.SetGuide(true);
            StepGuide();
            _guideTimer.Start();
        }

        /// <summary>✕, the tray or all steps done. A first run's guide closed lets the overlays show, fitted or not.</summary>
        void CloseGuide()
        {
            if (_guide is not { } guide) return;
            _guide = null;
            _guideTimer.Stop();
            guide.Close();
            _app._tray.SetGuide(false);
            FirstRunOver();
            if (_guideFirst) _app.Tell(NoticeTopic.App, FirstRun.ClosingNotice(FitList.HasFit(_settings, _engine.GameAreaKey, GameWindow.TestMode)));
        }

        /// <summary>The first fit, or the guide closed: the overlays and the no-fit notice are no longer held back.</summary>
        void FirstRunOver()
        {
            if (_settings.FirstRunDone) return;
            _settings.FirstRunDone = true;
            Save(now: true);
            _app.UpdateVisibility();
        }

        void GuideAct(GuideAction action, GuideStep step)
        {
            switch (action)
            {
                case GuideAction.AutoFit: Refit(); break;
                case GuideAction.OpenApi: _app._settingsWindow.OpenAt(SettingsWindow.AreaApi, SettingsWindow.AreaApi); break;
                case GuideAction.OpenSizes: _app._settingsWindow.OpenAt(SettingsWindow.AreaFit, SettingsWindow.SecFit); break;
                case GuideAction.Skip when GameWindow.TestMode: break;
                case GuideAction.Skip:
                    if (_settings.GuideDone.Add(SetupGuide.SkipKey(step))) Save(now: false);
                    StepGuide();
                    break;
            }
        }

        /// <summary>The guide as things are now, each second while it is open and whenever the overlays' visibility changes.</summary>
        void StepGuide()
        {
            if (_guide is not { } guide || _app._quitting) return;
            var facts = GuideFacts();
            if (!GameWindow.TestMode && SetupGuide.Keep(_settings.GuideDone, facts)) Save(now: false);   // a video's sizes are not the game's
            var rows = SetupGuide.Rows(facts, _settings.GuideDone);
            guide.Set(rows);
            var view = GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea();
            IReadOnlyCollection<PixelRect> taken = _app._ownForeground && _app._settingsWindow.ScreenRect() is { } own ? [.. GuideReads(view), own] : GuideReads(view);   // not over 설정
            guide.Update(view, taken, SetupGuide.Shown(_gameUp, _app.GameSeen, _app._ownForeground, GameWindow.TestMode));
            if (!SetupGuide.Finished(rows) || _guideWasFinished) { _guideFinishedAt = null; return; }
            _guideFinishedAt ??= Clock.Now();
            if (Clock.Now() - _guideFinishedAt >= GuideDoneFor) CloseGuide();
        }

        GuideFacts GuideFacts() => new(
            GameRunning: _gameUp,
            Fit: FitList.FitText(_settings, _engine.GameAreaKey, GameWindow.TestMode),
            Character: _characters.ActiveClass is null ? null : _settings.ActiveCharacter,
            ClassMismatch: _characters.ClassMismatch,
            KeySaved: CredentialVault.Saved,
            KeyStatus: _api.Last?.Status ?? (_settings.CombatPower.Count > 0 ? ApiStatus.정상 : null),   // an earlier run's lookup worked
            Sizes: GameWindow.TestMode ? null : _latest?.Sizes);

        /// <summary>What the game and the reads need seen: the readers' areas, and before a fit the bar, the channel box and the 전분's usual spot.</summary>
        IReadOnlyCollection<PixelRect> GuideReads(PixelRect view)
        {
            var vp = new Viewport(view.X, view.Y, view.Width, view.Height);
            return [.. _latest?.DetectAreas.Values ?? [], FitSolver.Band(vp), Geometry.ChannelCorner(vp), Geometry.UsualPanel(vp)];
        }

        static PixelRect PrimaryWorkArea() => System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea is { } r ? new(r.X, r.Y, r.Width, r.Height) : new(0, 0, 1920, 1040);
    }
}
