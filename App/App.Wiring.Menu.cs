using System.Diagnostics;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>숙제, the 로아 API and the ESC menu's tags.</summary>
    sealed partial class AppSession
    {
        string? _menuLogged;
        (MenuRead Read, Viewport Vp)? _openMenu;   // the last open menu the tags were drawn for

        void WireHomework()
        {
            _app._settingsWindow.Homework = _homework;
            _homework.Updated += _app._settingsWindow.HomeworkUpdated;
            _homework.CharacterRead += read =>   // 편집 중 and the boxes follow the character, also when the skill bar's class check is unsure
            {
                if (_settings.ClassDetect == ClassDetectMode.끄기
                    || NameSwitch.Target(read, _settings.ActiveCharacter, _characters.Classes, _settings.SubclassHistory) is not { } to) return;
                _characters.Pick(to.Class.Family, to.Class.Name, to.Subclass, to.Guessed);
                _app._settingsWindow.Reload();
                _app.Tell(NoticeTopic.Character, $"캐릭터를 {Josa.By(Settings.CharacterKey(to.Class.Name, to.Subclass))} 바꿨습니다."
                    + (to.Guessed ? " 직업각인은 임시로 골랐으니 다르면 트레이나 설정 → 직업 인식에서 바꾸세요." : ""));
                OnSettingsChanged();
            };
            // The portrait's name couldn't be read (name-ask.plan.md): 설정 → 원정대 asks; one notice per name a session.
            _homework.AskRaised += () => _app.Tell(NoticeTopic.Character, "캐릭터 이름을 읽지 못함: 설정 → 원정대에서 지금 캐릭터를 고르세요.");
            _app._settingsWindow.ApiLookups = _api;
            _api.Updated += _app._settingsWindow.ApiUpdated;
        }

        void StartHomeworkFallback()
        {
            // 숙제's fallback: with the meter or 전투 기록 off, or the 전분 panel closed and no fight being recorded, the boss bar alone decides
            // (HomeworkWatch); a recorded fight never and it both: a record starting mid-fight switches the fallback off, which drops its watch.
            var fallback = new HomeworkFallback(_homework, HpGates);
            _engine.BossRead += fallback.Read;
            bool gameUp = false;   // a game closed on a low boss is not a kill: the desktop in front doesn't count as another app
            _engine.GameRunningChanged += running => gameUp = running;
            new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) =>
                fallback.Step(!GameWindow.TestMode && Homework.SourceOf(_settings.Meter.On, _settings.Meter.Record, _settings.Raids.BossHpRead, _latest?.Meter?.PanelFound == true || _recorder.Recording) == HomeworkSource.BossBar,
                    !gameUp || !_app._hudVisible || _foreground.IsOtherForeground, _latest?.Daenantu == true, _latest?.DaenantuKilled == true, RaidData.Find(_raidGates, _app._raidSeen), Clock.Now()), _app.Dispatcher).Start();
        }

        void WireMenu()
        {
            _engine.MenuCharacters = () => _homework.MenuCount;   // the scroll thumb's check (MenuScroll.TopRow)
            _engine.LoadingEnded += () => _app.Dispatcher.BeginInvoke(() => _homework.Loaded(Clock.Now()));   // a switch picked in the grid happens now
            // The ESC menu (Engine.Menu.cs): who is played, the grid's cards, and their 숙제 tags under them.
            _engine.MenuSeen += (read, vp, t) => _app.Dispatcher.BeginInvoke(() =>
            {
                _homework.Menu(read, t);
                if (read.Open) _api.Lookup(_homework.Current, refresh: false);   // the first read of a run, then every 10 min
                else (_openMenu, _app._replayTags) = (null, null);   // a lookup landing later mustn't draw on a closed menu
                if (!read.Open && !_app._homeworkTags.IsVisible) return;
                var tagged = _homework.GridTags(read);
                string seen = $"{read.Open} {read.Current} {read.Cards.Count} {tagged.Count}";
                if (seen != _menuLogged) Trace.WriteLine($"[menu] open {read.Open}, playing {read.Current ?? "-"}, picked {read.Picked ?? "-"}, cards: {string.Join(" / ", read.Cards.Select(c => $"{c.Name} {c.ItemLevel?.ToString() ?? "?"}"))}{(read.PlayingCard is null ? "" : " + 접속 중")}; tags on {tagged.Count}");
                _menuLogged = seen;
                if (!read.Open) ShowTags([], [], vp);   // while open the tags follow the pixels (MenuRecalled): a read is old by the time it lands
            });
            // Cards known by their pixels: the tags at once, while the OCR takes its time (Engine.Menu.cs).
            _engine.MenuRecalled += (read, vp, _) => _app.Dispatcher.BeginInvoke(() => ShowFor(read, vp));
            // A lookup that lands while the menu is open: its 전투력 now, not at the next MenuRecalled (an unchanged menu may send none).
            _api.Updated += () => { if (_openMenu is var (read, vp)) ShowFor(read, vp); };
        }

        // 전투력 beside the cards' and the portrait's item level (lostark-api.plan.md phase 4): its own switch, not 숙제 표시.
        Role RoleOfSubclass(string key) => MenuPower.RoleIn(_characters.Classes, key);

        void ShowFor(MenuRead read, Viewport vp)
        {
            var (tagged, power) = (_homework.GridTags(read), _homework.PowerTags(read, RoleOfSubclass));
            _openMenu = read.Open ? (read, vp) : null;
            // Kept for a return to the game (an unchanged open menu sends no new MenuRecalled), worked out again then: values may have changed.
            _app._replayTags = tagged.Count + power.Count > 0 ? () => ShowFor(read, vp) : null;
            ShowTags(tagged, power, vp);
        }

        void ShowTags(IReadOnlyList<(MenuCard Card, IReadOnlyList<HomeworkTag> Tags)> tagged, IReadOnlyList<PowerTag> power, Viewport vp)
        {
            _app._homeworkTags.Update(vp, [.. tagged.Select(x =>
                (Geometry.MenuArea(vp, new PixelRect((int)x.Card.X, (int)x.Card.Y, (int)x.Card.W, (int)(x.Card.Bottom - x.Card.Y))), x.Tags))],
                [.. power.Select(t => t with { Line = Geometry.MenuArea(vp, t.Line) })], allowed: _app.GameSeen, _settings.Homework.TagOpacity);
        }
    }
}
