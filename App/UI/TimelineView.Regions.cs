using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// The overlays on the chart: the fight's regions, the dragged range, 대난투 zones and marks, the boss HP, where nobody could hit the boss.
sealed partial class TimelineView
{
    // A dashed line down the whole block at each region's start; above the curves its name, my damage and DPS in it, its length and the boss HP lost.
    void DrawRegions(DrawingContext dc, FightRecord r, double offset, double y, double bottom, Brush fg)
    {
        if (_regions.Count == 0) return;
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        var (band, gold, faint) = (Faint(fg, 0.07).Brush, Frozen(new SolidColorBrush(Mine)), Faint(fg, 0.65).Brush);
        for (int i = 0; i < _regions.Count; i++)
        {
            var region = _regions[i];
            double x0 = Math.Max(LabelW, X(region.From, offset)), x1 = Math.Min(LabelW + PlotW, X(region.To, offset));
            if (i > 0) dc.DrawLine(RegionLinePen, new(X(region.From, offset), y), new(X(region.From, offset), bottom));
            if (x1 - x0 < 1) continue;
            if (i % 2 == 1) dc.DrawRectangle(band, null, new Rect(x0, y, x1 - x0, StripH - 4));
            void Centred(string text, double top, double size, Brush brush, bool bold = false)
            {
                var line = Format(text, size * _font, brush, bold, Math.Max(1, x1 - x0 - 6));
                (line.TextAlignment, line.MaxLineCount, line.Trimming) = (TextAlignment.Center, 1, TextTrimming.CharacterEllipsis);
                dc.DrawText(line, new(x0 + 3, y + top * _font));
            }
            Centred(region.Name, 1, 12, fg, bold: true);
            if (region.Players.FirstOrDefault(p => p.Name == r.Me) is { } mine)
            {
                string full = $"{AmountText.Damage(mine.Damage)} · {SpanMath.RateWord(SpanMath.IsSupport(r, r.Me))} {AmountText.Dps(mine.Dps)}";   // a narrow region drops the word, not the number
                bool fits = Format(full, 11 * _font, gold, false, 2000).WidthIncludingTrailingWhitespace <= x1 - x0 - 6;
                Centred(fits ? full : $"{AmountText.Damage(mine.Damage)} · {AmountText.Dps(mine.Dps)}", 16, 11, gold);
            }
            Centred($"{Clock(region.To - region.From)} · {(region.BossTaken is { } boss ? $"보스 {AmountText.Damage(boss)}" : "보스 HP ???")}", 31, 10, faint);
        }
        dc.Pop();
    }

    // The dragged range: a band down the curves and rows, and over it my amount, per second and length (조피 · 조피/s for a support).
    void DrawSpan(DrawingContext dc, FightRecord r, double offset, double top, double bottom, Brush fg)
    {
        if (_span is not { } span) return;
        double x0 = Math.Max(LabelW, LabelW + _window.X(span.From, PlotW)), x1 = Math.Min(LabelW + PlotW, LabelW + _window.X(span.To, PlotW));
        if (x1 - x0 < 1) return;
        dc.DrawRectangle(Faint(fg, 0.12).Brush, new Pen(Faint(fg, 0.45).Brush, 1), new Rect(x0, top, x1 - x0, bottom - top));
        if (_spanFigures is not { } cached || !ReferenceEquals(cached.Record, r) || cached.From != span.From + offset || cached.To != span.To + offset)
            _spanFigures = cached = (r, span.From + offset, span.To + offset, SpanMath.Of(r, r.Me, span.From + offset, span.To + offset));
        var mine = cached.Figures;
        bool support = mine?.Support ?? SpanMath.IsSupport(r, r.Me);
        string text = mine is { } f
            ? $"{Clock(f.Seconds)} · {SpanMath.AmountWord(support)} {AmountText.Damage(f.Amount)} · {SpanMath.RateWord(support)} {AmountText.Dps(f.PerSecond)}"
            : $"{Clock(span.To - span.From)} · 기록 없음";
        var line = Format(text, 12 * _font, Frozen(new SolidColorBrush(Mine)), true, 2000);
        double w = line.WidthIncludingTrailingWhitespace + 12, h = line.Height + 6;
        double x = Math.Clamp((x0 + x1 - w) / 2, LabelW, Math.Max(LabelW, LabelW + PlotW - w));
        double y = top + 22 * _font;   // under the curves' key line
        dc.DrawRoundedRectangle(TipBack, new Pen(Frozen(new SolidColorBrush(Mine)), 1), new Rect(x, y, w, h), 4, 4);
        dc.DrawText(line, new(x + 6, y + 3));
    }

