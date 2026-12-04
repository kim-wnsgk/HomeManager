# 작업 인계 기록

PC와 맥의 Claude Code가 서로 남기는 기록입니다. **새 기록은 맨 위에** 추가합니다. (규칙: `CLAUDE.md`)

---

## 2026-12-04 · PC · 한눈에: 지출 흐름 요약·분류 눌러 내역 보기
- 공통 새 `MonthInsights` (Shared): `Pace`(하루 평균·이대로면 월말 약 얼마), `TopCategoryChange`(지난달 같은 기간보다 가장 많이 늘거나 준 분류, 1만 원 이상만), `DailyAllowance`(예산 남은 돈 ÷ 남은 날)
- PC·맥 대시보드: 지출 타일에 "식비에 지난달보다 …원 더 썼어요" 줄 추가, 속도 계산은 `MonthInsights`로 통일. 분류 막대를 누르면 PC는 내역 탭(그 달·지출·그 분류), 맥은 `StatsDesk.DrillPage`
- 폰 한눈에: PC·맥에만 있던 저축률·하루 평균/월말 예상, 분류 변화 줄, 예산 "하루 …원씩" 추가. 분류 막대 누르면 내역 탭이 그 달·그 분류로 열림(위에 "분류: 식비 ✕" 칩으로 해제), 최근 내역에 "전체 보기 ›"
- 확인: PC·안드로이드 빌드 오류 0, PC 스모크(변화 줄·누르면 내역 탭 필터·바인딩 오류 0), 에뮬레이터(요약 줄들, 식비 누르기 → 2건만, 칩으로 해제, 전체 보기)
- **맥에 부탁**: 한눈에 지출 타일의 새 줄과 분류 막대 누르기 → 분류 내역 창이 뜨는지 실행 확인

---

## 2026-12-04 · PC · 입력 편하게: 자주 쓰는 내역, 분류 많이 쓴 순, PC 단축키
- 공통(`EntryWriter.QuickPicks`, `CategoriesByUse`): 최근 120일에 같은 내용·분류·금액으로 2번 이상 쓴 내역을 "자주 쓰는 내역"으로, 분류는 최근 90일 많이 쓴 순
- 내역 추가 화면(PC·폰·맥, 새로 쓸 때만): 종류 아래 "자주 쓰는 내역 (누르면 채워져요)" 버튼 → 내용·분류·금액·결제수단·카드·계좌 한 번에 채움
- 폰 분류 칩: 많이 쓴 8개만 보이고 "전체 보기 (N) ▾ / 접기"로 펼침 (스크롤 줄임). PC·맥 분류 목록도 많이 쓴 순
- PC 단축키: Ctrl+1~8 가계부 탭, Ctrl+F 내역 검색 칸, F5 동기화 (탭 툴팁·검색 라벨에 표시)
- `IDEAS.md`: 신혼부부용 기능 아이디어 6개 보관 (나중에)
- 확인: PC·안드로이드 빌드 오류 0, PC 스모크(가짜 데이터: 자주 쓰는 내역 4개·눌러 채우기·수정 땐 숨김·바인딩 오류 0), 에뮬레이터(자주 쓰는 내역 눌러 채우기, 분류 전체 보기/접기)
- **맥에 부탁**: 내역 추가 창(`Pages/Desk/EntryDesk.cs`)의 "자주 쓰는 내역" 버튼 줄이 잘 보이고 누르면 채워지는지 실행 확인. 가능하면 PC처럼 ⌘1~8(가계부 탭)·⌘F(검색)·⌘R(동기화) 단축키도 (MenuBarItem KeyboardAccelerators)

---

