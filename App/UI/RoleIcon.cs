using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The game's role marks, drawn (user, 2026-12-07): crossed swords for 딜러, a cross for 서포터. Used by the 원정대 · 타임라인
/// page's 전투력 and the 정렬 buttons 기여도 % and 전투력; the 게임 메뉴's tags write the same pair as ⚔ / ✚ (HomeworkWindow).</summary>
static class RoleIcon
{
    static readonly Geometry SwordShape = Frozen(Geometry.Parse("M 3,3 L 11,11 M 13,3 L 5,11 M 9.3,12.7 L 12.7,9.3 M 3.3,9.3 L 6.7,12.7 M 11,11 L 13.5,13.5 M 5,11 L 2.5,13.5"));
    static readonly Geometry CrossShape = Frozen(Geometry.Parse("M 6,2 H 10 V 6 H 14 V 10 H 10 V 14 H 6 V 10 H 2 V 6 H 6 Z"));

    /// <summary>The mark of <paramref name="role"/>, <paramref name="size"/> pixels square. Null <paramref name="ink"/>: the text colour
    /// around it (the mark follows its button's lit or greyed text).</summary>
    public static FrameworkElement Of(Role role, Brush? ink = null, double size = 13)
    {
        var path = role == Role.서포터
            ? new Path { Data = CrossShape }
            : new Path { Data = SwordShape, StrokeThickness = 1.9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var dp = role == Role.서포터 ? Shape.FillProperty : Shape.StrokeProperty;
        if (ink is not null) path.SetValue(dp, ink);
        else path.SetBinding(dp, new System.Windows.Data.Binding(nameof(System.Windows.Controls.TextBlock.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Control), 1),
        });
        return new System.Windows.Controls.Viewbox
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new System.Windows.Controls.Canvas { Width = 16, Height = 16, Children = { path } },
        };
    }

    static Geometry Frozen(Geometry g)
    {
        g.Freeze();
        return g;
    }
}
