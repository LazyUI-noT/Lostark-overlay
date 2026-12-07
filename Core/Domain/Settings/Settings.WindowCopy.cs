using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>복사 of whole windows (<see cref="WindowCopy"/>; user, 2026-11-25): between profiles, 직업각인 and 나 / 파티원.</summary>
public sealed partial class Settings
{
    /// <summary>Copies the picked windows. Null when it can't run (<see cref="WindowCopy.Refusal"/>); else what
    /// <see cref="UndoCopy"/> needs. Into the active profile it shows at once. A 직업각인 whose boxes are copied into becomes 개별, as a
    /// 복사 has always done.</summary>
    public CopyUndo? CopyWindows(WindowCopyRequest r, IReadOnlyCollection<ClassInfo> classes)
    {
        if (WindowCopy.Refusal(r, Profiles.Count, classes) is not null) return null;
        foreach (var i in new[] { r.FromProfile, r.ToProfile }.Distinct().Where(i => i == ActiveProfile)) KeepLive(Profiles[i]);
        var to = Profiles[r.ToProfile];
        var picked = WindowCopy.Picked(r);
        var before = Bytes(to);
        var source = OverlayProfile.Clone(Profiles[r.FromProfile].EntryOf(OwnKey(r.FromClass)));   // a copy: the source may be among the targets
        var targets = ClassPicker.CopyTargets(r.ToClass, classes, r.ToMembers);
        var followed = CopyBoxes(r, picked, targets, source);
        if (!r.FromMembers && !r.ToMembers)
        {
            foreach (var window in picked) CopyLook(r, window, to, source, targets);
            to.ShareProfileWide();
            if (picked.Contains(CopyWindow.아덴게이지)) CopyGaugeBars(r, targets);
            CopyHiddenBuffs(r, targets, picked);
        }
        if (r.ToProfile == ActiveProfile) PutOn(to);
        return new CopyUndo(r.ToProfile, before, followed);
    }

    /// <summary>프로필 모두 적용: the active profile's picked windows of <paramref name="fromClass"/> into its every 직업각인
    /// (<see cref="ProfileSync"/>). Null when it is off or can't run.</summary>
    public CopyUndo? SyncProfile(string fromClass, IReadOnlyCollection<ClassInfo> classes) =>
        ActiveProfile >= 0 && ActiveProfile < Profiles.Count && Profiles[ActiveProfile].Sync is { On: true } sync
            ? CopyWindows(sync.Request(ActiveProfile, fromClass), classes) : null;

    static string? OwnKey(string entry) => entry == ClassProfiles.Template ? null : entry;

    /// <summary>The boxes' part (<see cref="WindowCopy.Parts"/>): groups, colours, effects, 배치, 아덴, per 직업각인 of a profile.
    /// Returns the targets it turned 개별, as they were, for <see cref="UndoCopy"/>.</summary>
    List<FollowedBefore> CopyBoxes(WindowCopyRequest r, IReadOnlySet<CopyWindow> picked, IReadOnlyList<string> targets, ProfileEntry source)
    {
        var parts = picked.Aggregate((CopyParts)0, (all, w) => all | WindowCopy.Parts(w, r.Places));
        if (parts == 0) return [];
        var followed = targets.Distinct().Where(n => n != ClassProfiles.Template && !ClassProfiles.IsOwn(this, n))
            .Select(n => new FollowedBefore(n, Classes.TryGetValue(n, out var c) && c is not null ? Bytes(c) : null)).ToList();
        foreach (var name in targets) ClassProfiles.Edit(this, name);
        var to = Profiles[r.ToProfile];
        var toView = ClassView(to);
        var from = ClassProfiles.Of(r.FromProfile == r.ToProfile ? toView : ClassView(Profiles[r.FromProfile]), r.FromClass);
        var into = targets.Select(n => ClassProfiles.Edit(toView, n)).Select(t => r.ToMembers ? (ClassProfile)t.Members : t.Mine).ToList();
        var sized = new Settings();
        source.ApplyPlaces(sized);   // 나 → 파티원 크기 is the source's box size, not the one on screen
        ClassProfiles.Copy(sized, r.FromMembers ? from.Members : from.Mine, into, parts);
        to.Appearance = MineLook.Snapshot(toView.Classes);
        to.Shown = ClassShow.Snapshot(toView.Classes);
        return followed;
    }

    /// <summary>A scratch <see cref="Settings"/> holding every <see cref="Classes"/> entry as <paramref name="p"/> shows it.</summary>
    Settings ClassView(OverlayProfile p)
    {
        var view = new Settings { Classes = Read<Dictionary<string, ClassSettings>>(Bytes(Classes))! };
        if (p.Shown is not null) ClassShow.Apply(view.Classes, p.Shown);
        if (p.Appearance is not null) MineLook.Apply(view.Classes, p.Appearance);
        return view;
    }

