using System.Collections.Immutable;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Fake snapshot source for --demo and the edit-mode sample. A 30 s script loops: cooldowns of
/// several lengths, a reduction, a reset (333 E → 아덴), a stack skill with a use left, a 3m long cooldown,
/// estimated, unknown, 초각기 표시, a gold frame on E and R from 12 to 18 s, a moving gauge and two peers. From 23 s to 30 s nothing moves, so the render loop can idle.</summary>
public sealed class DemoSnapshots
{
    const double Loop = 30;
    /// <summary>--meter-skill=name: the meter's 스킬 사용 횟수 line ("none": no data).</summary>
    public static MeterSkillLine? MeterSkillShown { get; set; }

    /// <summary>--brand-na: 낙인 not read. The meter's row says N/A, and the newest of the --records fights was read only up to
    /// its phase change (a timeline and, compared with the other fight, a 구간 card with one side N/A).</summary>
    internal static bool BrandNa;

    /// <summary>--meter-waiting: the meter at a dungeon's entrance, before the first hit (support-hp.plan.md item 9).</summary>
    public static bool MeterWaiting { get; set; }
    static readonly SlotId[] Aden = [SlotId.아덴2];

    /// <summary>The demo meter's boss is 세르카 [나이트메어]: the buff lock's cap for it (raids.json).</summary>
    static readonly double? DemoBuffCap = BuffLock.CapFor(RaidData.Find(RaidData.Load(CharacterService.DefaultProfilesDir), "serka-g2"), "나이트메어",
        RaidData.LoadBuffCaps(CharacterService.DefaultProfilesDir));
    readonly TimeSpan _origin = Clock.Now();
    readonly bool _duelist;
    readonly (double Left, bool Seen)? _amsu;   // --amsu: a bomb held at this many seconds
    Snapshot? _last;
    Snapshot[]? _lastPeers;

    /// <param name="duelist">--duelist: the debuff window shows the 결투자 from the start of each loop instead of the lightning.</param>
    public DemoSnapshots(bool duelist = false, (double Left, bool Seen)? amsu = null) => (_duelist, _amsu) = (duelist, amsu);

    /// <summary>암수 on the boss with <paramref name="left"/> s to go at <paramref name="at"/>; <paramref name="seen"/> false: its
    /// icon last seen 5 s ago (pushed out of the row, counting on).</summary>
    public static AmsuState DemoAmsu(TimeSpan at, double left, bool seen) =>
        AmsuState.None with { Up = AmsuState.None.Up.Add(Core.Vision.Bomb.암수, new BombTimer(at + Sec(left), seen ? at : at - Sec(5))) };

    /// <summary>The 캐릭 정보 오버레이 sample (--noncombat, edit mode): a 브레이커 with its 전투력 and 변경점 (a gem, a tripod and an
    /// 아크 그리드 core), its skills with one 트라이포드 changed and one number moved since the last build, costs in mana, 기력 and
    /// 충격 as the API names them.</summary>
    public static readonly NonCombatView DemoNonCombat = new(
    [
        Row("권왕의 진격", [1, 2, 1], "8.6초", "중", "기력 10"),
        Row("연쇄 돌풍", [2, 1, null], "12.0초", "상", "충격 20") with { TripodsChanged = [false, true, false] },
        Row("비뢰격", [1, 1, 2], "15.2초", "중상", "91") with { CooldownMove = new SkillInfoMove(1, "▼1.8") },
        Row("휩쓸기", [3, 2, 1], "6.0초", "하", "기력 10"),
        Row("비상격", [2, 2, 1], "20.0초", "최상", "충격 20"),
        Row("청월난무", [1, 3, 2], "24.0초", "중", "112"),
        Row("섬광 열파", [null, null, null], "300s", "--", "--"),
    ], null, new("캐릭터 (브레이커 · 권왕파천무)", 4031.2, Role.딜러,
    [
        new("전투력 4,012.55 → 4,031.20", 1, Up: true),
        new("질서의 해 17p → 19p · 3번 의4질3공5 → 의4질5공5", 1, Parts: [new("질서의 해", 1), new(" 17p → 19p · 3번 의4질3공5 → 의4", 0), new("질5", 1), new("공5", 0)]),
        new("비뢰격 작 20% → 24%", 1, Up: true),
        new("연쇄 돌풍 트라이포드 2-1-0 → 2-2-0", 0, Tripod: true),
    ], new DateTime(2026, 12, 5, 21, 30, 0)));

