namespace GaugeOverlay.Core.Domain;

/// <summary>Marks a one-time settings migration (an older file's values moved to today's shape) with the version it shipped in.
/// A migration expires 5 minors after it ships (user, 2026-11-29, status/decisions/process.md "Code audit"):
/// SettingsMigrationTests fails once the app's version reaches it, so the step and its tests are removed or frozen on purpose,
/// not forgotten. A frozen step (<see cref="Pivot"/>) brings a file to that pivot's shape and never expires
/// (settings-pivot.plan.md, user 2026-12-08). Repairs of hand edits and defaults for new characters are not migrations and
/// carry no mark.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class SettingsMigrationAttribute(string addedIn, string what) : Attribute
{
    /// <summary>The first release that carried it, "0.X" or "0.X.Y".</summary>
    public string AddedIn { get; } = addedIn;

    public string What { get; } = what;

    /// <summary>The pivot release that froze it ("0.31": <see cref="Settings.CurrentVersion"/> 5), or null. Frozen steps never
    /// expire and are never edited; one that a later change gets in the way of is rewritten on the raw JSON instead.</summary>
    public string? Pivot { get; set; }

    /// <summary>The newest pivot: every step that shipped before it is frozen into it.</summary>
    public const string LatestPivot = "0.31";

    /// <summary>True when <paramref name="addedIn"/> is older than <paramref name="pivot"/> (same rule as <see cref="Expired"/>'s versions).</summary>
    public static bool Before(string addedIn, string pivot) => MajorMinor(addedIn).CompareTo(MajorMinor(pivot)) < 0;

    /// <summary>Expired when <paramref name="current"/>'s minor is 5 or more past <see cref="AddedIn"/>'s (same major).</summary>
    public static bool Expired(string addedIn, string current)
    {
        var (am, an) = MajorMinor(addedIn);
        var (cm, cn) = MajorMinor(current);
        return cm > am || (cm == am && cn >= an + 5);
    }

    static (int Major, int Minor) MajorMinor(string version)
    {
        var parts = version.TrimStart('v').Split('-')[0].Split('.');
        return (int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }
}
