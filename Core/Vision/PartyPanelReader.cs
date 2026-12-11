using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>One slot as read off the panel. Nulls are 알 수 없음 (not seen or not sure), never a guess.</summary>
/// <param name="Number">The slot digit, or null where a crown stands in its place or it can't be told.</param>
/// <param name="Support">The green plus at the icon; null in layout B (no icon).</param>
/// <param name="Class">The class name (Profiles/emblems), null when not sure or no icon.</param>
/// <param name="Mark">Where the digit or crown was looked for; <paramref name="Icon"/> the class icon's window (null in B).</param>
/// <param name="Hp">HP of the bar's whole length (a shield is not lost HP); <paramref name="Fill"/> all its parts (null
/// when away or not read; teal bars give HP and empty only).</param>
/// <param name="Dead">The dead emblem in place of the icon (<see cref="DeadCheck"/>): no class, support or HP is read.</param>
public sealed record PanelSlotRead(int? Number, PartyLeader Leader, bool? Support, string? Class, double? Hp, bool Away,
    PixelRect Mark, PixelRect? Icon, BarFill? Fill = null, HpBar? Bar = null, bool Dead = false);

/// <summary>One panel found on screen (party-panel.plan.md steps 3–4).</summary>
/// <param name="Mine">It carries the gear (or it is the only panel 4-man content has), or it is layout C.</param>
/// <param name="Party">1 or 2 from the header (green numbered, purple), null for the 4-man header or layout C.</param>
/// <param name="PartyKnown">The header said which: false for layout C, which has none.</param>
/// <param name="Ends">The lengths (px from each bar's left end) of the bars whose colour ran into their dark frame this read
/// (<see cref="BarEnd"/>), for <see cref="PanelBarTable"/>; for teal bars <see cref="PartyPanelReader.TealEnds"/>.</param>
public sealed record PanelRead(PixelRect Area, bool Mine, int? Party, bool PartyKnown, PanelLayout Layout,
    IReadOnlyList<PanelSlotRead> Slots, IReadOnlyList<int>? Ends = null);

/// <summary>Reads the in-game party panels in an area of a frame. Every place below is measured from the panel's own
/// header or bars (sizes in bar heights, H), so it follows the resolution, 21:9 and the panel's size option.</summary>
public static class PartyPanelReader
{
    /// <summary>Every panel in <paramref name="area"/>. <paramref name="classes"/> false skips the icon match (3–5 ms an
    /// icon): HP, numbers and crowns only, for the steps after the classes are locked. Every call searches the whole
    /// area: <see cref="PartyPanelTracker"/> is the one to call each step.</summary>
    public static IReadOnlyList<PanelRead> Find(Image img, PixelRect area, bool classes = true)
    {
        using var m = new PanelMask(img, area);
        return [.. Locate(m).Select(spot => Read(m, spot, classes))];
    }

    /// <summary>Where a panel sits: its header and bars, found by <see cref="Locate"/> and kept by the tracker.</summary>
    /// <param name="Size">The size it was found at (HUD 크기 known), so its gear is checked at that one side; null: found over
    /// every size.</param>
    internal sealed record PanelSpot(PanelHeader? Header, bool Mine, int? Party, PanelLayout Layout, IReadOnlyList<PanelBar> Bars, bool Teal,
        PanelSize? Size = null)
    {
        /// <summary>The same spot (dx, dy) further on: the image now starts elsewhere on the screen.</summary>
        public PanelSpot Moved(int dx, int dy) => this with
        {
            Header = Header is { } h ? h with { Rect = new PixelRect(h.Rect.X + dx, h.Rect.Y + dy, h.Rect.Width, h.Rect.Height) } : null,
            Bars = [.. Bars.Select(b => new PanelBar(b.X0 + dx, b.Y0 + dy, b.X1 + dx, b.Y1 + dy))],
        };

        /// <summary>Its header and bars lie wholly inside an image of <paramref name="width"/> by <paramref name="height"/>.</summary>
        public bool Inside(int width, int height) =>
            Bars.All(b => b.X0 >= 0 && b.Y0 >= 0 && b.X1 <= width && b.Y1 <= height)
            && (Header is not { } h || h.Rect.X >= 0 && h.Rect.Y >= 0 && h.Rect.Right <= width && h.Rect.Bottom <= height);
    }

    const double MaxLeftOfHeader = 0.3, MinIconRoom = 1.4;

