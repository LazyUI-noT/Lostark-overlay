using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>Reads and writes <see cref="Settings"/> as indented JSON (PLAN §6). Saves are atomic: write
/// settings.json.tmp, then swap it in with File.Replace, keeping the previous file as settings.json.bak.</summary>
public sealed class SettingsStore(string path, string? screensDir = null)
{
    public static string DefaultPath { get; } =
        System.IO.Path.Combine(AppPaths.Roaming, "settings.json");

    /// <summary>Enum names (Korean) as keys and values; missing properties and dictionary entries keep their
    /// defaults (Populate), so a file from an older version loads with the new settings at default.</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,   // Overlay.Left/Top = NaN
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
    };

    public string Path { get; } = path;

    /// <summary>The look a new install starts with as 프로필 1 (<see cref="Settings.NewInstall"/>), shipped beside the exe.</summary>
    public static string PresetPath { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "Profiles", "preset-profile1.json");

    /// <summary>The shipped 프로필 1, or null when the file is missing or unreadable (a new install then starts on the defaults).</summary>
    public static OverlayProfile? LoadPreset(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<OverlayProfile>(File.ReadAllText(file), Json) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    /// <summary>All non-support "클래스 · 직업각인" keys from <c>classes.json</c> (단심 default on for dealers, off for supports).</summary>
    public static IReadOnlyList<string>? LoadDealerJudgmentKeys(string profilesDir)
    {
        try
        {
            return [.. ProfileLoader.LoadClasses(profilesDir)
                .SelectMany(c => c.Subclasses.Keys
                    .Where(sub => c.RoleOf(sub) != Role.서포터)
                    .Select(sub => Settings.CharacterKey(c.Name, sub)))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return null; }
    }

    /// <summary>A copy sharing nothing with <paramref name="s"/>.</summary>
    public static Settings Copy(Settings s) => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(s, Json), Json) ?? new Settings();

    /// <summary>[Test]'s file, beside settings.json: 테스트 모드's own options and places.</summary>
    public static string TestPath { get; } = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(DefaultPath)!, "settings.test.json");
    private string Tmp => Path + ".tmp";
    private string Bak => Path + ".bak";

    /// <summary>Loads settings.json, else settings.json.bak, else defaults. <paramref name="wasReset"/> is true
    /// when a file existed but neither could be parsed, so the UI shows its one "settings were reset" notice; the
    /// unparsable files are first copied to &lt;name&gt;.broken-&lt;time&gt;, so the next save loses nothing.
    /// A file that stays locked (antivirus, backup, another instance) is retried briefly, then the IOException is
    /// thrown rather than starting from defaults that would overwrite it.</summary>
    public Settings Load(out bool wasReset)
    {
        wasReset = false;
        var broken = new List<string>();
        foreach (var file in new[] { Path, Bak })
        {
            if (!File.Exists(file)) continue;
            string text = Retry(() => File.ReadAllText(file));
            try
            {
                if (JsonSerializer.Deserialize<Settings>(text, Json) is { } s)
                {
                    (s.FileVersion, s.Version) = (s.Version, Settings.CurrentVersion);
                    if (s.FileVersion >= 5) (s.DemColorMoved, s.SlotsMigrated, s.ReadsShared) = (true, true, true);   // format 5 is past the frozen 0.31 steps, whatever a hand edit left of their flags
                    var loaded = Normalize(s);
                    MovePictures(loaded);
                    return loaded;
                }
            }
            catch (Exception e) when (e is JsonException or NotSupportedException) { }
            broken.Add(file);
        }
        if (broken.Count == 0) return Settings.NewInstall(LoadPreset(PresetPath), LoadDealerJudgmentKeys(System.IO.Path.GetDirectoryName(PresetPath)!));   // a new install: 프로필 1 is the shipped look

        wasReset = true;
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (var file in broken)
            try { File.Copy(file, $"{file}.broken-{stamp}", overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // best effort
        return new Settings { HomeworkWithoutKey = true };   // reset, but not a new install
    }

    /// <summary>The old shared image slots copied to each profile once (base-image.plan.md), saved at once so a crash before the next
    /// save can't leave the copies without their areas. The pictures dir is the app's to give (tests use a temp one); without
    /// it the copy waits for the app. A failed copy or save leaves the flag for the next start.</summary>
    void MovePictures(Settings s)
    {
        if (screensDir is null || s.PicturesMigrated || !ProfilePictures.Migrate(screensDir, s)) return;
        try { Save(s); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { s.PicturesMigrated = false; }
    }

    /// <summary>A hand edit can leave a class entry, or its 나 or 파티원 part, null: the entry is dropped, the part made default.</summary>
    static void RepairClasses(Settings s)
    {
        s.Classes ??= [];
        foreach (var (key, c) in s.Classes.ToList())
            if (c is null) s.Classes.Remove(key);
            else (c.Mine, c.Members) = (c.Mine ?? new(), c.Members ?? new());
    }

    /// <summary>A typed or remembered 해상도 a screen can have (the game's smallest is 1280×720; 16384 covers any monitor), else null.</summary>
    /// <summary>A hand-edited ★ list: no blanks, each once, order kept.</summary>
    static List<string> Distinct(List<string>? list) => [.. (list ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct()];

    /// <summary>A 표시 count outside the game's 10–17 (a hand edit) means unset.</summary>
    static int? ShownOrNull(int? n) => n is >= Vision.Geometry.MinShown and <= Vision.Geometry.MaxIconsAny ? n : null;

    static ManualScreen? Screenable(ManualScreen? s) =>
        s is { Width: >= 640 and <= 16384, Height: >= 480 and <= 16384 } ? s : null;

    /// <summary>스킬창 읽기 and 암흑수류탄 읽기 were kept per 직업각인 in each profile, 줄 수 읽기 per profile; now each is one for all:
    /// on unless every entry (and the live value) had it off, so a read nobody turned off keeps working.</summary>
    [SettingsMigration("0.29", "per-profile 스킬창 읽기, 암흑수류탄 읽기 and 줄 수 읽기 into one value for all", Pivot = "0.31")]
    static void ShareReads(Settings s)
    {
        if (s.ReadsShared) return;
        var entries = s.Profiles.SelectMany(p => p.Entries()).ToList();
        s.Overlay.SkillRead = s.Overlay.SkillRead || entries.Any(e => e.Boxes?.SkillRead == true);
        s.Amsu.On = s.Amsu.On || entries.Any(e => e.Amsu?.On == true);
        s.Raids.CountRead = s.Raids.CountEnabled || entries.Any(e => e.RaidShow?.CountEnabled == true);   // each profile's own stays its 줄 수 창 표시
        s.ReadsShared = true;
    }

    /// <summary>비교 became one choice (<see cref="CompareMode"/>): an older file has none and opens on 최근, whatever its 자동 비교 box
    /// and newest switch said (user, 2026-12-15); its picks stay. The two old fields follow the choice, for older versions. A
    /// hand edit's number reads as 최근.</summary>
    [SettingsMigration("0.34", "the timeline's 자동 비교 box and the meter's newest switch into one 비교 choice")]
    static void MirrorCompare(Settings s) => s.SetCompare(Enum.IsDefined(s.CompareMode) ? s.CompareMode : CompareMode.최근);

    /// <summary>Seen rows under today's ids (renamed rows follow <see cref="FeatureMap.MigrateSettingId"/>); a hand edit's null
    /// list reads as empty. What was seen on the one page 원정대 · 타임라인 was seen on the two it became, so neither tab lights up.</summary>
    static Dictionary<string, List<string>> SeenRows(Dictionary<string, List<string>> seen)
    {
        var now = new Dictionary<string, List<string>>();
        void Add(string tab, IEnumerable<string> ids) => now[tab] = Distinct([.. now.GetValueOrDefault(tab) ?? [], .. ids]);
        foreach (var (tab, saved) in seen)
        {
            var ids = (saved ?? []).Select(id => FeatureMap.MigrateSettingId(id ?? "")).ToList();
            if (tab != FeatureMap.MergedPage) { Add(tab, ids); continue; }
            bool Roster(string id) => id.StartsWith("원정대/", StringComparison.Ordinal) || id.StartsWith("char:", StringComparison.Ordinal) || id.StartsWith("place:", StringComparison.Ordinal);
            Add("원정대", ids.Where(Roster));
            Add("타임라인", ids.Where(id => !Roster(id)));
        }
        return now;
    }

    /// <summary>The repairs every loaded file gets (hand edits, lists saved by older beta builds), and the frozen steps that bring
    /// a format-4 file to the 0.31 shape (settings-pivot.plan.md; each runs once, by its flag, except MoveMeterHiding, which
    /// runs at every load and does nothing once moved), pure.</summary>
    internal static Settings Normalize(Settings s)
    {
        RepairClasses(s);
        PeerSlots(s);
        FiveProfiles(s);
        // Hand-edited, or saved by the old 70–130 slider: a preset, unless 값 직접 조정 is on (it saves any whole % in FitAdjust's range).
        if (s.ManualHud is { } hud) s.ManualHud = s.FineSizes && hud == Math.Round(hud) ? Math.Clamp(hud, Vision.FitAdjust.MinHud, Vision.FitAdjust.MaxHud) : Settings.NearestHud(hud);
        foreach (var (key, f) in s.Adjusts.ToList())   // a hand edit the debug window couldn't have made
            if (f is null || !double.IsFinite(f.Hud) || f.Hud is < 50 or > 250 || !double.IsFinite(f.NudgeX) || !double.IsFinite(f.NudgeY)) s.Adjusts.Remove(key);
            else if (f.BossSize is not (null or >= Vision.FitAdjust.MinBoss and <= Vision.FitAdjust.MaxBoss)) s.Adjusts[key] = f with { BossSize = null };
        s.Cores ??= [];
        foreach (var (key, c) in s.Cores.ToList())   // CoreChoiceJson repaired what was malformed inside an entry; here: levels outside 1–3, an entry that was not an object
            if (c is null) s.Cores.Remove(key); else s.Cores[key] = c.Clamped();
        s.FillSuraCore();   // after the repair: a broken saved entry was dropped and starts on 322 like a new one
        s.Amsu ??= new();
        s.Amsu.Clamp();
        s.Durability ??= new();
        s.Durability.Clamp();
        s.ReadsPerSecond = ReadSteps.Clamp(s.ReadsPerSecond);
        s.DrawsPerSecond = DrawSteps.Clamp(s.DrawsPerSecond);
        (s.SkillReadsPerSecond, s.BuffReadsPerSecond, s.DebuffReadsPerSecond) =
            (FeatureRates.ClampSkill(s.SkillReadsPerSecond), FeatureRates.ClampBuff(s.BuffReadsPerSecond), FeatureRates.ClampDebuff(s.DebuffReadsPerSecond));
        s.Judgment ??= new();
        s.Judgment.Clamp();
        (s.CardLeft, s.CardTop) = (SettingsCard.Share(s.CardLeft), SettingsCard.Share(s.CardTop));
        s.CardSeconds = s.CardSeconds;   // the setter clamps
        MirrorCompare(s);
        s.CardScale = double.IsFinite(s.CardScale) ? Math.Clamp(s.CardScale, Settings.CardMinScale, Settings.CardMaxScale) : 1;
        s.CardOpacity = Settings.ClampOpacity(s.CardOpacity);
        s.NonCombat ??= new();
        s.NonCombat.Clamp();
        s.Notices ??= new();
        s.Notices.Clamp();
        s.SeenReads = (s.SeenReads ?? []).Where(kv => kv.Value is not null).ToDictionary();   // a hand edit: null
        s.CardSeen = (s.CardSeen ?? []).Where(kv => kv.Value is { Ids: not null, Stamp: not null }).ToDictionary();
        s.GuideDone ??= [];
        s.SizeRefused ??= [];
        s.StackSkills ??= [];
        foreach (var (key, slots) in s.StackSkills.ToList())   // a hand edit: null, or a name that isn't a slot
            if (slots is null) s.StackSkills.Remove(key);
            else s.StackSkills[key] = [.. s.StackSkillsOf(key).Select(x => x.ToString())];
        (s.ManualScreen, s.DetectedScreen) = (Screenable(s.ManualScreen), Screenable(s.DetectedScreen));
        s.Debuffs.BossCount = Math.Clamp(s.Debuffs.BossCount, 1, Vision.Geometry.MaxIconsAny);
        s.Debuffs.BossShown = ShownOrNull(s.Debuffs.BossShown);
        s.Buffs.Shown = ShownOrNull(s.Buffs.Shown);
        s.Buffs.Count = Math.Clamp(s.Buffs.Count, Vision.Geometry.MinBuffBoxCount, Vision.Geometry.MaxIconsAny);   // a hand edit
        // 불투명도 (user, 2026-12-17): a hand edit or a broken value never draws a window invisible.
        (s.Buffs.Opacity, s.Debuffs.Opacity) = (Settings.ClampOpacity(s.Buffs.Opacity), Settings.ClampOpacity(s.Debuffs.Opacity));
        if (s.SupportHp is { } support) support.Opacity = Settings.ClampOpacity(support.Opacity);
        if (s.Party is { } party) party.Opacity = Settings.ClampOpacity(party.Opacity);
        if (s.Debuffs.BossIconSize is < Vision.FitAdjust.MinBuffSize or > Vision.FitAdjust.MaxBuffSize) s.Debuffs.BossIconSize = Vision.Geometry.RefBossSize;
        s.Raids ??= new();
        s.Raids.Normalize();
        s.Meter ??= new();
        s.Meter.Normalize();
        foreach (var p in s.Profiles) p.Fill(s);
        ShareReads(s);   // after the fill: every entry holds its boxes and 암수
        if (!s.DemColorMoved) s.Buffs.MoveDemColor(s.Profiles.SelectMany(p => p.Entries()).Select(e => e.BuffLook));   // after the fill: every entry has a look
        s.DemColorMoved = true;   // after 암수, 단심 and the meter are repaired: an older file's profiles take them
        s.SharedLooks = [];   // an old file's marks are not read any more; written empty, as before
        s.FillProfiles();   // every profile's entries, 게이지 bars, looks and shared per-profile windows (after the fill and marks: entries clone them)
        s.MoveMeterHiding();   // after the fill: every entry holds today's 표시
        s.BossBook ??= [];
        s.MutedNotices ??= [];   // a hand edit: null
        if (s.RailSeen is not null) s.RailSeen = SeenRows(s.RailSeen);
        if (s.SeenBests is { } bests && bests.Values.Any(b => b is null)) s.SeenBests = bests.Where(b => b.Value is not null).ToDictionary();   // a hand edit
        s.Homework ??= new();
        s.Homework.TagOpacity = Settings.ClampOpacity(s.Homework.TagOpacity);
        s.RaidCapsules ??= new();
        s.RaidCapsules.Colors ??= [];
        s.Homework.Order = [.. (s.Homework.Order ?? []).Select(n => n ?? "")];   // a hand edit or an odd save: CardOrder reads every name
        foreach (var (hp, e) in s.BossBook.ToList())   // a hand edit: no name, or a null entry
            if (e is null || string.IsNullOrWhiteSpace(e.Name)) s.BossBook.Remove(hp);
        s.FavoriteClasses = Distinct(s.FavoriteClasses);
        s.FavoriteSettings = Distinct([.. (s.FavoriteSettings ?? []).Select(id => FeatureMap.MigrateSettingId(id ?? ""))]);   // renamed rows
        return s;
    }

    /// <summary>Exactly one entry per other party member. Files saved while the list was added to on load hold extra
    /// entries; the first three are the latest.</summary>
    static void PeerSlots(Settings s)
    {
        var slots = s.Party.ShowOthersBySlot;
        const int Peers = Net.Membership.PartySize - 1;
        if (slots.Count > Peers) slots.RemoveRange(Peers, slots.Count - Peers);
        while (slots.Count < Peers) slots.Add(new());
    }

    /// <summary>Exactly <see cref="OverlayProfile.Count"/> profiles, one of them active.</summary>
    static void FiveProfiles(Settings s)
    {
        if (s.Profiles.Count > OverlayProfile.Count) s.Profiles.RemoveRange(OverlayProfile.Count, s.Profiles.Count - OverlayProfile.Count);
        while (s.Profiles.Count < OverlayProfile.Count) s.Profiles.Add(new() { ShotSlot = s.Profiles.Count });
        s.ActiveProfile = Math.Clamp(s.ActiveProfile, 0, OverlayProfile.Count - 1);
        ImageSlots(s);
    }

    /// <summary>Upgrades a file from before the image slots once (profile N's area → slot N, shown by profile N), then repairs:
    /// an area a hand edit would make throw where the editor lays the picture out, a pick outside 1–5, a picture file as
    /// 배경화면.</summary>
    [SettingsMigration("0.26", "profile areas into image slots", Pivot = "0.31")]
    static void ImageSlots(Settings s)
    {
        var areas = new PixelRect?[OverlayProfile.Count];
        Array.Copy(s.SlotAreas ?? [], areas, Math.Min(s.SlotAreas?.Length ?? 0, areas.Length));
        for (int i = 0; i < areas.Length; i++)
            if (areas[i] is { } a && !ScreenShots.SizeOk(a.Width, a.Height)) areas[i] = null;
        if (!s.SlotsMigrated)
            for (int i = 0; i < s.Profiles.Count; i++)
            {
                if (s.Profiles[i].Shot is { } a && ScreenShots.SizeOk(a.Width, a.Height)) areas[i] = a;
                s.Profiles[i].ShotSlot = i;
            }
        foreach (var p in s.Profiles)
        {
            p.Shot = null;
            p.ShotSlot = Math.Clamp(p.ShotSlot, 0, OverlayProfile.Count - 1);
        }
        s.SlotAreas = areas;
        var pictures = new PixelRect?[OverlayProfile.Count];
        Array.Copy(s.PictureAreas ?? [], pictures, Math.Min(s.PictureAreas?.Length ?? 0, pictures.Length));
        for (int i = 0; i < pictures.Length; i++)
            if (pictures[i] is { } a && !ScreenShots.SizeOk(a.Width, a.Height)) pictures[i] = null;
        s.PictureAreas = pictures;
        var cleared = new bool[OverlayProfile.Count];   // a hand edit: null or another length
        Array.Copy(s.PicturesCleared ?? [], cleared, Math.Min(s.PicturesCleared?.Length ?? 0, cleared.Length));
        s.PicturesCleared = cleared;
        s.SlotsMigrated = true;
        if (s.PreviewBack is { } back && !(back.StartsWith('#') && HexColor.TryParse(back, out _))) s.PreviewBack = null;
    }

    /// <summary>Writes the settings atomically. A crash at any point leaves settings.json or .bak loadable. A transient
    /// lock is retried briefly; after that the IOException reaches the caller.</summary>
    public void Save(Settings settings) => Retry(() =>
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        using (var fs = new FileStream(Tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(fs, settings, Json);
            fs.Flush(flushToDisk: true);
        }
        if (File.Exists(Path)) File.Replace(Tmp, Path, Bak);
        else File.Move(Tmp, Path);
        return 0;
    });

    private static T Retry<T>(Func<T> io)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return io(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 5) { Thread.Sleep(100); }
        }
    }
}

/// <summary>Saves about 0.5 s after the last change, so dragging a slider doesn't write on every step.
/// Call <see cref="Changed"/> on every edit and poll <see cref="Due"/> from a UI timer; save when it returns true.</summary>
public sealed class SaveDebounce
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.5);
    private TimeSpan? _dueAt;

    public void Changed(TimeSpan now) => _dueAt = now + Delay;

    /// <summary>True once, when <see cref="Delay"/> has passed since the last change.</summary>
    public bool Due(TimeSpan now)
    {
        if (_dueAt is not { } due || now < due) return false;
        _dueAt = null;
        return true;
    }

    /// <summary>The caller saves now instead (leaving edit mode, exit): drops the pending save.</summary>
    public void Flush() => _dueAt = null;
}