    /// <summary>--noncombat=note: the panel with no rows, as without an API key.</summary>
    public static readonly NonCombatView DemoNonCombatNote = new([], "로아 API 키 없음: 설정 → 로아 API에서 키를 넣으세요.");

    static NonCombatRow Row(string name, int?[] tripods, string cd, string stagger, string cost) =>
        new(name, tripods, [false, false, false], cd, SkillInfoMove.None, stagger, SkillInfoMove.None, cost, SkillInfoMove.None);

    /// <summary>True when the script changed since the last call; then returns the new state.</summary>
    public bool TryNext(out Player self, out IReadOnlyList<Player> peers)
    {
        var now = Clock.Now();
        double cycles = Math.Floor((now - _origin).TotalSeconds / Loop);
        var start = _origin + TimeSpan.FromSeconds(cycles * Loop);
        double t = (now - start).TotalSeconds;
        var me = Self(start, t, _duelist);
        if (_amsu is { } a) me = me with { Amsu = DemoAmsu(me.At, a.Left, a.Seen) };
        self = new Player("", me);
        peers = [new("민수", Minsu(start, t), MinsuLook), new("지현가나다라마바사", Jihyun(start, t))];   // 지현 sent none
        bool changed = _last is null || !Same(_last, me) || _lastPeers is null || !_lastPeers.Zip(peers).All(p => Same(p.First, p.Second.Snapshot));
        _last = me;
        _lastPeers = [.. peers.Select(p => p.Snapshot)];
        return changed;
    }

    /// <summary>When set by --demo --meter-mismatch, stamps a gate mismatch warning on the demo meter header.</summary>
    internal static (int Count, bool Filtered) MeterGateMismatch;

    /// <summary>`--compare=recent|best|pick` (shot.ps1): the 비교 choice the meter's label names.</summary>
    internal static CompareMode DemoCompare { get; set; }