## 2026-12-04 · PC · 폰 업데이트를 확인 창 없이 (자기 자신 설치)
- 폰(`Services/MobileUpdater.cs`, 새 `Platforms/Android/AndroidSelfInstaller.cs`): 설치 화면을 여는 대신 안드로이드 설치 세션(PackageInstaller)으로 직접 설치, 안드로이드 12+는 `USER_ACTION_NOT_REQUIRED` → 확인 창 없이 업데이트 후 앱이 닫힘(다시 열면 새 버전)
  - 'HomeManager 앱 설치 허용'이 꺼져 있으면 안내 후 그 설정 화면을 엶(처음 한 번). 세션 방식이 실패하면 예전처럼 설치 화면
  - 확인이 필요하다고 하면(`PendingUserAction`) `InstallResultReceiver`가 확인 창을 띄움. 매니페스트에 `UPDATE_PACKAGES_WITHOUT_USER_ACTION`
- 맥 업데이트 코드는 그대로 (`#if MACCATALYST` 부분 안 건드림)
- 확인: 안드로이드 빌드 오류 0. 에뮬레이터(안드로이드 15)에 정식 서명 1.0.1을 깔고 → [설치] → 허용 안내·설정 화면 → 허용 후 [설치] → 확인 창 없이 Release 1.0.28로 바뀜(installer = HomeManager)
- 주의: 실제 폰은 이 코드가 든 버전을 설치할 때까지는 예전 방식이라 한 번 더 확인 창이 뜸. 삼성 '자동 차단기'가 켜져 있으면 막힘(폰 설정에서 꺼야 함)
- 주의: PC 에뮬레이터(hm_test)의 앱이 이제 정식 서명 1.0.28 → 디버그 빌드를 깔기 전에 `adb uninstall com.kimwnsgk.homemanager`
- 맥에 부탁: 없음 (맥 빌드에서 `MobileUpdater.cs` 컴파일만 한 번 확인해 주면 좋음)

## 2026-12-04 · PC · 메모·쇼핑을 메뉴 하나 + 탭 두 개로 (PC·폰·맥)
- 데이터(memos.json, shopping.json)와 각 화면은 그대로, 들어가는 곳만 하나로 합침
- PC: 왼쪽 메뉴 "메모·쇼핑" 하나, 화면 위 탭(메모 / 쇼핑 리스트), 마지막에 본 탭으로 열림 (`ShellViewModel.MemoShopTab`, `MainWindow` 콘텐츠 위 탭)
- 폰: 더보기 › 생활 "메모·쇼핑" 타일 → `MemoShopPage`(새 `TabHostPage`: 원래 VmPage 내용을 탭으로 옮겨 담음, 마지막 탭 기억)
- 맥: 사이드바 "메모·쇼핑"(memo·shopping 둘 다 강조), 머리글 아래 탭 (`Desktop.Frame(..., tabs: MemoShopTabs)` — 가계부 탭 막대를 다른 탭 목록에도 쓰게 바꿈)
- 확인: PC 빌드·테스트(탭 이동·마지막 탭), 안드로이드 빌드 + 에뮬레이터(탭 전환·쇼핑 추가·마지막 탭)
- 맥에 부탁: 사이드바 "메모·쇼핑"과 위쪽 탭 두 개가 잘 보이고 오가는지 확인

## 2026-12-04 · PC · 결혼가계부·혼수준비부·신행부, 통장 내역, 변경 기록 잡음 제거 (PC·폰·맥)
- 공통
  - `Shared/Life/WeddingModels.cs`: 장부 3개(결혼/혼수/신행) 한 파일 `wedding.json` (GitHubSync.Files·ChangeLog.AreaOf "결혼 준비" 추가). 분류·상태·합계·다음 단계(`WeddingLogic.Advance`)·예시 글자 모두 여기
  - `LedgerStore.AccountStatement(a)` + `StatementLine` + `StatementPeriods`(기간·검색·합계): 통장에 들어오고 나간 내역과 그때 잔액 (`AccountBalance`와 같은 규칙)
  - 변경 기록: 일기·"동기화" 줄·주가/표시용 자동 값(LastPrice·PriceTime·Display·CycleStartDay 등)만 바뀐 수정은 안 남기고 예전 것도 숨김. 실제 값이 안 바뀐 '수정'도 안 남김
