using System.Collections.Immutable;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Net;

/// <summary>Packet type byte (the first header byte, authenticated as AAD). 5 was Gauge (protocol 1).</summary>
public enum MessageType : byte { Hello = 1, Welcome, Refuse, State, Heartbeat = 6, Bye, Roster, Look, LookAck, Pending, Meter }

/// <summary>A joiner's Hello as read. <see cref="App"/> is 0.0.0 and <see cref="DeviceKey"/> and <see cref="Signature"/>
/// are empty when an older Hello doesn't carry them.</summary>
public sealed record HelloBody(byte Version, string Name, byte[] SessionKey, System.Version App, byte[] DeviceKey, byte[] Signature);

/// <summary>Party message bodies (plaintext inside <see cref="SessionCrypto"/> packets). Little-endian, compact.
/// State starts with the 8-byte id of the member it describes. The host relays a peer's State by re-encoding
/// what it decoded on its own clock, so every receiver subtracts only its own half round trip to the host.
/// Times cross PCs only as remaining ms and are rebuilt on the receiver's clock (PLAN §7 item 8).</summary>
public static class Protocol
{
    /// <summary>… 13: State ends
    /// with the member's own game party, slot and class (<see cref="GamePlace"/>) and the Roster with who the host moved by
    /// hand (게임 순서 따르기). 14: State and Meter end with the member's <see cref="PartyGate"/> (gate id, difficulty, boss max HP)
    /// for 다른 관문 파티원 filtering and warnings; a v13 body without the tail still reads as <see cref="PartyGate.Unknown"/>.</summary>
    public const byte Version = 14;
    const int Estimated = 0x80, Stacked = 0x40, Gold = 0x20, StackSkill = 0x10, PhaseBits = 0x0F;
    const int MaxName = 16, MaxGateId = 32, MaxGateDiff = 16;
    const byte GateHasId = 1, GateHasDiff = 2, GateHasBossMax = 4, GateFlagsMask = GateHasId | GateHasDiff | GateHasBossMax;
    const int PlaceSize = 4;   // the State's tail before PartyGate: read, party, slot, class

    // ── Hello / Welcome / Refuse / Roster / Heartbeat ───────────────────────────────────

    /// <summary><c>[1B version][name][64B session key][3B app version][64B device key][64B signature]</c>; the signature
    /// is <paramref name="device"/>'s over the packet's <paramref name="sender"/> id, the session key and the token's host
    /// <paramref name="pin"/>.</summary>
    public static byte[] Hello(string name, byte[] sessionKey, System.Version app, DeviceIdentity device, byte[] pin, ulong sender) => Write(w =>
    {
        w.Write(Version); w.Write(Clip(name)); w.Write(sessionKey);
        w.Write((byte)app.Major); w.Write((byte)app.Minor); w.Write((byte)Math.Max(app.Build, 0));
        w.Write(device.PublicKey); w.Write(device.Sign(sender, sessionKey, pin));
    });

    /// <summary>True once the version and name are read, so another version can still be refused by name; whatever
    /// follows is taken as far as it goes (the caller checks it).</summary>
    public static bool TryReadHello(byte[] body, out HelloBody hello)
    {
        var h = new HelloBody(0, "", [], new(0, 0, 0), [], []);
        bool ok = Read(body, b =>
        {
            h = h with { Version = b.ReadByte(), Name = Clip(b.ReadString()), SessionKey = b.ReadBytes(SessionCrypto.PublicKeySize) };
            long left() => b.BaseStream.Length - b.BaseStream.Position;
            if (left() >= 3) h = h with { App = new(b.ReadByte(), b.ReadByte(), b.ReadByte()) };
            if (left() >= DeviceIdentity.KeySize + DeviceIdentity.SignatureSize)
                h = h with { DeviceKey = b.ReadBytes(DeviceIdentity.KeySize), Signature = b.ReadBytes(DeviceIdentity.SignatureSize) };
        });
        hello = h;
        return ok;
    }

