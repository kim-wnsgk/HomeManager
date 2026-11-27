using HomeManager.Core.Infrastructure.Logging;
using System.Text.Json.Nodes;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 폰 앱 자동 업데이트: PC 프로그램과 같은 GitHub Releases(공개 코드 저장소)에 같이 올라오는 HomeManager.apk를 받아
/// 안드로이드 설치 화면을 띄움. (안드로이드 정책상 설치 버튼은 사람이 한 번 눌러야 함)
/// </summary>
public static class MobileUpdater
{
	private const string Repo = "kim-wnsgk/HomeManager";
	private const string Asset = "HomeManager.apk";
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

	/// <summary>새 버전(폰용 설치 파일 포함)이 있으면 정보, 없으면 null</summary>
	public static async Task<Info?> CheckAsync()
	{
		try
		{
			var j = JsonNode.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"))!;
			if (!Version.TryParse((j["tag_name"]?.GetValue<string>() ?? "").TrimStart('v', 'V'), out var v) || Norm(v) <= Current) return null;
			var url = (j["assets"] as JsonArray)?.FirstOrDefault(a => a?["name"]?.GetValue<string>() == Asset)?["browser_download_url"]?.GetValue<string>();
			return url == null ? null : new Info(Norm(v), url, j["body"]?.GetValue<string>() ?? "");
		}
		catch (Exception ex) { AppLog.Warn($"폰 업데이트 확인 실패: {ex.Message}"); return null; }
	}

	/// <summary>받아서 설치 화면 열기</summary>
	public static async Task<bool> InstallAsync(Info info)
	{
		try
		{
			var path = Path.Combine(FileSystem.CacheDirectory, $"HomeManager-{info.VersionText}.apk");
			if (!File.Exists(path))
			{
				var tmp = path + ".download";
				using (var res = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
				{
					res.EnsureSuccessStatusCode();
					await using var fs = File.Create(tmp);
					await res.Content.CopyToAsync(fs);
				}
				if (new FileInfo(tmp).Length < 1_000_000) throw new Exception("받은 파일이 너무 작아요");
				File.Move(tmp, path, true);
			}
			AppLog.Info($"폰 업데이트 {info.VersionText} 설치 화면 열기");
			return await Launcher.Default.OpenAsync(new OpenFileRequest("HomeManager 업데이트", new ReadOnlyFile(path, "application/vnd.android.package-archive")));
		}
		catch (Exception ex) { AppLog.Warn($"폰 업데이트 실패: {ex.Message}"); Toast.Show($"업데이트 실패: {ex.Message}"); return false; }
	}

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
		if (await page.DisplayAlert("새 버전", $"새 버전 {info.VersionText}이 나왔어요. 지금 설치할까요?\n(지금 버전 {AppInfo.Current.VersionString})", "설치", "나중에"))
			await InstallAsync(info);
	}
}
