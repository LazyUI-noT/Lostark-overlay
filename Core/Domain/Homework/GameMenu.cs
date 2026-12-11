using System.Text.RegularExpressions;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>An OCR word of the game menu, in 1080p reference pixels (Engine.Menu maps the capture back).</summary>
/// <param name="Gold">Drawn in gold ink (<see cref="Vision.MenuInk"/>): the portrait's level, not its name.</param>
public sealed record MenuWord(string Text, double X, double Y, double W, double H, bool Gold = false)
{
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
}

/// <summary>A character card in the 다른 캐릭터 접속 grid: its name, class and where it is (1080p reference pixels; the 숙제
/// tags go under <see cref="Bottom"/>).</summary>
public sealed record MenuCard(string Name, string? ClassName, double X, double Y, double W, double Bottom, int? ItemLevel = null);

/// <summary>One read of the game menu: open or not, the character being played (under the portrait), the one picked in the
/// grid (the right panel's header), the cards seen, and "잠시만 기다려주세요." (접속하기 pressed).</summary>
public sealed record MenuRead(bool Open, string? Current, string? Picked, IReadOnlyList<MenuCard> Cards, bool Waiting, int? CurrentLevel = null, MenuCard? PlayingCard = null)
{
    public static readonly MenuRead Closed = new(false, null, null, [], false);

    /// <summary>The portrait name line's white ink (<see cref="Vision.MenuSlots.PortraitInk"/>), to know a name the OCR can't read
    /// (name-ask.plan.md); null when not captured.</summary>
    public byte[]? PortraitInk { get; init; }

    /// <summary>The game area's size the ink was taken at: names are kept per size (<see cref="Data.PortraitNameStore"/>).</summary>
    public (int Width, int Height)? Screen { get; init; }
}

/// <summary>Reads the ESC 게임 메뉴 from its OCR (homework.plan.md, reference/homework_project): by the text and its order, so the
/// layout's exact pixels don't matter. Distances are 1080p reference pixels measured on goal.png. Pure.</summary>
public static partial class GameMenu
{
    /// <summary>A card's width, from 8 px left of its "Lv" word.</summary>
    public const double CardWidth = 245;
    const double CardLeft = 8;   // a card from its "Lv" word: 8 px left of it
    /// <summary>A card's <see cref="MenuCard.Bottom"/> is this far below its "Lv" word.</summary>
    public const double CardBelow = 7;
    const double NameMin = 10, NameMax = 30, ClassMax = 50;   // a card's name and class centres above its "Lv" word's centre
    const double NameFrom = 15, NameTo = 245;   // their x from the "Lv" word's left (past the class icon)
    const double HeaderGap = 40;   // the picked name above "전체 현황 보기"
    const double PortraitLevelBelow = 40, SameLine = 8;
    const double PortraitLineAbove = 45;   // the "Lv.70 name" line's centre at most this far above the portrait's item level   // the portrait's item level under its "Lv" word; a card's beside its own
    /// <summary>The item levels believed (user, 2026-11-08): a read outside is a misread and gives no level.</summary>
    public const int MinItemLevel = 1640, MaxItemLevel = 1900;
    const double CellSnap = 20;   // cards in one column or row, within this

    /// <summary>The title strip's OCR shows "게임 메뉴" (read "계임 매뉴" or "계임 에뉴" as often as not): the menu is open.</summary>
    public static bool IsTitle(IEnumerable<string> lines) => lines.Any(l => Title().IsMatch(Squash(l)));

    public static MenuRead Parse(IReadOnlyList<IReadOnlyList<MenuWord>> lines, IEnumerable<string> waitingLines)
    {
        if (!lines.Any(l => Squash(Text(l)) is var text && (Title().IsMatch(text) || text.Contains("전체현황")))) return MenuRead.Closed;   // either: a misread title would blink the tags
        lines = [.. lines.Select(JoinLevel)];
        return new MenuRead(true, Current(lines), Picked(lines), Cards(lines), waitingLines.Any(l => Waiting().IsMatch(Squash(l))), CurrentLevel(lines), PlayingCardOf(lines) ?? TheGap(Cards(lines)));
    }

    /// <summary>The item level in what the OCR read, whole part ("1771.66"; "1640.OO", "會|79|.66": the icon before it, 1 read as |,
    /// 0 as O); null without a believable one. The first believable match from the left: with 방송·캡처에서 숨김 off the read also
    /// sees the app's 전투력 plate right of the level ("1771.66 2345"; user, 2026-12-09), which is no level.</summary>
    public static int? ItemLevel(string text)
    {
        var digits = text.Replace('|', '1').Replace('l', '1').Replace('O', '0').Replace('o', '0');
        foreach (Match m in FourDigits().Matches(digits))
            if (int.Parse(m.Value) is var four and >= MinItemLevel and <= MaxItemLevel) return four;
        foreach (Match m in NoLeadingOne().Matches(digits))   // "쉬791.66": the icon swallowed the 1
            if (1000 + int.Parse(m.Groups[1].Value) is var level and >= MinItemLevel and <= MaxItemLevel) return level;
        return null;
    }

