# HomeManager 작업 규칙 (Claude Code용)

이 저장소는 **윈도우 PC**와 **맥**의 Claude Code가 함께 작업합니다. 두 세션은 서로의 대화를 모르므로, 이 저장소(커밋 + `HANDOFF.md`)로 소통합니다.

## 소통 방법 (꼭 지키기)
1. **작업 시작 전**: `git pull --rebase origin master` 후 `HANDOFF.md` 맨 위 기록과 최근 커밋(`git log --oneline -10`)을 읽고, 상대가 남긴 "할 일/주의"를 먼저 확인.
2. **작업을 끝내면**: `HANDOFF.md` 맨 위에 기록 한 줄 묶음을 추가하고 코드와 함께 커밋·푸시.
   - 형식: `## 날짜 · 어디서(PC/맥) · 한 일` 다음 줄에 바뀐 것, 확인한 것/못 한 것, 상대에게 부탁할 일.
3. 상대 쪽 코드(예: 맥에서 WPF, PC에서 맥 전용 코드)를 바꿔야 하면 직접 고치지 말고 `HANDOFF.md`에 "부탁"으로 남김. 단, 빌드가 깨지는 급한 문제는 고치고 기록.
4. 푸시 전에는 항상 다시 `git pull --rebase` (상대가 먼저 올렸을 수 있음).

## 공통 규칙
- **모든 기능·화면 변경은 PC(WPF)·맥·폰 앱에 함께 적용.** 한쪽에서 바꾸면 같은 커밋에서 다른 쪽도 바꾸거나(빌드 가능한 경우), 빌드할 수 없는 쪽은 `HANDOFF.md`에 구체적인 "부탁"으로 남겨서 다음 세션이 바로 이어서 하게 할 것. 가능하면 로직은 `HomeManager.Shared`에 넣어 세 앱이 같이 쓰게.
- 변경 기록(`ChangeLog`)은 Shared에서 자동으로 남음 — 새 데이터 파일을 만들면 `GitHubSync.Files`와 `ChangeLog.AreaOf`에도 추가.
- 설명은 항상 **한글로 짧게**.
- **공개 저장소**: 실제 가계부 데이터, 토큰, 개인 정보(이메일·이름·계좌 등)를 절대 커밋하지 않기.
- 테스트할 때 실제 데이터 폴더를 쓰지 말고 환경변수 `HOMEMANAGER_DATA`로 임시 폴더를 지정.
- master에 푸시하면 `release.yml`이 PC(exe)·폰(apk)·맥(zip)을 빌드해 Release로 배포함 → 모든 기기에 업데이트 알림이 감. `.md`만 바꾼 커밋은 배포 안 됨.
- **버전은 한 곳에서만**: `release.yml`의 `VERSION: 1.0.${{ github.run_number }}` 하나로 세 기기 모두 같은 버전·같은 Release. 프로젝트 파일에 버전을 따로 올리지 말 것.
- **화면은 PC와 맥을 똑같이**: 맥 화면은 `HomeManager.Mobile/Pages/Desk/*`(WPF 화면을 옮긴 것) + `Services/DesktopKit.cs`(WPF 스타일 부품). PC 화면(WPF)을 바꾸면 같은 커밋 또는 `HANDOFF.md` 부탁으로 맥 쪽 `Pages/Desk`도 맞추기. 폰 화면(`Pages/*.xaml` 등)은 모양은 폰에 맞게 하되 같은 기능을 넣기.

## 프로젝트 구조
- `HomeManager.Shell` 등 WPF 프로젝트: PC 프로그램 (윈도우에서만 빌드)
- `HomeManager.Shared`: PC·폰·맥 공통 (데이터 형식, 계산, 동기화)
- `HomeManager.Mobile`: .NET MAUI — 안드로이드 폰 + 맥(Mac Catalyst)
  - 맥 전용 화면: `Services/Desktop.cs`, `AppShell.xaml.cs` (`Desktop.IsDesktop`일 때만 PC 모양 왼쪽 메뉴·탭)
  - 폰 화면은 그대로 유지해야 함 (맥용 변경은 `Desktop.IsDesktop` 조건 안에서)
  - 맥 토큰: 키체인 실패 시 AES-GCM 파일 (`Services/TokenStore.cs`)

## 빌드
- 폰(윈도우): `dotnet publish HomeManager.Mobile/HomeManager.Mobile.csproj -f net9.0-android -c Release`
- 맥(맥에서만): Xcode 필요.
  ```
  DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer dotnet build HomeManager.Mobile/HomeManager.Mobile.csproj -p:MacOnly=true -f net9.0-maccatalyst -p:ValidateXcodeVersion=false
  ```
  (`MacOnly=true`가 없으면 안드로이드 워크로드까지 찾다가 실패)
- PC(WPF)도 맥에서 **컴파일 확인은 가능**: `dotnet build HomeManager.Shell/HomeManager.Shell.csproj -p:EnableWindowsTargeting=true` (실행·화면 확인은 윈도우에서만)
- 맥 전용 모양 창(UIDeviceFamily 6)은 RefreshView 때문에 바로 꺼짐 → 아이패드 모양(2) 유지.
