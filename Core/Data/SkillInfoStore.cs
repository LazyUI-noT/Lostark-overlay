using System.Diagnostics;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>The last two builds per character (skill-info.plan.md), so 바뀐 점 survives a restart. Kept on this PC only. A file
/// that can't be read or written is an empty history.</summary>
public sealed class SkillInfoStore(string path)
{
    public static string DefaultPath { get; } = Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "skill-info.json");

    public Dictionary<string, SkillInfoHistory> Load()
    {
        try { return File.Exists(path) ? SkillInfoChange.FromJson(File.ReadAllText(path)) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[skillinfo] history not read: {e.GetType().Name}");
            return [];
        }
    }

    public void Save(Dictionary<string, SkillInfoHistory> book)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AtomicFile.WriteAllText(path, SkillInfoChange.ToJson(book));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[skillinfo] history not saved: {e.GetType().Name}"); }
    }
}
