using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>서포터 window's 표시: off, always, or only in a dungeon (자동).</summary>
public enum SupportHpMode : byte { 끄기, 켜기, 자동 }

/// <summary>A bar's colour band from the user's thresholds (support-hp.plan.md): HP of the cap above 노랑 is the plain red.</summary>
public enum HpBand : byte { Normal, Yellow, Red, Flash }

/// <summary>설정 → 서포터, its own rail area (support-hp.plan.md, part 7; decisions.md): when the window shows, the thresholds in percent of
/// the cap, the slot number and class icon, the fast read's rate and the window's place.</summary>
public sealed partial class SupportHpSettings : IWindowPlace
{
    public const int MinRate = 1, MaxRate = 20;
    /// <summary>The window shrinks further than the others (user, 2026-11-23): 0.1, a 3 px bar.</summary>
    public const double MinScale = 0.1;

    /// <summary>표시 per "클래스 · 직업각인" (<see cref="Settings.CharacterKey"/>, user 2026-11-23); one not here yet has
    /// <see cref="DefaultMode"/>, stored when it is first played (<see cref="Seed"/>), so whatever doesn't know the role
    /// (the 표시 map) reads it. The look, place and thresholds stay one for all.</summary>
    public Dictionary<string, SupportHpMode> Modes { get; set; } = [];
    /// <summary>노랑 and 빨강 start where the game's own bar turns orange and red (user, 2026-12-01; was 50).</summary>
    public int Yellow { get; set; } = 70;
    public int Red { get; set; } = 40;
    public int Flash { get; set; } = 20;
    public bool Number { get; set; } = true;
    public bool Icon { get; set; } = true;
    /// <summary>HP reads a second, 1–20 (the panel's other reads stay at 1/s).</summary>
    public int Rate { get; set; } = 5;
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    /// <summary>The bars' length and thickness, as scales like the other windows' (OverlayRenderer.Resized).</summary>
    public double Width { get; set; } = 0.19;
    public double Height { get; set; } = 0.2;

    /// <summary>The rate clamped to 1–20 (a hand-edited settings file may hold anything).</summary>
    public int SafeRate => Math.Clamp(Rate, MinRate, MaxRate);

    public const double MinIconScale = 0.5, MaxIconScale = 1.2;
    /// <summary>아이콘 크기 (user, 2026-12-09): the class icon against the bar thickness (1.1 units), 50–120 %. Above 100 %
    /// it overhangs the bar symmetrically without increasing the spacing between bars (capped at 120 % so adjacent white
    /// emblems stay clear). One for all.</summary>
    public double IconScale { get; set; } = 1.2;
    /// <summary>The icon size clamped to 50–120 % (a hand-edited file: anything; NaN gives the default).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public double SafeIconScale => double.IsFinite(IconScale) ? Math.Clamp(IconScale, MinIconScale, MaxIconScale) : 1;

    public const int MaxGap = 30;
    /// <summary>간격: DIPs between members (user, 2026-11-26); 0 closes the gaps. 14 was the fixed gap before.</summary>
    public int Gap { get; set; } = 3;
    /// <summary>The gap clamped to 0–<see cref="MaxGap"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int SafeGap => Math.Clamp(Gap, 0, MaxGap);

    /// <summary>The band of <paramref name="hpOfCap"/> (0–1). Thresholds are read as given; a lower one wins where they cross,
    /// and one at 0 is off (a dead or empty bar doesn't flash or turn red on a 0 the user set to mean "never").</summary>
    public HpBand Band(double hpOfCap)
    {
        double pct = hpOfCap * 100;
        bool Under(int threshold) => threshold > 0 && pct <= threshold;
        return Under(Flash) ? HpBand.Flash : Under(Red) ? HpBand.Red : Under(Yellow) ? HpBand.Yellow : HpBand.Normal;
    }

    /// <summary>A 직업각인 with no 표시 of its own: 자동 for a support, 끄기 for a dealer.</summary>
    public static SupportHpMode DefaultMode(bool support) => support ? SupportHpMode.자동 : SupportHpMode.끄기;

    /// <summary>기본's key in <see cref="Modes"/>: no 직업각인 known (a class not among the characters, or 기본 picked by hand).
    /// Its own 표시, off at first: the role is unknown.</summary>
    public const string NoCharacter = "기본";

