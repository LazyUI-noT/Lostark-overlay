namespace GaugeOverlay.Core.Domain;

/// <summary>The HUD pieces the 기본 화면 draws (base-image.plan.md; user, 2026-11-28: only these two, as a guide for placing the
/// overlays).</summary>
public enum BasePiece { SkillBar, BossBar }

/// <summary>One piece: its asset under App/Assets/base and the rect it was cut from, in Geometry's reference space (1920×1080,
/// HUD 110).</summary>
public sealed record BasePieceSpec(BasePiece Piece, string Asset, PixelRect Ref);

/// <summary>Each piece's reference rect, written once from the captures (tools/cut-base-pieces.py cuts the same rects; keep them
/// equal). Placeholders (status/decisions.md, 2026-11-28): plain rectangles from 1080p HUD 110 captures.</summary>
public static class BasePieces
{
    public static readonly IReadOnlyList<BasePieceSpec> All =
    [
        new(BasePiece.SkillBar, "skillbar.png", new(495, 925, 890, 155)),
        new(BasePiece.BossBar, "boss.png", new(520, 35, 750, 115)),
    ];

    public static BasePieceSpec Of(BasePiece piece) => All.First(p => p.Piece == piece);
}