    /// <summary>Host → joiner: the host's public key and this join's cookie (<see cref="SessionCrypto.Pair"/>).</summary>
    public static byte[] Welcome(byte[] publicKey, byte[] cookie) => [.. publicKey, .. cookie];

    public static bool TryReadWelcome(byte[] body, out byte[] publicKey, out byte[] cookie)
    {
        bool ok = body.Length == SessionCrypto.PublicKeySize + SessionCrypto.CookieSize;
        (publicKey, cookie) = ok ? (body[..SessionCrypto.PublicKeySize], body[SessionCrypto.PublicKeySize..]) : ([], []);
        return ok;
    }

    public static byte[] Refuse(string reason) => Write(w => w.Write(reason));

    public static string ReadRefuse(byte[] body)
    {
        string reason = "";
        Read(body, b => reason = b.ReadString());
        return reason;
    }

    /// <summary>Host → peers: every member including the host, in join order, with their party (1 or 2), then one flag per
    /// member for whether the host moved it by hand this session (<paramref name="pinned"/>: its party wins over the game's):
    /// <c>[1B n] + n × [8B id][name][1B party] + n × [1B pinned]</c>.</summary>
    public static byte[] Roster(IReadOnlyList<(ulong Id, string Name, int Party)> members, IReadOnlySet<ulong>? pinned = null) => Write(w =>
    {
        w.Write((byte)members.Count);
        foreach (var (id, name, party) in members) { w.Write(id); w.Write(Clip(name)); w.Write((byte)party); }
        foreach (var (id, _, _) in members) w.Write(pinned?.Contains(id) == true);
    });

    /// <summary>False on a short body, a party other than 1 or 2, more than <see cref="Membership.MaxMembers"/> members or an id twice.</summary>
    public static bool TryReadRoster(byte[] body, out List<(ulong Id, string Name, int Party)> members) =>
        TryReadRoster(body, out members, out _);

    /// <summary>As above, and the members the host moved by hand. A Roster from before protocol 13 has no flags (none moved);
    /// any other flag block than one 0 or 1 per member is refused.</summary>
    public static bool TryReadRoster(byte[] body, out List<(ulong Id, string Name, int Party)> members, out HashSet<ulong> pinned)
    {
        var list = new List<(ulong, string, int)>();
        var moved = new HashSet<ulong>();
        (members, pinned) = (list, moved);
        bool ok = Read(body, b =>
        {
            int n = b.ReadByte();
            if (n > Membership.MaxMembers) throw new FormatException();
            for (int i = 0; i < n; i++) list.Add((b.ReadUInt64(), Clip(b.ReadString()), b.ReadByte()));
            if (list.Any(m => m.Item3 is not (1 or 2))) throw new FormatException();
            if (list.Select(m => m.Item1).Distinct().Count() != list.Count) throw new FormatException();   // an id once
            if (b.BaseStream.Position == body.Length) return;   // a body without flags: not sent by any 0.27 build (older ones are refused at the Hello); read for robustness and test bodies
            if (body.Length - b.BaseStream.Position != n) throw new FormatException();
            foreach (var (id, _, _) in list)
            {
                int flag = b.ReadByte();
                if (flag > 1) throw new FormatException();
                if (flag == 1) moved.Add(id);
            }
        });
        if (!ok) { list.Clear(); moved.Clear(); }   // a refused body leaves nothing behind
        return ok;
    }

    // ── Meter ────────────────────────────────────────────────────────────────────────

    /// <summary>Largest damage, DPS or boss figure taken from the wire: 10^16 (raid HP is in the tens of 조, 10^13).</summary>
    const long MaxMeterValue = 10_000_000_000_000_000;
    const int MaxTimer = 24 * 3600;

    /// <summary>A member's DPS 미터기 figures: <c>[8B id][name][1B class][1B role][1B party][8B damage][8B dps][4B timer, −1 none]
    /// [1B running][4B fight][8B boss taken][8B damage under own 공증, −1 none][PartyGate]</c>.</summary>
    public static byte[] Meter(MeterSample s) => Write(w =>
    {
        w.Write(s.Id); w.Write(Clip(s.Name)); w.Write((byte)Math.Clamp(s.ClassId, 0, 255)); w.Write((byte)s.Role); w.Write((byte)s.Party);
        w.Write(s.Damage); w.Write(s.Dps); w.Write(s.Timer ?? -1); w.Write(s.Running); w.Write(s.Fight); w.Write(s.BossTaken);
        w.Write(s.AtkBuffed ?? -1);
        WriteGate(w, s.Gate);
    });

