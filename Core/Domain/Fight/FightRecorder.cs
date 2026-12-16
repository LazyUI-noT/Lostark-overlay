namespace GaugeOverlay.Core.Domain;

/// <summary>Builds the record of the fight the meter follows (spec § D). <see cref="ObserveMine"/> turns my snapshots into events:
/// a slot going ready → cooldown is a cast, my 아덴 피증 / 초각스 피증 turning on or off is a buff window (the party's figures
/// come with <see cref="Step"/>; their casts are not recorded).
/// Event times are on the fight clock: the 전분 timer plus the capture clock since it last moved. They are held until
/// <see cref="Step"/> sees the timer move past them, and dropped if it stops first. Once a second, while the timer runs,
/// <see cref="Step"/> adds everyone's figures and the boss. A fight starts only while <see cref="InRaid"/> (not a guardian
/// raid), and ends: on a kill (the timer stops on a dead boss), when a new 전분 record
/// starts (a restart), when the timer hasn't moved for <see cref="PauseLimit"/> (stopped by a wipe, or hidden by a cutscene or
/// the inventory: a shorter pause resumes the same record), at the size cap, or on <see cref="Finish"/>. Mutable; one thread
/// (the UI's).</summary>
public sealed class FightRecorder(int maxEntries = FightRecorder.MaxEntries)
{
    public const int MaxEntries = 200_000;
    public static readonly TimeSpan EndAfterFrozen = TimeSpan.FromSeconds(120);   // PauseLimit's default
    /// <summary>A kill when the boss's max is unknown: a finishing skill takes 100~300억 in one hit, so the last read before
    /// the bar goes may show that much (user, 2026-11-03).</summary>
    public const long ClearUnder = 50_000_000_000;
    /// <summary>The kill line: <see cref="KillShare"/> of the boss's max, uncapped (user, 2026-11-11). The last read lags the
    /// kill (0.1~1.2% left on the user's 33 clears). A wipe under it is 클리어 until the same boss comes again (<see cref="FightVerdict"/>).</summary>
    const double KillShare = 0.05;
    /// <summary>A boss this low is dead: a timer stopped on it ends the record at once (a phase change stops it too, on a
    /// phase bar that may be low but not this low).</summary>
    const long DeadUnder = 10_000;
    /// <summary>A timer stopped with the boss under the kill line ends the record after this, not the full pause, so it is saved
    /// before a character switch (user, 2026-11-11).</summary>
    static readonly TimeSpan KilledWait = TimeSpan.FromSeconds(5);

    /// <summary>The boss's last HP read is a kill (also 숙제's fallback, <see cref="HomeworkWatch"/>).</summary>
    public static bool Killed(long hp, long? max) => hp < (max is > 0 and var m ? (long)(m * KillShare) : ClearUnder);

    /// <summary>A fight is under way: it will be saved, so it decides 숙제 even with the panel closed since (<see cref="Homework.SourceOf"/>).</summary>
    public bool Recording => _started;

    /// <summary>The fight <see cref="Step"/> just returned ended because a new 전분 record started (a retry or the next gate):
    /// its result is then settled by the next record's boss (<see cref="FightVerdict"/>).</summary>
    public bool Restarted { get; private set; }
    /// <summary>A boss HP read this recent counts as the bar still shown (the boss probe reads it 2/s).</summary>
    public static readonly TimeSpan HpFresh = TimeSpan.FromSeconds(1.5);
    /// <summary>Fight seconds the timer runs on with no boss bar before the end that make it a clear, at any HP it last showed
    /// (a read missed now and then is not). A wipe keeps the bar up and read (종막's 공략에 실패하였습니다, user 2026-11-03);
    /// 구원의 종탑 (2026-11-03): 9 s at 9.8% (1관문's gimmick kill), 4 s at 0.4% (2관문).</summary>
    public const double BarGoneFor = 3;

    /// <summary>A fight may start: any dungeon but a guardian raid (set by the app each second).</summary>
    public bool InRaid { get; set; } = true;
    /// <summary>How long the timer may stay stopped or hidden before the fight ends (설정 → 전투 기록).</summary>
    public TimeSpan PauseLimit { get; set; } = EndAfterFrozen;
    static readonly IReadOnlyList<BuffKind> Windows = BuffLock.MeterKinds(locked: false);

