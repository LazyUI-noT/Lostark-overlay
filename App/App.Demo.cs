using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Net;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.App;

/// <summary>--demo: the windows with sample data and the render-to-files mode, for screenshots and checks; --build-gauge.</summary>
public partial class App
{
    /// <summary>--build-gauge &lt;shots&gt; &lt;out&gt; [--region=x,y,w,h] [--no-ui]: gauge_empty.png and gauge_full.png (or empty.png, full.png) in &lt;shots&gt; (screenshots of the
    /// game at any resolution, HUD size or 21:9, resampled to the reference screen by <see cref="ReferenceShot"/>) → gauge.json,
    /// mask.png, emblem_empty.png and emblem_full.png in &lt;out&gt; (Profiles/aden/README.md). The search region, in reference
    /// pixels, defaults to the emblem and 40 px around it.</summary>
    static void BuildGauge(string[] args)
    {
        var paths = args.Where(a => !a.StartsWith("--")).ToArray();
        string message;
        try
        {
            if (paths.Length != 2) throw new ArgumentException("사용법: --build-gauge <스크린샷 폴더> <출력 폴더> [--region=x,y,w,h] [--no-ui]");
            var e = Geometry.RefEmblem;
            var region = args.FirstOrDefault(a => a.StartsWith("--region="))?[9..].Split(',').Select(int.Parse).ToArray() is [var x, var y, var w, var h]
                ? new PixelRect(x, y, w, h) : new PixelRect(e.X - 40, e.Y - 40, e.Width + 80, e.Height + 40);
            var (empty, full, found) = ReferenceShot.Normalize(Png.Load(Shot(paths[0], "empty")), Png.Load(Shot(paths[0], "full")));
            var (json, mask) = GaugeLoader.Build(empty, full, region);
            Directory.CreateDirectory(paths[1]);
            File.WriteAllText(Path.Combine(paths[1], GaugeLoader.JsonFile), json);
            Png.Save(Path.Combine(paths[1], GaugeLoader.MaskFile), mask);
            // The class's centre piece, empty and full, for telling another gauge class on screen (CharacterService.CheckClass).
            Png.Save(Path.Combine(paths[1], "emblem_empty.png"), ReferenceShot.Emblem(empty));
            Png.Save(Path.Combine(paths[1], "emblem_full.png"), ReferenceShot.Emblem(full));
            message = $"{found}.\n{paths[1]}에 {GaugeLoader.JsonFile}, {GaugeLoader.MaskFile}({mask.Width}×{mask.Height}), emblem_empty.png, emblem_full.png를 만들었습니다.\n\n{json}";
        }
        catch (Exception ex)   // a dev tool, also run by a script (--no-ui): reported, never a blocking crash dialog
        {
            message = $"{ex.GetType().Name}: {ex.Message}";
        }
        Report(args, "GaugeOverlay --build-gauge", message);
    }