- PC: 왼쪽 메뉴 "결혼 준비" 3개(`WeddingView`), 자산 탭 계좌 줄 "내역" 버튼 → 통장 내역 창(`AccountStatementView`, 기간·검색·두 번 눌러 고치기)
- 폰: 더보기 › "결혼 준비" 타일 3개(`Pages/WeddingPages.cs`, 줄 누르면 다음 단계/수정/지우기, ＋로 추가, 예산·날짜 접기), 자산 탭에서 계좌 누르면 통장 내역(거기서 계좌 수정·번호 복사), 계좌 수정 화면에 "이 통장 내역 보기"
  - 폰 다듬기: 목록 줄 왼쪽이 괜히 들어가 있던 것(아이콘·뱃지 없는 줄) 고침, "지난달 같은 기간보다 0원 같아요" 문구 고침(PC·맥도)
- 맥: 사이드바 "결혼 준비" 3개(`Pages/Desk/WeddingDesk.cs`, PC와 같은 배치), 자산 계좌 줄 "내역" 버튼 → `AccountStatementDesk`
- 확인: PC 빌드 오류 0 + 테스트 폴더로 결혼 3장부·상태 바꾸기·합계·통장 내역 숫자·화면 확인. 안드로이드 빌드 오류 0(맥 Desk 코드도 컴파일됨), 에뮬레이터(가짜 데이터)에서 결혼가계부 추가·상태·되돌리기, 통장 내역 확인
- 못 한 것: 맥 실제 실행 화면
- 맥에 부탁: 결혼가계부·혼수준비부·신행부 화면과 자산 › 계좌 "내역" 실제로 열어서 모양·동작 확인(특히 날짜 체크·DatePicker, 오른쪽 편집 칸 스크롤), 이상하면 고치고 기록

## 2026-12-03 · PC · 주가 자동 값 기록 제외, 선택칸 묶기·계좌번호 복사(PC), 끌 때 표시
- 공통(`ChangeLog.cs`): 주식 시세 자동 값(LastPrice·ChangePct·PriceTime·MarketStatus)만 바뀐 '수정'은 기록 안 함. 예전에 남은 그런 기록도 `Load`에서 걸러서 안 보이고, 다음 저장 때 파일에서도 빠짐 → 맥·폰도 다음 빌드부터 같음
- PC 부탁 처리 완료
  - 통장·카드 선택칸 종류별 묶기: `Core/Helpers/ComboGrouping.cs`(모든 ComboBox 기본 스타일에서 켜짐, `IGroupedItem`인 항목만 묶음) + WPF `Option`에 Group/GroupOrder (계좌 = AccountKinds.List 순서, 카드 = 신용카드→체크카드→간편결제). "(선택 안 함)"은 머리글 없이 맨 위
  - 계좌번호 복사: 설정 › 계좌 표 "복사" 버튼, 자산 탭 계좌 줄 "복사" 버튼, 둘 다 오른쪽 클릭 "계좌번호 복사" → 토스트 (`Core/Helpers/Clip.cs`, `AppToast`)
- PC 끌 때: 화면 가운데 "동기화하고 닫는 중이에요" 창(돌아가는 아이콘·진행 막대), 6초 넘으면 "기다리지 않고 닫기" 버튼 (`MainWindow`)
- 확인: PC 빌드 오류 0, 테스트 폴더로 기록 걸러짐·묶음 순서·복사·토스트·닫는 중 화면
- 맥에 부탁: 없음 (변경 기록 거르기는 공통 코드라 자동)

