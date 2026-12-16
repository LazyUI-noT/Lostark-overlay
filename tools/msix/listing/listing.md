# Microsoft Store listing (Korean only; user-trust.plan.md)

The text the user pastes into Partner Center for the first submission. Later submissions through `msstore` keep it.

## 제품 이름

GaugeOverlay

## 설명 (Description)

로스트아크(KR) 전용 화면 오버레이입니다. 게임이 켜져 있지 않아도 동영상(테스트 모드)으로 미리 써 보거나 저장된 전투 기록·설정을 열 수 있습니다.

게임 화면을 읽어 스킬 쿨타임, 아덴 게이지, 버프, 단심, 암수를 캐릭터 가까이에 작게 띄웁니다. 보스 체력을 숫자로 보여 주고,
전투마다 기록을 남겨 타임라인과 미터기로 다시 보고 비교합니다. 이번 주 숙제는 ESC 메뉴의 다른 캐릭터 접속 창에 띄웁니다.
파티원 체력을 체력 창에 모아 보여 주고, 무기 내구도가 떨어지면 알려 줍니다. 파티원끼리 쿨타임과 게이지를 나눠 볼 수도 있습니다.

설정과 기록은 백업 파일 하나로 내보내 다른 PC에서 가져올 수 있습니다.

화면의 픽셀만 읽습니다. 게임 파일, 메모리, 패킷은 건드리지 않고 게임에 입력을 보내지도 않습니다. 이런 화면 인식 도구에
대한 스마일게이트의 공식 판단은 찾지 못했습니다. 사용에 따른 책임은 사용자에게 있습니다.

무료 앱입니다. Microsoft Store 판은 Store가 업데이트합니다. 새 기능이 담긴 버전(0.Y.0)이 Store에 올라오고,
GitHub의 zip 판보다 며칠 늦을 수 있습니다.

## 주요 기능 (Product features)

- 스킬 쿨타임과 아덴 게이지를 캐릭터 가까이에 표시
- 버프 막대, 단심, 암수 표시
- 보스 체력 숫자, 전투 기록, 미터기
- ESC 메뉴 다른 캐릭터 접속 창의 주간 숙제
- 체력 창: 파티원 체력을 막대로 표시
- 무기 내구도 경고
- 파티 공유: 파티원의 쿨타임과 게이지
- 설정 · 기록 · 숙제 백업 내보내기와 가져오기

## 검색어 (Search terms)

로스트아크, 로아, 오버레이, 쿨타임, 아덴 게이지, 숙제, 미터기

## 개인정보 처리방침 URL

https://github.com/LazyUI-noT/Lostark-overlay/blob/main/docs/privacy.md

## 지원 연락처

https://github.com/LazyUI-noT/Lostark-overlay/issues

## 카테고리

유틸리티 및 도구 (Utilities & tools). Not 게임: it is a tool beside a game, not a game.

## runFullTrust justification (Submission options → Restricted capabilities; English)

GaugeOverlay is a WPF desktop app. It needs full trust to capture the Lost Ark game window with Windows Graphics Capture
(or Desktop Duplication as a fallback), to draw topmost, click-through overlay windows that are excluded from capture,
to register global hotkeys and a tray icon, and to exchange party data with other players' PCs over UDP. It does not
read or change game files or memory and does not send input to the game.

## Notes for certification (English)

In-game overlays read the Lost Ark (Korea) PC client when running; without the game running, you can still open the settings window from the tray icon (double-click), inspect timelines/settings, or test overlays over videos using Video (Test Mode, Ctrl+Shift+T). Game names and skill icons belong to Smilegate RPG and are
shown only to match what the game shows.

## Screenshots

From `reference/video-test/shot.ps1` (1920×1080 or larger, PNG): the in-game overlay (`docs/readme/ingame.png`), 설정's
main page, the 기능 맵, a fight record. Logo: `tools/msix/listing/logo-300.png` (1:1 Store logo).

## Age rating

Answer the IARC questionnaire as a utility: no violence, no user-generated content shared publicly, no purchases. Party
sharing exchanges names with chosen players only.