    /// <summary>암흑수류탄 is read (its switch): only then are the bombs recorded, as one window "a bomb is up" with the bomb shown.</summary>
    public bool AmsuOn { get; set; }
    /// <summary>The 그림자 gimmick (대난투) is up (Snapshot.Daenantu, whatever its display switch): its start and end are recorded on the fight's clock.</summary>
    public bool ShadowOn { get; set; }
    bool _shadowLogged;
    double _shadowLastOn;
    /// <summary>대난투 unseen this long has ended, at the last second it was seen: a few unread numbers are no end.</summary>
    public const double ShadowEndAfter = 5;

    public string Me { get; set; } = "";
    public int MyClass { get; set; }
    public string? MySubclass { get; set; }

    /// <summary>The party panel's last read (null: off or none) and the awakening lock's support class (null: none yet), set
    /// each second by the app; with <see cref="Classes"/> they fill the fight's party slots (<see cref="PartyMates"/>).</summary>
    public PartyPanel? Panel { get; set; }
    public int? SupportClass { get; set; }
    public IReadOnlyList<Data.ClassInfo> Classes { get; set; } = [];
    IReadOnlyList<RecordMate?> _mates = PartyMates.Of(null);

    SlotPhase[]? _slots;   // my slots as last seen
    readonly bool[] _buffs = new bool[Enum.GetValues<BuffKind>().Length];   // as last seen
    readonly bool[] _committed = new bool[Enum.GetValues<BuffKind>().Length];   // as the record has them
    readonly double[] _lastBuffT = NoEvents();   // each window's last event in the record
    double _lastBombT = -1;
    static double[] NoEvents() => [.. Enumerable.Repeat(-1.0, Enum.GetValues<BuffKind>().Length)];
    int? _bomb, _bombCommitted;   // the bomb shown (Vision.Bomb), as last seen and as the record has it
    readonly List<(TimeSpan At, RecordEvent Event)> _pending = [];
    FightClockState _clock = FightClockState.None;
    bool _started, _stopped;
    List<RecordPlace> _places = [];
    string? _placeLast;
    /// <summary>The place name the label shows now (null: none read), set each second by the app (Engine.Place): each change in a
    /// running fight is kept in the record with its fight second, the first entry being the place it started in.</summary>
    public string? PlaceName { get; set; }
    readonly CutsceneWatch _cuts = new();
    readonly BarChange _bars = new();
    RecordProof? _proof;   // this part's 서포터 확인 (SupportProof), saved with it unsigned
    DateTime _startedAt;
    string? _gate;
    double? _hpSeen;   // the fight second the boss bar was last read
    List<RecordEvent> _events = [];
    List<RecordSample> _samples = [];
    List<RecordBoss> _boss = [];
    List<double> _phases = [];
    Dictionary<string, RecordMember> _members = [];
    // Stretches left out of 버프 적용률 (LeftOut): the boss bar unread, or my skill bar tinted and 5 s after. Saved in the
    // file's Assumed list (FightRecord.Assumed).
    readonly LeftOut _left = new();
    double? _leftFrom;
    List<RecordSpan> _leftOut = [];

    /// <summary>The engine reads 낙인 now, set by the app before each <see cref="Step"/> and <see cref="ObserveMine"/>: a fight
    /// is saved as read (<see cref="FightRecord.BrandRead"/>) only if it was on from its first second to its last.</summary>
    public bool BrandRead { get; set; }
    bool _brandMissed;

    /// <summary>I play a support: my own dead time stays in 버프 적용률, so the tint leaves nothing out (user, 2026-11-11).</summary>
    public bool Support { get; set; }

    /// <summary>The fight second from <paramref name="before"/> on: left out or not; a stretch runs from its first left-out
    /// second's start to the start of the first one counted again.</summary>
    void Leave(bool left, double before)
    {
        if (left) _leftFrom ??= before;
        else if (_leftFrom is { } from) { _leftOut.Add(new(from, before)); _leftFrom = null; }
    }

    /// <summary>Once a second while recording, before <see cref="Step"/>: the HUD vote, a loading screen, the 초각기 표시 banner (null: not read) and the boss's
    /// max HP feed the fight's cutscenes (<see cref="CutsceneWatch"/>). Only a fight under way keeps any.</summary>
    public void Cutscene(bool? hud, bool loading, bool? banner, long? bossMax, TimeSpan now)
    {
        bool newBar = _bars.Read(bossMax, now);
        if (!_started) return;
        double? t = _clock.Timer is { } timer && now - _clock.MovedAt < FightClock.FrozenAfter ? Math.Round(timer + Math.Max(0, (now - _clock.MovedAt).TotalSeconds), 1) : null;
        _cuts.Step(hud, loading, banner, newBar, t, now);
    }

