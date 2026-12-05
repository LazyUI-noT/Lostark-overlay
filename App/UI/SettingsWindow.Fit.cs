using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using Forms = System.Windows.Forms;
using static GaugeOverlay.App.UI.UiBuild;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// 화면 인식 설정: 스킬창 맞추기, the game sizes, 수동 조정 and the saved skills.
public partial class SettingsWindow
{
    /// <summary>인게임 설정 (reading-place.plan.md A): 화면 맞추기, 게임 설정 값, 표시할 화면, 인식이 어긋날 때, 스킬 등록.</summary>
    void FillFit()
    {
        FillScreenBox();   // the canvas box shows the same values
        var p = Refill(_secFit, SecFit, "게임 화면에 스킬창을 맞추고, 게임 설정 값과 오버레이를 띄울 모니터를 앱에 알려 줍니다.");
        FitRows(p);
        GameSizeRows(p);
        ScreenDisplayRows(p);
        AdjustRows(p);
        SkillRows(p);
    }

    /// <summary>화면 맞추기: the fits there are, 스킬창 위치 and 직접 입력's values, then 자동 맞추기 (under 직접 입력 above
    /// 입력한 값으로 맞추기) and its result.</summary>
    void FitRows(StackPanel p)
    {
        p.Children.Add(SubHeading("화면 맞추기", "스킬을 쓸 수 있는 곳에서 모든 스킬 쿨타임이 끝난 채로 가만히 서서 자동 맞추기를 누르세요 (수련장에서는 쿨초). 해상도나 HUD 크기를 바꾼 뒤에도 다시 맞추세요. 맞추면서 클래스도 확인하고, 직업각인은 기억한 값이 있으면 그 값을 씁니다."));
        // ponytail: read when the page fills (open, game found/lost, a fit); a test fit found later shows on the next refill
        bool test = GameWindow.TestMode;
        foreach (var row in FitList.Rows(_s, GameArea?.Invoke(), test, test ? FitHud?.Invoke() : null))
        {
            var name = Label(row.Label, row.InUse ? 1 : 0.6);
            if (row.InUse) name.FontWeight = FontWeights.SemiBold;
            p.Children.Add(Row(name, Value(row.Value + (row.InUse ? "  · 사용 중" : ""))));
        }
        // 스킬창 위치: 자동 / 직접 입력 / 수동 조정 (the last only once one was applied in 수동 위치 조정).
        var mode = _s.FitMode;
        p.Children.Add(Row(HelpLabel("자동 맞춤", "이 화면 크기에 맞춘 스킬창이 없으면, 마을이나 필드에서 스킬창이 보일 때 알아서 맞춥니다. 직접 입력, 21:9, 창 모드에서는 자동 맞추기를 누르세요."),
            Check("켜기", _s.AutoFit, v => _s.AutoFit = v, Changed)));
        p.Children.Add(Row(HelpLabel("스킬창 위치", FitModeNote(mode) + (mode == FitMode.자동 && _s.Adjusts.Count == 0 ? " 수동 조정은 수동 위치 조정에서 위치를 적용한 뒤 고를 수 있습니다." : "")), FitModeToggles("fitMode", FillFit)));
        if (mode == FitMode.직접입력 && _s.ManualHud is not null)
        {
            p.Children.Add(Row("HUD 크기 (%)", Marked(GameSize.Hud, HudControl())));
            ScreenRows(p);
        }
        // 자동 맞추기 (auto-fit.plan.md Q8): the one fit button, asking before it replaces values set by hand. Under 직접 입력 the main
        // button fits with the typed values, the only way to use them, so 자동 맞추기 sits above it.
        if (mode == FitMode.직접입력)
        {
            var auto = new Button { Content = FitList.AutoFit, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Block, 0, 0) };
            auto.Click += (_, _) => AutoFitAsked();
            p.Children.Add(Wrap(auto, HelpMark("게임 화면에서 해상도, 화면 비율, HUD 크기를 찾아 맞춥니다. 직접 입력한 값은 쓰지 않습니다.")));
        }
        var refit = new Button { Content = FitList.FitButton(_s), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Gap, 0, 0) };
        refit.Click += (_, _) => { if (mode == FitMode.수동조정) AutoFitAsked(); else RefitRequested?.Invoke(); };
        Themes.Primary(refit);   // the section's main action; the others fix a fit that went wrong
        var check = HelpMark(ClassCheckNote());   // the class is checked by this button, so what it checks is said here
        check.ToolTipOpening += (_, _) => ((TextBlock)check.ToolTip).Text = ClassCheckNote();   // the hotkey may have changed in 앱 단축키
        var again = new Button { Content = "시작하기 다시 보기", Margin = new(Tokens.Space.Gap, Tokens.Space.Gap, 0, 0) };
        again.Click += (_, _) => GuideRequested?.Invoke();
        p.Children.Add(Wrap(refit, check, again));
        if (_fitResult is not { } result) return;
        p.Children.Add(new TextBlock { Text = result, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Gap, 0, 0) });
        if (!_fitCanRevert) return;
        var revert = new Button { Content = "되돌리기", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Tight, 0, 0), ToolTip = "자동 맞춤 전의 위치로 돌아갑니다." };
        revert.Click += (_, _) => { _fitCanRevert = false; RevertFitRequested?.Invoke(); FillFit(); };
        p.Children.Add(revert);
    }

    /// <summary>자동 맞추기 over 직접 입력 or 수동 조정: asks, then fits on screen under 자동 (a 수동 조정 stays saved for later).</summary>
    void AutoFitAsked()
    {
        string what = _s.FitMode == FitMode.수동조정 ? "수동 조정한 위치" : "직접 입력한 값";
        if (MessageBox.Show(this, $"{what} 대신 게임 화면에서 찾아 맞출까요?", FitList.AutoFit, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        _s.SetFitMode(FitMode.자동);
        FillFit();
        Changed();
        RefitRequested?.Invoke();
    }

    /// <summary>게임 설정 값: the in-game sizes the reads follow, all in one place (user, 2026-11-12).</summary>
    void GameSizeRows(StackPanel p)
    {
        p.Children.Add(SubHeading("게임 설정 값", "게임 설정 → 화면과 같은 값으로 맞추세요. 다르면 스킬창, 버프, 단심을 엉뚱한 곳에서 읽습니다."));
        if (_s.FitMode != FitMode.직접입력)   // 직접 입력 has its HUD box above, marked there
            p.Children.Add(HelpRow("HUD 크기 (%)", "자동 맞추기로 찾은 값입니다. 게임과 다르면 자동 맞추기를 다시 누르세요.", Marked(GameSize.Hud, Value(FitHud?.Invoke() is { } hud ? $"{Settings.NearestHud(hud)}" : "맞춘 뒤 표시"))));
        p.Children.Add(HelpRow("버프 크기 (%)", "게임 설정의 버프 크기와 같게 맞추세요. 다르면 버프·디버프를 엉뚱한 곳에서 읽습니다. 120%에서 가장 잘 읽힙니다. 전투에서 버프 아이콘이 보이면 게임과 같은지 확인해 옆에 표시합니다.", Marked(GameSize.Buff, BuffSizeCombo())));
        p.Children.Add(HelpRow("버프 표시", BuffShownNote, BuffShownCombo()));
        p.Children.Add(HelpRow("타겟 UI 버프 크기 (보스) (%)", "게임 설정의 타겟 UI 버프 크기와 같게 맞추세요. 보스 체력바 아래 아이콘(암수 · 빛암, 모르둠 문양)과 빨강·파랑 숫자를 이 크기로 읽습니다. 내 버프·디버프 크기(게임의 버프 크기)와는 별개입니다.", Marked(GameSize.Boss, BossSizeCombo())));
        p.Children.Add(HelpRow("타겟 UI 버프 표시", BossShownNote, BossShownCombo()));
        p.Children.Add(Defaulted(SliderRow("타겟 UI 버프 읽을 칸 수", 1, Core.Vision.Geometry.MaxIconsAny, _s.Debuffs.BossCount, 1, v => BossCountText((int)v), v => _s.Debuffs.BossCount = (int)Math.Round(v), Changed, BossCountNote),
            s => s.Debuffs.BossCount, (s, v) => s.Debuffs.BossCount = v));
    }

    /// <summary>인식이 어긋날 때: 수동 위치 조정, the layer over the game with every box.</summary>
    void AdjustRows(StackPanel p)
    {
        p.Children.Add(SubHeading("인식이 어긋날 때"));
        var adjust = WhyTip(new Button { Content = "수동 위치 조정", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Tight), IsEnabled = _gameRunning },
            "게임(테스트 모드: 고른 창)이 실행 중일 때 쓸 수 있습니다.");
        adjust.Click += (_, _) => AdjustRequested?.Invoke();
        p.Children.Add(Wrap(adjust, HelpMark("게임 화면 위에 읽는 상자를 모두 띄웁니다. 스킬창과 버프·디버프·보스 줄을 끌거나 화살표 키로 맞춘 뒤 적용하세요. 잘 읽히면 상자가 초록색이 됩니다. 적용하기 전의 위치는 이 화면이 열려 있는 동안만 쓰입니다. 한 칸만 맞출 때는 화면 인식 설정에서 그 칸을 고르세요.")));
    }

    const double SavedSkillIcon = 28;   // the saved skills' icons beside their 직업각인

    /// <summary>스킬 등록 for 편집할 직업각인 (reading-place.plan.md A): what each 직업각인 of its class has saved, 스킬 등록 and
    /// 등록된 스킬 지우기 (Danger, asks first). Off for 기본, with why.</summary>
    void SkillRows(StackPanel p)
    {
        p.Children.Add(SubHeading("스킬 등록", "편집할 직업각인으로 플레이하면서 일반 스킬이 모두 준비됐을 때 누르세요. 그 직업각인의 스킬로 저장됩니다.\n초각스 아이콘으로 직업각인을 못 읽을 때(마을처럼 스킬창이 회색일 때) 등록한 스킬로 고릅니다. 일반 스킬 8개 중 5개 이상이 맞는 직업각인을 고르고, 스킬 위치는 상관없습니다. 두 직업각인이 같이 쓰는 스킬은 빼고 비교합니다. 등록하지 않은 직업각인은 스킬로 고르지 않습니다.\n다른 스킬 구성도 더 등록할 수 있습니다."));
        var into = ShownSubclass;
        var saved = into is { } t ? _chars.SavedSkills(t.Class) : null;   // ponytail: read from disk at each refill; a pool is a few small files
        if (into is { } shown && saved is not null)
            foreach (var (sub, skills) in saved)
                p.Children.Add(Row(SkillOwner(shown.Class.Name, sub, sub == shown.Sub), SavedSkillsView(skills)));
        string? blocked = into is null ? "기본에는 스킬을 등록하지 않습니다. 위의 편집할 직업각인에서 직업각인을 고르세요." : CharacterService.SkillsBlockedFor(into);
        var submit = WhyTip(new Button { Content = "스킬 등록", Margin = new(0, 0, Tokens.Space.Gap, 0), IsEnabled = blocked is null }, blocked ?? "");
        submit.Click += (_, _) => SkillsSubmitRequested?.Invoke(into);
        int count = into is { } c && saved!.TryGetValue(c.Sub, out var mine) ? mine.Count : 0;
        var clear = UiBuild.Danger(WhyTip(new Button { Content = "등록된 스킬 지우기", IsEnabled = count > 0 }, "이 직업각인에 저장된 스킬이 없습니다."));
        clear.Click += (_, _) =>
        {
            if (into is not { } target) return;
            // read again: the tray may have registered skills since the page was filled
            int now = _chars.SavedSkills(target.Class).TryGetValue(target.Sub, out var current) ? current.Count : 0;
            if (now == 0) { FillFit(); return; }
            if (MessageBox.Show(this, $"{target.Class.Name} · {target.Sub}에 저장된 스킬 {now}개를 지울까요? 다시 쓰려면 스킬을 새로 등록해야 합니다.", SecFit, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            SkillsClearRequested?.Invoke(target);
        };
        p.Children.Add(new WrapPanel { Children = { submit, clear }, Margin = new(0, Tokens.Space.Gap, 0, 0) });
        if (into is { Class.SameSkills: true } same) p.Children.Add(Note($"{same.Class.Name}: 두 직업각인의 스킬이 같아 스킬로 구분할 수 없으므로 등록하지 않습니다."));
        if (_skillsResult is { } result) p.Children.Add(new TextBlock { Text = result, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Gap, 0, 0) });
    }

    /// <summary>"클래스 · 직업각인", the one 스킬 등록 saves to in bold.</summary>
    TextBlock SkillOwner(string cls, string sub, bool target)
    {
        var name = Label($"{cls} · {sub}" + (target ? " (편집할 직업각인)" : ""), target ? 1 : 0.6);
        if (target) name.FontWeight = FontWeights.SemiBold;
        return name;
    }

    /// <summary>"N개 저장됨" with the saved icons, or "저장된 스킬 없음".</summary>
    FrameworkElement SavedSkillsView(IReadOnlyList<Core.Domain.Image> skills)
    {
        if (skills.Count == 0) return Value("저장된 스킬 없음");
        var w = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        w.Children.Add(new TextBlock { Text = $"{skills.Count}개 저장됨", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        foreach (var icon in skills)
            w.Children.Add(new System.Windows.Controls.Image { Source = icon.ToBitmap(), Width = SavedSkillIcon, Height = SavedSkillIcon, Margin = new(0, 0, Tokens.Space.Hair, 0) });
        return w;
    }
}
