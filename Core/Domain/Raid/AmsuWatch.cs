using GaugeOverlay.Core.Cooldown;
using GaugeOverlay.Core.Vision;

namespace GaugeOverlay.Core.Domain;

/// <summary>How the boss row reads at the current layout: the icons' scale, the "N초" scale, the debuff slots in the strip, and
/// whether the time is read at all (<see cref="Amsu.Timed"/>), and the row's line in the strip (<see cref="Geometry.BossDebuffStrip"/>:
/// HUD and resolution place it, user 2026-11-03).</summary>
public sealed record AmsuLayout(double Scale, double TextScale, BossSlots Slots, bool Timed, int Line)
{
    public static AmsuLayout Of(Viewport vp, Fit fit, int bossSize, int? shown = null, int count = Geometry.MaxIconsAny) =>
        new(Geometry.BossScale(vp, fit, bossSize), Geometry.BuffScale(vp, bossSize), Geometry.BossSlotsIn(vp, fit, bossSize, shown, count), Amsu.Timed(vp, bossSize),
            Geometry.BossDebuffLine);

    /// <summary>대난투's row (<see cref="Geometry.DaenantuDebuffStrip"/>): centred under the gimmick's fill bar at the 100% size.</summary>
    public static AmsuLayout Daenantu(Viewport vp, Fit fit) =>
        new(Geometry.BossScale(vp, Geometry.DaenantuFit(fit), Geometry.DaenantuBossSize), Geometry.BuffScale(vp, Geometry.DaenantuBossSize), Geometry.DaenantuSlotsIn(vp, fit),
            Amsu.Timed(vp, Geometry.DaenantuBossSize), Geometry.BossDebuffLine);
}

/// <summary>The 암수 read loop (amsu.design.md) as the engine runs it on its captures and the dev sweep on a video, on the cadence
/// both debuff rows share (<see cref="RowCadence"/>): a frame pass 5/s walks the row's placed line (<see cref="AmsuLayout.Line"/>); its
/// bombs are identified again 2/s (with the boss's HP text), or at once when the filled count changed or a timer went unread,
/// else kept and moved with their slots; their "N초" is read on each frame pass, and 10/s between them under 2 s. Then the
/// countdown (<see cref="Amsu.Step"/>). Holds the loop's state; captures nothing.</summary>
public sealed class AmsuWatch
{
    IReadOnlyList<BombAt> _found = [];   // the bombs' icons at the last pass: the timer reads look there
    bool _full, _seen;                   // at the last pass: the row full (a bomb missing may be behind "+N"), and on screen
    int _filled;                         // the filled slots at the last pass
    bool _unread;                        // a timed bomb's "N초" unread on the last frame pass: identify again
    Dictionary<Bomb, double> _seconds = [];   // each bomb's last "N초" read: under 2 s, the timer pass reads it
    AmsuRow? _last;                      // the last row read: the window redraws only when it changes
    AmsuLayout? _layout;                 // the layout the line was placed at
    TimeSpan _framesAt = TimeSpan.MinValue, _timersAt = TimeSpan.MinValue;
    TimeSpan? _foundSince;               // since when bombs have been found without a break (AmsuPace's lock)
    IconCache<(Bomb Kind, int Dx)?> _gate = AmsuReader.Gate();   // a slot matched only when it shows an icon not matched lately
    Image? _sized;                       // the strip at reference size, reused each pass (Frames)

    /// <summary>Every slot matched again (강화 읽기 switched: the strip is prepared differently).</summary>
    public void ResetGate() => _gate.Reset();

    /// <summary>How many slot matches the gate let through (tests).</summary>
    internal int Matches => _gate.Identifies;

    /// <summary>How many times a pass resampled the strip to reference size (tests: one per pass, bombs and 낙인 together).</summary>
    internal int Resizes { get; private set; }

    /// <summary>Bombs are matched (암수 on). Off with <see cref="Brand"/> on: the row is only walked for the 낙인, with no boss HP text.</summary>
    public bool Bombs { get; set; } = true;

    /// <summary>낙인's bar when it is on: it reads from this watch's strip, snap and walk (phase 4: one capture for both).</summary>
    public BrandWatch? Brand { get; set; }

    // A 낙인 asks for more than the 0.5 s identification passes only under 2 s left (replays br1, br2: 5/s passes for it cost 2.5×).
    bool BrandUp(TimeSpan now) => Brand?.Fast(now) == true;

    /// <summary>설정's 암수 인식 (AmsuPace): reads a second, 5 on the shared cadence, fewer reads less while nothing is near.</summary>
    public int Reads { get; set; } = AmsuPace.DefaultReads;

    /// <summary>설정's 폭탄 찾기 (AmsuPace): looks a second while no bomb is found.</summary>
    public int Searches { get; set; } = AmsuPace.DefaultSearches;