    /// <summary>Where the portrait's item level ends: the 전투력 plate beside it (MenuPower.Tags) starts past it, and a read that sees it
    /// (방송·캡처에서 숨김 off on Windows 10) would join its number to the level's.</summary>
    static readonly double PortraitLevelEnd = Geometry.RefMenuPortraitLevel.X + Geometry.RefMenuPortraitLevel.Width;

    /// <summary>The item level on the line under the portrait's "Lv.70 name".</summary>
    static int? CurrentLevel(IReadOnlyList<IReadOnlyList<MenuWord>> lines)
    {
        var words = lines.SelectMany(l => l).ToList();
        foreach (var line in lines)
            for (int i = 0; i + 1 < line.Count; i++)
                if (LevelWord().Match(line[i].Text) is { Success: true } m && m.Length == line[i].Text.Length && line[i] is var lv
                    && ItemLevel(string.Concat(words.Where(w => w.CenterY - lv.CenterY is > 15 and < PortraitLevelBelow && w.X >= lv.X - 10 && w.X < PortraitLevelEnd).Select(w => w.Text))) is { } level)
                    return level;
        return null;
    }

    /// <summary>"Lv." then "70" as two words (4K, m4k.png 2026-11-09) made one "Lv.70", as 1080p reads it: every "Lv" reader needs the digits.</summary>
    static IReadOnlyList<MenuWord> JoinLevel(IReadOnlyList<MenuWord> line)
    {
        var joined = new List<MenuWord>(line.Count);
        for (int i = 0; i < line.Count; i++)
            if (i + 1 < line.Count && BareLevel().IsMatch(line[i].Text) && LevelNumber().IsMatch(line[i + 1].Text))
            {
                var (lv, n) = (line[i], line[++i]);
                joined.Add(lv with { Text = lv.Text + n.Text, W = n.X + n.W - lv.X });
            }
            else joined.Add(line[i]);
        return joined;
    }

    /// <summary>"Lv.70 너무아파요살살" under the portrait: a level word, then a name on its line (a card's name is above its level).</summary>
    static string? Current(IReadOnlyList<IReadOnlyList<MenuWord>> lines)
    {
        foreach (var line in lines)
            for (int i = 0; i < line.Count; i++)
                if (LevelWord().Match(line[i].Text) is { Success: true } m)
                {
                    string rest = line[i].Text[m.Length..] + string.Concat(line.Skip(i + 1).Select(w => w.Text));
                    if (CharacterName.Clean(rest) is { } name) return name;
                }
        return lines.Select(ByInk).FirstOrDefault(n => n is not null);
    }

    /// <summary>The portrait's line when its "Lv." is misread (one Hangul syllable and a dot at 3440x1440, user 2026-12-06): gold
    /// words holding the level's digits, then the white name (<see cref="MenuWord.Gold"/>).</summary>
    static string? ByInk(IReadOnlyList<MenuWord> line)
    {
        int i = 0;
        while (i < line.Count && !line[i].Gold) i++;
        // Only the portrait's line: just above its item level (Geometry.RefMenuPortraitLevel, 27 px lower at 1080p) and left of it.
        var below = Geometry.RefMenuPortraitLevel;
        if (i == line.Count || line[i].CenterY is var y && (y < below.Y - PortraitLineAbove || y > below.Y - 10) || line[i].X >= below.X) return null;
        int from = i;
        while (i < line.Count && line[i].Gold) i++;
        if (i == from || !line.Skip(from).Take(i - from).Any(w => w.Text.Any(char.IsAsciiDigit))) return null;
        var name = line.Skip(i).TakeWhile(w => !w.Gold).ToList();
        return name.Count == 0 ? null : CharacterName.Clean(string.Concat(name.Select(w => w.Text)));
    }

    /// <summary>The name in the right panel's header, just above "전체 현황 보기".</summary>
    static string? Picked(IReadOnlyList<IReadOnlyList<MenuWord>> lines)
    {
        var button = lines.FirstOrDefault(l => Squash(Text(l)).Contains("전체현황"));
        if (button is null) return null;
        double top = button.Min(w => w.Y), cx = button.Average(w => w.CenterX);
        var header = lines.Where(l => l != button && l.Max(w => w.Y + w.H) <= top + 2 && top - l.Max(w => w.Y + w.H) < HeaderGap)
            .Select(l => l.Where(w => Math.Abs(w.CenterX - cx) < 150).ToList()).Where(l => l.Count > 0)
            .MaxBy(l => l.Max(w => w.Y));
        return header is null ? null : CharacterName.Clean(string.Concat(header.Select(w => w.Text)));
    }

    /// <summary>The card of the character being played: "접속 중" where its name would be (it has no name to read).</summary>
    static MenuCard? PlayingCardOf(IReadOnlyList<IReadOnlyList<MenuWord>> lines)
    {
        var words = lines.SelectMany(l => l).ToList();
        foreach (var lv in words.Where(w => LevelWord().Match(w.Text) is { Success: true } m && m.Length == w.Text.Length))
            if (words.Any(w => lv.CenterY - w.CenterY > NameMin && lv.CenterY - w.CenterY <= NameMax && w.X >= lv.X + NameFrom && w.X < lv.X + NameTo && w.Text.Contains("접속")))
                return new MenuCard("", null, lv.X - CardLeft, lv.Y, CardWidth, lv.Y + lv.H + CardBelow);
        return null;
    }

