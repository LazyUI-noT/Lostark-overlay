using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>What the 기본 화면 is built from (base-image.plan.md): the monitor, the game window's client rect while the game runs,
/// and the screen and HUD as <see cref="ScreenSummary.HudPick"/> picks them. Screen pixels. <see cref="Fit"/> null: nothing is
/// known, HUD 100 is assumed.</summary>
public sealed record BaseSceneInput(PixelRect Monitor, PixelRect? GameClient, ManualScreen? Screen, Fit? Fit, LayoutSource Source);

/// <summary>One piece and where it goes on screen.</summary>
public sealed record PlacedPiece(BasePiece Piece, PixelRect Dest);

/// <summary>The 기본 화면 for one screen: the game area and each piece in it. <see cref="ScreenKnown"/>: a screen was saved or typed;
/// <see cref="ScreenMatches"/>: it is the size of the window the scene is drawn for (the monitor while the game is closed);
/// <see cref="GameOpen"/>: the game window was found.</summary>
public sealed record BaseSceneLayout(Viewport Game, IReadOnlyList<PlacedPiece> Pieces, LayoutSource Source, bool ScreenKnown, bool ScreenMatches,
    bool GameOpen = false)
{
    /// <summary>Read from the game (자동 맞추기 or 수동 조정 on a read fit) for this very window size.</summary>
    public bool Confirmed => Source is LayoutSource.Read or LayoutSource.Adjusted && ScreenKnown && ScreenMatches;

    public PixelRect Of(BasePiece piece) => Pieces.First(p => p.Piece == piece).Dest;
}

/// <summary>Places the 기본 화면's skill bar and boss HP bar where <see cref="Geometry"/> says the game draws them (base-image.plan.md),
/// a rough guide for placing the overlays until the player saves a picture of their own (user, 2026-11-28: placeholders, so no
/// 버프 크기 or 타겟 UI 버프 크기). Each keeps its offset from a Geometry anchor of its row, scaled as the HUD scales, so it follows
/// the resolution, the ratio and HUD 크기. Pure.</summary>
public static class BaseScene
{
    /// <summary>The HUD assumed when nothing is known (user, 2026-11-26: the first run assumes the monitor and HUD 100).</summary>
    public const double AssumedHud = 100;

    static readonly Viewport RefView = new(0, 0, 1920, 1080);
    static readonly Fit RefFit = new(Geometry.ReferenceHud);

    /// <summary>The scene for <paramref name="s"/> on <paramref name="monitor"/>, in the game window <paramref name="client"/> when
    /// the game runs: the screen as the canvas box takes it (<see cref="ScreenSummary.ScreenOf"/>) and the same HUD pick.</summary>
    public static BaseSceneLayout From(Settings s, PixelRect monitor, PixelRect? client)
    {
        var screen = ScreenSummary.ScreenOf(s);
        var (fit, source) = ScreenSummary.HudPick(s, screen);
        return Layout(new(monitor, client, screen, fit, source));
    }

    public static BaseSceneLayout Layout(BaseSceneInput input)
    {
        var window = input.GameClient ?? input.Monitor;
        // The game closed: a saved screen of another size than the monitor (windowed) is centred, never stretched to it.
        var area = input.GameClient is null && input.Screen is { } saved ? Centred(saved, input.Monitor) : window;
        var screen = input.Screen ?? new ManualScreen(area.Width, area.Height, false);
        var vp = Geometry.ManualViewport(area, screen);
        var fit = input.Fit ?? new Fit(AssumedHud);
        var pieces = BasePieces.All.Select(p => new PlacedPiece(p.Piece, Inside(Place(p, vp, fit), vp))).ToList();

        bool known = input.Screen is not null, matches = known && screen.Width == window.Width && screen.Height == window.Height;
        return new(vp, pieces, input.Source, known, matches,
            GameOpen: input.GameClient is not null);
    }

    /// <summary>The short line under the canvas and each 미리보기 when the placement wasn't read (null when it was).</summary>
    public static string? Note(BaseSceneLayout layout) => layout switch
    {
        { Confirmed: true } => null,
        { ScreenKnown: false } => "기본 화면 미확인: 모니터 크기와 HUD 100%로 놓았습니다.",
        { ScreenMatches: false, GameOpen: false } => "기본 화면 미확인: 게임이 꺼져 있어 저장된 해상도를 모니터 가운데에 놓았습니다.",
        { ScreenMatches: false } => "기본 화면 미확인: 게임 창 크기가 저장된 해상도와 다릅니다.",
        { Source: LayoutSource.Typed } => "기본 화면 미확인: 직접 입력한 값으로 놓았습니다.",
        _ => "기본 화면 미확인: HUD 100%로 놓았습니다.",
    };

    /// <summary>A piece's anchor point (a corner its row keeps still) and the scale its row draws at, both by the HUD.</summary>
    static (double X, double Y, double Scale) Anchor(BasePiece piece, Viewport vp, Fit fit)
    {
        double k = Geometry.Scale(vp, fit);
        if (piece == BasePiece.SkillBar)
        {
            var r = Geometry.BarRect(vp, fit);   // HUD about the bottom centre
            return (r.X, r.Bottom, k);
        }
        var bar = Geometry.BossBar(vp, fit);   // HUD about the top centre
        var text = Geometry.BossTextRow(vp, fit);
        return (Math.Min(bar.X, text.X), Math.Min(bar.Y, text.Y), k);
    }

    static PixelRect Place(BasePieceSpec spec, Viewport vp, Fit fit)
    {
        var (rx, ry, rk) = Anchor(spec.Piece, RefView, RefFit);
        var (nx, ny, nk) = Anchor(spec.Piece, vp, fit);
        double k = nk / rk;
        // Each edge rounded on its own, so the skill bar at the bottom ends on it.
        int x = (int)Math.Round(nx + (spec.Ref.X - rx) * k), y = (int)Math.Round(ny + (spec.Ref.Y - ry) * k);
        int right = (int)Math.Round(nx + (spec.Ref.Right - rx) * k), bottom = (int)Math.Round(ny + (spec.Ref.Bottom - ry) * k);
        return new(x, y, Math.Max(1, right - x), Math.Max(1, bottom - y));
    }

    /// <summary>The screen's own size centred on the monitor, shrunk at its ratio when bigger than it.</summary>
    static PixelRect Centred(ManualScreen screen, PixelRect monitor)
    {
        double k = Math.Min(1, Math.Min((double)monitor.Width / screen.Width, (double)monitor.Height / screen.Height));
        int w = (int)Math.Round(screen.Width * k), h = (int)Math.Round(screen.Height * k);
        return new(monitor.X + (monitor.Width - w) / 2, monitor.Y + (monitor.Height - h) / 2, w, h);
    }

    /// <summary>Moved inside the game area (rounding near its edge), cut to it only when bigger.</summary>
    static PixelRect Inside(PixelRect r, Viewport vp)
    {
        int w = Math.Min(r.Width, vp.Width), h = Math.Min(r.Height, vp.Height);
        return new(Math.Clamp(r.X, vp.X, vp.X + vp.Width - w), Math.Clamp(r.Y, vp.Y, vp.Y + vp.Height - h), w, h);
    }
}
