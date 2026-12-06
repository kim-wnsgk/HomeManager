using HomeManager.Core.Infrastructure.Logging;
using System.Text.Json.Nodes;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 폰·맥 앱 자동 업데이트: PC 프로그램과 같은 GitHub Releases(공개 코드 저장소)에 같이 올라오는 설치 파일을 받음.
/// 폰: HomeManager.apk를 받아 안드로이드 설치 화면을 띄움. (안드로이드 정책상 설치 버튼은 사람이 한 번 눌러야 함)
/// 맥: HomeManager-mac.zip을 다운로드 폴더에 받아 풀고 Finder로 보여줌 → 응용 프로그램 폴더로 옮기면 끝.
///     (앱이 직접 받은 파일은 '인터넷에서 받은 파일' 표시가 안 붙어서 ad-hoc 서명이어도 바로 열림)
/// </summary>
public static class MobileUpdater
{
	private const string Repo = "kim-wnsgk/HomeManager";
#if MACCATALYST
	private const string Asset = "HomeManager-mac.zip";
	private const long MinSize = 5_000_000;
#else
	private const string Asset = "HomeManager.apk";
	private const long MinSize = 1_000_000;
#endif
	/// <summary>알림 버튼 글자 (맥은 설치 대신 "받기")</summary>
	public static string ActionText => DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "새 버전 받기" : "설치";
	private static readonly HttpClient Http = CreateClient();
	private static HttpClient CreateClient()
	{
		var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
		h.DefaultRequestHeaders.UserAgent.ParseAdd("HomeManager-Mobile-Updater");
		return h;
	}

	public record Info(Version Version, string Url, string Notes)
	{
		public string VersionText => $"{Version.Major}.{Version.Minor}.{Math.Max(0, Version.Build)}";
	}

	public static Version Current => Version.TryParse(AppInfo.Current.VersionString, out var v) ? Norm(v) : new Version(1, 0, 0);
	private static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

	/// <summary>새 버전(이 기기용 설치 파일 포함)이 있으면 정보, 없으면 null</summary>
	public static async Task<Info?> CheckAsync()
	{
		try
		{
			var j = JsonNode.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"))!;
			if (!Version.TryParse((j["tag_name"]?.GetValue<string>() ?? "").TrimStart('v', 'V'), out var v) || Norm(v) <= Current) return null;
			var url = (j["assets"] as JsonArray)?.FirstOrDefault(a => a?["name"]?.GetValue<string>() == Asset)?["browser_download_url"]?.GetValue<string>();
			return url == null ? null : new Info(Norm(v), url, j["body"]?.GetValue<string>() ?? "");
		}
		catch (Exception ex) { AppLog.Warn($"업데이트 확인 실패: {ex.Message}"); return null; }
	}

