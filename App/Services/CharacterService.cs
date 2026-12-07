using System.IO;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App.Services;

/// <summary>Which character is active: auto-detected from the class emblem (PLAN §7 item 6), with the emblem learned
/// the first time a character is used. Also resolves that character's class data from Profiles/.</summary>
public sealed class CharacterService(Settings settings, string profilesDir)
{
    const double Match = 0.85;
    readonly IReadOnlyList<ClassInfo> _classes = ProfileLoader.LoadClasses(profilesDir);

    public static readonly string DefaultProfilesDir = Path.Combine(AppContext.BaseDirectory, "Profiles");

    public CharacterSettings? Active =>
        settings.ActiveCharacter is { } k && settings.Characters.TryGetValue(k, out var c) ? c : null;

    /// <summary>직업군 → 클래스 → 직업각인 names, in classes.json order.</summary>
    public IEnumerable<(string Family, IEnumerable<(string Class, IReadOnlyList<string> Subclasses)> Classes)> ClassTree =>
        _classes.GroupBy(c => c.Family).Select(f => (f.Key, f.Select(c => (c.Name, (IReadOnlyList<string>)[.. c.Subclasses.Keys]))));

    /// <summary>Every class, in classes.json order.</summary>
    public IReadOnlyList<ClassInfo> Classes => _classes;

    /// <summary>The supported 직업각인 and their features (설정 → 직업 인식), slots named by <paramref name="keyName"/>.</summary>
    public IReadOnlyList<SupportRow> Support(Func<SlotId, string> keyName) => ClassSupport.Rows(profilesDir, _classes, keyName);

    public ClassInfo? ActiveClass => Active is { } c ? _classes.FirstOrDefault(x => x.Name == c.Class) : null;

    /// <summary>The active 직업각인's 아덴 skill slots (its own, else its class's).</summary>
    public IReadOnlyCollection<SlotId> AdenSlots => ActiveClass?.AdenSlotsOf(Active?.Subclass) ?? [];

    /// <summary>The active 직업각인's role (발키리: 해방자 서포터, 빛의 기사 딜러).</summary>
    public Role Role => ActiveClass?.RoleOf(Active?.Subclass) ?? Role.딜러;

    /// <summary>How the active 직업각인's 아덴 skills show they lack the resource (case 2), or None.</summary>
    public DarkCue AdenDark => ActiveClass?.AdenDark(Active?.Subclass) ?? DarkCue.None;

    /// <summary>The active character's class number (ClassInfo.Id), 0 when none is picked.</summary>
    public int ClassId => ActiveClass?.Id ?? 0;

    /// <summary>The active 직업각인's "adenGauge" rule in classes.json, or null.</summary>
    public GaugeRule? GaugeRule => Active is { } c ? ActiveClass?.Subclasses.GetValueOrDefault(c.Subclass) : null;

    // ponytail: plain Dictionary, so every caller must be on the UI thread (설정 and Configure are); ConcurrentDictionary if that changes.
    readonly Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<CoreEffect>>> _cores = [];

    /// <summary>The active 직업각인's 코어 빌드 effects (Profiles/cores), empty when it has none. The file is read once per class
    /// (<see cref="CoreEffects.Load(string, string)"/> is uncached) and kept, never per frame or per cast.</summary>
    public IReadOnlyList<CoreEffect> ActiveCoreEffects => Active is { } c ? CoreEffectsOf(c.Class, c.Subclass) : [];

    /// <summary>A 직업각인's 코어 빌드 effects, active or not (설정 shows 편집 중's). Same once-per-class cache as
    /// <see cref="ActiveCoreEffects"/>.</summary>
    public IReadOnlyList<CoreEffect> CoreEffectsOf(string cls, string sub)
    {
        if (!_cores.TryGetValue(cls, out var bySub))
        {
            bySub = CoreEffects.Load(profilesDir, cls, out bool readFailed);
            // A read that failed (locked file) is tried again at the next call, not kept empty for the session.
            if (!readFailed) _cores[cls] = bySub;
        }
        return bySub.GetValueOrDefault(sub) ?? [];
    }

    /// <summary>The slots to read on every frame after a cast, from the active 직업각인's saved 코어 빌드: a fresh immutable list the
    /// engine keeps (it never reads <see cref="Settings.Cores"/>, which the UI thread edits). Empty when off or none apply.</summary>
    public IReadOnlyList<CoreWatch> CoreWatches => Active is { } c
        ? CoreEffects.Watches(settings.CoreOf(Settings.CharacterKey(c.Class, c.Subclass)), Role, ActiveCoreEffects)
        : [];