    /// <summary>The panels in the mask's area: the slow part (colours over every row, shapes, the gear match). <paramref name="size"/>:
    /// the panel's size from HUD 크기, so one size is tried (party-gear-anchor.plan.md phase 3); null tries every size.</summary>
    internal static List<PanelSpot> Locate(PanelMask m, PanelSize? size = null)
    {
        var found = new List<PanelSpot>();
        foreach (var hd in PartyPanelFinder.Headers(m, size))
        {
            var (bars, sideways) = PartyPanelFinder.Slots(m, hd.Rect);
            if (bars.Count == 0) continue;
            bool mine = hd.Gear || (!hd.Purple && !hd.LongTitle);
            int? party = hd.Purple ? 2 : hd.LongTitle ? 1 : null;
            bool inside = bars[0].X0 - hd.Rect.X < 0.6 * bars[0].H;   // the bar starts under the header's left end
            // Bars under the header's left end (B, narrow) or past an icon's room (A: 1.8 bar heights on every fixture); in
            // between, or left of the header, they are a red scene's rows (belgardin at 69 s: x 0 and 37 for 58).
            double off = (bars[0].X0 - hd.Rect.X) / (double)bars[0].H;
            if (!sideways && (off < -MaxLeftOfHeader || off >= 0.6 && off < MinIconRoom)) continue;
            var layout = sideways ? PanelLayout.Row
                : mine ? (inside ? PanelLayout.Bar : PanelLayout.IconBarBuffs)
                : (inside ? PanelLayout.Narrow : PanelLayout.IconBarBuffs);
            found.Add(new PanelSpot(hd, mine, party, layout, bars, false, size));
        }
        int Numbers(PanelSpot p) => Read(m, p, classes: false).Slots.Count(s => s.Number is not null);
        found.RemoveAll(WithAnothersBars(found, Numbers).Contains);
        // One other panel at most. More: purple scenery or the boss HP bar is taken for one (1440p native.mp4, 500–596 s: the
        // whole party panel went unread). When exactly one reads a slot number, it is kept (there, no false panel read any: 0 of
        // 104); else none is dropped. Not the title: a fade (387 s) or purple scenery joined to the header (470 s) hides it, and
        // the boss HP bar's HP text passes for it. The bar length isn't given: it doesn't move the number box.
        if (found.Count(p => !p.Mine) > 1)
        {
            var numbered = found.Where(p => !p.Mine && Read(m, p, classes: false).Slots.Any(s => s.Number is not null)).ToList();
            if (numbered.Count == 1) found.RemoveAll(p => !p.Mine && p != numbered[0]);
        }
        if (found.Count == 0 || found.All(p => !p.Mine))
        {
            var (teal, row) = PartyPanelFinder.TealBars(m, size);
            if (teal.Count > 0 && CGear(m, teal, row, size))
                found.Add(new PanelSpot(null, true, null, row ? PanelLayout.IconRow : PanelLayout.Column, teal, true, size));
        }
        return found;
    }

    /// <summary>The other panels whose bars are another panel's. Purple scenery over the real header takes its bars and so reads its
    /// numbers (1440p native.mp4, 556 s): of two headers with the same bars, the upper one goes when all its bars are under the lower
    /// header, which is wholly under its own. One with a bar above that header stays. So does one that reads more numbers: a
    /// purple first bar can pass for the lower header. With no number read below, nothing shows which is real.</summary>
    internal static List<PanelSpot> WithAnothersBars(IReadOnlyList<PanelSpot> found, Func<PanelSpot, int> numbers) =>
        [.. found.Where(p => !p.Mine && found.Any(q => q.Header!.Rect.Y >= p.Header!.Rect.Bottom && p.Bars[0].Y0 >= q.Header.Rect.Bottom
            && SharesBars(p, q) && numbers(q) is > 0 and var n && n >= numbers(p)))];

    static bool SharesBars(PanelSpot a, PanelSpot b) =>
        a.Bars.Any(x => b.Bars.Any(y => x.X0 < y.X1 && y.X0 < x.X1 && x.Y0 < y.Y1 && y.Y0 < x.Y1));

    /// <summary>The panel's slots read at <paramref name="spot"/> (the quick part, a few thousand pixels). <paramref name="length"/>:
    /// the bars' length for this display style (<see cref="PanelBarTable"/>), null when not known. <paramref name="learned"/>: it was
    /// learned (<see cref="PanelBarTable.Learned"/>), not the rule's, so a teal bar follows it to 1 px.</summary>
    internal static PanelRead Read(PanelMask m, PanelSpot spot, bool classes, int? length = null, bool learned = false) =>
        Read(m, spot, classes ? static (_, _, _) => true : null, length, learned);

