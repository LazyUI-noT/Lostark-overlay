using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>The class on screen against the one set, and 아이콘으로 표시's icons.</summary>
    sealed partial class AppSession
    {
        readonly DispatcherTimer _wrongClassTimer = new() { Interval = TimeSpan.FromSeconds(10) };   // ClassWarning → 기본
        readonly IconStore _iconStore = new(IconStore.DefaultDir);   // 아이콘으로 표시 (LoadIcons below)
        readonly HashSet<SlotId> _haveIcons = [];   // slots with an icon now: loaded or copied
        string? _iconsFor;   // "클래스_직업각인" whose icons are loaded, "" for none; null before the first Configure
        bool _copyingIcons, _rereadingIcons, _iconSaveFailed;
        int _iconRun;   // the engine's copy run now (Engine.CopyIcons); icons of an earlier run are dropped

        // 게이지 읽기 예측 (beta) learns per class: a 초각스 of another class than the one set turns the gauge red and
        // predictions off until the class is put right.
        bool ClassWarning()
        {
            bool warn = _settings.Gauge.ReadMode == GaugeReadMode.Predicted && _characters.ClassMismatch;
            if (warn && !_app._overlay.Renderer.ClassWarning)
                _app.Tell(NoticeTopic.ClassReset, _characters.ShownClass is { } shown
                    ? $"게이지 예측 멈춤: 스킬창 가운데 아이콘은 {shown}인데 고른 클래스는 {_characters.ActiveClass?.Name}입니다. 클래스를 확인하세요."
                    : $"게이지 예측 멈춤: 초각스 아이콘이 고른 클래스({_characters.ActiveClass?.Name})와 다릅니다. 클래스를 확인하세요.", kind: NoticeKind.Problem);
            _app._overlay.Renderer.ClassWarning = _app._gauge.Renderer.ClassWarning = warn;
            // About 10 s of flashing with no fix: back to 기본, so a wrong class doesn't stay on.
            if (warn) { if (!_wrongClassTimer.IsEnabled) _wrongClassTimer.Start(); }
            else _wrongClassTimer.Stop();
            return warn;
        }

        void BackToDefaultClass()
        {
            _wrongClassTimer.Stop();
            if (!_app._overlay.Renderer.ClassWarning) return;
            _characters.PickDefault();
            _app._settingsWindow.Reload();
            _app.Tell(NoticeTopic.ClassReset, $"클래스가 맞지 않아 기본으로 돌아갔습니다. 자동 맞추기({SettingsWindow.KeyOrNone(_settings.Hotkeys.DetectCharacter)})를 누르거나 트레이에서 클래스를 고르세요.", kind: NoticeKind.Problem);
            OnSettingsChanged();
        }

        // 아이콘으로 표시: each 직업각인's icons are saved (IconStore) and copied from the screen only on 아이콘 다시 읽기, or while
        // a slot drawn as an icon has none. With no 직업각인 they are copied for the session and not saved.
        (string Cls, string Sub)? IconKey() =>
            _characters.Active is { Subclass.Length: > 0 } c && _characters.ActiveClass is not null ? (c.Class, c.Subclass) : null;

        IReadOnlySet<SlotId> NeededIcons()
        {
            if (!_settings.Overlay.SkillRead) return new HashSet<SlotId>();   // nothing is read to copy them from
            var look = ClassProfiles.Mine(_settings);
            return SkillIcon.Needed(look.Effects?.Icons ?? new HashSet<SlotGroup>(), look.Groups, look.Hidden, _characters.AdenSlots,
                _settings.Meter.On && _settings.Meter.Record ? ClassProfiles.Reads(_settings, _characters.AdenSlots).Skip : null);   // 전투 기록 draws them
        }

        // The character or its 직업각인 changed: its saved icons are drawn at once, and a copy run starts only if some are missing.
        void LoadIcons()
        {
            var key = IconKey();
            string id = key is { } k ? $"{k.Cls}_{k.Sub}" : "";
            if (id == _iconsFor) return;
            _iconsFor = id;
            _app._overlay.Renderer.ClearIcons();
            _haveIcons.Clear();
            _rereadingIcons = false;
            if (key is { } loaded)
                foreach (var (slot, icon) in _iconStore.Load(loaded.Cls, loaded.Sub)) { _app._overlay.Renderer.SetIcon(slot, icon); _haveIcons.Add(slot); }
            _copyingIcons = false;   // a run for the new 직업각인 starts fresh (UpdateIconCopy)
            _engine.CopyIcons(false);
        }

        void UpdateIconCopy()
        {
            bool complete = SkillIcon.Complete(_haveIcons, NeededIcons());
            if (complete && _rereadingIcons) { _rereadingIcons = false; _app.Tell(NoticeTopic.Reread, "아이콘을 모두 다시 읽었습니다."); }
            // Another class on screen (ClassWarning): its icons aren't this character's. A fresh run starts once it's put right.
            bool copy = !complete && !_app._overlay.Renderer.ClassWarning;
            if (copy == _copyingIcons) return;
            _copyingIcons = copy;
            _iconRun = _engine.CopyIcons(copy);
        }

        void OnIcon(SlotId slot, Image icon, int run)
        {
            if (!_copyingIcons || run != _iconRun) return;   // read before this run: another character's, or before a re-read
            _app._overlay.Renderer.SetIcon(slot, icon);
            _haveIcons.Add(slot);
            if (IconKey() is { } k)
            {
                try { _iconStore.Save(k.Cls, k.Sub, slot, icon); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Trace.WriteLine($"[icons] save failed: {ex.Message}");
                    if (!_iconSaveFailed) { _iconSaveFailed = true; _app.Tell(NoticeTopic.App, "아이콘을 저장하지 못했습니다: " + ex.Message, kind: NoticeKind.Problem); }
                }
            }
            UpdateIconCopy();
        }

        // 아이콘 다시 읽기 (tray, 설정, hotkey): the 직업각인's saved icons are dropped and every slot is copied at its next ready read.
        void RereadIcons()
        {
            if (NeededIcons().Count == 0) { _app.Tell(NoticeTopic.App, "'아이콘으로 표시'를 켠 칸이 없습니다. 설정 → 전투 캔버스 → 스킬 칸에서 켜세요.", NoticeKind.Problem); return; }
            if (IconKey() is { } k)
            {
                try { _iconStore.Clear(k.Cls, k.Sub); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[icons] clear failed: {ex.Message}"); }
            }
            _app._overlay.Renderer.ClearIcons();
            _haveIcons.Clear();
            _rereadingIcons = true;
            _copyingIcons = false;   // a new run, even if one was on
            _engine.CopyIcons(false);
            UpdateIconCopy();
            _app.Tell(NoticeTopic.Reread, "아이콘을 다시 읽습니다. 칸마다 스킬이 준비되면 읽습니다.");
        }
    }
}
