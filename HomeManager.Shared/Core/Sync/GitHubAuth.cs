using HomeManager.Core.Infrastructure.Logging;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace HomeManager.Core.Sync
{
    /// <summary>
    /// GitHub 로그인 (기기 코드 방식): 앱이 코드를 보여주면 브라우저에서 github.com/login/device 에 입력.
    /// 토큰을 직접 만들 필요가 없고, 로그인은 PC마다 한 번이면 됩니다.
    /// </summary>
    public static class GitHubAuth
    {
        /// <summary>
        /// GitHub OAuth App의 Client ID (공개값, 비밀 아님).
        /// GitHub → Settings → Developer settings → OAuth Apps 에서 만든 앱의 Client ID.
        /// </summary>
        public const string ClientId = "";

        public static string EffectiveClientId(SyncSettings s) => !string.IsNullOrWhiteSpace(ClientId) ? ClientId : s.ClientId.Trim();

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

        public record DeviceCode(string Code, string UserCode, string VerifyUrl, int Interval, DateTime Expires);

        public static async Task<DeviceCode> StartAsync(string clientId)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/device/code")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = clientId, ["scope"] = "repo" })
            };
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var res = await Http.SendAsync(req);
            var j = JsonNode.Parse(await res.Content.ReadAsStringAsync())!;
            if (j["error"] != null) throw new Exception(j["error_description"]?.GetValue<string>() ?? j["error"]!.GetValue<string>());
            return new DeviceCode(j["device_code"]!.GetValue<string>(), j["user_code"]!.GetValue<string>(),
                j["verification_uri"]?.GetValue<string>() ?? "https://github.com/login/device",
                j["interval"]?.GetValue<int>() ?? 5, DateTime.Now.AddSeconds(j["expires_in"]?.GetValue<int>() ?? 900));
        }

        /// <summary>사용자가 브라우저에서 승인할 때까지 기다렸다가 토큰을 받음</summary>
        public static async Task<string> WaitForTokenAsync(string clientId, DeviceCode dc, CancellationToken ct)
        {
            var interval = Math.Max(5, dc.Interval);
            while (DateTime.Now < dc.Expires)
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), ct);
                var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["client_id"] = clientId, ["device_code"] = dc.Code,
                        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code"
                    })
                };
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var res = await Http.SendAsync(req, ct);
                var j = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct))!;
                if (j["access_token"]?.GetValue<string>() is { Length: > 0 } token) return token;
                switch (j["error"]?.GetValue<string>())
                {
                    case "authorization_pending": continue;
                    case "slow_down": interval += 5; continue;
                    case "expired_token": throw new Exception("코드 유효시간이 지났어요. 다시 로그인해 주세요.");
                    case "access_denied": throw new Exception("로그인을 취소했어요.");
                    default: throw new Exception(j["error_description"]?.GetValue<string>() ?? "로그인 실패");
                }
            }
            throw new Exception("코드 유효시간이 지났어요. 다시 로그인해 주세요.");
        }

        public static async Task<string?> GetLoginAsync(string token)
        {
            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                req.Headers.UserAgent.ParseAdd("HomeManager");
                using var res = await Http.SendAsync(req);
                if (!res.IsSuccessStatusCode) return null;
                return JsonNode.Parse(await res.Content.ReadAsStringAsync())?["login"]?.GetValue<string>();
            }
            catch (Exception ex) { AppLog.Warn($"GitHub 사용자 확인 실패: {ex.Message}"); return null; }
        }
    }
}
