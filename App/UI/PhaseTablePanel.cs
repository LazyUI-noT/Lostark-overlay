using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The table under the timeline while 구간 비교 is on (phase-timeline.plan.md, job 4): one row per phase from
/// <see cref="PhaseTable"/>: its start, time, my DPS (조피/s for a support), damage, the picked skill's uses, 공증 적용률 and, for a
/// phase with 대난투 in it, what was inside it. The rows follow the tiers' 구간 계산 and the line tiers as the scene does.</summary>
static class PhaseTablePanel
{
    // 시간 · DPS · 피해량 · 공증 적용률 read as numbers: right-aligned under a right-aligned head.
    static bool Numeric(int col) => col is 2 or 3 or 4 or 6;

    /// <param name="skillName">A skill's name on the page.</param>
    /// <param name="buffShare">공증 적용률 as the timeline writes it (the buff lock's cap applied).</param>
    public static UIElement? Of(PhaseScene scene, Func<SlotId, string> skillName, Func<double, string> buffShare)
    {
        if (scene is not { On: true, Rows.Count: > 0 }) return null;
        bool support = scene.Rows.Any(r => r.Support);
        string[] heads = ["구간", "시작", "시간", support ? "내 조피/s" : "내 DPS", support ? "조피" : "피해량", "스킬 사용", "공증 적용률"];
        var grid = new Grid { Margin = new(0, Tokens.Space.Gap, 0, Tokens.Space.Gap) };
        for (int c = 0; c < heads.Length; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = c == 0 ? 36 : 0 });
        void Cell(int row, int col, string text, bool bold = false, bool muted = false, string? tip = null)
        {
            var t = new TextBlock { Text = text, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(0, Tokens.Space.Hair, Tokens.Space.Block, Tokens.Space.Hair), TextWrapping = TextWrapping.Wrap, ToolTip = tip, MaxWidth = col == 5 ? 360 : double.PositiveInfinity, TextAlignment = Numeric(col) ? TextAlignment.Right : TextAlignment.Left };
            if (muted) Muted(t);
            Grid.SetRow(t, row);
            Grid.SetColumn(t, col);
            grid.Children.Add(t);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int c = 0; c < heads.Length; c++) Cell(0, c, heads[c], bold: true, muted: true);
        var lines = scene.Lines.ToDictionary(l => l.Key);
        for (int i = 0; i < scene.Rows.Count; i++)
        {
            var row = scene.Rows[i];
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int at = i + 1;
            Cell(at, 0, $"{i + 1}", bold: true);
            Cell(at, 1, StartOf(row.Span.Key, lines));
            Cell(at, 2, $"{(int)row.Seconds / 60}:{(int)row.Seconds % 60:00}");
            string rate = row.PerSecond is { } v ? AmountText.Dps(v) : "–";
            string inside = row.SecondsInside > 0 && row.Damage > 0
                ? $" (대난투 밖 {AmountText.Damage(row.DamageOutside)} + 대난투 {AmountText.Damage(row.DamageInside)} · {(int)row.SecondsInside}초)" : "";
            Cell(at, 3, rate, tip: inside.Length > 0 ? "대난투가 든 구간입니다." + inside : null);
            Cell(at, 4, row.Damage > 0 ? AmountText.Damage(row.Damage) : "–");
            Cell(at, 5, row.Skills.Count == 0 ? "–" : string.Join(" · ", row.Skills.Select(s => $"{skillName(s.Slot)} {s.Count}회")), muted: row.Skills.Count == 0);
            Cell(at, 6, row.Seconds > 0 ? buffShare(row.BuffShare) : "–");
        }
        var panel = new StackPanel { Margin = new(0, Tokens.Space.Gap, 0, 0) };
        panel.Children.Add(new TextBlock { Text = "구간별", FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, Tokens.Space.Tight) });
        panel.Children.Add(grid);
        return panel;
    }

    /// <summary>What starts the phase: the first one 시작; a numbered line 240줄 with its tier; a place line the place.</summary>
    internal static string StartOf(string? key, IReadOnlyDictionary<string, PhaseLine> lines)
    {
        if (key is null) return "시작";
        string tier = lines.TryGetValue(key, out var l) ? $" · T{l.Tier}" : "";
        return key.StartsWith("place:", StringComparison.Ordinal) ? $"지역 {key["place:".Length..]}{tier}" : $"{key}줄{tier}";
    }
}
