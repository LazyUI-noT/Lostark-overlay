using System.Diagnostics;
using System.Text.Json;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>A 아덴 skill's cooldown: the slot it sits on (아덴1 left of the emblem, 아덴2 right), its name, its tooltip seconds and the 직업각인
/// it belongs to (null: every 직업각인 of the class).</summary>
public sealed record AdenCooldownRow(SlotId Slot, string Skill, double Seconds, string? Engraving);

/// <summary>Profiles/aden-cooldown.json (skill-info.plan.md): the 아덴 skills' cooldowns per class, from the user's list. The API
/// lists no 아덴 skill, so the numbers come from here. A missing or damaged file is an empty table.</summary>
public sealed class AdenCooldownTable
{
    sealed record RowFile(string? Slot, string? Skill, double Seconds, string? Engraving);
    sealed record TableFile(Dictionary<string, RowFile[]?>? Classes);

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    readonly IReadOnlyDictionary<string, IReadOnlyList<AdenCooldownRow>> _classes;

    public AdenCooldownTable(IReadOnlyDictionary<string, IReadOnlyList<AdenCooldownRow>> classes) => _classes = classes;

    static readonly Lazy<AdenCooldownTable> ShippedTable = new(() => Load(Path.Combine(AppContext.BaseDirectory, "Profiles", "aden-cooldown.json")));

    /// <summary>The table the app ships, read once.</summary>
    public static AdenCooldownTable Shipped => ShippedTable.Value;

    public static AdenCooldownTable Load(string path)
    {
        try { return File.Exists(path) ? FromJson(File.ReadAllText(path)) : new(new Dictionary<string, IReadOnlyList<AdenCooldownRow>>()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[aden-cd] {path}: {e.Message}");
            return new(new Dictionary<string, IReadOnlyList<AdenCooldownRow>>());
        }
    }

    public static AdenCooldownTable FromJson(string json)
    {
        TableFile? file;
        try { file = JsonSerializer.Deserialize<TableFile>(json, Json); }
        catch (JsonException e)
        {
            Trace.WriteLine($"[aden-cd] {e.Message}");
            file = null;
        }
        var classes = new Dictionary<string, IReadOnlyList<AdenCooldownRow>>();
        foreach (var (cls, rows) in file?.Classes ?? [])
            classes[cls] = [.. (rows ?? []).Where(r => r is { Skill.Length: > 0, Seconds: > 0 } && SlotOf(r.Slot) is not null)
                .Select(r => new AdenCooldownRow(SlotOf(r.Slot)!.Value, r.Skill!, r.Seconds, r.Engraving is { Length: > 0 } e ? e : null))];
        return new(classes);
    }

    /// <summary>The class's rows for the character's 직업각인: a row naming a 직업각인 counts only when <paramref name="has"/> says
    /// the character took it; on a slot with both, the named one wins.</summary>
    public IReadOnlyList<AdenCooldownRow> Of(string cls, Func<string, bool> has)
    {
        if (!_classes.TryGetValue(cls, out var rows)) return [];
        var mine = rows.Where(r => r.Engraving is null || has(r.Engraving)).ToList();
        return [.. mine.GroupBy(r => r.Slot).Select(g => g.FirstOrDefault(r => r.Engraving is not null) ?? g.First())];
    }

    /// <summary>The slot by place, as in classes.json (the key differs by class and by the user's keys).</summary>
    static SlotId? SlotOf(string? slot) => slot switch
    {
        nameof(SlotId.아덴1) => SlotId.아덴1,
        nameof(SlotId.아덴2) => SlotId.아덴2,
        _ => null,
    };
}
