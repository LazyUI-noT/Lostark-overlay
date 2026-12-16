using System.Diagnostics;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>AppSession: shows a notice on 알림 오버레이 (true) or not (false: off or not picked).</summary>
    internal Func<NoticeTopic, string, bool, string?, bool>? NoticePost;

    /// <summary>Notices told before AppSession wired the overlay (a hotkey not registered, an error at startup), told once it is.</summary>
    readonly List<(NoticeTopic Topic, string Text, NoticeKind Kind, string? Key)> _earlyNotices = [];

    /// <summary>A notice (notice-overlay.plan.md): on 알림 오버레이 when it is on and the notice is picked; the app has no Windows 알림
    /// (user, 2026-12-07), so else it is only logged.</summary>
    internal void Tell(NoticeTopic topic, string text, NoticeKind kind = NoticeKind.Guide, string? key = null)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Tell(topic, text, kind, key)); return; }   // the feed and its window are the UI thread's
        Trace.WriteLine($"[notice] {topic} {kind}: {text}");
        if (NoticePost is null) { if (_earlyNotices.Count < 20) _earlyNotices.Add((topic, text, kind, key)); return; }
        NoticePost(topic, text, kind == NoticeKind.Problem, key);
    }

    /// <summary>알림 오버레이's queue, its window, and the notices new with it: 레이드 입장, 관문 인식, 숙제 완료, 게임 설정 값 다름.</summary>
    sealed partial class AppSession
    {
        readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(0.25) };
        NoticeFeed _feed = NoticeFeed.Empty;
        NoticeWindow? _noticeWindow;
        SizeMarks? _noticeMarks;
        readonly HashSet<string> _sizesTold = [];   // "Buff:110": a mismatch told once a session, as the card does
        bool _dungeonTold;
        GateNotice _gateNotice = GateNotice.Empty;

        void WireNotices()
        {
            _noticeTimer.Tick += (_, _) => StepNotices();
            _app.NoticePost = Post;
            foreach (var (topic, text, kind, key) in _app._earlyNotices) Post(topic, text, kind == NoticeKind.Problem, key);
            _app._earlyNotices.Clear();
            _gateNotice = _gateNotice.ObserveCharacter(_settings.ActiveCharacter, _homework.Current);
            _engine.RaidRecognised += id => _app.Dispatcher.BeginInvoke(() =>
            {
                if (GameWindow.TestMode) return;
                (_gateNotice, bool notify) = _gateNotice.ObserveGate(id);
                if (notify && RaidData.Find(_raidGates, id) is { } g) _app.Tell(NoticeTopic.Gate, $"관문 인식: {g.Raid} {g.Gate}");
            });
            _engine.InDungeonChanged += inside => _app.Dispatcher.BeginInvoke(() =>
            {
                if (!inside) _gateNotice = _gateNotice.LeftDungeon();
            });
            _homework.Updated += () => _gateNotice = _gateNotice.ObserveCharacter(_settings.ActiveCharacter, _homework.Current);
            _homework.Cleared += clear =>
            {
                string raid = _homework.Raids.FirstOrDefault(r => r.Id == clear.Raid)?.Name ?? clear.Raid;
                _app.Tell(NoticeTopic.HomeworkDone, $"숙제 완료: {clear.Character} · {raid} {clear.Difficulty}" + (clear.Unsure ? " (확인 필요)" : ""));
            };
            _app._settingsWindow.ShowNoticeSample = () =>
            {
                // Shown also with the overlay off: it is what 지금 보기 asks for.
                _feed = _feed.Post(NoticeTopic.Profile, "알림 오버레이 예시: 고른 알림이 이렇게 보입니다.", false, "sample", Clock.Now(), inFight: false, _settings.Notices);
                StepNotices();
            };
            _app._tray.NoticesToggled += on =>
            {
                _settings.Notices.On = on;
                OnSettingsChanged();
                _app._settingsWindow.Reload();
            };
        }

        bool Post(NoticeTopic topic, string text, bool problem, string? key)
        {
            if (!_settings.Notices.Wants(topic)) return false;
            bool fight = InFightNow();
            _feed = _feed.Post(topic, text, problem, key, Clock.Now(), fight, _settings.Notices);
            StepNotices();
            return true;
        }

        /// <summary>A fight runs now (the same rule that keeps 앱 설정 오버레이 away).</summary>
        bool InFightNow() => _latest is { } s && !FightGate.MayShowCard(s.Meter?.Clock ?? FightClockState.None, s.Presence, Clock.Now());

        /// <summary>오버레이 표시 끄기 hides it; else it shows with the game (or 설정) in front, or whatever is in front with 게임 창이 앞에
        /// 없어도 표시 on, or on the main screen while the game isn't running (user, 2026-12-07: no Windows 알림 any more).</summary>
        bool NoticesMayShow => _settings.Overlay.Mode() != OverlayShow.끄기
            && (_settings.Notices.Unfocused || _app.InfoOverlaysMayShow || GameWindow.Find() == 0);

        void StepNotices()
        {
            if (_app._quitting) return;
            (_feed, var shown) = _feed.Step(Clock.Now(), InFightNow(), NoticesMayShow, _settings.Notices);
            if (shown.Count > 0)
            {
                _noticeWindow ??= new NoticeWindow(_settings);
                _noticeWindow.Show(shown, GameWindow.ClientRect(GameWindow.Find()) ?? PrimaryWorkArea());
            }
            else _noticeWindow?.Hide();
            _noticeTimer.IsEnabled = _feed.Busy;
        }

        /// <summary>Each snapshot: a size newly ✗ (shown in fights too) and a dungeon entered.</summary>
        void NoticeSnapshot(Snapshot? s)
        {
            if (s is null || GameWindow.TestMode) return;   // a video's sizes and dungeons are not the game's
            _gateNotice = _gateNotice.ObserveOutSeen(s.Presence.OutSeen);
            var wrong = NoticeSizes.Changes(_noticeMarks, s.Sizes, _sizesTold);
            _noticeMarks = s.Sizes;
            foreach (var (size, text) in wrong) _app.Tell(NoticeTopic.Sizes, text, NoticeKind.Problem, NoticeSizes.Key(size));
            if (s.Dungeon is null or { Kind: DungeonKind.NonRaid }) _dungeonTold = false;
            else if (!_dungeonTold && s.Dungeon.Title is { } title)
            {
                _dungeonTold = true;
                string what = s.Dungeon.Kind == DungeonKind.Guardian ? "가디언 토벌 입장" : "레이드 입장";
                _app.Tell(NoticeTopic.RaidEntered, $"{what}: {title}" + (s.Dungeon.Difficulty is { } d ? $" · {d}" : ""));
            }
            if (_feed.Busy) StepNotices();
        }
    }
}
