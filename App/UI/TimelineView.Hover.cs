using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

// The hover line, its tags and the regions' box.
sealed partial class TimelineView
{
    // The figures at the second under the line, each beside what it reads: a curve's value on that curve, a buff on its row, in its colour.
    void DrawHover(DrawingContext dc, FightRecord r, double offset, Dictionary<string, Color> colours, double hx, double top, double bottom)
    {
        double t = _window.From + (hx - LabelW) / PlotW * _window.Span + offset;
        dc.DrawLine(CrossPen, new(hx, top), new(hx, bottom));
        bool flip = hx > LabelW + PlotW * FlipAfter;
        _hoverAt ??= (hx, t);   // its time goes on the axis (DrawAxis), where the times are (user, 2026-11-05)
        var tags = new List<LineTag>();
        double CurveY(double share) => _curveTop + _curveH - 4 - (_curveH - 8) * share;
        void Figures(string who, RecordSample s, Brush ink, bool support)
        {
            if (_parts.HasFlag(ChartParts.Damage) && _dmgTop > 0) { double at = CurveY(s.Damage / _dmgTop); tags.Add(new(at, $"{who}{SpanMath.AmountWord(support)} {BossHpGraph.AmountText(s.Damage)}", ink, TagLine.Dashed, at)); }
            if (_parts.HasFlag(ChartParts.Dps) && _dpsTop > 0) { double at = CurveY(s.Dps / _dpsTop); tags.Add(new(at, $"{who}초당 {BossHpGraph.AmountText(s.Dps)}", ink, TagLine.Solid, at)); }
        }
        foreach (var g in r.Samples.GroupBy(s => s.Name).Where(g => Shows(g.Key)).OrderBy(g => g.Key != r.Me))
            if (g.LastOrDefault(s => s.T <= t) is { } s)
                Figures(g.Key == r.Me ? "" : $"{g.Key} ", s, Frozen(new SolidColorBrush(colours.GetValueOrDefault(g.Key, OthersNow[0]))), SpanMath.IsSupport(r, g.Key));
        for (int i = 0; i < _compared.Count; i++)   // the fights compared, at the same second on their own clocks
        {
            var (c, cOffset, _, label) = _compared[i];
            if (c.Samples.LastOrDefault(s => s.Name == c.Me && s.T <= t - offset + cOffset) is { } s)
                Figures($"{label} ", s, Frozen(new SolidColorBrush(ColourOf(i))), SpanMath.IsSupport(c, c.Me));
        }
        if (_parts.HasFlag(ChartParts.BossHp) && _bossHp.SelectMany(b => b.Points.Select(p => (b.Max, Point: p))).LastOrDefault(x => x.Point.T <= t) is { Point: { } hp, Max: var max })
        {
            long left = (long)(hp.Hp * max);
            string count = _hpPerLine(max) is { } size ? $" · {BossHpGraph.LinesLeft(left, size)}줄" : "";
            double at = CurveY(hp.Hp / _bossTop);
            tags.Add(new(at, $"보스 HP {BossHpGraph.AmountText(left)}{count} ({hp.Hp * 100:0.0}%)", TipText, TagLine.Solid, at));
            if (hp.Shield > 0) tags.Add(new(at, $"보스 보호막 +{hp.Shield * 100:0.0}%", BossBadInk));
            foreach (var heal in _bossHp.SelectMany(b => b.Heals).Where(h => h.From <= t && t <= h.To))
                tags.Add(new(at, $"보스 회복 +{heal.Gain * 100:0.0}%", BossBadInk));
        }
        if (_parts.HasFlag(ChartParts.Unhittable) && _unhittable.Any(q => q.From <= t && t <= q.To)) tags.Add(new(_curveTop, UnhittableLabel, UnhittableInk));
        if (_gimmickZones.Any(z => z.From <= t && t <= z.To)) tags.Add(new(_curveTop, "대난투 중", BossBadInk));

        double height = TagH * _font;
        var ys = Timeline.SpreadTags([.. tags.Select(x => x.Y)], height + TagGap, _curveTop + height / 2, _skillTop + SkillRowH - height / 2);
        for (int i = 0; i < tags.Count; i++)
        {
            if (tags[i].Dot is { } dot) dc.DrawEllipse(tags[i].Ink, null, new(hx, dot), 3.5, 3.5);
            DrawTag(dc, hx, ys[i], tags[i], flip);
        }
        DrawRowTags(dc, r, t, hx, flip);
        DrawRegionBox(dc, r, colours, t, hx, top, flip);
    }