    /// <summary>My own snapshot: casts and buff windows in my lane (<see cref="Me"/>).</summary>
    public void ObserveMine(Snapshot snap, TimeSpan now)
    {
        Casts(snap, now);
        Bombs(snap, now);   // before the buffs' guard: with every buff bar hidden the snapshot has no buffs, but the bombs still count
        if (_started && !_stopped && !BrandRead) _brandMissed = true;   // switched between two timer moves
        // Empty: the row isn't read at all (every read of it is off, Engine._buffsOn; a hidden HUD or a cutscene keeps the full
        // list), so nothing is up: a window left open would run to the fight's end and into the later ones.
        foreach (var kind in Windows)
        {
            bool on = (int)kind < snap.Buffs.Length && snap.Buffs[(int)kind].Active;
            if (on != _buffs[(int)kind]) Hold(now, Me, on ? RecordEventKind.버프시작 : RecordEventKind.버프끝, (int)kind);
            _buffs[(int)kind] = on;
        }
    }

    void Bombs(Snapshot snap, TimeSpan now)
    {
        int? bomb = AmsuOn && snap.Amsu is { } a && Amsu.View(a, now).Shown is { } shown ? (int)shown : null;
        if (bomb == _bomb) return;
        if (_bomb is { } was) Hold(now, Me, RecordEventKind.암수끝, was);
        if (bomb is { } b) Hold(now, Me, RecordEventKind.암수시작, b);
        _bomb = bomb;
    }

    static bool IsBuff(RecordEventKind k) => k is RecordEventKind.버프시작 or RecordEventKind.버프끝;
    static bool IsBomb(RecordEventKind k) => k is RecordEventKind.암수시작 or RecordEventKind.암수끝;

    void Casts(Snapshot snap, TimeSpan now)
    {
        var phases = snap.Slots.Select(s => s.Phase).ToArray();
        if (_slots is { } was && was.Length == phases.Length)
            for (int i = 0; i < phases.Length; i++)
                if (CastLog.IsCast(was[i], phases[i]))
                    Hold(now, Me, RecordEventKind.사용, i);
        _slots = phases;
    }

    void Hold(TimeSpan now, string name, RecordEventKind kind, int what)
    {
        // Not while stopped, and not once the timer has gone unread for a stop's length (the panel covered): the event's
        // second would be a guess.
        if (!_started || _stopped || _clock.Timer is not { } t || now - _clock.MovedAt >= FightClock.FrozenAfter) return;
        double into = Math.Clamp((now - _clock.MovedAt).TotalSeconds, 0, 0.99);
        _pending.Add((now, new RecordEvent(Math.Round(t + into, 2), name, kind, what)));
    }

    /// <summary>How long after the engine's last read the same status may still be stepped again.</summary>
    public static readonly TimeSpan ReadFresh = TimeSpan.FromSeconds(2);

    /// <summary>Whether the last status may be stepped again with a later time (the app's 1 s timer): only while the engine
    /// is reading the screen and finds nothing changed (the HUD and 전분 gone). With another app in front or the game
    /// minimised it reads nothing, and the fight waits for the game to come back: one record, not two. Back from there,
    /// not before <see cref="ReadFresh"/> of reading again (<paramref name="readingSince"/>): the status from before holds a
    /// timer that last moved before the gap, and stepping it before a new one is published would end the fight.</summary>
    public static bool MayStepAgain(TimeSpan now, TimeSpan readAt, TimeSpan readingSince) =>
        readAt > TimeSpan.Zero && now - readAt <= ReadFresh && now - readingSince >= ReadFresh;

    /// <summary>When the engine's current stretch of reading began, after a read at <paramref name="now"/>: a new stretch
    /// when the last read is too old for <see cref="MayStepAgain"/>.</summary>
    public static TimeSpan ReadingSince(TimeSpan now, TimeSpan lastRead, TimeSpan since) =>
        lastRead > TimeSpan.Zero && now - lastRead <= ReadFresh ? since : now;

