namespace GaugeOverlay.Core.Domain;

/// <summary>Every command-line flag the app reads (--demo and its scene flags, the dev modes such as --read-menu), so a misspelt
/// flag is caught instead of silently ignored (user, 2026-11-29: a --demo run with an unknown flag exits with an error).
/// CommandLineTests checks this list against the flags App's code reads, both ways: add or drop a flag in both places.</summary>
public static class CommandLine
{
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        "adjust", "amsu", "amsu-look", "apart", "arrange", "as", "auto-test", "bar", "best-changed", "brand-na", "canvas-hover",
        "buff-lock", "buff-lock-rows", "build-gauge", "check-submission", "close-gaps", "compare", "cooldown", "copy-demo", "cores", "debuffs",
        "debug", "demo", "demo-hud", "demo-screen", "detach-buffs", "duelist", "edit", "edit-as",
        "fill", "first-run", "fold", "first-run-page", "fps", "from", "gauge-off", "gauge-upright", "glow",
        "guide", "hide", "hide-buff", "hide-off", "homework-demo", "hp-table", "icons", "join",
        "judgment", "judgment-icon", "lang", "map-chip", "map-cut", "map-fail", "map-hover", "map-hover-test", "map-line",
        "map-line-hover", "map-open", "map-past", "map-pin", "map-preview", "map-scroll", "map-seen", "meter",
        "meter-at", "meter-look", "meter-mismatch", "meter-range", "meter-skill", "meter-solo", "meter-waiting", "motion", "motion-out",
        "motion-slow", "my-number", "name-ask", "name-length", "no-picture", "no-ui", "noncombat", "notices", "only-part", "order", "party-punch-test", "party-test",
        "peer-colors", "phases", "pick", "preview-move", "preview-others", "preview-zoom", "profile", "profiles", "quick-menu", "raid",
        "raid-open", "raid-scroll", "read-menu", "reading", "reading-open", "reading-sample", "reading-show", "record-test",
        "record-view", "records", "records-from", "records-gate", "records-many", "records-note", "records-open", "records-pins", "records-proof", "records-support", "records-tick", "reduced", "region", "roster", "roster-fold", "render-sim", "render-to", "test-profile",
        "resources", "resources-parts", "scroll", "settings", "settings-list", "shot-settings", "side-buffs", "spread",
        "status-card", "status-page", "store", "support", "support-hp", "support-look", "tab", "tags-out", "theme",
        "timeline-fold", "timeline-hover", "timeline-span", "token", "trace-gauge", "tray-menu", "tray-open", "tray-shot", "unseen", "update-to", "updated", "window-width",
    };

    /// <summary>The "--name" or "--name=value" arguments whose name is not <see cref="Known"/>, in order; other arguments
    /// (paths, values after a space) are not flags and are skipped.</summary>
    public static IReadOnlyList<string> Unknown(IEnumerable<string> args) =>
        [.. args.Where(a => a.StartsWith("--", StringComparison.Ordinal))
            .Where(a => !Known.Contains(a[2..].Split('=', 2)[0]))];
}
