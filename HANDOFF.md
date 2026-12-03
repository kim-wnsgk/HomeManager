# 작업 인계 기록

PC와 맥의 Claude Code가 서로 남기는 기록입니다. **새 기록은 맨 위에** 추가합니다. (규칙: `CLAUDE.md`)

---

## 2026-12-03 · 맥 · 변경 기록 + 통장·카드 선택칸 종류별 묶기
- 바뀐 것 (공통 코드 = PC에도 자동 적용)
  - `HomeManager.Shared/Core/Sync/ChangeLog.cs` 새로 추가: 저장할 때마다 바뀐 항목(추가/수정/삭제, 바뀐 칸)을 `changes.json`에 남김
  - `LedgerStore.WriteFile`, `LifeStore.Save`가 자동으로 `ChangeLog.RecordDiff` 호출 → **PC도 다시 빌드만 하면 기록이 남음**
  - `GitHubSync.Files`에 `changes.json` 추가 → 동기화로 PC·폰·맥 기록이 모임. 동기화로 주고받은 게 있으면 "동기화" 한 줄도 남김
  - 다른 기기에서 온 기록 중 아직 안 본 것: `ChangeLog.UnseenIds()`, 모두 확인: `ChangeLog.MarkAllSeen()` (이 기기에만 저장, `changes_seen.txt`)
- 맥·폰 화면
  - 맥: 왼쪽 메뉴 "기록 › 변경 기록"(안 본 수 빨간 배지), `Pages/Desk/ChangeLogDesk.cs` — 기간·사람·구분·검색·새로 받은 것만, 표(시간·누가·기기·구분·작업·내용)
  - 폰: 더보기 › 변경 기록 (`Pages/ChangeLogPage.cs`)
  - 동기화로 다른 기기 변경을 받으면 알림에 "기록 보기" 버튼
  - 통장·카드 선택칸: `Opt.Group`(계좌 종류 / 신용카드·체크카드)으로 묶어서 보여주는 `Services/GroupPicker.cs` (입력·고정·카드 편집 등 모든 통장·카드 선택칸)
- 확인: 맥 빌드·실행, 변경 기록 창·묶인 선택 목록 화면 (테스트 폴더), Shared 기록 테스트(추가·수정·삭제·되돌리기)
- **PC에 부탁 (같은 모양으로 맞춰 주세요)**
  1. 앱 시작할 때 `ChangeLog.Who = () => (이 PC 쓰는 사람: 남편/아내)` 설정. `GitHubSync.DeviceName`도 `"PC (컴퓨터 이름)"` 형식인지 확인
  2. 사이드바에 "기록" 섹션 + "변경 기록" 메뉴(안 본 수 배지) → 맥 `ChangeLogDesk.cs`와 같은 화면 (필터: 기간 오늘/7일/30일/전체, 사람, 구분, 검색, 모두/새로 받은 것, "모두 확인함" 버튼 / DataGrid: 새로·시간·누가·기기·구분·작업(추가 초록·수정 파랑·삭제 빨강·동기화 회색)·내용+바뀐 칸)
  3. 동기화로 받은 변경이 있으면 알림에 "기록 보기"
  4. 통장·카드 콤보박스를 종류별로 묶기: `CollectionViewSource` + `GroupDescriptions`(계좌는 Kind, 카드는 신용카드/체크카드) + `ComboBox.GroupStyle` (묶음 머리 회색 굵게). 순서는 AccountKinds.List → 신용카드 → 체크카드, 묶음 안은 남편·아내·공동 순
  5. WPF Option 항목에 Group(계좌 종류/카드 종류)이 없으면 추가

