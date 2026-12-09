namespace GaugeOverlay.Core.Data;

/// <summary>The Store copy's first start (user-trust.plan.md): it keeps its files in its package's folders
/// (<see cref="AppPaths.UsePackage"/>), so a player who used the zip copy is asked once whether to bring its settings and
/// records along. Asked only while the Store copy has no settings.json: after a 아니요 it saves its own and never asks again,
/// and an import copies settings.json last, so one that stopped early is offered again.</summary>
public static class DataImport
{
    /// <summary>Top folders left out: the updater's downloads (the Store copy never installs one), logs, and skill icons the
    /// app fetches again when a timeline needs them.</summary>
    public static IReadOnlyList<string> Skipped => DataLayout.SkippedFolders;

    const string SettingsFile = DataLayout.SettingsFile;

    /// <summary>True when the Store copy (<paramref name="roaming"/>) has no settings.json yet and the zip copy
    /// (<paramref name="zipRoaming"/>) has one.</summary>
    public static bool ShouldOffer(string roaming, string zipRoaming) =>
        !File.Exists(Path.Combine(roaming, SettingsFile)) && File.Exists(Path.Combine(zipRoaming, SettingsFile));

    /// <summary>Both folders, the local one first; settings.json is the last file copied (the "import done" mark), and only
    /// when nothing failed: a file that can't be read or written is counted in Failed, the rest go on, and the next start asks
    /// again (files already copied are kept).</summary>
    public static (int Copied, int Failed) Import(string zipRoaming, string roaming, string zipLocal, string local)
    {
        var (c1, f1) = Copy(zipLocal, local);
        var (c2, f2) = Copy(zipRoaming, roaming, f1);
        return (c1 + c2, f1 + f2);
    }

    /// <summary>Copies every file under <paramref name="from"/> into <paramref name="to"/>, the same folders, keeping any file
    /// already there, leaving out the top folders in <see cref="Skipped"/>; a top settings.json goes last, and not at all once
    /// a file failed here or before (<paramref name="failedBefore"/>).</summary>
    public static (int Copied, int Failed) Copy(string from, string to, int failedBefore = 0) =>
        DataLayout.Copy(from,
            rel => Skipped.Any(s => rel.StartsWith(s + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) ? null : Path.Combine(to, rel),
            _ => false, failedBefore);
}
