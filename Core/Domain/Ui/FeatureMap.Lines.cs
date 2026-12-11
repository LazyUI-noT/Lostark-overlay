namespace GaugeOverlay.Core.Domain;

/// <summary>The card by a map line in focus: <c>Source → Box · Part</c>, the line's word, what it gives, and the picture's
/// file name (in App/Assets/map/lines) when its box takes many lines.</summary>
public sealed record MapLineCard(string Source, string Box, string? Part, string? Word, string Gives, string? Picture);

public static partial class FeatureMap
{
    const int ManyInputsOver = 2;   // a box with more lines in than this shows a picture on each (user, 2026-11-22)

    /// <summary>What each line carries, in the card's words; keyed like the line (party lines apart).</summary>
    static readonly Dictionary<(string From, string To, bool Party), string> LineGives = new()
    {
        [("g-jeonbun", "meter", false)] = "인게임 전분에서 읽은 내 피해량",
        [("skill", "skillview", false)] = "스킬마다 남은 쿨타임",
        [("boss", "shadow", false)] = "보스 체력 바의 대난투 체력",
        [("g-hud", "skill", false)] = "HUD 크기에 맞춘 스킬창 자리",
        [("g-hud", "aden", false)] = "HUD 크기에 맞춘 아덴 게이지 자리",
        [("g-hud", "ring", false)] = "HUD 크기에 맞춘 전투자원 자리",
        [("g-hud", "amsu", false)] = "HUD 크기에 맞춘 보스 디버프 줄 자리",
        [("g-hud", "durability", false)] = "HUD 크기에 맞춘 우측 상단 무기 내구도 자리",
        [("g-hud", "partypanel", false)] = "HUD와 함께 보이는 게임 파티 창",
        [("partypanel", "supporthp", false)] = "파티원 체력 막대 · 보호막 · 사망 · 자리 비움",
        [("partypanel", "rec", false)] = "함께 싸운 내 파티원의 자리",
        [("partypanel", "meter", false)] = "게임 파티 창의 파티원 순서",
        [("g-buff", "buff", false)] = "버프 크기에 맞춘 버프 아이콘 크기",
        [("g-buff", "judg", false)] = "버프 크기에 맞춘 심판 아이콘 크기",
        [("g-debuff", "amsu", false)] = "타겟 UI 버프 크기에 맞춘 아이콘 크기",
        [("g-debuff", "buff", false)] = "보스에 걸린 낙인 아이콘 크기",
        [("cls", "icons", false)] = "지금 직업각인의 스킬 아이콘",
        [("skill", "rec", false)] = "스킬을 쓴 시각",
        [("skill", "icons", false)] = "어느 칸의 스킬을 썼는지",
        [("buff", "buffrows", false)] = "버프가 켜져 있던 시간",
        [("meter", "rec", false)] = "초마다 쌓인 내 피해량",
        [("meter", "rec", true)] = "파티원이 보낸 피해량",
        [("dungeon", "rec", false)] = "레이드 · 관문 · 난이도",
        [("buff", "cover", false)] = "버프가 켜져 있던 시간",
        [("cover", "buffrows", false)] = "버프 적용률",
        [("boss", "count", false)] = "보스 체력 바에서 읽은 남은 줄 수",
        [("boss", "debuff", false)] = "보스 체력 바가 보이는지",
        [("boss", "hw", false)] = "타임라인 없이 클리어를 판단할 보스 체력",
        [("dungeon", "hw", false)] = "어느 레이드 · 관문인지",
        [("char", "hw", false)] = "지금 캐릭터 이름",
        [("rec", "hw", false)] = "끝난 전투와 클리어 여부",
        [("amsu", "amsuline", false)] = "암수가 걸려 있던 시간",
        [("shadow", "zone", false)] = "대난투 체력이 보인 구간",
        [("boss", "phases", false)] = "구간을 나눌 보스 체력 줄",
        [("shadow", "hw", false)] = "대난투 중인지",
        [("api", "hw", false)] = "원정대 캐릭터 목록",
        [("api", "rec", false)] = "캐릭터 전투력",
        [("skill", "party", true)] = "내 스킬 쿨타임",
        [("aden", "party", true)] = "내 아덴 게이지",
        [("meter", "party", true)] = "내 피해량",
        [("party", "peers", true)] = "파티원의 스킬 쿨타임과 아덴",
        [("party", "meter", true)] = "파티원의 피해량",
        [("skill", "meter", false)] = "스킬마다 쓴 횟수",
        [("api", "noncombat", false)] = "스킬마다 쿨타임 · 무력화 · 소모 값",
        [("skill", "noncombat", false)] = "스킬창의 어느 칸에 있는지",
    };

    static string OuterOf(string id) => Boxes.First(b => b.Id == id).Inside ?? id;

    /// <summary>Box <paramref name="id"/> (an inner part counts as its box) takes more than two lines.</summary>
    public static bool ManyInputs(string id)
    {
        var box = OuterOf(id);
        return Edges.Count(e => OuterOf(e.To) == box && OuterOf(e.From) != box) > ManyInputsOver;
    }

    public static MapLineCard LineCard(MapEdge e)
    {
        var to = Boxes.First(b => b.Id == e.To);
        string? part = to.Inside is { } outer ? to.Title : null;
        string box = to.Inside is { } o ? Boxes.First(b => b.Id == o).Title : to.Title;
        string? picture = ManyInputs(e.To) ? $"{e.From}-{e.To}{(e.Party ? "-party" : "")}.png" : null;
        return new(Boxes.First(b => b.Id == e.From).Title, box, part, e.Label, LineGives[(e.From, e.To, e.Party)], picture);
    }
}
