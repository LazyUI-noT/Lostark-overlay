using System.Collections.Immutable;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

/// <summary>--demo: what 시작하기 and the status card (auto-fit.plan.md) show without a game.</summary>
public partial class App
{
    /// <summary>시작하기's facts at a page: 1 nothing yet, 2 fitted, 3 class known, 4 key looked up, 5 a size wrong, 6 all done.</summary>
    static GuideFacts DemoGuide(int page) => new(
        GameRunning: true,
        Fit: page >= 2 ? "1920×1080, HUD 100%" : null,
        Character: page >= 3 ? "바드 · 진실된 용기" : null,
        KeySaved: page >= 4,
        KeyStatus: page >= 4 ? ApiStatus.정상 : null,
        Sizes: page switch
        {
            5 => new SizeMarks(new SizeState(100), new SizeState(120, SizeMark.Wrong, Rival: 110), new SizeState(100)),
            6 => new SizeMarks(new SizeState(100), new SizeState(120, SizeMark.Confirmed), new SizeState(100, SizeMark.Confirmed)),
            _ => null,
        });

    /// <summary>세팅 정보 (settings-card.plan.md): 1 after a fit (nothing seen yet), 2 a size wrong, 3 a size switched, 4 asked with every read
    /// seen, 5 one read off and the 전분 hidden, 6 암수 can't read, 7 the character unknown, 8 HUD ✗ with no fit for the skill bar.</summary>
    static CardView DemoCard(int page)
    {
        var marks = page switch
        {
            2 => DemoGuide(5).Sizes!,
            8 => new SizeMarks(new SizeState(100, SizeMark.Wrong, Rival: 110), new SizeState(120, SizeMark.Confirmed), new SizeState(100, SizeMark.Confirmed)),
            1 => DemoGuide(5).Sizes! with { Buff = new SizeState(120) },
            _ => DemoGuide(6).Sizes!,
        };
        var s = page switch
        {
            2 => StatusCard.Seen(new(), marks),
            3 => StatusCard.Switched(new(), new SizeOffer(GameSize.Buff, 120)),
            >= 4 => StatusCard.Asked(new(), may: true),
            _ => StatusCard.Fitted(new()),
        };
        const string bard = "바드 · 진실된 용기";
        var settings = new Settings { ActiveCharacter = page == 7 ? null : bard };
        settings.Characters[bard] = new CharacterSettings { Class = "바드", Subclass = "진실된 용기" };
        settings.Meter.On = true;
        settings.Amsu.On = page != 5;
        if (page == 5) settings.Meter.Show = false;
        var now = TimeSpan.FromSeconds(100);
        string[] ids = ["skill", "buff", "aden", "g-jeonbun", "boss", "dungeon", "amsu", "partypanel"];
        var board = ids.ToImmutableDictionary(id => id, id => new Detection(DetectMark.Concrete, TimeSpan.Zero,
            LastFound: page is 1 or 7 && id is "buff" or "g-jeonbun" or "boss" or "amsu" ? null : now - TimeSpan.FromSeconds(2)));
        if (page == 6) board = board.SetItem("amsu", new Detection(DetectMark.Failed, TimeSpan.Zero, Block: ReadBlock.TooSmall));
        if (page == 8) board = board.SetItem("skill", new Detection(DetectMark.Failed, TimeSpan.Zero, Block: ReadBlock.NoFit));
        var facts = new CardFacts(HasGauge: true, HasJudgment: false, PartyPanelWanted: true, AmsuTimed: page != 6, BrandTimed: page is 4 or 5);
        return new CardView(SettingsCard.Who(settings, page == 7 ? null : "하늘"), StatusCard.Title(StatusCard.Step(s, may: true, TimeSpan.Zero)),
            StatusCard.Rows("1920×1080, HUD 100%", marks), SettingsCard.Reads(settings, board, marks, facts, now));
    }

    /// <summary>The primary screen, as if the game filled it.</summary>
    static PixelRect DemoView() => System.Windows.Forms.Screen.PrimaryScreen?.Bounds is { } r ? new(r.X, r.Y, r.Width, r.Height) : new(0, 0, 1920, 1080);
}
