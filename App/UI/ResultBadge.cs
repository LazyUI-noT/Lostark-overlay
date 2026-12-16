using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>A fight's result as a capsule (user, 2026-12-14): 클리어 green, 실패 red, not known "?" yellow. Shaped as the difficulty
/// capsule (<see cref="RaidBadgeView"/>); one width, so the dates after it line up.</summary>
public static class ResultBadge
{
    static readonly Color Clear = Color.FromRgb(0x2F, 0xA8, 0x55), Fail = Color.FromRgb(0xC9, 0x3C, 0x3C), Unknown = Color.FromRgb(0xE3, 0xB7, 0x34);

    public static FrameworkElement Of(bool? cleared, double size = 12)
    {
        var (text, fill, name) = cleared switch { true => ("클리어", Clear, "클리어"), false => ("실패", Fail, "실패"), _ => ("?", Unknown, "결과 모름") };
        var label = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = Frozen(RaidBadgeView.InkOn(fill)), HorizontalAlignment = HorizontalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(label, name);   // a screen reader says it, not "?"
        var badge = new Border
        {
            Background = Frozen(fill), CornerRadius = new(size * 0.3), Padding = new(size * 0.5, 1, size * 0.5, 1.5), MinWidth = size * 4.1,
            Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center, Child = label,
        };
        if (cleared is null) badge.ToolTip = "결과를 모르는 전투입니다. 목록의 편집에서 고르세요.";
        return badge;
    }
}