    /// <summary>As above, matching the icon only of the slots <paramref name="classes"/> asks for, by panel (mine), place and
    /// number of slots; null matches none (PartyLock.ClassesFor, party-class-cost.plan.md).</summary>
    internal static PanelRead Read(PanelMask m, PanelSpot spot, ClassAsk? classes, int? length = null, bool learned = false, PartyIcons.Memory? icons = null)
    {
        if (spot.Teal)
        {
            List<PanelSlotRead> teal = [.. spot.Bars.Select((b, i) => ReadIconSlot(m, b, spot.Mine, i, spot.Bars.Count, classes, TealLength(spot.Layout, spot.Bars, length), learned, icons))];
            var shown = Uncovered(teal);
            // A window's dark edge after equal bars looks like their frame (1440p native.mp4, 961 s: 17 px for 56), so it sets no length.
            return new PanelRead(Union(new PixelRect(spot.Bars[0].X0, spot.Bars[0].Y0, 1, 1), spot.Bars), true, null, false,
                spot.Layout, shown, ReferenceEquals(shown, teal) ? TealEnds(m, spot.Bars) : []);
        }
        // All of a panel's bars are one length (party-hp-read.plan.md): the display style's, else the one the bars that ran in
        // colour into their frame agree on, else the longest of those (a dark scene behind a see-through empty part can close
        // one early: added.mp4 158 s, 133 against 151), else the longest found. A bar ending in its empty part never sets it;
        // colour past the frame (a bright scene) is not looked at.
        var closed = spot.Bars.Select(b => (Bar: b, End: Closed(m, b))).ToList();
        var ends = closed.Select(c => c.End).OfType<int>().ToList();
        // Two bars or more closing at another length than the display style's win: the game's HUD 크기 changed before the fit
        // did (party box.mp4 80 % bars under a 100 % fit), and the table must never squeeze or stretch every bar.
        int? seen = ends.Count >= 2 ? Agreed(ends) : null;
        // Not a shorter one whose stretch up to the display style's end is still near black on half the bars or more: every
        // member's empty part over a dark scene, after an even hit (세르카 at 76 s: all four at 170 of 225), looks like the
        // frame; a bright speck of scene through one bar's empty part (130 s) doesn't make it the end.
        int span = length is { } l && (seen is not { } s || Math.Abs(s - l) <= 2 * PanelBarTable.Agree || s < l && DarkHalf(m, closed.Where(c => c.End is { } e && Math.Abs(e - s) <= PanelBarTable.Agree).Select(c => c.Bar), s, l)) ? l
            : seen ?? Agreed(ends) ?? (ends.Count > 0 ? ends.Max() : spot.Bars.Max(b => b.X1 - b.X0));
        var slots = spot.Bars.Select((b, i) => ReadBarSlot(m, b, spot.Layout, spot.Mine, i, spot.Bars.Count, classes, b.X0 + span, icons)).ToList();
        return new PanelRead(Union(spot.Header!.Rect, spot.Bars), spot.Mine, spot.Party, true, spot.Layout, slots, ends);
    }

    static bool DarkHalf(PanelMask m, IEnumerable<PanelBar> bars, int from, int to)
    {
        var list = bars.ToList();
        return list.Count > 0 && list.Count(b => DarkPast(m, b, from, to)) * 2 >= list.Count && !list.Any(b => EndsWhite(m, b, from));
    }

    /// <summary>The bar's colour just before <paramref name="end"/> is the shield's white: the game draws the shield from the
    /// bar's real end, so it closes there (box_190_A: HUD 80 bars under a table at 100); a red closing may be an even hit
    /// over a black scene.</summary>
    static bool EndsWhite(PanelMask m, PanelBar b, int end)
    {
        var (y1, y2) = FillRows(b);
        int white = 0, all = 0;
        for (int y = y1; y <= y2; y++)
            for (int x = b.X0 + end - 4; x < b.X0 + end - 1; x++)
                if (m.In(x, y)) { all++; if (m.Is(x, y, PanelMask.Grey)) white++; }
        return all > 0 && white >= 0.5 * all;
    }

    /// <summary>The bar's rows from just past <paramref name="from"/> to <paramref name="to"/> (px from its left end) mostly
    /// near black: its own empty part still, not past its end.</summary>
    static bool DarkPast(PanelMask m, PanelBar b, int from, int to)
    {
        var (y1, y2) = FillRows(b);
        int dark = 0, all = 0;
        for (int y = y1; y <= y2; y++)
            for (int x = b.X0 + from + BarEnd.Gap(b.H) + 1; x < b.X0 + to - 1; x++)
            {
                if (!m.In(x, y)) continue;
                all++;
                var (bl, g, r) = m.Img.Pixel(x, y);
                if (BarEnd.Frame(r, g, bl)) dark++;
            }
        return all > 0 && dark >= 0.8 * all;
    }