    /// <summary>The meter's second. Returns the fight that just ended, if one did.</summary>
    public FightRecord? Step(MeterStatus status, IReadOnlyList<MeterSample> samples, IReadOnlyList<RecordMember> members, long bossTaken,
        string? gate, TimeSpan now, DateTime wall)
    {
        var c = status.Clock;
        var was = _clock;
        _clock = c;
        FightRecord? done = null;
        if (c.Fight != was.Fight)   // a new 전분 record: wait for its timer to move
        {
            done = Finish();
            _diedIn = null;
            Restarted = done is not null;
            return done;
        }
        if (c.Timer is not { } t || was.Timer is not { } before) return null;
        if (t < before) Rewind(t);   // the same record's clock corrected back (FightClock.RestartSlack): what came after was misread
        if (t > before)
        {
            if (!_started && !InRaid) return null;
            if (_stopped && _started) _phases.Add(before);   // a stop before the fight (the preparation) is no phase
            if (!_started) _brandMissed = false;
            if (!_started) (_started, _startedAt, _gate, _startedOn, _rejoined, _diedIn, Part) = (true, wall, gate, now, _diedIn == c.Fight, null, Part + 1);
            _brandMissed |= !BrandRead;
            _stopped = false;
            _dead = false;
            _tintMoves = status.Tinted(now) ? _tintMoves + 1 : 0;   // the bar tinted over several timer moves: a death, not what a clear's stop brings
            if (ShadowOn)
            {
                if (!_shadowLogged) _events.Add(new RecordEvent(before, Me, RecordEventKind.대난투입장, 0));
                (_shadowLogged, _shadowLastOn) = (true, before);
            }
            else if (_shadowLogged && before - _shadowLastOn >= ShadowEndAfter)
            {
                _events.Add(new RecordEvent(_shadowLastOn, Me, RecordEventKind.대난투종료, 0));
                _shadowLogged = false;
            }
            foreach (var (_, e) in _pending.Where(p => p.At < c.MovedAt)) Commit(e);
            _pending.RemoveAll(p => p.At < c.MovedAt);
            // A buff window is a state: a change no event carries (made while nothing was held: stopped, not started, or the
            // timer hidden by a cutscene or the inventory) goes at the last second known; changes still waiting for their
            // second count as made.
            // It goes after the window's last event (committed or still waiting): an edge dropped by Hold a moment after one
            // that was held (the timer read late) is otherwise put before it, and the sorted window reads the wrong way.
            var expected = (bool[])_committed.Clone();
            var last = (double[])_lastBuffT.Clone();
            foreach (var (_, e) in _pending.Where(p => IsBuff(p.Event.Kind)))
                (expected[e.What], last[e.What]) = (e.Kind == RecordEventKind.버프시작, Math.Max(last[e.What], e.T));
            foreach (var kind in Windows.Where(k => _buffs[(int)k] != expected[(int)k]))
                Commit(new RecordEvent(After(before, last[(int)kind]), Me, _buffs[(int)kind] ? RecordEventKind.버프시작 : RecordEventKind.버프끝, (int)kind));
            int? bombExpected = _bombCommitted;
            double lastBomb = _lastBombT;
            foreach (var (_, e) in _pending.Where(p => IsBomb(p.Event.Kind)))
                (bombExpected, lastBomb) = (e.Kind == RecordEventKind.암수시작 ? e.What : null, Math.Max(lastBomb, e.T));
            if (_bomb != bombExpected)   // the bomb window too is a state
            {
                double at = After(before, lastBomb);
                if (bombExpected is { } ended) Commit(new RecordEvent(at, Me, RecordEventKind.암수끝, ended));
                if (_bomb is { } started) Commit(new RecordEvent(Math.Round(at + (bombExpected is null ? 0 : CatchUpStep), 2), Me, RecordEventKind.암수시작, started));
            }
            _gate ??= gate;
            if (PlaceName is { } place && place != _placeLast) { _places.Add(new RecordPlace(before, place)); _placeLast = place; }
            foreach (var m in members) _members[m.Name] = m;
            _mates = PartyMates.Merge(_mates, PartyMates.Read(Panel, SupportClass, Classes));
            foreach (var s in samples)
            {
                _members[s.Name] = new RecordMember(s.Name, s.ClassId, s.Role, s.Party);
                _samples.Add(new RecordSample(t, s.Name, s.Damage, s.Dps));
            }
            _boss.Add(new RecordBoss(t, bossTaken, status.Boss.Last, status.Boss.Max, status.Boss.LastShield > 0 ? status.Boss.LastShield : null));
            // 대난투 shows no boss HP, only the damage dealt (user, 2026-11-08): its seconds, a few unread ones too (until
            // ShadowEndAfter ends it), are no bar gone, so a fight ending in it isn't the bar-gone clear.
            bool shown = now - status.HpAt <= HpFresh || _shadowLogged;
            // BossOut too: the HP lost behind an unread bar comes in one jump on the seconds after it, which the saved boss
            // line would count (Timeline.PartyBuffShare) where the live meter doesn't.
            // ponytail: those seconds of my own damage go out with it, which the live meter keeps; a second span list if it shows.
            Leave(_left.Step(!shown, !Support && status.Tinted(now), now) || _left.BossOut || _rejoined, before);
            _rejoined = false;
            if (shown) _hpSeen = t;
            return _events.Count + _samples.Count >= maxEntries ? Finish() : null;
        }
        // The timer hidden or stopped with the bar: the second it next moves on was dealt across it, so is left out too.
        if (_started && now - status.HpAt > HpFresh && !_shadowLogged) _left.Hide();
        if (c.Frozen && !_stopped) { _stopped = true; _pending.Clear(); }
        if (_started && c.Frozen && status.Boss.Last < DeadUnder) return Finish();   // cleared: the timer stops on the kill
        bool killed = status.Boss is { Last: { } hp, Max: > 0 } && Killed(hp, status.Boss.Max);
        // The death save: my skill bar tinted when last seen, in this fight, and the HUD gone since (dead-disabled.plan.md).
        // Not once the timer was seen stopped: a clear tints the bar too, and the loading screen after it is no death.
        // Held once seen while the timer stands (a fail's return untints the bar before the 5 s ran, v3_1막_fail at 1920x1080);
        // the timer moving again (a revive, the fight going on) drops it.
        if (status.Died(now) && status.TintAt >= _startedOn) _dead = true;
        // A timer read as stopped (Frozen) is no death by itself: a clear stops it too. It is one when the tint began while the
        // timer still ran (the death's seconds before it stops; v3_1막_fail, whose fail screen keeps the timer on screen).
        bool died = _dead && (!c.Frozen || _tintMoves >= TintMovesForDeath);
        var wait = (killed || died) && KilledWait < PauseLimit ? KilledWait : PauseLimit;
        if (!_started || now - c.MovedAt < wait) return null;
        var fight = End(died);
        if (died) _diedIn = c.Fight;
        return fight;
    }