    // On their own rows, in their own colours: my casts at this second, each buff up and the bomb.
    void DrawRowTags(DrawingContext dc, FightRecord r, double t, double hx, bool flip)
    {
        // The skills of the icons under the line (drawn on top), oldest first. A folded part has no tags.
        var casts = _skillsFolded ? [] : MyCasts(r);
        double offset = _shown.FirstOrDefault(x => ReferenceEquals(x.Record, r)).Offset;
        var under = Timeline.IconsUnder([.. casts.Select(e => X(e.T, offset))], IconPx, hx);
        var faces = _shown.FirstOrDefault(x => ReferenceEquals(x.Record, r)).Icons;
        string Named(SlotId s) => faces?.GetValueOrDefault(s)?.Skill?.Name ?? r.Skills?.GetValueOrDefault(s)?.Name ?? SlotName(s);
        if (under.Count > 0) DrawTag(dc, hx, _skillTop + SkillH / 2, new(0, string.Join(", ", under.Select(i => Named((SlotId)casts[i].What))), TipText), flip);
        if (_buffsFolded) return;
        var spans = Timeline.BuffSpans(r);
        var rows = BuffRows;
        for (int i = 0; i < rows.Length; i++)
        {
            var (kind, name, color) = rows[i];
            if (BuffLock.LineShown(kind, BuffLocked, r, DateTime.Now) && spans.Any(b => b.Kind == kind && b.From <= t && t < b.To))
                DrawTag(dc, hx, _buffTop + i * BuffH + BuffH / 2, new(0, name, Frozen(new SolidColorBrush(color))), flip);
        }
        if (r.AmsuOn && Timeline.AmsuSpans(r).FirstOrDefault(s => s.From <= t && t < s.To) is { To: > 0 } bomb)
            DrawTag(dc, hx, _buffTop + rows.Length * BuffH + BuffH / 2, new(0, bomb.Kind.ToString(), BombsNow.First(b => b.Kind == bomb.Kind).Lit.Brush), flip);
    }

    void DrawTag(DrawingContext dc, double hx, double y, LineTag tag, bool flip)
    {
        var text = Format(tag.Text, 11 * _font, TipText, false, 400 * _font);
        double sample = tag.Line == TagLine.None ? 0 : TagSample + 4, width = text.WidthIncludingTrailingWhitespace + sample + 10, height = TagH * _font;
        double x = flip ? hx - 8 - width : hx + 8;
        dc.DrawRoundedRectangle(TipBack, new Pen(tag.Ink, 1), new Rect(x, y - height / 2, width, height), 4, 4);
        if (tag.Line != TagLine.None)
            dc.DrawLine(new Pen(tag.Ink, 2) { DashStyle = tag.Line == TagLine.Dashed ? Dashed : DashStyles.Solid }, new(x + 5, y), new(x + 5 + TagSample, y));
        dc.DrawText(text, new(x + 5 + sample, y - text.Height / 2));
    }

    // Everyone's figures in the region under the line, on the side the tags leave free.
    void DrawRegionBox(DrawingContext dc, FightRecord r, Dictionary<string, Color> colours, double t, double hx, double top, bool flip)
    {
        if (_regions.LastOrDefault(x => x.From <= t) is not { } region) return;
        var lines = new List<(string Text, Brush Brush)> { ($"{region.Name} 구간 ({Clock(region.To - region.From)})", TipText) };
        foreach (var p in region.Players.Where(p => Shows(p.Name)))
            lines.Add(($"{p.Name}  구간 {SpanMath.AmountWord(SpanMath.IsSupport(r, p.Name))} {BossHpGraph.AmountText((long)p.Damage)} · {SpanMath.RateWord(SpanMath.IsSupport(r, p.Name))} {BossHpGraph.AmountText((long)p.Dps)}", Frozen(new SolidColorBrush(colours.GetValueOrDefault(p.Name, OthersNow[0])))));
        var texts = lines.Select(l => Format(l.Text, 11 * _font, l.Brush, false, 400 * _font)).ToList();
        double lineH = 16 * _font, w = texts.Max(f => f.WidthIncludingTrailingWhitespace) + 16, h = texts.Count * lineH + 10;
        double x = flip ? hx + 8 : hx - 8 - w;
        if (x < LabelW) return;   // no room on that side
        dc.DrawRoundedRectangle(TipBack, null, new Rect(x, top + 4, w, h), 4, 4);
        for (int i = 0; i < texts.Count; i++) dc.DrawText(texts[i], new(x + 8, top + 9 + i * lineH));
    }
}