    // Layout C's buttons: a column left of the icons (move, lock, ↘, swap, gear) or a row above them. The gear is about
    // half a bar's width (party box 84 s: 22 px over 45). Without it the teal bars are something else (the desktop).
    internal static bool CGear(PanelMask m, IReadOnlyList<PanelBar> teal, bool row, PanelSize? size = null) => CGearBox(m.Img, teal, row, size) is not null;

    /// <summary>Layout C's gear box beside its teal bars, or null (none matches). <paramref name="size"/>: the gear at the one
    /// side it gives; null tries six sizes round half a bar's length.</summary>
    internal static PixelRect? CGearBox(Image img, IReadOnlyList<PanelBar> teal, bool row, PanelSize? size = null)
    {
        double w = teal[0].W;
        // A column's pitch gives its bars' length whatever their HP: with every member hurt the longest run is too short a
        // measure (1440p native.mp4 694 s: 44 px of 56, gear score 0.58; 0.90 by the pitch).
        if (!row && teal.Count >= 2) w = Math.Max(w, PartyPanelFinder.ColumnStep([.. teal]) / PartyPanelFinder.PitchPerLength);
        var area = row
            ? R(teal[0].X0 - 0.6 * w, teal[0].Y0 - 2.6 * w, teal[^1].X1 - teal[0].X0 + 0.6 * w, 1.4 * w)
            : R(teal[0].X0 - 1.6 * w, teal[0].Y0 - 1.5 * w, 1.6 * w, teal[^1].Y1 - teal[0].Y0 + 1.5 * w);
        var (score, box) = size is { } s ? PanelGlyphs.GearOfSide(img, area, s.GearSide) : PanelGlyphs.GearAt(img, area, 0.5 * w / 23);
        return score >= 0.75 ? box : null;
    }

    static PanelSlotRead ReadBarSlot(PanelMask m, PanelBar b, PanelLayout layout, bool mine, int index, int count, ClassAsk? classes, int end, PartyIcons.Memory? icons)
    {
        int h = b.H;
        bool wideOther = !mine && layout == PanelLayout.IconBarBuffs;
        // The digit (or the crown in its place): inside the bar's left end, or left of the icon on the other panel.
        var numberBox = wideOther ? R(b.X0 - 2.6 * h, b.Y0 + 0.05 * h, 1.05 * h, 0.9 * h) : MarkBox(b);
        // An away or dead bar draws its digit dim (88,72,1), mostly under the gold's red 80: read bright only, it is lost or
        // sparse bright pixels match the wrong digit (partypanel_ingame_test 686 s: 1, 2, 3 for 1, 2, 4; belgardin 433 s: dead
        // dim 3 read as 2). The away and dead checks read the bar and icon only, not the mark.
        var fill = Hp(m, b, end, out bool away);
        PixelRect? icon = layout switch
        {
            PanelLayout.Bar => null,
            PanelLayout.Narrow => R(b.X0 + 1.0 * h, b.Y0 - 0.1 * h, 1.3 * h, 1.3 * h),
            _ when wideOther => R(b.X0 - 1.58 * h, b.Y0 - 0.45 * h, 1.58 * h, 1.58 * h),
            _ => R(b.X0 - 2.1 * h, b.Y0 - 0.73 * h, 2.1 * h, 2.1 * h),
        };
        // The emblem: nothing of the icon or bar to read. Not in Narrow, whose icon lies on the red bar (the cross would read
        // the bar's red, ex3_other); that is the other panel only, which the 서포터 window does not show.
        // A dead member's bar holds no HP: an emblem-red cross over a bar with HP is a red scene behind the icon (세르카's fire:
        // 4 false deaths in 180 s), not the emblem.
        bool dead = icon is { } d && layout != PanelLayout.Narrow && !(fill is { Hp: > DeadMaxHp }) && DeadCheck.IsDead(m.Img, d);
        var (number, leader) = PanelGlyphs.ReadMark(m, numberBox, dim: (away || dead) && !wideOther && BarGround(m, numberBox));
        if (leader == PartyLeader.None && layout is PanelLayout.IconBarBuffs or PanelLayout.Row && mine)
            leader = PanelGlyphs.ReadMark(m, R(b.X0, b.Y0 - 0.85 * h, 1.3 * h, 0.75 * h)).Crown;   // A, D: above the bar
        var (y1, y2) = FillRows(b);
        var bar = end - b.X0 >= 2 * b.H ? new HpBar(b.X0, end, y1, y2, b.H) : (HpBar?)null;
        if (dead)
            return new PanelSlotRead(number, leader,
                null, null, null, false, numberBox, icon, null, bar, Dead: true);
        return new PanelSlotRead(number, leader, icon is { } s ? Support(m, s, b.Y1) : null,
            icon is { } w && classes?.Invoke(mine, index, count) == true && !away ? PartyIcons.Read(m.Img, w, Fill(m, b, w), icons?.For(mine, index), icons).Class : null, fill?.Hp, away, numberBox,
            icon, fill, bar);
    }

