using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using Windows.Graphics.Imaging;

namespace GaugeOverlay.App.Services;

/// <summary>The ESC 게임 메뉴 (homework.plan.md): who is being played, the 다른 캐릭터 접속 grid's cards and a switch about to
/// happen. The menu never moves and its cards sit on a fixed grid, so what the OCR read once is known by its pixels
/// (<see cref="MenuMemory"/>): the title strip is compared 10/s and, open, the watched area every step; a card seen before gets its
/// tags within a step or two (<see cref="MenuRecalled"/>). The panel's OCR (about 0.4 s, on the thread pool, one at a time, sharing the
/// dungeon panel's engine) runs as <see cref="MenuPace"/> says, to meet new cards and hear who is played. Until the title's pixels are
/// known its OCR is the check, once a second. The title's pixels are saved per screen size (<see cref="MenuTitleStore"/>, not in
/// 테스트 모드), and no title OCR runs while a fight does (<see cref="FightClock.Running"/>): perf-hotspots.plan.md step 2.</summary>
public sealed partial class Engine
{
    static readonly TimeSpan MenuRelearnEvery = TimeSpan.FromSeconds(5);
    static readonly MenuTitleStore MenuTitles = new(Path.GetDirectoryName(SettingsStore.DefaultPath)!);
    const int TitleMissesToClose = 2;
    // The card names are ~13 px tall at 1080p. Measured on goal.png and the video's frames (--read-menu, 2026-11-04): 3× with the
    // contrast stretched from 60 and inverted reads the portrait, the header and the waiting text right on every frame; 2×, or
    // no stretch, misreads them; a floor of 100 loses the cards. The small card names stay unreliable at any setting.
    const double MenuUpscale = 3;
    const int ContrastFloor = 60;
    readonly MenuMemory _menuMemory = new();
    readonly MenuPace _menuPace = new();
    readonly MenuRoster _menuRoster = new();   // the grid's cards by row (menu-read-cost.plan.md 2)
    volatile int _menuTop;   // the grid's top row by its scroll thumb (MenuScroll); the menu opens at the top; Unknown: lost mid-open
    const int Unknown = -1;
    bool _menuThumbSeen;   // this open showed a thumb: a lost one now is unreadable, not a grid that fits (engine thread)
    int _menuGen;   // a new open or screen size: a read still running for the one before teaches the roster nothing
    static readonly MenuRoster NoRoster = new();   // the row isn't known: plan and show by pixels only
    Viewport _menuVp;
    TimeSpan _lastMenuTitle = TimeSpan.MinValue, _lastMenuProbe = TimeSpan.MinValue;
    volatile bool _menuOpen;   // the pool's read may close it while the title isn't known yet
    volatile bool _menuGridSeen;   // this open has actually shown the 다른 캐릭터 접속 grid (pixels or OCR): roster fallback waits for it
    long _menuNamedTicks;   // engine-clock ticks of the last menu read that named the character played (감지 중), 0 = never
    byte[]? _menuCells;
    string? _menuKey;
    int _menuBusy, _titleOcrSeen, _titleMisses, _menuLearned;
    (IReadOnlyList<MenuCard> Cards, MenuCard? Playing) _menuHeld = ([], null);

    /// <summary>A read of the open menu (or <see cref="MenuRead.Closed"/> once it is gone), with the viewport the reference positions map
    /// to (Geometry.MenuArea). On a pool thread, or the engine's for Closed.</summary>
    public event Action<MenuRead, Viewport, TimeSpan>? MenuSeen;

    /// <summary>The cards known by their pixels, as the grid changed, for the tags only: no names to vote on. On the engine thread.</summary>
    public event Action<MenuRead, Viewport, TimeSpan>? MenuRecalled;

    /// <summary>How many characters the grid holds (the API's 원정대 on the played server, else 숙제's list, hidden ones too; null: not
    /// known): a scroll thumb that disagrees is no top row (MenuScroll.TopRow). Read on the engine thread; not in 테스트 모드.</summary>
    public Func<(int Count, bool Exact)?> MenuCharacters { get; set; } = () => null;
    (int, int)? _menuMismatch;   // the thumb positions and count last logged as disagreeing, this open (engine thread)