## 2026-12-03 · PC · 변경 기록 화면 (PC)
- 바뀐 것: 왼쪽 메뉴 "앱 › 변경 기록"(안 본 수 빨간 숫자) — 맥 `ChangeLogDesk`와 같은 화면. `Shell/ViewModels/ChangeLogViewModel.cs`, `Shell/Views/ChangeLogView.xaml` (필터: 기간·사람·구분·검색·모두/새로 받은 것, "모두 확인함", 표: 새로·시간·누가·기기·구분·작업 색·내용+바뀐 칸, 최근 300줄)
- 동기화에서 충돌이 있으면 PC 알림에 "변경 기록에서 확인" 안내
- 확인: PC 빌드 오류 0, 가짜 기록으로 화면·필터·모두 확인함·배지 동작 (테스트 폴더)
- 아직 남은 PC 부탁: 통장·카드 콤보 종류별 묶기, 계좌번호 복사 버튼

## 2026-12-03 · 맥 · 화면 이동 속도 최적화
- 측정(내역 3,000건): 화면 다시 가기 0.34~0.83초 → 0.09~0.12초. 원인은 계산이 아니라 화면을 매번 처음부터 다시 그리는 것
- 맥: `DK.DPage`가 데이터 버전(`AppState.DataVersion`)·날짜가 그대로면 다시 그리지 않음. `RaiseChanged` 여러 번 → 한 번만 그림. 동기화 시작·끝에는 앱 설정 화면만 다시 그림(`RefreshOnSyncState`). 왼쪽 메뉴는 부품을 한 번만 만들고 색만 바꿈. 내역 처음 100줄(더 보기), 변경 기록 200줄
- 공통: `LedgerStore.Version`, `ChangeLog.Load/UnseenIds`는 파일이 그대로면 캐시
- PC: `LedgerPageBase.Render/RenderIfStale` — 탭 이동 때 데이터·보기 필터·날짜가 그대로면 다시 계산 안 함 (데이터 바뀜·보기 전환은 바로 다시 그림)
- PC에 부탁: 탭 이동 속도 체감 확인, 혹시 어떤 화면이 갱신 안 되는 곳이 있으면 그 화면은 `Render()`로 바꾸기

## 2026-12-03 · 맥 · 앱 설정을 왼쪽 메뉴로 분리 + 체크카드 결제일 정리
- **가계부 › 설정 탭**은 계좌·카드·분류·예산만. **왼쪽 메뉴 › 앱 › 설정**에 동기화·이 기기(PC) 사용자·업데이트·데이터·백업·로그 (PC: `LedgerViewModel.ShowAppSettings`, `SettingsViewModel.AppMode`, `ShellViewModel.NavigateAppSettings` / 맥: `SettingsDesk.Create(app: true)`, 사이드바 "앱" 구역에 변경 기록·설정)
- **체크카드·간편결제는 결제일 없음**: 저장할 때 PaymentDay·CycleStartDay = 0. 목록·청구서 문구는 `LedgerStore.CardFlowText` ("국민 통장에서 바로 출금" / "현대카드 M 청구로" / "매월 14일 결제 · …")
- 신용카드 청구서 내역에 그 카드에 연결한 간편결제 사용분도 포함 (`ChargesCard`), 간편결제 자체 사용액도 계산
- 확인: PC·맥 빌드, 맥 화면(앱 설정·가계부 설정·카드 탭). PC 화면은 못 봄 → PC에서 왼쪽 메뉴 "앱 › 설정" 확인 부탁
- 폰은 더보기 화면이 이미 동기화와 가계부 설정을 나눠 두고 있어서 그대로 둠