    /// <summary>A 공대 of eight sharing (two parties of three dealers and a support), <paramref name="timer"/> seconds into the
    /// record, with the minute and a half before it as history; "나" is id 1.</summary>
    internal static MeterView DemoMeter(int timer, MeterScope scope = MeterScope.공대, bool? gameOrder = null)
    {
        bool ordered = gameOrder ?? false;   // a preview with 게임 순서 따르기 on
        (string Name, int Class, MeterRole Role, int Party, double Share)[] who =
        [
            ("나", 0, MeterRole.딜러, 1, 0.27), ("민수", 0, MeterRole.딜러, 1, 0.22), ("지현", 0, MeterRole.딜러, 1, 0.19), ("하나", 0, MeterRole.서포터, 1, 0.31),
            ("철수", 0, MeterRole.딜러, 2, 0.12), ("영희", 0, MeterRole.딜러, 2, 0.09), ("수진", 0, MeterRole.딜러, 2, 0.06), ("도윤", 0, MeterRole.서포터, 2, 0.14),
        ];
        // In game order: classes (소서리스 22, 블레이드 23, 데빌헌터 14, 바드 19, 리퍼 25, 기공사 10, 홀리나이트 2) and game slots
        // (수진 sent none; 나 is slot 4, so the row order differs from the DPS order).
        int[] classes = [22, 23, 14, 19, 25, 10, 23, 2];
        int?[] slots = [4, 2, 1, 3, 1, 3, null, 2];
        if (ordered) who = [.. who.Select((w, i) => (w.Name, classes[i], w.Role, w.Party, w.Share))];
        const long Boss = 4_200_000_000_000;
        List<MeterSample> At(int t) => [.. who.Select((w, i) =>
        {
            double wobble = 1 + 0.08 * Math.Sin(t / 7.0 + i);
            long damage = (long)(Boss * t / timer * w.Share * wobble);
            return new MeterSample((ulong)i + 1, w.Name, w.Class, w.Role, w.Party, damage, damage / Math.Max(1, t), t, true, 1, Boss * t / timer);
        })];
        var history = new MeterHistory();
        for (int t = Math.Max(1, timer - 90); t < timer; t++)
            history.Add(Sec(t), 1, MeterMath.Rows(At(t), 1, 1, scope, null));
        var rows = MeterMath.Rows(At(timer), 1, 1, scope, history.SharesAt(Sec(timer - 10)));
        history.Add(Sec(timer), 1, rows);
        // 버프 분배 as a support would see it (the dealers only; "나" is a dealer here, so it is only for the look)
        IReadOnlyList<(ulong, string, double)> Split(params double[] s) => [(2, "민수", s[0]), (3, "지현", s[1]), (5, "철수", s[2])];
        var order = ordered ? new MeterOrder(who.Select((w, i) => (Id: (ulong)i + 1, Place: new MeterPlace(w.Party, slots[i]))).ToDictionary(x => x.Id, x => x.Place)) : null;
        if (order is not null) rows = order.Arrange(rows, 1);
        return BuffLock.Apply(new(rows, scope == MeterScope.나 ? null : MeterMath.Other(rows, Boss), Boss, timer, true, true, history, [0.97, 0.80, 0.42, 0.66],
            BuffSplit: [Split(0.42, 0.31, 0.27), Split(0.38, 0.36, 0.26), Split(0.29, 0.51, 0.20), Split(0.45, 0.33, 0.22)], Skill: MeterSkillShown, Order: order,
            Dungeon: "세르카",
            Ghost: new([.. Enumerable.Range(1, timer).Select(t => (Sec(t), (long)(Boss * 0.27 / timer * (0.9 + 0.1 * Math.Sin(t / 5.0)))))], DemoCompare)), Services.BuffUnlock.Locked ? DemoBuffCap : null) with
        {
            BrandUnread = BrandNa,
            BossGate = "1관문",
            BossLevel = "나이트메어",
            Character = "가나다",
            Waiting = MeterWaiting,
            Prep = MeterWaiting ? new("고통의 마녀, 세르카", "바드 · 진실된 용맹 · 가나다?", Guess: true, Difficulty: "나이트메어") : null,
            GateMismatchCount = MeterGateMismatch.Count,
            GateFiltered = MeterGateMismatch.Filtered,
        };   // 비교: an earlier fight, a little behind
    }