    /// <summary>What to capture: the title strip when due; open, the watched area, and the panel and the waiting corner when a read is due.</summary>
    (PixelRect? Title, PixelRect? Panel, PixelRect? Waiting, PixelRect? Watch) MenuRects(in StepView v)
    {
        var now = v.Due;
        if (Ocr.Value is null || _vp.Width <= 0) return (null, null, null, null);
        if (_vp != _menuVp)   // another screen size: other pixels
        {
            if (_menuOpen) MenuSeen?.Invoke(MenuRead.Closed, _vp, now);   // the tags go and the name votes start over
            (_menuVp, _menuOpen, _menuGridSeen) = (_vp, false, false);
            _menuMemory.Clear();
            _menuRoster.Clear();
            Interlocked.Increment(ref _menuGen);
            var word = Geometry.MenuArea(_vp, MenuSlots.RefTitleWord);
            if (!_testMode && MenuTitles.Load(_vp.Width, _vp.Height, word.Width * word.Height) is { } saved) _menuMemory.LearnTitle(saved);
        }
        if (Interlocked.Exchange(ref _titleOcrSeen, 0) == 1 && !_menuOpen) OpenMenu(now);
        var titleRect = MenuSlots.TitleArea(v, _menuMemory.TitleKnown, _menuOpen, _lastMenuTitle);
        if (!_menuOpen || MenuSlots.OpenAreas(v.Vp) is not { } open) return (titleRect, null, null, null);
        bool read = Volatile.Read(ref _menuBusy) == 0 && _menuPace.Due(now);
        return (titleRect, read ? open.Panel : null, read ? open.Waiting : null, open.Watch);
    }

    void OpenMenu(TimeSpan now)
    {
        (_menuOpen, _menuGridSeen, _menuCells, _menuKey, _titleMisses, _menuHeld, _menuTop, _menuThumbSeen) = (true, false, null, null, 0, ([], null), 0, false);
        _menuMismatch = null;
        _menuRoster.Opened();
        int gen = Interlocked.Increment(ref _menuGen);
        _menuPace.Open(now);
        Trace.WriteLine($"[menu] opened (gen={gen}, titleKnown={_menuMemory.TitleKnown})");
    }

    /// <summary>The title strip: its pixels once known (open or closed at once, no OCR; every <see cref="MenuRelearnEvery"/> while closed
    /// its OCR too, should the game's look have changed), else its OCR.</summary>
    void StepMenuTitle(Image img, TimeSpan t)
    {
        _lastMenuTitle = t;
        bool fighting = FightClock.Running(_meter.Clock, t, _presence.BossUp(t));   // the menu is opened once the 전분 stopped
        if (!_menuMemory.TitleKnown) { if (!fighting) StartMenu(img, null, null, t); return; }
        bool same = _menuMemory.IsTitle(MenuSlots.Grey(img, Geometry.MenuArea(_vp, Geometry.RefMenuTitle), Geometry.MenuArea(_vp, MenuSlots.RefTitleWord)));
        if (same)
        {
            _titleMisses = 0;
            if (!_menuOpen) OpenMenu(t);
        }
        else if (_menuOpen)
        {
            if (++_titleMisses < TitleMissesToClose) return;
            (_menuOpen, _menuGridSeen) = (false, false);
            int gen = Interlocked.Increment(ref _menuGen);
            Trace.WriteLine($"[menu] closed (gen={gen})");
            MenuSeen?.Invoke(MenuRead.Closed, _vp, t);
        }
        else if (!fighting && Elapsed(t, _lastMenuProbe, MenuRelearnEvery)) StartMenu(img, null, null, t);
    }