    (string?, string?) _gaugeFor;
    GaugeDef? _gauge;

    /// <summary>The active 직업각인's 아덴 게이지 (Profiles/aden), or null: none in classes.json, no definition, or a
    /// broken one (traced). Loaded once per 클래스·직업각인.</summary>
    public GaugeDef? Gauge
    {
        get
        {
            var key = (Active?.Class, Active?.Subclass);
            if (key != _gaugeFor) (_gaugeFor, _gauge) = (key, LoadGauge());
            return _gauge;
        }
    }

    string? _ringFor;
    RingDefs? _ring;

    /// <summary>The active class's ring (브레이커: 기력·충격), or null: none, or a broken definition (traced). Loaded once per class.</summary>
    public RingDefs? Ring
    {
        get
        {
            var cls = ActiveClass?.Name;
            if (cls != _ringFor) (_ringFor, _ring) = (cls, cls is null ? null : LoadRing(cls));
            return _ring;
        }
    }

    /// <summary>Whether <paramref name="cls"/> ships a ring (브레이커), whatever class is active: for 편집 중's settings.</summary>
    public bool HasRing(string cls) => GaugeLoader.RingFolders(profilesDir, cls) is not null;

    RingDefs? LoadRing(string cls)
    {
        if (GaugeLoader.RingFolders(profilesDir, cls) is not var (left, right)) return null;
        try { return new RingDefs(LoadDef(left), LoadDef(right)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[ring] {cls}: {ex.Message}");
            return null;
        }
    }

    static GaugeDef LoadDef(string dir) =>
        GaugeLoader.Parse(File.ReadAllText(Path.Combine(dir, GaugeLoader.JsonFile)), Platform.Png.Load(Path.Combine(dir, GaugeLoader.MaskFile)));

    GaugeDef? LoadGauge()
    {
        if (ActiveClass is not { } cls || Active is not { } c || cls.Subclasses.GetValueOrDefault(c.Subclass) is null
            || GaugeLoader.Folder(profilesDir, cls.Name, c.Subclass) is not { } dir) return null;
        try { return GaugeLoader.Parse(File.ReadAllText(Path.Combine(dir, GaugeLoader.JsonFile)), Platform.Png.Load(Path.Combine(dir, GaugeLoader.MaskFile))); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[gauge] {dir}: {ex.Message}");
            return null;
        }
    }

    bool _picked;

    /// <summary>Raised after <see cref="Pick"/>: the engine captures the emblem to learn it.</summary>
    public event Action? Picked;

    /// <summary>The user picked this character (tray, 설정 캐릭터, first run: all come here): it becomes active, and the next
    /// emblem capture is learned for it instead of switching back to a character whose emblem it resembles. Its 직업각인 is
    /// remembered for the class (Settings.SubclassHistory), unless it is <paramref name="guessed"/> (<see cref="NameSwitch"/>).</summary>
    public void Pick(string family, string className, string subclass, bool guessed = false)
    {
        settings.PickCharacter(family, className, subclass, remember: !guessed);
        settings.GuessedCharacter = guessed ? settings.ActiveCharacter : null;
        _picked = true;
        ForgetRequests();
        Picked?.Invoke();
    }

    /// <summary>기본 picked by hand (tray, 설정 캐릭터): no class until the next pick or 스킬창 다시 맞추기.</summary>
    public void PickDefault()
    {
        settings.ActiveCharacter = null;
        _picked = false;
        ForgetRequests();
    }

    string? _confirmed;   // the class the centre piece showed at the last detection

    /// <summary>Handles a freshly captured emblem: after a pick by hand it is learned for the picked character; else (스킬창
    /// 다시 맞추기) the character it confirms becomes active, or 기본 when none (<see cref="CharacterDetect"/>). Returns what
    /// changed, to tell the user, or null.</summary>
    public string? OnEmblem(Image emblem)
    {
        var bgra = Convert.ToBase64String(emblem.ToBytes());
        if (_picked)
        {
            // Picked from the tray because detection got it wrong: this emblem is the picked character's from now on.
            _picked = false;
            if (Active is { } picked) picked.EmblemBgra = bgra;
            return null;
        }
        _redetect = false;   // 스킬창 다시 맞추기 goes by the history
        if (settings.ClassDetect == ClassDetectMode.끄기) return null;   // the class only by picking
        var refs = _classEmblems ??= LoadClassEmblems();
        var shown = _confirmed = ClassEmblemMatcher.Shown(emblem, refs);
        bool Fits(string cls) => refs.Any(r => r.Class == cls) ? ClassEmblemMatcher.Other(emblem, cls, refs) is null : shown is null;
        var was = settings.ActiveCharacter;
        var now = CharacterDetect.Resolve(settings, _classes, Learned(emblem), Fits, shown, bgra);
        if (now == was) return null;
        return now is null ? "캐릭터를 인식하지 못해 기본으로 돌아갔습니다. 트레이나 설정 → 직업 인식에서 고를 수 있습니다." : $"캐릭터를 {Josa.By(now)} 바꿨습니다.";
    }

    /// <summary>The characters whose learned emblem matches <paramref name="emblem"/>, with the score.</summary>
    List<(string Key, double Score)> Learned(Image emblem)
    {
        var matches = new List<(string Key, double Score)>();
        foreach (var (key, c) in settings.Characters)
        {
            if (c.EmblemBgra is null) continue;
            if (Decode(c.EmblemBgra) is not { } known) { c.EmblemBgra = null; continue; }   // old format or damaged: learned again
            double score = EmblemMatcher.Similarity(emblem, known);
            if (score >= Match) matches.Add((key, score));
        }
        return matches;
    }

    string? _iconsFor;
    Dictionary<string, Image>? _icons;
    string? _missFor;   // the class the 초각스 misses below were counted for
    int _misses;
    // Ready 초각스 crops in a row unlike every icon of the class that mean another class is set: one can be a crop under
    // a window.
    const int MissesForMismatch = 2;

    /// <summary>Another class is set than the one played: the skill bar's centre piece shows another class (<see
    /// cref="ShownClass"/>), or the 초각스 icon was unlike every 직업각인 icon of the active class twice in a row. Cleared by a
    /// capture that agrees or by picking another class.</summary>
    public bool ClassMismatch => (_misses >= MissesForMismatch && _missFor == ActiveClass?.Name) || ShownClass is not null;

    List<ClassEmblem>? _classEmblems;
    string? _shown, _shownFor;   // the class the last emblem capture showed, when not the one set for it

    /// <summary>Another class than the one set, told by the skill bar's centre piece at the last emblem capture (스킬창 다시
    /// 맞추기 or a pick by hand), or null.</summary>
    public string? ShownClass => _shownFor == ActiveClass?.Name ? _shown : null;

    /// <summary>Checks a freshly captured emblem against each gauge class's centre piece (Profiles/aden/*/emblem_empty.png and
    /// emblem_full.png; ClassEmblemMatcher).</summary>
    public void CheckClass(Image emblem)
    {
        _classEmblems ??= LoadClassEmblems();
        (_shownFor, _shown) = (ActiveClass?.Name, ActiveClass is { } cls ? ClassEmblemMatcher.Other(emblem, cls.Name, _classEmblems) : null);
    }

    List<ClassEmblem> LoadClassEmblems()
    {
        var list = new List<ClassEmblem>();
        foreach (var dir in Directory.Exists(Path.Combine(profilesDir, "aden")) ? Directory.GetDirectories(Path.Combine(profilesDir, "aden")) : [])
        {
            string empty = Path.Combine(dir, "emblem_empty.png"), full = Path.Combine(dir, "emblem_full.png");
            if (!File.Exists(empty) || !File.Exists(full)) continue;
            try { list.Add(new ClassEmblem(Path.GetFileName(dir).Split('_')[0], Platform.Png.Load(empty), Platform.Png.Load(full))); }
            catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or UnauthorizedAccessException or ArgumentException)
            {
                System.Diagnostics.Trace.WriteLine($"[class] {dir}: {ex.Message}");
            }
        }
        return list;
    }

