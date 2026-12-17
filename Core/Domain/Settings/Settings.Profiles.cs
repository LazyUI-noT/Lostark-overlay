using System.Text.Json;

namespace GaugeOverlay.Core.Domain;

/// <summary>프로필 1–5, and inside each the places and looks per 클래스 · 직업각인 (class-profiles.plan.md).</summary>
public sealed partial class Settings
{
    /// <summary>After the character changed: when the played 클래스 · 직업각인 (<see cref="ClassProfiles.LookKey"/>) is
    /// another than the one the live values hold (<see cref="PlaceKey"/>), keeps them as that one's in the active profile and
    /// puts the new one's on (the profile's shared ones where it has none). True when it changed.</summary>
    public bool SyncClass()
    {
        var key = ClassProfiles.LookKey(this);
        if (key == PlaceKey) return false;
        if (ActiveProfile >= 0 && ActiveProfile < Profiles.Count)
        {
            var profile = Profiles[ActiveProfile];
            profile.Keep(PlaceKey, this);
            profile.EntryOf(key).ApplyTo(this);
        }
        PlaceKey = key;
        return true;
    }

    /// <summary>What 설정 edits for 편집 중 = <paramref name="key"/> (edit-follows-pick.plan.md): null when it is the played
    /// 직업각인 (edit the live values), else a copy of these settings holding <paramref name="key"/>'s places and looks in the
    /// active profile (기본 = <see cref="ClassProfiles.Template"/> or null: the shared ones). Hand edits back with
    /// <see cref="KeepEdit"/>.</summary>
    public Settings? EditTarget(string? key)
    {
        key = EntryKey(key);
        if (key == PlaceKey || ActiveProfile < 0 || ActiveProfile >= Profiles.Count) return null;
        var profile = Profiles[ActiveProfile];
        profile.Keep(PlaceKey, this);   // unkept live edits first, so the copy shows what is stored
        var target = Data.SettingsStore.Copy(this);
        profile.EntryOf(key).ApplyTo(target);
        // Not in an entry, so 설정 edits them on the live settings: one per profile (버프 막대, 파티원 창) or per class (칸 옵션,
        // 게이지 막대). Shared, the copy's canvas draws and drags those edits.
        // 파티원 모양's 모든 파티원 rows are the entry's (ProfileEntry.Peers), so the copy keeps its own for them.
        target.PeerParty = target.Party;
        (target.Buffs, target.Party, target.Classes, target.GaugeBars, target.Durability) = (Buffs, Party, Classes, GaugeBars, Durability);
        target.NonCombat = NonCombat;   // one for all (user, 2026-12-06): the copy's canvas moves the live one
        target.Notices = Notices;   // 알림 오버레이: one for all too
        (target.SupportHp, target.Ring) = (SupportHp, Ring);   // one for all (체력 창, 전투자원 창): 설정 edits the live ones, the copy's canvas draws them
        return target;
    }

    /// <summary>On 설정's edit copy (<see cref="EditTarget"/>): the copy's own party settings, holding 편집 중's 모든 파티원 look
    /// (<see cref="PeerLooks"/>) while <see cref="Party"/> is the live one. Null on the live settings: <see cref="Party"/> holds it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PartySettings? PeerParty { get; internal set; }

    /// <summary>Where the 모든 파티원 look is read and written on these settings.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PartySettings PeerLook => PeerParty ?? Party;

    /// <summary>Stores <paramref name="target"/>'s places and looks as <paramref name="key"/>'s in the active profile. The
    /// party windows and 버프 막대 stay the live ones (설정 edits those on these settings). Editing 기본 while the played
    /// 직업각인 follows it puts the change on screen too.</summary>
    public void KeepEdit(string? key, Settings target)
    {
        key = EntryKey(key);
        if (ActiveProfile < 0 || ActiveProfile >= Profiles.Count) return;
        if (key == PlaceKey)
        {
            // The class became the played one since the copy was made: its edit goes on screen, not lost.
            OwnEntry(target).ApplyTo(this);
            return;
        }
        var profile = Profiles[ActiveProfile];
        profile.Keep(PlaceKey, this);
        bool liveFollows = key is null && profile.EntryOf(PlaceKey) == profile;
        profile.KeepEdit(key, target, this);
        if (liveFollows) profile.ApplyTo(this);
    }

    /// <summary>설정's 칸 개별 이동 and 배치 row: <paramref name="copy"/> is 편집 중's copy (<see cref="EditTarget"/>), null when the
    /// live settings are edited.</summary>
    public void SetFreePlacement(Settings? copy, bool free) => (copy ?? this).Overlay.FreePlacement = free;

