using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>상태 카드 over the game (auto-fit.plan.md, phase 5): after a fit, a size newly ✗ and a switch, outside fights.</summary>
    sealed partial class AppSession
    {
        static readonly TimeSpan StatusEvery = TimeSpan.FromSeconds(0.5);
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
        }

        bool CardOn => _settings.StatusCard && !GameWindow.TestMode;

        /// <summary>A fit of the game, asked or not; false when the card won't tell it now (off, 시작하기 open and ticking it itself, the
        /// game not seen or a fight running): the tray notice tells it then, not a card minutes later.</summary>
        bool CardFitted()
        {
            if (!CardOn || _guide is not null || !_app.GameSeen || !MayShowCard(Clock.Now())) return false;
            _cardState = StatusCard.Fitted(_cardState);
            StepStatus();
            return true;
        }

        /// <summary>Each snapshot, and twice a second while something waits to be told or is shown.</summary>
        void StepStatus()
        {
            if (_app._quitting) return;
            var now = Clock.Now();
            var marks = CardOn && _guide is null ? _latest?.Sizes : null;
            _cardState = StatusCard.Seen(_cardState, marks);
            bool calm = MayShowCard(now), was = _cardState.Shown;
            _cardState = StatusCard.Step(_cardState, CardOn && _guide is null && _app.GameSeen && calm, now);
            if (_cardState.Shown)
            {
                _card ??= new StatusCardWindow(_settings);
                var view = GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea();
                _card.Show(StatusCard.Title(_cardState), StatusCard.Rows(FitList.FitText(_settings, _engine.GameAreaKey, testMode: false), marks), view, GuideReads(view));
            }
            else if (was) _card?.Hide(atOnce: !calm || !_app.GameSeen);
            _statusTimer.IsEnabled = _cardState.Busy;
        }

        bool MayShowCard(TimeSpan now) => _latest is { } s && FightGate.MayShowCard(s.Meter?.Clock ?? FightClockState.None, s.Presence, now);
    }
}