    /// <summary>The active class has an icon for every 직업각인 (Profiles/subclass) or a centre piece (Profiles/aden) or a 초각스 pool, so <see cref="ClassMismatch"/> can be told.</summary>
    public bool ClassCheckable => ActiveClass is { } cls
        && (cls.Subclasses.Keys.All(s => File.Exists(Path.Combine(profilesDir, "subclass", cls.Name, s + ".png")))
            || (_classEmblems ??= LoadClassEmblems()).Any(e => e.Class == cls.Name)
            || SkillLibrary.Shipped.Pool(cls.Name, SlotGroup.초각스).Any());   // SkillClassFinder tells the class from a 초각스

    /// <summary>Handles a ready 초각스 slot crop (스킬창 다시 맞추기): sets the 직업각인 its icon shows when that differs from
    /// the active character's; an icon unlike every 직업각인 of a class the centre piece didn't confirm is another class, so
    /// 기본. Returns what changed, to tell the user, or null. Only for a class with an icon for every 직업각인 in
    /// Profiles/subclass/&lt;클래스&gt;/<직업각인>.png.</summary>
    /// <param name="greyedSkills">The skill bar is greyed out (a town): the icon is compared by its shapes alone, and when that
    /// can't tell, its 일반 slots are looked for in each 직업각인's learned skills (SkillPool). Null in colour.</param>
    /// <param name="ready">The 일반 slots ready in this frame, in colour (null in 테스트 모드): a read that tells or registers the
    /// 직업각인 adds them to its pool (SkillPoolLearning, user 2026-12-07), so a greyed bar can be told later.</param>
    /// <remarks>Skipped for a class with a 직업각인 in the history or whose 직업각인 have the same skills, unless asked for
    /// (<see cref="RedetectSubclass"/>); a 직업각인 read, or confirmed, goes into the history.</remarks>
    public string? OnSubclassSlot(Image slot, IReadOnlyList<Image>? greyedSkills, IReadOnlyList<Image>? ready = null)
    {
        bool asked = _redetect, quiet = _quiet;   // quiet: 로딩 뒤 자동 감지, told only when the 직업각인 changes
        (_redetect, _quiet) = (false, false);
        if (Active is not { } c || ActiveClass is not { } cls) return null;
        if (_register) return Register(slot, greyedSkills is not null, cls, c.Subclass, ready);
        if (settings.ClassDetect == ClassDetectMode.끄기 && !asked) return null;
        bool greyed = greyedSkills is not null;
        // Kept only once loaded, so icons added (or a file unlocked) while running are picked up at the next capture.
        if (_iconsFor != cls.Name || _icons is null) (_iconsFor, _icons) = (cls.Name, LoadIcons(cls));
        if (!asked && (cls.SameSkills || cls.Remembered(settings.SubclassHistory) is not null))
        {
            // Not read for a change, but a colour 초각스 that shows the 직업각인 in use still fills its skill pool (a refit with
            // the 직업각인 remembered is the usual capture).
            if (ready is not null && !cls.SameSkills && _icons is not null && SubclassMatcher.Match(slot, _icons, false).Name == c.Subclass) Learn(cls, c.Subclass, ready);
            return null;
        }
        // ponytail: Pick runs here on the UI thread (about 25 ms, once per 스킬창 다시 맞추기); Task.Run if it shows.
        string? sub = null;
        if (_icons is not null)
        {
            (sub, bool unlike) = SubclassMatcher.Match(slot, _icons, greyed);
            if (!quiet) (_missFor, _misses) = (cls.Name, unlike ? (_missFor == cls.Name ? _misses + 1 : 1) : 0);   // 자동 감지 warns of nothing
            // Asked for (직업각인 다시 읽기) the class stands: an unlike icon is one it can't tell.
            if (unlike && !asked && _confirmed != cls.Name)
            {
                settings.ActiveCharacter = null;
                return "초각스 아이콘이 고른 클래스와 달라 기본으로 돌아갔습니다. 트레이나 설정 → 직업 인식에서 고를 수 있습니다.";
            }
        }
        if (sub is null && greyedSkills is not null) sub = SkillPool.Pick(greyedSkills, _skills.Load(cls.Name, cls.Subclasses.Keys));
        OrbAsked = sub is null && OrbHue.For(cls.Name) is not null;   // 성운멸쇄권 (both 직업각인's): the orb's colour tells
        if (sub is null)
        {
            if (!asked || quiet) return null;
            string kept = _icons is null && !greyed ? $"{cls.Name}의 초각스 아이콘이 없어 직업각인을 읽을 수 없습니다. 직업각인은 {Josa.Object(c.Subclass)} 그대로 씁니다."
                : $"직업각인을 알아보지 못해 {Josa.Object(c.Subclass)} 그대로 씁니다.";
            return OrbAsked ? $"{kept} 아덴 게이지가 {OrbHue.MinFill * 100:0}% 넘게 차면 게이지 색으로 직업각인을 정합니다." : kept;
        }
        if (!greyed) Learn(cls, sub, ready);   // told by its 초각스 in colour (SkillPool.Pick only answers a greyed bar)
        if (sub != c.Subclass) return Detected(sub);
        settings.SubclassHistory[cls.Name] = sub;
        settings.GuessedCharacter = null;
        return asked && !quiet ? $"직업각인은 {Josa.Subject(sub)} 맞습니다." : null;
    }