    /// <summary><paramref name="key"/>'s 표시 (null: 기본's).</summary>
    public SupportHpMode ModeOf(string? key, bool support) =>
        (Modes ?? []).TryGetValue(key ?? NoCharacter, out var mode) ? mode : key is null ? SupportHpMode.끄기 : DefaultMode(support);

    public void SetMode(string? key, SupportHpMode mode) => (Modes ??= [])[key ?? NoCharacter] = mode;

    /// <summary>Stores <paramref name="key"/>'s default the first time it is played; a choice made is kept.</summary>
    public void Seed(string key, bool support) => (Modes ??= []).TryAdd(key, DefaultMode(support));

    /// <summary>Whether the panel read is wanted for this window (it may still be hidden out of a dungeon in 자동).</summary>
    public bool Wanted(string? key, bool support) => ModeOf(key, support) != SupportHpMode.끄기;

    /// <summary>Whether the window shows now.</summary>
    public bool Shows(string? key, bool support, bool inDungeon) =>
        ModeOf(key, support) is var mode && mode != SupportHpMode.끄기 && (mode == SupportHpMode.켜기 || inDungeon);
}

/// <summary>One of my party's other members as the 서포터 window draws it.</summary>
/// <param name="Fill">The bar's parts; a lock not yet confirmed is drawn as empty.</param>
/// <param name="Hp">HP of the cap (the lock's start is 100%), 0–1.</param>
/// <param name="Dead">The dead emblem on the slot, or (layout B, no icon) HP and shield gone for
/// <see cref="SupportHpTracker.DeadReads"/> reads in a row.</param>
/// <param name="Stale">No fresh read (HUD hidden, loading, a bar not read): the last one kept.</param>
public sealed record SupportBar(int Number, int? ClassId, BarFill Fill, double Hp, bool Dead, bool Away, bool Stale);

/// <summary>Turns each read of my party's bars into what the window draws (support-hp.plan.md, part 2): a lock only after
/// <see cref="LockReads"/> reads alike and dropped after <see cref="UnlockReads"/> reads of the bar's end without it (a shield to the end
/// hides it and counts for nothing; a wrong lock makes a low member
/// look near full, so on doubt the bar stays plain), dead after <see cref="DeadReads"/> empty reads, the last read kept while
/// none comes. Not thread-safe: the engine's capture thread only.</summary>
public sealed class SupportHpTracker
{
    public const int LockReads = 3, UnlockReads = 2, DeadReads = 2;
    const double Nothing = 0.005;

    sealed class Slot
    {
        public int LockSeen, LockMissed, EmptySeen;
        public bool Locked;
        /// <summary>The confirmed lock's share of the bar, kept while a shield to the end hides where it was (<see cref="Uncovered"/>).</summary>
        public double LockShare;
        /// <summary>Drawn dead last step: kept until a believed read shows the bar again (cut-0-18m.mp4 911 s: a dimmed screen
        /// read every bar empty, and the dead member showed the HP from before the death for 2 s).</summary>
        public bool ShownDead;
        public BarFill? Last;
        public int? ClassId;
        /// <summary>The HP of the last read whose shield stopped short of the bar's end (the HP was all in sight).</summary>
        public double? SeenHp;
        /// <summary>Drawn dead, and the bar not seen whole since: a shield to the end hides an HP that is not the one from before
        /// the death and not full (user, 2026-12-13), so the visible red is taken.</summary>
        public bool Died;
        /// <summary>The panel read that first showed the dead emblem, or the first empty read after HP: neither counts until
        /// a later panel read (new rows) still shows it. party box.mp4: a Row read marked every member dead, and rows from a
        /// panel read up to 1 s old read every bar empty while the panel switched layouts.</summary>
        public long? DeadFrom, EmptyFrom;

        /// <summary>How many later panel reads the held empty read waits for: the most any step since <see cref="EmptyFrom"/> asked
        /// (a glimpse of teal on one bar in a dim mustn't shorten it).</summary>
        public int EmptyReads = 1;

        /// <summary>What the bar reads says about this member only: a lock or an empty count from before an away, a death or
        /// another member in the slot doesn't carry over.</summary>
        public void Forget() => (LockSeen, LockMissed, EmptySeen, Locked, EmptyFrom, SeenHp, Died, Before) = (0, 0, 0, false, null, null, false, null);