    /// <summary>Keeps the title's pixels, and saves them for this screen size (pool thread; not in 테스트 모드: a video's
    /// title isn't the game's on this PC).</summary>
    void LearnTitle(byte[] title, Viewport vp)
    {
        _menuMemory.LearnTitle(title);
        if (_testMode) return;
        try { MenuTitles.Save(vp.Width, vp.Height, title); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[menu] title not saved: {ex.Message}"); }
    }

    /// <summary>The watched area: when it changed, a read is called for and the cards it knows go out at once. The only source of the
    /// tags: a read takes 0.4 s and sometimes finds no cards at all (homework_minor.mp4), so it teaches this and never replaces them.</summary>
    void StepMenuWatch(Image img, TimeSpan t)
    {
        if (!_menuOpen) return;   // the title closed it this step: the fading menu's strips can still match, and nothing would clear those tags
        var cells = MenuSlots.Cells(img, _vp.Height / Geometry.ReferenceHeight);
        bool learned = Interlocked.Exchange(ref _menuLearned, 0) == 1;   // a read taught new cards: look again, though nothing moved
        if (_menuCells is { } was && !learned)
        {
            if (!MenuSlots.Moved(was, cells)) return;
            _menuPace.Changed(t);
        }
        _menuCells = cells;
        var area = Geometry.MenuArea(_vp, MenuSlots.RefWatch);
        int top = _menuTop = TopRow(img, area);
        var strips = MenuSlots.Strips(img, area, _vp);
        var byPixel = new List<(int Slot, MenuCard Card, bool Playing)>();
        for (int i = 0; i < strips.Length; i++)   // what the pixels know is checked for the roster too
            if (_menuMemory.Recall(strips[i]) is { } known) byPixel.Add((i, known.Card, known.Playing));
        if (byPixel.Count > 0) _menuGridSeen = true;
        bool rosterOk = top != Unknown && _menuGridSeen && _menuRoster.Agrees(top, byPixel);
        if (rosterOk)
            foreach (var (slot, card, isPlaying) in byPixel)
                _menuRoster.Learn(top, slot, MenuSlots.Placed(card, slot), isPlaying);
        // Wait until this open actually shows the character grid (pixels or OCR) and the scroll thumb agrees with the pixel-matched
        // cards before falling back to the cached roster (prevents reopen flash and mid-scroll card duplication).
        _menuHeld = MenuSlots.Steady(_menuHeld, rosterOk ? MenuSlots.Recalled(_menuMemory, strips, _menuRoster, top) : MenuSlots.Recalled(_menuMemory, strips));
        var (cards, playing) = _menuHeld;
        string key = string.Join('|', cards.Select(c => $"{c.Name}@{c.X},{c.Y}")) + (playing is { } p ? $"+{p.X},{p.Y}" : "");
        if (key == _menuKey && !learned) return;
        _menuKey = key;
        Trace.WriteLine($"[menu] recalled (gen={Volatile.Read(ref _menuGen)}, gridSeen={_menuGridSeen}, top={top}, cards={cards.Count}, playing={playing is not null})");
        MenuRecalled?.Invoke(new MenuRead(true, null, null, cards, false, null, playing), _vp, t);
    }

    /// <summary>Starts the OCR of what was captured (copies: the capture buffers are reused next step).</summary>
    void StartMenu(Image? title, Image? panel, Image? waiting, TimeSpan t)
    {
        if (Interlocked.CompareExchange(ref _menuBusy, 1, 0) != 0) return;
        if (panel is not null) _menuPace.Read(t);
        else _lastMenuProbe = t;
        int top = Unknown, gen = Volatile.Read(ref _menuGen);
        IReadOnlyList<int> slots = [];
        if (panel is not null)   // only the slots neither blank nor known (menu-read-cost.plan.md 3)
        {
            var panelArea = Geometry.MenuArea(_vp, Geometry.RefMenuPanel);
            top = TopRow(panel, panelArea);   // from the frame the OCR reads, not the last watch step's
            var roster = top == Unknown ? NoRoster : _menuRoster;
            var states = MenuSlots.States(_menuMemory, roster, Math.Max(0, top), MenuSlots.Strips(panel, panelArea, _vp));
            slots = MenuReadPlan.Slots(states, i => top != Unknown && _menuRoster.Checked(top, i));
        }
        var (a, b, c, vp) = (title?.Copy(), panel?.Copy(), waiting?.Copy(), _vp);
        _ = Task.Run(() => ReadMenu(a, b, c, vp, t, slots, top, gen));
    }

    async Task ReadMenu(Image? title, Image? panel, Image? waiting, Viewport vp, TimeSpan t, IReadOnlyList<int> slots, int top, int gen)
    {
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            if (title is not null)
            {
                if (GameMenu.IsTitle((await RecognizeWords(title)).Select(l => string.Join(' ', l.Select(w => w.Text)))))
                    Interlocked.Exchange(ref _titleOcrSeen, 1);   // the panel is read from the next step
                return;
            }
            if (panel is null || waiting is null) return;
            var area = Geometry.MenuArea(vp, Geometry.RefMenuPanel);
            var lines = await ReadStacked(panel, area, vp, MenuSlots.ReadGroups(!_menuMemory.TitleKnown, slots));
            var waits = (await RecognizeWords(waiting)).Select(l => string.Join(' ', l.Select(w => w.Text))).ToList();
            var read = GameMenu.Parse(lines, waits);
            if (read.Waiting) Trace.WriteLine($"[menu] waiting: {read.Picked} picked (playing {read.Current})");
            if (GameMenu.IsTitle(lines.Select(l => string.Join(' ', l.Select(w => w.Text)))))
                LearnTitle(MenuSlots.Grey(panel, area, Geometry.MenuArea(vp, MenuSlots.RefTitleWord)), vp);   // the same frame's pixels
            if (!read.Open)
            {
                if (_menuMemory.TitleKnown) return;   // the title's pixels decide once known: this read just missed the words
                _menuOpen = false;
                MenuSeen?.Invoke(read, vp, t);
                return;
            }
            if (!_menuOpen || gen != Volatile.Read(ref _menuGen))
            {
                Trace.WriteLine($"[menu] dropped stale OCR (gen={gen}, now={Volatile.Read(ref _menuGen)}, open={_menuOpen})");
                return;
            }
            if (read.Cards.Count > 0 || read.PlayingCard is not null) _menuGridSeen = true;
            var strips = MenuSlots.Strips(panel, area, vp);
            MenuSlots.Learn(_menuMemory, read, strips);
            Interlocked.Exchange(ref _menuLearned, 1);
            // Only for the open it was planned in and a grid that hasn't scrolled since (the reviewer, 2026-12-08: a read mid-scroll).
            bool rows = top != Unknown && gen == Volatile.Read(ref _menuGen) && _menuTop == top;
            if (rows) LearnRoster(read, slots, top);
            var merged = MenuSlots.WithRecalled(read, _menuMemory, strips, [.. slots], rows && _menuGridSeen ? _menuRoster : null, Math.Max(0, top)) with { PortraitInk = MenuSlots.PortraitInk(panel, area, vp), Screen = (vp.Width, vp.Height) };
            if (merged.Current is not null) Interlocked.Exchange(ref _menuNamedTicks, Math.Max(1, t.Ticks));
            if (_menuOpen && gen == Volatile.Read(ref _menuGen)) MenuSeen?.Invoke(merged, vp, t);   // not one that closed or reopened while it was read
        }
        catch (Exception ex)
        {
            var e = ex.GetBaseException();
            Trace.WriteLine($"[menu] OCR failed: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");
        }
        finally { _menuBusy = 0; Perf.Add("게임 메뉴 (Windows OCR)", Stopwatch.GetTimestamp() - t0); }
    }