    /// <summary>Two 전투 기록 fights for --records: four players, a phase change, my casts and buff windows; the second a
    /// little faster.</summary>
    public static IReadOnlyList<FightRecord> DemoRecords()
    {
        (string Name, int Class, MeterRole Role, double Share)[] who =
            [("나", 0, MeterRole.딜러, 0.34), ("민수", 0, MeterRole.딜러, 0.27), ("지현", 0, MeterRole.딜러, 0.22), ("하나", 0, MeterRole.서포터, 0.30)];
        FightRecord Fight(int minute, double length, double phase, double pace)
        {
            const long Boss = 3_000_000_000_000;
            var samples = new List<RecordSample>();
            var boss = new List<RecordBoss>();
            for (int t = 1; t <= length; t++)
            {
                foreach (var (w, i) in who.Select((w, i) => (w, i)))
                {
                    double wobble = 1 + 0.25 * Math.Sin(t / 9.0 + i) * (t > phase - 8 && t < phase ? 0.2 : 1);
                    long damage = (long)(Boss * pace * t / length * w.Share);
                    samples.Add(new(t, w.Name, damage, (long)(Boss * pace / length * w.Share * wobble)));
                }
                boss.Add(new(t, (long)(Boss * pace * t / length), null, null));
            }
            var events = new List<RecordEvent>();
            foreach (var (cd, i) in new[] { 6.0, 9, 12, 15, 20, 24 }.Select((cd, i) => (cd, i)))   // my skills, each on its cooldown
                for (double t = 1 + i * 0.6; t < length; t += cd + i % 3 * 0.4)
                    if (Math.Abs(t - phase) > 4) events.Add(new(Math.Round(t, 1), "나", RecordEventKind.사용, (int)SlotId.일반1 + i));
            events.Add(new(phase + 20, "나", RecordEventKind.사용, (int)SlotId.각성기));
            for (double t = 4; t < length; t += 18)
            {
                events.Add(new(t, "나", RecordEventKind.버프시작, (int)BuffKind.공증));
                events.Add(new(t + 9, "나", RecordEventKind.버프끝, (int)BuffKind.공증));
            }
            for (double t = 2; t < length; t += 24)   // 낙인, mostly up
            {
                events.Add(new(t, "나", RecordEventKind.버프시작, (int)BuffKind.낙인));
                events.Add(new(Math.Min(t + 19, length), "나", RecordEventKind.버프끝, (int)BuffKind.낙인));
            }
            for (double t = 6; t < length; t += 30)
            {
                events.Add(new(t, "나", RecordEventKind.버프시작, (int)BuffKind.아덴피증));
                events.Add(new(t + 8, "나", RecordEventKind.버프끝, (int)BuffKind.아덴피증));
                events.Add(new(t + 2, "나", RecordEventKind.사용, (int)SlotId.초각스));
                events.Add(new(t + 2.1, "나", RecordEventKind.버프시작, (int)BuffKind.초각스피증));
                events.Add(new(t + 12, "나", RecordEventKind.버프끝, (int)BuffKind.초각스피증));
                events.Add(new(t + 3, "나", RecordEventKind.암수시작, (int)(t % 60 < 30 ? Core.Vision.Bomb.암수 : Core.Vision.Bomb.빛암)));   // a bomb up 3–21 s of each 30
                events.Add(new(t + 21, "나", RecordEventKind.암수끝, (int)(t % 60 < 30 ? Core.Vision.Bomb.암수 : Core.Vision.Bomb.빛암)));
            }
            return new(new DateTime(2026, 10, 30, 21, minute, 0), "3막 · 3관문", length, [phase], "나", 0, null,
                [.. who.Select(w => new RecordMember(w.Name, w.Class, w.Role, 1))], samples, boss, [.. events.OrderBy(e => e.T)], BrandRead: true);
        }
        // The first with the API's item level and 전투력 (lostark-api.plan.md phase 5), the second as an older record without.
        // 파티 자리 (party-mates.plan.md): the first picked · read · locked, the second with no support seen. The first is the
        // newest (--records-open opens it) and has one 대난투 zone, so the 표시 map's line pictures show 암수, 대난투 and 전투력.
        var first = Fight(40, 182, 95, 1.0);
        RecordEvent[] zone = [new(50, who[0].Name, RecordEventKind.대난투입장, 0), new(66, who[0].Name, RecordEventKind.대난투종료, 0)];
        return [first with
            {
                Events = [.. first.Events.Concat(zone).Where(e => !BrandNa || e.What != (int)BuffKind.낙인 || e.Kind is not (RecordEventKind.버프시작 or RecordEventKind.버프끝) || e.T < 90).OrderBy(e => e.T)],
                BrandRead = !BrandNa,
                AmsuOn = true, ItemLevel = 1791.66, CombatPower = 5004.5, Character = "데모캐릭", Difficulty = "하드", MyClassName = "브레이커", MySubclass = "권왕파천무",
                Mates = [new(15, "포격강화", MateSource.직접), new(14, null, MateSource.파티창), new(19, "절실한구원", MateSource.각성기)],
            },
            Fight(4, 168, 88, 1.08) with
            {
                Kept = true, Character = "데모캐릭", Difficulty = "하드", MyClassName = "브레이커", MySubclass = "권왕파천무",   // a character: 「미터기 비교」 shows
                Mates = [new(7, null, MateSource.파티창), new(22, null, MateSource.파티창), null],
            }];
    }

