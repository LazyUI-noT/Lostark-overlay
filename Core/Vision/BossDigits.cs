using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>Reads the boss HP bar's white text (spec § B): "X n" at its right end (Geometry.BossCount) and "current/max"
/// (Geometry.BossHpText). The text's pixels are those whose min(R,G,B) clears every bar fill (orange, red, teal); glyphs are the
/// column runs between blank columns, each scored by NCC against BossDigitTemplates on a 7×11 grid of a box centred on it, so
/// the HUD size needs no resized templates. A comma is a short mark low on the line. Anything not read whole is null.
/// A shield shows after the HP in brackets, "current/max(+shield)"; with it added to the bar's lines the bar turns white (the
/// text stays white with dark edges), so on a bright fill the ink is what clears halfway from the fill to white.</summary>
public static class BossDigits
{
    const int MinInk = 150;            // text: 200+; the fills' min channel stays under 100 (teal's bright top row: 90)
    internal const int GridW = 7, GridH = 11;
    const double BoxWidth = 0.64;      // a glyph's box: this share of the line height, centred, so a '1' keeps its place
    // NCC. On the five bosstop shots the worst right digit scores 0.66 and wins by 0.12; '/' and 'X' by far more (BossDigitsTests).
    const double MinGlyph = 0.55;
    // The text's height at HUD 110 1080p is 11–12 px; a line outside this (art, a cutscene) is not the bar's text.
    const double MinLine = 8, MaxLine = 16;
    static readonly Regex HpText = new(@"^(\d{1,3}(?:,\d{3})*)/(\d{1,3}(?:,\d{3})*)(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex ShieldText = new(@"^\D?\+(\d{1,3}(?:,\d{3})*)", RegexOptions.CultureInvariant);

    /// <summary>A glyph: a comma (short, low), a mark (short, high: the shield's '+'), or a full-height one with its grid.</summary>
    internal readonly record struct Glyph(bool Comma, float[]? Grid, bool Mark = false);

    static readonly (char Ch, float[] Grid)[] Templates =
        [.. BossDigitTemplates.Glyphs.Select(t => (t.Ch, t.Rows.SelectMany(r => r.Select(c => (float)DigitReader.GreyRamp.IndexOf(c))).ToArray()))];

    /// <summary>The 그림자 레이드 gimmick's number (the damage dealt in it, "134,046,661,186"), or null: digits grouped by commas,
    /// nothing else (the bar's "current/max" fails on its '/'). It pops up to half as big again as it jumps.</summary>
    public static long? ReadNumber(Image area, double scale)
    {
        if (Glyphs(area, scale * NumberPop, anyColour: true) is not { Count: >= 5 } g || g.Any(x => x.Mark)) return null;
        var text = new StringBuilder();
        foreach (var x in g)
            if (x.Comma) text.Append(',');
            else if (Best(x.Grid!, char.IsAsciiDigit) is (var d, >= MinGlyph)) text.Append(d);
            else return null;
        // Specks of the fill bar's frame below the line read as commas at either end (shadow_number 8, 19): not the number's.
        string number = text.ToString().Trim(',');
        return Grouped.IsMatch(number) ? ParseGrouped(number) : null;
    }
    // The line bounds (MinLine..MaxLine) scaled for the number: 13.6–27.2 px at 1080p HUD 110, around its 16 px glyphs (15%
    // under) and a 1.5× pop's 24 (13% over; 1.5 itself put 24 on the bound, and a pop rounding to 22 px at HUD 100 failed).
    const double NumberPop = 1.7;
    static readonly Regex Grouped = new(@"^\d{1,3}(?:,\d{3})+$", RegexOptions.CultureInvariant);

    /// <summary>The bar count ("X 494" → 494), or null.</summary>
    public static int? ReadCount(Image area, double scale)
    {
        if (Glyphs(area, scale) is not { Count: >= 2 and <= 6 } g || g.Any(x => x.Comma || x.Mark)) return null;
        if (Best(g[0].Grid!, c => c is 'X' or (>= '0' and <= '9')) is not ('X', >= MinGlyph)) return null;
        var digits = new StringBuilder();
        foreach (var x in g.Skip(1))
            if (Best(x.Grid!, char.IsAsciiDigit) is (var d, >= MinGlyph)) digits.Append(d); else return null;
        return int.Parse(digits.ToString());
    }

    /// <summary>The HP text ("16,897,047,862,607/17,126,566,042,900"), or null. Exactly one glyph is the '/': the best-scoring
    /// one (a '7' next to it can score near it); the rest must be digits, grouped by commas as the game writes them.</summary>
    public static (long Current, long Max)? ReadHp(Image area, double scale) =>
        ReadHpWithShield(area, scale) is var (current, max, _) ? (current, max) : null;

    /// <summary>The HP text with its shield ("…/5,794,751,037,908(+75,331,760,729)" → shield 75,331,760,729; none: 0), or null.
    /// After the max only "(+n)" may follow: the shield's digits are read up to the last full group, so a ')' or '(' read as a
    /// digit doesn't count.</summary>
    /// <param name="soft">테스트 모드 강화 읽기 (BossHpSoftReader): compressed video blurs the digits (each scores lower) and fades
    /// the commas, so a digit counts from <see cref="SoftGlyph"/> and the commas are put back where the game writes them.</param>
    /// <param name="knownMax">The max read earlier in this fight: when the strict read fails, the glyphs after the '/' are taken
    /// as this max, digit by position, however each one scores (a fading last '1' at 구원의 종탑, a mouse cursor over the text).
    /// The read is kept only if there are as many glyphs as this max has digits; the commas among them aren't needed (a cursor
    /// can hide one), and the current HP is still read glyph by glyph.</param>
    public static (long Current, long Max, long Shield)? ReadHpWithShield(Image area, double scale, bool soft = false, long? knownMax = null)
    {
        if (Glyphs(area, scale) is not { Count: >= 3 } g) return null;
        if (ReadHpGlyphs(g, soft, knownMax: null) is { } strict) return strict;
        if (knownMax is not > 0 || soft) return null;
        return ReadHpGlyphs(g, soft, knownMax) is { } read && read.Max == knownMax ? read : null;
    }

    /// <summary>The HP text from its glyphs: exactly one '/', the rest digits grouped by commas.</summary>
    /// <param name="knownMax">The glyphs after the '/', up to as many as its digits (commas skipped), are taken as it; null:
    /// every glyph is read.</param>
    internal static (long Current, long Max, long Shield)? ReadHpGlyphs(List<Glyph> g, bool soft, long? knownMax)
    {
        double min = soft ? SoftGlyph : MinGlyph;
        var slash = Template('/');
        int at = -1;
        double best = MinGlyph;
        for (int i = 0; i < g.Count; i++)
            if (g[i].Grid is { } grid && Ncc(grid, slash) is var s && s >= best) (at, best) = (i, s);
        if (at < 0) return null;
        var text = new StringBuilder();
        int maxLeft = knownMax is { } k ? k.ToString(CultureInfo.InvariantCulture).Length : 0;
        for (int i = 0; i < g.Count; i++)
            if (i == at) text.Append('/').Append(knownMax is { } known ? known.ToString("N0", CultureInfo.InvariantCulture) : "");
            // A glyph of the known max, whatever it reads as; a '+' ends it (a glyph short: no read, not the shield as the max).
            else if (i > at && maxLeft > 0 && !g[i].Mark) { if (!g[i].Comma) maxLeft--; }
            else if (g[i].Comma) { if (!soft) text.Append(','); }
            else if (g[i].Mark) text.Append('+');
            else if (Best(g[i].Grid!, char.IsAsciiDigit) is (var d, var score) && score >= min) text.Append(d);
            else text.Append('?');   // a bracket, or a misread: only allowed after the max
        if (maxLeft > 0) return null;   // fewer glyphs than the known max has digits
        if (HpText.Match(soft ? Regrouped(text.ToString()) : text.ToString()) is not { Success: true } m) return null;
        if (ParseGrouped(m.Groups[1].Value) is not { } current || ParseGrouped(m.Groups[2].Value) is not { } max) return null;
        long shield = 0;
        if (m.Groups[3].Value is { Length: > 0 } rest)
        {
            // More than the ')' after the last full group: the shield was cut off (a cursor over its digits), not read.
            if (ShieldText.Match(rest) is not { Success: true } sm || rest.Length - sm.Length > 1) return null;
            if (ParseGrouped(sm.Groups[1].Value) is not { } s) return null;
            shield = s;
        }
        return current <= max ? (current, max, shield) : null;
    }

    const double SoftGlyph = 0.4;

    /// <summary>"1,234" → 1234, or null when a misread grouped more digits than a long holds.</summary>
    static long? ParseGrouped(string grouped) =>
        long.TryParse(grouped.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : null;

    /// <summary>"16897047862607/17126566042900(+1234" with the commas as the game puts them; what isn't digits is kept.</summary>
    static string Regrouped(string text) =>
        Regex.Replace(text, @"\d+", m => long.TryParse(m.Value, out long n) ? n.ToString("N0", CultureInfo.InvariantCulture) : m.Value);

    // Between words ("Lv.60", the HP, "X n"): wider than the space in "X 494" and any gap inside the HP text, at HUD 110 1080p.
    const double WordGap = 11;

    /// <summary>The bar's whole text row (Geometry.BossTextRow): its words split at wide gaps, each read as "X n" and as the HP,
    /// so neither depends on where the bar starts or ends (21:9, the HUD).</summary>
    /// <param name="hp">false: the count alone (read every poll for the 줄 수 창): the HP words aren't read, and the right-most
    /// words are tried first, where "X n" is.</param>
    /// <param name="knownMax">See <see cref="ReadHpWithShield"/>.</param>
    public static (int? Count, (long Current, long Max, long Shield)? Hp, PixelRect? CountArea) ReadBar(Image row, double scale, bool hp = true, bool soft = false, long? knownMax = null)
    {
        int? count = null;
        (long, long, long)? read = null;
        PixelRect? countArea = null;
        var words = Words(row, scale);
        if (!hp) words.Reverse();
        foreach (var at in words)
        {
            // Cut out only when read: once the count and the HP are found, the other words are never copied.
            Image? word = null;
            if (count is null && at.Width <= MaxCountWidth * scale && ReadCount(word = row.Crop(at), scale) is { } c) (count, countArea) = (c, at);
            if (hp) read ??= ReadHpWithShield(word ?? row.Crop(at), scale, soft, knownMax);
            else if (count is not null) break;
        }
        return (count, read, countArea);
    }

    // "X 12345" at HUD 110 1080p is under 60 px: a wider word is the HP text, not tried as a count.
    const double MaxCountWidth = 70;

    /// <summary>The row cut at every run of blank columns wider than <see cref="WordGap"/>, with room each side for a whole glyph
    /// box (<see cref="BoxWidth"/> of the tallest line, centred): a narrow last '1' cut 1 px after its ink had its box clamped
    /// off-centre and misread (구원의 종탑's max, …761). Two margins stay under the gap, so no word takes a neighbour's ink.</summary>
    static List<PixelRect> Words(Image row, double scale)
    {
        var (grey, minInk) = Ink(row);
        int w = row.Width, h = row.Height, gap = (int)Math.Ceiling(WordGap * scale);
        int margin = (int)Math.Ceiling(MaxLine * BoxWidth / 2 * scale);
        bool Inked(int x)
        {
            for (int y = 0; y < h; y++) if (grey[y * w + x] > minInk) return true;
            return false;
        }
        var words = new List<PixelRect>();
        for (int x = 0, start = -1, last = -1; x <= w; x++)
        {
            bool ink = x < w && Inked(x);
            if (ink) { if (start < 0) start = x; last = x; continue; }
            if (start < 0 || (x < w && x - last <= gap)) continue;
            int x0 = Math.Max(0, start - margin), x1 = Math.Min(w, last + 1 + margin);
            words.Add(new PixelRect(x0, 0, x1 - x0, h));
            start = -1;
        }
        return words;
    }

    /// <summary>Each pixel's min(R,G,B), and the level text clears. A white bar (a shield added to the lines): the ink clears
    /// halfway from the fill to white, and the text's dark edges are lifted to the fill so the glyphs look as on a dark fill.</summary>
    /// <param name="anyColour">대난투's number turns yellow or red as it grows (user, 2026-11-04): white text, or text whose red stands above its blue,
    /// is ink (yellow, orange, red: 185+; the frame's bronze glow mostly under 100, at most 180 on a few pixels of shadow_number).</param>
    static (byte[] Grey, int MinInk) Ink(Image area, bool anyColour = false)
    {
        int w = area.Width, h = area.Height;
        var grey = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (b, g, r) = area.Pixel(x, y);
                grey[y * w + x] = (byte)(anyColour ? Math.Max(Math.Min(b, Math.Min(g, r)), r - b) : Math.Min(b, Math.Min(g, r)));
            }
        int fill = MedianByte(grey), minInk = MinInk;
        if (fill > MinInk - 30)
        {
            minInk = (fill + 255) / 2;
            for (int i = 0; i < grey.Length; i++) grey[i] = Math.Max(grey[i], (byte)fill);
        }
        return (grey, minInk);
    }

    /// <summary>The glyphs left to right, or null: no text, a line of the wrong height, or a short mark that is no comma.</summary>
    internal static List<Glyph>? Glyphs(Image area, double scale, bool anyColour = false)
    {
        int w = area.Width, h = area.Height;
        var (grey, minInk) = Ink(area, anyColour);
        // Loops, not Enumerable.Range(...).Any: this runs per column on every poll (an iterator and a closure each, perf-trace).
        bool ColumnInk(int x, int y0, int y1)
        {
            for (int y = y0; y < y1; y++) if (grey[y * w + x] > minInk) return true;
            return false;
        }
        bool RowInk(int y, int x0, int x1)
        {
            for (int c = x0; c < x1; c++) if (grey[y * w + c] > minInk) return true;
            return false;
        }
        // The ink runs between blank columns, a column's ink looked for in rows y0..y1 only.
        List<(int X0, int X1, int Top, int Bottom)> Runs(int y0, int y1)
        {
            var found = new List<(int X0, int X1, int Top, int Bottom)>();
            for (int x = 0, start = -1; x <= w; x++)
            {
                bool ink = x < w && ColumnInk(x, y0, y1);
                if (ink && start < 0) start = x;
                if (ink || start < 0) continue;
                int first = y0, last = y1 - 1;   // the run has ink, so both stop inside y0..y1
                while (!RowInk(first, start, x)) first++;
                while (!RowInk(last, start, x)) last--;
                found.Add((start, x, first, last + 1));
                start = -1;
            }
            // A run taller than any text (a bright tick or highlight of the bar, bosstop_2560) is no glyph and sets no line height.
            return [.. found.Where(r => r.Bottom - r.Top <= MaxLine * scale)];
        }
        var runs = Runs(0, h);
        if (runs.Count == 0) return null;
        int tallest = runs.Max(r => r.Bottom - r.Top);
        var tall = runs.Where(r => r.Bottom - r.Top >= 0.6 * tallest).ToList();
        int top = JeonbunReader.Median(tall.Select(r => r.Top)), bottom = JeonbunReader.Median(tall.Select(r => r.Bottom)), line = bottom - top;
        if (line < MinLine * scale || line > MaxLine * scale) return null;
        // Again within the line's rows (commas below it): a bright speck of the bar above or below the text would join two
        // glyphs' columns (a taller area over a compressed video: bosstop_2560's "954").
        runs = Runs(Math.Max(0, top - 1), Math.Min(h, bottom + (int)Math.Ceiling(line * 0.4)));
        if (runs.Count == 0) return null;
        var glyphs = new List<Glyph>(runs.Count);
        foreach (var r in runs)
        {
            if (r.Bottom - r.Top < 0.5 * line)
            {
                // High on the line: the shield's '+' (a speck elsewhere fails the read: only "(+n)" may follow the max).
                glyphs.Add(r.Top <= top + line / 2.0 ? new(false, null, Mark: true) : new(true, null));
                continue;
            }
            double cx = (r.X0 + r.X1) / 2.0, half = line * BoxWidth / 2;
            int x0 = (int)Math.Round(Math.Max(0, cx - half)), x1 = (int)Math.Round(Math.Min(w, cx + half));
            glyphs.Add(new(false, Resample(grey, w, x0, x1, top, bottom)));
        }
        return glyphs;
    }

    /// <summary>The boss bar turned white: a shield added to its lines (구원의 종탑 1관문, user clip 2026-12-09). Its digits are a white
    /// core barely above the fill inside a dark edge that touches the next digit's, so they don't read (ShieldWatch stands in).
    /// White: a band of rows, at least <see cref="WhiteBand"/> × scale tall, each grey (its most common min and max channels within
    /// <see cref="WhiteChroma"/>), bright (the min channel's peak <see cref="WhiteFill"/>+, a share of the row near it) and wide
    /// (<see cref="WhiteWide"/> of the row bright: the bar, not a patch), with a dark row right under it: the bar's edge, which a
    /// bright cutscene filling the whole row lacks. A band whose rows under it run past the row's end takes the dark edge above it
    /// instead: the text row ends on the bar's last line at the game's own HUD (2026-12-09 clip at 1720x720, HUD 100.2: white y 7–20
    /// of the row, its blended edge 21 the last line, the dark edge one past it; bosstop_mordum at 1080p HUD 110 the same), so the
    /// edge under it is cut off. A cutscene filling the row has no dark edge above either. One row inside the band that misses
    /// (the "X n" text's colour, compression at 720 rows: 192 s y 16, 193 s y 10 on bosshp_jongtap_shield_720) and isn't dark is
    /// bridged. Measured on bosshp_jongtap_shield (3440x1440 HUD 110): band 29 rows, rows
    /// 0.47–0.73 bright, peak 155–219, chroma 2–22; the cutscene's beige: chroma 58; the coloured bars: peak under 100.</summary>
    public static bool WhiteBar(Image row, double scale)
    {
        int w = row.Width, h = row.Height;
        var lo = new byte[w];
        var hi = new byte[w];
        var dark = new bool[h];
        var white = new bool[h];
        for (int y = 0; y < h; y++)
        {
            int bright = 0;
            for (int x = 0; x < w; x++)
            {
                var (b, g, r) = row.Pixel(x, y);
                (lo[x], hi[x]) = (Math.Min(b, Math.Min(g, r)), Math.Max(b, Math.Max(g, r)));
                if (lo[x] >= WhiteFill - 20) bright++;
            }
            var (fill, share) = Peak(lo);
            white[y] = fill >= WhiteFill && share >= WhiteFlat && bright >= WhiteWide * w && Peak(hi).Value - fill <= WhiteChroma;
            dark[y] = fill < DarkFill;
        }
        int under = (int)Math.Ceiling(4 * scale);
        for (int y = 0; y < h; y++)
        {
            if (!white[y]) continue;
            int start = y, end = y + 1;
            while (end < h && (white[end] || end + 1 < h && !dark[end] && white[end + 1])) end++;   // one stray row bridged
            if (end - start >= WhiteBand * scale
                && (DarkIn(dark, end, end + under) || end + under > h && DarkIn(dark, start - under, start)))
                return true;
            y = end;
        }
        return false;
    }

    static bool DarkIn(bool[] dark, int from, int to)
    {
        for (int y = Math.Max(0, from); y < Math.Min(dark.Length, to); y++)
            if (dark[y]) return true;
        return false;
    }

    /// <summary>The count "X n" on a white bar (구원의 종탑 1관문's shield), which the bright-ink read misses: white digits with dark
    /// edges on a bright fill, apart from each other. The glyphs are cut where the dark edges are; each grid is the white above the
    /// fill, like the templates' white on a dark bar. Only <paramref name="min"/>..<paramref name="max"/> can be the count (the HP's
    /// own lines up to the shield rule's): the best of those, or null when a glyph scores under <see cref="MinGlyph"/> or another
    /// count comes within <see cref="WhiteLead"/>.</summary>
    public static int? ReadWhiteCount(Image row, double scale, int min, int max) =>
        ScoreWhiteCount(row, scale, min, max) is { Count: { } n, Score: >= MinGlyph } s && s.Score - s.Second >= WhiteLead ? n : null;

    const double WhiteLead = 0.05;

    /// <summary><see cref="ReadWhiteCount"/>'s best count, its score (its worst glyph's NCC) and the runner-up's.</summary>
    internal static (int? Count, double Score, double Second) ScoreWhiteCount(Image row, double scale, int min, int max)
    {
        int w = row.Width, h = row.Height;
        var lo = new byte[w * h];
        var line = new byte[w];
        var fills = new int[h];
        var white = new bool[h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var (b, g, r) = row.Pixel(x, y);
                lo[y * w + x] = line[x] = Math.Min(b, Math.Min(g, r));
            }
            var (fill, _) = Peak(line);
            fills[y] = fill;
            white[y] = fill >= WhiteFill;   // WhiteBar has found the bar: a row its text covers keeps the fill as its peak
        }
        // The longest run of white rows is the bar (a stripe across it of up to 2 rows bridged); its fill the median of theirs.
        int top = 0, len = 0;
        for (int y = 0, start = -1, lastWhite = -1; y <= h; y++)
        {
            if (y < h && white[y])
            {
                if (start < 0 || y - lastWhite > 3) start = y;
                lastWhite = y;
                if (y + 1 - start > len) (top, len) = (start, y + 1 - start);
            }
        }
        if (len < WhiteBand * scale) return (null, 0, 0);
        int bandFill = fills.Skip(top).Take(len).Order().ElementAt(len / 2), edge = bandFill - WhiteEdge;
        bool Dark(int x, int y) => lo[y * w + x] < edge;
        // Cut twice: over the band for the text's rows, then within them only, where the arrow's dark tip doesn't touch the last digit.
        var runs = Runs(top, top + len);
        var sized = runs.Where(r => r.Bottom - r.Top >= MinLine * scale && r.Bottom - r.Top <= (MaxLine + 4) * scale).ToList();
        if (sized.Count < 2) return (null, 0, 0);
        int lineTop = JeonbunReader.Median(sized.Select(r => r.Top)), lineBottom = JeonbunReader.Median(sized.Select(r => r.Bottom)), lineH = lineBottom - lineTop;
        // Two digits whose dark edges touch come as one run: split it, one part per digit width.
        var text = new List<(int X0, int X1, int Top, int Bottom)>();
        foreach (var r in Runs(lineTop, lineBottom).Where(r => r.Bottom - r.Top >= 0.6 * lineH))
        {
            int parts = (int)Math.Round((r.X1 - r.X0) / (DigitWidth * lineH));
            if (parts > 3) continue;   // the arrow's tip, or art
            text.AddRange(Split(r, Math.Max(1, parts)));
        }
        // The game's digits are evenly spaced: equal parts.
        IEnumerable<(int X0, int X1, int Top, int Bottom)> Split((int X0, int X1, int Top, int Bottom) r, int parts) =>
            Enumerable.Range(0, parts).Select(i => (r.X0 + (r.X1 - r.X0) * i / parts, r.X0 + (r.X1 - r.X0) * (i + 1) / parts, r.Top, r.Bottom));
        List<(int X0, int X1, int Top, int Bottom)> Runs(int y0, int y1)
        {
            var found = new List<(int X0, int X1, int Top, int Bottom)>();
            for (int x = 0, start = -1; x <= w; x++)
            {
                bool ink = false;
                if (x < w) for (int y = y0; y < y1 && !ink; y++) ink = Dark(x, y);
                if (ink && start < 0) start = x;
                if (ink || start < 0) continue;
                int first = y0, last = y1 - 1;
                while (!AnyDark(start, x, first)) first++;
                while (!AnyDark(start, x, last)) last--;
                found.Add((start, x, first, last + 1));
                start = -1;
            }
            return found;
        }
        bool AnyDark(int x0, int x1, int y)
        {
            for (int x = x0; x < x1; x++) if (Dark(x, y)) return true;
            return false;
        }
        // The right-most word: "X" and the digits.
        int gap = (int)Math.Ceiling(WordGap * scale), from = text.Count - 1;
        while (from > 0 && text[from].X0 - text[from - 1].X1 <= gap) from--;
        var word = text.Skip(from).ToList();
        if (word.Count < 2) return (null, 0, 0);
        int edgeW = (int)Math.Round(scale), gTop = JeonbunReader.Median(word.Select(r => r.Top)) + edgeW, gBottom = JeonbunReader.Median(word.Select(r => r.Bottom)) - edgeW;
        double half = (gBottom - gTop) * BoxWidth / 2;
        var grids = word.Select(r =>
        {
            double cx = (r.X0 + r.X1) / 2.0;
            int x0 = (int)Math.Round(Math.Max(0, cx - half)), x1 = (int)Math.Round(Math.Min(w, cx + half));
            return Resample(i => Math.Max(0, lo[i] - bandFill), w, x0, x1, gTop, gBottom, GridW, GridH);
        }).ToList();
        if (Ncc(grids[0], Template('X')) < WhiteX) return (null, 0, 0);
        (int? n, double score, double second) = (null, double.NegativeInfinity, double.NegativeInfinity);
        for (int c = Math.Max(0, min); c <= max; c++)
        {
            string digits = c.ToString(CultureInfo.InvariantCulture);
            if (digits.Length != grids.Count - 1) continue;
            double s = Enumerable.Range(0, digits.Length).Min(i => Ncc(grids[i + 1], Template(digits[i])));
            if (s > score) (n, score, second) = (c, s, score);
            else if (s > second) second = s;
        }
        return (n, score, double.IsNegativeInfinity(second) ? 0 : second);
    }

