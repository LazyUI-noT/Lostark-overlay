using System.Windows;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Every setting row 설정 built last (<see cref="SettingsWindow"/>'s BuildAll): what search finds, what 즐겨찾기
/// lists, and how to get to each. Rebuilt with the sections, so its elements are the ones on screen.</summary>
sealed class SettingsRegistry
{
    /// <summary>Source: the section panel it was reported for (null: none), which a refill of that panel finds it by.</summary>
    sealed record Row(SettingEntry Entry, UIElement Element, Func<UIElement>? Build, Action Navigate, object? Source);

    readonly List<Row> _rows = [];
    readonly Dictionary<string, Row> _byId = [];

    public IEnumerable<SettingEntry> All => _rows.Select(r => r.Entry);

    /// <summary>Each row with its element on the page (--settings-list finds the page section that holds it).</summary>
    public IEnumerable<(SettingEntry Entry, UIElement Element)> Rows => _rows.Select(r => (r.Entry, r.Element));

    public void Clear()
    {
        _rows.Clear();
        _byId.Clear();
    }

    /// <summary>A row. A second row with the same id (two "색" in one section) gets "#2", "#3".</summary>
    public SettingEntry Add(SettingEntry e, UIElement element, Func<UIElement>? build, Action navigate, object? source = null)
    {
        string id = e.Id;
        for (int n = 2; _byId.ContainsKey(id); n++) id = $"{e.Id}#{n}";
        var row = new Row(e with { Id = id }, element, build, navigate, source);
        _rows.Add(row);
        _byId[id] = row;
        return row.Entry;
    }

    /// <summary>A section was refilled on its own: the <paramref name="nth"/> (from 0) row it listed as
    /// <paramref name="baseId"/> is now <paramref name="element"/>. Null: it listed no such row.</summary>
    public string? Refilled(object source, string baseId, int nth, UIElement element, Func<UIElement>? build)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            string id = row.Entry.Id;
            bool same = row.Source == source && (id == baseId || id.StartsWith(baseId + "#", StringComparison.Ordinal));
            if (!same || nth-- > 0) continue;
            _rows[i] = _byId[id] = row with { Element = element, Build = build };
            return id;
        }
        return null;
    }

    /// <summary>A row was navigated to: the window scrolls to it and rings it.</summary>
    public Action<string>? Arrived;

    /// <summary>How to open the folding group a row sits in (FoldGroup.Add).</summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, Action> Unfold = [];

    public UIElement? ElementOf(string id) => _byId.GetValueOrDefault(id)?.Element;

    public SettingEntry? Find(string id) => _byId.GetValueOrDefault(id)?.Entry;

    /// <summary>The rows on screen whose key (<see cref="RailNews.RowKey"/>) is one of <paramref name="keys"/>: the new ones to mark.</summary>
    public IEnumerable<UIElement> ElementsOf(IReadOnlySet<string> keys) =>
        _rows.Where(r => keys.Contains(RailNews.RowKey(r.Entry.Id))).Select(r => r.Element);

    /// <summary>A working copy of the row (a check box or slider), for 즐겨찾기; null for rows built only in place.</summary>
    public UIElement? Build(string id) => _byId.GetValueOrDefault(id)?.Build?.Invoke();

    /// <summary>Goes to the row's page (selecting its box on the canvas), then <see cref="Arrived"/>.</summary>
    public void Navigate(string id)
    {
        if (_byId.GetValueOrDefault(id) is not { } row) return;
        row.Navigate();
        Arrived?.Invoke(id);
    }
}