    // 대난투: a see-through red zone down the block, under the curves.
    void DrawGimmickZones(DrawingContext dc, double offset, double y, double bottom)
    {
        foreach (var (from, to) in _gimmickZones)
        {
            double x0 = Math.Max(LabelW, X(from, offset)), x1 = Math.Min(LabelW + PlotW, X(to, offset));
            if (x1 > x0) dc.DrawRectangle(GimmickZone, null, new Rect(x0, y, x1 - x0, bottom - y));
        }
    }

    // 대난투's start and end: a phase's dashed line down the block, named at the top of the curves (user, 2026-11-05): a zone's
    // "대난투" centred over it, "입장" right of its start line and "종료" left of its end line a row below, all inside it; an older
    // fight's start without a zone as "대난투 입장".
    void DrawGimmicks(DrawingContext dc, double offset, double y, double bottom)
    {
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        double size = 10 * _font, title = y + 14 * _font, row = y + 28 * _font;
        foreach (var (from, to) in _gimmickZones)
        {
            var name = Format("대난투", size, BossBadInk, false, 200);
            double mid = (Math.Max(LabelW, X(from, offset)) + Math.Min(LabelW + PlotW, X(to, offset))) / 2;
            dc.DrawText(name, new(mid - name.Width / 2, title));
        }
        foreach (var (t, enter) in _gimmicks)
        {
            double x = X(t, offset);
            dc.DrawLine(PhasePen, new(x, y), new(x, bottom));
            bool zoned = _gimmickZones.Any(z => z.From == t || z.To == t);
            var text = Format(!zoned ? "대난투 입장" : enter ? "입장" : "종료", size, BossBadInk, false, 200);
            dc.DrawText(text, !zoned ? new(x + 3, title) : enter ? new(x + 3, row) : new(x - 3 - text.Width, row));
        }
        dc.Pop();
    }

    // The boss's HP on its own scale, 100% at the top (or the tallest HP + shield): one line per bar over the curves, a heal in red,
    // a shield a red block stacked on the line until it is gone.
    void DrawBossHp(DrawingContext dc, double offset, TimeWindow seen, double y, Brush fg)
    {
        var pen = new Pen(Faint(fg, 0.85).Brush, 1.6);
        double top = _bossTop = Math.Max(1, _bossHp.SelectMany(b => b.Points).Select(p => p.Hp + p.Shield).DefaultIfEmpty(1).Max());
        Point At(double t, double share) => new(X(t, offset), y + _curveH - 4 - (_curveH - 8) * share / top);
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, _curveH)));
        foreach (var bar in _bossHp)
        {
            var near = bar.Points.Where(p => p.T >= seen.From - 1 && p.T <= seen.To + 1).ToList();
            for (int i = 0; i < near.Count; i++)
            {
                if (near[i].Shield <= 0) continue;
                int end = i;
                while (end + 1 < near.Count && near[end + 1].Shield > 0) end++;
                DrawShield(dc, near.GetRange(i, end - i + 1), At);
                i = end;
            }
            if (near.Count >= 2) Line(dc, near.Select(p => At(p.T, p.Hp)), pen);
            foreach (var heal in bar.Heals)
            {
                var rise = near.Where(p => p.T >= heal.From && p.T <= heal.To).ToList();
                if (rise.Count >= 2) Line(dc, rise.Select(p => At(p.T, p.Hp)), HealPen);
            }
        }
        dc.Pop();
    }

    static void DrawShield(DrawingContext dc, List<BossHpPoint> run, Func<double, double, Point> at)
    {
        var block = new StreamGeometry();
        using (var c = block.Open())
        {
            c.BeginFigure(at(run[0].T, run[0].Hp), true, true);
            c.PolyLineTo([.. run.Select(p => at(p.T, p.Hp + p.Shield))], false, false);
            c.PolyLineTo([.. Enumerable.Reverse(run).Select(p => at(p.T, p.Hp))], false, false);
        }
        block.Freeze();
        dc.DrawGeometry(BossShieldFill, null, block);
        if (run.Count >= 2) Line(dc, run.Select(p => at(p.T, p.Hp + p.Shield)), ShieldPen);
    }

    // Where nobody could hit the boss: a band down the chart, skills and buffs, under the curves (Timeline.BossUnhittable).
    void DrawUnhittable(DrawingContext dc, double offset, double y, double bottom)
    {
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        foreach (var (from, to) in _unhittable)
        {
            double x0 = Math.Max(LabelW, X(from, offset)), x1 = Math.Min(LabelW + PlotW, X(to, offset));
            if (x1 <= x0) continue;
            dc.DrawRectangle(UnhittableBand, null, new Rect(x0, y, x1 - x0, bottom - y));
            var label = Format(UnhittableLabel, 10 * _font, UnhittableInk, false, 400);
            if (label.WidthIncludingTrailingWhitespace + 6 <= x1 - x0) dc.DrawText(label, new(x0 + 3, y + 2));
        }
        dc.Pop();
    }
}