    // The digits' dark edges on the white bar: this far under its fill (fill 200–215, edges under 110; the fill's own shading
    // stays within 50).
    const int WhiteEdge = 80;
    // A digit with its dark edges, in line heights ('0' at 3440x1440 HUD 110: 11–12 px on a 16 px line); the 'X' scores 0.37–0.69.
    const double DigitWidth = 0.72, WhiteX = 0.3;

    const int WhiteFill = 150, WhiteChroma = 30, DarkFill = 80;
    const double WhiteFlat = 0.08, WhiteBand = 12, WhiteWide = 0.35;

    /// <summary>A row's most common value over a window of 9 levels, and the share of the row within it: a fill is flat within a
    /// few levels while text and art spread, so the peak stays the fill where digits cover half the row.</summary>
    static (int Value, double Share) Peak(ReadOnlySpan<byte> line)
    {
        Span<int> counts = stackalloc int[256];
        foreach (byte b in line) counts[b]++;
        int best = 0, bestSum = -1, sum = 0;
        for (int i = 0; i < 256 + 4; i++)
        {
            if (i < 256) sum += counts[i];
            if (i >= 9) sum -= counts[i - 9];
            if (i >= 4 && sum > bestSum) (best, bestSum) = (i - 4, sum);
        }
        return (best, line.Length == 0 ? 0 : (double)bestSum / line.Length);
    }

