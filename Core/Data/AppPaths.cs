namespace GaugeOverlay.Core.Data;

/// <summary>Where the app keeps its files (parallel-replays.plan.md): %APPDATA%\GaugeOverlay (settings, logs, pictures) and
/// %LOCALAPPDATA%\GaugeOverlay (records, keys, updates), or one folder for both when the dev switch
/// <see cref="DataDirVariable"/> is set, so several copies of the app can run side by side in replays. Users never set it.
/// The Microsoft Store copy keeps its files in its package's own folders instead (<see cref="UsePackage"/>,
/// user-trust.plan.md): MSIX would otherwise change the zip copy's existing files in place and hide the new ones.</summary>
public static class AppPaths
{
    public const string DataDirVariable = "GAUGE_DATA_DIR";

    /// <summary>The dev data folder, or null (the normal places).</summary>
    public static string? DataDir { get; } = Clean(Environment.GetEnvironmentVariable(DataDirVariable));

    static string? _roaming, _local;
    static (string Roaming, string Local)? _package;

    /// <summary>%APPDATA%\GaugeOverlay, the package's roaming folder, or <see cref="DataDir"/>.</summary>
    public static string Roaming => _roaming ??= Resolve(DataDir, _package?.Roaming, RoamingRoot);

    /// <summary>%LOCALAPPDATA%\GaugeOverlay, the package's local folder, or <see cref="DataDir"/>.</summary>
    public static string Local => _local ??= Resolve(DataDir, _package?.Local, LocalRoot);

    /// <summary>The zip copy's folders: where a Store copy finds what to import (<see cref="DataImport"/>).</summary>
    public static string ZipRoaming => Resolve(null, RoamingRoot);
    public static string ZipLocal => Resolve(null, LocalRoot);

    // The user's own folders, the roots the app's folder goes under (not the app's folder itself: Resolve adds it).
    static string RoamingRoot => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static string LocalRoot => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>The Store copy's folders (ApplicationData.Current, read by App), set before anything reads
    /// <see cref="Roaming"/> or <see cref="Local"/>: the stores keep the path they first read. The dev switch still wins.</summary>
    public static void UsePackage(string roaming, string local)
    {
        if (_roaming is not null || _local is not null) throw new InvalidOperationException("AppPaths was read before UsePackage.");
        _package = (roaming, local);
    }

    /// <summary>The app's folder under <paramref name="root"/>, or <paramref name="dataDir"/> when set.</summary>
    public static string Resolve(string? dataDir, string root) => Clean(dataDir) is { } d ? d : Path.Combine(root, "GaugeOverlay");

    /// <summary><paramref name="dataDir"/> when set, else <paramref name="package"/> as it is (a package folder is the app's
    /// own), else the app's folder under <paramref name="root"/>.</summary>
    public static string Resolve(string? dataDir, string? package, string root) =>
        Clean(dataDir) ?? Clean(package) ?? Resolve(null, root);

    /// <summary>The single-instance lock's name: one per data folder, the normal one without.
    /// A hash of the folder, not the path itself: a kernel object name has a length limit and no backslash after the namespace.</summary>
    public static string InstanceName(string? dataDir) =>
        Clean(dataDir) is { } d ? @"Local\GaugeOverlay.SingleInstance." + Hash(d.ToUpperInvariant()) : @"Local\GaugeOverlay.SingleInstance";

    /// <summary>Absolute (a relative folder follows the working directory, so two copies could share files but not a lock),
    /// trimmed, without a trailing separator; null when unset.</summary>
    static string? Clean(string? dir) =>
        string.IsNullOrWhiteSpace(dir) ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir.Trim()));

    static string Hash(string s) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)))[..32];
}
