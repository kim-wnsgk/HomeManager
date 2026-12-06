using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;

namespace HomeManager.Shell.Services
{
    /// <summary>같은 공유기 안에서 찾은 '우리집' 서버</summary>
    public record OurHomeServerInfo(string Url, string Host, string Players, int Days)
    {
        /// <summary>이 PC에서 켜진 서버인지</summary>
        public bool IsThisPc => Url.Contains("//localhost:") || Url.Contains("//127.0.0.1:") || OurHomeHost.LanAddresses().Any(ip => Url.Contains($"//{ip}:"));
        public string Title => $"{Host}  ({Url.Replace("http://", "")})" + (IsThisPc ? "  · 이 PC" : "");
        public string Detail => (Players == "" ? "지금 접속한 사람 없음" : $"접속 중: {Players}") + $" · 함께한 날 {Days}일";
    }

    /// <summary>
    /// '우리집' 게임(둘이 함께 하는 집 꾸미기·정원 게임) 서버 관리 — PC 전용.
    /// 게임 파일(Game/*)은 exe 안에 들어 있고, 켤 때 데이터 폴더/OurHome/app 에 풀어서 Node.js로 실행.
    /// 데이터 PC 한 대가 서버(host)가 되고, 다른 PC는 같은 공유기 안에서 서버를 자동으로 찾아 접속(join).
    /// 게임 저장 파일은 PC 한 대(서버)에만 있고 GitHub 동기화에는 안 들어감.
    /// </summary>
    public static class OurHomeHost
    {
        public const int DefaultPort = 8787;
        public static int Port => int.TryParse(Environment.GetEnvironmentVariable("OURHOME_PORT"), out var p) && p > 0 ? p : DefaultPort;
        public static string Root => Path.Combine(DataService.DataDir, "OurHome");
        public static string AppDir => Path.Combine(Root, "app");
        public static string GameDataDir => Path.Combine(Root, "data");
        private static string SettingsFile => Path.Combine(Root, "settings.json");
        // localhost는 IPv6(::1)부터 시도해서 느릴 수 있음 → 127.0.0.1
        public static string LocalUrl => $"http://127.0.0.1:{Port}";

        // ── 설정 (이 PC에만 저장) ──
        public class Settings
        {
            /// <summary>"host" = 이 PC가 서버 / "join" = 다른 PC 서버에 접속 / "" = 아직 안 정함</summary>
            public string Mode { get; set; } = "";
            /// <summary>join일 때 마지막으로 접속한 주소 (http://192.168.0.12:8787)</summary>
            public string Address { get; set; } = "";
        }
        public static Settings LoadSettings()
        {
            try { if (File.Exists(SettingsFile)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new(); }
            catch (Exception ex) { AppLog.Warn($"우리집 설정 읽기 실패: {ex.Message}"); }
            return new();
        }
        public static void SaveSettings(Settings s)
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }

        // ── 서버 확인·찾기 ──
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

