using System.Diagnostics;
using System.IO;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.Services;

/// <summary>Who is played when the portrait's name can't be read (name-ask.plan.md, user 2026-12-08): after three unread reads of
/// the same name (<see cref="NameAsk"/>), 설정 → 원정대 · 타임라인 asks; the answer is a certain read and is kept by the name's ink
/// (<see cref="PortraitNames"/>, per screen size), so the next menu needs no OCR and asks nothing. On the UI thread.</summary>
public sealed partial class HomeworkService
{
    NameAsk _ask = NameAsk.None;
    (int Width, int Height)? _askScreen;
    readonly Dictionary<(int, int), PortraitNames> _portraitNames = [];
    readonly List<byte[]> _told = [];   // inks the notice was shown for this session
    (byte[] Ink, string Name)? _byInk;   // the ink and name the character played was known by (다시 고르기); null once the OCR reads it
    int? _askLevel;   // the portrait's item level at the question: the nearest levels come first
    DateTime? _askSince;   // the first unread read of the ink asked about: a stranger's fights since then are the answer's
    readonly HashSet<(int, int)> _namesUnread = [];   // sizes whose file couldn't be read: not saved over this session

    /// <summary>The question started (UI thread): one notice per unread name a session.</summary>
    public event Action? AskRaised;

    /// <summary>The characters to offer while asking, or null when nothing is asked.</summary>
    public IReadOnlyList<HomeworkCharacter>? AskChoices =>
        _ask.Asking ? NameAsk.Choices(settings.Homework.Characters, _playing.Class, _askLevel) : null;

    /// <summary>The character played was known by the name's ink the user gave it, not by reading it (shows 다시 고르기).</summary>
    public bool KnownByInk => _byInk is { } k && k.Name == _watch.Current;

    PortraitNames NamesFor((int Width, int Height) screen, int length)
    {
        if (_portraitNames.TryGetValue(screen, out var names)) return names;
        var saved = portraits?.Load(screen.Width, screen.Height, length);
        if (portraits is not null && saved is null)
        {
            _namesUnread.Add(screen);
            Trace.WriteLine($"[character] portrait names for {screen.Width}x{screen.Height} can't be read: kept for this session only");
        }
        return _portraitNames[screen] = new PortraitNames(saved ?? []);
    }

    /// <summary>The listed name the user gave this read's ink, unless the class played says it is someone else; then
    /// <paramref name="held"/>: the class may still be the last character's after a switch, so the read counts toward no question.</summary>
    string? Remembered(MenuRead read, out bool held)
    {
        held = false;
        if (read.PortraitInk is not { } ink || read.Screen is not { } screen || !PortraitNames.HasName(ink)) return null;
        if (NamesFor(screen, ink.Length).Recall(ink) is not { } name || settings.Homework.Find(name) is not { } c) return null;
        if (_playing.Class is { } cls && c.ClassName is { } own && own != cls) { held = true; return null; }
        (_byInk, _askScreen) = ((ink, name), screen);
        return name;
    }

    /// <summary>Steps the question with this read; true when it starts asking (<see cref="RaiseAsk"/> once the read is done).
    /// <paramref name="named"/>: the portrait named a listed character. A character known otherwise (a class guess, a stale one
    /// after a switch the menu didn't show) doesn't stop it (review 2026-12-08).</summary>
    bool StepAsk(MenuRead read, bool named)
    {
        if (named && !ReferenceEquals(_byInk?.Ink, read.PortraitInk)) _byInk = null;   // read by the OCR this time
        bool was = _ask.Asking;
        var before = _ask.Ink;
        _ask = _ask.Read(read.PortraitInk, named, settings.Homework.Characters.Any(c => !c.FromCard));
        if (_ask.Ink is not null) (_askScreen, _askLevel) = (read.Screen, read.CurrentLevel);
        if (_ask.Ink is not null && !ReferenceEquals(_ask.Ink, before)) _askSince = DateTime.Now;   // a new ink's first miss
        return _ask.Asking && !was;
    }

    void RaiseAsk()
    {
        if (!_ask.Asking || _ask.Ink is not { } ink) return;   // dropped by the read's own change
        Trace.WriteLine("[character] the portrait's name can't be read: 설정 asks");
        Updated?.Invoke();
        if (_told.Any(t => PortraitNames.Same(t, ink))) return;
        _told.Add(ink);
        AskRaised?.Invoke();
    }

    /// <summary>The user picked <paramref name="name"/>: kept for this ink and screen size, and played now.</summary>
    public void Answer(string name)
    {
        if (!_ask.Asking || _ask.Ink is not { } ink || _askScreen is not { } screen || settings.Homework.Find(name) is null) return;
        var names = NamesFor(screen, ink.Length);
        if (names.Learn(ink, name)) Save(screen, names);
        _ask = _ask.Drop();
        var (watch, change) = _watch.Told(name, _askSince);
        _watch = watch;
        _byInk = (ink, name);
        Trace.WriteLine($"[character] the user named the portrait {name}");
        Apply(change);
        Updated?.Invoke();
    }

    /// <summary>나중에: not asked again for this name this session.</summary>
    public void Later()
    {
        _ask = _ask.Dismiss();
        Updated?.Invoke();
    }

    /// <summary>다시 고르기: the name kept for the ink was wrong; forgotten, and asked now.</summary>
    public void Reask()
    {
        if (!KnownByInk || _askScreen is not { } screen) return;
        var ink = _byInk!.Value.Ink;
        var names = NamesFor(screen, ink.Length);
        if (names.Forget(ink)) Save(screen, names);
        _byInk = null;
        _watch = _watch with { Current = null, UnknownSince = DateTime.Now };
        Apply(new CharacterChange(null, null));
        _ask = _ask.Again(ink);   // after Apply, which drops a question with the change
        _askSince = DateTime.Now;
        Updated?.Invoke();
    }

    void Save((int Width, int Height) screen, PortraitNames names)
    {
        if (portraits is null || _namesUnread.Contains(screen)) return;
        try { portraits.Save(screen.Width, screen.Height, names.All); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[character] portrait names not saved: {ex.Message}"); }
    }

    /// <summary>Demo (--name-ask): asks as after three unread reads, with a made ink.</summary>
    internal void AskForDemo(string? knownAs = null)
    {
        var ink = new byte[400];
        for (int i = 0; i < ink.Length; i += 3) ink[i] = 1;
        _askScreen = (1920, 1080);
        if (knownAs is null) { _ask = NameAsk.None.Again(ink); return; }   // no character listed: the question instead
        _watch = _watch with { Current = knownAs };   // --name-ask=known: the 다시 고르기 line
        _byInk = (ink, knownAs);
    }
}