    /// <summary>Before 칸 배치 기본값으로: 배치 stays as <paramref name="key"/>'s boxes were drawn, also when it was never set
    /// (<see cref="ClassProfiles.IsFree(Settings, string?)"/> reads saved cells, which the reset removes).</summary>
    public void KeepFreePlacement(Settings? copy, string? key) => (copy ?? this).Overlay.FreePlacement ??= ClassProfiles.IsFree(copy ?? this, key);

    /// <summary>설정's canvas shows the 미터기 as on: 읽기 (one for all, the live one) and 편집 중's 표시
    /// (<paramref name="copy"/>; null: the live settings are edited).</summary>
    public bool CanvasMeterShown(Settings? copy) => Meter.On && (copy ?? this).Meter.Show;

    static string? EntryKey(string? key) => key is ClassProfiles.Template ? null : key;

    /// <summary><paramref name="target"/>'s places and looks, with the one-per-profile ones (버프 막대, 줄 수 창, 디버프 숨김)
    /// taken from these live settings, which 설정 edits.</summary>
    ProfileEntry OwnEntry(Settings target)
    {
        var (own, live) = (new ProfileEntry(), new ProfileEntry());
        own.CaptureFrom(target);
        live.CaptureFrom(this);
        own.TakeProfileWide(live);
        return own;
    }

    /// <summary>Brings what 설정 edits on these live settings (타이머 크기, 미터기 수치, 줄 수 창, 디버프 숨김 …) into
    /// <paramref name="target"/> (<see cref="EditTarget"/>), so the canvas drawing it shows them; its own places and looks
    /// stay. In place: 설정's rows hold <paramref name="target"/>'s objects (암수, 단심, 디버프 칸).</summary>
    /// <remarks>ponytail: copies only plain values of the windows' settings; a live-only list or dictionary stays as the
    /// copy had it (none is drawn from the copy today).</remarks>
    public void MirrorLive(Settings target)
    {
        var own = OwnEntry(target);
        CopyPlain(Overlay, target.Overlay);
        CopyPlain(Meter, target.Meter);
        CopyPlain(Raids, target.Raids);
        CopyPlain(Debuffs, target.Debuffs);
        CopyPlain(Gauge, target.Gauge);
        var (amsu, judgment, boxes) = (target.Amsu, target.Judgment, target.Debuffs.Boxes);
        own.ApplyTo(target);
        (target.Amsu, target.Judgment, target.Debuffs.Boxes) = (amsu, judgment, boxes);
        target.Durability = Durability;   // one per profile (same shared live object as Buffs)
        target.NonCombat = NonCombat;   // the same values, the rows' objects
        target.Notices = Notices;
        (target.SupportHp, target.Ring) = (SupportHp, Ring);
    }

