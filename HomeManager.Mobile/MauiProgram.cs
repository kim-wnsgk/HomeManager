using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Sync;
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

		// 토큰은 안드로이드 보안 저장소(Keystore)에 보관. 설정 파일엔 표시만 남김
		SyncSettings.Protect = t => { SecureStorage.Default.SetAsync("github_token", t).GetAwaiter().GetResult(); return "securestorage:v1"; };
		SyncSettings.Unprotect = p => p == "securestorage:v1" ? SecureStorage.Default.GetAsync("github_token").GetAwaiter().GetResult() ?? "" : "";
		GitHubSync.DeviceName = $"폰 ({DeviceInfo.Current.Model})";

		AppLog.Cleanup();
		AppLog.Info($"===== 폰 앱 시작 (버전 {AppInfo.Current.VersionString}, {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}) =====");

		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
		return builder.Build();
	}
}
