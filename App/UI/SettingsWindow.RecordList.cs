using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The 전투 기록 list's parts added on 2026-12-06 (user): the ticks, the 비교 choice on the 정렬 row,
/// the meter pick through the row's 실시간 비교, and the 투사 · 강투 · 잔혈 tag. The columns, their title rows and the filter row since 2026-12-07:
/// SettingsWindow.RecordColumns.cs.</summary>
public partial class SettingsWindow
{
    readonly HashSet<string> _selected = [];
    IReadOnlyList<(string File, FightRecord Record)> _allRows = [];

    static readonly (CompareMode Mode, string Name, string Tip)[] CompareChoices =
    [
        (CompareMode.최근, "자동 비교 (최근)", "레이드 · 관문 · 난이도마다 가장 최근 클리어와 비교합니다."),
        (CompareMode.최고DPS, "자동 비교 (최고 DPS)", "레이드 · 관문 · 난이도마다 DPS가 가장 높은 클리어와 비교합니다."),
        (CompareMode.선택, "선택 비교", "줄의 실시간 비교를 누른 전투와 비교합니다. 누른 전투가 없으면 비교하지 않습니다."),
    ];

    const string CompareHelp = "DPS 미터기 선그래프에 점선으로 겹치고 타임라인 목록에서 금색 테두리를 두를 전투를 고릅니다. 자동 비교는 캐릭터마다 클리어한 전투만 씁니다.";

    bool _compareFocus;   // pressed from the keyboard: the focus goes to the new control's choice

    /// <summary>The fights the DPS 미터기 compares with now, by their list keys (the gold icon and the timeline's ★).</summary>
    HashSet<string> _meterUses = [];

    /// <summary>비교 on the 정렬 row (user, 2026-12-15): which fight the meter and the timeline's ring use, one for all.</summary>
    FrameworkElement CompareChoice()
    {
        var style = TryFindResource(typeof(ToggleButton)) as Style;
        var row = new WrapPanel { Margin = new(Tokens.Space.Block, 0, 0, 0) };
        row.Children.Add(Muted(new TextBlock { Text = "비교", Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), VerticalAlignment = VerticalAlignment.Center }));
        foreach (var (mode, name, tip) in CompareChoices)
        {
            var choice = new RadioButton
            {
                Content = name, IsChecked = mode == _s.CompareMode, Style = style, ToolTip = tip, MinWidth = 0, Margin = new(0, 0, Tokens.Space.Hair, Tokens.Space.Gap),
                Padding = new(Tokens.Space.Block, Tokens.Space.Gap - 2, Tokens.Space.Block, Tokens.Space.Gap - 2),
            };
            System.Windows.Automation.AutomationProperties.SetName(choice, name);
            choice.Click += (_, _) =>
            {
                _compareFocus = choice.IsKeyboardFocused;
                _s.SetCompare(mode);
                Changed();
                FillRecords();
            };
            if (_compareFocus && mode == _s.CompareMode) choice.Loaded += (_, _) => { if (_compareFocus) choice.Focus(); _compareFocus = false; };
            row.Children.Add(choice);
        }
        Report?.Invoke("비교", CompareHelp, row, CompareChoice);   // not in a 설정 row: 설정 검색 and ★ find it all the same
        return row;
    }

    /// <summary>What the meter would compare with, the game's fights and 테스트 모드's each on their own (the meter reads one store at
    /// a time); never an imported one.</summary>
    HashSet<string> MeterUses(IReadOnlyList<(string File, FightRecord Record)> all)
    {
        var uses = new HashSet<string>();
        foreach (var store in all.Where(x => !IsImported(x.File)).GroupBy(x => x.File.StartsWith(TestKey) ? TestKey : ""))
            uses.UnionWith(MeterCompare.InUse([.. store.Select(x => (x.File[store.Key.Length..], x.Record))], _s.MeterCompare, _s.CompareMode).Select(f => store.Key + f));
        return uses;
    }

    /// <summary>The raid filter and the selection start over (another chip, the page entered again).</summary>
    void ResetListPicks()
    {
        _raidFilter = null;
        _selected.Clear();
    }

    /// <summary>실시간 비교 on a row (user, 2026-12-08): the meter's pick for the fight's character × raid; during a 자동 비교 it turns
    /// to 선택 비교 (user, 2026-12-15). Timeline 비교 is on the timeline page.</summary>
    void MeterPickClicked(FightRecord r, string name)
    {
        var (mode, picks) = MeterCompare.Press(_s.CompareMode, _s.MeterCompare, r, name);
        _s.MeterCompare = picks;
        _s.SetCompare(mode);
        Changed();
        FillRecords();
    }

    static readonly SolidColorBrush TierBack = TierBrush(Color.FromRgb(0x23, 0x23, 0x27));
    static readonly SolidColorBrush TierWhite = TierBrush(Colors.White), TierOrange = TierBrush(Color.FromRgb(0xFF, 0x9A, 0x2E)), TierRed = TierBrush(Color.FromRgb(0xFF, 0x4D, 0x4D));

    static SolidColorBrush TierBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>My share beside the clear time: the 투사 · 강투 · 잔혈 tag, 조 · 숭조 · 찬조 for a support (white, orange, red with a crown, on a dark capsule so
    /// each colour reads on both themes), then the %, DPS and the timeline's pick; the plain % under 투사.</summary>
    UIElement ShareLine(FightRecord r, string rest)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(Tokens.Space.Block, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        int players = DamageTiers.PlayersOf(r, RaidGates.FirstOrDefault(g => RaidData.Label(g) == r.Gate)?.Players);
        bool support = MenuPower.RoleIn(_chars.Classes, CombatPowerBook.KeyOf(r.MySubclass)) == Role.서포터;   // 조 · 숭조 · 찬조 by the 조력 share
        var tier = DamageTiers.Of(r.MyShare, players, support);
        if (tier != DamageTier.없음)
        {
            int rank = DamageTiers.Rank(tier);
            var ink = rank switch { 2 => TierRed, 1 => TierOrange, _ => TierWhite };
            var inside = new StackPanel { Orientation = Orientation.Horizontal };
            if (rank == 2)
                inside.Children.Add(new Path
                {
                    Data = Crown, Fill = ink, Width = 10, Height = 8, Stretch = Stretch.Uniform, Margin = new(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center,
                });
            inside.Children.Add(new TextBlock { Text = DamageTiers.Short(tier), Foreground = ink, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var badge = new Border
            {
                Background = TierBack, CornerRadius = new(6), Padding = new(6, 0, 6, 1), Margin = new(0, 0, Tokens.Space.Gap, 0), Child = inside,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = $"{DamageTiers.Name(tier)} · " + (support
                    ? players > 4 ? "8인: 조력자 7.5% · 숭고한 조력자 10% · 찬란한 조력자 12.5% 이상" : "4인: 조력자 15% · 숭고한 조력자 20% · 찬란한 조력자 25% 이상"
                    : players > 4 ? "8인: 투사 10% · 강투 15% · 잔혈 20% 이상" : "4인: 투사 20% · 강투 30% · 잔혈 40% 이상"),
            };
            line.Children.Add(badge);
        }
        line.Children.Add(new TextBlock { Text = rest, VerticalAlignment = VerticalAlignment.Center });
        return line;
    }

    static readonly Geometry Crown = FrozenShape(Geometry.Parse("M0,8 L1,2 L3.5,5 L5,0 L6.5,5 L9,2 L10,8 Z"));

    static Geometry FrozenShape(Geometry g)
    {
        g.Freeze();
        return g;
    }
}