    bool _redetect, _quiet, _register;

    /// <summary>직업각인 다시 읽기: the next ready 초각스 is read past the history. Returns why it can't be (no class, or a class whose
    /// 직업각인 have the same skills), or null when the engine should capture it.</summary>
    public string? RedetectSubclass()
    {
        if (ActiveClass is not { } cls) return NoSubclass;
        if (cls.SameSkills) return SameSkillsNote;
        (_redetect, _quiet, _register, _watchTries) = (true, false, false, 0);
        return null;
    }

    /// <summary>Drops a 직업각인 read asked for (다시 감지, 자동 감지, 등록) and not captured yet: a pick or a refit came first.</summary>
    /// <summary>Leaving 테스트 모드: nothing read or picked on the video carries over to the game (a pick's emblem to learn, the
    /// class the video showed, pending detections).</summary>
    public void ForgetTest()
    {
        (_picked, _confirmed) = (false, null);
        ForgetRequests();
    }

    public void ForgetRequests() => (_redetect, _quiet, _register, _watchTries, _subclassOnly, OrbAsked) = (false, false, false, 0, false, false);

    /// <summary>클래스 인식 자동: the 초각스 about to be handled is read as by 직업각인 다시 읽기, but only the 직업각인 changes and only a
    /// change is told. Only for a class with an icon for every 직업각인 (shipped or 직업각인 등록).</summary>
    void ReadSubclassQuietly()
    {
        if (ActiveClass is not { SameSkills: false } cls || Active is not { Subclass.Length: > 0 }) return;
        if (_iconsFor != cls.Name || _icons is null) (_iconsFor, _icons) = (cls.Name, LoadIcons(cls));
        if (_icons is not null) (_redetect, _quiet) = (true, true);
    }