    static bool Same(Snapshot a, Snapshot b) =>
        a.Slots.SequenceEqual(b.Slots) && a.AwakeningChanged == b.AwakeningChanged && a.Gauge == b.Gauge && a.Groups.SetEquals(b.Groups)
        && a.Buffs.SequenceEqual(b.Buffs) && a.Debuffs == b.Debuffs && a.Judgment == b.Judgment && a.Raid == b.Raid && a.Amsu == b.Amsu && a.Durability == b.Durability;

    /// <summary>The buff bars: 뎀증 from 0 s (20 s), 공증 from 1 s (8 s), 아덴피증 from 3 s (12 s) and 초각스피증 from
    /// 5 s (10 s), 낙인 from 2 s (15 s, no timer: full); absent otherwise. One per <see cref="BuffKind"/>, in its order.</summary>
    static ImmutableArray<BuffState> Buffs(TimeSpan s, double t) =>
    [
        .. new[] { (BuffKind.공증, 1.0, 8.0), (BuffKind.아덴피증, 3.0, 12.0), (BuffKind.초각스피증, 5.0, 10.0), (BuffKind.뎀증, 0.0, 20.0), (BuffKind.낙인, 2.0, 15.0) }
            .Select(b => t >= b.Item2 && t < b.Item2 + b.Item3
                ? b.Item1 == BuffKind.낙인
                    ? new BuffState(b.Item1, true, null, null, false, s + Sec(b.Item2))
                    : new BuffState(b.Item1, true, s + Sec(b.Item2 + b.Item3), Sec(b.Item3), false, s + Sec(b.Item2))
                : BuffState.Absent(b.Item1, s)),
    ];