    /// <summary>The OCR of only <paramref name="groups"/>, stacked in one picture (MenuCrops), as lines of words in 1080p reference pixels.</summary>
    static async Task<List<IReadOnlyList<MenuWord>>> ReadStacked(Image panel, PixelRect area, Viewport vp, IReadOnlyList<IReadOnlyList<PixelRect>> groups)
    {
        var (picture, bands) = MenuCrops.Stack(panel, area, vp, groups);
        return [.. (await RecognizeWords(picture))
            .Select(l => (IReadOnlyList<MenuWord>)[.. l.Select(w => MenuCrops.ToRef(bands, vp, w.Text, w.X, w.Y, w.W, w.H,
                MenuInk.Gold(picture, w.X, w.Y, w.W, w.H))).OfType<MenuWord>()])   // the portrait's level gold, its name white
            .Where(l => l.Count > 0)];
    }

    /// <summary>The grid's top row by the scroll thumb in <paramref name="img"/> (which holds <paramref name="area"/>): no thumb before
    /// any this open is a grid that fits (row 0) unless the count says it scrolls; no thumb after one, or one whose positions disagree
    /// with <see cref="MenuCharacters"/>, is <see cref="Unknown"/>, never row 0 (MenuScroll.TopRow).</summary>
    int TopRow(Image img, PixelRect area)
    {
        var thumb = MenuScroll.Thumb(MenuScroll.Column(img, area, _vp));
        var count = _testMode ? null : MenuCharacters();   // a video's 원정대 isn't this PC's
        int? top = MenuScroll.TopRow(thumb, _menuThumbSeen, count?.Count, count?.Exact ?? true);
        _menuThumbSeen |= thumb is not null;
        if (thumb is not null && top is null && count is { } c && _menuMismatch != (thumb.Positions, c.Count))
        {
            _menuMismatch = (thumb.Positions, c.Count);
            Trace.WriteLine($"[menu] scroll: {thumb.Positions} positions, {c.Count} characters ({(c.Exact ? "API" : "숙제")}) want {MenuScroll.Positions(c.Count)}: rows read by pixels");
        }
        return top ?? Unknown;
    }