    static void CopyPlain<T>(T from, T to) where T : class
    {
        foreach (var p in typeof(T).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if (p is { CanRead: true, CanWrite: true } && p.GetIndexParameters().Length == 0
                && (p.PropertyType.IsValueType || p.PropertyType == typeof(string)))
                p.SetValue(to, p.GetValue(from));
    }

    /// <summary>Keeps the current places, looks and 게이지 bars in the active profile and puts back <paramref name="index"/>'s
    /// for the played class. The same or a missing profile changes nothing.</summary>
    public void SwitchProfile(int index)
    {
        if (index == ActiveProfile || index < 0 || index >= Profiles.Count) return;
        if (ActiveProfile >= 0 && ActiveProfile < Profiles.Count) KeepLive(Profiles[ActiveProfile]);
        PutOn(Profiles[index]);
        ActiveProfile = index;
    }

    void KeepLive(OverlayProfile p)
    {
        p.Keep(PlaceKey, this);
        p.GaugeBars = OverlayProfile.CloneBars(GaugeBars);
        p.Shown = ClassShow.Snapshot(Classes);
        p.SupportModes = new(SupportHp.Modes ?? []);
        p.HiddenBuffs = HiddenBuffsNow();
        p.MeterSkills = MeterSkillsNow();
        p.Appearance = MineLook.Snapshot(Classes);
    }

    void PutOn(OverlayProfile p)
    {
        p.Apply(PlaceKey, this);
        GaugeBars = OverlayProfile.CloneBars(p.GaugeBars ?? GaugeBars);   // none (a hand-built Settings): the live ones stay
        if (p.Shown is not null) ClassShow.Apply(Classes, p.Shown);
        if (p.SupportModes is not null) SupportHp.Modes = new(p.SupportModes);
        if (p.HiddenBuffs is not null) PutHiddenBuffs(p.HiddenBuffs);
        if (p.MeterSkills is not null) PutMeterSkills(p.MeterSkills);
        if (p.Appearance is not null) MineLook.Apply(Classes, p.Appearance);
    }

    /// <summary>The live hidden buff bars per 직업각인 (the active profile's), as <see cref="OverlayProfile.HiddenBuffs"/> keeps them.</summary>
    internal Dictionary<string, HashSet<BuffKind>> HiddenBuffsNow() =>
        CharacterWindows.Where(w => w.Value is { Buffs.Count: > 0 }).ToDictionary(w => w.Key, w => w.Value.Buffs.ToHashSet());

    /// <summary>A profile's hidden buff bars on the live <see cref="CharacterWindows"/>; the rest of each entry (the meter's
    /// skill, the timeline's) stays.</summary>
    void PutHiddenBuffs(Dictionary<string, HashSet<BuffKind>> hidden)
    {
        foreach (var w in CharacterWindows.Values.Where(w => w is not null)) w.Buffs = [];
        foreach (var (key, buffs) in hidden.Where(h => h.Value is { Count: > 0 })) ClassProfiles.EditWindows(this, key).Buffs = [.. buffs];
    }

    /// <summary>The live 스킬 사용 횟수 picks per 직업각인 (the active profile's), as <see cref="OverlayProfile.MeterSkills"/> keeps them.</summary>
    internal Dictionary<string, MeterSkillPick> MeterSkillsNow() =>
        CharacterWindows.Where(w => w.Value is { } c && (c.MeterSkill is not null || c.MeterSkillName is not null || c.SkillFollowsRange is not null))
            .ToDictionary(w => w.Key, w => new MeterSkillPick(w.Value.MeterSkill, w.Value.MeterSkillName, w.Value.SkillFollowsRange));

    /// <summary>A profile's 스킬 사용 횟수 picks on the live <see cref="CharacterWindows"/>; hidden bars and the timeline's skill stay.</summary>
    void PutMeterSkills(Dictionary<string, MeterSkillPick> picks)
    {
        foreach (var w in CharacterWindows.Values.Where(w => w is not null)) (w.MeterSkill, w.MeterSkillName, w.SkillFollowsRange) = (null, null, null);
        foreach (var (key, pick) in picks.Where(p => p.Value is not null))
        {
            var w = ClassProfiles.EditWindows(this, key);
            (w.MeterSkill, w.MeterSkillName, w.SkillFollowsRange) = (pick.Skill, pick.Name, pick.FollowsRange);
        }
    }

    /// <summary>An older file's 이 캐릭터에서 숨김 for the 미터기 (<see cref="Domain.CharacterWindows.Meter"/>, per 직업각인 for all profiles)
    /// becomes 표시 안 함 for each 클래스 · 직업각인 it hid, in every profile (user, 2026-12-02: the 숨기기 row goes). A 개별 key's switch
    /// is cleared once moved. A class key's stays, with the 직업각인 it went to (<see cref="Domain.CharacterWindows.MeterMovedTo"/>), so a
    /// 직업각인 first seen later gets it too (at load and on <see cref="PickCharacter"/>), and a later 켜기 is never undone. 기본 (no class
    /// known) has no 직업각인 entry to carry it: it is dropped.</summary>
    [SettingsMigration("0.30", "an older file's 미터기 숨김 into each 직업각인's 표시", Pivot = "0.31")]
    internal void MoveMeterHiding()
    {
        foreach (var (hiddenKey, w) in CharacterWindows.Where(w => w.Value is { Meter: true }).ToList())
        {
            if (hiddenKey == ClassProfiles.Template) { w.Meter = false; continue; }
            bool classKey = !hiddenKey.Contains(ClassProfiles.SubclassSeparator);
            var keys = Characters.Where(c => c.Value is { Class: { } cls, Subclass: not null }
                    && (ClassProfiles.IsOwn(this, c.Key) && c.Key.Contains(ClassProfiles.SubclassSeparator) ? c.Key : cls) == hiddenKey
                    && w.MeterMovedTo?.Contains(c.Key) != true)
                .Select(c => c.Key).ToList();
            foreach (var key in keys) HideMeterFor(key);
            if (!classKey) { if (keys.Count > 0) w.Meter = false; }
            else if (keys.Count > 0) (w.MeterMovedTo ??= []).UnionWith(keys);
        }
    }

    /// <summary>표시 안 함 for <paramref name="key"/> in every profile.</summary>
    void HideMeterFor(string key)
    {
        for (int i = 0; i < Profiles.Count; i++)
        {
            var profile = Profiles[i];
            var entry = profile.Classes?.GetValueOrDefault(key) ?? OverlayProfile.CloneEntry(profile);
            entry.Meter = (entry.Meter ?? MeterLooks.Of(Meter)) with { Show = false };
            profile.PutEntry(key, entry);
            if (i == ActiveProfile && key == PlaceKey) Meter.Show = false;
        }
    }

    /// <summary>The 미터기 turned on from 끄기 only for a read (the 표시 map's 전분 and 전투 기록 switches): 표시 안 함 for every 직업각인 in
    /// every profile, as it was while 표시 was one for all (before 2026-12-02), so no window shows that the user didn't ask for.</summary>
    public void MeterOnHidden()
    {
        Meter.SetMode(ThreeWay.표시안함);
        foreach (var e in Profiles.SelectMany(p => p.Entries()).Where(e => e.Meter is not null)) e.Meter = e.Meter! with { Show = false };
    }

    /// <summary>모든 프로필에 적용: <paramref name="look"/>'s live value into every profile and every class in it, once (user,
    /// 2026-11-13: a button, not a shared mark). Each keeps its own afterwards; window spots and sizes aren't touched.</summary>
    public void ApplyLookToAll(LookGroup look)
    {
        foreach (var e in Profiles.SelectMany(p => p.Entries())) TakeLookKeepingSpot(e, look, this);
    }

    /// <summary>A new install (no settings file; user, 2026-12-07): 프로필 1 is the shipped look <paramref name="preset"/>
    /// (Profiles/preset-profile1.json, the developer's own 프로필 1) and is on screen; 프로필 2–5 keep the defaults. Without a
    /// preset (missing or unreadable file) every profile is the default, as before. An existing file never takes it.</summary>
    public static Settings NewInstall(OverlayProfile? preset, IEnumerable<string>? defaultJudgment = null)
    {
        var s = new Settings();
        if (defaultJudgment is not null) s.Judgment.Characters = [.. defaultJudgment];
        if (preset is null) return s;
        s.FillProfiles();      // 프로필 2–5 take today's defaults before the preset goes on screen
        preset.ShotSlot = 0;   // the image slots belong to this PC; slot 0 is empty on a new install
        s.Profiles[0] = preset;
        s.ActiveProfile = 0;
        s.PutOn(preset);
        if (defaultJudgment is not null)
        {
            s.Judgment.Characters = [.. defaultJudgment];
            foreach (var e in s.Profiles.SelectMany(p => p.Entries()))
                if (e.Judgment is not null) e.Judgment.Characters = [.. defaultJudgment];
        }
        s.FillProfiles();
        return s;
    }

    /// <summary>Every profile filled and repaired after a load (<c>SettingsStore.Normalize</c>, <see cref="OverlayProfile.Repair"/>).</summary>
    internal void FillProfiles()
    {
        for (int i = 0; i < Profiles.Count; i++) Profiles[i].Repair(this, i == ActiveProfile);
    }

    /// <summary>프로필 복사: the active profile, as it is now, into <paramref name="to"/>, its image slot pick too
    /// (the slots' pictures stay). The active or a missing profile changes nothing (false).</summary>
    public bool CopyProfile(int to) => CopyProfile(ActiveProfile, to);

    /// <summary>프로필 <paramref name="from"/> (as it is now, the active one included) into <paramref name="to"/>, every class's
    /// entry, 게이지 bars and image slot pick too (the slots' pictures stay). Into the active one it is put on
    /// screen at once. The same or a missing profile changes nothing (false).</summary>
    public bool CopyProfile(int from, int to)
    {
        if (from == to || from < 0 || from >= Profiles.Count || to < 0 || to >= Profiles.Count) return false;
        if (from == ActiveProfile) KeepLive(Profiles[from]);
        var copy = JsonSerializer.Deserialize<OverlayProfile>(JsonSerializer.SerializeToUtf8Bytes(Profiles[from], Data.SettingsStore.Json), Data.SettingsStore.Json)!;
        Profiles[to] = copy;
        if (to == ActiveProfile) PutOn(copy);
        return true;
    }
}