    /// <summary>False on a short body or anything out of range (raw wire data from a member).</summary>
    public static bool TryReadMeter(byte[] body, out MeterSample sample)
    {
        MeterSample? s = null;
        bool ok = Read(body, b =>
        {
            ulong id = b.ReadUInt64();
            string name = Clip(b.ReadString());
            int cls = b.ReadByte(), role = b.ReadByte(), party = b.ReadByte();
            long damage = b.ReadInt64(), dps = b.ReadInt64();
            int timer = b.ReadInt32();
            bool running = b.ReadBoolean();
            int fight = b.ReadInt32();
            long boss = b.ReadInt64(), atk = b.ReadInt64();
            if (!Enum.IsDefined((MeterRole)role) || party is not (1 or 2) || timer is < -1 or > MaxTimer || fight < 0) return;
            if (new[] { damage, dps, boss }.Any(v => v is < 0 or > MaxMeterValue) || atk is < -1 or > MaxMeterValue) return;
            var gate = ReadGate(b, body.Length);
            s = new(id, name, cls, (MeterRole)role, party, damage, dps, timer < 0 ? null : timer, running, fight, boss, atk < 0 ? null : atk, gate.IsUnknown ? null : gate);
        });
        sample = s ?? new(0, "", 0, MeterRole.딜러, 1, 0, 0, null, false, 0, 0);
        return ok && s is not null;
    }

    /// <summary>A heartbeat carries the sender's clock; the receiver echoes it back (reply) so the sender measures RTT.</summary>
    public static byte[] Heartbeat(TimeSpan stamp, bool reply) => Write(w => { w.Write(stamp.Ticks); w.Write(reply); });

    public static bool TryReadHeartbeat(byte[] body, out TimeSpan stamp, out bool reply)
    {
        (long t, bool r) v = default;
        bool ok = Read(body, b => v = (b.ReadInt64(), b.ReadBoolean()));
        (stamp, reply) = (TimeSpan.FromTicks(v.t), v.r);
        return ok;
    }

    // ── State ────────────────────────────────────────────────────────────────────────

    /// <summary>The slots a State carries: those of a group both sent and shown. Any other slot (the meter's 스킬 사용 횟수 reads one
    /// the party may not get) stays on this PC.</summary>
    public static IEnumerable<SlotState> SentSlots(Snapshot s, IReadOnlySet<SlotGroup> send) =>
        s.Slots.Where(st => SlotInfo.GroupOf(st.Slot, s.AdenSlots) is var g && send.Contains(g) && s.Groups.Contains(g));

    /// <summary>The 초각기 표시 flag a State carries: it goes with 각성기.</summary>
    public static bool SentAwakening(Snapshot s, IReadOnlySet<SlotGroup> send) =>
        s.AwakeningChanged && send.Contains(SlotGroup.각성기) && s.Groups.Contains(SlotGroup.각성기);