        /// <summary>What the reads said before the bars were all cut at one place (<see cref="WatchCut"/>); null = nothing to go back to.</summary>
        public (BarFill? Last, double? SeenHp, bool Died, int LockSeen, int LockMissed, int EmptySeen, bool Locked, double LockShare)? Before;

        public void Keep() => Before = (Last, SeenHp, Died, LockSeen, LockMissed, EmptySeen, Locked, LockShare);

        public void GoBack()
        {
            if (Before is { } b) (Last, SeenHp, Died, LockSeen, LockMissed, EmptySeen, Locked, LockShare) = b;
            Before = null;
        }
    }

    readonly Dictionary<int, Slot> _slots = [];
    long _ownPanel;

    /// <summary>The panel read in force when the bars were first all cut at one place and it wasn't confirmed yet.</summary>
    long? _cutFrom;

    /// <summary>Later panel reads that must still read the bars: the first can be of a picture from before the window opened.</summary>
    const int CutConfirms = 2;

    /// <summary>True from the step that first showed bars cut at one place until a panel read says unread or two later ones confirm it:
    /// the engine reads the panel at once instead of at the next second, and steps this tracker as soon as it lands, so a window's
    /// false low is taken back in about one panel read (user, 2026-12-03: under 0.3 s) at the cost of those few reads, only when
    /// bars are cut alike. A real equal hit shows at once as before.</summary>
    public bool CutPending => _cutFrom is not null && _cutSteps <= MaxCutSteps;

    /// <summary>Steps since the cut began, and how many may ask for a panel read: the panel lost or never read again must not make the
    /// engine read it back to back (review).</summary>
    int _cutSteps;
    const int MaxCutSteps = 8;

    /// <summary>The panel is gone (a miss, a reset): nothing more is asked for, the cut is settled by the next read.</summary>
    public void CutSettled() => _cutSteps = MaxCutSteps + 1;

    /// <summary>The bars for my panel's slots after me (<paramref name="mine"/> without its first), each with its fresh read
    /// from <paramref name="fills"/> by slot number (missing = not read this time). <paramref name="stale"/>: the panel itself
    /// is the last one kept. <paramref name="emblems"/>: the layout shows class icons, so only the dead emblem
    /// (<see cref="PartySlot.Dead"/>) means dead; an empty bar there is low HP or a bar read off its rows (the panel moved since
    /// the last panel read), never a slash. Without icons (layout B) <see cref="DeadReads"/> empty reads mean dead.
    /// <paramref name="panel"/>: which panel read the slots and rows come from (the engine's count of fresh ones); null = each
    /// step is its own. The emblem, and an empty read after HP, count only once a later panel read still shows them.</summary>
    public IReadOnlyList<SupportBar> Step(IReadOnlyList<PartySlot> others, IReadOnlyDictionary<int, BarFill> fills, bool stale, bool emblems = false, long? panel = null)
    {
        long at = panel ?? ++_ownPanel;
        foreach (int gone in _slots.Keys.Except(others.Select(o => o.Number)).ToList()) _slots.Remove(gone);
        WatchCut(others, stale ? new Dictionary<int, BarFill>() : fills, at);
        // Every teal bar read empty at once: a dimmed screen (1440p native.mp4, 950-958 s) leaves no teal, and a panel read from before it
        // can be published after it, so the wait takes two later panel reads, as a cut does. A real wipe shows by its dead marks; a real
        // 0 % without them shows a panel read later. Any number of bars (a smaller party too), each known teal.
        bool allEmpty = !stale && fills.Count > 0 && fills.Values.All(IsEmpty)
            && others.Where(o => fills.ContainsKey(o.Number)).All(o => o.Bar is { Teal: true });
        var bars = new List<SupportBar>(others.Count);
        foreach (var o in others)
        {
            if (!_slots.TryGetValue(o.Number, out var s)) _slots[o.Number] = s = new Slot { ClassId = o.ClassId };
            if (o.ClassId is { } id && s.ClassId is { } was && id != was) { s.Forget(); (s.Last, s.ShownDead) = (null, false); }   // another member took the slot
            if (o.ClassId is not null) s.ClassId = o.ClassId;
            if (!o.Dead) s.DeadFrom = null;
            else s.DeadFrom ??= at;
            bool slotDead = o.Dead && s.DeadFrom < at;
            if (o.Away || slotDead) s.Forget();
            BarFill read = default;
            bool got = !stale && !o.Away && !o.Dead && fills.TryGetValue(o.Number, out read);
            if (!got) s.EmptyFrom = null;   // a held empty read counts only while the bar is read on
            bool fresh = got && Believed(s, read, at, allEmpty ? CutConfirms : 1);
            if (fresh)
            {
                Observe(s, read);
                s.Last = Uncovered(s, read);
            }
            var fill = s.Last ?? new BarFill(0, 0, 1, 0);
            if (!s.Locked && fill.Lock > 0) fill = fill with { Empty = fill.Empty + fill.Lock, Lock = 0 };
            bool dead = slotDead || !o.Away && (!emblems && s.EmptySeen >= DeadReads || s.ShownDead && !fresh);
            s.ShownDead = dead;
            if (dead) (s.SeenHp, s.Died) = (null, true);   // layout B shows death by empty reads only, with no Forget
            bars.Add(new SupportBar(o.Number, o.ClassId, fill, fill.HpOfCap, dead, o.Away, !fresh && !o.Away && !slotDead));
        }
        return bars;
    }

