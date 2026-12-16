using System.Diagnostics;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>v0.33.0 split a fight by tier: a line's saved or shipped 단계 and the profile's 구간 계산 for it. Now the line's own
/// 타임라인 decides, so every line keeps splitting or not as it did (phase-lines.plan.md, "Older files"). It needs the gates' lines,
/// which the load doesn't have: the app runs it once, right after <see cref="RaidData.Load"/>. Until then the file keeps the tiers
/// and switches it needs, so a start that never saved just does it again.</summary>
public static class PhaseLinesMigration
{
    /// <summary>The app's one call: the loaded settings, and 테스트 모드's own file, which is only swapped in later.</summary>
    public static void Run(Settings s, IReadOnlyList<RaidGate> gates, SettingsStore test)
    {
        Run(s, gates);
        try
        {
            if (!File.Exists(test.Path)) return;
            var own = test.Load(out bool broken);
            if (!broken && Run(own, gates)) test.Save(own);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[settings] test settings' lines not converted: {ex.Message}");
        }
    }

    /// <summary>True when it ran now. Not without gate data: it waits for a start that has it.</summary>
    [SettingsMigration("0.34", "tier switches and saved tiers into each line's 타임라인")]
    public static bool Run(Settings s, IReadOnlyList<RaidGate> gates)
    {
        if (s.Raids.LinesMoved || gates.Count == 0) return false;
        foreach (var gate in gates)
        {
            var saved = s.Raids.Gates.GetValueOrDefault(gate.Id);
            foreach (var line in GateLines.Of(gate, s.Raids))
            {
                var edit = saved?.LineEdits?.GetValueOrDefault(line.Key);
                if (line.Own && edit is null) continue;   // a number only the alert list holds: off then and now
                int tier = saved?.Tiers?.TryGetValue(line.Key, out var own) == true ? own : line.ShippedTier;
                bool did = edit?.Timeline != false && Cut(s.Phases, tier);
                if (did != line.Timeline) GateLines.SetTimeline(s.Raids, gate, line.Key, did);
            }
        }
        foreach (var g in s.Raids.Gates.Values) g.Tiers = null;
        s.Raids.LinesMoved = true;
        return true;
    }

    /// <summary>The old rule, from the active profile's switches (the live ones); a file without T4's never cut T4.</summary>
    static bool Cut(PhaseLook look, int tier) => tier == GateLines.MaxTier ? look.T4Cuts : look.Of(tier)?.Cuts == true;
}