    /// <summary>One window's look (and, with 위치와 크기, its place) into the target's entries.</summary>
    static void CopyLook(WindowCopyRequest r, CopyWindow window, OverlayProfile to, ProfileEntry source, IReadOnlyList<string> targets)
    {
        var scratch = new Settings();
        source.ApplyLooks(scratch);
        foreach (var (key, entry, place) in TargetEntries(r, window, to))
        {
            IReadOnlyCollection<string> on = entry.Judgment?.Characters ?? [], hidden = entry.Judgment?.Hidden ?? [];
            TakeLookKeepingSpot(entry, WindowCopy.Look(window), scratch);
            if (window == CopyWindow.단심 && entry.Judgment is { } judgment)
            {
                IReadOnlyList<string> keys = key is not null ? [key] : r.ToClass is null ? targets : [];
                judgment.Characters = JudgmentKeys(r, source, keys, on, (j, k) => j.On(k), j => j.Characters);
                judgment.Hidden = JudgmentKeys(r, source, keys, hidden, (j, k) => !j.Shown(k), j => j.Hidden);   // 단심 창 표시 too (user, 2026-12-02)
            }
            if (place) entry.TakePlace(window, source);
            if (key is not null) to.PutEntry(key, entry);
        }
    }

    /// <summary>The entries a window is written into, and whether its place goes there too. 모든 직업각인: the profile's shared entry and
    /// each it has, so a 직업각인 without one keeps following. A profile-wide look goes to the shared entry, whose value every class
    /// takes (<see cref="OverlayProfile.ShareProfileWide"/>); the 디버프 창's and 줄 수 창's place stays the class's own.</summary>
    static List<(string? Key, ProfileEntry Entry, bool Place)> TargetEntries(WindowCopyRequest r, CopyWindow window, OverlayProfile to)
    {
        if (r.ToClass is null) return [(null, to, r.Places), .. (to.Classes ?? []).Select(c => ((string?)c.Key, c.Value, r.Places))];
        if (OwnKey(r.ToClass) is not { } key) return [(null, to, r.Places)];
        if (window == CopyWindow.버프막대) return [(null, to, r.Places)];
        List<(string?, ProfileEntry, bool)> entries = [];
        if (WindowCopy.ProfileWide(window))
        {
            entries.Add((null, to, false));
            if (!r.Places) return entries;
        }
        entries.Add((key, to.Classes?.GetValueOrDefault(key) ?? OverlayProfile.CloneEntry(to), r.Places));
        return entries;
    }

    /// <summary>단심's on switch and its 표시 안 함 are lists of 직업각인 kept in its look: each of <paramref name="targets"/> is in the
    /// list when the source 직업각인 is (<paramref name="has"/>); the rest of <paramref name="current"/> stays. 기본 as the source has no
    /// switch of its own: its list (<paramref name="all"/>) says.</summary>
    static HashSet<string> JudgmentKeys(WindowCopyRequest r, ProfileEntry source, IReadOnlyList<string> targets, IReadOnlyCollection<string> current,
        Func<JudgmentSettings, string?, bool> has, Func<JudgmentSettings, IEnumerable<string>?> all)
    {
        bool fromShared = r.FromClass == ClassProfiles.Template;
        if (fromShared && r.ToClass == ClassProfiles.Template) return [.. (source.Judgment is { } sj ? all(sj) : null) ?? []];
        var result = current.ToHashSet();
        foreach (var key in targets.Where(k => k != ClassProfiles.Template))
            if (source.Judgment is { } j && has(j, fromShared ? key : r.FromClass)) result.Add(key); else result.Remove(key);
        return result;
    }

    /// <summary>The 막대 of the 아덴 게이지 (splits, section colours, glow) go along between two profiles' same 직업각인 only.</summary>
    void CopyGaugeBars(WindowCopyRequest r, IReadOnlyList<string> targets)
    {
        if (r.FromProfile == r.ToProfile || OwnKey(r.FromClass) is not { } cls || !targets.Contains(cls)) return;
        var key = GaugeKeyOf(cls);
        var bars = Profiles[r.ToProfile].GaugeBars ??= [];
        if (Profiles[r.FromProfile].GaugeBars?.GetValueOrDefault(key) is { } own) bars[key] = Read<GaugeBarSettings>(Bytes(own))!;
        else bars.Remove(key);
    }

    /// <summary>버프 막대's hidden bars: the source 직업각인's in the source profile onto each target in the target profile
    /// (<see cref="OverlayProfile.HiddenBuffs"/>; the profile's copy kept for 되돌리기 holds them as they were).</summary>
    void CopyHiddenBuffs(WindowCopyRequest r, IReadOnlyList<string> targets, IReadOnlySet<CopyWindow> picked)
    {
        if (!picked.Contains(CopyWindow.버프막대)) return;
        var source = Profiles[r.FromProfile].HiddenBuffs?.GetValueOrDefault(r.FromClass)?.ToHashSet() ?? [];
        var into = Profiles[r.ToProfile].HiddenBuffs ??= [];
        foreach (var key in targets)
            if (source.Count > 0) into[key] = [.. source]; else into.Remove(key);
    }
}
