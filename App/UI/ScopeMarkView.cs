using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>A scope mark (settings-redesign.plan.md; shapes by the user, 2026-12-02): a purple square with P for the profile, an orange
/// shield with a sword for the 직업각인, a globe for one for all, a grey ring with 캐 for per character. The tooltip and the screen-reader name are the same sentence (<see cref="ScopeMarks.Tip"/>).
/// <see cref="Update"/> follows the picked profile and 편집 중. <c>small</c> is the row's mark, after a label.</summary>
internal sealed class ScopeMarkView : Border
{
    /// <summary>The theme keys the ring and the globe read; the window sets them in PaintRail (legible on the card).</summary>
    public const string ProfileBrushKey = "GaugeScopeProfileBrush", GlobeBrushKey = "GaugeScopeGlobeBrush", ClassBrushKey = "GaugeScopeClassBrush";

    const string ShieldPath = "M 8,1.2 L 2.4,3.2 L 2.4,7.6 C 2.4,10.9 4.8,13.3 8,14.9 C 11.2,13.3 13.6,10.9 13.6,7.6 L 13.6,3.2 Z";
    const string SwordPath = "M 8,3.6 L 8,10.4 M 5.9,9.6 L 10.1,9.6 M 8,10.4 L 8,12.6";
    const string GlobePath = "M 2.5,10 A 7.5,7.5 0 1 1 17.5,10 A 7.5,7.5 0 1 1 2.5,10 Z M 2.5,10 L 17.5,10 M 10,2.5 C 12.2,4.6 13.2,7.1 13.2,10 C 13.2,12.9 12.2,15.4 10,17.5 C 7.8,15.4 6.8,12.9 6.8,10 C 6.8,7.1 7.8,4.6 10,2.5 Z";

    readonly bool _small;
    readonly string? _fixedTip;

    public Scope Scope { get; }

    /// <param name="fixedTip">A mark that isn't about the picked profile or 편집 중 (the 복사 page's): this tip, no number or letter.</param>
    public ScopeMarkView(Scope scope, bool small, string? fixedTip = null)
    {
        (Scope, _small, _fixedTip) = (scope, small, fixedTip);
        Focusable = true;   // Tab reaches it, so the tooltip is not mouse-only
        Cursor = Cursors.Help;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.Transparent;
        KeyboardNavigation.SetIsTabStop(this, true);
        ToolTipService.SetInitialShowDelay(this, 100);
        ToolTipService.SetShowDuration(this, int.MaxValue);
        ToolTipService.SetShowsToolTipOnKeyboardFocus(this, true);
        Child = Build(scope, small);
        if (fixedTip is not null) ApplyTip(fixedTip);
    }

    /// <summary>The mark for the picked <paramref name="activeProfile"/> (0-based) and 편집 중's <paramref name="classKey"/>.</summary>
    public void Update(int activeProfile, string? classKey)
    {
        if (_fixedTip is not null) return;
        ApplyTip(ScopeMarks.Tip(Scope, activeProfile, classKey));
    }

    void ApplyTip(string tip)
    {
        ToolTip = new TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        AutomationProperties.SetName(this, tip);
    }

    static UIElement Build(Scope scope, bool small)
    {
        double size = small ? 14 : 20, font = small ? 9 : 11;
        switch (scope)
        {
            case Scope.Profile:   // a purple square with P (user, 2026-12-02); the tooltip names the profile
                {
                    var text = new TextBlock { Text = "P", FontSize = font, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    var square = new Border { Width = size, Height = size, CornerRadius = new(small ? 2.5 : 3.5), Child = text };
                    square.SetResourceReference(Border.BackgroundProperty, ProfileBrushKey);
                    return square;
                }
            case Scope.Class:   // an orange shield with a sword in the middle (user, 2026-12-02); the tooltip names the 직업각인
                {
                    var shield = new Path { Data = Geometry.Parse(ShieldPath) };
                    shield.SetResourceReference(Shape.FillProperty, ClassBrushKey);
                    var sword = new Path { Data = Geometry.Parse(SwordPath), Stroke = Brushes.White, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    var glyph = new Grid { Width = 16, Height = 16 };
                    glyph.Children.Add(shield);
                    glyph.Children.Add(sword);
                    return new Viewbox { Width = size, Height = size, Child = glyph };
                }
            case Scope.Character:   // a grey ring with 캐: per character (직업 인식)
                {
                    var text = new TextBlock { Text = "캐", FontSize = font - 1, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    text.SetResourceReference(TextBlock.ForegroundProperty, GlobeBrushKey);
                    var ring = new Border { Width = size, Height = size, CornerRadius = new(size / 2), BorderThickness = new(small ? 1.25 : 1.5), Child = text };
                    ring.SetResourceReference(Border.BorderBrushProperty, GlobeBrushKey);
                    return ring;
                }
            default:
                {
                    var globe = new Path { Data = Geometry.Parse(GlobePath), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, Width = 20, Height = 20 };
                    globe.SetResourceReference(Shape.StrokeProperty, GlobeBrushKey);
                    return new Viewbox { Width = size, Height = size, Child = globe };
                }
        }
    }
}