    /// <summary>The middle value of <paramref name="v"/> by a histogram (no sort: the whole row is read every poll).</summary>
    static int MedianByte(byte[] v)
    {
        if (v.Length == 0) return 0;
        Span<int> counts = stackalloc int[256];
        foreach (byte b in v) counts[b]++;
        for (int i = 0, seen = 0; i < 256; i++)
            if ((seen += counts[i]) > v.Length / 2) return i;
        return 255;
    }

    static float[] Resample(byte[] grey, int stride, int x0, int x1, int top, int bottom) =>
        Resample(i => grey[i], stride, x0, x1, top, bottom, GridW, GridH);

    /// <summary>The box (x0..x1, top..bottom) of a plane (<paramref name="at"/>: the value at an index, rows of
    /// <paramref name="stride"/>) averaged down to <paramref name="gw"/>×<paramref name="gh"/>.</summary>
    internal static float[] Resample(Func<int, float> at, int stride, int x0, int x1, int top, int bottom, int gw, int gh)
    {
        int bw = x1 - x0, bh = bottom - top;
        var grid = new float[gw * gh];
        for (int j = 0; j < gh; j++)
        {
            double ya = j * (double)bh / gh, yb = (j + 1) * (double)bh / gh;
            for (int i = 0; i < gw; i++)
            {
                double xa = i * (double)bw / gw, xb = (i + 1) * (double)bw / gw, sum = 0, area = 0;
                for (int y = (int)ya; y < Math.Ceiling(yb); y++)
                {
                    double wy = Math.Min(yb, y + 1) - Math.Max(ya, y);
                    for (int x = (int)xa; x < Math.Ceiling(xb); x++)
                    {
                        double wxy = (Math.Min(xb, x + 1) - Math.Max(xa, x)) * wy;
                        sum += at((top + y) * stride + x0 + x) * wxy;
                        area += wxy;
                    }
                }
                grid[j * gw + i] = (float)(sum / area);
            }
        }
        return grid;
    }

