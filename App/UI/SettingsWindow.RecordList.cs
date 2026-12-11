using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The 전투 기록 list's parts added on 2026-12-06 (user): the ticks, the 고른 기록이 없으면 최신과 비교 switch,
/// the meter pick through the row's 실시간 비교, and the 투사 · 강투 · 잔혈 tag. The columns, their title rows and the filter row since 2026-12-07:
/// SettingsWindow.RecordColumns.cs.</summary>
public partial class SettingsWindow
{
    readonly HashSet<string> _selected = [];
    IReadOnlyList<(string File, FightRecord Record)> _allRows = [];

    const string MeterCompareHelp = "목록에서 실시간 비교를 켠 전투가 없으면 DPS 미터기 선그래프에 같은 레이드 · 관문 · 난이도의 가장 최근 전투를 점선으로 겹칩니다. "
        + "끄면 실시간 비교를 켠 전투만 겹칩니다.";

    /// <summary>The raid filter and the selection start over (another chip, the page entered again).</summary>
    void ResetListPicks()
    {
        _raidFilter = null;
        _selected.Clear();
    }

    /// <summary>실시간 비교 on a row (user, 2026-12-08): the meter's pick for the fight's character × raid, and nothing else;
    /// timeline 비교 is on the timeline page.</summary>
    void MeterPickClicked(FightRecord r, string name)
    {
        _s.MeterCompare = MeterCompare.Toggle(_s.MeterCompare, r, name);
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
