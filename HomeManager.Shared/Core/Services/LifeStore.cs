using HomeManager.Core.Infrastructure.Logging;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace HomeManager.Core.Services
{
    /// <summary>
    /// 메모·일기·쇼핑·일정 저장소. 가계부와 같은 폴더(설정 › 데이터에서 바꾼 공유 폴더 포함)에 저장하고
    /// 저장할 때마다 .bak + 하루 한 번 backup 폴더에 백업합니다.
    /// </summary>
    /// <summary>메모·일기·쇼핑·일정 중 하나가 저장됨 (폰 홈 화면 위젯 갱신 등)</summary>
    public static class LifeStoreEvents
    {
        public static event Action<string>? Saved;
        public static void RaiseSaved(string file) { try { Saved?.Invoke(file); } catch { } }
        /// <summary>LifeStore 저장 폴더 기억 (모든 LifeStore가 같이 씀)</summary>
        internal static string? FolderCache;
    }

    public class LifeStore<T> where T : new()
    {
        private static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        };

        private readonly string _fileName;
        private DateTime _lastWrite;
        private string? _savedJson;   // 마지막으로 읽거나 쓴 내용 (저장 전 합치기 기준)
        private string _folder = "";
        public T Data { get; private set; } = new();
        public string? LastError { get; private set; }

        public LifeStore(string fileName) { _fileName = fileName; Load(); }

        // 폴더 기억은 LifeStoreEvents에 (제네릭 클래스의 static은 형식마다 따로라서)
        /// <summary>저장 폴더를 바꿨을 때 (LedgerStore.ChangeDataFolder) 다시 읽게</summary>
        public static void ResetFolder() => LifeStoreEvents.FolderCache = null;
        /// <summary>읽기 실패 상태 — 이때 저장하면 옛(.bak)·빈 내용으로 덮어써서 동기화가 상대 기기 것까지 지움</summary>
        private bool _loadFailed;
        private bool _hasData;

        /// <summary>가계부와 같은 저장 폴더 (ledger_location.txt 를 따름). 매번 파일을 읽지 않게 기억</summary>
        public static string Folder => LifeStoreEvents.FolderCache ??= ReadFolder();
        private static string ReadFolder()
        {
            {
                try
                {
                    var loc = Path.Combine(DataService.DataDir, "ledger_location.txt");
                    if (File.Exists(loc))
                    {
                        var p = File.ReadAllText(loc).Trim();
                        if (p.Length > 0 && Directory.Exists(p)) return p;
                    }
                }
                catch { }
                return DataService.DataDir;
            }
        }

        public string FilePath => Path.Combine(_folder, _fileName);

        public void Load()
        {
            _folder = Folder;
            try
            {
                Directory.CreateDirectory(_folder);
                // 공유 폴더로 옮긴 경우 처음 한 번은 원래 위치의 파일을 가져옴
                var old = Path.Combine(DataService.DataDir, _fileName);
                if (!File.Exists(FilePath) && File.Exists(old) && !string.Equals(old, FilePath, StringComparison.OrdinalIgnoreCase))
                    File.Copy(old, FilePath);
                if (File.Exists(FilePath))
                {
                    var fresh = JsonSerializer.Deserialize<T>(File.ReadAllText(FilePath), Opts) ?? new T();
                    // 다시 읽을 때는 객체는 그대로 두고 값만 바꿈 (화면이 붙든 항목의 수정·삭제가 사라지지 않게)
                    if (_hasData) HomeManager.Core.Helpers.ObjectSync.CopyInto(Data!, fresh); else Data = fresh;
                    _hasData = true;
                    _lastWrite = File.GetLastWriteTimeUtc(FilePath);
                }
                else Data = new T();
                _savedJson = JsonSerializer.Serialize(Data, Opts);
                LastError = null; _loadFailed = false;
            }
            catch (Exception ex)
            {
                LastError = $"{_fileName} 읽기 실패: {ex.Message}";
                _loadFailed = true;
                try { _lastWrite = File.GetLastWriteTimeUtc(FilePath); } catch { }
                AppLog.Error($"{_fileName} 읽기 실패", ex);
                try { if (File.Exists(FilePath + ".bak")) Data = JsonSerializer.Deserialize<T>(File.ReadAllText(FilePath + ".bak"), Opts) ?? new T(); }
                catch { Data = new T(); }
            }
        }

        public void Save(string label)
        {
            if (_loadFailed) { LastError = $"{_fileName}을(를) 읽지 못해서 저장하지 않았어요"; AppLog.Warn($"{_fileName} 읽기 실패 상태라 저장 안 함: {label}"); return; }
            try
            {
                Directory.CreateDirectory(_folder);
                string? before = null;
                var json = JsonSerializer.Serialize(Data, Opts);
                if (File.Exists(FilePath))
                {
                    var unchangedOnDisk = _savedJson != null && File.GetLastWriteTimeUtc(FilePath) == _lastWrite;
                    // 바뀐 게 없으면 쓰지 않음 (일기 자동 저장 등이 같은 내용을 되풀이해 쓰지 않게)
                    if (unchangedOnDisk && json == _savedJson) { LifeStoreEvents.RaiseSaved(_fileName); return; }
                    before = unchangedOnDisk ? _savedJson : File.ReadAllText(FilePath);
                    // 저장 직전에 파일이 다른 곳(동기화·다른 기기)에서 바뀌었으면, 내가 바꾼 것만 그 위에 합침
                    // (안 그러면 받아 온 변경을 되돌리고, 변경 기록에 남의 수정이 내 수정처럼 중복으로 남음)
                    if (_savedJson != null && File.GetLastWriteTimeUtc(FilePath) != _lastWrite)
                    {
                        try
                        {
                            var diskData = JsonSerializer.Deserialize<T>(before, Opts);
                            var diskJson = diskData == null ? null : JsonSerializer.Serialize(diskData, Opts);
                            if (diskJson != null && diskJson != _savedJson)
                            {
                                var merged = HomeManager.Core.Sync.JsonMerge.Merge(
                                    System.Text.Json.Nodes.JsonNode.Parse(_savedJson), System.Text.Json.Nodes.JsonNode.Parse(json),
                                    System.Text.Json.Nodes.JsonNode.Parse(diskJson), new HomeManager.Core.Sync.JsonMerge.Report());
                                // 객체는 그대로 두고 값만 바꿈 (화면이 붙든 항목의 수정이 사라지지 않게)
                                if (JsonSerializer.Deserialize<T>(merged!.ToJsonString(), Opts) is { } m) HomeManager.Core.Helpers.ObjectSync.CopyInto(Data!, m);
                                json = JsonSerializer.Serialize(Data, Opts);
                                AppLog.Info($"저장 전에 다른 곳에서 바뀐 내용을 먼저 합침 ({label})");
                            }
                        }
                        catch (Exception ex) { AppLog.Warn($"저장 전 합치기 실패: {ex.Message}"); }
                    }
                    File.Copy(FilePath, FilePath + ".bak", true);
                    var bdir = Path.Combine(_folder, "backup");
                    Directory.CreateDirectory(bdir);
                    var daily = Path.Combine(bdir, $"{Path.GetFileNameWithoutExtension(_fileName)}_{DateTime.Today:yyyyMMdd}.json");
                    if (!File.Exists(daily)) File.Copy(FilePath, daily);
                }
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, FilePath, true);
                _lastWrite = File.GetLastWriteTimeUtc(FilePath);
                _savedJson = json;
                LastError = null;
                AppLog.Info($"저장: {label}");
                // 변경 기록 (누가·언제·무엇을) — changes.json, 동기화로 다른 기기와 공유
                HomeManager.Core.Sync.ChangeLog.RecordDiff(_fileName, before, json, label);
                LifeStoreEvents.RaiseSaved(_fileName);
            }
            catch (Exception ex) { LastError = $"저장 실패: {ex.Message}"; AppLog.Error($"{_fileName} 저장 실패", ex); }
        }

        /// <summary>다른 PC에서 바뀌었거나 저장 폴더가 바뀌었으면 다시 읽음</summary>
        public bool ReloadIfChanged()
        {
            try
            {
                if (Folder != _folder) { Load(); return true; }
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != _lastWrite) { Load(); return true; }
            }
            catch { }
            return false;
        }
    }

    /// <summary>복사본 만들기 (되돌리기용)</summary>
    public static class JsonClone
    {
        public static T Copy<T>(T obj) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obj))!;
    }
}