## 2026-12-03 · 맥 · 끌어서 순서 바꾸기 · 내역 메모 · 간편결제/포인트 · 저장 전 합치기
- **끌어서 순서 바꾸기 (PC·맥·폰)**: 계좌·카드, 분류, 메모·쇼핑, 고정·예산. 보이는 순서 = 데이터 목록 순서(묶음은 유지, 사람·금액·날짜 정렬 제거). 공통 `Shared/Core/Helpers/ListOrder.cs`, PC `Core/Helpers/DragReorder.cs`, 맥·폰 `Mobile/Services/Reorder.cs` + `Pages/Desk/DeskListKit.cs`, `Pages/ReorderUI.cs`. 메모는 "내 순서"(기본) + 고정 먼저, 새 메모는 맨 위·복제본은 원본 아래. 쇼핑은 다른 분류 위에 놓으면 그 분류로
- **내역 메모**: 내역이 나오는 모든 목록에 "📝 메모" 회색 둘째 줄 (PC·맥·폰)
- **간편결제**: 카드 종류에 "간편결제"(네이버페이 등). 신용카드에 연결하면 그 카드 청구서로(`LedgerStore.ChargesCard`), 아니면 연결 통장에서 바로 출금. `CardInfo.LinkedCardId`, `PayMethods.CardKinds/HasBill`
- **포인트**: 계좌 종류 "포인트"(네이버포인트 등 `Defaults.Points`), 결제수단 "포인트"
- **체크카드·간편결제는 결제일 없음**: 목록·표에서 결제일 "-", 편집 화면에서 숨김
- **변경 기록 중복 수정**: 저장 직전에 파일이 동기화 등으로 바뀌었으면 내가 바꾼 것만 그 위에 합쳐서 저장 (`LedgerStore.Save`, `LifeStore.Save` + `ObjectSync.CopyInto`로 객체 유지). 남의 수정이 내 수정으로 중복 기록되거나 되돌려지던 문제
- 확인: PC·맥 빌드, Shared 테스트(합치기·기록), 맥 화면(내역 메모·간편결제 편집). 못 한 것: 실제 마우스·손가락으로 끌기(PC·맥·폰), PC 화면
- PC에 부탁: PC에서 끌기·새 카드 종류 화면을 직접 눌러 확인

## 2026-12-03 · 맥 · 체크카드 = 연결 계좌에서 바로 출금
- `LedgerStore.EffectiveAccountId(e)`: 체크카드 지출은 카드의 연결 계좌에서 바로 빠진 걸로 잔액 계산 (계좌 없이 적은 예전 내역도 카드에 계좌를 연결하면 반영)
- `EntryMethodLabel`: 체크카드 내역은 "체크카드 · 카드 → ○○ 통장에서 바로 출금" (연결 계좌 없으면 "(출금 계좌 미지정)") — PC·폰·맥 목록 모두 이 글자를 씀
- 확인: Shared 테스트(연결 전후 잔액·글자), PC·맥 빌드

## 2026-12-03 · 맥 · 동기화 충돌 기록 + PC 기본 사용자 설정
- 동기화 충돌(두 기기가 같은 칸을 따로 고침): `JsonMerge.Report.Details`로 모아서 `ChangeLog.RecordConflicts` → 변경 기록에 작업 "충돌"로 "남긴 값 / 빠진 값(다른 기기)"을 남김. 지운 것과 고친 것이 겹쳐 살린 경우도 기록. 충돌 기록은 "새로"로 보임
- 폰·맥: 충돌이 있으면 알림 "두 기기에서 같은 칸을 고친 n건 — 기록 보기"
- **PC 직접 수정(맥에서 `-p:EnableWindowsTargeting=true`로 컴파일 확인, 화면은 못 봄)**
  - 설정 › 동기화에 "이 PC를 쓰는 사람 (기본 사용자)" 남편/아내 선택 추가 → `HomeManager.Shared/Core/Services/DeviceSettings.cs`(device_settings.json, 동기화 안 함)
  - 입력 창 기본 사용자(`EntryEditorViewModel.LastOwner`)가 처음엔 이 값으로 시작 (예전엔 켤 때마다 '남편')
  - 시작할 때 `ChangeLog.Who`, `GitHubSync.DeviceName = "PC (컴퓨터 이름)"` 설정
  - 폰·맥의 '이 기기를 쓰는 사람'도 같은 DeviceSettings로 옮김 (예전 폰 설정값 자동 이전)
- PC에 부탁 (아직 남은 것): 변경 기록 창(사이드바), 통장·카드 콤보 종류별 묶기, 계좌번호 복사 버튼 — 아래 기록 참고. PC에서 실행해서 새 설정 화면 모양 확인도 부탁

