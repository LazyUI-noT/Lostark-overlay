using System.Text.RegularExpressions;
using D = GaugeOverlay.Core.Domain.SettingDirection;

namespace GaugeOverlay.Core.Domain;

/// <summary>Which way a setting points (user, 2026-12-02, status/decisions/settings-ui.md): it decides the scope.</summary>
public enum SettingDirection
{
    /// <summary>Game (or video) → app: 읽기, 계산, 기록. One for all.</summary>
    GameToApp,
    /// <summary>App → app: party 보내기 / 받기. One for all.</summary>
    AppToApp,
    /// <summary>App → user: what is shown, its look and place. 프로필 or [고].</summary>
    AppToUser,
    /// <summary>User → app: keys and hotkeys. One for all (rule 7).</summary>
    UserInput,
    /// <summary>The machine and the app itself (monitor, 경고, 테마, 업데이트, 성능, the 설정 window's own pages). One for all (rule 7).</summary>
    App,
}

/// <summary>A row of 설정 as the page shows it. &lt;see cref="Row"/&gt; may hold &lt;see cref="ScopeMarks.Any"/&gt; for a name in the label;
/// &lt;see cref="Scope"/&gt; null: shown but not a setting (a state line, a heading, a pick).</summary>
public sealed record ScopeRow(string Area, string Section, string Row, bool Check, SettingDirection Direction, Scope? Scope);

/// <summary>Scope list A (scope-list.plan.md; user approved 2026-12-02): every 설정 row with its direction and the scope the rule
/// gives it. &lt;c&gt;ScopeListTests&lt;/c&gt; checks it against &lt;see cref="ScopeMarks"/&gt; (what the page shows) and, with a
/// &lt;c&gt;--demo --settings-list&lt;/c&gt; dump, against the rows the window really builds. A new 설정 row goes here with its scope.
/// Pages with no mark (&lt;see cref="ScopeMarks.Of"/&gt; null) are one for all; the 내 오버레이 box panels (&lt;see cref="Inspector"/&gt;)
/// show theirs on the inspector's tab chip.</summary>
public static class ScopeList
{
    public const string Overlay = "내 오버레이", Top = "설정 맨 위";

    /// <summary>The 내 오버레이 sections shown in the canvas inspector, not on a rail page.</summary>
    public static readonly IReadOnlySet<string> Inspector = new HashSet<string>(StringComparer.Ordinal) { "배경판", "배치", "줄 수 창", "스킬 칸" };

    const Scope G = Domain.Scope.Global, P = Domain.Scope.Profile, C = Domain.Scope.Class, K = Domain.Scope.Character;

