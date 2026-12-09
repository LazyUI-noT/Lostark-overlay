using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.App.Services;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>원정대 · 타임라인's question when the game menu's name can't be read (name-ask.plan.md, user 2026-12-08): the
/// characters to pick from (<see cref="HomeworkService.AskChoices"/>) and 나중에; once a name was known by its look, a line with 다시
/// 고르기.</summary>
public partial class SettingsWindow
{
    UIElement? NameAskBox(HomeworkService? hw)
    {
        if (hw is null) return null;
        if (hw.AskChoices is { } choices) return AskBox(hw, choices);
        if (!hw.KnownByInk || hw.Current is not { } name) return null;
        var again = new Button
        {
            Content = "다시 고르기", Margin = new(Tokens.Space.Gap, 0, 0, 0), Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair),
            ToolTip = "고른 캐릭터가 틀렸으면 누르세요. 다시 묻습니다.", VerticalAlignment = VerticalAlignment.Center,
        };
        again.Click += (_, _) => { hw.Reask(); FillRecords(); };
        var line = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Gap) };
        line.Children.Add(Muted(new TextBlock { Text = $"지금 캐릭터 {name}: 직접 고른 이름을 이름 모양으로 알아봤습니다.", FontSize = Tokens.Font.Hint, VerticalAlignment = VerticalAlignment.Center }));
        line.Children.Add(again);
        return line;
    }

    UIElement AskBox(HomeworkService hw, IReadOnlyList<Core.Domain.HomeworkCharacter> choices)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "캐릭터 이름을 읽지 못함", FontWeight = FontWeights.SemiBold, FontSize = Tokens.Font.Body + 1 });
        panel.Children.Add(Muted(new TextBlock
        {
            Text = "ESC 게임 메뉴에서 지금 캐릭터의 이름을 읽지 못했습니다. 누구인지 고르면 이름 모양을 기억해 다음부터 묻지 않습니다.",
            FontSize = Tokens.Font.Hint, TextWrapping = TextWrapping.Wrap, Margin = new(0, Tokens.Space.Tight, 0, Tokens.Space.Gap),
        }));
        var buttons = new WrapPanel();
        foreach (var c in choices)
        {
            var face = new StackPanel();
            face.Children.Add(new TextBlock { Text = c.Name, FontWeight = FontWeights.SemiBold });
            string build = c.Subclass ?? c.ClassName ?? "직업 모름";
            face.Children.Add(Muted(new TextBlock { Text = c.ItemLevel is { } lv ? $"{build} · {lv}" : build, FontSize = Tokens.Font.Hint }));
            var pick = new Button { Content = face, Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), HorizontalContentAlignment = HorizontalAlignment.Left };
            System.Windows.Automation.AutomationProperties.SetName(pick, $"{c.Name}, {build}");
            string name = c.Name;
            pick.Click += (_, _) => { hw.Answer(name); FillRecords(); };
            buttons.Children.Add(pick);
        }
        var later = new Button
        {
            Content = "나중에", Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight),
            ToolTip = "이 캐릭터는 앱을 다시 켤 때까지 묻지 않습니다. 그동안 전투는 캐릭터 불명으로 저장됩니다.", VerticalAlignment = VerticalAlignment.Stretch,
        };
        later.Click += (_, _) => { hw.Later(); FillRecords(); };
        buttons.Children.Add(later);
        panel.Children.Add(buttons);
        var border = new Border
        {
            Child = panel, CornerRadius = new(Tokens.Radius.Card), Padding = new(Tokens.Space.Block), Margin = new(0, 0, 0, Tokens.Space.Block), BorderThickness = new(2),
        };
        border.SetResourceReference(Border.BackgroundProperty, Themes.CardBrushKey);
        border.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
        return border;
    }
}
