using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>A 구간's card on the timeline (plan job 6): time, 피해량, 공증, 낙인, every skill by its key and what was inside a
/// 대난투, a column per fight and the difference. The rows are <see cref="PhaseView.Card"/>'s. Esc or a click outside closes it.</summary>
static class PhaseCard
{
    /// <param name="from">The 구간's button: the card opens under it and hands the keyboard back on Esc.</param>
    public static void Open(UIElement over, Button? from, string title, IReadOnlyList<(string Name, Brush Ink)> fights,
        IReadOnlyList<PhaseCardRow> rows, Brush fg, Brush back)
    {
        bool diff = fights.Count > 1;
        var grid = new Grid { Margin = new(0, Tokens.Space.Gap, 0, 0) };
        for (int c = 0; c < fights.Count + (diff ? 2 : 1); c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void Cell(int row, int column, string text, Brush? ink = null, bool muted = false)
        {
            var cell = new TextBlock
            {
                Text = text, Margin = new(column == 0 ? 0 : Tokens.Space.Block, Tokens.Space.Hair, 0, Tokens.Space.Hair),
                TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right,
            };
            if (ink is not null) cell.Foreground = ink;
            if (muted) cell.Opacity = 0.75;
            if (text == BrandRecord.NotRead) (cell.ToolTip, cell.Background) = (BrandRecord.Why, Brushes.Transparent);   // the whole cell answers the hover
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int f = 0; f < fights.Count; f++) Cell(0, f + 1, fights[f].Name, fights[f].Ink);
        if (diff) Cell(0, fights.Count + 1, "차이", muted: true);
        foreach (var (row, i) in rows.Select((row, i) => (row, i + 1)))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Cell(i, 0, row.Name, muted: true);
            for (int f = 0; f < row.Values.Count; f++) Cell(i, f + 1, row.Values[f]);
            if (diff) Cell(i, fights.Count + 1, row.Diff);
        }

        var box = new Border
        {
            Background = back, BorderBrush = fg, BorderThickness = new(1), CornerRadius = new(Tokens.Radius.Control),
            Padding = new(Tokens.Space.Card), Focusable = true,
            Child = new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold }, grid } },
        };
        TextElement.SetForeground(box, fg);
        System.Windows.Automation.AutomationProperties.SetName(box, title + ". " + string.Join(". ", rows.Select(r => $"{r.Name} {string.Join(", ", r.Values)}")));
        var popup = new Popup
        {
            Child = box, PlacementTarget = from is null ? over : from, Placement = from is null ? PlacementMode.Center : PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true,
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            popup.IsOpen = false;
            from?.Focus();
        };
        popup.Opened += (_, _) => box.Focus();
        popup.IsOpen = true;
    }
}