    /// <summary>"접속 중" and the card's level word are often unreadable (goal.png): then it is the one gap in the grid of the cards read.
    /// The last row may be short, so its gaps don't count while another row has one; two gaps say nothing.</summary>
    static MenuCard? TheGap(IReadOnlyList<MenuCard> cards)
    {
        var cols = cards.GroupBy(c => Math.Round(c.X / CellSnap)).Select(g => g.First().X).ToList();
        var rows = cards.GroupBy(c => Math.Round(c.Y / CellSnap)).Select(g => g.First()).OrderBy(c => c.Y).ToList();
        if (cols.Count < 2 || rows.Count < 2) return null;
        bool Seen(double x, double y) => cards.Any(c => Math.Abs(c.X - x) < CellSnap && Math.Abs(c.Y - y) < CellSnap);
        var gaps = rows.SelectMany(r => cols.Where(x => !Seen(x, r.Y)).Select(x => r with { Name = "", ClassName = null, ItemLevel = null, X = x })).ToList();
        var early = gaps.Where(g => g.Y != rows[^1].Y).ToList();
        return early.Count == 1 ? early[0] : early.Count == 0 && gaps.Count == 1 ? gaps[0] : null;
    }

    /// <summary>Each card: a level word ("Lv.70", read "LⅥ70") with its name and class above it (the OCR puts the level and the
    /// item level on lines of their own, so position, not line, ties them). Top to bottom, left to right.</summary>
    static IReadOnlyList<MenuCard> Cards(IReadOnlyList<IReadOnlyList<MenuWord>> lines)
    {
        var words = lines.SelectMany(l => l).ToList();
        var cards = new List<MenuCard>();
        foreach (var line in lines)
            foreach (var lv in line.Where(w => LevelWord().Match(w.Text) is { Success: true } m && m.Length == w.Text.Length))
            {
                string? Above(double from, double to) =>
                    string.Concat(words.Where(w => lv.CenterY - w.CenterY > from && lv.CenterY - w.CenterY <= to && w.X >= lv.X + NameFrom && w.X < lv.X + NameTo)
                        .OrderBy(w => w.X).Select(w => w.Text)) is { Length: > 0 } t ? t : null;
                if (Above(NameMin, NameMax) is not { } raw || raw.Contains("접속") || CharacterName.CardName(raw) is not { } name) continue;
                string? cls = Above(NameMax, ClassMax) is { } c ? CharacterName.Clean(c) : null;
                // Only up to the item level's end: the app's 전투력 plate follows it (MenuPower.CardLine), and with 방송·캡처에서 숨김 off on
                // Windows 10 (Desktop Duplication) the read sees it: "177이83" + "5,276" read as 1835 (homework_minor.mp4, 2026-12-10).
                int? level = ItemLevel(string.Concat(words.Where(w => w != lv && Math.Abs(w.CenterY - lv.CenterY) <= SameLine && w.X > lv.X && w.X < lv.X - CardLeft + MenuPower.CardLevelEnd).OrderBy(w => w.X).Select(w => w.Text)));
                cards.Add(new MenuCard(name, cls, lv.X - CardLeft, lv.Y, CardWidth, lv.Y + lv.H + CardBelow, level));
            }
        return [.. cards.OrderBy(c => Math.Round(c.Y / 20)).ThenBy(c => c.X)];
    }

    static string Text(IEnumerable<MenuWord> line) => string.Join(' ', line.Select(w => w.Text));

    static string Squash(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>"Lv.70": the OCR reads "v" as "Ⅵ" / "Ⅴ" and may drop the dot.</summary>
    [GeneratedRegex(@"^L[vVⅤⅥ][.,]?\d{1,3}")]
    private static partial Regex LevelWord();

    [GeneratedRegex(@"^L[vVⅤⅥ][.,]?$")]
    private static partial Regex BareLevel();

    [GeneratedRegex(@"^\d{1,3}$")]
    private static partial Regex LevelNumber();

    [GeneratedRegex(@"\d{4}")]
    private static partial Regex FourDigits();

    [GeneratedRegex(@"(?<!\d)(\d{3})[.,]\d{2}")]
    private static partial Regex NoLeadingOne();

    // Any first and third letter: the OCR's guesses at the title's font keep changing (게 / 계, 메 / 매 / 에; 에 alone hid the
    // menu for a whole session). A wrong match costs one panel read, which finds no title and says closed.
    [GeneratedRegex("[가-힣]임[가-힣]뉴")]
    private static partial Regex Title();

    [GeneratedRegex("[잠장삼]시만기다")]   // "잠시만 기다려주세요." read "장시만", "삼시만", "기다러" (--read-menu, 2026-11-04)
    private static partial Regex Waiting();
}