    // The 전분 record a death save cut: going on, its first second (from the cut's end to the timer's next move, dead and
    // unread) is left out, so the joined file (FightRegions.Rejoined) counts nothing dealt meanwhile.
    int? _diedIn;
    bool _rejoined;
    bool _dead;   // a death seen since the timer last moved (Step's death save)
    int _tintMoves;   // timer moves in a row with the bar tinted: the death began well before the timer stopped
    const int TintMovesForDeath = 2;   // v3_1막_fail: 3 (tint at 98 s, timer 50, 51, 52); one is a clear's stop lagging the tint
    TimeSpan _startedOn;   // the capture clock at the fight's start: a tint from before it (a town's bar) is no death

    /// <summary>The clock went back within the same record: the seconds after <paramref name="t"/> were read on a wrong timer
    /// (a misread digit that held, a replay that jumped back), so their samples, events and phases go.</summary>
    void Rewind(int t)
    {
        _samples.RemoveAll(s => s.T > t);
        _boss.RemoveAll(b => b.T > t);
        _events.RemoveAll(e => e.T > t);
        _phases.RemoveAll(p => p > t);
        _places.RemoveAll(p => p.T > t);
        _cuts.Rewind(t);
        _placeLast = _places.Count > 0 ? _places[^1].Name : null;
        // The buff and bomb windows as the kept events leave them, so a change after the cut is stamped from there.
        Array.Clear(_committed);
        Array.Fill(_lastBuffT, -1);
        (_lastBombT, _bombCommitted) = (-1, null);
        foreach (var e in _events) Note(e);
        _shadowLastOn = Math.Min(_shadowLastOn, t);
        _shadowLogged = _events.LastOrDefault(e => e.Kind is RecordEventKind.대난투입장 or RecordEventKind.대난투종료)?.Kind == RecordEventKind.대난투입장;
        (_dead, _tintMoves) = (false, 0);
        _leftOut = [.. _leftOut.Where(s => s.From < t).Select(s => s with { To = Math.Min(s.To, t) })];
        if (_leftFrom > t) _leftFrom = t;
        if (_hpSeen > t) _hpSeen = t;
        _pending.Clear();
    }