    /// <summary>Encodes the slots of the groups in <paramref name="send"/> (and the 초각기 표시 flag with 각성기)
    /// as remaining/total ms at <paramref name="now"/>, plus the 아덴 게이지 when <paramref name="sendGauge"/>.
    /// Layout: <c>[8B origin][1B group mask][1B 아덴 slot mask][1B 변화][2B gauge, 0xFFFF = none][1B class][1B n]
    /// + n × [1B slot][1B phase | 0x80 estimated | 0x40 stacked | 0x20 gold][4B remaining ms][4B total ms][1B minutes]
    /// + [1B read][1B party, 0 none][1B slot][1B class]</c>. Other slots are not sent. The last four bytes are the member's own
    /// <paramref name="place"/> in the game party (protocol 13; unread when null): the receiver checks it against its own panel.</summary>
    public static byte[] State(ulong origin, Snapshot s, IReadOnlySet<SlotGroup> send, bool sendGauge, TimeSpan now, GamePlace? place = null, PartyGate? gate = null) => Write(w =>
    {
        w.Write(origin);
        var groups = Enum.GetValues<SlotGroup>().Where(g => send.Contains(g) && s.Groups.Contains(g)).ToList();
        w.Write((byte)groups.Aggregate(0, (m, g) => m | 1 << (int)g));
        w.Write((byte)((s.AdenSlots.Contains(SlotId.아덴1) ? 1 : 0) | (s.AdenSlots.Contains(SlotId.아덴2) ? 2 : 0)));
        w.Write(SentAwakening(s, send));
        w.Write(sendGauge && s.Gauge is { } g ? (ushort)Math.Round(Math.Clamp(g, 0, 1) * 65534) : ushort.MaxValue);
        w.Write((byte)Math.Clamp(s.ClassId, 0, 255));
        var slots = SentSlots(s, send).ToList();
        w.Write((byte)slots.Count);
        foreach (var st in slots)
        {
            w.Write((byte)st.Slot);
            // Unavailable goes as a 0-minute LongCooldown: version 8 peers drop a state with a phase they don't know.
            var phase = st.Phase == SlotPhase.Unavailable ? SlotPhase.LongCooldown : st.Phase;
            w.Write((byte)((int)phase | (st.Estimated ? Estimated : 0) | (st.Stacked ? Stacked : 0) | (st.Gold ? Gold : 0) | (st.StackSkill ? StackSkill : 0)));
            w.Write(Ms(st.Remaining(now)));
            w.Write(Ms(st.Phase == SlotPhase.Cooldown ? st.Total : null));
            w.Write((byte)Math.Clamp(st.Minutes, 0, 255));
        }
        var at = place ?? GamePlace.Unread;
        if (at.Read) { w.Write(true); w.Write((byte)(at.Party ?? 0)); w.Write((byte)at.Slot); w.Write((byte)at.ClassId); }
        else w.Write(new byte[PlaceSize]);   // unread: all zero
        WriteGate(w, gate);
    });

    /// <summary>Rebuilds a State on the receiver's clock: <c>EndsAt = now + remaining − rttHalf</c>.
    /// Slots that were not sent are Unknown and their groups are absent from <see cref="Snapshot.Groups"/>.</summary>
    public static bool TryReadState(byte[] body, TimeSpan now, TimeSpan rttHalf, out ulong origin, out Snapshot snapshot) =>
        TryReadState(body, now, rttHalf, out origin, out snapshot, out _, out _);

    /// <summary>As above, and the member's own game place from the end of the body.</summary>
    public static bool TryReadState(byte[] body, TimeSpan now, TimeSpan rttHalf, out ulong origin, out Snapshot snapshot, out GamePlace place) =>
        TryReadState(body, now, rttHalf, out origin, out snapshot, out place, out _);