    static Snapshot Self(TimeSpan s, double t, bool duelist = false)
    {
        SlotState Rdy(SlotId id, double at) => new(id, SlotPhase.Ready, null, null, false, s + Sec(at));
        SlotState Cd(SlotId id, double cast, double total, double? endsAt = null, bool est = false) =>
            new(id, SlotPhase.Cooldown, s + Sec(endsAt ?? cast + total), Sec(total), est, s + Sec(cast));

        SlotState State(SlotId id) => id switch
        {
            SlotId.각성기 => new(id, SlotPhase.LongCooldown, null, null, false, s, Minutes: 3),
            SlotId.초각스 => t < 12 ? Cd(id, -30, 42) : Rdy(id, 12),
            SlotId.일반1 => t < 6 ? Cd(id, 0, 6) : t < 8 ? Rdy(id, 6) : t < 14 ? Cd(id, 8, 6) : Rdy(id, 14),
            SlotId.일반2 => t < 5 ? Cd(id, 0, 14) : t < 10 ? Cd(id, 0, 14, endsAt: 10) : Rdy(id, 10),   // reduction at 5 s
            SlotId.일반3 => t < 2 ? Rdy(id, 0) : t < 11 ? Cd(id, 2, 9) with { Stacked = t < 6, StackSkill = true } : Rdy(id, 11),   // a use left until 6 s, then none
            SlotId.일반4 => t < 1 ? Rdy(id, 0) : t < 23 ? Cd(id, 1, 22) : Rdy(id, 23),
            SlotId.일반5 => t < 3 ? Rdy(id, 0) : t < 6 ? Cd(id, 3, 12) : t < 17 ? Cd(id, 3, 12, est: true) : Rdy(id, 17),
            SlotId.일반6 => t < 4 ? SlotState.Unknown(id) : Rdy(id, 4),
            SlotId.일반7 => t < 4 ? Rdy(id, 0) : t < 8.5 ? Cd(id, 4, 4.5) : Rdy(id, 8.5),
            SlotId.일반8 => t < 12 ? Rdy(id, 0) : t < 20 ? Cd(id, 12, 8) : Rdy(id, 20),
            SlotId.아덴2 => t < 2 ? Cd(id, -10, 20) : t < 15 ? Rdy(id, 2) : t < 22 ? Cd(id, 15, 7) : Rdy(id, 22),   // reset by 일반3 at 2 s
            _ => Rdy(id, 0),
        };

        double gauge = t < 20 ? Math.Floor(t * 2) / 40 : 0.2;
        SlotState Lit(SlotId id) => State(id) with { Gold = id is SlotId.일반3 or SlotId.일반4 && t is >= 12 and < 18 };   // gold frame
        return new Snapshot(s + Sec(t), [.. SlotInfo.All.Select(Lit)], t is >= 6 and < 16, gauge, All, [.. Aden])
        {
            Buffs = Buffs(s, t), Debuffs = Debuffs(s, t, duelist),
            Judgment = t < 1 ? JudgmentState.Ready : new JudgmentState(s + Sec(1)),   // 심판 at 1 s: its 6 s, then the 24 s cooldown
            Raid = new RaidStatus(null, 760 - (int)t, t is >= 5 and < 12, Memo: t is >= 5 and < 12 ? DemoLineMemo : null), MeterView = DemoMeter(60 + (int)t),   // the 줄 수 창 glows at 755 for 7 s
            Ring = new RingState(Math.Min(1, t % 10 / 8), Math.Min(1, (t + 5) % 10 / 8)), RingCue = new RingCue(t % 10 < 5 ? RingSide.기력 : RingSide.충격, t % 20 >= 10), SupportBars = DemoSupportBars
        };   // 기력·충격, drawn only for a class with a ring (--as=브레이커:…)
    }

    const string DemoLineMemo = "전멸기 무력화 준비! 가운데로 모여 파괴 먼저 쓰기";   // a line's memo, about the longest (30)

    /// <summary>The debuff window: red with the boss at 6 red 2 blue (bring 1 red), the lightning from 5 s (6 s), a swap
    /// from 12 s (3 s), then blue at 4 / 4 from 15 s. With <paramref name="duelist"/> no lightning, and the 결투자 first seen at
    /// the start of the loop: its 5 s countdown, then the icon until the loop ends (30 s).</summary>
    static DebuffStatus Debuffs(TimeSpan s, double t, bool duelist = false)
    {
        DebuffMark? On(double from, double length) => t >= from && t < from + length ? new(s + Sec(from), s + Sec(from + length)) : null;
        var colour = new DebuffMark(s + Sec(t < 15 ? 0 : 15), null);
        var status = new DebuffStatus(t < 15 ? null : colour, t < 15 ? colour : null, On(5, 6), On(12, 3), t < 15 ? 6 : 4, t < 15 ? 2 : 4);
        return duelist ? status with { Lightning = null, Duelist = new DuelMark(s) } : status;
    }

    /// <summary>What 민수 sent of their boxes: colours (shown under 파티원 설정 받기) and a wide, short box size (under
    /// 파티원 크기 받기, fitted inside yours).</summary>
    static readonly Look MinsuLook = new(new Dictionary<SlotGroup, string>
    {
        [SlotGroup.일반스킬] = "#3FB8AF", [SlotGroup.각성기] = "#E8B53A", [SlotGroup.초각스] = "#B07CE8", [SlotGroup.아덴스킬] = "#5AA0FF",
    }, Width: 1.4, Height: 0.8);