    public AmsuState State { get; private set; } = AmsuState.None;

    /// <summary>When the bombs were last identified (matched against the templates).</summary>
    internal TimeSpan ClassifiedAt { get; private set; } = TimeSpan.MinValue;

    /// <summary>The debuffs in the row at the last pass, bombs or not (읽는 자리's boss debuff box turns ✓ on any).</summary>
    public int Filled => _filled;

    /// <summary>The last row read (the dev sweep's log).</summary>
    public AmsuRow? LastRow => _last;

    /// <summary>The line walked (strip px): the placed one, snapped once to the frames (<see cref="Geometry.BossLineSnap"/>); null
    /// before the first frame pass.</summary>
    public int? Line => _layout is { } l ? l.Line + _snap : null;
    int _snap;          // px the placed line moved to sit on the frames
    bool _snapped;      // the snap is done for this layout

    /// <summary>An identification due whatever the walk finds: by time, or a timed bomb's "N초" unread (the boss's HP text with it).</summary>
    bool IdentifyDue(TimeSpan now, TimeSpan classifyEvery) => _unread || RowCadence.Elapsed(now, ClassifiedAt, classifyEvery);

    /// <summary>The cadence at <paramref name="now"/> (AmsuPace): the 읽기 빈도, the bombs found and the countdown's least time left.</summary>
    (TimeSpan Frames, TimeSpan Classify) Pace(TimeSpan now, bool timed)
    {
        double? left = State.Up.Count == 0 ? null : State.Up.Values.Min(b => (b.EndsAt - now).TotalSeconds);
        // Unseen at the last frame pass on a row that showed and had room (behind "+N" or in a cutscene it is rightly unseen).
        bool missed = _framesAt != TimeSpan.MinValue && _seen && !_full && State.Up.Values.Any(b => b.LastSeen < _framesAt);
        bool pending = State.Up.Values.Any(b => b.Pending is not null);   // a timer jump waiting for its second read
        return AmsuPace.Of(Reads, timed, _found.Count + (BrandUp(now) ? 1 : 0), left, _foundSince is { } f ? now - f : TimeSpan.Zero, missed, pending, Searches);
    }

    /// <summary>The pass due at <paramref name="now"/>, and whether it reads the boss's HP text (a frame pass due to identify).</summary>
    public (RowPass Pass, bool BossText) Due(TimeSpan now, bool timed)
    {
        bool fast = timed && (_found.Any(Fast) || Brand?.Fast(now) == true);
        var (frames, classify) = Pace(now, timed);
        var pass = RowCadence.Due(_framesAt, _timersAt, fast, now, frames);
        // No line to walk yet, or no bomb in the row: the next identification finds a new one (within 0.5 s at 높음: user,
        // 2026-11-01; 1 s at 낮음).
        if (pass == RowPass.Frames && (Line is null || _found.Count == 0 && !BrandUp(now)) && !IdentifyDue(now, classify)) pass = RowPass.None;
        return (pass, Bombs && pass == RowPass.Frames && IdentifyDue(now, classify));
    }

    /// <summary>One <paramref name="pass"/> at <paramref name="t"/> with the boss's max HP (null: unread or not read this pass).
    /// Returns the countdown's changes and whether the window needs a redraw.</summary>
    public (IReadOnlyList<AmsuEdge> Edges, bool Changed) Read(AmsuLayout layout, RowPass pass, long? boss, Image? strip, TimeSpan t)
    {
        AmsuRow? row = pass switch
        {
            RowPass.Frames when strip is not null => Frames(layout, boss, strip, t),
            RowPass.Timers when strip is not null && layout.Timed => Timers(layout, strip, t),
            _ => null,
        };
        var was = State;
        State = Amsu.Step(State, row, boss, t, iconsOnly: !layout.Timed);
        bool read = row is not null && !(_last?.Bombs.SequenceEqual(row.Bombs) ?? row.Bombs.Count == 0);
        if (row is not null) _last = row;
        return (Amsu.Edges(was, State, t), read || was.BossMaxHp != State.BossMaxHp || was.Up.Count != State.Up.Count);
    }