    const double DeadMaxHp = 0.02;

    /// <summary>A dim digit is taken only on a bar's own ground: 80 % of its box is bar colour, the digit's gold or near black (a
    /// dead bar). A brown or orange scene through the panel (fire, wood) is none of these, so its blob can't pass for a digit (review).</summary>
    internal static bool BarGround(PanelMask m, PixelRect box)
    {
        int ground = 0, all = 0;
        for (int y = box.Y; y < box.Y + box.Height; y++)
            for (int x = box.X; x < box.X + box.Width; x++)
            {
                if (!m.In(x, y)) continue;
                all++;
                var (b, g, r) = m.Img.Pixel(x, y);
                if (m.Is(x, y, PanelMask.Bar | PanelMask.Gold | PanelMask.DimGold) || Math.Max(r, Math.Max(g, b)) <= NearBlack) ground++;
            }
        return all > 0 && ground >= 0.8 * all;
    }

    const int NearBlack = 0x24;   // as PartyPanelFinder's EmptyMax: a dead bar's inside (13,17,21)

    /// <summary>The slot digit's box inside a bar's left end (every layout but the other panel's IconBarBuffs).</summary>
    internal static PixelRect MarkBox(PanelBar b) => R(b.X0 + 0.1 * b.H, b.Y0 + 0.12 * b.H, 0.75 * b.H, 0.8 * b.H);

    // HP and the rest (BarFill) along two rows near the bar's top and bottom edges (the name runs between them), of the
    // panel's bar length (Reach). Within 1 % of the red's end measured by hand on party box 52 s, 190 s, 64 s and exceptions1.
    // An away bar (the member in another channel or zone; layout A writes the channel over it) is flat dark red, 2a110e
    // before entering, from end to end: no HP shows. Its dark share is taken over the whole bar: a long name and the crown
    // cover most of the left part (party box.mp4 0-2 s, slot 2: HP 0, then dead in B, which has no emblem).
    static BarFill? Hp(PanelMask m, PanelBar b, int end, out bool away)
    {
        int left = b.X0 + b.W * 3 / 10;
        away = m.Share(b.X0 + 2, b.Y0 + b.H / 4, left, b.Y1 - b.H / 4, PanelMask.Red) < 0.15
            && m.Share(b.X0 + 2, b.Y0 + b.H / 4, Math.Max(left, end - 2), b.Y1 - b.H / 4, PanelMask.Dark) >= 0.35;
        if (away || end - b.X0 < 2 * b.H) return null;
        var (y1, y2) = FillRows(b);
        return BarFill.Read(m.Img, b.X0, end, y1, y2, b.H);
    }

    /// <summary>The rows the fill is read on (BarFill.Read, the fast read): the whole bar inside its frame (6 % of the height
    /// in from each edge; BarFill drops a frame row and doesn't count a highlight row as clean): the name covers the middle ones, the clean ones above and below it carry the read (세르카:
    /// rows 0.2 h in, as before, were the name's own).</summary>
    internal static (int Y1, int Y2) FillRows(PanelBar b)
    {
        int edge = Math.Max(1, (int)Math.Round(0.06 * b.H));
        return (b.Y0 + edge, b.Y1 - 1 - edge);
    }

    internal static (int Y1, int Y2) Rows(PanelBar b) =>
        (b.Y0 + (int)Math.Round(0.2 * b.H), b.Y1 - 1 - (int)Math.Round(0.2 * b.H));

    // The bar's length when its colour runs into the dark frame (BarEnd), looked for past the found bar's middle (the digit
    // and the name sit left of it) and up to twice its found width.
    static int? Closed(PanelMask m, PanelBar b)
    {
        var (y1, y2) = Rows(b);
        var (end, closed) = BarEnd.Find(m.Img, b.X0, b.X0 + b.W / 2, y1, y2, b.X0 + 2 * b.W, BarEnd.Gap(b.H));
        return closed ? end - b.X0 : null;
    }

