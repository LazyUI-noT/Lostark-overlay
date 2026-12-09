using System.IO.Compression;
using System.Text.Json;

namespace GaugeOverlay.Core.Data;

/// <summary>백업 내보내기 / 가져오기 (portable-data.plan.md, user 2026-12-09): settings, records and 숙제 in one zip, for another PC
/// or the Store copy. Entries are <see cref="RoamingPrefix"/>… and <see cref="LocalPrefix"/>… (where each file lives on a normal
/// install, also when exported from one portable folder), plus <see cref="ManifestName"/>. Left out as in a move
/// (<see cref="DataLayout.Skipped"/>): this PC's keys, updates, logs, skill icons, records' bin. 가져오기 runs at the next start
/// (<see cref="PendingName"/> in <see cref="AppPaths.Machine"/>), before anything loads.</summary>
public static class Backup
{
    public const string RoamingPrefix = "roaming/", LocalPrefix = "local/", ManifestName = "backup.json";

    /// <summary>The zip 가져오기 copied, applied at the next start.</summary>
    public const string PendingName = "import.pending.zip";

    /// <summary>Limits for both ways: an export past them stops (so it never makes a file its own 가져오기 refuses).</summary>
    public const int MaxEntries = 100_000;
    public const long MaxBytes = 8L << 30;

    /// <summary>Writes the backup to <paramref name="zipPath"/> (through a .tmp, so a stopped export leaves no half zip under the
    /// name). <paramref name="roaming"/> and <paramref name="local"/> may be the same folder (portable). Returns how many files went
    /// in and how many couldn't be read (left out; the rest still go in).</summary>
    public static (int Files, int Failed) Export(string roaming, string local, string zipPath, string version, DateTime now)
    {
        bool same = string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(roaming)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(local)),
            StringComparison.OrdinalIgnoreCase);
        var tmp = zipPath + ".tmp";
        int files = 0, failed = 0;
        long bytes = 0;
        try
        {
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                void Add(string dir, Func<string, string?> name)
                {
                    if (!Directory.Exists(dir)) return;
                    foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(dir, file);
                        if (DataLayout.Skipped(rel) || name(rel) is not { } entry) continue;
                        try
                        {
                            // + 2: this entry and the manifest
                            if (files + 2 > MaxEntries || (bytes += new FileInfo(file).Length) > MaxBytes)
                                throw new InvalidOperationException("백업할 파일이 너무 많거나 큽니다.");
                            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            using var dst = zip.CreateEntry(entry, CompressionLevel.Optimal).Open();
                            src.CopyTo(dst);
                            files++;
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed++; }
                    }
                }
                static string Entry(string prefix, string rel) => prefix + rel.Replace('\\', '/');
                if (same) Add(roaming, rel => Entry(DataLayout.IsLocal(rel) ? LocalPrefix : RoamingPrefix, rel));
                else
                {
                    Add(roaming, rel => DataLayout.IsLocal(rel) ? null : Entry(RoamingPrefix, rel));
                    Add(local, rel => DataLayout.IsLocal(rel) ? Entry(LocalPrefix, rel) : null);
                }
                using var manifest = new StreamWriter(zip.CreateEntry(ManifestName).Open());
                manifest.Write(JsonSerializer.Serialize(new { app = "GaugeOverlay", version, made = now.ToString("O"), files }));
            }
            File.Move(tmp, zipPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return (files, failed);
    }

    /// <summary>Null when <paramref name="zipPath"/> is a GaugeOverlay backup this version can load, else why not (Korean, shown):
    /// not a zip, no settings in it, too many or too big entries, a name that would leave the data folder.</summary>
    public static string? Check(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaxEntries) return "백업 파일에 항목이 너무 많습니다.";
            if (zip.Entries.Sum(e => e.Length) > MaxBytes) return "백업 파일이 너무 큽니다.";
            if (zip.GetEntry(ManifestName) is null || zip.GetEntry(RoamingPrefix + DataLayout.SettingsFile) is null)
                return "GaugeOverlay 백업 파일이 아닙니다.";
            if (zip.Entries.FirstOrDefault(e => e.FullName != ManifestName && Target(e.FullName, "r", "l") is null) is { } odd)
                return $"백업 파일에 예상하지 못한 항목이 있습니다: {odd.FullName}";
            return null;
        }
        catch (Exception e) { return "백업 파일을 열지 못했습니다: " + e.Message; }   // any file the player picks: nothing it holds may escape
    }

    /// <summary>Where an entry goes, or null for a name outside the two prefixes, rooted, with "..", or one a move leaves out.</summary>
    public static string? Target(string entry, string roaming, string local)
    {
        var name = entry.Replace('\\', '/');
        string root, rel;
        if (name.StartsWith(RoamingPrefix, StringComparison.Ordinal)) (root, rel) = (roaming, name[RoamingPrefix.Length..]);
        else if (name.StartsWith(LocalPrefix, StringComparison.Ordinal)) (root, rel) = (local, name[LocalPrefix.Length..]);
        else return null;
        if (!DataLayout.SafeName(rel) || DataLayout.Skipped(rel)) return null;
        var to = Path.GetFullPath(Path.Combine([root, .. rel.Split('/')]));
        return to.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? to : null;
    }

    /// <summary>Loads a checked backup: saved fights are merged (one of the same name stays), the rest written over, each file
    /// written over kept first in <see cref="DataLayout.BeforeImportPrefix"/>&lt;time&gt;\ under <paramref name="roaming"/> (as
    /// roaming\… and local\…); settings.json last and only when nothing failed (else the files copied stay, the old settings with
    /// them, and the folder holds what they replaced). Returns how many were written and how many failed.</summary>
    public static (int Copied, int Failed) Apply(string zipPath, string roaming, string local, DateTime now)
    {
        var keep = Path.Combine(roaming, $"{DataLayout.BeforeImportPrefix}{now:yyyyMMdd-HHmmss}");
        int copied = 0, failed = 0;
        using var zip = ZipFile.OpenRead(zipPath);
        static string Name(ZipArchiveEntry e) => e.FullName.Replace('\\', '/');
        bool IsSettings(ZipArchiveEntry e) => Name(e).Equals(RoamingPrefix + DataLayout.SettingsFile, StringComparison.OrdinalIgnoreCase);
        foreach (var e in zip.Entries.Where(e => !IsSettings(e)).Concat(zip.Entries.Where(IsSettings).Take(1)))
        {
            if (IsSettings(e) && failed > 0) break;
            if (Target(e.FullName, roaming, local) is not { } to) continue;
            bool record = Name(e).StartsWith(LocalPrefix + "records/", StringComparison.OrdinalIgnoreCase);
            if (record && File.Exists(to)) continue;
            try
            {
                if (File.Exists(to))
                {
                    var kept = Path.Combine([keep, .. Name(e).Split('/')]);
                    Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                    File.Copy(to, kept, overwrite: true);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                e.ExtractToFile(to, overwrite: true);
                copied++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException) { failed++; }
        }
        return (copied, failed);
    }
}
