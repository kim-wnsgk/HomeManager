using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeManager.Core.Update
{
    /// <summary>
    /// 프로그램 자동 업데이트: GitHub Releases(공개 코드 저장소)에 올라온 새 HomeManager.exe를 받아서
    /// 다음 실행(또는 [지금 다시 시작]) 때 바꿔 끼웁니다. 개발용 빌드(dotnet run)에서는 동작하지 않습니다.
    /// </summary>
    public static class AppUpdater
    {
        public const string CodeRepo = "kim-wnsgk/HomeManager";
        public const string AssetName = "HomeManager.exe";

        private static readonly HttpClient Http = CreateClient();
        private static HttpClient CreateClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("HomeManager-Updater");
            return h;
        }

        private static string Dir => Path.Combine(DataService.DataDir, "update");
        private static string PendingFile => Path.Combine(Dir, "pending.json");

        public static Version Current => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
        public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

        /// <summary>배포용(단일 exe)으로 실행 중일 때만 자동 업데이트</summary>
        public static bool IsPublishedBuild => string.IsNullOrEmpty(typeof(AppUpdater).Assembly.Location) && Environment.ProcessPath != null;

        public record UpdateInfo(Version Version, string Url, string Notes)
        {
            public string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
        }

        private record Pending(string Version, string Path);

        private static Version? ParseTag(string? tag) =>
            Version.TryParse((tag ?? "").TrimStart('v', 'V'), out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;

        private static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

        /// <summary>새 버전이 있으면 정보, 없으면 null</summary>
        public static async Task<UpdateInfo?> CheckAsync()
        {
            try
            {
                var j = JsonNode.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{CodeRepo}/releases/latest"))!;
                var v = ParseTag(j["tag_name"]?.GetValue<string>());
                if (v == null || v <= Norm(Current)) return null;
                var asset = (j["assets"] as JsonArray)?.FirstOrDefault(a => a?["name"]?.GetValue<string>() == AssetName);
                var url = asset?["browser_download_url"]?.GetValue<string>();
                return url == null ? null : new UpdateInfo(v, url, j["body"]?.GetValue<string>() ?? "");
            }
            catch (Exception ex) { AppLog.Warn($"업데이트 확인 실패: {ex.Message}"); return null; }
        }

        /// <summary>새 exe를 받아두기 (다음 실행 때 적용)</summary>
        public static async Task<bool> DownloadAsync(UpdateInfo info)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var target = Path.Combine(Dir, $"HomeManager-{info.VersionText}.exe");
                if (!File.Exists(target))
                {
                    var tmp = target + ".download";
                    using (var res = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
                    {
                        res.EnsureSuccessStatusCode();
                        await using var fs = File.Create(tmp);
                        await res.Content.CopyToAsync(fs);
                    }
                    if (new FileInfo(tmp).Length < 1_000_000) throw new Exception("받은 파일이 너무 작아요");
                    File.Move(tmp, target, true);
                }
                File.WriteAllText(PendingFile, JsonSerializer.Serialize(new Pending(info.VersionText, target)));
                AppLog.Info($"업데이트 {info.VersionText} 받음 (다시 시작하면 적용)");
                return true;
            }
            catch (Exception ex) { AppLog.Warn($"업데이트 받기 실패: {ex.Message}"); return false; }
        }

        public static bool HasPending
        {
            get
            {
                try
                {
                    if (!File.Exists(PendingFile)) return false;
                    var p = JsonSerializer.Deserialize<Pending>(File.ReadAllText(PendingFile));
                    return p != null && File.Exists(p.Path) && Version.TryParse(p.Version, out var v) && v > Norm(Current);
                }
                catch { return false; }
            }
        }

        /// <summary>[지금 다시 시작]을 눌렀으면 종료 때 새 버전으로 다시 켬</summary>
        public static bool RestartRequested { get; set; }

        /// <summary>
        /// 받아둔 새 버전이 있으면 exe를 바꿔 끼움 (restart면 새 버전 실행). true면 바꿔 끼웠음.
        /// (실행 중인 exe는 지울 수 없지만 이름은 바꿀 수 있어서: 현재 → .old, 새 것 → 원래 이름)
        /// </summary>
        public static bool TryApplyPending(bool restart)
        {
            var exe = Environment.ProcessPath;
            if (!IsPublishedBuild || exe == null) return false;
            try { if (File.Exists(exe + ".old")) File.Delete(exe + ".old"); } catch { }   // 지난번 업데이트 흔적
            try
            {
                if (!HasPending) return false;
                var p = JsonSerializer.Deserialize<Pending>(File.ReadAllText(PendingFile))!;
                File.Move(exe, exe + ".old", true);
                try { File.Copy(p.Path, exe, true); }
                catch { File.Move(exe + ".old", exe, true); throw; }   // 실패하면 원래대로
                File.Delete(PendingFile);
                try { File.Delete(p.Path); } catch { }
                AppLog.Info($"업데이트 적용: {CurrentText} → {p.Version}");
                if (restart) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
                return true;
            }
            catch (Exception ex) { AppLog.Error("업데이트 적용 실패", ex); return false; }
        }
    }
}
