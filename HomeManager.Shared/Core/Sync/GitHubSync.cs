using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace HomeManager.Core.Sync
{
    /// <summary>이 PC의 동기화 설정 (동기화되지 않음, 토큰은 Windows 계정으로 암호화)</summary>
    public class SyncSettings
    {
        /// <summary>데이터 저장소 주인 (남편 계정). 두 PC 모두 같은 값</summary>
        public string Owner { get; set; } = DefaultOwner;
        public string Repo { get; set; } = DefaultRepo;
        public string Branch { get; set; } = "main";
        /// <summary>이 PC에서 로그인한 GitHub 아이디</summary>
        public string Login { get; set; } = "";
        /// <summary>GitHubAuth.ClientId가 비어 있을 때 쓰는 OAuth App Client ID</summary>
        public string ClientId { get; set; } = "";

        public const string DefaultOwner = "kim-wnsgk";
        public const string DefaultRepo = "HomeManager-data";
        public string Folder { get; set; } = "data";
        public string TokenProtected { get; set; } = "";
        public bool AutoOnStart { get; set; } = true;
        public bool AutoOnExit { get; set; } = true;
        public DateTime? LastSync { get; set; }
        public string LastResult { get; set; } = "";

        private static string FilePath => Path.Combine(DataService.DataDir, "sync_settings.json");
        public bool IsConfigured => Owner != "" && Repo != "" && TokenProtected != "";

        public static SyncSettings Load()
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<SyncSettings>(File.ReadAllText(FilePath)) ?? new(); }
            catch (Exception ex) { AppLog.Warn($"동기화 설정 읽기 실패: {ex.Message}"); }
            return new();
        }

        public void Save()
        {
            Directory.CreateDirectory(DataService.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>
        /// 토큰 암호화 방법. 기본은 Windows 계정 암호화(DPAPI).
        /// 폰 앱은 시작할 때 안드로이드 보안 저장소용으로 바꿔 끼움.
        /// </summary>
        public static Func<string, string> Protect { get; set; } = t =>
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser));
        public static Func<string, string> Unprotect { get; set; } = p =>
            Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(p), null, DataProtectionScope.CurrentUser));

        public void SetToken(string token) =>
            TokenProtected = string.IsNullOrWhiteSpace(token) ? "" : Protect(token.Trim());

        public string GetToken()
        {
            try { return TokenProtected == "" ? "" : Unprotect(TokenProtected); }
            catch { return ""; }
        }
    }

    public class SyncResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
        public int FromRemote { get; set; }
        public int FromLocal { get; set; }
        public int Conflicts { get; set; }
    }

    /// <summary>GitHub 비공개 저장소를 통한 동기화 (git 설치 불필요, GitHub API 사용)</summary>
    public static class GitHubSync
    {
        /// <summary>동기화하는 파일 (모두 같은 저장 폴더)</summary>
        public static readonly string[] Files = { "ledger.json", "memos.json", "diary.json", "shopping.json", "schedule.json", "wedding.json", "together.json", "hearts.json", "travel.json", "shifts.json", "pages.json", ChangeLog.FileName };
        /// <summary>동기화 기록에 남는 기기 이름 (폰 앱은 "폰 (모델명)"으로 바꿈)</summary>
        public static string DeviceName { get; set; } = Environment.MachineName;

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static readonly JsonSerializerOptions Pretty = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
        };

        public static bool IsRunning => Gate.CurrentCount == 0;

        private static string BaseDir => Path.Combine(DataService.DataDir, "sync_base");

        private static HttpRequestMessage Req(HttpMethod m, string url, string token, string accept = "application/vnd.github+json")
        {
            var r = new HttpRequestMessage(m, url);
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            r.Headers.Accept.ParseAdd(accept);
            r.Headers.UserAgent.ParseAdd("HomeManager-Sync");
            r.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            return r;
        }

        /// <summary>연결 확인: 저장소가 있고, 비공개이고, 쓰기 권한이 있는지</summary>
        public static async Task<(bool ok, string message)> TestAsync(SyncSettings s)
        {
            var token = s.GetToken();
            if (token == "") return (false, "먼저 [GitHub로 로그인]을 해주세요.");
            try
            {
                var res = await Http.SendAsync(Req(HttpMethod.Get, $"https://api.github.com/repos/{s.Owner}/{s.Repo}", token));
                // 초대받은 상태면 자동 수락 후 다시 확인
                if (res.StatusCode == HttpStatusCode.NotFound && await AcceptInvitationAsync(s, token))
                {
                    res.Dispose();
                    res = await Http.SendAsync(Req(HttpMethod.Get, $"https://api.github.com/repos/{s.Owner}/{s.Repo}", token));
                }
                using var _ = res;
                var body = await res.Content.ReadAsStringAsync();
                if (res.StatusCode == HttpStatusCode.Unauthorized) return (false, "로그인이 만료됐어요. 다시 [GitHub로 로그인] 해주세요.");
                if (res.StatusCode == HttpStatusCode.NotFound)
                    return (false, string.Equals(s.Login, s.Owner, StringComparison.OrdinalIgnoreCase)
                        ? $"데이터 저장소 {s.Owner}/{s.Repo}가 아직 없어요. [데이터 저장소 만들기]를 눌러주세요."
                        : $"{s.Owner}/{s.Repo}에 접근할 수 없어요. {s.Owner} 님 PC에서 이 아이디({s.Login})를 초대해 달라고 해주세요.");
                if (!res.IsSuccessStatusCode) return (false, $"GitHub 오류 {(int)res.StatusCode}");
                var j = JsonNode.Parse(body)!;
                if (j["private"]?.GetValue<bool>() != true)
                    return (false, "⚠ 이 저장소는 공개(Public) 저장소예요. 가계부 데이터가 누구에게나 보이게 되니 동기화하지 않아요. 비공개(Private) 저장소를 만들어 주세요.");
                var push = j["permissions"]?["push"]?.GetValue<bool>() ?? true;
                if (!push) return (false, "이 토큰에는 쓰기 권한이 없어요. 토큰 권한에서 Contents를 Read and write로 해주세요.");
                return (true, $"연결됨: {s.Owner}/{s.Repo} (비공개)");
            }
            catch (Exception ex) { return (false, $"연결 실패: {ex.Message}"); }
        }

        /// <summary>남편 계정: 데이터용 비공개 저장소 만들기</summary>
        public static async Task<(bool ok, string message)> CreateRepoAsync(SyncSettings s)
        {
            var token = s.GetToken();
            try
            {
                var req = Req(HttpMethod.Post, "https://api.github.com/user/repos", token);
                req.Content = new StringContent(new JsonObject
                {
                    ["name"] = s.Repo, ["private"] = true, ["auto_init"] = true,
                    ["description"] = "HomeManager 가계부 데이터 (비공개)"
                }.ToJsonString(), Encoding.UTF8, "application/json");
                using var res = await Http.SendAsync(req);
                if (res.IsSuccessStatusCode) { AppLog.Info($"데이터 저장소 만듦: {s.Owner}/{s.Repo}"); return (true, $"비공개 저장소 {s.Owner}/{s.Repo}를 만들었어요."); }
                var err = await res.Content.ReadAsStringAsync();
                return (false, err.Contains("already exists") ? "이미 같은 이름의 저장소가 있어요." : $"만들기 실패 {(int)res.StatusCode}");
            }
            catch (Exception ex) { return (false, $"만들기 실패: {ex.Message}"); }
        }

        /// <summary>남편 계정: 아내 GitHub 아이디를 데이터 저장소에 초대 (쓰기 권한)</summary>
        public static async Task<(bool ok, string message)> InviteAsync(SyncSettings s, string username)
        {
            var token = s.GetToken();
            try
            {
                var req = Req(HttpMethod.Put, $"https://api.github.com/repos/{s.Owner}/{s.Repo}/collaborators/{Uri.EscapeDataString(username.Trim())}", token);
                req.Content = new StringContent(new JsonObject { ["permission"] = "push" }.ToJsonString(), Encoding.UTF8, "application/json");
                using var res = await Http.SendAsync(req);
                if (res.StatusCode == HttpStatusCode.Created) { AppLog.Info($"데이터 저장소 초대: {username}"); return (true, $"{username} 님을 초대했어요. 그 PC에서 로그인 후 동기화하면 초대가 자동으로 수락돼요."); }
                if (res.StatusCode == HttpStatusCode.NoContent) return (true, $"{username} 님은 이미 함께 쓰고 있어요.");
                if (res.StatusCode == HttpStatusCode.NotFound) return (false, "그 아이디를 찾을 수 없거나, 이 저장소의 주인 계정으로 로그인하지 않았어요.");
                return (false, $"초대 실패 {(int)res.StatusCode}");
            }
            catch (Exception ex) { return (false, $"초대 실패: {ex.Message}"); }
        }

        /// <summary>아내 계정: 받은 초대가 있으면 자동 수락</summary>
        public static async Task<bool> AcceptInvitationAsync(SyncSettings s, string token)
        {
            try
            {
                using var res = await Http.SendAsync(Req(HttpMethod.Get, "https://api.github.com/user/repository_invitations", token));
                if (!res.IsSuccessStatusCode) return false;
                var arr = JsonNode.Parse(await res.Content.ReadAsStringAsync()) as JsonArray;
                var want = $"{s.Owner}/{s.Repo}";
                var inv = arr?.FirstOrDefault(i => string.Equals(i?["repository"]?["full_name"]?.GetValue<string>(), want, StringComparison.OrdinalIgnoreCase));
                if (inv == null) return false;
                var id = inv["id"]!.GetValue<long>();
                using var ok = await Http.SendAsync(Req(new HttpMethod("PATCH"), $"https://api.github.com/user/repository_invitations/{id}", token));
                if (ok.IsSuccessStatusCode) { AppLog.Info($"데이터 저장소 초대 수락: {want}"); return true; }
            }
            catch (Exception ex) { AppLog.Warn($"초대 수락 실패: {ex.Message}"); }
            return false;
        }

        private static async Task<(string? text, string? sha)> GetAsync(SyncSettings s, string token, string path)
        {
            var url = $"https://api.github.com/repos/{s.Owner}/{s.Repo}/contents/{path}?ref={Uri.EscapeDataString(s.Branch)}";
            using var res = await Http.SendAsync(Req(HttpMethod.Get, url, token));
            if (res.StatusCode == HttpStatusCode.NotFound) return (null, null);
            res.EnsureSuccessStatusCode();
            var j = JsonNode.Parse(await res.Content.ReadAsStringAsync())!;
            var sha = j["sha"]?.GetValue<string>();
            var enc = j["encoding"]?.GetValue<string>() ?? "";
            var content = j["content"]?.GetValue<string>() ?? "";
            if (enc == "base64" && content.Length > 0)
                return (Encoding.UTF8.GetString(Convert.FromBase64String(content.Replace("\n", ""))), sha);
            // 1MB 넘는 파일은 원본으로 다시 받기
            using var raw = await Http.SendAsync(Req(HttpMethod.Get, url, token, "application/vnd.github.raw+json"));
            raw.EnsureSuccessStatusCode();
            return (await raw.Content.ReadAsStringAsync(), sha);
        }

        /// <summary>올리기. 다른 PC가 먼저 올렸으면(sha 불일치) false</summary>
        private static async Task<bool> PutAsync(SyncSettings s, string token, string path, string text, string? sha, string message)
        {
            async Task<HttpResponseMessage> Send(bool withBranch)
            {
                var body = new JsonObject
                {
                    ["message"] = message,
                    ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)),
                };
                if (sha != null) body["sha"] = sha;
                if (withBranch) body["branch"] = s.Branch;
                var req = Req(HttpMethod.Put, $"https://api.github.com/repos/{s.Owner}/{s.Repo}/contents/{path}", token);
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                return await Http.SendAsync(req);
            }
            using var res = await Send(true);
            if (res.IsSuccessStatusCode) return true;
            if (res.StatusCode is HttpStatusCode.Conflict) return false;
            var err = await res.Content.ReadAsStringAsync();
            if (res.StatusCode == HttpStatusCode.UnprocessableEntity && err.Contains("sha", StringComparison.OrdinalIgnoreCase)) return false;
            // 빈 저장소(브랜치 없음)이면 기본 브랜치로 만들기
            if (sha == null && (res.StatusCode == HttpStatusCode.NotFound || res.StatusCode == HttpStatusCode.UnprocessableEntity))
            {
                using var res2 = await Send(false);
                if (res2.IsSuccessStatusCode) return true;
                err = await res2.Content.ReadAsStringAsync();
            }
            throw new Exception($"올리기 실패 {(int)res.StatusCode}: {err[..Math.Min(200, err.Length)]}");
        }

        private static JsonNode? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            try { return JsonNode.Parse(text); } catch { return null; }
        }

        /// <summary>
        /// 전체 동기화: 파일마다 GitHub에서 받기 → 마지막 동기화 상태 기준으로 합치기 → 올리기 → 내 PC에 쓰기.
        /// 다른 PC와 동시에 올리면 자동으로 다시 시도합니다.
        /// </summary>
        public static async Task<SyncResult> SyncAsync(SyncSettings s)
        {
            if (!await Gate.WaitAsync(0)) return new SyncResult { Ok = false, Message = "이미 동기화 중이에요." };
            var result = new SyncResult();
            try
            {
                var token = s.GetToken();
                if (!s.IsConfigured || token == "") return new SyncResult { Message = "동기화 설정이 필요해요 (가계부 › 설정 › 동기화)." };
                var test = await TestAsync(s);
                if (!test.ok) return new SyncResult { Message = test.message };

                Directory.CreateDirectory(BaseDir);
                var folder = LifeStore<object>.Folder;
                var device = DeviceName;
                var dataChanged = 0;   // 변경 기록 파일 말고 실제 데이터가 오간 수
                var conflicts = new List<(string file, List<JsonMerge.ConflictInfo> details)>();
                var failed = new List<string>();   // 4번 다 다른 기기와 겹쳐서 못 올린 파일

                foreach (var file in Files)
                {
                    var localPath = Path.Combine(folder, file);
                    var basePath = Path.Combine(BaseDir, file);
                    var remotePath = (s.Folder.Trim('/') == "" ? "" : s.Folder.Trim('/') + "/") + file;

                    var done = false;
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        var localText = File.Exists(localPath) ? await File.ReadAllTextAsync(localPath) : null;
                        var baseText = File.Exists(basePath) ? await File.ReadAllTextAsync(basePath) : null;
                        var (remoteText, sha) = await GetAsync(s, token, remotePath);

                        var l = Parse(localText); var b = Parse(baseText); var r = Parse(remoteText);
                        if (l == null && r == null) break;

                        var rep = new JsonMerge.Report();
                        JsonNode? merged = l == null ? r?.DeepClone() : r == null ? l.DeepClone() : JsonMerge.Merge(b, l, r, rep);
                        if (l == null) rep.RemoteApplied++;
                        if (r == null) rep.LocalApplied++;
                        var mergedText = merged!.ToJsonString(Pretty);

                        // 1) GitHub에 올리기 (바뀐 게 있을 때만)
                        if (r == null || !JsonNode.DeepEquals(merged, r))
                        {
                            var ok = await PutAsync(s, token, remotePath, mergedText, sha, $"{device}: {file} 동기화 ({DateTime.Now:yyyy-MM-dd HH:mm})");
                            if (!ok) { AppLog.Info($"동기화 충돌, 다시 시도: {file}"); continue; }   // 다른 PC가 먼저 올림
                        }

                        // 2) 내 PC에 쓰기 (그 사이 내가 또 고쳤으면 그것까지 합침)
                        // 다시 읽기 → 합치기 → 바꿔 쓰기는 await 없이 한 번에 (사이에 화면에서 저장한 것이 덮어써지지 않게)
                        var nowText = File.Exists(localPath) ? File.ReadAllText(localPath) : null;
                        if (nowText != localText && Parse(nowText) is { } now)
                        {
                            var rep2 = new JsonMerge.Report();
                            merged = JsonMerge.Merge(l, now, merged, rep2);
                            mergedText = merged!.ToJsonString(Pretty);
                        }
                        if (l == null || !JsonNode.DeepEquals(merged, l) || nowText != localText)
                        {
                            if (File.Exists(localPath))
                            {
                                Directory.CreateDirectory(Path.Combine(folder, "backup"));
                                File.Copy(localPath, Path.Combine(folder, "backup", $"{Path.GetFileNameWithoutExtension(file)}_동기화전_{DateTime.Now:yyyyMMdd_HHmmss}.json"), true);
                            }
                            var tmp = localPath + ".tmp";
                            File.WriteAllText(tmp, mergedText);
                            File.Move(tmp, localPath, true);
                        }
                        File.WriteAllText(basePath, mergedText);

                        result.FromRemote += rep.RemoteApplied; result.FromLocal += rep.LocalApplied; result.Conflicts += rep.Conflicts;
                        if (file != ChangeLog.FileName) dataChanged += rep.RemoteApplied + rep.LocalApplied;
                        if (file != ChangeLog.FileName && rep.Details.Count > 0) conflicts.Add((file, rep.Details.ToList()));
                        AppLog.Info($"동기화 {file}: 받음 {rep.RemoteApplied} · 올림 {rep.LocalApplied} · 충돌 {rep.Conflicts}");
                        done = true;
                        break;
                    }
                    if (!done && File.Exists(localPath)) { failed.Add(file); AppLog.Warn($"동기화 못 함 (계속 겹침): {file}"); }
                }
                // 노트 그림 파일 (json 이 아니라 따로)
                try
                {
                    var (up, down) = await SyncPageFilesAsync(s, token, folder);
                    if (up + down > 0) AppLog.Info($"동기화 노트 그림: 올림 {up} · 받음 {down}");
                    if (down > 0) dataChanged++;
                }
                catch (Exception ex) { AppLog.Warn($"노트 그림 동기화 실패: {ex.Message}"); }
                CleanupBackups(folder);
                result.Ok = failed.Count == 0;
                result.Message = result.FromRemote + result.FromLocal == 0 ? "이미 최신이에요"
                    : $"받은 변경 {result.FromRemote}건 · 올린 변경 {result.FromLocal}건" + (result.Conflicts > 0 ? $" · 양쪽에서 고친 {result.Conflicts}건은 이 PC 기준" : "");
                if (failed.Count > 0) result.Message = $"일부를 못 올렸어요 ({string.Join(", ", failed)}) — 잠시 후 다시 동기화해 주세요. " + result.Message;
                s.LastSync = DateTime.Now; s.LastResult = result.Message; s.Save();
                AppLog.Info($"동기화 완료: {result.Message}");
                // 실제로 주고받은 게 있을 때만 변경 기록에 한 줄 (다음 동기화 때 다른 기기로 전해짐)
                // (변경 기록 파일만 오간 경우는 빼서, 동기화 기록 한 줄이 또 동기화를 부르지 않게)
                if (dataChanged > 0) ChangeLog.AddSync(result.Message);
                // 두 기기가 같은 칸을 따로 고친 것: 어떤 값이 빠졌는지 변경 기록에 남김 (알림에서 "기록 보기"로 확인)
                foreach (var (file, details) in conflicts) ChangeLog.RecordConflicts(file, details);
                return result;
            }
            catch (HttpRequestException ex) { AppLog.Error("동기화 실패 (인터넷)", ex); return new SyncResult { Message = $"인터넷 연결을 확인해 주세요. ({ex.Message})" }; }
            catch (TaskCanceledException) { return new SyncResult { Message = "GitHub 응답이 없어요. 잠시 후 다시 시도해 주세요." }; }
            catch (Exception ex) { AppLog.Error("동기화 실패", ex); return new SyncResult { Message = $"동기화 실패: {ex.Message}" }; }
            finally { Gate.Release(); }
        }

        /// <summary>
        /// 노트 그림(page_files/…): pages.json 이 가리키는 파일만 주고받음.
        /// 그림은 같은 이름으로 덮어쓰지 않게 저장되니(NoteImport.SaveFile) 없는 쪽에만 보내면 됨.
        /// </summary>
        private static async Task<(int up, int down)> SyncPageFilesAsync(SyncSettings s, string token, string folder)
        {
            var pagesPath = Path.Combine(folder, "pages.json");
            if (!File.Exists(pagesPath)) return (0, 0);
            var refs = new HashSet<string>();
            void Walk(JsonNode? n)
            {
                switch (n)
                {
                    case JsonObject o: foreach (var (_, v) in o) Walk(v); break;
                    case JsonArray a: foreach (var v in a) Walk(v); break;
                    case JsonValue v when v.TryGetValue<string>(out var str) && str.StartsWith("page_files/") && !str.Contains(".."):
                        refs.Add(str); break;
                }
            }
            Walk(Parse(await File.ReadAllTextAsync(pagesPath)));
            if (refs.Count == 0) return (0, 0);

            var prefix = s.Folder.Trim('/') == "" ? "" : s.Folder.Trim('/') + "/";
            // 저장소에 있는 파일 목록 (한 번에)
            var remote = new Dictionary<string, string>();
            using (var res = await Http.SendAsync(Req(HttpMethod.Get, $"https://api.github.com/repos/{s.Owner}/{s.Repo}/git/trees/{Uri.EscapeDataString(s.Branch)}?recursive=1", token)))
            {
                if (res.IsSuccessStatusCode && JsonNode.Parse(await res.Content.ReadAsStringAsync())?["tree"] is JsonArray tree)
                    foreach (var t in tree)
                        if (t?["type"]?.ToString() == "blob" && t["path"]?.ToString() is { } path && path.StartsWith(prefix + "page_files/"))
                            remote[path[prefix.Length..]] = t["sha"]?.ToString() ?? "";
            }
            static string Esc(string path) => string.Join("/", path.Split('/').Select(Uri.EscapeDataString));
            int up = 0, down = 0;
            foreach (var rel in refs)
            {
                var local = Path.Combine(folder, rel.Replace('/', Path.DirectorySeparatorChar));
                bool hasLocal = File.Exists(local), hasRemote = remote.TryGetValue(rel, out var sha);
                if (hasLocal && !hasRemote && up < 60)
                {
                    var bytes = await File.ReadAllBytesAsync(local);
                    if (bytes.Length > 40_000_000) { AppLog.Warn($"노트 그림이 너무 커서 안 올림: {rel}"); continue; }
                    var req = Req(HttpMethod.Put, $"https://api.github.com/repos/{s.Owner}/{s.Repo}/contents/{Esc(prefix + rel)}", token);
                    req.Content = new StringContent(new JsonObject { ["message"] = $"{DeviceName}: 노트 그림", ["content"] = Convert.ToBase64String(bytes), ["branch"] = s.Branch }.ToJsonString(), Encoding.UTF8, "application/json");
                    using var res = await Http.SendAsync(req);
                    if (res.IsSuccessStatusCode) up++;
                    else AppLog.Warn($"노트 그림 올리기 실패 {(int)res.StatusCode}: {rel}");
                }
                else if (!hasLocal && hasRemote && down < 60)
                {
                    using var res = await Http.SendAsync(Req(HttpMethod.Get, $"https://api.github.com/repos/{s.Owner}/{s.Repo}/git/blobs/{sha}", token));
                    if (!res.IsSuccessStatusCode) continue;
                    var b64 = JsonNode.Parse(await res.Content.ReadAsStringAsync())?["content"]?.ToString() ?? "";
                    Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                    await File.WriteAllBytesAsync(local, Convert.FromBase64String(b64.Replace("\n", "")));
                    down++;
                }
            }
            return (up, down);
        }

        /// <summary>동기화 전 백업은 최근 30개만 유지</summary>
        private static void CleanupBackups(string folder)
        {
            try
            {
                var dir = Path.Combine(folder, "backup");
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir, "*_동기화전_*.json").OrderByDescending(File.GetLastWriteTime).Skip(30)) File.Delete(f);
            }
            catch { }
        }
    }
}