    /// <summary>As above, and the member's <see cref="PartyGate"/> (protocol 14; <see cref="PartyGate.Unknown"/> for v13 bodies).</summary>
    public static bool TryReadState(byte[] body, TimeSpan now, TimeSpan rttHalf, out ulong origin, out Snapshot snapshot, out GamePlace place, out PartyGate gate)
    {
        ulong o = 0;
        Snapshot? snap = null;
        var at = GamePlace.Unread;
        var pg = PartyGate.Unknown;
        bool ok = Read(body, b =>
        {
            o = b.ReadUInt64();
            int groupMask = b.ReadByte(), adenMask = b.ReadByte();
            bool changed = b.ReadBoolean();
            ushort gauge = b.ReadUInt16();
            int classId = b.ReadByte();
            List<SlotId> aden = [];
            if ((adenMask & 1) != 0) aden.Add(SlotId.아덴1);
            if ((adenMask & 2) != 0) aden.Add(SlotId.아덴2);
            var slots = SlotInfo.All.Select(SlotState.Unknown).ToArray();
            int n = b.ReadByte();
            for (int i = 0; i < n; i++)
            {
                int id = b.ReadByte(), ph = b.ReadByte();
                uint rem = b.ReadUInt32(), total = b.ReadUInt32();
                int minutes = b.ReadByte();
                var phase = (SlotPhase)(ph & PhaseBits);
                if (id >= slots.Length || !Enum.IsDefined(phase)) throw new EndOfStreamException();
                bool cd = phase == SlotPhase.Cooldown;
                slots[id] = new SlotState((SlotId)id, phase,
                    cd ? now + TimeSpan.FromMilliseconds(rem) - rttHalf : null,
                    cd ? TimeSpan.FromMilliseconds(total) : null,
                    (ph & Estimated) != 0, now, minutes, Stacked: cd && (ph & Stacked) != 0, Gold: (ph & Gold) != 0, StackSkill: (ph & StackSkill) != 0);
            }
            var groups = Enum.GetValues<SlotGroup>().Where(g => (groupMask & 1 << (int)g) != 0).ToImmutableHashSet();
            snap = new Snapshot(now, [.. slots], changed, gauge == ushort.MaxValue ? null : gauge / 65534.0, groups, [.. aden], classId);
            if (b.BaseStream.Position == body.Length) return;   // a body without a place: read for robustness and test bodies
            if (body.Length - b.BaseStream.Position < PlaceSize) throw new FormatException();
            int read = b.ReadByte(), party = b.ReadByte(), slot = b.ReadByte(), cls = b.ReadByte();
            if (read > 1) throw new FormatException();
            if (read == 0) { if (party + slot + cls != 0) throw new FormatException(); }   // one way to say unread
            else
            {
                if (party > 2 || slot is < 1 or > 4) throw new FormatException();
                at = new GamePlace(party == 0 ? null : party, slot, cls, true);
            }
            pg = ReadGate(b, body.Length);
        });
        // A refused body leaves nothing behind: no origin, an empty snapshot, an unread place, unknown gate.
        (origin, snapshot, place, gate) = ok ? (o, snap ?? Snapshot.Empty(now), at, pg) : (0, Snapshot.Empty(now), GamePlace.Unread, PartyGate.Unknown);
        return ok;
    }

    static void WriteGate(BinaryWriter w, PartyGate? gate)
    {
        if (gate is null || gate.IsUnknown) { w.Write((byte)0); return; }
        string? id = SanitizeGateText(gate.Gate, MaxGateId);
        string? diff = SanitizeGateText(gate.Difficulty, MaxGateDiff);
        long? max = gate.BossMax is > 0 and <= MaxMeterValue ? gate.BossMax : null;
        byte flags = (byte)((id is not null ? GateHasId : 0) | (diff is not null ? GateHasDiff : 0) | (max is not null ? GateHasBossMax : 0));
        w.Write(flags);
        if (id is not null) w.Write(id);
        if (diff is not null) w.Write(diff);
        if (max is { } m) w.Write(m);
    }

    static PartyGate ReadGate(BinaryReader b, int length)
    {
        if (b.BaseStream.Position == length) return PartyGate.Unknown;   // v13 body without PartyGate tail
        byte flags = b.ReadByte();
        if ((flags & ~GateFlagsMask) != 0) throw new FormatException();
        string? id = (flags & GateHasId) != 0 ? ReadGateText(b, MaxGateId) : null;
        string? diff = (flags & GateHasDiff) != 0 ? ReadGateText(b, MaxGateDiff) : null;
        long? max = null;
        if ((flags & GateHasBossMax) != 0)
        {
            long v = b.ReadInt64();
            if (v is <= 0 or > MaxMeterValue) throw new FormatException();
            max = v;
        }
        if (b.BaseStream.Position != length) throw new FormatException();
        return flags == 0 ? PartyGate.Unknown : new PartyGate(id, diff, max);
    }

    static string? SanitizeGateText(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string clean = new([.. s.Trim().Where(c => !char.IsControl(c) && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)]);
        return clean.Length == 0 ? null : clean.Length <= max ? clean : clean[..max];
    }

