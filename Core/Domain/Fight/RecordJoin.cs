using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>A saved file that becomes the whole fight. <see cref="Cut"/>: what it held, when the fight is the rest of one cut in
/// the same 전분 record (null for a gate's next part). <see cref="Before"/>: the saved record the fight goes on from (its proof
/// decides the whole's with the new part's, ProofSigner.Joined).</summary>
public sealed record JoinedRecord(string File, FightRecord Whole, FightRecord? Cut, FightRecord Before);

/// <summary>Which saved file a fight that just ended goes on (전투 기록, ecc-audit fix 9). Pure; the save is App's.</summary>
public static class RecordJoin
{
    /// <summary>The next part of its character's last gate (2-2 after 2-1): that file becomes the whole gate, so 2-1 is never a
    /// record of its own (user, 2026-11-10); another character's fight in between doesn't break the gate. Else the rest of a
    /// fight cut in this 전분 record, <paramref name="cutFile"/>; that file gone or renamed meanwhile, or nothing to join: null,
    /// saved on its own. <paramref name="saved"/>: newest first.</summary>
    public static JoinedRecord? Of(IReadOnlyList<(string File, FightRecord Record)> saved, FightRecord fight, string? cutFile)
    {
        var last = saved.FirstOrDefault(x => !RecordStore.IsHeld(x.File)
            && x.Record is { } r && RecordCharacter.Of(r) == RecordCharacter.Of(fight));
        if (last.Record is { } before && FightRegions.Continued(before, fight) is { } gate) return new(last.File, gate, null, before);
        if (cutFile is null || RecordStore.IsHeld(cutFile)) return null;
        return saved.FirstOrDefault(x => x.File == cutFile).Record is { } part && FightRegions.Rejoined(part, fight) is { } whole
            ? new(cutFile, whole, part, part) : null;
    }
}
