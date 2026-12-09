namespace GaugeOverlay.Core.Data;

/// <summary>What the data folders hold, for moving them (portable-data.plan.md): a portable folder in and out, a backup zip, the
/// Store copy's import. Paths are relative to a data folder, with either separator.</summary>
public static class DataLayout
{
    public const string SettingsFile = "settings.json";

    /// <summary>Top folders never copied: the updater's downloads, logs, and skill icons the app fetches again.</summary>
    public static readonly IReadOnlyList<string> SkippedFolders = ["update", "logs", "skillicons"];

    /// <summary>This PC's own files (<see cref="AppPaths.Machine"/>): the party identity (a copy would make two PCs one member) and
    /// the 서포터 확인 key (DPAPI: only this Windows user can read it). Never moved to a portable folder or into a backup.</summary>
    public static readonly IReadOnlyList<string> MachineFiles = ["device.key", "proof.key"];

    /// <summary>What lives in %LOCALAPPDATA% rather than %APPDATA%: where a file from one shared folder goes when split again.</summary>
    public static readonly IReadOnlyList<string> LocalItems = ["records", "homework.json"];

    /// <summary>A pending move's marker in a portable folder (<see cref="PortableData"/>): never copied anywhere.</summary>
    public const string PendingExt = ".pending";

    /// <summary>The portable folder's own mark (<see cref="PortableData.Marker"/>): never copied anywhere.</summary>
    public const string MarkerExt = ".portable";

    /// <summary>Where a 가져오기 keeps the files it wrote over (<see cref="Backup.Apply"/>): left out of moves and backups.</summary>
    public const string BeforeImportPrefix = "before-import-";

    static string Top(string rel) => Norm(rel).Split('/')[0];

    static string Norm(string rel) => rel.Replace('\\', '/');

    /// <summary>True for a file a move or a backup leaves out: the skipped folders, this PC's files, records' bin, half-written
    /// files and pending markers.</summary>
    public static bool Skipped(string rel)
    {
        var n = Norm(rel);
        var top = Top(n);
        if (SkippedFolders.Any(s => n.StartsWith(s + "/", StringComparison.OrdinalIgnoreCase))) return true;
        if (!n.Contains('/') && MachineFiles.Contains(top, StringComparer.OrdinalIgnoreCase)) return true;
        if (n.StartsWith("records/" + RecordStore.BinDir + "/", StringComparison.OrdinalIgnoreCase)) return true;
        if (top.StartsWith(BeforeImportPrefix, StringComparison.OrdinalIgnoreCase) && n.Contains('/')) return true;
        bool root = !n.Contains('/');
        return n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            || (root && (n.EndsWith(PendingExt, StringComparison.OrdinalIgnoreCase) || n.EndsWith(MarkerExt, StringComparison.OrdinalIgnoreCase)
                || n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)));   // a backup saved into the folder itself
    }

    /// <summary>True when the file belongs in the local folder (<see cref="LocalItems"/>).</summary>
    public static bool IsLocal(string rel) => LocalItems.Contains(Top(rel), StringComparer.OrdinalIgnoreCase);

    /// <summary>A saved fight: kept when one of the same name is there (a merge), never written over.</summary>
    public static bool IsRecord(string rel) => Top(rel).Equals("records", StringComparison.OrdinalIgnoreCase);

    public static bool IsSettings(string rel) => Norm(rel).Equals(SettingsFile, StringComparison.OrdinalIgnoreCase);

    static readonly char[] Bad = Path.GetInvalidFileNameChars();

    /// <summary>A name Windows keeps as written: no empty, "." or ".." part, no part ending in a dot or a space (Windows drops
    /// those, so "device.key." would be device.key), no character a file name can't hold, no device name (CON, NUL, COM1 …).</summary>
    public static bool SafeName(string rel) =>
        rel.Length > 0 && Norm(rel).Split('/').All(p => p.Length > 0 && p is not ("." or "..") && !p.EndsWith('.') && !p.EndsWith(' ') && p.IndexOfAny(Bad) < 0 &&
                                              !Devices.Contains(Path.GetFileNameWithoutExtension(p)));

    /// <summary>Names Windows opens as a device whatever the folder or extension ("NUL.txt" is NUL).</summary>
    static readonly HashSet<string> Devices = new(
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Copies the files under <paramref name="from"/> to where <paramref name="target"/> puts each (null: left out),
    /// writing over one already there only when <paramref name="overwrite"/> says so. A top settings.json goes last, and not at all
    /// once a file failed here or before (<paramref name="failedBefore"/>): it is the "done" mark. A file that can't be read or
    /// written is counted in Failed and the rest go on.</summary>
    public static (int Copied, int Failed) Copy(string from, Func<string, string?> target, Func<string, bool> overwrite, int failedBefore = 0)
    {
        if (!Directory.Exists(from)) return (0, 0);
        int copied = 0, failed = 0;
        List<string> files;
        try { files = [.. Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (0, 1); }
        var settings = Path.Combine(from, SettingsFile);
        foreach (var file in files.Where(f => !PathEquals(f, settings)).Append(settings).Where(File.Exists))
        {
            if (PathEquals(file, settings) && failed + failedBefore > 0) break;
            var rel = Path.GetRelativePath(from, file);
            if (target(rel) is not { } to) continue;
            bool replace = overwrite(rel);
            if (File.Exists(to) && !replace) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to, replace);
                File.SetAttributes(to, File.GetAttributes(to) & ~FileAttributes.ReadOnly);
                copied++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { failed++; }
        }
        return (copied, failed);
    }

    static bool PathEquals(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