    int _watchTries;
    bool _subclassOnly;

    /// <summary>클래스 인식 자동 is waiting on a ready 초각스.</summary>
    public bool Watching => _watchTries > 0;

    /// <summary>The bar came back (ClassDetect.OnBarBack): the next ready 초각스 is read for the class, or with
    /// <paramref name="subclassOnly"/> (in a dungeon) for the 직업각인 only. False while a request of the user's waits for it.
    /// Returns true when the engine should capture it.</summary>
    public bool WatchClass(bool subclassOnly = false)
    {
        if (subclassOnly && Watching) _subclassOnly = true;   // entering a dungeon: a running watch no longer switches the class
        if (_register || _redetect) return false;
        (_watchTries, _subclassOnly) = (subclassOnly ? ClassDetect.MaxSubclassTries : ClassDetect.MaxTries, subclassOnly);
        return true;
    }

    /// <summary>The 초각스 captured now goes to <see cref="SkillClassFinder"/>: 자동's watch, or 스킬창 다시 맞추기 for a class its centre piece
    /// didn't tell. Not for 직업각인 다시 읽기 or 등록, and not with 끄기. <paramref name="notACharacter"/>: 테스트 모드's video.</summary>
    public bool ClassSearchDue(bool notACharacter) => settings.ClassDetect != ClassDetectMode.끄기 && !notACharacter && !_register
        && (Watching || (!_redetect && _confirmed != ActiveClass?.Name));

