using System.Diagnostics;
using System.Text.Json;

namespace GaugeOverlay.Core.Data;

/// <summary>A row of the 무력화 table: a skill, the tripods it was measured with, its number and a chart note ("25%", "추정").</summary>
public sealed record StaggerRow(string Skill, IReadOnlyList<string> Tripods, int Value, string? Note);

/// <summary>Profiles/stagger.json (skill-info.plan.md): 무력화 numbers per class from the user's charts, already scaled to the
/// 전분기 scale (charts without "-전분기" × 3.555555, checked by 회오리 수류탄 = 288). A missing or damaged file is an empty table.</summary>
public sealed class StaggerTable
{
    sealed record RowFile(string Skill, string[]? Tripods, int Value, string? Note);
    sealed record ClassFile(RowFile[]? Rows);
    sealed record TableFile(Dictionary<string, ClassFile>? Classes);

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    readonly IReadOnlyDictionary<string, IReadOnlyList<StaggerRow>> _classes;

    public StaggerTable(IReadOnlyDictionary<string, IReadOnlyList<StaggerRow>> classes) => _classes = classes;

    static readonly Lazy<StaggerTable> ShippedTable = new(() => Load(Path.Combine(AppContext.BaseDirectory, "Profiles", "stagger.json")));

    /// <summary>The table the app ships, read once.</summary>
    public static StaggerTable Shipped => ShippedTable.Value;

    public static StaggerTable Load(string path)
    {
        try { return File.Exists(path) ? FromJson(File.ReadAllText(path)) : new(new Dictionary<string, IReadOnlyList<StaggerRow>>()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[stagger] {path}: {e.Message}");
            return new(new Dictionary<string, IReadOnlyList<StaggerRow>>());
        }
    }

    public static StaggerTable FromJson(string json)
    {
        TableFile? file;
        try { file = JsonSerializer.Deserialize<TableFile>(json, Json); }
        catch (JsonException e)
        {
            Trace.WriteLine($"[stagger] {e.Message}");
            file = null;
        }
        var classes = new Dictionary<string, IReadOnlyList<StaggerRow>>();
        foreach (var (cls, c) in file?.Classes ?? [])
            classes[cls] = [.. (c?.Rows ?? []).Where(r => r is { Skill.Length: > 0, Value: > 0 })
                .Select(r => new StaggerRow(r.Skill, [.. (r.Tripods ?? []).Where(t => t is { Length: > 0 })], r.Value, r.Note))];
        return new(classes);
    }

    /// <summary>The number for <paramref name="skill"/> with the <paramref name="picked"/> tripods: among the skill's rows whose
    /// tripods are all picked, the one with the most; a picked tripod the skill's rows name but no matching row holds means
    /// the table lacks that build (null). Names compare without spaces; a chart's short name matches the part after " : "
    /// (도화가 "먹물세례" = "필법 : 먹물세례"). Rows with a note (a chance, a guess) only when no plain row fits.</summary>
    public int? Value(string cls, string skill, IEnumerable<string> picked)
    {
        if (!_classes.TryGetValue(cls, out var rows)) return null;
        var mine = rows.Where(r => SameSkill(r.Skill, skill)).ToList();
        if (mine.Count == 0) return null;
        var pickedSet = picked.Select(Key).ToHashSet();
        var named = mine.SelectMany(r => r.Tripods).Select(Key).ToHashSet();
        var wanted = pickedSet.Where(named.Contains).ToHashSet();   // the picked tripods the table measures at all
        var exact = mine.Where(r => r.Tripods.Select(Key).ToHashSet().SetEquals(wanted)).ToList();
        return exact.FirstOrDefault(r => r.Note is null)?.Value ?? exact.FirstOrDefault()?.Value;
    }

    static string Key(string name) => string.Concat(name.Where(c => !char.IsWhiteSpace(c)));

    static bool SameSkill(string row, string skill)
    {
        var r = Key(row);
        if (r == Key(skill)) return true;
        var colon = skill.LastIndexOf(':');
        return colon >= 0 && r == Key(skill[(colon + 1)..]);
    }
}
