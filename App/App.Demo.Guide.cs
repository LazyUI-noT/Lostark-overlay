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

    /// <summary>The status card: 1 after a fit, 2 a size wrong, 3 a size switched.</summary>
    static (string Title, IReadOnlyList<CardRow> Rows) DemoCard(int page)
    {
        var marks = DemoGuide(page == 2 ? 5 : 6).Sizes;
        var s = page switch
        {
            2 => StatusCard.Seen(new(), marks),
            3 => StatusCard.Switched(new(), new SizeOffer(GameSize.Buff, 120)),
            _ => StatusCard.Fitted(new()),
        };
        return (StatusCard.Title(StatusCard.Step(s, may: true, TimeSpan.Zero)), StatusCard.Rows("1920×1080, HUD 100%", page == 1 ? DemoGuide(5).Sizes! with { Buff = new SizeState(120) } : marks));
    }

    /// <summary>The primary screen, as if the game filled it.</summary>
    static PixelRect DemoView() => System.Windows.Forms.Screen.PrimaryScreen?.Bounds is { } r ? new(r.X, r.Y, r.Width, r.Height) : new(0, 0, 1920, 1080);
}