    static Snapshot Minsu(TimeSpan s, double t)
    {
        SlotState State(SlotId id)
        {
            double cast = (int)id, total = 4 + (int)id * 0.6;
            return t >= cast && t < cast + total
                ? new(id, SlotPhase.Cooldown, s + Sec(cast + total), Sec(total), false, s + Sec(cast), Stacked: id == SlotId.일반3)
                : new(id, SlotPhase.Ready, null, null, false, s + Sec(t < cast ? 0 : cast + total));
        }
        return new Snapshot(s + Sec(t), [.. SlotInfo.All.Select(State)], t is >= 3 and < 9, Math.Min(1, Math.Floor(t) / 18), All, [], ClassId: 19);   // 바드
    }

    static Snapshot Jihyun(TimeSpan s, double t)
    {
        SlotState State(SlotId id)
        {
            double cast = 2 + (int)id * 0.7, total = 6;
            return t >= cast && t < cast + total
                ? new(id, SlotPhase.Cooldown, s + Sec(cast + total), Sec(total), false, s + Sec(cast))
                : new(id, SlotPhase.Ready, null, null, false, s + Sec(t < cast ? 0 : cast + total));
        }
        return new Snapshot(s + Sec(t), [.. SlotInfo.All.Select(State)], false, t < 12 ? 0.8 - Math.Floor(t) / 20 : 0.25,
            [SlotGroup.일반스킬], [], ClassId: 1);   // 워로드
    }

    /// <summary>--support-hp=low: the 서포터 창's other sample (깜빡임 under 10%, one away, one stale); =all: every state.</summary>
    internal static string? DemoSupport { get; set; }

    /// <summary>The 서포터 창's sample: one healthy with a shield, one locked (광기) under a shield, one dead; with
    /// <see cref="DemoSupport"/> low one flashing, one away, one stale; all: green, a shield over the end, yellow, red, flashing, dead, away, stale.</summary>
    public static IReadOnlyList<SupportBar> DemoSupportBars => DemoSupport switch { "low" => SupportLowSample, "all" => SupportAllSample, _ => SupportSample };

    static readonly IReadOnlyList<SupportBar> SupportAllSample =
    [
        new(2, 1, new Core.Vision.BarFill(0.76, 0.14, 0.10, 0), 0.76, false, false, false),
        new(3, 19, new Core.Vision.BarFill(0.95, 0.35, 0, 0), 0.95, false, false, false),   // a shield over the bar's end (party-hp-read.plan.md)
        new(3, 19, new Core.Vision.BarFill(0.12, 0.08, 0.05, 0.75), 0.48, false, false, false),
        new(4, 17, new Core.Vision.BarFill(0.22, 0, 0.78, 0), 0.22, false, false, false),
        new(2, 1, new Core.Vision.BarFill(0.07, 0, 0.93, 0), 0.07, false, false, false),
        new(3, 19, new Core.Vision.BarFill(0, 0, 1, 0), 0, true, false, false),
        new(4, 17, new Core.Vision.BarFill(0, 0, 0, 0), 0, false, true, false),
        new(2, 1, new Core.Vision.BarFill(0.64, 0, 0.36, 0), 0.64, false, false, true),
    ];

    // Kept once: the window redraws only when the list changes (OverlayRenderer.SameDrawn).
    static readonly IReadOnlyList<SupportBar> SupportLowSample =
    [
        new(2, 1, new Core.Vision.BarFill(0.07, 0, 0.93, 0), 0.07, false, false, false),
        new(3, 19, new Core.Vision.BarFill(0, 0, 0, 0), 0, false, true, false),
        new(4, 17, new Core.Vision.BarFill(0.40, 0, 0.60, 0), 0.40, false, false, true),
    ];

    static readonly IReadOnlyList<SupportBar> SupportSample =
    [
        new(2, 1, new Core.Vision.BarFill(0.76, 0.14, 0.10, 0), 0.76, false, false, false),
        new(3, 19, new Core.Vision.BarFill(0.12, 0.08, 0.05, 0.75), 0.48, false, false, false),
        new(4, 17, new Core.Vision.BarFill(0, 0, 1, 0), 0, true, false, false),
    ];