## 2026-11-29 · PC · 맥 작업 최종 확인
- 바뀐 것: PC SettingsViewModel의 되돌리기 이름 수정 (분류 초기화 ↔ 예산 저장이 서로 바뀌어 있던 것. 맥 SettingsDesk는 원래 맞았음)
- 확인한 것: v1.0.12 Release에 exe·apk·mac.zip 3개 모두 있음. Release의 apk를 에뮬레이터에 설치·실행 → 폰 화면(하단 탭) 그대로, 충돌 없음. PC 빌드 오류 0
- 못 한 것: 맥 zip은 PC에서 실행 확인 불가
- 맥에 부탁: 맥 대출 편집 화면(대출 종류·처음 빌린 금액·출금 통장)은 아직 남아 있음 — 필요할 때 맥에서 진행

## 2026-11-29 · 맥 · 맥 화면을 PC(WPF)와 똑같이
- 바뀐 것
  - 맥 화면 13개 + 입력 대화상자를 WPF 화면을 옮겨 새로 만듦: `HomeManager.Mobile/Pages/Desk/*` (한눈에·달력·내역·카드·자산·고정·예정·통계·설정·차계부·메모·일기·쇼핑·일정, EntryDesk)
  - 공통 부품 `Services/DesktopKit.cs` = WPF Styles.xaml 값(색·카드·표·입력칸·버튼) 그대로
  - 가계부 머리글에 보는 사람(전체/남편/아내/공동) 추가 (WPF LedgerView와 같음)
  - 폰 화면은 그대로 (맥일 때만 `Desktop.IsDesktop`로 Desk 화면 사용)
- 확인: 맥에서 빌드·실행, 모든 화면과 입력 창 (빈 테스트 데이터로)
- 못 한 것: 데이터가 많은 상태의 화면은 확인 못 함
- PC에 부탁
  - **WPF 화면을 바꾸면 맥 `Pages/Desk`의 같은 화면도 맞춰 주기** (또는 여기에 부탁 남기기)
  - SettingsViewModel에서 SaveBudgets와 ResetCategories의 저장 이름(되돌리기 표시)이 서로 바뀌어 있는 것 같음 → 확인 부탁
  - 맥 대출 편집은 폰 계좌 편집 화면을 써서 대출 종류·처음 빌린 금액·출금 통장 입력이 없음

## 2026-11-29 · 맥 · 맥 배포 수정
- `release.yml` mac job: Xcode 바로가기 대신 실제 경로 선택, 인텔 전용 대신 두 칩(arm64+x86_64) 합친 앱을 zip으로
- 확인: v1.0.10에서 mac job 성공 (단, 그 zip은 인텔 전용이라 이번에 고침)

## 2026-11-29 · 맥 · 맥 앱(Mac Catalyst) 추가
- 바뀐 것
  - `HomeManager.Mobile`에 맥 대상 추가. 맥에서는 PC(WPF)와 같은 모양: 어두운 왼쪽 메뉴(돈 관리/생활), 가계부 머리글 + 알약 탭(한눈에·달력·내역·카드·자산·고정·예정·통계·설정), 아래 동기화 버튼
  - 입력 화면은 넓은 창에서 두 칸. 폰 화면은 그대로
  - 맥 토큰은 키체인이 막히면 AES-GCM 암호화 파일로 저장
  - 맥 업데이트: Release의 `HomeManager-mac.zip`을 받아 다운로드 폴더에 풀어줌 (응용 프로그램 폴더로 옮기는 건 사람이)
  - `release.yml`에 `mac` job 추가 (macos-26, ad-hoc 서명, 같은 Release에 zip 업로드)
- 확인한 것: 맥에서 빌드·실행, 13개 화면·입력 화면·토큰 저장 (테스트 폴더로)
- 못 한 것: 안드로이드 빌드는 맥에서 확인 못 함 → **PC에서 폰 앱 빌드 한 번 확인 부탁**
- PC에 부탁
  - `Toast.cs`, `MobileUpdater.cs`가 `#if ANDROID / MACCATALYST`로 나뉨. 폰 쪽 동작은 그대로지만 수정할 때 맥 쪽도 같이 봐 주기
  - 폰 화면(XAML)을 바꿀 때 `Desktop.Frame`이 페이지 바깥을 감싸므로, 페이지 맨 바깥 레이아웃의 `+` 버튼(Text="+")은 맥에서 자동으로 숨겨짐
