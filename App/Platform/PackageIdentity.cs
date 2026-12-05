using System.Runtime.InteropServices;

namespace GaugeOverlay.App.Platform;

/// <summary>Whether this copy runs as the Microsoft Store package (MSIX gives it package identity; user-trust.plan.md).
/// The Store copy updates through the Store only: no update check, no 베타 channel, no install, and its files in the
/// package's folders (<see cref="Core.Data.AppPaths.UsePackage"/>).</summary>
static partial class PackageIdentity
{
    const int NoPackage = 15700;   // APPMODEL_ERROR_NO_PACKAGE

    public static bool IsPackaged { get; } = Check();

    /// <summary>--demo --store: 설정 drawn as the Store copy's, for screenshots; nothing else changes.</summary>
    public static bool DemoStore { get; set; }

    /// <summary>설정 shows the Store copy's 업데이트 area.</summary>
    public static bool ShowsStore => IsPackaged || DemoStore;

    /// <summary>The package's roaming and local data folders. Only with <see cref="IsPackaged"/>.</summary>
    public static (string Roaming, string Local) Folders()
    {
        var data = Windows.Storage.ApplicationData.Current;
        return (data.RoamingFolder.Path, data.LocalFolder.Path);
    }

    static bool Check()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) != NoPackage;   // packaged: "buffer too small"
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);
}