    public static IReadOnlyList<ScopeRow> Rows { get; } =
    [
        // 직업 인식 › 직업 인식
        new("직업 인식", "직업 인식", "직업각인", false, D.GameToApp, K),
        new("직업 인식", "직업 인식", "인식 방식", false, D.GameToApp, G),
        new("직업 인식", "직업 인식", "코어 빌드 적용", true, D.GameToApp, K),
        new("직업 인식", "직업 인식", "코어 레벨", false, D.GameToApp, K),
        new("직업 인식", "직업 인식", "효과", false, D.GameToApp, K),
        // 인게임 설정 › 인게임 설정
        new("인게임 설정", "인게임 설정", "게임", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "테스트", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "켜기", true, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "자동 맞춤", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "스킬창 위치", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "HUD 크기 (%)", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "버프 크기 (%)", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "버프 표시", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "타겟 UI 버프 크기 (보스) (%)", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "타겟 UI 버프 표시", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "타겟 UI 버프 읽을 칸 수", false, D.GameToApp, G),
        new("인게임 설정", "인게임 설정", "표시 화면", false, D.App, G),
        new("인게임 설정", "인게임 설정", "Alt+Tab 중에도 항상 표시", true, D.App, G),
        new("인게임 설정", "인게임 설정", "* (편집할 직업각인)", false, D.AppToUser, null),
        new("인게임 설정", "인게임 설정", "* · *", false, D.AppToUser, null),
        // 화면 인식 설정 › 화면 인식 설정
        new("화면 인식 설정", "화면 인식 설정", "화면 찍기", false, D.GameToApp, G),
        new("화면 인식 설정", "화면 인식 설정", "보이는 화면", false, D.GameToApp, G),
        new("화면 인식 설정", "화면 인식 설정", "화면 인식 설정", false, D.GameToApp, G),
        new("화면 인식 설정", "화면 인식 설정", "진단", false, D.GameToApp, G),
        // 내 오버레이 › 배경판
        new("내 오버레이", "배경판", "배경판", true, D.AppToUser, C),
        new("내 오버레이", "배경판", "배경판 불투명도", false, D.AppToUser, C),
        // 스킬창 › 칸 모양
        new("스킬창", "칸 모양", "스킬창 읽기", true, D.GameToApp, G),
        new("스킬창", "칸 모양", "불투명도", false, D.AppToUser, C),
        new("스킬창", "칸 모양", "쿨 숫자 크기", false, D.AppToUser, C),
        new("스킬창", "칸 모양", "초각스 색", false, D.AppToUser, C),
        new("스킬창", "칸 모양", "금테 색", false, D.AppToUser, C),
        new("스킬창", "칸 모양", "금테 두께", false, D.AppToUser, C),
        // 버프 줄 › 버프 막대
        new("버프 줄", "버프 막대", "자동 (레이드 안에서만 표시)", true, D.AppToUser, P),
        new("버프 줄", "버프 막대", "모든 버프", false, D.GameToApp, G),
        new("버프 줄", "버프 막대", "버프 읽을 칸 수", false, D.GameToApp, G),
        new("버프 줄", "버프 막대", "합쳐서 / 따로", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "방향", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "유지시간 비례 감소", true, D.AppToUser, P),
        new("버프 줄", "버프 막대", "움직임", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "끊긴 버프 막대 숨김", true, D.AppToUser, P),
        new("버프 줄", "버프 막대", "비었을 때", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "남은 초", true, D.AppToUser, P),
        new("버프 줄", "버프 막대", "끊기기 1초 전 깜빡임", true, D.AppToUser, P),
        new("버프 줄", "버프 막대", "색", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "두께", false, D.AppToUser, P),
        new("버프 줄", "버프 막대", "*에서 숨기기", true, D.AppToUser, C),
        new("버프 줄", "버프 막대", "표시", false, D.AppToUser, P),
        // 버프 줄 › 디버프 창
        new("버프 줄", "디버프 창", "디버프 창", false, D.AppToUser, null),
        new("버프 줄", "디버프 창", "디버프 없을 때 숨김", true, D.AppToUser, P),
        new("버프 줄", "디버프 창", "비었을 때", false, D.AppToUser, P),
        new("버프 줄", "디버프 창", "내 색 너비", false, D.AppToUser, C),
        new("버프 줄", "디버프 창", "내 색 높이", false, D.AppToUser, C),
        new("버프 줄", "디버프 창", "교체 너비", false, D.AppToUser, C),
        new("버프 줄", "디버프 창", "교체 높이", false, D.AppToUser, C),
        new("버프 줄", "디버프 창", "번개 너비", false, D.AppToUser, C),
        new("버프 줄", "디버프 창", "번개 높이", false, D.AppToUser, C),
        // 단심 › 단심
        // Gates the 단심 read per 직업각인 (user, 2026-12-02: the list stays the gate; 단심 is to be removed soon, so no 🌐 switch).
        new("단심", "단심", "*에서 쓰기", true, D.AppToUser, C),
        new("단심", "단심", "단심 창 표시", false, D.AppToUser, C),
        new("단심", "단심", "자동 (레이드 안에서만 표시)", true, D.AppToUser, C),
        new("단심", "단심", "표시", false, D.AppToUser, C),
        new("단심", "단심", "표시 방식", false, D.AppToUser, C),
        new("단심", "단심", "세로", true, D.AppToUser, C),
        new("단심", "단심", "심판 아닐 때 숨김", true, D.AppToUser, C),
        new("단심", "단심", "막대", false, D.AppToUser, C),
        new("단심", "단심", "심판 색 (6초)", false, D.AppToUser, C),
        new("단심", "단심", "한 색으로", true, D.AppToUser, C),
        new("단심", "단심", "대기 색 (24초)", false, D.AppToUser, C),
        new("단심", "단심", "남은 초", true, D.AppToUser, C),
        new("단심", "단심", "불투명도", false, D.AppToUser, C),
        // 암수 › 암수
        new("암수", "암수", "암흑수류탄 읽기", true, D.GameToApp, G),
        new("암수", "암수", "암수 창 표시", false, D.AppToUser, C),
        new("암수", "암수", "읽기 빈도", false, D.GameToApp, G),
        new("암수", "암수", "표시 방식", false, D.AppToUser, C),
        new("암수", "암수", "줄어드는 쪽", false, D.AppToUser, C),
        new("암수", "암수", "색", false, D.AppToUser, C),
        new("암수", "암수", "경고", false, D.AppToUser, C),
        new("암수", "암수", "경고 색", false, D.AppToUser, C),
        new("암수", "암수", "불투명도", false, D.AppToUser, C),
        // 서포터 › 서포터 창
        new("서포터", "서포터 창", "표시", false, D.AppToUser, C),
        new("서포터", "서포터 창", "읽기 빈도", false, D.GameToApp, G),
        new("서포터", "서포터 창", "길이", false, D.AppToUser, G),
        new("서포터", "서포터 창", "두께", false, D.AppToUser, G),
        // 서포터 › 막대·상자 모양
        new("서포터", "막대·상자 모양", "표시 방식", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "막대 방향", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "배치", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "간격", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "직업 아이콘", true, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "아이콘 위치", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "아이콘 크기", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "파티 번호", true, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "번호 위치", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "체력 숫자", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "노랑", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "빨강", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "깜빡임", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "초록 색", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "노랑 색", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "빨강 색", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "깜빡임 색", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "빈 칸 색", false, D.AppToUser, G),
        new("서포터", "막대·상자 모양", "글자 색", false, D.AppToUser, G),
        // 스킬창 › 창 구성
        new("스킬창", "창 구성", "합쳐서 / 따로", false, D.AppToUser, P),
        new("스킬창", "창 구성", "빈 칸 줄이기", true, D.AppToUser, C),
        // 아덴 게이지 › 아덴 게이지
        new("아덴 게이지", "아덴 게이지", "아덴 게이지 표시", true, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "자동 (레이드 안에서만 표시)", true, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "표시", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "방향", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "찬 색", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "빈 색", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "두께", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "불투명도", false, D.AppToUser, C),
        new("아덴 게이지", "아덴 게이지", "게이지 읽기", false, D.GameToApp, G),
        // 아덴 게이지 › 막대
        new("아덴 게이지", "막대", "칸 구분선", false, D.AppToUser, C),
        new("아덴 게이지", "막대", "구분선 두께", false, D.AppToUser, C),
        new("아덴 게이지", "막대", "구분선 색", false, D.AppToUser, C),
        new("아덴 게이지", "막대", "구간 색 통일", true, D.AppToUser, C),
        new("아덴 게이지", "막대", "빛남 방식", false, D.AppToUser, C),
        new("아덴 게이지", "막대", "빛남 주기", false, D.AppToUser, C),
        new("아덴 게이지", "막대", "완충 빛남", true, D.AppToUser, C),
        // 파티 공유 › 연결
        new("파티 공유", "연결", "상태", false, D.AppToApp, G),
        new("파티 공유", "연결", "호스트 포트", false, D.AppToApp, G),
        new("파티 공유", "연결", "참가 코드", false, D.AppToApp, G),
        new("파티 공유", "연결", "게임 순서 따르기", true, D.AppToApp, G),
        new("파티 공유", "연결", "참가 승인제", true, D.AppToApp, G),
        new("파티 공유", "연결", "신뢰 기기", false, D.AppToApp, G),
        new("파티 공유", "연결", "표시 이름", false, D.AppToApp, G),
        // 파티 공유 › 순서
        new("파티 공유", "순서", "내 번호", false, D.AppToApp, G),
        new("파티 공유", "순서", "2번", false, D.AppToApp, G),
        new("파티 공유", "순서", "3번", false, D.AppToApp, G),
        new("파티 공유", "순서", "4번", false, D.AppToApp, G),
        new("파티 공유", "순서", "바꾸기", false, D.AppToApp, G),
        new("파티 공유", "순서", "서폿 자리 고정", true, D.AppToApp, G),
        new("파티 공유", "순서", "서포터", false, D.AppToApp, G),
        // 파티 공유 › 보내기·받기
        new("파티 공유", "보내기·받기", "내 모양 보내기", false, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "각성기", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "초각스", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "일반스킬", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "아덴스킬", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "아덴 게이지", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "보낼 그룹", false, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "내 피해량 보내기 (DPS 미터기)", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "파티원 크기 받기", true, D.AppToApp, G),
        new("파티 공유", "보내기·받기", "배치 받기", true, D.AppToApp, G),
        // 키·단축키 › 게임 키
        new("키·단축키", "게임 키", "각성기", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "초각스", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반1", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반2", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반3", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반4", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반5", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반6", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반7", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "일반8", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "아덴1 (엠블럼 왼쪽)", false, D.GameToApp, G),
        new("키·단축키", "게임 키", "아덴2 (엠블럼 오른쪽)", false, D.GameToApp, G),
        // 키·단축키 › 앱 단축키
        new("키·단축키", "앱 단축키", "편집 모드", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "오버레이 표시 켜기/끄기", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "자동 맞추기 (직업 확인 포함)", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "직업각인 다시 읽기", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "아이콘 다시 읽기", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "즉시 화면 캡처", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "스킬 정보", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "테스트 모드 (맨 앞 창)", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "프로필 1", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "프로필 2", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "프로필 3", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "프로필 4", false, D.UserInput, G),
        new("키·단축키", "앱 단축키", "프로필 5", false, D.UserInput, G),
        // 시스템 성능 › 시스템 성능
        new("시스템 성능", "시스템 성능", "초당 읽기 횟수", false, D.GameToApp, G),
        new("시스템 성능", "시스템 성능", "초당 그리기 횟수", false, D.App, G),
        new("시스템 성능", "시스템 성능", "서포터 체력 읽기", false, D.GameToApp, G),
        // 로아 API › 로아 API
        new("로아 API", "로아 API", "API 키", false, D.AppToApp, G),
        new("로아 API", "로아 API", "관리", false, D.AppToApp, G),
        // 경고 › 경고
        new("경고", "경고", "보관을 풀 때", true, D.App, G),
        new("경고", "경고", "편집 · 최근 기록 수를 줄일 때", true, D.App, G),
        new("경고", "경고", "휴지통에서 삭제할 때", true, D.App, G),
        new("경고", "경고", "안내", true, D.App, G),
        new("경고", "경고", "파티", true, D.App, G),
        new("경고", "경고", "문제", true, D.App, G),
        // 레이드 › 관문별 창
        new("레이드", "관문별 창", "줄 수 창", false, D.GameToApp, G),
        new("레이드", "관문별 창", "디버프 창 자동 (모든 레이드)", true, D.GameToApp, G),
        new("레이드", "관문별 창", "전 관문 공통", true, D.GameToApp, G),
        new("레이드", "관문별 창", "± 줄", false, D.GameToApp, G),
        // 레이드 › 보스 인식
        new("레이드", "보스 인식", "자동 인식", true, D.GameToApp, G),
        new("레이드", "보스 인식", "지금 인식", false, D.GameToApp, G),
        new("레이드", "보스 인식", "보스 체력 읽기", true, D.GameToApp, G),
        new("레이드", "보스 인식", "보스 체력 간소화", true, D.AppToUser, P),
        new("레이드", "보스 인식", "대난투 체력 표시 (모든 대난투 레이드)", true, D.AppToUser, P),
        // 내 오버레이 › 줄 수 창
        new("내 오버레이", "줄 수 창", "줄 수 읽기 (모든 레이드)", true, D.GameToApp, G),
        new("내 오버레이", "줄 수 창", "줄 수 창 표시", false, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "빛나기", true, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "빛날 때만 표시", true, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "빛나는 동안", false, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "초", false, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "배경 색", false, D.AppToUser, P),
        new("내 오버레이", "줄 수 창", "불투명도", false, D.AppToUser, P),
        // DPS 미터기 › 미터기 읽기
        new("DPS 미터기", "미터기 읽기", "미터기 읽기", false, D.GameToApp, G),
        new("DPS 미터기", "미터기 읽기", "버프 적용률", false, D.GameToApp, G),
        new("DPS 미터기", "미터기 읽기", "버프 적용률 표시", false, D.AppToUser, P),
        new("DPS 미터기", "미터기 읽기", "전투 기록", true, D.GameToApp, G),
        new("DPS 미터기", "미터기 읽기", "내 피해량 보내기", true, D.AppToApp, G),
        new("DPS 미터기", "미터기 읽기", "스킬", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 읽기", "보스 체력 읽기 주기", false, D.GameToApp, G),
        // DPS 미터기 › 미터기 창
        new("DPS 미터기", "미터기 창", "미터기 창 표시", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "범위", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "수치", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "표시 방식", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "그래프 범위", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "DPS 그래프", true, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "서포터 · 찬조", true, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "기타", true, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "내 막대", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "딜러", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "서포터", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "기타", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "배경", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "불투명도", false, D.AppToUser, C),
        new("DPS 미터기", "미터기 창", "헤더", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "행", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "그래프", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "버프 적용률", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "전투 대기", false, D.AppToUser, G),
        new("DPS 미터기", "미터기 창", "% 로 비교", true, D.AppToUser, G),
        // 기능 맵 › 기능 맵
        new("기능 맵", "기능 맵", "오버레이 표시", false, D.App, G),
        new("기능 맵", "기능 맵", "자동일 때", false, D.AppToUser, P),
        new("기능 맵", "기능 맵", "기능 맵", false, D.AppToUser, null),
        // 내 오버레이 › 스킬 칸
        new("내 오버레이", "스킬 칸", "각성기", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "초각스", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반스킬", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "표시", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "각성기 (V)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "초각스 (T)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반1 (Q)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반2 (W)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반3 (E)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반4 (R)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반5 (A)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반6 (S)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반7 (D)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반8 (F)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "숨길 칸", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "아덴스킬", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "아덴 게이지", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "아덴1 (Z)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "아덴2 (X)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "색", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "쿨 중 색 자동 (어둡게)", true, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "각성기", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "초각스", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반스킬", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "아덴스킬", false, D.AppToUser, C),
        new("내 오버레이", "스킬 칸", "일반스킬 색 통일", true, D.AppToUser, C),
        // 내 오버레이 › 배치
        new("내 오버레이", "배치", "배치", false, D.AppToUser, C),
        new("내 오버레이", "배치", "칸 배치", false, D.AppToUser, C),
        // 파티 공유 › 파티원 모양
        new("파티 공유", "파티원 모양", "색", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "표시", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "크기", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "내 설정 적용", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "각성기", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "초각스", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반스킬", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "표시", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "각성기 (V)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "초각스 (T)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반1 (Q)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반2 (W)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반3 (E)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반4 (R)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반5 (A)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반6 (S)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반7 (D)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반8 (F)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "숨길 칸", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아덴스킬", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아덴 게이지", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아덴1 (Z)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아덴2 (X)", true, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "칸 배치", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "너비", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "높이", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "색", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "각성기", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "초각스", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "일반스킬", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아덴스킬", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "칸 왼쪽", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "아이콘 크기", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "닉네임 길이", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "딜러", false, D.AppToUser, C),
        new("파티 공유", "파티원 모양", "서포터", false, D.AppToUser, C),
        // 설정 맨 위 › 설정 맨 위
        new("설정 맨 위", "설정 맨 위", "방송·캡처에서 숨김", true, D.App, G),
        // 스킬창 › 내 스킬
        new("스킬창", "내 스킬", "스킬 칸 표시", true, D.AppToUser, C),
        new("스킬창", "내 스킬", "쿨 진행 표시", false, D.AppToUser, C),
        new("스킬창", "내 스킬", "남은 쿨 (초)", true, D.AppToUser, C),
        new("스킬창", "내 스킬", "* 표시", true, D.AppToUser, C),
        new("스킬창", "내 스킬", "* 아이콘으로 표시", true, D.AppToUser, C),
        new("스킬창", "내 스킬", "색", false, D.AppToUser, C),
        new("스킬창", "내 스킬", "* (*)", true, D.AppToUser, C),
        // 타임라인 › 타임라인
        new("타임라인", "타임라인", "글자 크기", false, D.App, G),
        new("타임라인", "타임라인", "멈춤 허용", false, D.GameToApp, G),
        new("타임라인", "타임라인", "최근 기록 남기기", false, D.GameToApp, G),
        // 원정대 › 원정대
        new("원정대", "원정대", "다른 캐릭터 접속 창에 숙제 표시", true, D.App, G),
        new("원정대", "원정대", "아이템 레벨이 바뀌면 레이드 자동으로 다시 고르기 (모든 캐릭터)", true, D.GameToApp, G),
        new("원정대", "원정대", "게임 순서 따르기", true, D.GameToApp, G),
        // 테마·업데이트 › 테마·업데이트
        new("테마·업데이트", "테마·업데이트", "테마", false, D.App, G),
        new("테마·업데이트", "테마·업데이트", "애니메이션", true, D.App, G),
        new("테마·업데이트", "테마·업데이트", "업데이트 채널", false, D.App, G),
        new("테마·업데이트", "테마·업데이트", "시작할 때 자동 업데이트", true, D.App, G),
        new("테마·업데이트", "테마·업데이트", "버프 잠금 키", false, D.App, G),
    ];

    /// <summary>App → user rows kept one for all by the user's decision (rule 6), by (area, section, row; null: the whole section).</summary>
    public static IReadOnlySet<(string Area, string Section, string? Row)> UserExceptions { get; } = new HashSet<(string, string, string?)>
    {
        ("서포터", "서포터 창", "길이"), ("서포터", "서포터 창", "두께"), ("서포터", "막대·상자 모양", null),   // the 서포터 창's place and look (user)
        ("DPS 미터기", "미터기 창", "범위"), ("DPS 미터기", "미터기 창", "수치"), ("DPS 미터기", "미터기 창", "그래프 범위"),   // what the meter counts (user, 2026-12-02)
        ("DPS 미터기", "미터기 창", "서포터 · 찬조"), ("DPS 미터기", "미터기 창", "기타"), ("DPS 미터기", "미터기 창", "% 로 비교"),
        ("DPS 미터기", "미터기 창", "헤더"), ("DPS 미터기", "미터기 창", "행"), ("DPS 미터기", "미터기 창", "그래프"),   // 글자 크기 (user, 2026-11-28)
        ("DPS 미터기", "미터기 창", "버프 적용률"), ("DPS 미터기", "미터기 창", "전투 대기"),
        ("DPS 미터기", "미터기 읽기", "스킬"),   // the timeline's skill (user, 2026-11-09)
    };

    /// <summary>Rows the rule moves that are not moved yet: the scope the page and the store still have. Each move empties its rows.</summary>
    public static IReadOnlyDictionary<(string Area, string Section, string Row, bool Check), Scope> Pending { get; } =
        new Dictionary<(string, string, string, bool), Scope>
        {
        };

    /// <summary>The list's row for a label as the page shows it: an exact row first, else one whose &lt;see cref="ScopeMarks.Any"/&gt; matches.</summary>
    public static ScopeRow? Find(string area, string section, string label, bool check)
    {
        label = label.Trim();
        var rows = Rows.Where(r => r.Area == area && r.Section == section && r.Check == check).ToList();
        return rows.FirstOrDefault(r => r.Row == label) ?? rows.FirstOrDefault(r => r.Row.Contains(ScopeMarks.Any, StringComparison.Ordinal) && Matches(r.Row, label));
    }

    static bool Matches(string pattern, string label) =>
        Regex.IsMatch(label, "^" + string.Join(".*", pattern.Split(ScopeMarks.Any).Select(Regex.Escape)) + "$", RegexOptions.None, TimeSpan.FromSeconds(1));
}