	private static async Task DownloadAsync(Info info, string path)
	{
		if (File.Exists(path)) return;
		var tmp = path + ".download";
		using (var res = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
		{
			res.EnsureSuccessStatusCode();
			await using var fs = File.Create(tmp);
			await res.Content.CopyToAsync(fs);
		}
		if (new FileInfo(tmp).Length < MinSize) { File.Delete(tmp); throw new Exception("받은 파일이 너무 작아요"); }
		File.Move(tmp, path, true);
	}

#if MACCATALYST
	/// <summary>맥: 다운로드 폴더에 받아서 풀고 Finder로 보여줌</summary>
	public static async Task<bool> InstallAsync(Info info)
	{
		try
		{
			Toast.Show("새 버전 받는 중...");
			var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
			var folder = Path.Combine(downloads, $"HomeManager-{info.VersionText}");
			var zip = folder + ".zip";
			await DownloadAsync(info, zip);
			// 압축 풀기는 맥 '압축 해제 유틸리티'에 맡김 (앱 묶음 안의 실행 권한·링크를 그대로 살림)
			if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
			var moved = Path.Combine(folder, Path.GetFileName(zip));
			if (!File.Exists(moved)) File.Move(zip, moved);
			AppLog.Info($"맥 업데이트 {info.VersionText} 받음 → {folder}");
			await MainThread.InvokeOnMainThreadAsync(() =>
			{
				UIKit.UIApplication.SharedApplication.OpenUrl(Foundation.NSUrl.FromFilename(moved), new UIKit.UIApplicationOpenUrlOptions(), null);
				UIKit.UIApplication.SharedApplication.OpenUrl(Foundation.NSUrl.FromFilename(folder), new UIKit.UIApplicationOpenUrlOptions(), null);
			});
			if (Shell.Current != null)
				await Shell.Current.DisplayAlert("새 버전 받음",
					$"다운로드 폴더의 'HomeManager-{info.VersionText}' 안에 새 앱이 풀렸어요.\n\n" +
					"1) 이 앱을 끄고\n2) 'HomeManager' 앱을 응용 프로그램 폴더로 옮겨 기존 것과 바꾸기(대치)\n3) 다시 열면 끝이에요.\n\n(데이터와 동기화 설정은 그대로 남아요)", "확인");
			return true;
		}
		catch (Exception ex) { AppLog.Warn($"맥 업데이트 실패: {ex.Message}"); Toast.Show($"업데이트 실패: {ex.Message}"); return false; }
	}
#else
	/// <summary>
	/// 폰: 받아서 앱이 직접 설치 (안드로이드 설치 세션).
	/// 안드로이드 12 이상 + 'HomeManager의 앱 설치 허용'을 한 번 켜 두면, 자기 자신 업데이트는 확인 창 없이 설치됨.
	/// 허용이 꺼져 있으면 그 설정 화면으로 안내. 세션 방식이 안 되면 예전처럼 설치 화면을 엶.
	/// </summary>
	public static async Task<bool> InstallAsync(Info info)
	{
		string? path = null;
		try
		{
			path = Path.Combine(FileSystem.CacheDirectory, $"HomeManager-{info.VersionText}.apk");
			Toast.Show("새 버전 받는 중...");
			await DownloadAsync(info, path);
#if ANDROID
			if (!await AndroidSelfInstaller.EnsurePermissionAsync()) return false;
			// 이 폰에서 설치 세션이 바로 취소된 적 있으면 → 안드로이드 설치 화면으로 (그쪽은 어느 폰에서나 됨)
			if (AndroidSelfInstaller.PreferInstallScreen) { await AndroidSelfInstaller.OpenInstallScreenAsync(path); return true; }
			AppLog.Info($"폰 업데이트 {info.VersionText} 설치 시작 (설치 세션)");
			Toast.Show("설치 중이에요. 끝나면 앱이 닫히니 다시 열어 주세요");
			await AndroidSelfInstaller.InstallAsync(path);
			return true;
#else
			return await OpenInstallScreenAsync(info, path);
#endif
		}
		catch (Exception ex)
		{
			AppLog.Warn($"폰 업데이트(설치 세션) 실패: {ex.Message}");
			if (path != null && File.Exists(path))
			{
				try { return await OpenInstallScreenAsync(info, path); }
				catch (Exception ex2) { AppLog.Warn($"폰 업데이트 실패: {ex2.Message}"); }
			}
			Toast.Show($"업데이트 실패: {ex.Message}");
			return false;
		}
	}

	/// <summary>예전 방식: 안드로이드 설치 화면 열기 (매번 확인 필요)</summary>
	private static Task<bool> OpenInstallScreenAsync(Info info, string path)
	{
		AppLog.Info($"폰 업데이트 {info.VersionText} 설치 화면 열기");
		return Launcher.Default.OpenAsync(new OpenFileRequest("HomeManager 업데이트", new ReadOnlyFile(path, "application/vnd.android.package-archive")));
	}
#endif

	/// <summary>앱 켤 때: 새 버전이 있으면 물어보고 설치 (하루 한 번만 물어봄)</summary>
	public static async Task CheckOnStartAsync()
	{
		var info = await CheckAsync();
		if (info == null) return;
		var key = $"update_asked_{info.VersionText}";
		if (Preferences.Default.Get(key, "") == DateTime.Today.ToString("yyyyMMdd")) return;
		Preferences.Default.Set(key, DateTime.Today.ToString("yyyyMMdd"));
		var page = Shell.Current;
		if (page == null) return;
		var ask = DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "지금 받을까요?" : "지금 설치할까요?";
		if (await page.DisplayAlert("새 버전", $"새 버전 {info.VersionText}이 나왔어요. {ask}\n(지금 버전 {AppInfo.Current.VersionString})", ActionText, "나중에"))
			await InstallAsync(info);
	}
}
