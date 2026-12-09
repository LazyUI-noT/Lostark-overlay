namespace GaugeOverlay.Core.Domain;

/// <summary>A slot of the 다른 캐릭터 접속 grid as the engine sees it before a read (menu-read-cost.plan.md 2): nothing on it, a card
/// known by its name strip's pixels, a card the roster expects there (the mouse over it changes its pixels), or unknown.</summary>
public enum MenuSlotState { Blank, Known, Expected, Unknown }

/// <summary>The grid's cards by row and column (user, 2026-12-08): the grid scrolls a row at a time and opens at the top, so with the
/// scroll thumb's top row (<see cref="Vision.MenuThumb"/>) a slot's card is known though its pixels differ. A guess is checked once
/// per open by reading that slot (<see cref="Checked"/>). For one screen size, in memory only; the engine thread and the OCR's: locked.</summary>
public sealed class MenuRoster
{
    readonly object _gate = new();
    readonly Dictionary<(int Row, int Col), (MenuCard Card, bool Playing)> _cards = [];
    readonly HashSet<(int Row, int Col)> _checked = [];

    static (int, int) Key(int topRow, int slot) => (topRow + slot / Vision.MenuSlots.Columns, slot % Vision.MenuSlots.Columns);

    public void Clear()
    {
        lock (_gate) { _cards.Clear(); _checked.Clear(); }
    }

    /// <summary>A new open: every guess is checked again.</summary>
    public void Opened()
    {
        lock (_gate) _checked.Clear();
    }

    /// <summary>What a read or the pixels found at <paramref name="slot"/> with <paramref name="topRow"/> on top: checked by it.
    /// Each character (and the one 접속 중 card) sits in at most one cell, so learning it here drops any older cell holding it.</summary>
    public void Learn(int topRow, int slot, MenuCard card, bool playing)
    {
        lock (_gate)
        {
            var key = Key(topRow, slot);
            foreach (var old in _cards.Where(p => p.Key != key && (playing && p.Value.Playing
                || !playing && !p.Value.Playing && card.Name.Length > 0 && p.Value.Card.Name == card.Name)).Select(p => p.Key).ToList())
                _cards.Remove(old);
            _cards[key] = (card, playing);
            _checked.Add(key);
        }
    }

    /// <summary>Whether <paramref name="topRow"/> agrees with the cards matched by pixels on this frame: false when a known
    /// character appears at a different (Row, Col) than the roster has for it (a mid-scroll frame where the thumb moved before
    /// the cards, or vice versa).</summary>
    public bool Agrees(int topRow, IEnumerable<(int Slot, MenuCard Card, bool Playing)> recalled)
    {
        lock (_gate)
        {
            foreach (var (slot, card, playing) in recalled)
            {
                if (playing || card.Name.Length == 0) continue;
                var key = Key(topRow, slot);
                if (_cards.Any(p => p.Key != key && !p.Value.Playing && p.Value.Card.Name == card.Name)) return false;
            }
            return true;
        }
    }

    /// <summary>A read of the slot found no card there: the guess goes.</summary>
    public void Forget(int topRow, int slot)
    {
        lock (_gate) { _cards.Remove(Key(topRow, slot)); _checked.Add(Key(topRow, slot)); }
    }

    public (MenuCard Card, bool Playing)? Expected(int topRow, int slot)
    {
        lock (_gate) return _cards.TryGetValue(Key(topRow, slot), out var c) ? c : null;
    }

    public bool Checked(int topRow, int slot)
    {
        lock (_gate) return _checked.Contains(Key(topRow, slot));
    }
}

/// <summary>Which slots a menu read OCRs (menu-read-cost.plan.md 2): the unknown ones, and an expected one not yet checked this open.
/// Blank and known slots never. Pure.</summary>
public static class MenuReadPlan
{
    public static IReadOnlyList<int> Slots(IReadOnlyList<MenuSlotState> slots, Func<int, bool> isChecked) =>
        [.. Enumerable.Range(0, slots.Count).Where(i => slots[i] == MenuSlotState.Unknown || slots[i] == MenuSlotState.Expected && !isChecked(i))];
}
