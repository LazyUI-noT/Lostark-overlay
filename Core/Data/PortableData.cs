namespace GaugeOverlay.Core.Data;

/// <summary>The zip copy's portable folder (portable-data.plan.md, user 2026-12-09): a <see cref="FolderName"/> folder beside
/// GaugeOverlay.exe, holding its <see cref="Marker"/>, keeps settings, records and 숙제, so copying the app's folder moves them to
/// another PC. 설정 turns it on or off by leaving a pending marker and restarting; the next start finishes the move under the
/// single-instance lock (<see cref="Finish"/>) and only then picks the folder (<see cref="Choose"/>): the side whose files are
/// whole wins, so a move that failed leaves the app on the files it had. This PC's own files stay in <see cref="AppPaths.Machine"/>.
/// The updater only replaces the exe and Profiles, never this folder.</summary>
public static class PortableData
{
    public const string FolderName = "data";

    /// <summary>Says the folder is GaugeOverlay's portable folder: a folder merely named data beside the exe is not used.</summary>
    public const string Marker = "GaugeOverlay" + DataLayout.MarkerExt;

    /// <summary>Copy the AppData files in at the next start (turned on in 설정). Until it is done, AppData stays in use.</summary>
    public const string MoveIn = "move-in" + DataLayout.PendingExt;

    /// <summary>Copy the folder back to AppData at the next start (turned off in 설정). Until the copy is done, the folder stays in use.</summary>
    public const string MoveOut = "move-out" + DataLayout.PendingExt;

    /// <summary>The copy back is done, only the folder's rename is left (it was held open): AppData is in use, nothing is copied again.</summary>
    public const string SetAside = "set-aside" + DataLayout.PendingExt;

    /// <summary>What a turned-off folder is renamed to: kept, not deleted (the user's files).</summary>
    public const string OldPrefix = FolderName + ".old-";

    public static string Folder(string exeDir) => Path.Combine(exeDir, FolderName);

    static bool Has(string dir, string name) => File.Exists(Path.Combine(dir, name));

    /// <summary>True when a move waits for <see cref="Finish"/>.</summary>
    public static bool Pending(string exeDir)
    {
        var dir = Folder(exeDir);
        return Directory.Exists(dir) && (Has(dir, MoveIn) || Has(dir, MoveOut) || Has(dir, SetAside));
    }

    /// <summary>The folder to use as both data folders, or null (AppData), after <see cref="Finish"/>: a marked folder whose files
    /// are whole: not waiting for a move in, and not already copied back.</summary>
    public static string? Choose(string exeDir)
    {
        var dir = Folder(exeDir);
        if (!Directory.Exists(dir) || !Has(dir, Marker)) return null;
        if (Has(dir, SetAside)) return null;   // copied back (a move-out marker may still lie beside it): AppData holds the newest files
        if (Has(dir, MoveOut)) return dir;     // not copied back yet: the folder still holds the newest files
        return Has(dir, MoveIn) ? null : dir;
    }

    /// <summary>What <see cref="Finish"/> did.</summary>
    public sealed record Outcome(string Moved, int Copied, int Failed);

    /// <summary>A pending move, under the single-instance lock and before <see cref="Choose"/>. "in" copies <paramref name="roaming"/>
    /// and <paramref name="local"/> into the folder, writing over what an earlier try left (AppData is still the newest), records
    /// merged; its marker goes only when nothing failed. "out" keeps AppData's settings.json beside it
    /// (settings.before-portable-off-&lt;time&gt;.json), copies the folder back over AppData, records merged, then renames the folder to
    /// <see cref="OldPrefix"/>&lt;time&gt;; a failed copy keeps its marker (the folder stays in use), a failed rename leaves
    /// <see cref="SetAside"/> so the copy is never made again. Null when nothing was pending.</summary>
    public static Outcome? Finish(string exeDir, string roaming, string local, DateTime now)
    {
        var dir = Folder(exeDir);
        if (!Directory.Exists(dir)) return null;
        if (Has(dir, SetAside)) return Rename(exeDir, dir, now, 0);
        if (Has(dir, MoveOut))
        {
            var settings = Path.Combine(roaming, DataLayout.SettingsFile);
            try { if (File.Exists(settings)) File.Copy(settings, Path.Combine(roaming, $"settings.before-portable-off-{now:yyyyMMdd-HHmmss}.json"), overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("out", 0, 1); }
            var (copied, failed) = DataLayout.Copy(dir, rel => DataLayout.Skipped(rel) ? null : Path.Combine(DataLayout.IsLocal(rel) ? local : roaming, rel),
                rel => !DataLayout.IsRecord(rel));
            if (failed > 0) return new("out", copied, failed);
            try
            {
                File.WriteAllText(Path.Combine(dir, SetAside), "");
                File.Delete(Path.Combine(dir, MoveOut));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("out", copied, 1); }
            return Rename(exeDir, dir, now, copied);
        }
        if (Has(dir, MoveIn))
        {
            var (c1, f1) = DataLayout.Copy(local, rel => DataLayout.Skipped(rel) ? null : Path.Combine(dir, rel), rel => !DataLayout.IsRecord(rel));
            var (c2, f2) = DataLayout.Copy(roaming, rel => DataLayout.Skipped(rel) ? null : Path.Combine(dir, rel), rel => !DataLayout.IsRecord(rel), f1);
            if (f1 + f2 == 0)
                try { File.Delete(Path.Combine(dir, MoveIn)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("in", c1 + c2, 1); }
            return new("in", c1 + c2, f1 + f2);
        }
        return null;
    }

    static Outcome Rename(string exeDir, string dir, DateTime now, int copied)
    {
        try { Directory.Move(dir, Path.Combine(exeDir, OldPrefix + now.ToString("yyyyMMdd-HHmmss"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("out", copied, 1); }
        try { File.Delete(Path.Combine(exeDir, OldPrefix + now.ToString("yyyyMMdd-HHmmss"), SetAside)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // only a leftover in the set-aside copy
        return new("out", copied, 0);
    }

    /// <summary>설정's 켜기: makes the folder with its <see cref="Marker"/> and <see cref="MoveIn"/>; an earlier off that wasn't
    /// finished is dropped (AppData is in use, so it holds the newest files). Null when done, else why (the exe's folder can't be
    /// written, as under Program Files).</summary>
    public static string? TurnOn(string exeDir)
    {
        var dir = Folder(exeDir);
        try
        {
            Directory.CreateDirectory(dir);
            File.Delete(Path.Combine(dir, MoveOut));
            File.Delete(Path.Combine(dir, SetAside));
            File.WriteAllText(Path.Combine(dir, Marker), "GaugeOverlay portable data folder (portable-data.plan.md)");
            File.WriteAllText(Path.Combine(dir, MoveIn), "");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }

    /// <summary>설정's 끄기: leaves the <see cref="MoveOut"/> marker. Null when done, else why.</summary>
    public static string? TurnOff(string exeDir)
    {
        var dir = Folder(exeDir);
        try
        {
            File.Delete(Path.Combine(dir, MoveIn));
            File.WriteAllText(Path.Combine(dir, MoveOut), "");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }
}