    AmsuRow? Frames(AmsuLayout layout, long? boss, Image strip, TimeSpan t)
    {
        var (_, classify) = Pace(t, layout.Timed);
        bool bossRead = Bombs && IdentifyDue(t, classify);
        (_framesAt, _timersAt) = (t, t);
        if (layout != _layout) (_layout, _snap, _snapped, _gate) = (layout, 0, false, AmsuReader.Gate());   // another HUD, size or resolution: placed again
        // The strip at reference size, once for the pass: the walk and the identification both use it.
        // Into the watch's own buffer: nothing read from it keeps the image past this pass. At scale 1 the strip itself comes
        // back (the capture's buffer): never kept as ours.
        Image? sized = null;
        Image Sized()
        {
            if (sized is not null) return sized;
            sized = DebuffReader.ToReference(strip, layout.Scale, _sized);
            Resizes++;
            if (sized != strip) _sized = sized;
            return sized;
        }
        // The placed line, snapped once to the boss's debuff frames (an empty row snaps nothing: the placed line until one with debuffs does).
        void Snap()
        {
            if (!_snapped && AmsuReader.SnapIn(Sized(), layout.Scale, layout.Slots, layout.Line, Geometry.BossLineSnap) is { } snapped)
                (_snap, _snapped) = (snapped - layout.Line, true);
        }
        if (!Bombs)   // 낙인 alone: walk the row and look for it; no bombs matched, no HP text asked
        {
            Snap();
            var only = AmsuReader.WalkIn(Sized(), layout.Scale, layout.Slots, layout.Line + _snap);
            (_full, _seen, _filled, ClassifiedAt) = (only.Full, only.Seen, only.Filled.Count, t);
            Brand?.ReadWalk(layout, Sized(), strip, only, layout.Line + _snap, t);
            return new AmsuRow([], _full, _seen);
        }
        // Identifying due by time or an unread timer: no walk first (the match walks the row itself).
        var walk = !bossRead && Line is { } y ? AmsuReader.WalkIn(Sized(), layout.Scale, layout.Slots, y) : null;
        bool identify = walk is null || RowCadence.Identify(_filled, walk.Filled.Count, ClassifiedAt, _unread, t, classify);
        // A boss read starts an identification; between boss reads a walked row goes on. Untimed, a bomb already up keeps it going
        // while a popup hides the HP text (review 2026-11-01); timed, the countdown runs on through it (a cutscene hides the
        // bar, the bomb doesn't end).
        bool allowed = boss is not null || !bossRead && walk is not null || State.Up.Count > 0 && !layout.Timed;
        // Due but the HP text unread: the bombs found go on along the line, as between identifications (replay 14: an
        // unread "N초" asked for one every pass, each dropped the bombs, and they went unseen until a missed match ended one).
        if (identify && !allowed && _found.Count > 0 && Line is { } kept)
            (walk, identify) = (AmsuReader.WalkIn(Sized(), layout.Scale, layout.Slots, kept), false);
        // The 낙인 reads the walk of this pass (made here when the identification took the pass: it walks the row itself).
        void StepBrand()
        {
            if (Brand is null) return;
            int line = layout.Line + _snap;
            Brand.ReadWalk(layout, Sized(), strip, walk ?? AmsuReader.WalkIn(Sized(), layout.Scale, layout.Slots, line), line, t);
        }
        if (identify)
        {
            Snap();   // then read there alone
            if (!allowed)
            {
                (_found, _unread) = ([], false);
                StepBrand();   // the 낙인 needs no HP text
                return null;
            }
            var find = AmsuReader.LocateIn(Sized(), layout.Scale, layout.Slots, layout.Line + _snap, _gate);
            (_found, _full, _seen, _filled, ClassifiedAt) = (find.Bombs, find.Full, find.Seen, find.Filled, t);
        }
        else if (walk is not null)   // the same row (no identification means a walk): the bombs kept, each moved to its slot's box (gone with its slot)
        {
            _found = [.. _found.Select(b => walk.Filled.FirstOrDefault(f => f.Slot == b.Slot) is { } f ? b with { Icon = f.Icon } : null)
                .OfType<BombAt>()];
            (_full, _seen, _filled) = (walk.Full, walk.Seen, walk.Filled.Count);
        }
        StepBrand();
        _foundSince = _found.Count == 0 ? null : _foundSince ?? t;
        var row = Read(strip, layout, _found, _ => true);
        _unread = layout.Timed && row.Bombs.Any(b => b.Seconds is null);
        _seconds = [];
        foreach (var b in row.Bombs.Where(b => b.Seconds is not null)) _seconds.TryAdd(b.Kind, b.Seconds!.Value);   // a kind read twice: the first
        return row;
    }

    AmsuRow Timers(AmsuLayout layout, Image strip, TimeSpan t)
    {
        _timersAt = t;
        Brand?.Timer(layout, strip, t);
        var row = Read(strip, layout, _found, Fast);   // the others unread this pass
        foreach (var b in row.Bombs.Where(b => b.Seconds is not null)) _seconds[b.Kind] = b.Seconds!.Value;
        return row;
    }

    bool Fast(BombAt b) => _seconds.TryGetValue(b.Kind, out double s) && RowCadence.Fast(s);

    AmsuRow Read(Image strip, AmsuLayout layout, IReadOnlyList<BombAt> bombs, Func<BombAt, bool> timer) =>
        new([.. bombs.Select(b => new BombRead(b.Kind, layout.Timed && timer(b) ? AmsuReader.ReadSeconds(strip, b, layout.TextScale) : null, b.Slot))],
            _full, _seen);

}