    /// <summary>A game window over layout C cuts every bar at one place, and the fast read sees that before the next panel read
    /// can say unread (<see cref="PartyPanelReader.Uncovered"/>). A real hit can leave everyone the same too, so it shows at once. But
    /// when the bars can't be read before <see cref="CutConfirms"/> later panel reads still read them so, each member goes back to what was
    /// read before: a false low HP would stay, and come back as the HP under a shield (review).</summary>
    void WatchCut(IReadOnlyList<PartySlot> others, IReadOnlyDictionary<int, BarFill> fills, long at)
    {
        bool cut = others.All(o => o.Bar is null or { Teal: true }) && PartyPanelReader.OneCut(fills.Values);
        if (_cutFrom is not null && _cutSteps <= MaxCutSteps) _cutSteps++;
        if (_cutFrom is { } from && (fills.Count == 0 || !cut || at >= from + CutConfirms))
        {
            foreach (var s in _slots.Values)
                if (fills.Count == 0) s.GoBack();
                else s.Before = null;
            _cutFrom = null;
        }
        if (_cutFrom is not null || !cut
            || !fills.Any(f => _slots.TryGetValue(f.Key, out var s) && s.Last is { } last && Math.Abs(last.Hp - f.Value.Hp) > PartyPanelReader.CoveredSame)) return;
        foreach (var s in _slots.Values) s.Keep();
        _cutFrom = at;
        _cutSteps = 0;
    }

    /// <summary>An empty or near empty read right after one with more HP waits for a later panel read: it may be rows off the
    /// bar. C_80.mp4 at the A to B switch: the fast read on A's old rows caught a sliver of B's red (HP 0.02, not empty) and
    /// showed HP 0 for one read; the layout change gives no dimming, no away and no channel change to tell it by.</summary>
    static bool Believed(Slot s, BarFill read, long at, int reads)
    {
        if (!IsLow(read) || s.Last is not { } last || IsLow(last)) { s.EmptyFrom = null; return true; }
        if (s.EmptyFrom is null) (s.EmptyFrom, s.EmptyReads) = (at, reads);
        else s.EmptyReads = Math.Max(s.EmptyReads, reads);
        return s.EmptyFrom + s.EmptyReads <= at;
    }

    const double ToTheEnd = 0.02;
    /// <summary>Real red HP at or above this share of the whole bar (with no lock) confirms the bar is full HP again.</summary>
    const double FullHp = 0.95;

