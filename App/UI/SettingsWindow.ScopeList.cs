using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>--demo --settings-list=&lt;json&gt; (scope list A, status/decisions/settings-ui.md 2026-12-02): every row 설정 builds, by the
/// page area and section it sits in, with the scope mark the page shows for it (ScopeMarks). Built without showing the window.</summary>
public partial class SettingsWindow
{
    public void WriteSettingsList(string path)
    {
        var sectionOf = new Dictionary<DependencyObject, (string Area, string Section)>();
        foreach (var a in _areas)
            foreach (var s in a.Sections) sectionOf[s.Panel] = (a.Name, s.Name);
        (string Area, string Section)? Find(DependencyObject? d)
        {
            for (; d is not null; d = LogicalTreeHelper.GetParent(d) ?? (d as FrameworkElement)?.Parent)
                if (sectionOf.TryGetValue(d, out var at)) return at;
            return null;
        }
        string? Mark(Scope? s) => s?.ToString();
        var rows = _registry.Rows.Select(r =>
        {
            var at = Find(r.Element);
            bool check = r.Element is CheckBox;
            return new
            {
                r.Entry.Id, r.Entry.Label, Registry = r.Entry.Path, Area = at?.Area, Section = at?.Section, Check = check,
                Header = at is { } p ? Mark(ScopeMarks.Of(p.Area, p.Section)) : null,
                Row = at is { } q ? Mark(ScopeMarks.Row(q.Area, q.Section, r.Entry.Label, check)) : null,
            };
        }).ToList();
        // Every label on each page, as AddRowScopes walks it: rows built without Report (combos in Wrap, lists) show here.
        var labels = new List<object>();
        foreach (var a in _areas)
            foreach (var s in a.Sections)
                Walk(s.Panel, false);
        void Walk(DependencyObject d, bool inCheck)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            {
                if (child is TextBlock t)
                {
                    string text = System.Windows.Automation.AutomationProperties.GetName(t) is { Length: > 0 } n ? n : t.Text;
                    if (Find(t) is { } at && text.Trim().Length > 0)
                        labels.Add(new { at.Area, at.Section, Text = text.Trim(), Check = inCheck, Row = Mark(ScopeMarks.Row(at.Area, at.Section, text, inCheck)) });
                    continue;
                }
                if (child is CheckBox { Content: string c } && Find(child) is { } cat)
                    labels.Add(new { cat.Area, cat.Section, Text = c.Trim(), Check = true, Row = Mark(ScopeMarks.Row(cat.Area, cat.Section, c, true)) });
                Walk(child, inCheck || child is CheckBox);
            }
        }
        var sections = _areas.SelectMany(a => a.Sections.Select(s => new { Area = a.Name, Section = s.Name, Header = Mark(ScopeMarks.Of(a.Name, s.Name)) })).ToList();
        File.WriteAllText(path, JsonSerializer.Serialize(new { sections, rows, labels },
            new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