    /// <summary>강화: each word of the row as the best digit of each full-height glyph (marks and commas dropped, a '/' read as
    /// its nearest digit). BossHpSoftReader finds the boss's known max in them when the '/' itself fades.</summary>
    internal static IEnumerable<string> DigitWords(Image row, double scale) =>
        Words(row, scale).Select(w => Glyphs(row.Crop(w), scale) is { } g
            ? new string([.. g.Where(x => x.Grid is not null).Select(x => Best(x.Grid!, char.IsAsciiDigit).Ch)]) : "");

    internal static float[] Template(char ch) => Templates.FirstOrDefault(t => t.Ch == ch).Grid ?? new float[GridW * GridH];

    static (char Ch, double Score) Best(float[] grid, Func<char, bool> among)
    {
        (char, double) best = ('?', double.NegativeInfinity);
        foreach (var (ch, t) in Templates)
            if (among(ch) && Ncc(grid, t) is var s && s > best.Item2) best = (ch, s);
        return best;
    }

    internal static double Ncc(float[] a, float[] b)
    {
        double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double da = a[i] - ma, db = b[i] - mb;
            (ab, aa, bb) = (ab + da * db, aa + da * da, bb + db * db);
        }
        return aa > 0 && bb > 0 ? ab / Math.Sqrt(aa * bb) : 0;
    }
}