    /// <summary>The length most closed bars agree on (within <see cref="PanelBarTable.Agree"/> px; two at least when more than one
    /// bar closed, the longer group on a tie), or null.</summary>
    internal static int? Agreed(IReadOnlyList<int> ends)
    {
        if (ends.Count == 1) return ends[0];
        var best = ends.Select(e => ends.Where(o => Math.Abs(o - e) <= PanelBarTable.Agree).Order().ToList())
            .Where(g => g.Count >= 2).OrderByDescending(g => g.Count).ThenByDescending(g => g[^1]).FirstOrDefault();
        return best?[best.Count / 2];
    }

    // The fills the icon overlaps: the red's mean luma left of where it ends, the lost part's (grey, white shield) right of
    // it. Where the red ends is found along the bar's top and bottom rows, over gaps as wide as the icon (the icon cuts
    // them, and Hp then gives up). Null where only red lies behind the icon (the plain match holds) or no red shows.
    static PartyIcons.Background? Fill(PanelMask m, PanelBar b, PixelRect icon)
    {
        int y1 = b.Y0 + (int)Math.Round(0.2 * b.H), y2 = b.Y1 - 1 - (int)Math.Round(0.2 * b.H), lastRed = -1;
        for (int x = b.X0; x < b.X1 && (lastRed < 0 || x - lastRed <= icon.Width); x++)
            if (m.Is(x, y1, PanelMask.Red) || m.Is(x, y2, PanelMask.Red)) lastRed = x;
        if (lastRed < 0 || icon.X + icon.Width <= lastRed) return null;
        double Mean(int x0, int x1, ushort flags)
        {
            double sum = 0; int n = 0;
            for (int y = b.Y0 + b.H / 4; y < b.Y1 - b.H / 4; y++)
                for (int x = x0; x < x1; x++)
                    if ((x < icon.X || x >= icon.X + icon.Width) && m.Is(x, y, flags)) { sum += m.Luma(x, y); n++; }   // not the icon's own pixels
            return n < 4 ? -1 : sum / n;
        }
        double red = Mean(b.X0, lastRed, PanelMask.Red), lost = Mean(lastRed + 2, b.X1, PanelMask.Grey);
        if (red < 0 || lost < 0) return null;
        return new PartyIcons.Background(b.Y0, b.Y1, lastRed + 2, (float)red, (float)lost);
    }

    // The green plus at the icon's bottom left: a few pixels of its bright green (PanelMask.Plus). Not below
    // <paramref name="bottom"/>: A's buff row under the bar starts with a green plus buff.
    static bool Support(PanelMask m, PixelRect icon, int bottom)
    {
        int n = 0;
        for (int y = icon.Y + icon.Height / 2; y < Math.Min(bottom, icon.Y + icon.Height); y++)
            for (int x = icon.X; x < icon.X + icon.Width / 2; x++)
            {
                if (!m.In(x, y)) continue;
                int p = y * m.Img.Stride + x * 4;
                if (PanelMask.Plus(m.Img.Bgra[p + 2], m.Img.Bgra[p + 1], m.Img.Bgra[p])) n++;
            }
        return n >= Math.Max(4, icon.Width * icon.Height / 400);   // the plus: 24 px in a 46 px window (party box), 8 on a stream
    }

    // The display style's length for a teal panel, or null when it is more than GuessTol past the panel's own bars: the
    // fit's HUD is then not the game's (party box.mp4 changes HUD before the fit does), and stretching every bar to it would
    // make full members read hurt. The bars' own length is the longest, or a column's pitch, which HP doesn't change: with
    // every member hurt the longest is too short a measure (1440p native.mp4 694 s: 44 px of 56, so 55 was dropped).
    static int? TealLength(PanelLayout layout, IReadOnlyList<PanelBar> bars, int? length)
    {
        double own = bars.Max(b => b.W);
        if (layout == PanelLayout.Column && bars.Count >= 2)
        {
            double step = PartyPanelFinder.ColumnStep([.. bars]);
            // Two hurt bars with a missed one between give twice the pitch; the bars' height shows it.
            if (PartyPanelFinder.OnePitch(step, bars)) own = Math.Max(own, step / PartyPanelFinder.PitchPerLength);
        }
        return length is { } len && len <= own * (1 + PanelBarTable.GuessTol) ? len : null;
    }

    /// <summary>A teal bar's colour run past this share of the display style's length runs into the scene.</summary>
    const double OverRun = 1.5;