    /// <summary>Acts on a read: switches to a class told surely and says so (null: no change), and sets up the 직업각인 read that
    /// follows. Unsure keeps the class; with tries left <see cref="Watching"/> stays on for another read.</summary>
    public string? OnClassFound(SkillClassFinder.Found found, SkillClassFinder.Verdict slots, bool greyed)
    {
        bool watch = Watching;
        var active = ActiveClass?.Name;
        var pick = watch && _subclassOnly ? null : ClassDetect.Switch(found, slots, active, greyed);   // in a dungeon the class stands
        if (found.Class is not null && (pick is not null || found.Class == active)) _confirmed = found.Class;   // the 초각스 read won't call it another class
        bool waits = watch && ClassDetect.WaitsForColour(found, pick, active, Active?.Subclass, greyed);
        _watchTries = watch ? ClassDetect.TriesLeft(_watchTries, _subclassOnly, found, pick, active, Active?.Subclass, greyed) : 0;
        if (waits) _subclassOnly = true;   // waiting for colour reads the 직업각인 only: it may end inside a dungeon
        string? note = null;
        if (pick is not null && _classes.FirstOrDefault(c => c.Name == pick.Class) is { } cls)
        {
            string? known = pick.Subclass is { } s && cls.Subclasses.ContainsKey(s) ? s : null;
            string sub = known ?? cls.Remembered(settings.SubclassHistory) ?? cls.Subclasses.Keys.First();
            settings.PickCharacter(cls.Family, cls.Name, sub, remember: known is not null);
            settings.GuessedCharacter = null;
            OrbAsked = known is null && OrbHue.For(cls.Name) is not null;   // switched by 성운멸쇄권: the orb's colour tells the 직업각인
            note = $"클래스를 {cls.Name} · {Josa.By(sub)} 바꿨습니다.";
        }
        else if (ActiveClass is { } same && same.Name == active)
        {
            // Same class: a 직업각인 the read tells (권왕파천무 → 수라의길) is applied; one it can't tell (브레이커 has no 초각스 icons,
            // 성운멸쇄권 is shared) asks the orb's colour.
            // Not on a greyed bar (its fast path has no lead check) and not for shared skills.
            if (!greyed && !same.SameSkills && ClassDetect.NewSubclass(found, active, Active?.Subclass) is { } s && same.Subclasses.ContainsKey(s))
                note = Detected(s);   // remembers it in SubclassHistory
            else if (ClassDetect.AskOrb(found, active, OrbHue.For(active) is not null)) OrbAsked = true;
        }
        if (watch) ReadSubclassQuietly();
        return note;
    }

    /// <summary>직업각인 등록: the next ready 초각스 is saved as the active 직업각인's icon (SubclassIconStore), for a class shipped
    /// without one. Returns why it can't be, or null when the engine should capture it.</summary>
    public string? RegisterSubclass()
    {
        if (Active is not { Subclass.Length: > 0 } || ActiveClass is null) return NoSubclass;
        (_register, _redetect, _quiet, _watchTries) = (true, false, false, 0);
        return null;
    }

