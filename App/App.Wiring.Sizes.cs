using System.Windows;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>자동 맞춤's size switch and the 적용 popup (auto-fit.plan.md, phase 6): a game size read 10 times at another value changes
    /// outside a fight (HUD 크기 by a quiet refit on the channel box's gold arrow), or 설정 asks once (<see cref="ApplyOffer"/>, Core).</summary>
    sealed partial class AppSession
    {
        readonly HashSet<GameSize> _sizeSwitched = [];
        readonly HashSet<string> _sizeAsked = [];
        bool _offerOpen;
        /// <summary>Quiet HUD refits asked this session and when (<see cref="ApplyOffer.HudNext"/>); the one asked for, once it fits,
        /// marks HUD switched (<see cref="_hudPending"/>, so a later fit of another cause doesn't).</summary>
        int _hudTries;
        TimeSpan? _hudTriedAt;
        bool _hudPending;
        /// <summary>A 예 given after a fight began: applied once the fight is over, not asked again.</summary>
        SizeOffer? _sizeYes;

        /// <summary>Each snapshot, after the marks reach 설정. 테스트 모드 changes and saves nothing.</summary>
        void StepSizes()
        {
            if (GameWindow.TestMode || _offerOpen || _latest is not { Sizes: { } marks } s) return;
            var now = Clock.Now();
            var terms = Terms(s, now);
            if (_sizeYes is { } yes)
            {
                if (yes.Size == GameSize.Hud ? terms.MayHud : terms.MaySize) { _sizeYes = null; SwitchSize(yes, asked: true); }
                return;
            }
            var (change, popup) = ApplyOffer.Next(marks, terms, _sizeSwitched, _settings.SizeRefused, _sizeAsked);
            if (change is { Size: GameSize.Hud })
            {
                // A quiet refit may not happen (game behind, no solve): a try waits its 30 s, a few are made, then it is only offered.
                switch (ApplyOffer.HudNext(_hudTries, _hudTriedAt, now))
                {
                    case HudStep.Wait: return;
                    case HudStep.GiveUp: _hudPending = false; _sizeSwitched.Add(GameSize.Hud); return;
                }
                (_hudTries, _hudTriedAt, _hudPending) = (_hudTries + 1, now, true);
                _engine.RequestHudRefit(s.DetectView);   // AutoFitted saves it and shows the card
            }
            else if (change is not null)
            {
                // Once a session each: the marks still show the old value until the engine takes the new one, so it is never asked after.
                _sizeSwitched.Add(change.Size);
                _sizeAsked.Add(change.Key);
                SwitchSize(change, asked: false);
            }
            else if (popup is not null)
            {
                _offerOpen = true;
                _app.Dispatcher.BeginInvoke(() => AskSize(popup));   // not inside the snapshot's own call
            }
        }

        void AskSize(SizeOffer offer)
        {
            try
            {
                if (_app._quitting || _app._settingsWindow.ScreenRect() is null) return;   // closed meanwhile: asked when it shows again
                _sizeAsked.Add(offer.Key);
                var answer = MessageBox.Show(_app._settingsWindow, ApplyOffer.Question(offer), FitList.AutoFit, MessageBoxButton.YesNo);
                if (answer != MessageBoxResult.Yes) { _settings.SizeRefused.Add(offer.Key); Save(now: true); return; }
                // The popup may have stayed open into a fight: sizes change outside fights only, so the 예 waits for the fight to end.
                var t = _latest is { } s ? Terms(s, Clock.Now()) : null;
                if (t is not null && (offer.Size == GameSize.Hud ? t.MayHud : t.MaySize)) SwitchSize(offer, asked: true);
                else
                {
                    _sizeYes = offer;
                    _app.Tell(NoticeTopic.Sizes, "전투 중: 전투가 끝나면 바꿉니다.", NoticeKind.Guide);
                }
            }
            finally { _offerOpen = false; }
        }

        OfferTerms Terms(Snapshot s, TimeSpan now)
        {
            var clock = s.Meter?.Clock ?? FightClockState.None;
            return new(_settings.AutoFit, _settings.AutoFit && _settings.ManualHud is null && !_settings.UseAdjusts, _settings.FineSizes,
                FightGate.MayApplySize(clock, s.Presence, now), FightGate.MayApplyHud(s.Presence, now), _app._settingsWindow.ScreenRect() is not null);
        }

        /// <summary>The quiet HUD refit asked for found the bar: HUD 크기 counts as switched this session.</summary>
        void HudRefitted()
        {
            if (!_hudPending) return;
            _hudPending = false;
            _sizeSwitched.Add(GameSize.Hud);
        }

        /// <param name="asked">From the popup: HUD 크기 then takes the value as 직접 입력 has it, and the fit is an asked one.</param>
        void SwitchSize(SizeOffer offer, bool asked)
        {
            System.Diagnostics.Trace.WriteLine($"[sizes] {offer.Size} -> {offer.Value} ({(asked ? "적용" : "자동 맞춤")})");
            if (offer.Size == GameSize.Hud)
            {
                if (_settings.ManualHud is not null) _settings.ManualHud = offer.Value;
                _settings.UseAdjusts = false;   // 수동 조정 was the fit's: the game is fitted anew at the HUD it shows
                OnSettingsChanged();
                FrontForRead(_engine);
                _engine.RequestFit();
                _app._settingsWindow.Reload();
                return;
            }
            if (offer.Size == GameSize.Buff) _settings.Buffs.Size = offer.Value;
            else _settings.Debuffs.BossIconSize = offer.Value;
            Configure();
            Save(now: true);
            _app._settingsWindow.Reload();
            if (asked) return;
            if (CardOn && _settings.CardOnWrong && _guide is null) { _cardState = StatusCard.Switched(_cardState, offer); StepStatus(); }
            else _app.Tell(NoticeTopic.Sizes, StatusCard.Title(new CardState(Now: CardCause.Switched, Change: offer)), NoticeKind.Guide);
        }
    }
}