    /// <summary>What the read found on each slot it saw goes to the roster at <paramref name="top"/>; a slot it saw empty drops its guess.</summary>
    void LearnRoster(MenuRead read, IReadOnlyList<int> slots, int top)
    {
        foreach (int slot in slots)
            if (read.Cards.FirstOrDefault(c => MenuSlots.SlotOf(c) == slot) is { } card) _menuRoster.Learn(top, slot, card, playing: false);
            else if (read.PlayingCard is { } p && MenuSlots.SlotOf(p) == slot) _menuRoster.Learn(top, slot, p, playing: true);
            else _menuRoster.Forget(top, slot);
    }

    /// <summary>Grey, contrast stretched from <see cref="ContrastFloor"/>, inverted: the menu's light text dark on light.</summary>
    static Image Contrasted(Image img)
    {
        var px = img.Bgra;   // in place: the caller's own scratch picture (OcrScratch), never a shared one
        for (int i = 0; i < px.Length; i += 4)
        {
            int lum = (px[i] * 29 + px[i + 1] * 150 + px[i + 2] * 77) >> 8;
            byte v = (byte)(255 - Math.Clamp((lum - ContrastFloor) * 255 / (255 - ContrastFloor), 0, 255));
            (px[i], px[i + 1], px[i + 2]) = (v, v, v);
        }
        return img;
    }

    /// <summary>Dev (--read-menu): a whole-screen picture's panel and waiting corner, cut and read as the loop reads them.</summary>
    internal static async Task<(MenuRead Read, IReadOnlyList<string> Lines)> ReadPicture(Image screen)
    {
        var vp = new Viewport(0, 0, screen.Width, screen.Height);
        double s = vp.Height / Geometry.ReferenceHeight;
        var area = Geometry.MenuArea(vp, Geometry.RefMenuPanel);
        var panel = ImageOps.Crop(screen, area);
        var lines = await ReadStacked(panel, area, vp, MenuSlots.ReadGroups(true, Enumerable.Range(0, MenuSlots.Columns * MenuSlots.Rows)));   // a first open: every slot
        var waits = (await RecognizeWords(ImageOps.Crop(screen, Geometry.MenuWaiting(vp)))).Select(l => string.Join(' ', l.Select(w => w.Text))).ToList();
        var title = (await RecognizeWords(ImageOps.Crop(screen, Geometry.MenuArea(vp, Geometry.RefMenuTitle)))).Select(l => string.Join(' ', l.Select(w => w.Text)));
        var shown = lines.Select(l => string.Join(' ', l.Select(w => $"{w.Text}{(w.Gold ? "(gold)" : "")}@{w.X:0},{w.Y:0}"))).Append($"waiting: {string.Join(" | ", waits)}")
            .Append($"title strip: {string.Join(" | ", title)} → {(GameMenu.IsTitle(title) ? "open" : "closed")}");
        var ink = MenuSlots.PortraitInk(panel, Geometry.MenuArea(vp, Geometry.RefMenuPanel), vp);
        return (GameMenu.Parse(lines, waits) with { PortraitInk = ink, Screen = (vp.Width, vp.Height) }, [.. shown, $"portrait ink: {ink.Count(b => b != 0)} px"]);
    }

    /// <summary>The OCR's lines as words with their boxes, in the image's own pixels (read at <see cref="MenuUpscale"/>).</summary>
    static async Task<IReadOnlyList<IReadOnlyList<MenuWord>>> RecognizeWords(Image img)
    {
        var big = Contrasted(OcrScratch.Upscale(img, MenuUpscale));
        using var bmp = SoftwareBitmap.CreateCopyFromBuffer(big.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Premultiplied);
        OcrScratch.Return(big);   // CreateCopyFromBuffer copied it
        await OcrGate.WaitAsync();
        Perf.Count("OCR 게임 메뉴");
        try
        {
            var result = await Ocr.Value!.RecognizeAsync(bmp);
            return [.. result.Lines.Select(l => (IReadOnlyList<MenuWord>)[.. l.Words.Select(w => new MenuWord(w.Text,
                w.BoundingRect.X / MenuUpscale, w.BoundingRect.Y / MenuUpscale, w.BoundingRect.Width / MenuUpscale, w.BoundingRect.Height / MenuUpscale))])];
        }
        catch
        {
            RenewOcrUnderGate();   // the next recognition makes a fresh engine
            throw;
        }
        finally { OcrGate.Release(); }
    }
}
