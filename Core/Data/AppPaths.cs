namespace GaugeOverlay.Core.Data;

/// <summary>Where the app keeps its files (parallel-replays.plan.md): %APPDATA%\GaugeOverlay (settings, logs, pictures) and
/// %LOCALAPPDATA%\GaugeOverlay (records, keys, updates), or one folder for both when the dev switch
/// <see cref="DataDirVariable"/> is set, so several copies of the app can run side by side in replays. Users never set it.
/// The Microsoft Store copy keeps its files in its package's own folders instead (<see cref="UsePackage"/>,
/// user-trust.plan.md): MSIX would otherwise change the zip copy's existing files in place and hide the new ones.
/// A zip copy with a data folder beside its exe keeps both there instead (<see cref="UsePortable"/>, portable-data.plan.md),
/// except this PC's own files (<see cref="Machine"/>).</summary>
public static class AppPaths
{
    public const string DataDirVariable = "GAUGE_DATA_DIR";

    /// <summary>The dev data folder, or null (the normal places).</summary>
    public static string? DataDir { get; } = Clean(Environment.GetEnvironmentVariable(DataDirVariable));

    static string? _roaming, _local, _portable;
    static (string Roaming, string Local)? _package;

    /// <summary>%APPDATA%\GaugeOverlay, the package's roaming folder, the portable folder, or <see cref="DataDir"/>.</summary>
    public static string Roaming => _roaming ??= Resolve(DataDir, _package?.Roaming, _portable, RoamingRoot);

    /// <summary>%LOCALAPPDATA%\GaugeOverlay, the package's local folder, the portable folder, or <see cref="DataDir"/>.</summary>
    public static string Local => _local ??= Resolve(DataDir, _package?.Local, _portable, LocalRoot);

    /// <summary>This PC's own files, which never move with a portable folder or a backup (<see cref="DataLayout.MachineFiles"/>:
    /// the party key, the DPAPI 서포터 확인 key, update downloads): <see cref="Local"/> without the portable folder.</summary>
    public static string Machine => Resolve(DataDir, _package?.Local, LocalRoot);

    /// <summary>The portable folder in use (<see cref="UsePortable"/>), or null. <see cref="DataDir"/> and a package win over it.</summary>
    public static string? Portable => DataDir is null && _package is null ? _portable : null;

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

    /// <summary>The zip copy's data folder beside its exe (portable-data.plan.md), set before anything reads <see cref="Roaming"/>
    /// or <see cref="Local"/>, like <see cref="UsePackage"/>.</summary>
    public static void UsePortable(string dir)
    {
        if (_roaming is not null || _local is not null) throw new InvalidOperationException("AppPaths was read before UsePortable.");
        _portable = dir;
    }

    /// <summary><paramref name="dataDir"/>, else <paramref name="package"/>, else <paramref name="portable"/>, else the app's
    /// folder under <paramref name="root"/>.</summary>
    public static string Resolve(string? dataDir, string? package, string? portable, string root) =>
        Clean(dataDir) ?? Clean(package) ?? Clean(portable) ?? Resolve(null, root);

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
