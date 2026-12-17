using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>The 캐릭 정보 오버레이 panel (noncombat-overlay.plan.md): on top the character, its 전투력 and its 변경점 (the old 스킬 정보
/// popup's plate; user, 2026-12-06), then one row per skill of the kinds turned on: the name,
/// then the chosen fields (트라이포드 as the tier dots of 스킬 정보, 재사용, 무력화, 소모) with the ▲▼ moves since the last build;
/// small column heads over the fields, the words of 스킬 정보's heads (소모 for 마나, since 기력 and 충격 show there too). No rows:
/// the note alone (no key, loading, API down). Its size follows the panel's 크기 (<see cref="NonCombatSettings.Width"/>); it draws
/// only what <see cref="Snapshot.NonCombat"/> holds, nothing moves.</summary>
public sealed partial class OverlayRenderer
{
    const double NonCombatFont = 13, NonCombatRow = 1.7, NonCombatHead = 0.78, NonCombatPad = 0.7, NonCombatGap = 1.0;
    const double NonCombatDot = 1.15, NonCombatDotGap = 0.2, NonCombatMoveGap = 0.3;
    static readonly Brush NonCombatPlate = Frozen(Color.FromArgb(0xD9, 0x10, 0x12, 0x16));
    static readonly Brush NonCombatDim = Frozen(Color.FromRgb(0x9A, 0x9A, 0xA2));
    static readonly Brush NonCombatDotInk = Frozen(Color.FromRgb(0x10, 0x10, 0x14));
    static readonly Brush NonCombatEmpty = Frozen(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
    static readonly Brush NonCombatGold = Frozen(Color.FromRgb(0xFF, 0xD8, 0x66));
    static readonly Brush NonCombatBetter = Frozen(Color.FromRgb(0xFF, 0x5C, 0x52));   // a gain red, a loss blue, as 스킬 정보
    static readonly Brush NonCombatWorse = Frozen(Color.FromRgb(0x5A, 0xA9, 0xFF));
    /// <summary>Tripod tiers as 스킬 정보: 1티어 blue, 2티어 green, 3티어 yellow.</summary>
    static readonly Brush[] NonCombatTier =
    [
        Frozen(Color.FromRgb(0x3D, 0x9B, 0xFF)), Frozen(Color.FromRgb(0x3F, 0xC8, 0x5A)), Frozen(Color.FromRgb(0xFF, 0xC4, 0x2E)),
    ];
    static readonly string[] NonCombatHeads = ["재사용", "무력화", "소모"];
    const string NonCombatTripodHead = "트라이포드";
    /// <summary>Unit reverse-triangle geometry for 겁 gem icons (drawn via Translate + Scale).</summary>
    static readonly StreamGeometry NonCombatReverseTriangle = MakeReverseTriangle();

    static StreamGeometry MakeReverseTriangle()
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(0.10, 0.18), isFilled: true, isClosed: true);
            ctx.LineTo(new Point(0.90, 0.18), isStroked: false, isSmoothJoin: false);
            ctx.LineTo(new Point(0.50, 0.88), isStroked: false, isSmoothJoin: false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>The 비전투 오버레이 window: the chosen skills' numbers outside fights.</summary>
    public bool NonCombatOnly { get; set; }

    sealed record NonCombatCell(FormattedText Text, FormattedText? Move)
    {
        public double Width(double gap) => Text.Width + (Move is null ? 0 : gap + Move.Width);
    }

    sealed record NonCombatLine(FormattedText Name, IReadOnlyList<int?>? Tripods, bool[] Changed, NonCombatCell?[] Values);

    /// <summary>A skill gem change row with inline shape icon (circle 작, reverse triangle 겁, square 성휘).</summary>
    sealed record NonCombatGemRow(FormattedText Skill, SkillGemKind Kind, Brush IconBrush, FormattedText Body,
        FormattedText? Pct, FormattedText? Arrow, double IconSize, double Gap, double IconWordGap)
    {
        public double Width => Skill.Width + Gap + IconSize + IconWordGap + Body.Width
            + (Pct is null ? 0 : Gap + Pct.Width) + (Arrow is null ? 0 : Gap + Arrow.Width);
        public double Height => Math.Max(Skill.Height, Body.Height);
    }

    sealed record NonCombatChangeItem(FormattedText? Text, NonCombatGemRow? Gem)
    {
        public double Width => Gem?.Width ?? Text!.Width;
        public double Height => Gem?.Height ?? Text!.Height;
    }

    /// <summary>The top: the character and its 전투력 on one line, the note, the 변경점 head and lines (Ys from the panel's top).</summary>
    sealed record NonCombatTop(FormattedText? Title, FormattedText? Power, FormattedText? Note, FormattedText? ChangeHead,
        IReadOnlyList<NonCombatChangeItem> Changes, double ChangeH, double Height);

    /// <summary>Everything placed, from the panel's top left (inside the bleed).</summary>
    sealed record NonCombatPanel(double Font, double RowH, double Pad, double Gap, double NameW, double TripodW,
        double[] ValueW, FormattedText?[] Heads, FormattedText? TripodHead, IReadOnlyList<NonCombatLine> Lines, NonCombatTop Top, double HeadH, Size Size);

    FormattedText NonCombatText(string s, double size, Brush ink) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>A 변경점 line as the 스킬 정보 popup drew it: red better, blue worse, gold a tripod, an arrow where a number moved;
    /// an 아크 그리드 core line in its parts' colours (grey: the other role's effect); a skill gem line with its shape icon.</summary>
    NonCombatChangeItem NonCombatChange(SkillInfoChangeLine c, double size)
    {
        static Brush Ink(int sign) => sign > 0 ? NonCombatBetter : sign < 0 ? NonCombatWorse : TextBrush;
        if (c.Gem is { } gem)
        {
            var ink = Ink(c.Sign);
            string kindWord = SkillInfoChange.GemWord(gem.Kind);
            string bodyText = gem.LevelText.Length > 0 ? $"{kindWord} {gem.LevelText}" : kindWord;
            var pct = gem.PctText is { Length: > 0 } p ? NonCombatText(p, size, NonCombatDim) : null;
            var arrow = c.Up is { } up ? NonCombatText(up ? "▲" : "▼", size * 0.92, ink) : null;
            return new(null, new(NonCombatText(gem.Skill, size, ink), gem.Kind, ink, NonCombatText(bodyText, size, ink),
                pct, arrow, Math.Round(size * 0.8), Math.Round(size * 0.35), Math.Round(size * 0.22)));
        }
        if (c.Parts is not { } parts) return new(NonCombatText(c.Text + (c.Up is { } u ? u ? " ▲" : " ▼" : ""), size, c.Tripod ? NonCombatGold : Ink(c.Sign)), null);
        var text = NonCombatText(string.Concat(parts.Select(p => p.Text)), size, TextBrush);
        int at = 0;
        foreach (var p in parts)
        {
            if (p.Text.Length > 0) text.SetForegroundBrush(p.Off ? NonCombatDim : Ink(p.Sign), at, p.Text.Length);
            at += p.Text.Length;
        }
        return new(text, null);
    }

    NonCombatPanel? LayNonCombat()
    {
        if (_player?.Snapshot.NonCombat is not { } view) return null;
        double font = NonCombatFont * Math.Clamp(Settings.NonCombat.Width, NonCombatSettings.MinScale, NonCombatSettings.MaxScale);
        double pad = Math.Round(font * NonCombatPad), gap = Math.Round(font * NonCombatGap), rowH = Math.Round(font * NonCombatRow);
        double moveGap = font * NonCombatMoveGap;
        NonCombatCell? Cell(string? value, SkillInfoMove move) => value is null ? null
            : new(NonCombatText(value, font, TextBrush), move.Text.Length == 0 ? null
                : NonCombatText(move.Text, font * 0.85, move.Sign > 0 ? NonCombatBetter : move.Sign < 0 ? NonCombatWorse : NonCombatDim));
        var lines = view.Rows.Select(r => new NonCombatLine(NonCombatText(r.Name, font, TextBrush), r.Tripods, r.TripodsChanged,
            [Cell(r.Cooldown, r.CooldownMove), Cell(r.Stagger, r.StaggerMove), Cell(r.Cost, r.CostMove)])).ToList();
        double nameW = lines.Count > 0 ? lines.Max(l => l.Name.Width) : 0;
        bool tripods = lines.Any(l => l.Tripods is not null);
        double dot = Math.Round(font * NonCombatDot), tripodW = tripods ? 3 * dot + 2 * Math.Round(dot * NonCombatDotGap) : 0;
        var heads = new FormattedText?[NonCombatHeads.Length];
        var valueW = new double[NonCombatHeads.Length];
        for (int i = 0; i < valueW.Length; i++)
        {
            if (!lines.Any(l => l.Values[i] is not null)) continue;
            heads[i] = NonCombatText(NonCombatHeads[i], font * NonCombatHead, NonCombatDim);
            valueW[i] = Math.Max(heads[i]!.Width, lines.Max(l => l.Values[i]?.Width(moveGap) ?? 0));
        }
        var tripodHead = tripods ? NonCombatText(NonCombatTripodHead, font * NonCombatHead, NonCombatDim) : null;
        if (tripodHead is not null) tripodW = Math.Max(tripodW, tripodHead.Width);
        double headH = lines.Count > 0 && (heads.Any(h => h is not null) || tripodHead is not null) ? Math.Round(font * NonCombatHead * 1.4) : 0;
        double tableW = lines.Count == 0 ? 0 : nameW + (tripods ? gap + tripodW : 0) + valueW.Where(w => w > 0).Sum(w => gap + w);

        var top = LayNonCombatTop(view, font, rowH, gap, tableW);
        if (top.Height == 0 && lines.Count == 0) return null;
        double inner = Math.Max(tableW, Math.Max((top.Title?.Width ?? 0) + (top.Power is null ? 0 : gap * 2 + top.Power.Width),
            Math.Max(top.Note?.Width ?? 0, Math.Max(top.ChangeHead?.Width ?? 0, top.Changes.Select(c => c.Width).DefaultIfEmpty(0).Max()))));
        double tableH = lines.Count == 0 ? 0 : headH + lines.Count * rowH;
        double between = top.Height > 0 && lines.Count > 0 ? Math.Round(font * 0.6) : 0;
        return new(font, rowH, pad, gap, nameW, tripodW, valueW, heads, tripodHead, lines, top, headH,
            new(pad + inner + pad, pad + top.Height + between + tableH + pad));
    }

    /// <summary>The head block; an 아크 그리드 line wider than the table (or 28 letters) wraps.</summary>
    NonCombatTop LayNonCombatTop(NonCombatView view, double font, double rowH, double gap, double tableW)
    {
        var head = view.Head;
        var title = head is null ? null : NonCombatText(head.Title, font * 1.05, TextBrush);
        var power = head?.Power is { } p ? NonCombatText($"전투력 {p.ToString("N2", CultureInfo.InvariantCulture)}", font * 1.05, HomeworkWindow.RoleBrush(head.Role)) : null;
        var note = view.Note is { Length: > 0 } n ? NonCombatText(n, font, NonCombatDim) : null;
        bool changed = head is { Changes.Count: > 0 };
        var changeHead = changed && head!.Since is { } since ? NonCombatText($"변경점 ({since:MM-dd HH:mm} 이후)", font * NonCombatHead, NonCombatDim) : null;
        double wrap = Math.Max(tableW, font * 28);
        var changes = changed ? head!.Changes.Select(c => NonCombatChange(c, font * 0.92)).ToList() : [];
        foreach (var c in changes) if (c.Text is { } ft && ft.Width > wrap) ft.MaxTextWidth = wrap;
        double changeH = Math.Round(font * 1.45);
        double h = (title is null ? 0 : rowH) + (note is null ? 0 : rowH) + (changeHead is null ? 0 : Math.Round(changeHead.Height * 1.3))
            + changes.Sum(c => Math.Max(changeH, c.Height));
        return new(title, power, note, changeHead, changes, changeH, h);
    }

    Size NonCombatPanelSize() => LayNonCombat() is { } p ? new(p.Size.Width + 2 * Bleed, p.Size.Height + 2 * Bleed) : new(0, 0);

    void DrawNonCombat(DrawingContext dc)
    {
        if (LayNonCombat() is not { } p) return;
        dc.PushOpacity(Math.Clamp(Settings.NonCombat.Opacity, MinOpacity, 1));   // 비전투 창 불투명도 (user, 2026-12-17)
        DrawNonCombatPanel(dc, p);
        dc.Pop();
    }

    void DrawNonCombatPanel(DrawingContext dc, NonCombatPanel p)
    {
        var plate = new Rect(Bleed, Bleed, p.Size.Width, p.Size.Height);
        dc.DrawRoundedRectangle(NonCombatPlate, null, plate, PlateRadius, PlateRadius);
        double left = plate.X + p.Pad, right = plate.Right - p.Pad, y = plate.Y + p.Pad;
        var t = p.Top;
        if (t.Title is { } title)
        {
            dc.DrawText(title, new Point(left, y + (p.RowH - title.Height) / 2));
            if (t.Power is { } power) dc.DrawText(power, new Point(right - power.Width, y + (p.RowH - power.Height) / 2));
            y += p.RowH;
        }
        if (t.Note is { } note)
        {
            dc.DrawText(note, new Point(left, y + (p.RowH - note.Height) / 2));
            y += p.RowH;
        }
        if (t.ChangeHead is { } ch)
        {
            dc.DrawText(ch, new Point(left, y));
            y += Math.Round(ch.Height * 1.3);
        }
        foreach (var c in t.Changes)
        {
            double h = Math.Max(t.ChangeH, c.Height);
            if (c.Gem is { } gem) DrawNonCombatGem(dc, gem, left, y + h / 2);
            else dc.DrawText(c.Text!, new Point(left, y + (h - c.Height) / 2));
            y += h;
        }
        if (p.Lines.Count == 0) return;
        if (t.Height > 0) y += Math.Round(p.Font * 0.6);
        double nameX = left, tripodX = nameX + p.NameW + p.Gap;
        var valueX = new double[p.ValueW.Length];
        double x = tripodX + (p.TripodHead is not null ? p.TripodW + p.Gap : 0);
        for (int i = 0; i < valueX.Length; i++)
        {
            if (p.ValueW[i] <= 0) continue;
            valueX[i] = x;
            x += p.ValueW[i] + p.Gap;
        }
        // The heads sit at the bottom of their band, over their column.
        if (p.TripodHead is { } th) dc.DrawText(th, new Point(tripodX, y + p.HeadH - th.Height - 2));
        for (int i = 0; i < p.Heads.Length; i++)
            if (p.Heads[i] is { } h) dc.DrawText(h, new Point(valueX[i], y + p.HeadH - h.Height - 2));
        double moveGap = p.Font * NonCombatMoveGap, dot = Math.Round(p.Font * NonCombatDot), dotGap = Math.Round(dot * NonCombatDotGap);
        y += p.HeadH;
        foreach (var line in p.Lines)
        {
            double mid = y + p.RowH / 2;
            dc.DrawText(line.Name, new Point(nameX, mid - line.Name.Height / 2));
            if (line.Tripods is { } tripods) DrawNonCombatDots(dc, tripods, line.Changed, tripodX, mid, dot, dotGap);
            for (int i = 0; i < line.Values.Length; i++)
            {
                if (line.Values[i] is not { } cell) continue;
                dc.DrawText(cell.Text, new Point(valueX[i], mid - cell.Text.Height / 2));
                if (cell.Move is { } move) dc.DrawText(move, new Point(valueX[i] + cell.Text.Width + moveGap, mid - move.Height / 2));
            }
            y += p.RowH;
        }
    }

    /// <summary>Draws a skill gem change row: skill name, shape icon (circle 작, reverse triangle 겁, square 성휘), kind + level,
    /// dim (쿨/딜 %), and trailing ▲/▼.</summary>
    static void DrawNonCombatGem(DrawingContext dc, NonCombatGemRow g, double x, double mid)
    {
        dc.DrawText(g.Skill, new Point(x, mid - g.Skill.Height / 2));
        x += g.Skill.Width + g.Gap;
        double s = g.IconSize;
        switch (g.Kind)
        {
            case SkillGemKind.Jak:
                dc.DrawEllipse(g.IconBrush, null, new Point(x + s / 2, mid), s * 0.42, s * 0.42);
                break;
            case SkillGemKind.Geop:
                dc.PushTransform(new TranslateTransform(x, mid - s / 2));
                dc.PushTransform(new ScaleTransform(s, s));
                dc.DrawGeometry(g.IconBrush, null, NonCombatReverseTriangle);
                dc.Pop();
                dc.Pop();
                break;
            case SkillGemKind.Seonghwi:
                double pad = s * 0.14;
                dc.DrawRoundedRectangle(g.IconBrush, null, new Rect(x + pad, mid - s / 2 + pad, s - 2 * pad, s - 2 * pad), s * 0.12, s * 0.12);
                break;
        }
        x += s + g.IconWordGap;
        dc.DrawText(g.Body, new Point(x, mid - g.Body.Height / 2));
        x += g.Body.Width;
        if (g.Pct is { } pct)
        {
            x += g.Gap;
            dc.DrawText(pct, new Point(x, mid - pct.Height / 2));
            x += pct.Width;
        }
        if (g.Arrow is { } arrow)
        {
            x += g.Gap;
            dc.DrawText(arrow, new Point(x, mid - arrow.Height / 2));
        }
    }

    /// <summary>The three tripod tiers as 스킬 정보 draws them: a dot in the tier's colour with the chosen slot's number, a faint dot
    /// when none is chosen, a gold ring on one changed since the last build.</summary>
    void DrawNonCombatDots(DrawingContext dc, IReadOnlyList<int?> tripods, bool[] changed, double x, double mid, double d, double gap)
    {
        for (int t = 0; t < 3; t++)
        {
            var c = new Point(x + d / 2 + t * (d + gap), mid);
            if (t < tripods.Count && tripods[t] is { } slot)
            {
                dc.DrawEllipse(NonCombatTier[t], null, c, d / 2, d / 2);
                var ft = NonCombatText(SkillInfoText.Tripod(slot), d * 0.72, NonCombatDotInk);
                dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
            }
            else dc.DrawEllipse(NonCombatEmpty, null, c, d / 2, d / 2);
            if (t < changed.Length && changed[t])
            {
                double ring = Math.Max(1.5, d * 0.12);
                dc.DrawEllipse(null, new Pen(NonCombatGold, ring), c, d / 2 + ring * 0.6, d / 2 + ring * 0.6);
            }
        }
    }
}
