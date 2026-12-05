using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>--demo --skill-info-shot=&lt;png&gt; [--skill-info-res=2560x1440] [--skill-info-mode=list|nokeys|first|message]: draws the
    /// 스킬 정보 view (skill-info.plan.md) with sample skills over a dark game area into a PNG and quits.</summary>
    bool SkillInfoShot(string[] args)
    {
        string? Flag(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}=", StringComparison.Ordinal))?[(name.Length + 3)..];
        if (Flag("skill-info-shot") is not { } path) return false;
        var res = (Flag("skill-info-res") ?? "2560x1440").Split('x');
        var vp = new Viewport(0, 0, int.Parse(res[0]), int.Parse(res[1]));
        var mode = Flag("skill-info-mode") ?? "list";
        var fit = new Fit(110);
        var slots = SlotInfo.All.ToDictionary(s => s, s => GaugeOverlay.Core.Vision.Geometry.Slot(s, vp, fit));
        SkillInfo Info(string name, int?[] t, double cd, string grade, int? st, int mana, int type = 0) => new(name, "", type, t, cd, mana, true, grade, st);
        SkillInfo[] skills =
        [
            Info("실드 대시", [null, null, null], 45, "상", null, 747, 1), Info("버스트 캐넌", [2, 3, 2], 18.14, "최상", 604, 521),
            Info("차지 스팅거", [1, 1, 2], 18.94, "중", 267, 469), Info("대쉬 어퍼 파이어", [3, 2, 1], 10.79, "중상", 388, 363),
            Info("방패 격동", [1, null, 2], 8.09, "상", 412, 47), Info("리프 어택", [2, 1, 1], 13.29, "중", 206, 71),
            Info("방패 돌진", [1, 2, 1], 13.29, "중", null, 71), Info("방패 밀치기", [3, 1, 2], 6.65, "상", 430, 47),
            Info("파이어 불릿", [1, 3, 3], 5.82, "중", 295, 59), new("아덴 스킬", "", SkillInfoCalc.AdenType, [null, null, null], 24.93, null, false, null, null),
        ];
        SlotId[] on = [SlotId.각성기, SlotId.일반1, SlotId.일반2, SlotId.일반3, SlotId.일반4, SlotId.일반5, SlotId.일반6, SlotId.일반7, SlotId.일반8, SlotId.아덴1];
        SkillSnap Snap(SkillInfo i, double gem = 20) => new(i.Name, [.. i.Tripods], null, gem, i.Cooldown, i.Mana, i.Stagger);
        var before = skills.ToDictionary(s => s.Name, s => Snap(s));
        before["버스트 캐넌"] = before["버스트 캐넌"] with { Cooldown = 18.95 };
        before["대쉬 어퍼 파이어"] = before["대쉬 어퍼 파이어"] with { Tripods = [3, 1, 3], Stagger = 301 };
        before["방패 밀치기"] = before["방패 밀치기"] with { Cooldown = 6.21, Gem = 24 };
        var at = new DateTime(2026, 11, 24, 12, 5, 0, DateTimeKind.Utc);
        var old = new SkillInfoSnapshot(at.AddDays(-1), 4012.55, 16.9, [.. before.Values]);
        var now = new SkillInfoSnapshot(at, 4031.2, 16.9, [.. skills.Select(i => Snap(i, i.Name == "버스트 캐넌" ? 24 : 20))]);
        var rows = SkillInfoPlace.Ordered(skills.Zip(on, (i, slot) => new SkillInfoRow(mode == "nokeys" ? null : slot, i)))
            .Select(r => new SkillInfoWindow.SkillRow(r.Slot is { } s ? SlotInfo.DefaultKey(s) : "", r.Info, mode == "first" ? null : before[r.Info.Name])).ToList();
        var view = new SkillInfoWindow.View();
        view.Set(mode == "message"
            ? SkillInfoWindow.Frame.Says(vp, "스킬 정보 · 캐릭터", "로아 API 키 없음: 설정 → 로아 API에서 키를 넣으세요.")
            : new(vp, "캐릭터 (워로드 · 고독한 기사)", now.CombatPower, Role.딜러,
                mode == "nokeys" ? "스킬창 못 찾음: 스킬창 맞추기를 하면 키도 표시합니다." : null, rows,
                mode == "first" ? [] : SkillInfoChange.Lines(old, now), mode == "first" ? null : old.At.ToLocalTime(), at.ToLocalTime()));
        view.Measure(new Size(vp.Width, vp.Height));
        view.Arrange(new Rect(0, 0, vp.Width, vp.Height));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x3A)), null, new Rect(0, 0, vp.Width, vp.Height));
            foreach (var r in slots.Values) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xA0, 0x60, 0x20)), null, new Rect(r.X, r.Y, r.Width, r.Height));
        }
        var bmp = new RenderTargetBitmap(vp.Width, vp.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Render(view);   // drawn on top, at its own pixels
        Platform.Png.Save(path, bmp);
        Shutdown();
        return true;
    }
}
