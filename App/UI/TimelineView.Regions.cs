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
    void DrawRegions(DrawingContext dc, FightRecord r, double y, double bottom, Brush fg)
    {
        if (_regions.Count == 0) return;
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        var (band, gold, faint) = (Faint(fg, 0.07).Brush, Frozen(new SolidColorBrush(Mine)), Faint(fg, 0.65).Brush);
        for (int i = 0; i < _regions.Count; i++)
        {
            var region = _regions[i];
            double x0 = Math.Max(LabelW, X(0, region.From)), x1 = Math.Min(LabelW + PlotW, XEnd(0, region.To));
            if (i > 0) dc.DrawLine(RegionLinePen, new(X(0, region.From), y), new(X(0, region.From), bottom));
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
    void DrawSpan(DrawingContext dc, FightRecord r, double top, double bottom, Brush fg)
    {
        if (_span is not { } span) return;
        double x0 = Math.Max(LabelW, Xc(span.From)), x1 = Math.Min(LabelW + PlotW, Xc(span.To));
        if (x1 - x0 < 1) return;
        dc.DrawRectangle(Faint(fg, 0.12).Brush, new Pen(Faint(fg, 0.45).Brush, 1), new Rect(x0, top, x1 - x0, bottom - top));
        var (from, to) = _map.Own(0, span.From, span.To) ?? (0, 0);   // the opened fight's seconds in the range: a gap counts nothing
        if (_spanFigures is not { } cached || !ReferenceEquals(cached.Record, r) || cached.From != from || cached.To != to)
            _spanFigures = cached = (r, from, to, to > from ? SpanMath.Of(r, r.Me, from, to) : null);
        var mine = cached.Figures;
        bool support = mine?.Support ?? SpanMath.IsSupport(r, r.Me);
        string text = mine is { } f
            ? $"{Clock(f.Seconds)} · {SpanMath.AmountWord(support)} {AmountText.Damage(f.Amount)} · {SpanMath.RateWord(support)} {AmountText.Dps(f.PerSecond)}"
            : $"{Clock(to - from)} · 기록 없음";
        var line = Format(text, 12 * _font, Frozen(new SolidColorBrush(Mine)), true, 2000);
        double w = line.WidthIncludingTrailingWhitespace + 12, h = line.Height + 6;
        double x = Math.Clamp((x0 + x1 - w) / 2, LabelW, Math.Max(LabelW, LabelW + PlotW - w));
        double y = top + 22 * _font;   // under the curves' key line
        dc.DrawRoundedRectangle(TipBack, new Pen(Frozen(new SolidColorBrush(Mine)), 1), new Rect(x, y, w, h), 4, 4);
        dc.DrawText(line, new(x + 6, y + 3));
    }

    // 대난투: a see-through red zone down the block, under the curves.
    void DrawGimmickZones(DrawingContext dc, double y, double bottom)
    {
        foreach (var (from, to) in _gimmickZones)
            foreach (var (x0, x1) in Stretch(0, from, to))
                dc.DrawRectangle(GimmickZone, null, new Rect(x0, y, x1 - x0, bottom - y));
    }

    // 대난투's start and end: a phase's dashed line down the block. A zone has 대난투 centred at the top of the curves, and under it
    // its own DPS and the picked skill, read like a 구간's (PhaseView.Gimmick), over the part of the zone in view; a zone too narrow
    // keeps the name only, or nothing. No 입장 / 종료 words. An older fight's start without a zone reads "대난투 입장".
    IReadOnlyList<FightFigures> _zoneFigures = [];   // one per zone, the opened fight's
    const double EndFlagW = 100;   // an end flag's widest ("클리어 10:00"), at 글자 크기 100

    void DrawGimmicks(DrawingContext dc, double y, double bottom)
    {
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        double size = 10 * _font;
        foreach (var ((from, to), figures) in _gimmickZones.Zip(_zoneFigures))
        {
            var (at, room) = PhaseView.Visible(X(0, from), XEnd(0, to), LabelW, LabelW + PlotW);
            // Comparing, a fight's end flag near the zone sits over these rows (DrawEndFlags): they go under the flags.
            bool flagged = Comparing && Enumerable.Range(0, _fights.Count).Any(f => XEnd(f, _fights[f].Record.Duration) is var end
                && end > at - EndFlagW * _font && end < at + room + EndFlagW * _font);
            double title = y + (flagged ? 18 + _fights.Count * 19 : 14) * _font, row = title + 14 * _font;
            var name = Format("대난투", size, BossBadInk, false, 200);
            var line = PhaseView.Figure(figures, PickOf(0), KeyName);
            var rate = FigureText(line.Rate, 0);
            var skill = line.Skill is { } used ? FigureText(used, 0) : null;
            double widest = Math.Max(rate.WidthIncludingTrailingWhitespace, skill?.WidthIncludingTrailingWhitespace ?? 0);
            var (named, figured) = PhaseView.GimmickFit(room - 6, name.WidthIncludingTrailingWhitespace, widest);
            double mid = at + room / 2;
            if (named) dc.DrawText(name, new(mid - name.Width / 2, title));
            if (!figured) continue;
            dc.PushOpacity(0.75);   // the curves run under the figures
            dc.DrawRoundedRectangle(LeftOutVeil, null, new Rect(mid - widest / 2 - 3, row, widest + 6, (skill is null ? 1 : 2) * FigRowH + 1), 3, 3);
            dc.Pop();
            dc.DrawText(rate, new(mid - rate.WidthIncludingTrailingWhitespace / 2, row));
            if (skill is not null) dc.DrawText(skill, new(mid - skill.WidthIncludingTrailingWhitespace / 2, row + FigRowH));
        }
        foreach (var (t, enter) in _gimmicks)
        {
            double x = enter ? X(0, t) : XEnd(0, t);
            dc.DrawLine(PhasePen, new(x, y), new(x, bottom));
            if (_gimmickZones.Any(z => z.From == t || z.To == t)) continue;
            dc.DrawText(Format("대난투 입장", size, BossBadInk, false, 200), new(x + 3, y + 14 * _font));
        }
        dc.Pop();
    }

    // The boss's HP on its own scale, 100% at the top (or the tallest HP + shield): one line per bar over the curves, a heal in red,
    // a shield a red block stacked on the line until it is gone. Drawn run by run, so no line crosses a gap.
    void DrawBossHp(DrawingContext dc, TimeWindow seen, double y, Brush fg)
    {
        var pen = new Pen(Faint(fg, 0.85).Brush, 1.6);
        double top = _bossTop = Math.Max(1, _bossHp.SelectMany(b => b.Points).Select(p => p.Hp + p.Shield).DefaultIfEmpty(1).Max());
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, _curveH)));
        foreach (var run in _map.Runs(0))
            foreach (var bar in _bossHp)
            {
                Point At(double t, double share) => new(Xc(run.X + t - run.From), y + _curveH - 4 - (_curveH - 8) * share / top);
                var near = bar.Points.Where(p => p.T >= Math.Max(run.From, seen.From - 1) && p.T <= Math.Min(run.To, seen.To + 1)).ToList();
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
    void DrawUnhittable(DrawingContext dc, double y, double bottom)
    {
        dc.PushClip(new RectangleGeometry(new(LabelW, y, PlotW, bottom - y)));
        foreach (var (from, to) in _unhittable)
            foreach (var (x0, x1) in Stretch(0, from, to))
            {
                dc.DrawRectangle(UnhittableBand, null, new Rect(x0, y, x1 - x0, bottom - y));
                var label = Format(UnhittableLabel, 10 * _font, UnhittableInk, false, 400);
                if (label.WidthIncludingTrailingWhitespace + 6 <= x1 - x0) dc.DrawText(label, new(x0 + 3, y + 2));
            }
        dc.Pop();
    }
}