    static string ReadGateText(BinaryReader b, int max)
    {
        string s = b.ReadString();
        if (string.IsNullOrWhiteSpace(s) || s.Length > max
            || s.Any(c => char.IsControl(c) || System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
            throw new FormatException();
        return s;
    }

    // ── Look / LookAck ───────────────────────────────────────────────────────────────

    const double ScaleUnit = 1000, CellUnit = 4;   // box size in thousandths, cells in quarter DIPs

    /// <summary>Member <paramref name="origin"/>'s own boxes: colours, box size and free layout. Layout: <c>[8B origin]
    /// [1B version][1B n] + n × [1B group][R][G][B], [2B width][2B height] (thousandths), [1B m] + m × [1B part][2B x][2B y]
    /// [2B w][2B h] (signed quarter DIPs)</c>. A colour that isn't "#RRGGBB" is left out; m = 0 is the fixed grid.</summary>
    public static byte[] Look(ulong origin, byte version, Look look) => Write(w =>
    {
        var colours = look.Colors.Where(c => Enum.IsDefined(c.Key) && TryRgb(c.Value, out _)).ToList();
        w.Write(origin);
        w.Write(version);
        w.Write((byte)colours.Count);
        foreach (var (g, hex) in colours)
        {
            TryRgb(hex, out var rgb);
            w.Write((byte)g);
            w.Write(rgb);
        }
        w.Write(Scale(look.Width));
        w.Write(Scale(look.Height));
        var cells = (look.Layout ?? new Dictionary<Part, Cell>()).Where(c => Enum.IsDefined(c.Key)).ToList();
        w.Write((byte)cells.Count);
        foreach (var (part, c) in cells)
        {
            w.Write((byte)part);
            foreach (double v in new[] { c.X, c.Y }) w.Write(Quarter(v));
            foreach (double v in new[] { c.W, c.H }) w.Write(Math.Max((short)1, Quarter(v)));
        }
        w.Write(look.CloseGaps);
        w.Write(SlotArrangement.Parse(look.SlotOrder) is null ? "" : look.SlotOrder!);
        w.Write(BarArrangement.Parse(look.BarOrder) is null ? "" : look.BarOrder!);
        w.Write(DockOrder.Parse(look.DockOrder) is null ? "" : look.DockOrder!);
    });

    /// <summary>A received cell's farthest spot or largest size, DIP at size 1.0: well past any layout made by dragging,
    /// short of one that would stretch a member's window across the screen.</summary>
    public const double MaxCell = 1000;

    /// <summary>False for a wrong length, an unknown or repeated group or part, a cell past <see cref="MaxCell"/>, a size outside
    /// <see cref="ClassProfiles.MinScale"/>–<see cref="ClassProfiles.MaxScale"/> or a cell without width or height.</summary>
    public static bool TryReadLook(byte[] body, out ulong origin, out byte version, out Look look)
    {
        (ulong o, byte v) head = default;
        Look? read = null;
        bool ok = Read(body, b =>
        {
            head = (b.ReadUInt64(), b.ReadByte());
            int n = b.ReadByte();
            var colours = new Dictionary<SlotGroup, string>();
            for (int i = 0; i < n; i++)
            {
                var g = (SlotGroup)b.ReadByte();
                var rgb = b.ReadBytes(3);
                if (rgb.Length < 3 || !Enum.IsDefined(g) || !colours.TryAdd(g, $"#{rgb[0]:X2}{rgb[1]:X2}{rgb[2]:X2}")) throw new FormatException();
            }
            double width = b.ReadUInt16() / ScaleUnit, height = b.ReadUInt16() / ScaleUnit;
            if (width is < ClassProfiles.MinScale or > ClassProfiles.MaxScale || height is < ClassProfiles.MinScale or > ClassProfiles.MaxScale)
                throw new FormatException();
            int m = b.ReadByte();
            int fixedLength = 10 + n * 4 + 5 + m * 9;
            if (body.Length < fixedLength) throw new FormatException();
            var cells = new Dictionary<Part, Cell>();
            for (int i = 0; i < m; i++)
            {
                var part = (Part)b.ReadByte();
                var c = new Cell(b.ReadInt16() / CellUnit, b.ReadInt16() / CellUnit, b.ReadInt16() / CellUnit, b.ReadInt16() / CellUnit);
                if (!Enum.IsDefined(part) || c.W <= 0 || c.H <= 0 || !cells.TryAdd(part, c)
                    || Math.Abs(c.X) > MaxCell || Math.Abs(c.Y) > MaxCell || c.W > MaxCell || c.H > MaxCell) throw new FormatException();
            }
            read = new Look(colours, width, height, m == 0 ? null : cells);
            if (body.Length == fixedLength) return;   // protocol 11: default order, gaps closed
            byte closeGaps = b.ReadByte();
            if (closeGaps > 1) throw new FormatException();
            string slots = b.ReadString(), bars = b.ReadString();
            // Before docking (early 0.26 builds) the look ended here: the default dock.
            string dock = b.BaseStream.Position == body.Length ? "" : b.ReadString();
            if (b.BaseStream.Position != body.Length) throw new FormatException();
            read = read with
            {
                CloseGaps = closeGaps == 1,
                SlotOrder = SlotArrangement.Parse(slots) is null ? null : slots,
                BarOrder = BarArrangement.Parse(bars) is null ? null : bars,
                DockOrder = DockOrder.Parse(dock) is null ? null : dock,
            };
        });
        (origin, version, look) = ok ? (head.o, head.v, read!) : (0, (byte)0, new Look(new Dictionary<SlotGroup, string>()));
        return ok;
    }

    /// <summary>Receipt of <paramref name="origin"/>'s look at <paramref name="version"/>; the sender stops resending it.</summary>
    public static byte[] LookAck(ulong origin, byte version) => Write(w => { w.Write(origin); w.Write(version); });

    public static bool TryReadLookAck(byte[] body, out ulong origin, out byte version)
    {
        (ulong o, byte v) r = default;
        bool ok = body.Length == 9 && Read(body, b => r = (b.ReadUInt64(), b.ReadByte()));
        (origin, version) = r;
        return ok;
    }

    static ushort Scale(double v) =>
        (ushort)Math.Round(Math.Clamp(double.IsFinite(v) ? v : 1, ClassProfiles.MinScale, ClassProfiles.MaxScale) * ScaleUnit);

    static short Quarter(double v) => (short)Math.Clamp(double.IsFinite(v) ? Math.Round(v * CellUnit) : 0, short.MinValue, short.MaxValue);

    static bool TryRgb(string hex, out byte[] rgb)
    {
        rgb = [];
        if (hex is not ['#', _, _, _, _, _, _] || !uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint v))
            return false;
        rgb = [(byte)(v >> 16), (byte)(v >> 8), (byte)v];
        return true;
    }

    // ── helpers ──────────────────────────────────────────────────────────────────────

    static uint Ms(TimeSpan? t) => t is { } v ? (uint)Math.Clamp(Math.Round(v.TotalMilliseconds), 0, uint.MaxValue) : 0;

    /// <summary>A name as shown to others: no control or format characters (newlines, right-to-left overrides that reorder the
    /// numbers beside it), at most <see cref="MaxName"/> chars, never half a surrogate pair.</summary>
    static string Clip(string s)
    {
        var kept = new string([.. s.Where(c => char.GetUnicodeCategory(c) is not (System.Globalization.UnicodeCategory.Control
            or System.Globalization.UnicodeCategory.Format))]);
        if (kept.Length <= MaxName) return kept;
        int n = char.IsHighSurrogate(kept[MaxName - 1]) ? MaxName - 1 : MaxName;
        return kept[..n];
    }

    static byte[] Write(Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms)) write(w);
        return ms.ToArray();
    }

    /// <summary>False when the body is short or malformed (it came from an authenticated member, but still).</summary>
    static bool Read(byte[] body, Action<BinaryReader> read)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(body));
            read(r);
            return true;
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException or FormatException) { return false; }
    }
}
