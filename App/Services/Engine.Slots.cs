using System.Diagnostics;
using System.IO;
using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

// The skill slots (ecc-audit leftovers): each due slot read and stepped, the HUD vote they give, what is handed out while the
// bar is on screen, and the 코어 watch's log.
public sealed partial class Engine
{
    /// <summary>What one pass over the slots found (its lists hold indexes into the step's slots).</summary>
    struct SlotPass()
    {
        public bool Changed;
        public int Unreadable, Calibrated;
        public readonly List<int> UncalibratedReady = [], Icons = [], SkillCrops = [];
        public Image? SubclassCrop;
    }

    // 코어 watch log (breaker-aden.plan.md phase 3): a line when a cast starts a watch, and one when it ends with each
    // watched slot's reads while on cooldown, so a replay shows the faster reads (about 10 a second, against 2–3 unwatched).
    TimeSpan? _coreLogEnd;
    SlotId _coreLogCast;
    readonly int[] _coreReads = new int[SlotInfo.All.Length];
    readonly HashSet<SlotId> _coreLogSlots = [];

    void WatchAfterCast(Config config, SlotId cast, TimeSpan at)
    {
        var end = at;
        var targets = new List<SlotId>();
        CoreEffects.ApplyAfterCast(config.CoreWatches, cast, at, (slot, until) => { _scheduler.Watch(slot, until); targets.Add(slot); if (until > end) end = until; });
        if (targets.Count == 0) return;
        if (_coreLogEnd is not null) { _coreLogEnd = at; FlushCoreLog(TimeSpan.MaxValue); }   // a watch still open: its line ends here (the scheduler extends it)
        (_coreLogEnd, _coreLogCast) = (end, cast);
        Array.Clear(_coreReads);
        _coreLogSlots.Clear();
        _coreLogSlots.UnionWith(targets);
        Trace.WriteLine($"[core] {cast} at {at.TotalSeconds:0.0}s: {string.Join(" ", targets)} read every frame to {end.TotalSeconds:0.0}s");
    }

    void CountCoreRead(SlotId slot, TimeSpan t)
    {
        if (_coreLogEnd is { } end && t <= end && _coreLogSlots.Contains(slot) && _states[(int)slot].Phase is SlotPhase.Cooldown or SlotPhase.LongCooldown)
            _coreReads[(int)slot]++;
    }

    void FlushCoreLog(TimeSpan t)
    {
        if (_coreLogEnd is not { } end || t <= end) return;
        _coreLogEnd = null;
        var read = _coreLogSlots.Where(s => _coreReads[(int)s] > 0).Select(s => $"{s} {_coreReads[(int)s]}");
        Trace.WriteLine($"[core] {_coreLogCast} watch ended at {end.TotalSeconds:0.0}s, reads on cooldown: {(read.Any() ? string.Join(", ", read) : "none")}");
    }

    TimeSpan _lastVote;

    /// <summary>Reads each captured slot and updates its state. Returns true if anything changed.</summary>
    /// <param name="voteOnly">Count the slots for the HUD vote only: no state, cast, icon or debug row.</param>
    bool ReadSlots(IReadOnlyList<SlotId> slots, IReadOnlyList<Image> images, TimeSpan t, Config config, bool voteOnly = false)
    {
        var pass = new SlotPass();
        int iconRun = Volatile.Read(ref _iconRun);   // a run started after this read sends this step's icons as the old run
        if (_iconsStale) { _iconsStale = false; Array.Clear(_iconFresh); }
        FlushCoreLog(t);
        for (int i = 0; i < slots.Count; i++)
        {
            var reading = ReadSlot(i, slots[i], images[i], t, config, voteOnly, ref pass);
            if (!voteOnly) StepSlot(i, slots[i], images[i], reading, t, config, ref pass);
        }

        var wasVisible = _hud.Visible;
        bool? shown = _hud.Add(pass.Calibrated, pass.Unreadable);
        if (_hud.Visible != wasVisible)
        {
            Trace.WriteLine($"[hud] skill bar {(_hud.Visible == true ? "shown" : "hidden")} ({pass.Calibrated} slots read, {pass.Unreadable} unreadable)");
            HudVisibleChanged?.Invoke(_hud.Visible == true);
        }
        if (_hud.Visible == true && wasVisible != true) { WakeDungeon(); LoadingOver(t); }
        // Only while the bar is certainly on screen in this very frame: Desktop Duplication also captures loading
        // screens, the login screen and windows covering the game. References are also added while too few exist to
        // vote at all (HudVote.MaySave), or the vote could never start.
        if (HudVote.FrameIsGame(_foreground, _sourceSeesBehind) && HudVote.MaySave(shown, _cal.Count(c => c is not null), pass.Calibrated, pass.Unreadable))   // behind Desktop Duplication, a window can slide over between view checks: a covered frame would stay on disk
            foreach (int i in pass.UncalibratedReady) SaveCalibration(slots[i], images[i], trusted: false, config);
        // The bar gone: its last shares say nothing about the one that comes back (dead, then revived behind a hidden HUD).
        if (shown == false) Array.Fill(_skillTint, double.NaN);
        if (shown == true && Seen) HandOut(slots, images, t, iconRun, pass);
        return pass.Changed;
    }