    void StartDemo(string[] args)
    {
        Trace.Listeners.Add(new TextWriterTraceListener(Path.Combine(Path.GetTempPath(), "GaugeOverlay-demo.log")));
        Trace.AutoFlush = true;
        if (CommandLine.Unknown(args) is { Count: > 0 } unknown)   // a typo is an error, not a silent default (user, 2026-11-29)
        {
            Trace.WriteLine($"[demo] unknown flag(s): {string.Join(" ", unknown)}");
            Console.Error.WriteLine($"GaugeOverlay --demo: unknown flag(s): {string.Join(" ", unknown)}");
            Shutdown(2);
            return;
        }

        // --from=<settings.json> [--profile=N]: a copy of a real settings file (never saved here), with overlay profile N, for screenshots.
        var settingsFile = args.FirstOrDefault(a => a.StartsWith("--from=", StringComparison.Ordinal))?["--from=".Length..];
        var settings = settingsFile is not null ? new SettingsStore(settingsFile).Load(out _) : new Settings { FirstRunDone = !args.Contains("--first-run") };
        if (settingsFile is not null && int.TryParse(args.FirstOrDefault(a => a.StartsWith("--profile=", StringComparison.Ordinal))?["--profile=".Length..], out int profile))
            settings.SwitchProfile(profile - 1);
        string? Flag(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        // --demo-screen=WxH[w]|monitor, --demo-hud=N, --no-picture: the 기본 화면 as if 자동 맞추기 had
        // read that screen (shot.ps1; base-image.plan.md).
        if (Flag("demo-screen") is { } demoScreen)
        {
            var mon = UI.OverlayCanvas.GameScreen().Monitor;
            settings.DetectedScreen = demoScreen == "monitor" ? new(mon.Width, mon.Height, false)
                : demoScreen.TrimEnd('w').Split('x') is [var sw, var sh] && int.TryParse(sw, out int dw) && int.TryParse(sh, out int dh) ? new(dw, dh, demoScreen.EndsWith('w')) : null;
            if (settings.DetectedScreen is { } ds && double.TryParse(Flag("demo-hud"), System.Globalization.CultureInfo.InvariantCulture, out double dhud))
                settings.Fits[ScreenSummary.AreaKey(ds)] = new Fit(dhud);
        }
        if (args.Contains("--no-picture")) UI.SettingsWindow.NoPictures = true;
        if (args.Contains("--store")) Platform.PackageIdentity.DemoStore = true;   // 설정's 업데이트 area as the Store copy shows it
        BuffUnlock.Start(settings);
        BuffUnlock.Forced = Flag("buff-lock") switch { "on" => true, "off" => false, _ => null };   // screenshots of either look
        // 쿨 진행 표시 is per class: the flags set 기본 and every 개별 class, as an older file's global value moves.
        IEnumerable<MineProfile> Mines() => settings.Classes.Where(e => e.Key == ClassProfiles.Template || e.Value.Own).Select(e => e.Value.Mine)
            .Prepend(ClassProfiles.Edit(settings, ClassProfiles.Template).Mine).Distinct();
        if (Enum.TryParse(Flag("cooldown"), out CooldownStyle style)) foreach (var m in Mines()) m.CooldownStyle = style;
        if (Enum.TryParse(Flag("fill"), out FillFrom from)) foreach (var m in Mines()) m.FillFrom = from;
        if (Enum.TryParse(Flag("peer-colors"), out ColorSource source)) ClassProfiles.Edit(settings, ClassProfiles.Template).Members.Color = source;
        if (int.TryParse(Flag("support"), out int support)) (settings.Party.SupportFixed, settings.Party.SupportNumber) = (true, support);
        if (int.TryParse(Flag("my-number"), out int number)) settings.Party.MyNumber = number;
        if (int.TryParse(Flag("name-length"), out int nameLength)) settings.Party.NameLength = nameLength;
        if (Flag("unseen") is { } unseen)   // 설정 → 직업 인식 as after an update that added this class: NEW on its rows
            settings.SeenSupport = [.. ClassSupport.Keys(new CharacterService(settings, CharacterService.DefaultProfilesDir).Support(s => s.ToString()))
                .Where(k => !k.StartsWith(unseen + "/", StringComparison.Ordinal))];
        if (Enum.TryParse(Flag("theme"), out UiTheme theme)) settings.Theme = theme;
        if (Flag("lang") is { } lang) settings.Language = lang.Equals("en", StringComparison.OrdinalIgnoreCase) ? UiLanguage.En : UiLanguage.Ko;
        if (args.Contains("--side-buffs")) settings.Buffs.Side = true;
        if (args.Contains("--detach-buffs") || args.Contains("--apart")) settings.Apart = true;   // 따로
        if (args.Contains("--gauge-upright")) settings.Gauge.Upright = true;
        if (args.Contains("--gauge-off")) ClassProfiles.Edit(settings, ClassProfiles.Template).Mine.Gauge = false;   // its rows greyed (shot.ps1)
        if (args.Contains("--debuffs") || args.Contains("--duelist"))
        {
            settings.Debuffs.Raid = Raid.모르둠;
        }
        if (args.Contains("--meter")) (settings.Meter.On, settings.Meter.Scope) = (true, MeterScope.파티별);
        if (args.Contains("--noncombat") || Flag("noncombat") is not null) settings.NonCombat.On = true;   // the 비전투 오버레이 panel, shown (shot.ps1)
        if (Flag("meter-at") is { } at && at.Split(',') is [var meterLeft, var meterTop]
            && double.TryParse(meterLeft, System.Globalization.CultureInfo.InvariantCulture, out var ml) && double.TryParse(meterTop, System.Globalization.CultureInfo.InvariantCulture, out var mt))
            (settings.Meter.Left, settings.Meter.Top) = (ml, mt);   // --meter-at=300,300: where the meter window is saved (screenshots of the page previews)
        if (Enum.TryParse<MeterLook>(Flag("meter-look"), out var look)) (settings.Meter.Look, settings.Meter.Graph) = (look, true);
        if (int.TryParse(Flag("meter-range"), out int minutes)) settings.Meter.SetRange(minutes);   // 0 = 전체
        else if (Enum.TryParse<MeterRange>(Flag("meter-range"), out var range)) settings.Meter.SetRange(range == MeterRange.최근1분 ? 1 : 0);
        DemoSnapshots.MeterWaiting = args.Contains("--meter-waiting");
        DemoSnapshots.BrandNa = args.Contains("--brand-na");
        if (args.Contains("--meter-solo"))   // my DPS only, no buff rows (the map's GIFs: user, 2026-11-10)
            (settings.Meter.Scope, settings.Meter.BuffBars, settings.Meter.BuffShareOff, settings.Meter.Other) = (MeterScope.나, false, true, false);
        if (Flag("meter-skill") is { } skill)
        {
            DemoSnapshots.MeterSkillShown = new(skill, skill == "none" ? null : 3.2);
            foreach (string? key in new[] { null, "워로드 · 고독한기사", RecordCharacter.ClassOf(DemoSnapshots.DemoRecords()[0]) })   // 기본, the demo's 편집 중, its fights
            {
                var w = ClassProfiles.EditWindows(settings, key);
                (w.MeterSkill, w.MeterSkillName) = (SlotId.일반1, skill);
            }
        }
        if (args.Contains("--raid")) settings.Raids.Gate(RaidSettings.MordumGate).CountAuto = false;
        OverlayRenderer.DemoReducedMotion = args.Contains("--reduced");
        if (args.Contains("--glow"))
        {
            var fx = ClassProfiles.Edit(settings, ClassProfiles.Template).Mine;
            (fx.Pulse, fx.CustomGlow, fx.ReadyCount) = ([.. Enum.GetValues<SlotGroup>()], true, [SlotGroup.일반스킬, SlotGroup.초각스]);
            (fx.PulseColor[SlotGroup.일반스킬], fx.PulseColor[SlotGroup.초각스]) = ("#FFD400", "#00E5FF");
        }
        if (args.Contains("--icons")) ClassProfiles.Edit(settings, ClassProfiles.Template).Mine.Icons = [SlotGroup.일반스킬, SlotGroup.초각스];
        if (args.Contains("--spread"))   // 각성기 placed apart, 일반스킬 hidden while cooling
        {
            var mine = ClassProfiles.Edit(settings, ClassProfiles.Template).Mine;
            var cells = FreeLayout.Default(settings.Gauge.Thickness);
            foreach (var part in new[] { Part.각성기, Part.변화 }) cells[part] = cells[part] with { X = cells[part].X - 160, Y = cells[part].Y - 120 };
            mine.Layout = cells;
            mine.HideOnCooldown.Add(SlotGroup.일반스킬);
        }
        // 빈 칸 줄이기 screenshots (slot-layout.plan.md §1): --hide=일반1,일반7 turns those boxes' 표시 off, --hide-buff=공증 a bar's,
        // --close-gaps=off the switch.
        foreach (var id in (Flag("hide") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse(id, out SlotId slot)) ClassProfiles.Edit(settings, ClassProfiles.Template).Mine.HiddenSlots.Add(slot);
        foreach (var id in (Flag("hide-buff") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (Enum.TryParse(id, out BuffKind kind)) settings.Buffs.Edit(kind).Visible = false;
        if (Flag("close-gaps") == "off") settings.Overlay.CloseGaps = false;
        settings.Characters["워로드 · 고독한기사"] = new CharacterSettings
        {
            ClassFamily = "워리어", Class = "워로드", Subclass = "고독한기사",
        };
        settings.ActiveCharacter = "워로드 · 고독한기사";
        if (Flag("as")?.Split(':') is [var asClass, var asSub, var asFamily])   // --as=바드:절실한구원:마법사: another 직업각인 (its gauge's splits)
        {
            settings.Characters[$"{asClass} · {asSub}"] = new CharacterSettings { ClassFamily = asFamily, Class = asClass, Subclass = asSub };
            settings.ActiveCharacter = $"{asClass} · {asSub}";
        }
        if (args.Any(a => a == "--amsu" || a.StartsWith("--amsu="))) { settings.Amsu.On = true; (settings.Amsu.Left, settings.Amsu.Top) = (828, 500); }
        if (Enum.TryParse(Flag("amsu-look"), out AmsuLook amsuLook)) settings.Amsu.Look = amsuLook;
        if ((args.Contains("--support-hp") || Flag("support-hp") is not null)) settings.SupportHp.SetMode(settings.ActiveCharacter, SupportHpMode.켜기);
        UI.DemoSnapshots.DemoSupport = Flag("support-hp");
        settings.SetCompare(Flag("compare") switch { "best" => CompareMode.최고DPS, "pick" => CompareMode.선택, _ => settings.CompareMode });
        UI.DemoSnapshots.DemoCompare = settings.CompareMode;
        foreach (var pair in (Flag("support-look") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))   // --support-look=View=상자,SlotPos=오른쪽: any 서포터 setting, for screenshots
            if (pair.Split('=') is [var key, var value] && typeof(SupportHpSettings).GetProperty(key) is { CanWrite: true } prop)
                try { prop.SetValue(settings.SupportHp, prop.PropertyType.IsEnum ? Enum.Parse(prop.PropertyType, value) : Convert.ChangeType(value, prop.PropertyType, System.Globalization.CultureInfo.InvariantCulture)); }
                catch (Exception e) when (e is ArgumentException or FormatException) { System.Diagnostics.Trace.WriteLine($"[demo] --support-look {pair}: {e.Message}"); }
        if (args.Contains("--judgment")) { settings.Judgment.Set("워로드 · 고독한기사", true); (settings.Judgment.Left, settings.Judgment.Top) = (828, 588); }   // above the demo overlay
        if (args.Contains("--meter-mismatch")) UI.DemoSnapshots.MeterGateMismatch = (2, true);
        else if (Flag("meter-mismatch") == "show") UI.DemoSnapshots.MeterGateMismatch = (2, false);
        if (args.Contains("--judgment-icon")) { settings.Judgment.Set("워로드 · 고독한기사", true); settings.Judgment.Display = JudgmentDisplay.ReadyIcon; }
        if (args.Contains("--cores")) settings.SetCore("워로드 · 고독한기사", new CoreChoice { Apply = true, Sun = 3 }.WithSlot("버스트 캐넌", SlotId.일반3));
        if (Flag("cores") == "전투태세")   // 전투태세 active, 해 2 with 방패 돌진 on R (일반4)
        {
            settings.Characters["워로드 · 전투태세"] = new CharacterSettings { ClassFamily = "워리어", Class = "워로드", Subclass = "전투태세" };
            settings.ActiveCharacter = "워로드 · 전투태세";
            settings.SetCore("워로드 · 전투태세", new CoreChoice { Apply = true, Sun = 2 }.WithSlot("방패 돌진", SlotId.일반4));
        }
        if (Enum.TryParse(Flag("only-part"), out OverlayPart only))   // one window alone, for tools/make-map-gifs.ps1 (with --render-to)
        {
            foreach (var part in Enum.GetValues<OverlayPart>()) TrayToggles.Show(settings, part, part == only);
            foreach (var kind in Enum.GetValues<BuffKind>()) settings.Buffs.Edit(kind).Visible = only == OverlayPart.Buffs;   // the demo draws another key's bars
        }
        if (args.Contains("--bar"))
        {
            var bar = GaugeBar.Edit(settings, "워로드", "고독한기사");
            (bar.Splits, bar.UnifiedColor, bar.SegmentColors, bar.SplitThickness) = ([0.25, 0.5, 0.75], false, ["#1E9BE6", "#2EC4B6", "#E8B53A", "#E8262B"], 2);
        }
        var demoCharacters = new CharacterService(settings, CharacterService.DefaultProfilesDir);
        ClassProfileMigration.EnsureOwn(settings, demoCharacters.Classes);   // as at the real start
        BuildUi(settings, demoCharacters, ApplyUi);
        if (Flag("settings-list") is { } listPath)   // every 설정 row with its scope mark, then exit: no window shown (scope list A)
        {
            _settingsWindow.WriteSettingsList(listPath);
            Shutdown(0);
            return;
        }
        if (args.Contains("--records"))   // two made-up fights in a folder of their own, never the real records
        {
            var dir = Path.Combine(Path.GetTempPath(), "GaugeOverlay-demo-records");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var store = new RecordStore(dir);
            // --records-proof: the newest of them proven (서포터 확인됨), signed with a throwaway key; the other stays 확인 안 됨
            if (args.Contains("--records-proof")) Platform.ProofKey.Demo = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
            string? phases = args.Contains("--phases") ? "on" : Flag("phases");   // 구간 비교: the fights set in a gate with lines, the switch on (=off: left off)
            if (phases is not null) settings.Phases.On = phases != "off";
            foreach (var (r, nth) in (phases is null ? DemoSnapshots.DemoRecords() : DemoPhases.Of(DemoSnapshots.DemoRecords())).Select((r, nth) => (r, nth)))   // --records-support: I played them as a support (조피 · 조피/s)
            {
                var fight = args.Contains("--records-support") ? r with { Members = [.. r.Members.Select(m => m.Name == r.Me ? m with { Role = MeterRole.서포터 } : m)] } : r;
                if (nth == 0 && Platform.ProofKey.Demo is { } demoKey) fight = ProofSigner.Sign(fight with { Proof = new(SupportProof.AttackUp, 97.66, 60) }, demoKey);
                if (Flag("records-gate") is { } gate) fight = fight with { Gate = gate };   // --records-gate=<name>: a long raid name in the list
                store.Save(fight);
            }
            if (Flag("records-many") is { } many && int.TryParse(many, out int count))   // --records-many=30: other characters (the chip line, 다른 캐릭터)
                foreach (int i in Enumerable.Range(0, count))
                {
                    var src = DemoSnapshots.DemoRecords()[i % 2];
                    store.Save(src with { Character = $"캐릭터{i + 1:00}", StartedAt = src.StartedAt.AddHours(-i - 1), Kept = i % 3 == 0 });
                }
            if (args.Contains("--best-changed") && store.List().Where(x => x.Record.Cleared == true && Timeline.MyDps(x.Record) is not null).OrderByDescending(x => Timeline.MyDps(x.Record)).ToList() is [var top, ..])
            {
                // a clear that beats the best one known, with that one still in the list
                var dps = Timeline.MyDps(top.Record)!.Value;
                store.Save(top.Record with { StartedAt = DateTime.Now, Samples = [.. top.Record.Samples.Select(s => s.Name == top.Record.Me ? s with { Dps = (long)(s.Dps * 1.05) } : s)] });
                settings.SeenBests = new() { [MeterCompare.Key(top.Record.Character!, top.Record.Gate!, top.Record.Difficulty)] = new(top.Record.StartedAt, dps) };
            }
            if (settings.CompareMode == CompareMode.선택 && store.List().LastOrDefault(x => x.Record.Cleared == true && MeterCompare.CanChoose(x.Record)) is { Record: not null } oldest)
                settings.MeterCompare = MeterCompare.Choose(settings.MeterCompare, oldest.Record, oldest.File);   // --compare=pick: the oldest clear pressed
            if (args.Contains("--records-note"))   // a 메모 on the newest fight (list icon, timeline box)
                foreach (var (file, r) in store.List().Where(x => x.Record.Character == "데모캐릭").OrderByDescending(x => x.Record.StartedAt).Take(1))
                    store.SetNote(file, "2페 카운터 두 번 놓침. 다음엔 각성기를 1페 끝에 아껴 두기");
            if (Flag("records-pins") is { } pins) settings.RecordPins = [.. pins.Split(',')];   // --records-pins=캐릭터20,캐릭터25
            if (Flag("roster-fold") is { } rosterFold) (settings.RosterPinsFolded, settings.RosterRestFolded) = (rosterFold.Contains("pins"), rosterFold.Contains("rest"));   // 원정대's sections folded
            if (Flag("roster") is { } roster) _settingsWindow.DemoRoster(roster);   // edit,all,settings,support,dps|share|power
            if (Flag("records-tick") is { } tick && int.TryParse(tick, out int ticks)) _settingsWindow.DemoTick(ticks);   // the first N listed fights ticked
            if (Flag("records-from") is { } extra)   // copies of saved fights beside them, to look at a real one
                foreach (var file in Directory.GetFiles(extra, "*.json.gz")) File.Copy(file, Path.Combine(dir, Path.GetFileName(file)));
            _settingsWindow.Records = store;
            _settingsWindow.RefreshRecords();
            if (args.Contains("--records-open")) _settingsWindow.OpenNewestRecord();   // the timeline page, for shot.ps1
            if (Flag("timeline-span")?.Split(',') is [var a, var b]) _settingsWindow.SetTimelineSpan(double.Parse(a, System.Globalization.CultureInfo.InvariantCulture), double.Parse(b, System.Globalization.CultureInfo.InvariantCulture));
            if (Flag("timeline-hover") is { } hover) _settingsWindow.SetTimelineHover(double.Parse(hover, System.Globalization.CultureInfo.InvariantCulture));
            if (Flag("timeline-fold") is { } folded) _settingsWindow.SetTimelineFolds(folded);   // skills,buffs | none
        }
        _tray.SetParty("호스트 중 (3/4)");
        if (args.Contains("--auto-test")) SetAutoAsAlways(true);   // the 설정 banner and the tray check, for shot.ps1
        var demoFit = FitText(new Viewport(0, 0, 1920, 1080), new Fit(100), "");
        _settingsWindow.RefitRequested += () => _settingsWindow.SetFitResult(demoFit);

        var demo = new DemoSnapshots(args.Contains("--duelist"), Flag("amsu") switch
        {
            "warn" => (3, true),
            "unseen" => (13, false),
            _ when args.Contains("--amsu") => (13, true),
            _ => ((double, bool)?)null,
        });
        _meter.Renderer.MeterMe = 1;   // DemoSnapshots' meter: "나" is id 1
        void Push()
        {
            if (!demo.TryNext(out var self, out var peers)) return;
            _overlay.Update(self);
            _buffs.Update(self);
            _gauge.Update(self);
            if (_settings.Apart) _gauge.PlaceAtHome(_overlay);
            _debuffs.Update(self);
            _judgment.Update(self);
            _amsu.Update(self);
            _ring.Update(self);
            _support.Update(self);
            _durability.Update(self);
            _noncombat.Update(new Player(self.Name, self.Snapshot with { NonCombat = Flag("noncombat") == "note" ? DemoSnapshots.DemoNonCombatNote : DemoSnapshots.DemoNonCombat }));
            _raid.Update(self);
            _meter.Update(self);
            ShowPeers(peers);
            var now = Clock.Now();
            foreach (var st in self.Snapshot.Slots)
            {
                var (crop, reading) = DemoSnapshots.DebugRow(st, now);
                _settingsWindow.UpdateDiagnostics(st.Slot, crop, reading, st);
            }
        }
        Push();
        if (Flag("render-sim") is null) new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => Push(), Dispatcher).Start();

        ApplyUi();
        _overlay.Show();
        foreach (var w in Others) w.Show();
        (_meterInUse, _countInUse) = (true, true);   // the demo's figures are always "read": --meter and --raid show their windows
        _settingsWindow.CardNow = () => DemoCard(1);   // 정보 캔버스's card
        _noncombatShows = true;   // --noncombat: shown, as in town (the demo has no loading screens or dungeons)
        UpdateVisibility();
        if (args.Contains("--homework-demo")) DemoHomework(settings);
        if (int.TryParse(Flag("window-width"), out int windowWidth)) _settingsWindow.Width = windowWidth;   // for shot.ps1: a narrow list
        if (args.Contains("--settings")) _settingsWindow.Show();
        if (new[] { "map-open", "map-pin", "map-fail", "map-seen", "map-past", "map-preview", "map-scroll", "map-line", "map-cut", "map-hover", "map-chip", "map-line-hover" }.Any(f => Flag(f) is not null))
            _settingsWindow.DemoMap(Flag("map-open"), Flag("map-pin"), Flag("map-fail"), Flag("map-seen"), Flag("map-preview"), Flag("map-scroll"), Flag("map-line"), Flag("map-cut"), Flag("map-hover"), Flag("map-chip"), Flag("map-line-hover"), Flag("map-past"));
        if (Flag("hp-table") is { } hpScroll) _settingsWindow.DemoHpTable(hpScroll);
        if (Flag("raid-open") is { } raidOpen) _settingsWindow.DemoRaidOpen(raidOpen, Flag("raid-scroll"));
        if (Flag("scroll") is { } scroll) _settingsWindow.DemoScroll(scroll);
        if (Flag("reading") is { } readingPng) _settingsWindow.DemoReading(readingPng, Flag("reading-show"), Flag("reading-open"), args.Contains("--reading-sample"));
        if (args.Contains("--resources")) _settingsWindow.DemoResources(args.Contains("--resources-parts"));
        if (args.Contains("--map-hover-test")) _settingsWindow.DemoHoverTest();
        if (args.Contains("--test-profile")) { Platform.GameWindow.TestMode = true; _settingsWindow.SettingsSwapped(test: true); }   // 설정 as in 테스트 모드: ✕ and [테스트 모드] tags (shot.ps1)
        if (Flag("fold") is { } fold) _settingsWindow.DemoFold(fold);   // before the page is built
        if (Flag("tab") is { } tab) _settingsWindow.ShowTab(tab);
        if (args.Contains("--buff-lock-rows")) _settingsWindow.DemoBuffLockRows();   // 버프 잠금 shown, as after asdf Enter (after --tab: leaving the page hides it)
        if (args.Contains("--preview-others") || args.Contains("--preview-move") || Flag("preview-zoom") is not null)   // the page preview's switches, for shot.ps1
            _settingsWindow.DemoPreview(args.Contains("--preview-others"),
                double.TryParse(Flag("preview-zoom"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zoom) ? zoom : null,
                args.Contains("--preview-move"));
        if (args.Contains("--hide-off")) _settingsWindow.DemoHideOff();
        if (Flag("canvas-hover") is { } hovered) Dispatcher.BeginInvoke(() => _settingsWindow.DemoCanvasHover(hovered), DispatcherPriority.ApplicationIdle);   // 전투 캔버스: a window's name tag under the pointer
        if (Flag("arrange") is { } arrange) Dispatcher.BeginInvoke(() => _settingsWindow.DemoArrange(arrange), DispatcherPriority.ApplicationIdle);   // 전투 캔버스: a block held mid-drag (or dropped)   // 전투 캔버스's 꺼진 창 off
        if (Flag("record-view") is { } view) _settingsWindow.DemoOpenRecord(view == "compare", view == "run");   // with --records: open | compare | run (a fight joined from its files)
        if (Version.TryParse(Flag("update-to"), out var offered))   // the update button as with that release found
            _settingsWindow.SetUpdate(new Release(offered, $"v{offered}", "", ""));
        if (Flag("edit-as") is { } entry) _settingsWindow.PickEntry(entry);
        if (args.Contains("--first-run"))
        {
            // --first-run-page=1–6: new, class, key, guardian, wrong, done, for a screenshot (shot.ps1 -Window 시작하기)
            var guide = new SetupGuideWindow(settings, capturable: true);
            guide.Set(SetupGuide.Rows(DemoGuide(int.TryParse(Flag("first-run-page"), out int n) ? n : 1), new HashSet<string>()));
            guide.Update(DemoView(), [], shown: true);
            guide.CloseRequested += guide.Close;
        }
        if (args.Contains("--status-card"))   // --status-page=1–8 (DemoCard; shot.ps1 -Window "앱 설정 오버레이")
            new StatusCardWindow(settings, capturable: true).Show(DemoCard(int.TryParse(Flag("status-page"), out int n) ? n : 1), DemoView(), null);
        if (args.Contains("--notices"))   // 알림 오버레이 with three lines, a 문제 among them (shot.ps1 -Window "알림 오버레이")
            new NoticeWindow(settings, capturable: true).Show(
            [
                new(3, NoticeTopic.RaidEntered, "레이드 입장: 업화의 쐐기돌 · 하드", false, null, TimeSpan.Zero, TimeSpan.Zero, false),
                new(2, NoticeTopic.Sizes, "버프 크기 다름: 게임 화면은 110%인데 앱 설정은 120%입니다.", true, null, TimeSpan.Zero, TimeSpan.Zero, false),
                new(1, NoticeTopic.Character, "캐릭터를 바드(진실된 용맹)로 바꿨습니다.", false, null, TimeSpan.Zero, TimeSpan.Zero, false),
            ], DemoView());
        if (args.Contains("--debug")) _settingsWindow.ShowDiagnostics();
        if (args.Contains("--adjust"))   // the layer over the primary screen, as over a 1920×1080 game at HUD 100 (no engine: edits go nowhere)
        {
            _layer.Capturable = true;
            _layer.Open(1, new Viewport(0, 0, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight), new Fit(100), 120, false,
                settings.Buffs.Count, settings.Debuffs.BossIconSize, null);
        }
        if (args.Contains("--edit")) SetEditMode(true);
        // As a click on the preview: the box's (or with "plate", 창 전체's) options in the inspector.
        if (Enum.TryParse(Flag("pick"), out Part picked)) _settingsWindow.Inspect(new(picked >= FreeLayout.FirstBuff ? "BuffBar" : "Skills", picked, null));
        else if (Flag("pick") == "Gauge") _settingsWindow.Inspect(new("Gauge", Part.게이지, null));   // the gauge (its own window under 따로)
        else if (Flag("pick") == "plate") _settingsWindow.Inspect(new("Plate", null, null));
        else if (Flag("pick") is "Judgment" or "Amsu" or "Raid") _settingsWindow.Inspect(new(Flag("pick")!, null, null));   // a window picked whole: its outline handles
        else if (Flag("pick") == "copy") { _settingsWindow.ShowCopy(); if (Flag("copy-demo") is { } copyDemo) _settingsWindow.DemoCopy(copyDemo); }   // the 복사 page
        if (Flag("quick-menu") is { } quick) _settingsWindow.DemoQuickMenu(quick);   // <kind>[,<Part>]: drawn on the canvas, where PrintWindow sees it
        if (Flag("motion") is { } motion)
            _ = RecordMotion(motion, Flag("motion-out") ?? Path.Combine(Path.GetTempPath(), "GaugeOverlay-motion", motion), settings,
                double.TryParse(Flag("motion-slow"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var slow) ? slow : 4);
        if (args.Contains("--tray-menu")) Dispatcher.BeginInvoke(() => _tray.DemoShowMenu(Flag("tray-shot"), Flag("tray-open")), DispatcherPriority.ApplicationIdle);
        if (args.Contains("--join")) Dispatcher.BeginInvoke(() => JoinDialog.Ask(settings.Theme), DispatcherPriority.ApplicationIdle);
        // --token: the rendezvous code's view; --token=port: the port-forward code's, shown only after hole punching failed.
        if (args.Contains("--token")) Dispatcher.BeginInvoke(() => TokenDialog.ShowToken("demo-token-1234567890abcdef", settings.Theme), DispatcherPriority.ApplicationIdle);
        else if (Flag("token") == "port") Dispatcher.BeginInvoke(() => TokenDialog.ShowPortForward("demo-token-1234567890abcdef", settings.Party.HostPort, settings.Theme), DispatcherPriority.ApplicationIdle);
        // --render-to=<folder>: the shown overlay windows drawn together, each at its place, into <folder>\f0000.png … with their
        // transparency (no screen capture), then the demo exits. For README/post pictures and GIFs laid over a game frame.
        // --render-frames=N (1) every --render-every=ms (100) from --render-at=s (4.5); --render-hide=<text>: leave out windows
        // whose title has it (e.g. 디버프). frames.txt lists each frame's time in seconds.
        if (Flag("render-to") is { } renderDir) RenderFrames(renderDir, Flag, Flag("render-sim") is null ? null : PreviewPlayer.SampleFor(demoCharacters), settings.Meter.Scope, PreviewPlayer.Gauge(settings, demoCharacters));
        if (Flag("shot-settings") is { } shotPath)
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(1.8) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                _settingsWindow.UpdateLayout();
                int w = Math.Max(1, (int)Math.Ceiling(_settingsWindow.ActualWidth));
                int h = Math.Max(1, (int)Math.Ceiling(_settingsWindow.ActualHeight));
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(_settingsWindow);
                Directory.CreateDirectory(Path.GetDirectoryName(shotPath)!);
                Platform.Png.Save(shotPath, bmp);
                Shutdown(0);
            };
            t.Start();
        }
    }

    /// <param name="sim">--render-sim=on: frames from the 설정 previews' script (<see cref="PreviewSim"/>, 자동), each drawn as at
    /// its exact time (start + n × every), not the wall clock: runs for each style of a window give the same moments, so the
    /// map's GIF rows play in sync (user, 2026-11-10).</param>
    void RenderFrames(string dir, Func<string, string?> flag, Player? sim = null, MeterScope meterScope = MeterScope.공대, GaugePlay? gauge = null)
    {
        int frames = int.TryParse(flag("render-frames"), out var f) ? f : 1;
        double every = double.TryParse(flag("render-every"), out var e) ? e : 100, at = double.TryParse(flag("render-at"), out var a) ? a : 4.5;
        string? hide = flag("render-hide");
        bool gaugeLoop = flag("gauge-loop") is not null;   // --gauge-loop=on: the gauge on GaugePlay.Looped, not 자동's clicks
        var windows = Enum.TryParse(flag("only-part"), out OverlayPart only) ? WindowsOf(only) : [.. Others.Prepend(_overlay)];
        // --render-region=x,y,w,h: only that part of the screen (faster, so more frames a second); the whole screen otherwise.
        var region = flag("render-region")?.Split(',').Select(double.Parse).ToArray() is [var rx, var ry, var rw, var rh]
            ? new Rect(rx, ry, rw, rh) : new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        Directory.CreateDirectory(dir);
        var times = new List<string>();
        var clock = Stopwatch.StartNew();
        int n = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(at) };
        var start = Clock.Now();
        var script = sim is null ? null : new PreviewSim(sim.Snapshot, start);
        timer.Tick += (_, _) =>
        {
            timer.Interval = TimeSpan.FromMilliseconds(every);
            if (script is not null)
            {
                var t = start + TimeSpan.FromMilliseconds(every * n);
                script.Auto(t, gauge ?? GaugePlay.Plain);
                var shot = script.At(t) with { MeterView = DemoSnapshots.DemoMeter(SimMeterFrom + (int)(every * n / 1000), meterScope) };
                if (gaugeLoop && shot.Gauge is not null) shot = shot with { Gauge = (gauge ?? GaugePlay.Plain).Looped(every * n / 1000) };   // the map's 아덴 GIF
                var p = new Player("", shot);
                foreach (var w in windows) w.Renderer.Update(p, t);
                foreach (var w in windows) w.UpdateLayout();
            }
            var screen = new System.Windows.Media.DrawingVisual();
            using (var dc = screen.RenderOpen())
                foreach (Window w in windows.Where(w => w.IsVisible && (hide is null || !w.Title.Contains(hide))))
                {
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth), (int)Math.Ceiling(w.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bmp.Render(w);
                    dc.DrawImage(bmp, new Rect(w.Left - region.X, w.Top - region.Y, bmp.PixelWidth, bmp.PixelHeight));
                }
            var full = new System.Windows.Media.Imaging.RenderTargetBitmap((int)region.Width, (int)region.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            full.Render(screen);
            Platform.Png.Save(Path.Combine(dir, $"f{n:0000}.png"), full);
            times.Add(clock.Elapsed.TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            if (++n < frames) return;
            timer.Stop();
            File.WriteAllLines(Path.Combine(dir, "frames.txt"), times);
            Shutdown();
        };
        timer.Start();
    }
    /// <summary>--render-sim: the 전분 second the meter starts at.</summary>
    const int SimMeterFrom = 60;

    /// <summary>The windows that draw <paramref name="part"/> (skills, gauge and undetached buffs share the main one).</summary>
    OverlayWindow[] WindowsOf(OverlayPart part) => part switch
    {
        OverlayPart.Debuffs => [_debuffs],
        OverlayPart.Judgment => [_judgment],
        OverlayPart.Amsu => [_amsu],
        OverlayPart.BarCount => [_raid],
        OverlayPart.Meter => [_meter],
        OverlayPart.Party => [.. _peers],
        OverlayPart.Support => [_support],
        OverlayPart.Durability => [_durability],
        OverlayPart.NonCombat => [_noncombat],
        _ => [_overlay, _buffs, _gauge],
    };

    /// <summary>--homework-demo: 설정 → 숙제 with a character, three picks and a week's clears (one of them 확인필요), in a temp file.</summary>
    void DemoHomework(Settings settings)
    {
        var gates = RaidData.Load(CharacterService.DefaultProfilesDir);
        var shipped = HomeworkData.Load(CharacterService.DefaultProfilesDir);
        var picks = Homework.Allocate(1700, shipped);
        settings.Homework.Characters =
        [
            new HomeworkCharacter { Name = "데모", ClassName = "워로드", Subclass = "고독한 기사", ItemLevel = 1700, Picks = [.. picks] },
            new HomeworkCharacter { Name = "밝기리", ClassName = "발키리", ItemLevel = 1660, FromCard = true, Picks = [.. Homework.Allocate(1660, shipped)] },   // read off its card
        ];
        // 원정대's cards (shot.ps1): the demo fights' characters with classes, levels and 전투력, supports among them
        (string Class, string Sub, int Level, double Power)[] more =
        [
            ("바드", "절실한 구원", 1690, 2980), ("소서리스", "점화", 1680, 2801), ("블레이드", "버스트", 1670, 2613), ("데빌헌터", "강화 무기", 1665, 2201),
            ("홀리나이트", "축복의 오라", 1660, 2330), ("기상술사", "질풍노도", 1650, 2105), ("슬레이어", "처단자", 1640, 1980), ("도화가", "만개", 1640, 1902),
            ("워로드", "전투 태세", 1620, 1850), ("발키리", "해방자", 1610, 1790),
        ];
        settings.Homework.Characters.AddRange(more.Select((m, i) => new HomeworkCharacter
        {
            Name = $"캐릭터{i + 1:00}", ClassName = m.Class, Subclass = m.Sub, ItemLevel = m.Level, Picks = [.. Homework.Allocate(m.Level, shipped)],
        }));
        settings.CombatPower = more.Select((m, i) => ($"캐릭터{i + 1:00}", m))
            .ToDictionary(x => x.Item1, x => new Dictionary<string, double> { [CombatPowerBook.KeyOf(x.m.Sub)] = x.m.Power });
        settings.CombatPower["데모"] = new() { [CombatPowerBook.KeyOf("고독한 기사")] = 3214 };
        var store = new HomeworkStore(Path.Combine(Path.GetTempPath(), "GaugeOverlay-demo-homework.json"));
        File.Delete(Path.Combine(Path.GetTempPath(), "GaugeOverlay-demo-homework.json"));
        var now = DateTime.Now;
        if (picks.Count >= 2)
        {
            store.Add(new HomeworkClear("데모", picks[0].Raid, picks[0].Difficulty, now), now);
            store.Add(new HomeworkClear("데모", picks[1].Raid, picks[1].Difficulty, now, Unsure: true), now);
        }
        var homework = new HomeworkService(settings, gates, shipped, [], store, new RecordStore(Path.Combine(Path.GetTempPath(), "GaugeOverlay-demo-records")), Dispatcher, () => { }, () => { }, () => true);
        var args = Environment.GetCommandLineArgs();   // the question on 원정대, or =known its 다시 고르기 line (name-ask.plan.md)
        if (args.Contains("--name-ask")) homework.AskForDemo();
        else if (args.Contains("--name-ask=known")) homework.AskForDemo(settings.Homework.Characters.FirstOrDefault()?.Name);
        _settingsWindow.Homework = homework;
    }
}
