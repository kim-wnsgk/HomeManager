using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;
using System.Globalization;

namespace HomeManager.Mobile;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		// 날짜/요일/숫자를 항상 한국어 형식으로 (PC와 같게)
		var ko = new CultureInfo("ko-KR");
		CultureInfo.DefaultThreadCurrentCulture = ko;
		CultureInfo.DefaultThreadCurrentUICulture = ko;
		CultureInfo.CurrentCulture = ko;
		CultureInfo.CurrentUICulture = ko;

#if MACCATALYST
		// 맥: 데이터는 ~/Library/Application Support/HomeManager (기본값이 문서 폴더 쪽이라 권한 창이 뜨지 않게).
		// 테스트 때 HOMEMANAGER_DATA 환경변수를 주면 그 폴더를 그대로 씀 (DataService보다 먼저 정해야 함)
		if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HOMEMANAGER_DATA")))
			Environment.SetEnvironmentVariable("HOMEMANAGER_DATA",
				Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "HomeManager"));
#endif

		// 토큰은 기기 보안 저장소(안드로이드 Keystore / 맥 키체인)에 보관. 맥에서 키체인이 막히면 암호화 파일로 대신 (TokenStore)
		SyncSettings.Protect = TokenStore.Protect;
		SyncSettings.Unprotect = TokenStore.Unprotect;
		// 변경 기록에 남길 "누가" = 이 기기를 쓰는 사람
		ChangeLog.Who = () => AppState.Me;
		var kind = DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "맥" : "폰";
		// 맥은 Model이 "arm64"처럼 나와서 컴퓨터 이름을 씀 (변경 기록·동기화 기록에 보임)
		GitHubSync.DeviceName = $"{kind} ({(DeviceInfo.Platform == DevicePlatform.MacCatalyst ? DeviceInfo.Current.Name : DeviceInfo.Current.Model)})";

		AppLog.Cleanup();
		AppLog.Info($"===== {kind} 앱 시작 (버전 {AppInfo.Current.VersionString}, {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}) =====");

#if MACCATALYST
		// 맥: 입력칸은 DesktopKit 테두리(PC 모양)만 쓰도록 기본 테두리·포커스 링을 없앰
		Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("HmNoBorder", (h, _) => { h.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None; h.PlatformView.FocusEffect = null; });
		Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("HmNoBorder", (h, _) => { h.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None; h.PlatformView.FocusEffect = null; });
		Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("HmNoBorder", (h, _) => { h.PlatformView.FocusEffect = null; });
#endif
		// 영수증 사진 → 내역 추가에 쓸 글자 인식 (폰: ML Kit 한국어 · 맥: Vision)
#if ANDROID
		HomeManager.Mobile.Platforms.Android.MlKitOcr.Register();
		// 홈 화면 위젯: 가계부가 바뀔 때마다 숫자 다시 계산
		AppState.Changed += HomeManager.Mobile.Platforms.Android.HomeWidget.Refresh;
		HomeManager.Core.Services.LifeStoreEvents.Saved += f =>
		{
			if (f is not ("schedule.json" or "shifts.json")) return;
			HomeManager.Mobile.Platforms.Android.HomeWidget.Refresh();
			HomeManager.Mobile.Platforms.Android.CalWidget.Refresh();
			HomeManager.Mobile.Platforms.Android.AgendaWidget.Refresh();
			HomeManager.Mobile.Platforms.Android.ScheduleAlarm.Reschedule();
		};
#elif MACCATALYST
		HomeManager.Mobile.Platforms.MacCatalyst.VisionOcr.Register();
#endif
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
		return builder.Build();
	}
}
