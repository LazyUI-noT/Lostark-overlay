using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    sealed partial class AppSession
    {
        // 스킬 정보 (skill-info.plan.md): shown and hidden only by its hotkey or the tray; a fight starting leaves it open (user).
        SkillInfoService? _skillInfo;
        SkillInfoWindow? _skillInfoWindow;
        DispatcherTimer? _skillInfoTimer;
        string? _skillInfoFor;   // whose build was last asked for; null: ask again (opened, a loading screen ended)
        bool _skillInfoOpen;   // the user's toggle: a call landing after it was closed draws nothing

        void WireSkillInfo()
        {
            _skillInfo = new SkillInfoService(_app.Dispatcher);
            _skillInfoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };   // the bar's skills are matched over a few seconds; a refit moves the game area
            _skillInfoTimer.Tick += (_, _) => DrawSkillInfo();
            _engine.LoadingEnded += () => _app.Dispatcher.BeginInvoke(() => _skillInfoFor = null);   // the armory follows the game's save: ask again
            _homework.Updated += DrawSkillInfo;   // another character: its skills at once
            _app._tray.SkillInfo += ToggleSkillInfo;
            _app._hotkeys.Pressed += action => { if (action == nameof(HotkeySettings.SkillInfo)) _app.Dispatcher.BeginInvoke(ToggleSkillInfo); };
        }

        void ToggleSkillInfo()
        {
            if (_skillInfoOpen)
            {
                _skillInfoOpen = false;
                _skillInfoTimer!.Stop();
                _skillInfoWindow?.Hide();
                _app._tray.SetSkillInfo(false);
                return;
            }
            _skillInfoWindow ??= new SkillInfoWindow();
            _skillInfoFor = null;
            _skillInfoOpen = true;
            DrawSkillInfo();
            _skillInfoTimer!.Start();
            _app._tray.SetSkillInfo(true);
        }

        void DrawSkillInfo()
        {
            if (!_skillInfoOpen || _skillInfoWindow is null || _skillInfo is null) return;
            try { DrawSkillInfoNow(_skillInfoWindow, _skillInfo); }
            // An answer the parse or the sums can't handle: logged (type only), never a crash on every tick.
            catch (Exception e) when (e is not OutOfMemoryException) { System.Diagnostics.Trace.WriteLine($"[skillinfo] draw failed: {e.GetType().Name}"); }
        }

        void DrawSkillInfoNow(SkillInfoWindow window, SkillInfoService service)
        {
            var fitted = _engine.FittedView();
            var vp = fitted ?? PrimaryScreen();
            if (_homework.Current is not { } name)
            {
                _skillInfoFor = null;
                window.Show(SkillInfoWindow.Frame.Says(vp, "스킬 정보", "캐릭터 불명: 게임 메뉴(ESC)를 한 번 열면 누구인지 읽습니다."));
                return;
            }
            if (name != _skillInfoFor)
            {
                service.Refresh(name);
                _skillInfoFor = name;
            }
            var got = service.Get(name, DrawSkillInfo);
            if (got.Build is not { } build)
            {
                window.Show(SkillInfoWindow.Frame.Says(vp, $"스킬 정보 · {name}", SkillInfoState(got) ?? ""));
                return;
            }
            window.Show(SkillInfoFrame(vp, fitted is not null, name, build, got, service.HistoryOf(name)));
        }

        SkillInfoWindow.Frame SkillInfoFrame(Viewport vp, bool fitted, string name, ApiBuild build,
            SkillInfoService.Result got, SkillInfoHistory? history)
        {
            var before = history?.Previous?.Skills.GroupBy(s => s.Name).ToDictionary(g => g.Key, g => g.First());
            var rows = SkillInfoPlace.Rows(SkillInfoCalc.Of(build, StaggerTable.Shipped), SkillInfoPlace.OnBar(build, OnBar()));
            string? message = SkillInfoState(got) ?? (rows.Any(r => r.Slot is not null) ? null
                : !fitted ? "스킬창 못 찾음: 스킬창 맞추기를 하면 키도 표시합니다."
                : "스킬 확인 중: 스킬창의 아이콘을 읽으면 키를 표시합니다.");
            var list = SkillInfoPlace.Ordered(rows.Concat(SkillInfoCalc.Aden(build, AdenCooldownTable.Shipped)))
                .Select(r => new SkillInfoWindow.SkillRow(r.Slot is { } s ? KeyNames.OfSlot(_settings, s) : "", r.Info, before?.GetValueOrDefault(r.Info.Name))).ToList();
            var role = MenuPower.RoleIn(_characters.Classes, CombatPowerBook.KeyOf(build.Subclass));
            string sub = build.Subclass is { } t ? $"{build.ClassName} · {t}" : build.ClassName;
            return new(vp, $"{name} ({sub})", build.CombatPower, role, message, list,
                history?.Previous is { } prev ? SkillInfoChange.Lines(prev, history.Current) : [], history?.Previous?.At.ToLocalTime(), got.At.ToLocalTime());
        }

        /// <summary>Why there is no build, or no newer one; null while there is nothing to say.</summary>
        static string? SkillInfoState(SkillInfoService.Result got) => got switch
        {
            { NoKey: true } => "로아 API 키 없음: 설정 → 로아 API에서 키를 넣으세요.",
            { Loading: true } => got.Build is null ? "불러오는 중: 로아 API에서 스킬을 받고 있습니다." : null,   // the build there is stays up
            { Failed: { } s } => $"불러오지 못함: {LostArkApi.Message(s)} 스킬 정보를 다시 열면 다시 받습니다.",
            _ => null,
        };

        /// <summary>The skill-icon map's names per slot (FightSkills, skill-icons.plan.md): which API skill sits where.</summary>
        Dictionary<SlotId, string> OnBar()
        {
            var map = _app.SkillMap();
            return SlotInfo.All.Where(s => map.Skill(s) is not null).ToDictionary(s => s, s => map.Skill(s)!.Name);
        }

        static Viewport PrimaryScreen()
        {
            var b = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
            return new Viewport(b.X, b.Y, b.Width, b.Height);
        }
    }
}
