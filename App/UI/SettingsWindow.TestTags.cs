using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace GaugeOverlay.App.UI;

/// <summary>테스트 프로필: every row says [테스트 모드] after its label, since what it changes is kept for 테스트 모드 only
/// (Settings.SwapIn). The install's rows (표시 화면, Alt+Tab, 앱 단축키) are shared with the normal profiles and stay unmarked.</summary>
public partial class SettingsWindow
{
    const string TestTagText = "[테스트 모드]";
    static readonly object TestTagKey = new();

    /// <summary>Rows kept across [Test] (Settings.SwapIn keeps Screens and Hotkeys), and 화면 맞추기's own 테스트 row: no tag.</summary>
    static readonly HashSet<string> SharedWithTest = ["표시 화면", "Alt+Tab 중에도 항상 표시", "테스트"];

    /// <summary>The scope marks, then (in the 테스트 프로필) the [테스트 모드] tags, on the rows of <paramref name="panel"/>.</summary>
    void AddRowMarks(DependencyObject panel, string area, string section)
    {
        AddRowScopes(panel, area, section);
        if (_inTestProfile && !(area == AreaKeys && section == "앱 단축키")) AddTestTags(panel);
    }

    /// <summary>Tags each row's label; a switch inside a tagged row (자동 맞춤's 켜기) shares its row's tag.</summary>
    void AddTestTags(DependencyObject node, bool inRow = false)
    {
        if (node is CardStack { HeaderSwitch: { } header } && LogicalTreeHelper.GetParent(header) != node) AddTestTags(header, inRow);
        if (!inRow && node is CheckBox { Content: TextBlock check }) TagTest(check);
        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
        {
            bool row = child is FormRow r && r.Children.Count > 0 && r.Children[0] is TextBlock;
            if (row) TagTest((TextBlock)((FormRow)child).Children[0]);
            AddTestTags(child, inRow || row);
        }
    }

    /// <summary>Adds the tag once. The label keeps its name for screen readers and ScopeMarks.Row (read from the name first).</summary>
    static void TagTest(TextBlock label)
    {
        if (label.Inlines.OfType<Run>().Any(r => r.Tag == TestTagKey)) return;
        string name = AutomationProperties.GetName(label) is { Length: > 0 } named ? named : label.Text;
        if (SharedWithTest.Contains(name.Trim())) return;
        AutomationProperties.SetName(label, name);
        var tag = new Run(" " + TestTagText) { Tag = TestTagKey, FontSize = Tokens.Font.Hint, FontWeight = FontWeights.Normal };
        tag.SetResourceReference(TextElement.ForegroundProperty, CautionBrushKey);
        label.Inlines.Add(tag);
    }
}