    /// <summary>Static sample for edit mode: some ready, some mid-cooldown; draw it with slot time frozen at <paramref name="at"/>.</summary>
    public static (Player Self, IReadOnlyList<Player> Peers) Sample(TimeSpan at, IReadOnlyCollection<SlotId>? adenSlots = null, bool? gameOrder = null)
    {
        SlotState State(SlotId id)
        {
            int i = (int)id;
            bool gold = id is SlotId.일반1 or SlotId.일반2;   // one ready and one cooling box, to judge the gold border
            if (i % 3 == 0) return new(id, SlotPhase.Ready, null, null, false, at - Sec(10), Gold: gold);
            double total = 10 + i, left = total * (0.25 + 0.2 * (i % 4));
            return new(id, SlotPhase.Cooldown, at + Sec(left), Sec(total), false, at - Sec(total - left), Gold: gold);
        }
        var snap = new Snapshot(at, [.. SlotInfo.All.Select(State)], true, 0.6, All, [.. adenSlots ?? Aden])
        {
            Buffs = Buffs(at - Sec(4), 4), Debuffs = Debuffs(at - Sec(7), 7) with { Swap = new(at, at + Sec(3)) },
            Judgment = new JudgmentState(at - Sec(3)), Raid = new RaidStatus(null, 755, true), MeterView = DemoMeter(95, gameOrder: gameOrder), Amsu = DemoAmsu(at, 13, true), Durability = DurabilityLevel.Yellow, Ring = new RingState(0.8, 0.35), RingCue = new RingCue(RingSide.기력), SupportBars = DemoSupportBars,
            NonCombat = DemoNonCombat,
        };   // 심판 on, half its 6 s left; 줄 수 창 glowing (no memo: it would count into an edit-mode resize)
        var peer = snap with { AwakeningChanged = false, Gauge = 0.35 };
        return (new Player("", snap),
            [new("파티원1", peer with { AdenSlots = [.. Aden], ClassId = 1 }), new("파티원2", peer with { Groups = [SlotGroup.일반스킬], AdenSlots = [], ClassId = 19 }),
             new("파티원3", peer with { AdenSlots = [], ClassId = 17 })]);
    }

    /// <summary>Fake debug-window row for a slot: a crop and a reading consistent with the state.</summary>
    public static (Image Crop, Reading Reading) DebugRow(SlotState st, TimeSpan now)
    {
        var crop = new Image(44, 44);
        bool dark = st.Phase != SlotPhase.Ready;
        for (int y = 0; y < 44; y++)
            for (int x = 0; x < 44; x++)
            {
                int i = y * crop.Stride + x * 4, v = 60 + (x + y) * 2 + (int)st.Slot * 7;
                crop.Bgra[i] = (byte)(dark ? v / 3 : v);
                crop.Bgra[i + 1] = (byte)(dark ? v / 4 : 255 - v);
                crop.Bgra[i + 2] = (byte)(dark ? v / 3 : 200);
                crop.Bgra[i + 3] = 255;
            }
        var reading = st.Phase switch
        {
            SlotPhase.Ready => new Reading(st.Slot, ReadKind.Ready, 0, now),
            SlotPhase.Cooldown when st.Estimated => new Reading(st.Slot, ReadKind.Unreadable, 0, now),
            SlotPhase.Cooldown => new Reading(st.Slot, ReadKind.Seconds, (int)Math.Ceiling(st.Remaining(now)!.Value.TotalSeconds), now),
            SlotPhase.LongCooldown => new Reading(st.Slot, ReadKind.Minutes, st.Minutes, now),
            _ => new Reading(st.Slot, ReadKind.Unreadable, 0, now),
        };
        return (crop, reading);
    }

    static readonly ImmutableHashSet<SlotGroup> All = [.. Enum.GetValues<SlotGroup>()];
    static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);
}