    /// <summary>The game draws a shield over the bar's end (user, 2026-11-28): with the white to the end (or the lock) the HP
    /// under it is hidden, anywhere from the red shown to full. The read then keeps the HP last seen whole, never below the red
    /// nor past the cap; the shield stays as read, drawn over the end (the parts may then add past 1, Empty 0). With no HP seen
    /// before, it is taken as the cap (user, 2026-12-06): the short red alone turned the bar 노랑 / 빨강 on a member who wasn't low.
    /// Not after a death: a member revived under a shield really is low, so the visible red is the HP until the bar is seen whole
    /// again (user, 2026-12-13). While locked (user, 2026-12-16), the lock stays even on non-covered frames without grey until the
    /// bar is checked again to be full HP.</summary>
    static BarFill Uncovered(Slot s, BarFill read)
    {
        if (!Covered(read))
        {
            (s.SeenHp, s.Died) = (read.Hp, false);
            if (!s.Locked || read.Lock > 0 && read.Shield <= Nothing) return read;
            double heldLock = Math.Min(Math.Max(s.LockShare, read.Lock), Math.Max(0, 1 - read.Hp));
            double empty = Math.Max(0, 1 - heldLock - read.Hp - read.Shield);
            return read with { Empty = empty, Lock = heldLock };
        }
        // Grey, then a shield over it (세르카 2관, user 2026-12-16): the grey is hidden or partly covered, not gone, so the cap never shrinks.
        double lockShare = s.Locked ? Math.Max(s.LockShare, read.Lock) : read.Lock;
        double hp = Math.Min(1 - lockShare, Math.Max(read.Hp, s.SeenHp ?? (s.Died ? 0 : 1)));
        return read with { Hp = hp, Empty = 0, Lock = lockShare };
    }

    /// <summary>The shield runs to the bar's end (or the lock's start): the HP's end and the end of the bar are hidden.</summary>
    static bool Covered(BarFill read) => read.Shield > Nothing && read.Empty <= ToTheEnd;

    static bool IsFullHp(BarFill read) => read.Lock <= 0 && read.Hp >= FullHp;

    static bool IsEmpty(BarFill f) => f.Hp <= Nothing && f.Shield <= Nothing;

    /// <summary>Under the 서포터 창's lowest step (5 %) with no shield: a member near death, or a read off the bar.</summary>
    static bool IsLow(BarFill f) => f.Hp <= Low && f.Shield <= Nothing;

    const double Low = 0.05;

    /// <summary>A lock stays until the bar is checked again to be full HP (user, 2026-12-16): shields covering part or all of the
    /// grey, or missed grey reads on a non-full bar, never drop or shrink the lock.</summary>
    static void Observe(Slot s, BarFill read)
    {
        if (read.Lock > 0) (s.LockSeen, s.LockMissed) = (s.LockSeen + 1, 0);
        else if (IsFullHp(read)) (s.LockSeen, s.LockMissed) = (0, s.LockMissed + 1);
        else
        {
            s.LockMissed = 0;
            if (!s.Locked && !Covered(read)) s.LockSeen = 0;
        }
        if (s.LockSeen >= LockReads) s.Locked = true;
        if (read.Lock > 0 && s.Locked) s.LockShare = read.Shield > Nothing ? Math.Max(s.LockShare, read.Lock) : read.Lock;
        if (s.LockMissed >= UnlockReads) (s.Locked, s.LockShare) = (false, 0);
        s.EmptySeen = IsEmpty(read) ? s.EmptySeen + 1 : 0;
    }

    /// <summary>The stay ended or the read was switched off.</summary>
    public void Reset()
    {
        _slots.Clear();
        _cutFrom = null;
    }

    /// <summary>The flash's phase: full red in the first half of each second, the real bar in the second (0.5 s each).</summary>
    public static bool FlashRed(TimeSpan at) => (long)Math.Floor(at.TotalSeconds * 2) % 2 == 0;
}

/// <summary>How long the support window's fast read keeps going on a panel gone stale (user, 2026-11-30). One 1/s panel read
/// missing while the panel shows (an effect over a bar, a check failing for a frame: 19 of 1,801 frames on cut-0-18m, none
/// past 1 s) dimmed the bars at once; the bars have not moved, so their rows are read on for this long. A hidden HUD or
/// loading (HUD not known as visible) stops it at once.</summary>
public static class SupportHpGrace
{
    public static readonly TimeSpan For = TimeSpan.FromSeconds(2);

    /// <summary>Whether to read the rows of a panel that is <paramref name="stale"/> (since <paramref name="staleSince"/>)
    /// as if fresh: only with the HUD visible and within <see cref="For"/>.</summary>
    public static bool ReadsOn(bool stale, bool? hudVisible, TimeSpan? staleSince, TimeSpan now) =>
        hudVisible == true && (!stale || staleSince is { } s && now >= s && now - s <= For);
}