    // A teal bar's colour along its middle row: where the fill starts (b.X0 when there is none), where it or the white shield
    // after it ends (the last coloured pixel), and whether there is any fill.
    // The fill starts past the bar's dark frame, up to a bar height in (a find that placed the bar 2 px left, C_110.mp4
    // 156 s: the frame and the offset are 5 px); once it runs, a gap of half a height ends it.
    static (int Start, int End, bool Found) TealRun(PanelMask m, PanelBar b)
    {
        int y = (b.Y0 + b.Y1) / 2, start = b.X0, end = b.X0;
        bool found = false;
        for (int x = b.X0; x < b.X0 + 2 * b.W && x - end <= Math.Max(3, found ? b.H / 2 : b.H); x++)
            if (m.Is(x, y, PanelMask.TealFill)) (start, end, found) = (found ? start : x, x, true);
        for (int x = end + 1, gap = 0; x < b.X0 + 2 * b.W && gap <= BarFill.TealBlend; x++)   // the shield, as BarFill.ReadTeal
            if (m.Is(x, y, PanelMask.Grey)) (end, gap) = (x, 0);
            else gap++;
        return (start, end, found);
    }

    /// <summary>The longest bars' lengths (px from each one's first fill), for <see cref="PanelBarTable.ObserveLongest"/>: three
    /// or more that agree to the pixel, each with the dark frame right after it; else empty. A bar without fill (away, dead)
    /// never counts. Agreeing alone isn't proof (3 shared 61 and 69 of 108 on the native clip): the table checks the rule.</summary>
    internal static IReadOnlyList<int> TealEnds(PanelMask m, IReadOnlyList<PanelBar> bars)
    {
        var runs = bars.Select(b => (Run: TealRun(m, b), Y: (b.Y0 + b.Y1) / 2)).Where(r => r.Run.Found).ToList();
        if (runs.Count < 3) return [];
        int longest = runs.Max(r => r.Run.End - r.Run.Start + 1);
        var at = runs.Where(r => r.Run.End - r.Run.Start + 1 == longest).ToList();
        return at.Count >= 3 && at.All(r => FrameAt(m, r.Run.End + 1, r.Y)) ? [.. at.Select(_ => longest)] : [];
    }

    static bool FrameAt(PanelMask m, int x, int y)
    {
        if (x < m.X || x >= m.X + m.W) return false;
        int p = y * m.Img.Stride + x * 4;
        return BarEnd.Frame(m.Img.Bgra[p + 2], m.Img.Bgra[p + 1], m.Img.Bgra[p]);
    }

    // How far apart the HP of bars cut off by one window may be (a pixel or two of the bar's 56).
    internal const double CoveredSame = 0.04;

    /// <summary>Three bars or more cut off at one place: over 0 % and under 90 % HP, without a shield (a window's edge, or a real hit).</summary>
    internal static bool OneCut(IEnumerable<BarFill> fills)
    {
        var cut = fills.Where(f => f is { Hp: > 0 and < 0.9, Shield: 0 }).Select(f => f.Hp).ToList();
        return cut.Count >= 3 && cut.Max() - cut.Min() <= CoveredSame;
    }

    // A game window over layout C's panel cuts every bar at one column and hides the numbers and classes beside it, and what
    // is past its edge looks like lost HP. Its HP is unread, so the last read is kept, dimmed (user, 2026-12-02). Equal HP alone
    // isn't enough (a gimmick can give it to everyone), so no slot may show a number or a class (classes only on the reads that
    // look for them: on the others the numbers decide alone).
    // A dimmed screen leaves no teal at all (1440p native.mp4 950-958 s, a window over it too from 957 s): every bar reads 0 %. A real
    // 0 % shows the dead mark, so one shown keeps the read. The fast read's 0 %: SupportHpTracker's wait for two panel reads.
    static bool AllEmpty(IReadOnlyList<PanelSlotRead> slots, List<BarFill> fills) =>
        fills.Count >= 3 && fills.All(f => f is { Hp: 0, Shield: 0 }) && !slots.Any(s => s.Dead);

    internal static IReadOnlyList<PanelSlotRead> Uncovered(IReadOnlyList<PanelSlotRead> slots)
    {
        if (slots.Any(s => s.Number is not null || s.Class is not null)) return slots;
        var fills = slots.Select(s => s.Fill).OfType<BarFill>().ToList();
        if (!OneCut(fills) && !AllEmpty(slots, fills)) return slots;
        return [.. slots.Select(s => s with { Hp = null, Fill = null, Bar = null })];
    }

