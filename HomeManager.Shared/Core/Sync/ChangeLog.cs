using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace HomeManager.Core.Sync
{
    /// <summary>변경 기록 한 줄: 누가 · 언제 · 어느 기기에서 · 무엇을(추가/수정/삭제)</summary>
    public class ChangeRecord
    {
        public string   Id      { get; set; } = Guid.NewGuid().ToString("N");
        public DateTime Time    { get; set; } = DateTime.Now;
        public string   Device  { get; set; } = "";   // 예: "PC (DESKTOP-1)", "폰 (SM-S918N)", "맥 (MacBookAir)"
        public string   Who     { get; set; } = "";   // 남편 / 아내 (그 기기를 쓰는 사람)
        public string   Area    { get; set; } = "";   // 내역, 계좌, 카드, 메모, 동기화 …
        public string   Action  { get; set; } = "";   // 추가, 수정, 삭제, 변경, 동기화
        public string   Summary { get; set; } = "";   // 예: "지출 12,000원 · 점심 (식비)"
        public string   Detail  { get; set; } = "";   // 예: "금액 10,000 → 12,000"
        public string   Label   { get; set; } = "";   // 저장할 때 붙은 작업 이름 (되돌리기 표시와 같음)
    }

    public class ChangeLogData { public List<ChangeRecord> Items { get; set; } = new(); }

    /// <summary>
    /// 변경 기록. PC·폰·맥이 저장할 때마다 바뀐 항목을 changes.json에 남기고, 이 파일도 동기화해서
    /// 어느 기기에서든 "누가 언제 무엇을 바꿨는지" 볼 수 있게 함.
    /// 기록은 LedgerStore / LifeStore가 저장할 때 자동으로 부름 (화면 코드에서 따로 부를 필요 없음).
    /// </summary>
    public static class ChangeLog
    {
        public const string FileName = "changes.json";
        /// <summary>최근 이만큼만 보관 (오래된 것부터 지움)</summary>
        public const int MaxItems = 5000;
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(400);

        /// <summary>이 기기를 쓰는 사람 (앱 시작 때 각 앱이 정함: 폰·맥 = 설정의 '이 기기를 쓰는 사람')</summary>
        public static Func<string> Who { get; set; } = () => "";

        public static string FilePath => Path.Combine(LifeStore<object>.Folder, FileName);

        private static readonly object _lock = new();
        private static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        };

        /// <summary>기록이 바뀌었을 때 (화면 새로 그리기용)</summary>
        public static event Action? Changed;

        // ── 읽기 ──
        // 파일이 그대로면 다시 읽지 않음 (메뉴 누를 때마다 읽으면 느려짐)
        private static (string path, DateTime time, long len) _cacheKey;
        private static List<ChangeRecord>? _cache;
        private static HashSet<string>? _unseenCache;
        private static (DateTime log, DateTime seen) _unseenKey;
        /// <summary>마지막 읽기가 실패함 — 이때 Add가 새 기록만으로 파일을 덮어쓰면 기록 전체가 사라지므로 쓰지 않음</summary>
        private static bool _readFailed;

        public static List<ChangeRecord> Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(FilePath)) { _readFailed = false; return new(); }
                    var fi = new FileInfo(FilePath);
                    var key = (FilePath, fi.LastWriteTimeUtc, fi.Length);
                    if (_cache != null && key == _cacheKey) return new List<ChangeRecord>(_cache);
                    _cache = (JsonSerializer.Deserialize<ChangeLogData>(File.ReadAllText(FilePath), Opts)?.Items ?? new())
                        .Where(r => !IsNoise(r)).ToList();   // 예전에 남은 필요 없는 기록(주가 자동 갱신·일기·동기화 줄)은 안 보이게
                    _cacheKey = key; _readFailed = false;
                    return new List<ChangeRecord>(_cache);
                }
                catch (Exception ex) { _readFailed = true; AppLog.Warn($"변경 기록 읽기 실패: {ex.Message}"); return new(); }
            }
        }

        // ── 쓰기 ──
        public static void Add(IEnumerable<ChangeRecord> records)
        {
            var list = records.ToList();
            if (list.Count == 0) return;
            lock (_lock)
            {
                try
                {
                    var items = Load();
                    if (_readFailed) { AppLog.Warn("변경 기록 파일을 읽지 못해 새 기록을 쓰지 않음"); return; }
                    foreach (var r in list)
                    {
                        // 노트처럼 글을 쓰는 동안 자주 저장되는 것은 10분 안의 같은 항목 수정을 한 줄로 합침
                        var last = items.Count > 0 ? items[^1] : null;
                        if (r.Area == "노트" && r.Action == "수정" && last is { Action: "수정" } && last.Area == r.Area && last.Summary == r.Summary
                            && last.Device == r.Device && r.Time - last.Time < TimeSpan.FromMinutes(10))
                        {
                            last.Time = r.Time;
                            var parts = last.Detail.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Concat(r.Detail.Split(" · ", StringSplitOptions.RemoveEmptyEntries)).Distinct();
                            last.Detail = string.Join(" · ", parts);
                            continue;
                        }
                        items.Add(r);
                    }
                    var cut = DateTime.Now - MaxAge;
                    items = items.Where(r => r.Time >= cut).OrderBy(r => r.Time).ToList();
                    if (items.Count > MaxItems) items = items.Skip(items.Count - MaxItems).ToList();
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    var tmp = FilePath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(new ChangeLogData { Items = items }, Opts));
                    File.Move(tmp, FilePath, true);
                    // 방금 쓴 것을 그대로 기억 (안 그러면 저장할 때마다 화면이 이 파일 전체를 다시 읽음)
                    var fi = new FileInfo(FilePath);
                    _cache = items.Where(r => !IsNoise(r)).ToList();
                    _cacheKey = (FilePath, fi.LastWriteTimeUtc, fi.Length);
                }
                catch (Exception ex) { AppLog.Warn($"변경 기록 저장 실패: {ex.Message}"); return; }
            }
            Changed?.Invoke();
        }

        // ── 새로 받은 것 표시 (다른 기기에서 한 변경 중 이 기기에서 아직 안 본 것). 이 기기에만 저장, 동기화 안 함 ──
        private static string SeenPath => Path.Combine(DataService.DataDir, "changes_seen.txt");

        private static HashSet<string> LoadSeen()
        {
            try { return File.Exists(SeenPath) ? File.ReadAllLines(SeenPath).ToHashSet() : new(); }
            catch { return new(); }
        }

        /// <summary>다른 기기에서 한 변경 중 아직 안 본 것의 Id</summary>
        public static HashSet<string> UnseenIds(IEnumerable<ChangeRecord>? items = null)
        {
            // 기록·확인 파일이 그대로면 지난 결과를 씀
            DateTime T(string p) { try { return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue; } catch { return DateTime.MinValue; } }
            var k = (T(FilePath), T(SeenPath));
            if (items == null && _unseenCache != null && k == _unseenKey && k.Item2 != DateTime.MinValue) return new HashSet<string>(_unseenCache);
            var r = UnseenCore(items);
            if (items == null) { _unseenCache = r; _unseenKey = (T(FilePath), T(SeenPath)); }
            return new HashSet<string>(r);
        }

        private static HashSet<string> UnseenCore(IEnumerable<ChangeRecord>? items)
        {
            var seen = LoadSeen();
            var me = GitHubSync.DeviceName;
            // 처음 쓰는 기기: 지금까지 것은 모두 본 걸로
            if (!File.Exists(SeenPath))
            {
                try { File.WriteAllLines(SeenPath, (items ?? Load()).Where(r => r.Action != "충돌").Select(r => r.Id)); } catch { }
                seen = LoadSeen();
            }
            // 다른 기기에서 온 것 + 이 기기에서 난 동기화 충돌(빠진 값이 있으니 꼭 보게)
            return (items ?? Load()).Where(r => (r.Device != me || r.Action == "충돌") && !seen.Contains(r.Id)).Select(r => r.Id).ToHashSet();
        }

        /// <summary>지금까지 기록을 모두 본 것으로</summary>
        public static void MarkAllSeen()
        {
            try { File.WriteAllLines(SeenPath, Load().Select(r => r.Id)); } catch (Exception ex) { AppLog.Warn($"변경 기록 확인 표시 실패: {ex.Message}"); }
            Changed?.Invoke();
        }

        /// <summary>
        /// 동기화 때 두 기기가 같은 칸을 따로 고친 것(충돌)을 남김: 어느 항목의 어느 칸을, 이 기기 값으로 남기고 다른 기기 값은 빠졌는지.
        /// 빠진 값은 이 기록과 backup 폴더(…_동기화전_…json)에서 찾아 다시 넣을 수 있음
        /// </summary>
        public static void RecordConflicts(string file, IEnumerable<JsonMerge.ConflictInfo> details)
        {
            var recs = new List<ChangeRecord>();
            if (SkipFiles.Contains(file)) return;
            // 자동 값(주가·시세 시각 등)끼리 부딪친 건 사람이 볼 필요 없음
            details = details.Where(d => d.Revived || !Hidden.Contains(d.Path.Split('/').Last())).ToList();
            foreach (var g in details.GroupBy(d => (d.Item is { } o ? Key(o) : null) ?? d.Path))
            {
                var first = g.First();
                var top = first.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                var area = AreaOf(file, top);
                var summary = first.Item is { } it ? Summary(it) : (top == "" ? file : top);
                string detail;
                if (first.Revived) detail = "한 기기에서 지웠는데 다른 기기에서 고쳐서, 지우지 않고 살려 뒀어요";
                else detail = string.Join(" · ", g.Select(d =>
                {
                    var field = d.Path.Split('/').Last();
                    var name = FieldNames.TryGetValue(field, out var n) ? n : field;
                    return $"{name}: 남긴 값 {Val(d.Kept, field)} / 빠진 값(다른 기기) {Val(d.Lost, field)}";
                }));
                recs.Add(New(area, "충돌", summary, detail, "동기화 충돌"));
            }
            Add(recs);
        }

        private static string Val(string json, string field)
        {
            try
            {
                var n = JsonNode.Parse(json);
                if (n is JsonValue v && field is "Amount" or "OpeningBalance" or "Price" && decimal.TryParse(v.ToString(), out var d)) return $"{d:N0}원";
                return n is JsonValue v2 ? $"'{Short(v2.ToString(), 30)}'" : Short(json, 30);
            }
            catch { return Short(json, 30); }
        }

        /// <summary>동기화 결과도 한 줄 남김 (받은/올린 변경 수)</summary>
        /// <remarks>동기화할 때마다 한 줄씩 쌓여서 정작 볼 기록을 가리므로 이제 남기지 않음 (동기화 결과는 알림·로그로 확인)</remarks>
        public static void AddSync(string message) { }

        private static ChangeRecord New(string area, string action, string summary, string detail, string label) => new()
        {
            Device = GitHubSync.DeviceName, Who = SafeWho(), Area = area, Action = action,
            Summary = summary, Detail = detail, Label = label,
        };
        private static string SafeWho() { try { return Who() ?? ""; } catch { return ""; } }

        /// <summary>
        /// 저장 전·후 파일 내용을 비교해서 바뀐 항목마다 기록.
        /// file: ledger.json / memos.json …, label: 저장 이름(예: "내역 추가: 점심")
        /// </summary>
        public static void RecordDiff(string file, string? beforeJson, string afterJson, string label)
        {
            try
            {
                if (beforeJson == afterJson) return;
                // 일기는 쓰는 동안 자동 저장돼서 '수정'이 계속 쌓이고, 남이 볼 일도 아니라서 기록 안 함
                if (SkipFiles.Contains(file)) return;
                var before = Parse(beforeJson) as JsonObject;
                var after = Parse(afterJson) as JsonObject;
                if (after == null) return;
                var recs = new List<ChangeRecord>();

                foreach (var (prop, node) in after)
                {
                    if (Skip.Contains(prop)) continue;
                    var b = before?[prop];
                    if (JsonNode.DeepEquals(b, node)) continue;
                    var area = AreaOf(file, prop);
                    if (node is JsonArray arr && arr.All(x => x is JsonObject o && Key(o) != null) && (b == null || b is JsonArray))
                    {
                        var bDict = ToDict(b as JsonArray);
                        var aDict = ToDict(arr);
                        foreach (var (k, o) in aDict)
                        {
                            if (!bDict.TryGetValue(k, out var old)) recs.Add(New(area, "추가", Summary(o), "", label));
                            else if (!JsonNode.DeepEquals(old, o))
                            {
                                // 사람이 고칠 수 없는 자동 값(주가·시세 시각 등)만 바뀐 건 기록하지 않음
                                var diff = Diff(old, o);
                                if (diff != "") recs.Add(New(area, "수정", Summary(o), diff, label));
                            }
                        }
                        foreach (var (k, o) in bDict)
                            if (!aDict.ContainsKey(k)) recs.Add(New(area, "삭제", Summary(o), "", label));
                    }
                    else recs.Add(New(area, "변경", label, "", label));   // 분류 목록 같은 설정
                }
                // 너무 많이 바뀐 경우(가져오기·복원 등)는 한 줄로
                if (recs.Count > 50) recs = new() { New(AreaOf(file, ""), "변경", $"{label} ({recs.Count}개 항목)", "", label) };
                Add(recs);
            }
            catch (Exception ex) { AppLog.Warn($"변경 기록 만들기 실패: {ex.Message}"); }
        }

        // 기록하지 않을 목록 (자동으로 바뀌는 것)
        private static readonly HashSet<string> Skip = new() { "History", "UsdKrw" };

        private static JsonNode? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonNode.Parse(json); } catch { return null; }
        }

        private static string? Key(JsonObject o) =>
            o["Id"]?.ToString() is { Length: > 0 } id ? id : o["Name"]?.ToString() is { Length: > 0 } n ? "name:" + n : null;

        private static Dictionary<string, JsonObject> ToDict(JsonArray? a)
        {
            var d = new Dictionary<string, JsonObject>();
            if (a == null) return d;
            foreach (var x in a) if (x is JsonObject o && Key(o) is { } k) d[k] = o;
            return d;
        }

        private static string AreaOf(string file, string prop) => (file, prop) switch
        {
            ("wedding.json", _) => "결혼 준비",
            ("together.json", "Requests") => "부탁",
            ("together.json", "Wishes") => "사고 싶은 것",
            ("together.json", "Memories") => "추억",
            ("together.json", _) => "우리 둘",
            ("travel.json", _) => "여행",
            ("shifts.json", _) => "근무표",
            ("pages.json", _) => "노트",
            (_, "Entries") => "내역",
            (_, "Accounts") => "계좌",
            (_, "Cards") => "카드",
            (_, "Recurrings") => "고정",
            (_, "Budgets") => "예산",
            (_, "TaxSalaries") => "연말정산",
            (_, "Stocks") => "주식",
            (_, "Vehicles") => "차량",
            (_, "FuelLogs") => "주유",
            (_, "Trips") => "운행",
            (_, "Maintenances") => "정비",
            (_, "ExpenseCategories") or (_, "IncomeCategories") => "분류",
            (_, "TripPurposes") => "차량",
            ("memos.json", _) => "메모",
            ("diary.json", _) => "일기",
            ("shopping.json", _) => "쇼핑",
            ("schedule.json", _) => "일정",
            _ => "가계부",
        };

        private static string Str(JsonObject o, string k) => o[k] is JsonValue v ? v.ToString() : "";
        private static decimal Num(JsonObject o, string k) => o[k] is JsonValue v && decimal.TryParse(v.ToString(), out var d) ? d : 0;
        private static string Short(string s, int n = 40) { s = s.Replace("\r", " ").Replace("\n", " ").Trim(); return s.Length > n ? s[..n] + "…" : s; }

        /// <summary>항목 한 줄 요약: "지출 12,000원 · 점심 (식비)" / "국민 입출금" / "메모 제목"</summary>
        private static string Summary(JsonObject o)
        {
            var parts = new List<string>();
            var type = Str(o, "Type");
            var amount = Num(o, "Amount");
            var date = o["Date"] is JsonValue dv && DateTime.TryParse(dv.ToString(), out var dt) ? dt.ToString("M/d ", System.Globalization.CultureInfo.InvariantCulture) : "";
            if (type != "" && amount != 0) parts.Add($"{date}{type} {amount:N0}원");
            else if (amount != 0) parts.Add($"{date}{amount:N0}원");
            else if (date != "") parts.Add(date.Trim());
            foreach (var k in new[] { "Name", "Title", "Description", "Item", "Content", "Text" })
            {
                var s = Str(o, k);
                if (s != "") { parts.Add(Short(s)); break; }
            }
            var cat = Str(o, "Category");
            var who = Str(o, "Owner") is { Length: > 0 } ow ? ow : Str(o, "Author");
            var s2 = string.Join(" · ", parts);
            if (cat != "") s2 += $" ({cat})";
            if (who != "") s2 = $"[{who}] " + s2;
            return s2 == "" ? "(항목)" : s2;
        }

        private static readonly Dictionary<string, string> FieldNames = new()
        {
            ["Amount"] = "금액", ["Description"] = "내용", ["Category"] = "분류", ["Date"] = "날짜", ["Owner"] = "누구",
            ["Method"] = "결제수단", ["CardId"] = "카드", ["AccountId"] = "계좌", ["ToAccountId"] = "받는 계좌", ["ToCardId"] = "대금 카드",
            ["Memo"] = "메모", ["Name"] = "이름", ["Title"] = "제목", ["Content"] = "내용", ["Type"] = "구분", ["Installment"] = "할부",
            ["Kind"] = "종류", ["OpeningBalance"] = "기준 잔액", ["PaymentDay"] = "결제일", ["IsClosed"] = "해지", ["Done"] = "완료",
            ["Price"] = "가격", ["Quantity"] = "수량", ["Mood"] = "기분", ["Weather"] = "날씨", ["Author"] = "작성자",
            ["LinkedAccountId"] = "연결 계좌", ["LinkedCardId"] = "연결 카드", ["Last4"] = "카드 끝 4자리", ["Bank"] = "은행",
            ["Issuer"] = "카드사", ["Number"] = "계좌번호", ["Budget"] = "예산", ["Paid"] = "낸 돈", ["Status"] = "상태",
            ["Vendor"] = "업체", ["Book"] = "장부",
            ["Blocks"] = "내용", ["Icon"] = "아이콘", ["Values"] = "속성 값", ["Trashed"] = "휴지통", ["Props"] = "속성", ["Views"] = "보기", ["ParentId"] = "위치", ["Favorite"] = "즐겨찾기",
        };
        // 화면엔 안 보이는 자동 값은 수정 내용에서 뺌
        private static readonly HashSet<string> Hidden = new() { "Id", "CreatedAt", "UpdatedAt", "ModifiedAt", "Modified", "Updated" };
        // 주식 시세를 받아올 때 프로그램이 저절로 바꾸는 값 (사람이 수정한 게 아님)
        // + 화면에 안 보이는 계산 값(Display)·저장할 때 저절로 맞춰지는 값(CycleStartDay)
        private static readonly string[] AutoFields = { "NotionSynced", "NotionDeleted", "NotionUrl", "Order", "LastPrice", "ChangePct", "PriceTime", "MarketStatus", "Display", "CycleStartDay" };
        static ChangeLog() { foreach (var f in AutoFields) Hidden.Add(f); }

        /// <summary>기록하지 않는 파일 (일기)</summary>
        private static readonly HashSet<string> SkipFiles = new() { "diary.json", "hearts.json" };   // 오늘의 질문 답·마음 쪽지(타임캡슐)도 내용이 미리 보이면 안 돼서 기록 안 함

        /// <summary>
        /// 볼 필요 없는 기록인지: 일기, 동기화 한 줄, 자동 값만 바뀐 '수정'·'충돌'
        /// (예전에 남은 "PriceTime" 같은 기록도 걸러냄. 수정 내용에 섞인 자동 값 부분은 글에서 뺌)
        /// </summary>
        private static bool IsNoise(ChangeRecord r)
        {
            if (r.Area == "일기" || r.Action == "동기화") return true;
            if (r.Action is not ("수정" or "충돌") || r.Detail == "") return false;
            var parts = r.Detail.Split(" · ");
            bool Auto(string p) => AutoFields.Any(f => p == f || p.StartsWith(f + " ") || p.StartsWith(f + ":"));
            if (parts.All(Auto)) return true;
            if (parts.Any(Auto)) r.Detail = string.Join(" · ", parts.Where(p => !Auto(p)));
            return false;
        }

        /// <summary>바뀐 칸: "금액 10,000 → 12,000 · 내용"</summary>
        private static string Diff(JsonObject a, JsonObject b)
        {
            var parts = new List<string>();
            foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)))
            {
                if (Hidden.Contains(key)) continue;
                var va = a[key]; var vb = b[key];
                if (JsonNode.DeepEquals(va, vb)) continue;
                var name = FieldNames.TryGetValue(key, out var n) ? n : key;
                if (va is JsonValue && vb is JsonValue && !key.EndsWith("Id"))
                {
                    string F(JsonNode x) => decimal.TryParse(x.ToString(), out var d) && key is "Amount" or "OpeningBalance" or "Price" ? d.ToString("N0")
                        : DateTime.TryParse(x.ToString(), out var t) && key.Contains("Date") ? t.ToString("yyyy.M.d") : Short(x.ToString(), 20);
                    parts.Add($"{name} {F(va)} → {F(vb)}");
                }
                else parts.Add(name);
            }
            return string.Join(" · ", parts);
        }
    }
}
