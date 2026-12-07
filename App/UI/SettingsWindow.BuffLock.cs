using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>설정 → 테마·업데이트's last rows, 버프 잠금 (buff-lock.design.md): the state, this PC's code to send for a key, and the key
/// box while locked. A key that fails says why and changes nothing. Hidden (user, 2026-12-07) until "asdf" Enter is typed on
/// this page; leaving the page hides it again.</summary>
public partial class SettingsWindow
{
    readonly StackPanel _buffLockRows = new();
    string _buffLockStatus = "";
    readonly TypedWord _buffLockWord = new("asdf");
    bool _buffLockShown;

    void BuildBuffLock()
    {
        _secApp.Children.Add(_buffLockRows);
        FillBuffLock();
        PreviewKeyDown += (_, e) =>
        {
            if (_area.Name != AreaApp || _buffLockShown) return;
            var key = e.Key == System.Windows.Input.Key.ImeProcessed ? e.ImeProcessedKey : e.Key;   // 한글 입력 중: the physical key
            if (key is >= System.Windows.Input.Key.A and <= System.Windows.Input.Key.Z) _buffLockWord.Letter(key.ToString()[0]);
            else if (key == System.Windows.Input.Key.Enter && _buffLockWord.Enter()) { _buffLockShown = true; FillBuffLock(); e.Handled = true; }
            else if (key is not (System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift)) _buffLockWord.Reset();
        };
    }

    /// <summary>Another page shown: 버프 잠금 hides again and the typing starts over.</summary>
    void HideBuffLock()
    {
        _buffLockWord.Reset();
        if (!_buffLockShown) return;
        _buffLockShown = false;
        FillBuffLock();
    }

    /// <summary>Demo `--buff-lock-rows`: the rows shown, as after typing the word.</summary>
    internal void DemoBuffLockRows() { _buffLockShown = true; FillBuffLock(); }

    void FillBuffLock()
    {
        var p = _buffLockRows;
        p.Children.Clear();
        if (!_buffLockShown) return;
        p.Children.Add(Heading("버프 잠금"));
        p.Children.Add(Note("잠겨 있으면 DPS 미터기와 타임라인의 버프 적용률은 공증과 낙인만 보이고, 상한 이상은 낙인 95+%, 공증 90+%처럼 보입니다(공증 상한은 낙인보다 5% 낮음). 레이드를 직접 골랐거나 알 수 없으면 낙인 90+%, 공증 85+%입니다. "
            + "상한은 레이드와 난이도마다 다르고, 잠기지 않는 레이드도 있습니다. 타임라인의 아덴 피증은 "
            + "전투가 끝나고 10분 뒤에는 % 없이 보이고 초각스 피증은 보이지 않습니다. 버프 막대, 저장된 전투, 파티원에게 보내는 값은 그대로입니다."));
        p.Children.Add(Note("서포터는 전분으로 확인된 전투에서 잠기지 않습니다. 공격 증가 유효율이나 피해 증가 유효율이 40% 이상이거나 "
            + "조력 피해량이 보스가 받은 피해의 20% 이상(8인 레이드는 8%)이면 확인됩니다. 전분에 그 열을 띄워 두세요."));
        bool locked = BuffUnlock.Locked;
        var state = !locked ? BuffKeyResult.열림 : BuffUnlock.Result == BuffKeyResult.열림 ? BuffKeyResult.없음 : BuffUnlock.Result;
        p.Children.Add(Row("상태", Label(state == BuffKeyResult.없음 || state == BuffKeyResult.열림 ? BuffKey.Message(state) : "저장된 키: " + BuffKey.Message(state))));
        if (!locked) return;
        if (BuffUnlock.PcCode is not { } pcCode)
        {
            p.Children.Add(Note("이 PC의 Windows 기기 ID를 읽지 못해 PC 코드를 만들 수 없습니다. 그래서 키도 넣을 수 없습니다."));
            return;
        }
        var copy = ApiButton("복사");
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(pcCode); _buffLockStatus = "PC 코드를 복사했습니다."; }
            catch (System.Runtime.InteropServices.COMException) { _buffLockStatus = "다른 프로그램이 클립보드를 쓰고 있습니다. 잠시 뒤 다시 누르세요."; }
            FillBuffLock();
        };
        p.Children.Add(Row("PC 코드", Label(pcCode), copy));
        var box = new TextBox { Width = 320, MaxLength = 200, VerticalContentAlignment = VerticalAlignment.Center };
        var apply = ApiButton("적용");
        apply.Click += (_, _) => EnterBuffKey(box.Text);
        p.Children.Add(Row("키", box, apply));
        p.Children.Add(Note("PC 코드를 보내 키를 받으세요. 키는 만든 뒤 10시간 안에 넣으세요. 넣은 키는 업데이트로 초기화될 때까지 이 PC에서 계속 쓰입니다."));
        if (_buffLockStatus.Length > 0) p.Children.Add(Note(_buffLockStatus));
    }

    void EnterBuffKey(string key)
    {
        var r = BuffUnlock.Enter(_s, key);
        _buffLockStatus = r == BuffKeyResult.열림 ? "" : BuffKey.Message(r);
        if (r == BuffKeyResult.열림)
        {
            Changed();
            _timeline.BuffCap = null;   // 열림: unlocked
            _timeline.InvalidateMeasure();
            _timeline.InvalidateVisual();
        }
        FillBuffLock();
    }
}
