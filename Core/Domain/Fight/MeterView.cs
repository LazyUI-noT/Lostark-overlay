namespace GaugeOverlay.Core.Domain;

/// <summary>The assumed outcome of a finished fight shown on the meter once the fight ends.</summary>
public enum MeterOutcome { Cleared, Failed, Unknown }

/// <summary>What the meter window draws: the rows (by MeterMath), 기타 (null: hidden or under the dash rule), the boss figure,
/// the 전분 timer and whether it runs, whether the panel is read at all ("전분 없음" when not), and each row's history.
/// <see cref="BuffCap"/>: the buff rows were cut to 공증 and its figure is capped at it (<see cref="BuffLock"/>); null: unlocked.</summary>
public sealed record MeterView(IReadOnlyList<MeterRow> Rows, double? Other, long BossTaken, int? Timer, bool Running, bool PanelFound,
    MeterHistory History, IReadOnlyList<double>? BuffCover = null, bool ShowBuffBars = true,
    IReadOnlyList<IReadOnlyList<(ulong Id, string Name, double Share)>>? BuffSplit = null, string? Dungeon = null,
    IReadOnlyList<double>? BuffParty = null, MeterSkillLine? Skill = null, MeterGhost? Ghost = null, double? BuffCap = null,
    MeterOrder? Order = null)
{
    public bool BuffLocked => BuffCap is not null;

    /// <summary>Each buff's share of the fight time (<see cref="MeterHistory.TimeCovered"/>): a support's rows in 8인 with nobody
    /// sharing (user, 2026-12-13); null otherwise. Never drawn beside a damage or boss HP share.</summary>
    public IReadOnlyList<double>? BuffTime { get; init; }

    /// <summary>낙인 isn't being read now (<see cref="BrandRecord"/>): its row says N/A and draws no bar.</summary>
    public bool BrandUnread { get; init; }

    /// <summary>In a dungeon with no read in this stay yet (<see cref="WindowLinger.Waiting"/>): the body waits, no figures.</summary>
    public bool Waiting { get; init; }
    /// <summary>While <see cref="Waiting"/>: the raid and the class to check before the pull (App fills it).</summary>
    public MeterPrep? Prep { get; init; }

    /// <summary>When the fight has finished (assumed by the recorder), its outcome (클리어 / 실패 / 종료); null while running or waiting.</summary>
    public MeterOutcome? Outcome { get; init; }

    /// <summary>Party members sharing meter figures from a different gate/difficulty/boss (0 when none).</summary>
    public int GateMismatchCount { get; init; }

    /// <summary>True when mismatched peers were excluded (<see cref="MeterSettings.FilterByGate"/>).</summary>
    public bool GateFiltered { get; init; }

    /// <summary>Header warning text when one or more sharing peers are in a different gate; null when none.</summary>
    public string? GateMismatchText => GateMismatchCount > 0 ? GateFiltered ? $"다른 관문 ({GateMismatchCount} 제외)" : $"다른 관문 ({GateMismatchCount})" : null;

    public static MeterOutcome OutcomeOf(bool? cleared) => cleared switch
    {
        true => MeterOutcome.Cleared,
        false => MeterOutcome.Failed,
        _ => MeterOutcome.Unknown,
    };

    public string? OutcomeText => Outcome switch
    {
        MeterOutcome.Cleared => "클리어",
        MeterOutcome.Failed => "실패",
        MeterOutcome.Unknown => "종료",
        _ => null,
    };

    /// <summary>The boss's difficulty (as the dungeon panel or raids.json writes it), drawn on the header's title row after
    /// <see cref="Title"/> in its capsule colour (user, 2026-12-03); null: unknown.</summary>
    public string? BossLevel { get; init; }

    /// <summary><see cref="BossLevel"/> as the header writes it ("[나메]"), as the waiting screen's <see cref="MeterPrep.DifficultyText"/>.</summary>
    public string? LevelText => string.IsNullOrWhiteSpace(BossLevel) ? null : $"[{RaidBadge.Label(BossLevel)}]";

    /// <summary>The boss's gate ("1관문"; null: unknown or a raid of one), after the dungeon's name on the header's title row.</summary>
    public string? BossGate { get; init; }

    /// <summary>My character's in-game name for the header's second row, after the timer (null: not known).</summary>
    public string? Character { get; init; }

    /// <summary>The header's title row without the difficulty: the dungeon's name ("구원의 종탑", else "보스"), then the gate
    /// (user, 2026-12-05: the dungeon, not the boss's name).</summary>
    public string Title => BossGate is { Length: > 0 } gate ? $"{Dungeon ?? "보스"} · {gate}" : Dungeon ?? "보스";

    /// <summary>The header (user, 2026-12-03: two rows, the boss · gate · difficulty on the first, the timer, my character and the
    /// figure on the second): <c>Name</c> the dungeon's (else "보스"), <c>After</c> my share of its damage, else the boss damage.</summary>
    public (string Name, string After)? Header(ulong me, Func<long, string> amount) =>
        Rows.FirstOrDefault(r => r.Id == me)?.Share is { } mine ? (Dungeon ?? "보스", $"내 {mine * 100:0.0}%")
        : BossTaken > 0 ? (Dungeon ?? "보스", amount(BossTaken)) : null;

    /// <summary>The line graph's rows: the dealers and always me (alone, or as a support), me first.</summary>
    public IEnumerable<MeterRow> Lines(ulong me, int max) =>
        Rows.Where(r => r.Role == MeterRole.딜러 || r.Id == me).OrderByDescending(r => r.Id == me).Take(max);

    static readonly TimeSpan TrendOver = TimeSpan.FromSeconds(10);

    /// <summary>Builds the view once a second (spec § C Display). My figures always come from this PC (so I see them with 내
    /// 피해량 보내기 off); everyone else's from the session (<paramref name="me"/>, <paramref name="host"/>: 0 alone). The history
    /// follows my own 전분 record, never a figure from the wire; this second is added to <paramref name="history"/>.
    /// <paramref name="myParty"/>: my 1·2파티 from the roster (the session's samples hold mine only when I send).
    /// <paramref name="align"/>: lines the figures up on one 전분 second (null: as they arrived). <paramref name="buffs"/>: my buff
    /// indicators this second (by BuffKind; empty or null when the buff row isn't read), for 버프 적용률.
    /// <paramref name="smallParty"/>: a 4-man raid, where the boss HP lost is the party's damage: each buff's share of it too
    /// (<see cref="BuffParty"/>). <paramref name="order"/>: 게임 순서 따르기 is on, the rows follow it (null: DPS ranking). <paramref name="gimmick"/>: 대난투 is up, its number in the boss bar's place.</summary>
    public static MeterView Build(MeterStatus mine, MeterRole role, string myName, int classId, IReadOnlyList<MeterSample> session,
        ulong me, ulong host, MeterSettings settings, MeterHistory history, TimeSpan now, int myParty = 1,
        MeterAlign? align = null, IReadOnlyList<BuffState>? buffs = null, bool smallParty = false, bool gimmick = false, MeterOrder? order = null,
        PartyGate? myGate = null)
    {
        if (!settings.Send) session = [];   // only someone who shares sees the others
        int mismatchCount = myGate is { IsUnknown: false } ? session.Count(s => s.Id != me && !PartyGate.Compatible(myGate, s.Gate)) : 0;
        bool gateFiltered = mismatchCount > 0 && settings.FilterByGate;
        if (gateFiltered) session = [.. session.Where(s => s.Id == me || PartyGate.Compatible(myGate, s.Gate))];
        myParty = session.FirstOrDefault(s => s.Id == me)?.Party ?? myParty;
        var local = MeterTracker.Mine(mine, role) is { } l ? l with { Id = me, Name = myName, ClassId = classId, Party = myParty } : null;
        if (align is not null) (session, local) = align.Align(session, local);   // everyone at one 전분 second
        var samples = session.Where(s => s.Id != me).ToList();
        if (local is not null) samples.Add(local);
        // The boss figure comes from what was shared (mine is in it only when I send), so every PC divides by the same number;
        // my local figure stands in only when nobody shares.
        long boss = MeterMath.BossFigure(session.Count > 0 ? session : samples, host == 0 ? me : host);
        // The history is on the 전분 timer's seconds, as the game's own graph: a stopped timer (a phase change, the end) adds
        // nothing, so the graph stops with it and goes on without a gap.
        var fightAt = TimeSpan.FromSeconds(mine.Clock.Timer ?? 0);
        var rows = MeterMath.Rows(samples, me, host == 0 ? me : host, settings.Scope, history.SharesAt(fightAt - TrendOver), boss);
        // The panel lost (a cutscene, the inventory over it): the last figures and the graph stay, marked by PanelFound.
        if (mine.Panel is null && history.LastRows is { Count: > 0 } last) rows = last;
        else if (mine.Clock.Timer is not null && !mine.Clock.Frozen) history.Add(fightAt, mine.Clock.Fight, rows);
        // Left out of 버프 적용률 (LeftOut): the boss bar unread (read before, and not 대난투, whose number stands in for it),
        // or my skill bar tinted. A support's own dead time stays in (user, 2026-11-11).
        bool barUnread = !gimmick && mine.HpAt > TimeSpan.Zero && now - mine.HpAt > FightRecorder.HpFresh;
        bool tinted = role != MeterRole.서포터 && mine.Tinted(now);
        if (mine.Panel is { } p)
            history.Cover(mine.Clock.Fight, p.Damage, buffs, now, [.. samples.Where(s => s.Id != me && s.Role == MeterRole.딜러)], BossDamage.Taken(mine.Boss), barUnread, tinted,
                mine.Clock.Timer is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
                mine.Boss is { Last: { } hp, Max: { } max } ? (hp - mine.Boss.LastShield, max) : null);
        else if (barUnread) history.BarHidden();
        // A dealer sees the buffs' part of their own damage; a support (whose 조력 피해량 is the dealers' damage) sees each buff
        // split between the dealers, never itself.
        var split = role == MeterRole.서포터 ? history.Split(me, myName, iDeal: false) : null;
        // A support's own figure is 조력 피해량, so its "mine" is no share: in a 4-man raid it sees the party's alone.
        var party = smallParty ? history.PartyCovered : null;
        bool support = role == MeterRole.서포터;
        // Nobody to split between and the boss HP is two parties' work (8인): how long each buff was on.
        var time = support && split is null && !smallParty ? history.TimeCovered : null;
        return new(order?.Arrange(rows, me) ?? rows, settings.Other ? MeterMath.Other(rows, boss) : null, boss, mine.Panel?.Timer, !mine.Clock.Frozen,
            mine.PanelFound, history, support ? null : history.Covered, ShowBuffBars: !support || split is not null || party is not null || time is not null,
            BuffSplit: split, BuffParty: party, Order: order)
        {
            BuffTime = time,
            GateMismatchCount = mismatchCount,
            GateFiltered = gateFiltered,
        };
    }
}
