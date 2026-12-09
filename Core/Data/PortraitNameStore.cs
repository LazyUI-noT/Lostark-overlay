using System.Text.Json;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>The names given to unreadable portrait lines (<see cref="PortraitNames"/>), one small file per screen size beside
/// settings.json: "menu-names-1920x1080.json", each entry a name and its ink in base64. Like <see cref="MenuTitleStore"/>, an entry of
/// another length (another layout), a broken entry or a broken file counts as none: the question comes back. A file there but not
/// readable now (locked, no access) is null, so the caller doesn't save over the names it holds (review 2026-12-08).</summary>
public sealed class PortraitNameStore(string dir)
{
    sealed record Entry(string Name, string Ink);

    string PathOf(int width, int height) => Path.Combine(dir, $"menu-names-{width}x{height}.json");

    /// <summary>The saved names for this screen size whose ink holds exactly <paramref name="length"/> pixels; null when the file is
    /// there but can't be read now.</summary>
    public IReadOnlyList<PortraitName>? Load(int width, int height, int length)
    {
        List<Entry?> entries;
        try { entries = JsonSerializer.Deserialize<List<Entry?>>(File.ReadAllText(PathOf(width, height))) ?? []; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException or NotSupportedException) { return []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        return [.. entries.Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Name)).Select(e => new PortraitName(e!.Name, Bytes(e.Ink)))
            .Where(e => e.Ink.Length == length)];
    }

    static byte[] Bytes(string? base64)
    {
        try { return string.IsNullOrEmpty(base64) ? [] : Convert.FromBase64String(base64); }
        catch (FormatException) { return []; }   // a broken entry: none (its length fits no layout)
    }

    /// <summary>Saves them all for this screen size; throws on an IO error (the caller logs it: they are kept for the session then).</summary>
    public void Save(int width, int height, IEnumerable<PortraitName> names)
    {
        Directory.CreateDirectory(dir);
        AtomicFile.WriteAllText(PathOf(width, height), JsonSerializer.Serialize(names.Select(n => new Entry(n.Name, Convert.ToBase64String(n.Ink))).ToList()));
    }
}