        /// <summary>그 주소에 우리집 서버가 있으면 정보, 없으면 null</summary>
        public static async Task<OurHomeServerInfo?> PingAsync(string baseUrl, int timeoutMs = 1500, CancellationToken ct = default)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);
                var text = await Http.GetStringAsync(baseUrl.TrimEnd('/') + "/hello", cts.Token);
                using var doc = JsonDocument.Parse(text);
                var r = doc.RootElement;
                if (r.GetProperty("app").GetString() != "ourhome") return null;
                var players = r.TryGetProperty("players", out var pl) ? string.Join(", ", pl.EnumerateArray().Select(x => x.GetString())) : "";
                var days = r.TryGetProperty("days", out var d) ? d.GetInt32() : 0;
                return new OurHomeServerInfo(baseUrl.TrimEnd('/'), r.GetProperty("host").GetString() ?? "", players, days);
            }
            catch { return null; }
        }

        /// <summary>이 PC의 내부망 주소들 (192.168.x.x 등)</summary>
        public static List<IPAddress> LanAddresses()
        {
            var list = new List<IPAddress>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var props = ni.GetIPProperties();
                    // 가상 어댑터(Hyper-V, VPN 등)는 게이트웨이가 없는 경우가 많음 → 게이트웨이 있는 것 먼저
                    bool hasGw = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var b = ua.Address.GetAddressBytes();
                        bool priv = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                        if (!priv) continue;
                        if (hasGw) list.Insert(0, ua.Address); else list.Add(ua.Address);
                    }
                }
            }
            catch (Exception ex) { AppLog.Warn($"내부망 주소 확인 실패: {ex.Message}"); }
            return list.Distinct().ToList();
        }

        /// <summary>같은 공유기 안(같은 /24 대역)의 우리집 서버를 모두 찾음 (1~3초)</summary>
        public static async Task<List<OurHomeServerInfo>> DiscoverAsync(CancellationToken ct = default)
        {
            var found = new System.Collections.Concurrent.ConcurrentBag<OurHomeServerInfo>();
            var targets = new List<string>();
            foreach (var ip in LanAddresses())
            {
                var b = ip.GetAddressBytes();
                for (int i = 1; i < 255; i++) targets.Add($"http://{b[0]}.{b[1]}.{b[2]}.{i}:{Port}");
            }
            using var gate = new SemaphoreSlim(96);
            await Task.WhenAll(targets.Distinct().Select(async url =>
            {
                await gate.WaitAsync(ct);
                try { if (await PingAsync(url, 900, ct) is { } s) found.Add(s); }
                finally { gate.Release(); }
            }));
            return found.OrderBy(s => s.Url).ToList();
        }

        // ── 서버 실행 (host) ──
        private static Process? _proc;
        public static bool IsRunningHere => _proc is { HasExited: false };

        /// <summary>node.exe 위치 (없으면 null)</summary>
        public static string? FindNode()
        {
            var names = new[] { "node.exe" };
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try { var p = Path.Combine(dir.Trim('"'), "node.exe"); if (File.Exists(p)) return p; } catch { }
            }
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                                         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") })
            {
                var p = Path.Combine(root, "nodejs", "node.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>exe 안의 게임 파일을 AppDir에 풀기 (바뀐 파일만)</summary>
        public static void ExtractGame()
        {
            var asm = Assembly.GetExecutingAssembly();
            const string prefix = "OurHomeGame/";
            foreach (var name in asm.GetManifestResourceNames())
            {
                var norm = name.Replace('\\', '/');
                if (!norm.StartsWith(prefix)) continue;
                var rel = norm[prefix.Length..];
                var dest = Path.GetFullPath(Path.Combine(AppDir, rel));
                if (!dest.StartsWith(Path.GetFullPath(AppDir))) continue;
                using var s = asm.GetManifestResourceStream(name)!;
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                var bytes = ms.ToArray();
                if (File.Exists(dest) && File.ReadAllBytes(dest).AsSpan().SequenceEqual(bytes)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.WriteAllBytes(dest, bytes);
            }
        }

        /// <summary>이 PC에서 서버 켜기. 이미 켜져 있으면(다른 창 등) 그대로 씀. 결과: (성공, 안내 문구)</summary>
        private static readonly SemaphoreSlim StartGate = new(1, 1);
        public static async Task<(bool Ok, string Message)> StartServerAsync()
        {
            // 앱 시작 때 자동 켜기와 메뉴 열기가 겹쳐도 한 번만 켜지게
            await StartGate.WaitAsync();
            try { return await StartServerCoreAsync(); }
            finally { StartGate.Release(); }
        }
        private static async Task<(bool Ok, string Message)> StartServerCoreAsync()
        {
            if (IsRunningHere)
            {
                for (int i = 0; i < 20; i++) { if (await PingAsync(LocalUrl, 1500) != null) return (true, "이 PC에서 서버가 켜져 있어요"); await Task.Delay(200); }
                return (false, "서버가 응답하지 않아요. HomeManager를 다시 켜 보세요.");
            }
            if (await PingAsync(LocalUrl, 1500) != null)
                return (true, IsRunningHere ? "이 PC에서 서버가 켜져 있어요" : "이 PC에 이미 켜진 우리집 서버에 연결했어요");
            var node = FindNode();
            if (node == null) return (false, "Node.js가 없어서 서버를 켤 수 없어요. nodejs.org에서 LTS 버전을 설치한 뒤 다시 눌러 주세요.");
            try
            {
                ExtractGame();
                Directory.CreateDirectory(GameDataDir);
                var psi = new ProcessStartInfo(node, "server.js")
                {
                    WorkingDirectory = AppDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,   // 앱이 꺼지면 입력이 닫혀서 서버도 같이 꺼짐
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8,
                };
                psi.Environment["PORT"] = Port.ToString();
                psi.Environment["OURHOME_DATA"] = GameDataDir;
                psi.Environment["OURHOME_PARENT"] = "1";
                _proc = Process.Start(psi);
                if (_proc == null) return (false, "서버를 켜지 못했어요");
                _proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) AppLog.Info($"[우리집] {e.Data.Trim()}"); };
                _proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) AppLog.Warn($"[우리집] {e.Data.Trim()}"); };
                _proc.BeginOutputReadLine(); _proc.BeginErrorReadLine();
                for (int i = 0; i < 40; i++)
                {
                    await Task.Delay(150);
                    if (_proc.HasExited) return (false, $"서버가 바로 꺼졌어요 ({Port}번 포트를 다른 프로그램이 쓰는지 확인해 주세요)");
                    if (await PingAsync(LocalUrl, 500) != null) { AppLog.Info($"우리집 서버 켬 (포트 {Port})"); return (true, "이 PC에서 서버를 켰어요"); }
                }
                return (false, "서버가 응답하지 않아요");
            }
            catch (Exception ex)
            {
                AppLog.Error("우리집 서버 켜기 실패", ex);
                return (false, $"서버를 켜지 못했어요: {ex.Message}");
            }
        }

        /// <summary>앱이 켠 서버 끄기 (입력을 닫으면 저장하고 꺼짐)</summary>
        public static void Stop()
        {
            var p = _proc; _proc = null;
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    p.StandardInput.Close();
                    if (!p.WaitForExit(3000)) p.Kill();
                }
            }
            catch (Exception ex) { AppLog.Warn($"우리집 서버 끄기: {ex.Message}"); }
        }

        /// <summary>
        /// 다른 곳(예: 따로 켜던 게임 폴더)의 저장 파일 가져오기. 지금 저장 파일은 backups에 남김.
        /// 같은 폴더의 photos(기념사진)도 함께 복사.
        /// </summary>
        public static async Task<(bool Ok, string Message)> ImportAsync(string stateJsonPath)
        {
            try
            {
                using (var doc = JsonDocument.Parse(File.ReadAllText(stateJsonPath)))
                    if (!doc.RootElement.TryGetProperty("plots", out _)) return (false, "우리집 저장 파일(state.json)이 아니에요");
                bool wasRunning = IsRunningHere;
                Stop();
                await Task.Delay(300);
                Directory.CreateDirectory(Path.Combine(GameDataDir, "backups"));
                var cur = Path.Combine(GameDataDir, "state.json");
                if (File.Exists(cur)) File.Copy(cur, Path.Combine(GameDataDir, "backups", $"before-import-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
                File.Copy(stateJsonPath, cur, true);
                var photos = Path.Combine(Path.GetDirectoryName(stateJsonPath)!, "photos");
                if (Directory.Exists(photos))
                {
                    var dest = Path.Combine(GameDataDir, "photos");
                    Directory.CreateDirectory(dest);
                    foreach (var f in Directory.GetFiles(photos)) File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), true);
                }
                AppLog.Info($"우리집 저장 파일 가져옴: {stateJsonPath}");
                if (wasRunning) await StartServerAsync();
                return (true, "저장 파일을 가져왔어요");
            }
            catch (Exception ex)
            {
                AppLog.Error("우리집 저장 파일 가져오기 실패", ex);
                return (false, $"가져오지 못했어요: {ex.Message}");
            }
        }
    }
}
