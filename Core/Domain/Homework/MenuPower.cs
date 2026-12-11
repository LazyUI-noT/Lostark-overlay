using System.Globalization;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>One 전투력 on the 게임 메뉴: drawn from <see cref="Line"/>'s left, centred on its height (1080p reference pixels,
/// placed on screen by <see cref="Geometry.MenuArea"/>), in its role's colour.</summary>
public sealed record PowerTag(PixelRect Line, string Text, Role Role);

/// <summary>전투력 on the 게임 메뉴 (lostark-api.plan.md phase 4): each grid card's owner and the played character (beside the
/// portrait, and on its own 접속 중 card when the caller passes it among the owners: both, so it never jumps between them) show their best 직업각인 value (<see cref="CombatPowerBook.Shown"/>), right of the item level on the same line.
/// Measured on reference/homework_project/tags/goal-tags.png at 1080p; the menu follows the game area's height and centre only
/// (<see cref="Geometry.MenuArea"/>), not HUD 크기 or the other in-game sizes. Pure.</summary>
public static class MenuPower
{
    /// <summary>A card's item level digits end this far right of the card (x 965 on a card at 846); the plate starts past it, and
    /// GameMenu's level read stops there.</summary>
    internal const double CardLevelEnd = 119;
    const int Gap = 7;
    /// <summary>The tag's plate height, centred on its line (HomeworkWindow draws it).</summary>
    public const double PlateHeight = 17;
    /// <summary>Rows kept clear between a card's name strip and the plate.</summary>
    const int StripMargin = 1;

    /// <summary>The tags for an open menu: one per card whose owner has a value, and the portrait's for <paramref name="current"/>.
    /// <paramref name="owners"/> is <see cref="CardOrder.OwnersWithPlayed"/>; <paramref name="roleOf"/> takes a 직업각인 without spaces.</summary>
    public static IReadOnlyList<PowerTag> Tags(MenuRead read, string? current, IReadOnlyList<(MenuCard Card, string? Owner)> owners,
        Dictionary<string, Dictionary<string, double>> book, Func<string, Role> roleOf)
    {
        if (!read.Open) return [];
        var tags = new List<PowerTag>();
        foreach (var (card, owner) in owners)
        {
            if (owner is null || CombatPowerBook.Shown(book, owner, roleOf) is not { } shown) continue;
            tags.Add(new(CardLine(card), Text(shown.Value), shown.Role));
        }
        if (current is not null && CombatPowerBook.Shown(book, current, roleOf) is { } mine)
        {
            // Always beside the portrait, also when its 접속 중 card is found and tagged through the owners (user, 2026-12-06):
            // one place or the other blinked between menus.
            var level = Geometry.RefMenuPortraitLevel;
            tags.Add(new(new PixelRect(level.X + level.Width + Gap, level.Y, 0, level.Height), Text(mine.Value), mine.Role));
        }
        return tags;
    }

    /// <summary>A card's item level line, right of its digits, moved down as far as needed for the plate centred on it to clear the
    /// slot's name strip (<see cref="MenuSlots.BelowStrip"/>): the menu read compares that strip, and with 방송·캡처에서 숨김 off
    /// it sees the plate (user, 2026-12-09).</summary>
    static PixelRect CardLine(MenuCard card)
    {
        int y = (int)Math.Round(card.Y), height = (int)Math.Round(card.Bottom - GameMenu.CardBelow - card.Y);
        int floor = (MenuSlots.SlotOf(card) is { } slot ? MenuSlots.BelowStrip(slot) : y - 2) + StripMargin;
        double top = y + height / 2.0 - PlateHeight / 2;
        if (top < floor) y += (int)Math.Ceiling(floor - top);
        return new((int)Math.Round(card.X + CardLevelEnd) + Gap, y, 0, height);
    }

    /// <summary>The role of the class that has 직업각인 <paramref name="key"/> (no spaces); 딜러 when none has it.</summary>
    public static Role RoleIn(IReadOnlyList<ClassInfo> classes, string key) =>
        classes.FirstOrDefault(c => c.Subclasses.ContainsKey(key)) is { } c ? c.RoleOf(key) : Role.딜러;

    /// <summary>Whole points with thousands commas, cut not rounded ("5,004.50" → "5,004"): short enough for the card's line.</summary>
    public static string Text(double value) => Math.Floor(value).ToString("N0", CultureInfo.InvariantCulture);
}