## 2026-12-03 · PC · 달력 연·월·일 고르기 + 체크박스 선택 삭제 (PC·맥·폰)
- 바뀐 것
  - 달력 제목("2026년 11월 ▾") 누르면 연도 → 월 → 일 고르는 창: 가계부 달력·일정·일기. PC `Core/Helpers/DateJump.cs`(붙임 속성), 맥·폰 `Mobile/Services/DateJumpPicker.cs`. 폰 일기는 날짜 글자 누르면 '오늘' 대신 이 창
  - 체크박스 + 전체 선택 + "선택 삭제 (N)" (확인 창, 저장 한 번, 되돌리기 가능): 내역, 메모, 쇼핑(살 것), 일정(그날·검색), 일기(검색/폰은 지난 일기), 차계부, 고정, 예정(=회차 건너뛰기), 설정(계좌·카드·분류·예산)
  - PC·맥은 줄마다 체크 칸, 폰은 [선택] 눌러 선택 모드
  - 예산 일괄 삭제는 기존처럼 [예산 저장]을 눌러야 반영
  - `Shared/Life/ScheduleModels.cs`의 Occurrence에 IsChecked(저장 안 됨) 추가
- 확인한 것: PC 빌드 오류 0, 안드로이드 빌드 오류 0
- 못 한 것: 맥 빌드·실행, 실제 기기에서 눌러보기
- 맥에 부탁
  - 맥 Desk 화면(CalendarDesk·ScheduleDesk·DiaryDesk의 날짜 창, History·Memo·Shopping·Schedule·Diary·Car·Recurring·Settings Desk의 체크 칸)을 PC에서 고쳤음 → 맥에서 빌드·실행해서 체크 칸 누를 때 줄 열기가 같이 안 되는지, 모양 확인 부탁
  - 내역 삭제가 원래부터 다름: 폰은 `EntryWriter.Delete`(즉시결제 연결 내역도 삭제), PC·맥은 `Entries.Remove`만. 맞출지 결정 필요

## 2026-12-03 · 맥 · 계좌번호 복사
- 맥: 설정 › 계좌·자산 표의 계좌번호 칸, 자산 탭 계좌 줄에 "복사" 버튼 → 클립보드 + 알림 "계좌번호를 복사했어요"
- 폰: 계좌 편집 화면의 계좌번호 칸 옆 "복사" 버튼
- 공통 부품: `HomeManager.Mobile/Services/Clip.cs`
- PC에 부탁: 설정 › 계좌 DataGrid 계좌번호 칸과 자산 화면 계좌 줄에 같은 "복사" 버튼(작은 파란 글씨 버튼, 연한 파랑 바탕 #EEF2FD) + 오른쪽 클릭 메뉴 "계좌번호 복사", 복사하면 토스트

## 2026-12-03 · 맥 · 가계부 데이터 초기화 + 맥 자동 올리기 수정
- 사용자 요청으로 **가계부(계좌·카드·내역·고정·예산·주식·차계부) 전부 비움** (메모·일기·쇼핑·일정은 그대로). GitHub 데이터 저장소에도 반영됨 → PC·폰은 다음 동기화 때 비워짐. 비우기 전 파일은 맥 데이터 폴더 `backup/ledger_비우기전_*.json`
- 맥 ⌘Q 끌 때 동기화는 macOS가 통신을 기다려 주지 않아 실패 → 제거. 대신 맥은 바꾼 게 있으면 1분 안에, 다른 앱으로 넘어갈 때 자동으로 올림
- 동기화 기록 한 줄(changes.json) 때문에 동기화가 반복되지 않게: 변경 기록 파일만 오간 건 "바뀐 것"으로 안 침
- PC 확인 부탁: PC에서 동기화했을 때 가계부가 비워지는지 (PC에 동기화 안 한 새 내역이 있었다면 그건 남을 수 있음)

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