    // Layout C: the icon above its thin bar, the digit at the icon's top right, the crown at its top left.
    static PanelSlotRead ReadIconSlot(PanelMask m, PanelBar b, bool mine, int index, int count, ClassAsk? classes, int? length, bool learned, PartyIcons.Memory? icons)
    {
        double w = b.W;
        int cx = (b.X0 + b.X1) / 2;
        var icon = PartyPanelFinder.TealIcon(b);
        var mark = R(cx + 0.1 * w, b.Y0 - 1.2 * w, 0.65 * w, 0.5 * w);
        var (number, _) = PanelGlyphs.ReadMark(m, mark);
        var leader = PanelGlyphs.ReadMark(m, R(cx - 0.6 * w, b.Y0 - 1.25 * w, 0.55 * w, 0.4 * w)).Crown;
        int y = (b.Y0 + b.Y1) / 2;
        // 죽음 is the emblem over the dark empty bar: the emblem test alone fires on a red scene through the icon box (cut-0-18m.mp4
        // 63 s, 586 s, 698 s: alive, teal and orange on the bars; 631.5 s: a slot placed 6 px low on a red scene), as a red bar's
        // 죽음 needs no HP on it.
        if (PartyPanelFinder.TealEmpty(m, b) && DeadCheck.IsDead(m.Img, icon, dim: true)) return new PanelSlotRead(number, leader, null, null, null, false, mark, icon, Dead: true);
        // Away: the bar dim teal under a lit icon; a fade dims both (PartyPanelFinder.IconLights).
        bool away = m.Share(b.X0, b.Y0, b.X0 + b.W / 3, b.Y1, PanelMask.DimTeal) >= 0.5 && PartyPanelFinder.IconLights(m.Img, icon);
        // HP as in the other layouts: the fill's reach (teal, orange or red) of the bar's own length, the bar ending where the
        // fill or the white shield after it stops.
        // A learned length is measured from the first fill, so the bar starts there too; the rule's keeps the found start.
        var (first, end, _) = TealRun(m, b);
        bool exact = learned && length is not null;
        int x0 = exact ? first : b.X0;
        // Unread without a bar's height of fill or shield at its start: b.W is the panel's longest bar (PartyPanelFinder.Widest),
        // so a member below half HP still reads (C_110.mp4 150 s: red 10 px of 45, height 6).
        // A fill shorter than that over the dark empty bar is a member near death (no dead emblem: checked above): read as the
        // few px it shows, under 5 % (user, 2026-11-29), not unread.
        bool unread = away || end - x0 + 1 < Math.Max(3, b.H) && !PartyPanelFinder.TealEmpty(m, b);
        // The display style's length (PanelBarTable, 0.41 px a HUD %) where the teal and grey stop short of it: lost HP drawn
        // dark over a dark scene ends the run at the teal (reference/LayoutC: 34 of 45 px). Only lengthened, and only past
        // a few px (the rule is about 1 px off at 45): a full bar a pixel short of it still reads full.
        // A learned length is right to the pixel, so 1 px is enough (native 689 s: 54 of 56 px read full with 3).
        // Without a display style's length, the panel's longest bar (b.W after PartyPanelFinder.Widest).
        int len = length ?? b.W;
        if (len - (end - x0 + 1) > (exact ? 1 : Math.Max(2, 0.06 * len)))
            end = Math.Min(x0 + len - 1, m.X + m.W - 1);
        // Nothing past the display style's length is the bar: the game draws HP and shield inside it, so a light scene after
        // the frame (C_110.mp4 82.5 s: grey, a full bar read 50 + 50 shield over 92 px) is not shield. Only past half again the
        // length: a HUD 크기 off by up to a third (cut-0-18m.mp4 at HUD 100: 41 px expected, 46 px bars) never cuts a real bar.
        else if (length is { } known && end - x0 + 1 > known * OverRun)
            end = x0 + known - 1;
        // The same read as the 서포터 창's fast one (BarFill.ReadTeal), so the two never disagree.
        var fill = unread ? (BarFill?)null : BarFill.ReadTeal(m.Img, x0, end + 1, y);
        double? hp = fill?.Hp;
        var bar = fill is null ? (HpBar?)null : new HpBar(x0, end + 1, y, y, b.H, Teal: true);   // the 서포터 창's fast read
        return new PanelSlotRead(number, leader, Support(m, icon, b.Y0), classes?.Invoke(mine, index, count) == true && !away ? PartyIcons.Read(m.Img, icon, null, icons?.For(mine, index), icons).Class : null,
            hp, away, mark, icon, fill, bar);
    }

    static PixelRect R(double x, double y, double w, double h) =>
        new((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h));

    static PixelRect Union(PixelRect first, IEnumerable<PanelBar> bars)
    {
        int x0 = first.X, y0 = first.Y, x1 = first.X + first.Width, y1 = first.Y + first.Height;
        foreach (var b in bars) (x0, y0, x1, y1) = (Math.Min(x0, b.X0), Math.Min(y0, b.Y0), Math.Max(x1, b.X1), Math.Max(y1, b.Y1));
        return new PixelRect(x0, y0, x1 - x0, y1 - y0);
    }

}