    string Register(Image slot, bool greyed, ClassInfo cls, string sub, IReadOnlyList<Image>? ready)
    {
        _register = false;
        if (greyed) return "스킬창이 회색입니다. 스킬을 쓸 수 있는 곳(마을 밖)에서 다시 누르세요.";
        try { _subclassIcons.Save(cls.Name, sub, SubclassMatcher.Art(slot)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[subclass] register: {ex.Message}");
            return "직업각인 아이콘을 저장하지 못했습니다: " + ex.Message;
        }
        _icons = null;   // loaded again at the next read
        Learn(cls, sub, ready);
        settings.SubclassHistory[cls.Name] = sub;
        settings.GuessedCharacter = null;
        var missing = cls.Subclasses.Keys.Where(s => s != sub && !HasIcon(cls, s)).ToList();
        return missing.Count == 0 ? $"{cls.Name} · {sub}의 초각스 아이콘을 등록했습니다. 이제 직업각인을 알아볼 수 있습니다."
            : $"{cls.Name} · {sub}의 초각스 아이콘을 등록했습니다. {string.Join(", ", missing)}도 등록하면 직업각인을 알아볼 수 있습니다.";
    }

    readonly SubclassIconStore _subclassIcons = new(SubclassIconStore.DefaultDir);

    bool HasIcon(ClassInfo cls, string sub) =>
        File.Exists(Path.Combine(profilesDir, "subclass", cls.Name, sub + ".png")) || _subclassIcons.Load(cls.Name, [sub]).Count > 0;

    /// <summary>Why the active class's 직업각인 is only picked by hand, or null.</summary>
    public string? SameSkillsNote => ActiveClass is { SameSkills: true } ? SameSkills : null;
    const string SameSkills = "두 직업각인의 스킬이 같아 알아볼 수 없습니다. 마지막으로 고른 직업각인을 씁니다. 트레이나 설정 → 직업 인식에서 바꿀 수 있습니다.";

    /// <summary>A 직업각인 read asked for (refit, 다시 읽기, 클래스 인식 자동) couldn't tell it, and the class's orb colour can
    /// (<see cref="OrbHue.For"/>, 브레이커's 성운멸쇄권): the engine reads the orb until <see cref="OnOrbSubclass"/> uses it up. Never on
    /// its own (detection.md): a pick by hand or a new request drops it.</summary>
    public bool OrbAsked { get; private set; }

    /// <summary>The orb's colour told <paramref name="sub"/> (Engine.OrbSubclassSeen, 브레이커): set it when it differs, once per
    /// <see cref="OrbAsked"/>. Returns what changed, to tell the user, or null.</summary>
    public string? OnOrbSubclass(string sub)
    {
        if (!OrbAsked) return null;
        OrbAsked = false;
        if (Active is not { } c || ActiveClass is not { } cls || !cls.Subclasses.ContainsKey(sub)) return null;
        settings.SubclassHistory[cls.Name] = sub;
        settings.GuessedCharacter = null;
        return sub == c.Subclass ? null : Detected(sub);
    }

    string Detected(string sub)
    {
        settings.DetectedSubclass(sub);
        settings.GuessedCharacter = null;
        return $"직업각인을 {Josa.By(sub)} 바꿨습니다.";
    }

    readonly SkillPoolStore _skills = new(SkillPoolStore.DefaultDir);
    readonly object _skillsLock = new();
    const string NoSubclass = "캐릭터와 직업각인을 먼저 고르세요 (트레이나 설정 → 직업 인식).";

    /// <summary>스킬 등록, behind the scenes (user, 2026-12-07): a 초각스 read in colour told or registered <paramref name="sub"/>,
    /// so the 일반 slots ready in that frame go into its pool (SkillPoolStore keeps only skills it hasn't got). Nothing is told;
    /// a failure to save is only traced, and the next read tries again.</summary>
    void Learn(ClassInfo cls, string sub, IReadOnlyList<Image>? ready)
    {
        if (!SkillPoolLearning.Due(cls.SameSkills, ready)) return;   // ready is null from a greyed bar or 테스트 모드 (SkillPoolLearning.Offered)
        string name = cls.Name;
        // Off the UI thread: the pool is loaded, compared (SkillPool.Fresh) and new skills written. A read of the pool meanwhile
        // (a greyed bar's SkillPool.Pick) skips a file still being written (SkillPoolStore.LoadOne).
        _ = Task.Run(() =>
        {
            try
            {
                int added, total;
                lock (_skillsLock) (added, total) = _skills.Add(name, sub, ready!);   // two reads close together don't both add a skill
                if (added > 0) System.Diagnostics.Trace.WriteLine($"[skills] {name} · {sub}: +{added} (pool {total})");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine($"[skills] {ex.Message}"); }
        });
    }

    Dictionary<string, Image>? LoadIcons(ClassInfo cls)
    {
        var dir = Path.Combine(profilesDir, "subclass", cls.Name);
        try
        {
            var files = cls.Subclasses.Keys.ToDictionary(s => s, s => Path.Combine(dir, s + ".png"));
            var missing = files.Where(f => !File.Exists(f.Value)).Select(f => f.Key).ToList();
            if (missing.Count == 0) return files.ToDictionary(f => f.Key, f => Platform.Png.Load(f.Value));
            // 직업각인 등록 fills in what isn't shipped; matched only once every 직업각인 has one, or another is "unlike".
            var registered = _subclassIcons.Load(cls.Name, missing);
            if (registered.Count == missing.Count)
                return files.Where(f => !missing.Contains(f.Key)).ToDictionary(f => f.Key, f => Platform.Png.Load(f.Value))
                    .Concat(registered).ToDictionary(kv => kv.Key, kv => kv.Value);
            // None at all is a class without icons yet; some is a misnamed or lost file.
            if (missing.Count < files.Count) System.Diagnostics.Trace.WriteLine($"[subclass] {dir}: no icon for {string.Join(", ", missing)}");
            return null;
        }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"[subclass] {dir}: {ex.Message}");
            return null;
        }
    }

    static Image? Decode(string s)
    {
        try { return Image.FromBytes(Convert.FromBase64String(s)); }
        catch (FormatException) { return null; }
    }
}
