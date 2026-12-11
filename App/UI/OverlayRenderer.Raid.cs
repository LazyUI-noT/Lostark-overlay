using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The 줄 수 창 (설정 → 레이드, spec § B): the boss bar count as a number on its background colour, glowing gold while
/// an alert is on. Nothing while no gate is recognised.</summary>
public sealed partial class OverlayRenderer
{
    const double RaidLength = 2.2, RaidThickness = 0.8;   // × a skill box, × the window's 너비 / 높이
    const double RaidText = 0.62;                          // the number, share of the cell's height
    const double RaidGlowPeriod = 0.8;                     // s per pulse
    static readonly Color RaidGlow = Color.FromRgb(0xFF, 0xC8, 0x3C);

    /// <summary>The 줄 수 창 alone.</summary>
    public bool RaidOnly { get; set; }

    /// <summary>Right click on a line mark (only in the 내 오버레이 canvas, where the window can be hit): the gate and the line whose 알림 to toggle.</summary>
    public event Action<GaugeOverlay.Core.Data.RaidGate, int>? RaidMarkToggled;

    IReadOnlyList<RaidMarks.Mark> RaidMarkList() =>
        RaidMarks.Of(_player?.Snapshot.Raid?.Gate, Settings.Raids, Settings.Phases.On);

    // Marks sit along the cell's bottom edge, evenly spread; white = 알림 on, dimmed = off.
    Rect RaidMarkRect(int i, int n)
    {
        var cell = RaidCell();
        double d = Math.Max(4, cell.Height * 0.16), slot = cell.Width / n;
        return new(cell.X + slot * i + (slot - d) / 2, cell.Bottom - d - cell.Height * 0.08, d, d);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (RaidOnly && _player?.Snapshot.Raid?.Gate is { } gate)
        {
            var marks = RaidMarkList();
            var at = e.GetPosition(this);
            for (int i = 0; i < marks.Count; i++)
                if (RaidMarkRect(i, marks.Count) is var r && new Rect(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4).Contains(at))
                {
                    RaidMarkToggled?.Invoke(gate, marks[i].Line);
                    e.Handled = true;
                    return;
                }
        }
        base.OnMouseRightButtonUp(e);
    }

    Rect RaidCell() => new(Bleed, Bleed, BoxSize(Settings.Raids.Width, RaidLength), BoxSize(Settings.Raids.Height, RaidThickness));

    Size RaidPanelSize()
    {
        var c = RaidCell();
        return new(c.Right + Bleed, c.Bottom + Bleed);
    }

    void DrawRaid(DrawingContext dc, double ms, bool reduced)
    {
        if (_player?.Snapshot.Raid is not { } status) return;
        var r = Settings.Raids;
        var cell = RaidCell();
        double corner = cell.Height * 0.15;
        dc.PushOpacity(Math.Clamp(r.Opacity, 0.1, 1));
        dc.DrawRoundedRectangle(Solid(UiColor.Parse(r.Background, Color.FromArgb(0xCC, 0x10, 0x14, 0x18))), null, cell, corner, corner);
        if (status.Text is { } text) DrawOutlined(dc, cell, text, Math.Round(cell.Height * RaidText * 0.55 / TimerFontStep) * TimerFontStep);
        else
        {
            double font = Math.Round(cell.Height * RaidText / TimerFontStep) * TimerFontStep;
            DrawOutlined(dc, cell, status.Count?.ToString(CultureInfo.InvariantCulture) ?? "–", font);
        }
        var marks = RaidMarkList();
        for (int i = 0; i < marks.Count; i++)
        {
            var m = RaidMarkRect(i, marks.Count);
            dc.DrawEllipse(Solid(marks[i].On ? Colors.White : Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), null, new Point(m.X + m.Width / 2, m.Y + m.Height / 2), m.Width / 2, m.Height / 2);
        }
        if (status.Glow)
        {
            // Under reduced motion a steady ring; else it pulses, and the render loop runs for it.
            double alpha = reduced ? 1 : 0.55 + 0.45 * Math.Sin(ms / 1000 * 2 * Math.PI / RaidGlowPeriod);
            var pen = new Pen(Solid(Color.FromArgb((byte)(255 * alpha), RaidGlow.R, RaidGlow.G, RaidGlow.B)), Math.Max(2, cell.Height * 0.08));
            var ring = new Rect(cell.X + pen.Thickness / 2, cell.Y + pen.Thickness / 2, cell.Width - pen.Thickness, cell.Height - pen.Thickness);
            dc.DrawRoundedRectangle(null, pen, ring, corner, corner);
            _animating |= !reduced && _frozenAt is null;
        }
        dc.Pop();
    }
}