    void Commit(RecordEvent e)
    {
        _events.Add(e);
        Note(e);
    }

    /// <summary>Keeps the windows' state as the record has them (<see cref="Commit"/>, <see cref="Rewind"/>).</summary>
    void Note(RecordEvent e)
    {
        if (IsBuff(e.Kind)) (_committed[e.What], _lastBuffT[e.What]) = (e.Kind == RecordEventKind.버프시작, Math.Max(_lastBuffT[e.What], e.T));
        else if (IsBomb(e.Kind)) (_bombCommitted, _lastBombT) = (e.Kind == RecordEventKind.암수시작 ? e.What : null, Math.Max(_lastBombT, e.T));
    }

    /// <summary>How far after a window's last event a caught-up change goes, so it sorts after it.</summary>
    const double CatchUpStep = 0.01;

    /// <summary>A caught-up change's second: the last one known, or just after the window's last event when that is later.</summary>
    static double After(double before, double last) => last >= before ? Math.Round(last + CatchUpStep, 2) : before;

    /// <summary>Ends the fight being recorded (the meter turned off, the app closing); null when none was running. Events not
    /// yet confirmed by the timer are dropped.</summary>
    public FightRecord? Finish() => End(died: false);

    /// <summary>The fight part being recorded was proven a support's (SupportProof): saved with it, unsigned (App signs). Ignored
    /// while no fight is recorded, and for another <paramref name="part"/> than the one recorded (<see cref="Part"/>).</summary>
    public void Prove(RecordProof proof, int part) { if (_started && part == Part) _proof ??= proof; }

    /// <summary>Counts the fight parts started: a 서포터 확인 belongs to one (SupportProof starts over with each).</summary>
    public int Part { get; private set; }

    /// <param name="died">A death save: 실패 unless the boss was last read under the kill line (the bar gone is no clear here:
    /// it goes with the HUD).</param>
    FightRecord? End(bool died)
    {
        Restarted = false;
        _dead = false;
        _tintMoves = 0;
        _pending.Clear();
        _stopped = false;
        if (!_started) return null;
        _started = false;
        Array.Clear(_committed);
        Array.Fill(_lastBuffT, -1);
        _lastBombT = -1;
        // Gone before the debounce ran out (the kill right after it): it ended when last seen, not at the fight's end.
        if (_shadowLogged && !ShadowOn) _events.Add(new RecordEvent(_shadowLastOn, Me, RecordEventKind.대난투종료, 0));
        _shadowLogged = false;
        _bombCommitted = null;
        double end = _boss.Count > 0 ? _boss[^1].T : 0;
        // The bar goes when the boss dies, so its last read is rarely 0 (구원의 종탑 1관문: 1124억 left, a gimmick kill); a bar
        // gone for BarGoneFor while the timer still ran is a clear too.
        // Ended on ??? (종막 2-3): nothing to judge by, so 클리어 until the same raid starts again (FightVerdict, user 2026-11-04).
        bool? cleared = FightRegions.EndedHidden(_boss) ? true : _boss.LastOrDefault(b => b.Current is not null) is { Current: { } hp } last
            ? Killed(hp, last.Max) || !died && _hpSeen is { } seen && end - seen >= BarGoneFor : died ? false : null;
        if (_leftFrom is { } open && end > open) _leftOut.Add(new(open, end));   // still left out at the end
        var cutscenes = _cuts.Finish(killed: cleared == true);
        _cuts.Clear();
        _bars.Clear();
        var r = new FightRecord(_startedAt, _gate, end, _phases, Me, MyClass, MySubclass,
            [.. _members.Values], _samples, _boss, _events, Cleared: cleared, AmsuOn: AmsuOn, Assumed: _leftOut.Count > 0 ? _leftOut : null,
            Mates: _mates.Any(m => m is not null) ? _mates : null, Proof: _proof,
            Places: _places.Count > 0 ? _places : null, Cutscenes: cutscenes.Count > 0 ? cutscenes : null, BrandRead: !_brandMissed);
        _proof = null;
        (_events, _samples, _boss, _phases, _members, _gate, _hpSeen, _leftOut, _leftFrom) = ([], [], [], [], [], null, null, [], null);
        (_places, _placeLast) = ([], null);
        _mates = PartyMates.Of(null);
        _left.Clear();
        return r;
    }
}
