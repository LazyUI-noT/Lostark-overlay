using System.Diagnostics;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>세팅 정보 over the game (settings-card.plan.md, was 상태 카드 of auto-fit.plan.md phase 5): after a fit, a size newly ✗ and
    /// a switch, outside fights, and when asked; it gives way to the 전분 (<see cref="SettingsCard.Yields"/>).</summary>
    sealed partial class AppSession
    {
        static readonly TimeSpan StatusEvery = TimeSpan.FromSeconds(0.5);
        /// <summary>The 전분 found this recently counts as on screen: the card gives way to it.</summary>
        readonly DispatcherTimer _statusTimer = new() { Interval = StatusEvery };
        StatusCardWindow? _card;
        CardState _cardState = new();

        void WireStatus()
        {
            _statusTimer.Tick += (_, _) => StepStatus();
            _app._tray.StatusCardToggled += on =>
            {
                _settings.StatusCard = on;
                OnSettingsChanged();
                StepStatus();
            };
            _app._tray.ShowSettingsCard += AskSettingsCard;
            // 정보 캔버스 draws the card as it would show now (user, 2026-12-06)
            _app._settingsWindow.CardNow = () => CardView(_latest?.Sizes, GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea(), Clock.Now());
            _app._settingsWindow.ShowAppCard = AskSettingsCard;   // 설정 → 앱 설정 오버레이 → 지금 보기
            _engine.LoadingStarted += () => _app.Dispatcher.BeginInvoke(() =>
            {
                if (!CardOn || _guide is not null) return;
                if (!StatusCard.Wants(_settings, CardCause.Loading, AllSeenNow())) return;   // 언제 보일지 (user, 2026-12-06)
                _cardState = StatusCard.LoadingStarted(_cardState);
                StepStatus();
            });
            _engine.LoadingEnded += () => _app.Dispatcher.BeginInvoke(() => { _cardState = StatusCard.LoadingOver(_cardState); StepStatus(); });
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.SettingsCard)) _app.Dispatcher.BeginInvoke(AskSettingsCard); };
        }

        bool CardOn => _settings.StatusCard && !GameWindow.TestMode;

        /// <summary>The app's own windows are in the frames it reads: 방송·캡처에서 숨김 off and the source is Desktop Duplication
        /// (Windows 10, or WGC refused), which sees whatever is on top.</summary>
        bool ReadsSeeOverlays => !_settings.Overlay.ExcludeFromCapture && !_engine.CapturesWindowAlone;

        /// <summary>Every read is ✓ and no size is ✗ now (<see cref="SettingsCard.AllSeen"/>).</summary>
        bool AllSeenNow() => SettingsCard.AllSeen(CardView(_latest?.Sizes, GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea(), Clock.Now()));

        /// <summary>A fit of the game, asked or not; false when the card won't tell it now (off, 시작하기 open and ticking it itself, the
        /// game not seen or a fight running): the tray notice tells it then, not a card minutes later.</summary>
        bool CardFitted()
        {
            if (!CardOn || _guide is not null || !_app.InfoOverlaysMayShow || !MayShowCard(Clock.Now()) || !_settings.CardOnFit) return false;
            if (!StatusCard.Wants(_settings, CardCause.Fit, AllSeenNow())) return true;   // everything read: nothing to tell, no tray notice either
            _cardState = StatusCard.Fitted(_cardState);
            StepStatus();
            return true;
        }

        /// <summary>세팅 정보 보기 (tray or hotkey): shown now whatever the automatic switch says, or dropped with a tray notice.</summary>
        void AskSettingsCard()
        {
            if (_settings.Overlay.Mode() == OverlayShow.끄기)
            {
                _app.Tell(NoticeTopic.App, "앱 설정 오버레이: 오버레이 표시가 끄기여서 보여 주지 않습니다.");
                return;
            }
            if (!GameWindow.TestMode && _guide is null && !_app.InfoOverlaysMayShow && _latest is not null && CardCalm(Clock.Now()))
            {
                _cardState = StatusCard.AskedAway(_cardState, Clock.Now());   // the tray click took the game out of the front: shown on return
                StepStatus();
                return;
            }
            bool may = !GameWindow.TestMode && _guide is null && _app.InfoOverlaysMayShow && CardCalm(Clock.Now());
            _cardState = StatusCard.Asked(_cardState, may);
            if (!may)
            {
                _app.Tell(NoticeTopic.App, GameWindow.TestMode ? "앱 설정 오버레이: 테스트 모드에서는 보여 주지 않습니다."
                    : _guide is not null ? "앱 설정 오버레이: 시작하기가 열려 있는 동안에는 보여 주지 않습니다."
                    : !_app.InfoOverlaysMayShow || _latest is null ? "앱 설정 오버레이: 게임 화면이 보일 때 다시 누르세요."
                    : !MayShowCard(Clock.Now()) ? "앱 설정 오버레이: 전투 중에는 보여 주지 않습니다." : "앱 설정 오버레이: 전분이 보이는 동안에는 보여 주지 않습니다.");
                return;
            }
            StepStatus();
        }

        /// <summary>Each snapshot, and twice a second while something waits to be told or is shown.</summary>
        void StepStatus()
        {
            if (_app._quitting) return;
            var now = Clock.Now();
            bool asked = _cardState.Due == CardCause.Asked || _cardState.Now == CardCause.Asked;
            var marks = (CardOn || asked) && _guide is null ? _latest?.Sizes : null;
            _cardState = StatusCard.Seen(_cardState, CardOn && _settings.CardOnWrong && _guide is null ? marks : null);
            bool calm = CardCalm(now), was = _card?.Shown ?? false;   // the window, not the state: a loading screen's end clears the state before this runs
            bool screen = _app.InfoOverlaysMayShow;   // 오버레이 표시's rule (끄기 · 자동 · 항상 표시)
            _cardState = StatusCard.Step(_cardState, (CardOn || asked) && !GameWindow.TestMode && _guide is null && screen && calm, now,
                TimeSpan.FromSeconds(_settings.CardSeconds));   // 보이는 시간 (user, 2026-12-06)
            if (_cardState.Shown != was) Trace.WriteLine(_cardState.Shown ? $"[card] shown: {_cardState.Now}" : $"[card] hidden (calm {calm}, game {_app.GameSeen}, screen {screen})");
            if (_cardState.Shown)
            {
                _card ??= new StatusCardWindow(_settings);
                var view = GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea();
                _card.Show(CardView(marks, view, now), view, _latest?.DetectAreas.GetValueOrDefault("g-jeonbun") is { Width: > 0 } panel ? panel : null, ReadsSeeOverlays);
            }
            else if (was) _card?.Hide(atOnce: !calm || !screen);
            _statusTimer.IsEnabled = _cardState.Busy;
        }

        CardView CardView(SizeMarks? marks, PixelRect view, TimeSpan now)
        {
            var board = _latest?.Detect ?? DetectBoard.Empty;
            var vp = _engine.FittedView() ?? new Viewport(view.X, view.Y, view.Width, view.Height);
            int bossSize = _settings.Debuffs.BossIconSize;
            var facts = new CardFacts(_characters.Gauge is not null, _settings.Judgment.On(_settings.ActiveCharacter),
                board.ContainsKey("partypanel"), Amsu.Timed(vp, bossSize), BrandWatch.Timed(vp, bossSize));
            return new CardView(SettingsCard.Who(_settings, _homework.Current), StatusCard.Title(_cardState),
                StatusCard.Rows(FitList.FitText(_settings, _engine.GameAreaKey, testMode: false), marks), SettingsCard.Reads(_settings, board, marks, facts, now,
                CardMemory.Seen(_settings.CardSeen, _engine.GameAreaKey, CardStamp(marks))));
        }

        /// <summary>The fit and sizes the card's remembered reads hold for.</summary>
        string? CardStamp(SizeMarks? marks) =>
            CardMemory.Stamp(_engine.GameAreaKey is { } k ? _settings.Fits.GetValueOrDefault(k) : null, marks);

        bool MayShowCard(TimeSpan now) => _latest is { } s && FightGate.MayShowCard(s.Meter?.Clock ?? FightClockState.None, s.Presence, now);

        /// <summary>No fight runs and the 전분 isn't on screen (the card sits on its spot and gives way to it).</summary>
        bool CardCalm(TimeSpan now)
        {
            bool may = MayShowCard(now);
            bool jeonbun = _latest?.Detect.GetValueOrDefault("g-jeonbun")?.LastFound is { } at && now - at <= SettingsCard.JeonbunShownFor;
            bool boss = _latest?.Detect.GetValueOrDefault("boss")?.LastFound is { } b && now - b <= SettingsCard.JeonbunShownFor;
            return may && !SettingsCard.Yields(jeonbun, boss, !may, _settings.Meter.On);
        }
    }
}