    /// <summary>One slot's read, and its part in the HUD vote.</summary>
    Reading ReadSlot(int i, SlotId slot, Image crop, TimeSpan t, Config config, bool voteOnly, ref SlotPass pass)
    {
        var cal = _cal[(int)slot];
        var reading = SlotClassifier.Read(slot, crop, t, cal, _digits!, Dark(slot, config));
        _scheduler.MarkRead(slot, t);
        if (!voteOnly) CountCoreRead(slot, t);
        // The capture buffer is reused next step: keep the pixels in this slot's own buffer (no allocation once sized);
        // the rare handouts (ReadyOrdinary, the subclass capture) get copies of it.
        if (slot is >= SlotId.일반1 and <= SlotId.일반8)
            (_skillColour[slot - SlotId.일반1], _skillTint[slot - SlotId.일반1], _skillCrops[slot - SlotId.일반1]) = (SubclassMatcher.Colour(crop), SkillTint.Share(crop), crop.CopyInto(_skillCrops[slot - SlotId.일반1]));

        if (cal is not null) { pass.Calibrated++; if (reading.Kind == ReadKind.Unreadable) pass.Unreadable++; }
        else if (reading.Kind == ReadKind.Ready) pass.UncalibratedReady.Add(i);   // slots on cooldown during the fit
        return reading;
    }

    /// <summary>One slot's state after its read: its cooldown, a cast, and what it has to hand out.</summary>
    void StepSlot(int i, SlotId slot, Image crop, Reading reading, TimeSpan t, Config config, ref SlotPass pass)
    {
        var prev = _states[(int)slot];
        bool known = config.StackSkills?.Contains(slot) == true;
        var next = CooldownTracker.Update(known ? prev with { StackSkill = true } : prev, reading, CoreEffects.ResetsOnUse(config.CoreWatches, slot));
        if (next != prev) { _states[(int)slot] = next; pass.Changed = true; }
        if (!known && !_testMode && config.Character is { } who && _stackLearner.Add(reading, next)) StackSkillLearned?.Invoke(who, slot);
        // A cast (ready → cooldown): a skill that spends the gauge arms it for its drop when the screen shows the
        // cast (no key is read), and the gauge learns what the cast adds (Cast). Not ready → dark (Unavailable):
        // a dark icon follows a spend.
        // A stack skill's use spent while it recharges never passes Ready (SpentCharge).
        if ((prev.Phase == SlotPhase.Ready && next.Phase is SlotPhase.Cooldown or SlotPhase.LongCooldown)
            || CooldownTracker.SpentCharge(prev, next)) Cast(slot, config, t);
        if (_copyIcons && SkillIcon.Due(slot, reading, _iconFresh[(int)slot], config.AdenSlots)) pass.Icons.Add(i);
        if (reading.Kind == ReadKind.Ready && SkillWanted?.Invoke(slot, t) == true) pass.SkillCrops.Add(i);
        if (slot == SlotId.초각스 && next.Phase == SlotPhase.Ready) StepChogakIcon(crop, config, t);
        if (slot == SlotId.초각스 && next.Phase == SlotPhase.Ready && _subclassPending) pass.SubclassCrop = crop.Copy();
        if (config.Debug) Debug?.Invoke(new DebugRow(slot, crop.Copy(), reading, next));
    }

    /// <summary>The bar is on screen in this very frame: the tint, and the crops asked for.</summary>
    void HandOut(IReadOnlyList<SlotId> slots, IReadOnlyList<Image> images, TimeSpan t, int iconRun, in SlotPass pass)
    {
        _tintLast = SkillTint.On(_skillTint);
        if (_tintLast) _tintAt = t; // on screen in this very frame: a cutscene's red frames don't pass the vote
        if (_emblemPending) { _emblemPending = false; CaptureEmblem(); }
        bool greyed = SubclassMatcher.Greyed(_skillColour);
        if (pass.SubclassCrop is not null) { _subclassPending = false; SubclassSlotCaptured?.Invoke(pass.SubclassCrop, greyed ? [.. _skillCrops.OfType<Image>().Select(c => c.Copy())] : null, ReadyOrdinary()); }
        // A greyed bar (a town) is a poor picture of every skill; one icon in one hue is not (전투 태세 Q and W, sBug.mp4:
        // spread 7.5 and 15).
        foreach (int i in greyed ? [] : pass.Icons)
        {
            var icon = images[i].Copy();
            _iconFresh[(int)slots[i]] = true;
            IconSeen?.Invoke(slots[i], icon, iconRun);
        }
        foreach (int i in greyed ? [] : pass.SkillCrops) SkillCropSeen?.Invoke(slots[i], images[i].Copy(), t);
    }

    /// <summary>The 일반 slots' last crops, those ready now.</summary>
    List<Image> ReadyOrdinary() => [.. Enumerable.Range(0, 8)
        .Where(k => _skillCrops[k] is not null && _states[(int)(SlotId.일반1 + k)].Phase == SlotPhase.Ready).Select(k => _skillCrops[k]!.Copy())];
}
