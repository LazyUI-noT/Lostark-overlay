using System.Text.Json.Serialization;

namespace GaugeOverlay.Core.Domain;

/// <summary>A device the host let in (참가 요청 승인): its <c>DeviceIdentity.Fingerprint</c> and the name it last used.</summary>
public sealed record TrustedDevice(string Device, string Name);

public sealed class PartySettings
{
    public string DisplayName { get; set; } = "";

    /// <summary>게임 순서 따르기 (party-order-meter.plan.md): the party windows and the DPS 미터기 follow the game's party panel
    /// (party and slot numbers). Off: join order and the host's moves.</summary>
    public bool FollowGameOrder { get; set; } = true;

    /// <summary>Where my party panel sits in the game window, saved by the first-run setup in a 가디언 토벌 (null: not set up).</summary>
    public PanelSpot? PanelSpot { get; set; }

    /// <summary>Where the other party's panel sits in 8인 content, saved when a read placed it beside mine (per game area and HUD
    /// 크기; party-gear-anchor.plan.md phase 4, user 2026-12-04). Null: not seen yet; an older file has none.</summary>
    public PanelSpot? OtherPanelSpot { get; set; }

    /// <summary>The party bars' length per display style (game area, HUD 크기, layout), learned from the panel reads
    /// (<see cref="Vision.PanelBarTable"/>, party-hp-read.plan.md).</summary>
    public List<Vision.PanelBarSize> PanelBars { get; set; } = [];

    /// <summary>My slot number as the game panel shows it now; memory only. With 게임 순서 따르기 on it replaces <see cref="MyNumber"/>.</summary>
    [JsonIgnore]
    public int? GameNumber { get; set; }

    /// <summary>The number drawn as mine: the game's while it is read and followed, else 내 번호.</summary>
    [JsonIgnore]
    public int EffectiveNumber => FollowGameOrder && GameNumber is { } game ? game : MyNumber;
    public int HostPort { get; set; } = 47800;

    /// <summary>참가 요청 승인: while hosting, ask before letting in a device that isn't trusted.</summary>
    public bool ApproveJoins { get; set; } = true;
    /// <summary>신뢰한 기기: devices approved once, let in without asking from then on (removed by 내보내기 or 삭제).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public List<TrustedDevice> TrustedDevices { get; set; } = [];
    public Dictionary<SlotGroup, bool> Send { get; set; } = Enum.GetValues<SlotGroup>().ToDictionary(g => g, _ => true);
    public bool SendGauge { get; set; } = true;

    /// <summary>A copy of the groups to send (a group missing from <see cref="Send"/> is sent, as the settings UI shows it),
    /// safe to hand to the party's network threads while the UI edits <see cref="Send"/>.</summary>
    public IReadOnlySet<SlotGroup> SendGroups() => Enum.GetValues<SlotGroup>().Where(g => Send.GetValueOrDefault(g, true)).ToHashSet();
    /// <summary>What stands left of each party member's boxes.</summary>
    public PeerLabel Label { get; set; } = PeerLabel.IconAndName;

    /// <summary>Where each party slot's window is (0/1/2 = the members numbered by <see cref="PartySlots.Numbers"/>),
    /// whoever occupies it; what it shows follows the member's class (<see cref="ClassSettings.Members"/>). Replaced on
    /// load, not added to (the default three would stay in front of the saved ones).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public List<PeerDisplay> ShowOthersBySlot { get; set; } = [new(), new(), new()];

    /// <summary>기본 colour for party members: the 일반스킬 colour of each role (<see cref="ColorSource.Default"/>).</summary>
    public Dictionary<Role, string> RoleColor { get; set; } = new() { [Role.딜러] = "#FF6B70", [Role.서포터] = "#E8B53A" };

    /// <summary>파티원 크기 받기 / 파티원 배치 받기: use the box size or layout a member sent, fitted inside the size you set
    /// for them (<see cref="ClassProfiles.Member"/>). Off: what they sent is kept but unused.</summary>
    public bool ReceiveSize { get; set; }
    public bool ReceiveLayout { get; set; }

    /// <summary>파티원 순서: the name pinned to each slot (null = whoever is next by join order). See
    /// <see cref="PartySlots.Assign"/>.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public List<string?> SlotNames { get; set; } = [];
    /// <summary>내 번호: your number in the party, 1–4; members take the other three (<see cref="PartySlots.Numbers"/>).</summary>
    public int MyNumber { get; set; } = 1;
    /// <summary>서포터 고정: the number a supporter always takes (not while you are the supporter).</summary>
    public bool SupportFixed { get; set; }
    public int SupportNumber { get; set; } = 2;

    /// <summary>Size of the class icon beside a party member's boxes, 0.5 – 2.0.</summary>
    public double IconScale { get; set; } = 1.0;
    /// <summary>이름 길이: members' names are cut to this many units on your screen (한글 2, 영문 1; PlayerName).</summary>
    public int NameLength { get; set; } = PlayerName.MaxUnits;

    /// <summary>파티 묶기: the members stacked in one window with one plate, at <see cref="Left"/>/<see cref="Top"/> (NaN =
    /// the default spot); off, each slot has its own window (<see cref="ShowOthersBySlot"/>).</summary>
    public bool Together { get; set; }
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
    /// <summary>파티원 창 표시: off hides the party members' windows (설정 → 표시, tray → 표시); the party stays connected.</summary>
    public bool ShowMembers { get; set; } = true;
    /// <summary>The party windows' plate colour (#RRGGBB).</summary>
    public string PlateColor { get; set; } = OverlaySettings.DefaultPlate;
    /// <summary>파티원 창 불투명도 (user, 2026-12-17): the whole member window (plate, icon, name, number, gauge, boxes), apart from
    /// my own window's; per 직업각인 in each profile (<see cref="PeerLooks"/>). 1 in an older file.</summary>
    public double Opacity { get; set; } = 1.0;
}

public enum PeerLabel { IconAndName, Name, Icon }

public enum Role { 딜러, 서포터 }


/// <summary>One party slot's window spot; what it shows follows its member's class.</summary>
public sealed class PeerDisplay
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public WindowAnchor? At { get; set; }
}
