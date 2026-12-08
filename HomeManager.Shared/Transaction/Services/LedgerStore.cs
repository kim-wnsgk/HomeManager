using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Transaction.Models;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace HomeManager.Transaction.Services
{
    /// <summary>가계부 데이터 저장/계산 담당 (앱 전체에서 하나)</summary>
    public class LedgerStore
    {
        public static LedgerStore Instance { get; } = new();

        private static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented = true,
            Encoder       = JavaScriptEncoder.Create(UnicodeRanges.All),
        };

        private static string LocationFile => Path.Combine(DataService.DataDir, "ledger_location.txt");

        public LedgerData Data { get; private set; } = new();
        /// <summary>데이터가 바뀔 때마다(읽기·저장·되돌리기) 1씩 늘어남 — 화면이 "안 바뀌었으면 다시 그리지 않기"에 씀</summary>
        public int Version { get; private set; }
        public string DataFolder { get; private set; } = DataService.DataDir;
        public string FilePath => Path.Combine(DataFolder, "ledger.json");
        public string BackupFolder => Path.Combine(DataFolder, "backup");
        public string? LastError { get; private set; }

        /// <summary>데이터가 바뀌면 (저장/다시 불러오기/되돌리기) 발생</summary>
        public event EventHandler? Changed;
        /// <summary>되돌리기/다시하기 목록이 바뀌면 발생</summary>
        public event EventHandler? HistoryChanged;

        private DateTime _lastWrite;

        // ── 되돌리기: 저장할 때마다 '저장 직전 상태'를 쌓아둠 ──
        private string? _savedJson;
        private readonly List<(string label, string json)> _undo = new();
        private readonly List<(string label, string json)> _redo = new();
        private const int MaxHistory = 50;
        /// <summary>되돌리기에 쌓아 두는 글자 수 한도 (내역이 많으면 한 장이 수 MB → 50장이면 수백 MB라서 크기로도 자름)</summary>
        private const long MaxHistoryChars = 40_000_000;
        private long _undoChars;
        /// <summary>파일을 읽지 못한 상태 — 이때는 저장하지 않음 (옛·빈 데이터로 덮어써서 동기화가 상대 기기 내역을 지우는 일 방지)</summary>
        private bool _loadFailed;
        private void PushUndo(string label, string json)
        {
            _undo.Add((label, json)); _undoChars += json.Length;
            while (_undo.Count > 1 && (_undo.Count > MaxHistory || _undoChars > MaxHistoryChars)) { _undoChars -= _undo[0].json.Length; _undo.RemoveAt(0); }
        }
        private void ClearHistory() { _undo.Clear(); _redo.Clear(); _undoChars = 0; }
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public string? UndoLabel => _undo.Count > 0 ? _undo[^1].label : null;
        public string? RedoLabel => _redo.Count > 0 ? _redo[^1].label : null;
        public string? LastActionLabel { get; private set; }

        private LedgerStore()
        {
            try
            {
                if (File.Exists(LocationFile))
                {
                    var p = File.ReadAllText(LocationFile).Trim();
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) DataFolder = p;
                }
            }
            catch { /* 기본 위치 사용 */ }
            Load();
        }

        // ── 저장/불러오기 ─────────────────────────────────────────────
        public void Load()
        {
            try
            {
                Directory.CreateDirectory(DataFolder);
                if (File.Exists(FilePath))
                {
                    SetData(JsonSerializer.Deserialize<LedgerData>(File.ReadAllText(FilePath), Opts) ?? new LedgerData());
                    _lastWrite = File.GetLastWriteTimeUtc(FilePath); Version++;
                }
                else Data = new LedgerData();
                LastError = null;
                _loadFailed = false;
            }
            catch (Exception ex)
            {
                LastError = $"가계부 파일을 읽지 못했습니다: {ex.Message}";
                AppLog.Error("가계부 파일 읽기 실패", ex);
                // 읽지 못한 파일을 옛 내용(.bak)이나 빈 내용으로 덮어쓰면, 동기화가 '지운 것'으로 보고 상대 기기 내역까지 지움 → 저장을 막음.
                // 파일이 고쳐지면(동기화로 새로 받거나 백업 복원) 다시 읽으면서 풀림. 20초마다 같은 실패를 되풀이하지 않게 시각은 기억
                _loadFailed = true;
                try { _lastWrite = File.GetLastWriteTimeUtc(FilePath); } catch { }
                // 손상된 경우 .bak 시도
                try
                {
                    var bak = FilePath + ".bak";
                    if (File.Exists(bak))
                        Data = JsonSerializer.Deserialize<LedgerData>(File.ReadAllText(bak), Opts) ?? new LedgerData();
                }
                catch { Data = new LedgerData(); }
            }

            _savedJson = Serialize(Data);
            _undo.Clear(); _redo.Clear(); _undoChars = 0; LastActionLabel = null;
            if (_loadFailed) { HistoryChanged?.Invoke(this, EventArgs.Empty); return; }   // 정리·자동 기록(저장)은 제대로 읽었을 때만

            bool fixedUp = false;
            foreach (var c in new[] { "주유비", "차량정비", "주차/통행료" })
                if (!Data.ExpenseCategories.Contains(c)) { Data.ExpenseCategories.Add(c); fixedUp = true; }
            if (Data.TripPurposes == null || Data.TripPurposes.Count == 0) Data.TripPurposes = new(Defaults.TripPurposes);

            // 예전 방식(이체 + 카드)으로 적은 카드대금 → '카드대금' 구분으로 변환
            foreach (var e in Data.Entries.Where(e => e.Type == EntryTypes.Transfer && !string.IsNullOrEmpty(e.ToCardId)))
            {
                e.Type = EntryTypes.CardPayment; e.ToAccountId = "";
                if (string.IsNullOrEmpty(e.Category) || e.Category == "카드대금") e.Category = "카드대금";
                fixedUp = true;
            }
            foreach (var c in Data.Cards.Where(c => c.CycleStartDay < 1 || c.CycleStartDay > 31)) { c.CycleStartDay = 1; fixedUp = true; }
            // 대출 잔액은 마이너스로 저장 (폰 등에서 양수로 넣은 경우 바로잡음)
            foreach (var a in Data.Accounts.Where(a => AccountKinds.IsLoan(a.Kind) && a.OpeningBalance > 0)) { a.OpeningBalance = -a.OpeningBalance; fixedUp = true; }

            foreach (var r in Data.Recurrings)
            {
                r.SkippedDates ??= new();
                // 예전 버전: 미래 회차를 기록하면 그 앞 회차까지 같이 처리돼 버리던 문제 복구
                var before = r.LastRecorded;
                if (before.HasValue && before.Value.Date > DateTime.Today)   // 오늘 회차(추가·취소한 것)는 그대로
                {
                    UnprocessFuture(r);
                    if (r.LastRecorded != before) { fixedUp = true; AppLog.Info($"고정 항목 처리 상태 복구: {r.Name} ({before:yyyy.M.d} → {r.LastRecorded:yyyy.M.d})"); }
                }
            }

            // 두 기기가 같은 고정 회차를 따로 기록해 동기화로 두 줄이 된 것 정리 (같은 고정 항목·같은 날·같은 금액·같은 내용)
            var dupes = Data.Entries.Where(e => !string.IsNullOrEmpty(e.RecurringId))
                .GroupBy(e => (e.RecurringId, e.Date.Date, e.Amount, e.Description))
                .SelectMany(g => g.OrderBy(e => e.Id, StringComparer.Ordinal).Skip(1)).ToList();   // 어느 기기에서든 같은 걸 남김
            foreach (var d in dupes) { Data.Entries.Remove(d); fixedUp = true; AppLog.Info($"고정 항목 중복 내역 정리: {d.Description} {d.Date:yyyy.M.d} {d.Amount:N0}원"); }

            // 출퇴근 자동 기록이 기기마다 따로 만들어져 동기화로 겹친 것: 차량·날짜마다 하나만 (번호도 같은 번호로)
            if (DedupeCommutes() > 0) fixedUp = true;

            MigrateOldTransactions();
            if (fixedUp) Save("데이터 형식 정리", undoable: false);
            ProcessRecurrings();
            ProcessCommutes();
            AppLog.Info($"가계부 불러옴: {FilePath} (내역 {Data.Entries.Count}건, 계좌 {Data.Accounts.Count}, 카드 {Data.Cards.Count}, 고정 {Data.Recurrings.Count})");
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        private static string Serialize(LedgerData d) => JsonSerializer.Serialize(d, Opts);

        public void Save() => Save("변경");

        public void Save(string label, bool undoable = true)
        {
            var json = Serialize(Data);
            // 저장 직전에 파일이 다른 곳(동기화·다른 기기)에서 바뀌었으면, 내가 바꾼 것만 그 위에 합침
            // (안 그러면 받아 온 변경을 되돌리고, 변경 기록에 남의 수정이 내 수정처럼 중복으로 남음)
            if (_savedJson != null && File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != _lastWrite)
            {
                try
                {
                    var disk = File.ReadAllText(FilePath);
                    var diskData = JsonSerializer.Deserialize<LedgerData>(disk, Opts);
                    if (diskData != null)
                    {
                        var diskJson = Serialize(diskData);
                        if (diskJson != _savedJson)
                        {
                            var merged = HomeManager.Core.Sync.JsonMerge.Merge(
                                System.Text.Json.Nodes.JsonNode.Parse(_savedJson), System.Text.Json.Nodes.JsonNode.Parse(json),
                                System.Text.Json.Nodes.JsonNode.Parse(diskJson), new HomeManager.Core.Sync.JsonMerge.Report());
                            // 객체는 그대로 두고 값만 바꿈 (화면이 붙든 항목의 수정이 사라지지 않게)
                            if (JsonSerializer.Deserialize<LedgerData>(merged!.ToJsonString(), Opts) is { } m) HomeManager.Core.Helpers.ObjectSync.CopyInto(Data, m);
                            json = Serialize(Data);
                            // 쌓인 되돌리기는 받아 온 변경이 없는 옛 상태 → 되돌리면 받아 온 것이 지워지므로 비움
                            ClearHistory();
                            AppLog.Info($"저장 전에 다른 곳에서 바뀐 내용을 먼저 합침 ({label})");
                        }
                        _savedJson = diskJson;   // 되돌리기·변경 기록의 기준 = 지금 파일에 있던 것
                    }
                }
                catch (Exception ex) { AppLog.Warn($"저장 전 합치기 실패: {ex.Message}"); }
            }
            if (undoable && _savedJson != null && _savedJson != json)
            {
                PushUndo(label, _savedJson);
                _redo.Clear();
                LastActionLabel = label;
            }
            else LastActionLabel = null;
            if (_savedJson != json || !undoable) AppLog.Info($"저장: {label}");
            WriteFile(json, label);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void WriteFile(string json, string label)
        {
            var before = _savedJson;
            if (_loadFailed)
            {
                LastError = "가계부 파일을 읽지 못해서 저장하지 않았어요. 동기화하거나 백업을 복원한 뒤 다시 해 주세요.";
                AppLog.Warn($"읽기 실패 상태라 저장 안 함: {label}");
                return;
            }
            try
            {
                Directory.CreateDirectory(DataFolder);
                if (File.Exists(FilePath))
                {
                    File.Copy(FilePath, FilePath + ".bak", true);
                    // 하루 한 번 날짜별 백업
                    Directory.CreateDirectory(BackupFolder);
                    var daily = Path.Combine(BackupFolder, $"ledger_{DateTime.Today:yyyyMMdd}.json");
                    if (!File.Exists(daily)) File.Copy(FilePath, daily);
                }
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, FilePath, true);
                _lastWrite = File.GetLastWriteTimeUtc(FilePath); Version++;
                _savedJson = json;
                LastError = null;
                // 변경 기록 (누가·언제·무엇을) — changes.json, 동기화로 다른 기기와 공유
                HomeManager.Core.Sync.ChangeLog.RecordDiff("ledger.json", before, json, label);
            }
            catch (Exception ex) { LastError = $"저장 실패: {ex.Message}"; AppLog.Error("저장 실패", ex); }
        }

        /// <summary>마지막 작업 되돌리기. 되돌린 작업 이름 반환</summary>
        public string? Undo()
        {
            if (_undo.Count == 0 || _savedJson == null) return null;
            if (ChangedOnDisk()) return null;   // 다른 곳에서 바뀜 → 다시 읽고(되돌리기 비워짐) 옛 상태로 덮어쓰지 않음
            var (label, json) = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1); _undoChars -= json.Length;
            _redo.Add((label, _savedJson));
            Restore(json, $"되돌리기: {label}");
            AppLog.Info($"되돌리기: {label}");
            return label;
        }

        public string? Redo()
        {
            if (_redo.Count == 0 || _savedJson == null) return null;
            if (ChangedOnDisk()) return null;
            var (label, json) = _redo[^1];
            _redo.RemoveAt(_redo.Count - 1);
            PushUndo(label, _savedJson);
            Restore(json, $"다시 하기: {label}");
            AppLog.Info($"다시 하기: {label}");
            return label;
        }

        private bool ChangedOnDisk()
        {
            try { return File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != _lastWrite && ReloadIfChanged(); }
            catch { return false; }
        }

        /// <summary>
        /// 다시 읽은 데이터 넣기: 처음이 아니면 객체는 그대로 두고 값만 바꿈 (Id로 맞춤).
        /// 화면·편집 창이 붙든 내역이 옛 객체가 되면, 그 뒤 수정·삭제가 저장되지 않고 사라지기 때문
        /// </summary>
        private void SetData(LedgerData fresh)
        {
            if (_hasData) HomeManager.Core.Helpers.ObjectSync.CopyInto(Data, fresh);
            else { Data = fresh; _hasData = true; }
        }
        private bool _hasData;

        private void Restore(string json, string label)
        {
            SetData(JsonSerializer.Deserialize<LedgerData>(json, Opts) ?? new LedgerData());
            WriteFile(json, label);
            LastActionLabel = null;
            HistoryChanged?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>다른 PC/사람이 같은 파일을 수정했으면 다시 읽음</summary>
        public bool ReloadIfChanged()
        {
            try
            {
                if (!File.Exists(FilePath)) return false;
                if (File.GetLastWriteTimeUtc(FilePath) == _lastWrite) return false;
                AppLog.Info("다른 곳에서 파일이 바뀌어 다시 불러옴");
                Load();
                Changed?.Invoke(this, EventArgs.Empty);
                return true;
            }
            catch { return false; }
        }

        public void ChangeDataFolder(string folder, bool copyCurrent)
        {
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, "ledger.json");
            if (copyCurrent && !File.Exists(target))
                File.WriteAllText(target, Serialize(Data));
            File.WriteAllText(LocationFile, folder);
            HomeManager.Core.Services.LifeStore<object>.ResetFolder();
            AppLog.Info($"저장 위치 변경: {folder}");
            DataFolder = folder;
            Load();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void MigrateOldTransactions()
        {
            if (Data.MigratedOld) return;
            Data.MigratedOld = true;
            try
            {
                var old = DataService.Load<TransactionData>(DataService.TransactionFile);
                if (old?.Items == null) return;
                foreach (var t in old.Items)
                {
                    Data.Entries.Add(new LedgerEntry
                    {
                        Date = t.Date.Date, Amount = t.Amount, Description = t.Description,
                        Category = t.Category, Type = t.IsExpense ? EntryTypes.Expense : EntryTypes.Income,
                        Method = PayMethods.Etc, Owner = Owners.Joint
                    });
                }
                if (old.Items.Count > 0 && old.MonthlyBudget > 0 && Data.Budgets.Count == 0)
                    Data.Budgets.Add(new BudgetItem { Owner = Owners.All, Category = "전체", Amount = old.MonthlyBudget });
            }
            catch { }
            Save("예전 가계부 가져오기", undoable: false);
        }

        // ── 고정지출: 날짜가 되면 자동으로 넣지 않고 "빠져나갔나요?" 물어봄 (PC·폰·맥 공통) ──
        /// <summary>날짜가 된(또는 지난) 고정 회차 — 확인 창에 보일 것</summary>
        /// <param name="Date">고정 항목의 원래 날짜(회차)</param>
        /// <param name="PayDate">실제로 빠져나가는 날 (계좌 출금이 주말·공휴일이면 다음 평일)</param>
        public record DueRecurring(RecurringItem Recurring, DateTime Date, DateTime PayDate)
        {
            public DueRecurring(RecurringItem r, DateTime date) : this(r, date, PayDateOf(r, date)) { }
            public string Key => $"{Recurring.Id}|{Date:yyyyMMdd}";
            public bool Shifted => PayDate.Date != Date.Date;
            /// <summary>[추가]하면 기록할 날: 실제 출금일이 지났으면 그날, 아직이면 원래 날짜(그 사이 이미 나간 것)</summary>
            public DateTime RecordDate => PayDate.Date <= DateTime.Today ? PayDate.Date : Date.Date;
            private static string Day(DateTime d) => d.Date == DateTime.Today ? "오늘" : d.Date == DateTime.Today.AddDays(-1) ? "어제" : d.ToString("M월 d일 (ddd)");
            public string DateText => !Shifted ? Day(Date)
                : PayDate.Date > DateTime.Today ? $"{Day(Date)} · 휴일이라 {PayDate:M.d (ddd)} 출금 예정"
                : $"{Date:M.d (ddd)} → {Day(PayDate)} 출금 (휴일이라 다음 평일)";
        }

        /// <summary>계좌에서 나가는 자동이체·계좌이체·이체는 주말·공휴일이면 다음 평일에 빠져나감. 카드·수입 등은 그 날 그대로</summary>
        public static DateTime PayDateOf(RecurringItem r, DateTime date)
        {
            var bank = r.Type == EntryTypes.Transfer || (r.Type == EntryTypes.Expense && (r.Method == PayMethods.Auto || r.Method == PayMethods.Bank));
            var d = date.Date;
            if (!bank) return d;
            for (int i = 0; i < 10 && !KoreanHolidays.IsWorkday(d); i++) d = d.AddDays(1);
            return d;
        }

        /// <summary>"아직"을 누른 회차 — 이번에 켜 있는 동안은 다시 안 물음 (다음에 켜면 다시 물음)</summary>
        // (Instance보다 늦게 초기화되는 static 필드라 처음 쓸 때 만듦 — 생성자에서 불려도 안전)
        private static HashSet<string>? _snoozedSet;
        private static HashSet<string> _snoozed => _snoozedSet ??= new();
        public static void SnoozeDue(DueRecurring d) => _snoozed.Add(d.Key);

        /// <summary>날짜가 됐는데 아직 기록·건너뛰기 안 한 회차 ("날짜가 되면 물어보기"가 켜진 항목만, "아직" 누른 건 빼고)</summary>
        public List<DueRecurring> DueRecurrings()
        {
            var today = DateTime.Today;
            return Data.Recurrings.Where(r => r.IsActive && r.AutoRecord)
                .SelectMany(r => PendingOccurrences(r, today).Select(d => new DueRecurring(r, d)))
                .Where(d => !_snoozed.Contains(d.Key))   // 원래 날짜부터 물음 (휴일이라 미뤄지는 것도)
                .OrderBy(d => d.Date).ThenBy(d => d.Recurring.Name).ToList();
        }

        /// <summary>확인 창 "추가": 그 날짜로 내역 기록 (다른 기기가 먼저 기록했으면 다시 안 넣음)</summary>
        public bool ConfirmDue(DueRecurring d)
        {
            ReloadIfChanged();
            var r = Data.Recurrings.FirstOrDefault(x => x.Id == d.Recurring.Id);
            if (r == null || IsDone(r, d.Date)) return false;
            var day = d.RecordDate;
            if (day == d.Date.Date) { RecordOccurrence(r, d.Date); return true; }
            // 휴일이라 미뤄져 빠져나간 건 실제 출금일로 기록하고, 원래 회차는 처리됨으로
            Data.Entries.Add(EntryFromRecurring(r, day));
            if (!r.SkippedDates.Contains(d.Date.Date)) r.SkippedDates.Add(d.Date.Date);
            Compact(r);
            Save($"기록: {r.Name} {r.Amount:N0}원 → 내역 {day:yyyy.M.d} (원래 {d.Date:M.d})");
            return true;
        }

        /// <summary>확인 창 "취소": 이번 회차는 안 빠져나감 (건너뛰기, 나중에 '예정'에서 되돌릴 수 있음)</summary>
        public void CancelDue(DueRecurring d)
        {
            ReloadIfChanged();
            var r = Data.Recurrings.FirstOrDefault(x => x.Id == d.Recurring.Id);
            if (r == null || IsDone(r, d.Date)) return;
            SkipOccurrence(r, d.Date);
        }

        /// <summary>예전 이름 호환: 이제 자동으로 넣지 않음 (확인 창에서 고름). 물어볼 게 생겼으면 RecurringsDue 알림</summary>
        public int ProcessRecurrings()
        {
            if (DueRecurrings().Count > 0) RecurringsDue?.Invoke(this, EventArgs.Empty);
            return 0;
        }
        /// <summary>물어볼 고정 회차가 있음 → 화면이 확인 창을 띄움</summary>
        public event EventHandler? RecurringsDue;

        // ── 고정 항목 회차 상태: 회차마다 '기록됨(내역 있음) / 건너뜀 / 예정'을 따로 판단 ──
        public bool IsDone(RecurringItem r, DateTime d) =>
            (r.LastRecorded.HasValue && d.Date <= r.LastRecorded.Value.Date)
            || r.SkippedDates.Any(x => x.Date == d.Date)
            || Data.Entries.Any(e => e.RecurringId == r.Id && e.Date.Date == d.Date);

        /// <summary>아직 기록/건너뛰기 안 한 회차</summary>
        public IEnumerable<DateTime> PendingOccurrences(RecurringItem r, DateTime until) =>
            r.Occurrences(r.LastRecorded?.AddDays(1) ?? r.StartDate.Date, until).Where(d => !IsDone(r, d));

        /// <summary>미래(내일부터) 회차의 '처리됨' 표시를 풀어줌 (내역이 있는 회차는 그대로 완료). 오늘·지난 회차는 건드리지 않음 — 오늘 [취소]한 것이 다시 물어지지 않게</summary>
        public void UnprocessFuture(RecurringItem r)
        {
            var today = DateTime.Today;
            if (r.LastRecorded.HasValue && r.LastRecorded.Value.Date > today) r.LastRecorded = today;
            r.SkippedDates.RemoveAll(x => x.Date > today);
            Compact(r);
        }

        /// <summary>앞에서부터 연속으로 처리된 회차까지 기준일을 당김 (중간에 빠진 회차는 절대 건너뛰지 않음)</summary>
        public void Compact(RecurringItem r)
        {
            foreach (var d in r.Occurrences(r.LastRecorded?.AddDays(1) ?? r.StartDate.Date, DateTime.Today.AddYears(10)))
            {
                if (!IsDone(r, d)) break;
                r.LastRecorded = d;
            }
            if (r.LastRecorded.HasValue) r.SkippedDates.RemoveAll(x => x.Date <= r.LastRecorded.Value.Date);
        }

        // ── 평일 출퇴근 자동 기록 (주말·공휴일 제외, 지운 날은 다시 안 생김) ──
        public int ProcessCommutes()
        {
            int created = 0;
            var today = DateTime.Today;
            foreach (var v in Data.Vehicles.Where(v => v.CommuteEnabled && !v.IsSold && v.CommuteOneWayKm > 0))
            {
                var from = (v.CommuteLastDate ?? today.AddDays(-1)).Date.AddDays(1);
                for (var d = from; d <= today; d = d.AddDays(1))
                {
                    if (!KoreanHolidays.IsWorkday(d)) continue;
                    if (Data.Trips.Any(t => t.VehicleId == v.Id && t.IsAuto && t.Date.Date == d)) continue;
                    Data.Trips.Add(new TripLog
                    {
                        Id = CommuteId(v.Id, d),   // 어느 기기가 만들어도 같은 번호 → 동기화 때 하나로 합쳐짐
                        VehicleId = v.Id, Date = d, Owner = string.IsNullOrEmpty(v.CommuteOwner) ? v.Owner : v.CommuteOwner,
                        Purpose = "출퇴근", From = "집", To = "회사 (왕복)", Distance = v.CommuteOneWayKm * 2, IsAuto = true,
                        Memo = "평일 자동 기록"
                    });
                    created++;
                }
                v.CommuteLastDate = today;
            }
            if (created > 0) Save($"출퇴근 자동 기록 {created}일");
            return created;
        }

        /// <summary>출퇴근 자동 기록 번호: 차량 + 날짜로 정해짐 (기기마다 같은 번호)</summary>
        public static string CommuteId(string vehicleId, DateTime date) => $"commute-{vehicleId}-{date:yyyyMMdd}";

        /// <summary>
        /// 같은 차·같은 날 출퇴근 자동 기록이 여러 개면 하나만 남김 (예전 버전은 기기마다 다른 번호로 만들어 동기화로 쌓였음).
        /// 남길 것: 정해진 번호인 것 → 가계부 지출과 연결된 것 → 직접 고친 것(하이패스·주차비·거리·메모) → 처음 것.
        /// 남긴 것은 정해진 번호로 바꿔서 어느 기기에서 정리해도 같은 기록이 남게 함. 지운 수 반환
        /// </summary>
        public int DedupeCommutes()
        {
            int removed = 0;
            foreach (var g in Data.Trips.Where(t => t.IsAuto).GroupBy(t => (t.VehicleId, t.Date.Date)).ToList())
            {
                var id = CommuteId(g.Key.VehicleId, g.Key.Date);
                var list = g.ToList();
                if (list.Count == 1) continue;   // 하나뿐이면 그대로 (예전 번호여도 바꾸지 않음)
                var v = Data.Vehicles.FirstOrDefault(x => x.Id == g.Key.VehicleId);
                bool Edited(TripLog t) => t.Toll > 0 || t.Parking > 0 || t.Memo != "평일 자동 기록"
                                          || (v != null && v.CommuteOneWayKm > 0 && t.Distance != v.CommuteOneWayKm * 2);
                var keep = list.FirstOrDefault(t => t.Id == id)
                        ?? list.FirstOrDefault(t => !string.IsNullOrEmpty(t.EntryId))
                        ?? list.FirstOrDefault(Edited)
                        ?? list[0];
                foreach (var t in list.Where(t => t != keep))
                {
                    // 가계부 지출(하이패스 등)과 연결된 중복은 돈 기록이라 건드리지 않음
                    if (!string.IsNullOrEmpty(t.EntryId)) { AppLog.Info($"출퇴근 중복이지만 지출과 연결돼 남김: {t.Date:yyyy.M.d}"); continue; }
                    Data.Trips.Remove(t); removed++;
                }
                if (keep.Id != id && !Data.Trips.Any(t => t.Id == id)) keep.Id = id;
            }
            if (removed > 0) AppLog.Info($"출퇴근 자동 기록 중복 {removed}개 정리");
            return removed;
        }

        public LedgerEntry EntryFromRecurring(RecurringItem r, DateTime date) => new()
        {
            Date = date, Owner = r.Owner, Type = r.Type, Amount = r.Amount, Category = r.Category,
            Description = r.Name, Method = r.Type == EntryTypes.Expense ? r.Method : "", CardId = r.CardId, AccountId = r.AccountId,
            ToAccountId = r.ToAccountId, RecurringId = r.Id, Memo = r.Memo
        };

        // ── 신용카드 청구 계산 ────────────────────────────────────────
        public static DateTime PayDate(CardInfo c, DateTime month) =>
            new(month.Year, month.Month, Math.Min(Math.Max(1, c.PaymentDay), DateTime.DaysInMonth(month.Year, month.Month)));

        /// <summary>해당 달 결제일에 청구되는 이용기간</summary>
        public static (DateTime from, DateTime to) BillingPeriod(CardInfo c, DateTime payMonth)
        {
            var m = new DateTime(payMonth.Year, payMonth.Month, 1);
            var s = Math.Clamp(c.CycleStartDay, 1, 28);
            if (s == 1) return (m.AddMonths(-1), m.AddDays(-1));
            var start = m.AddMonths(-2).AddDays(s - 1);
            var end = m.AddMonths(-1).AddDays(s - 2);
            return (start, end);
        }

        public static string BillingPeriodText(CardInfo c)
        {
            var s = Math.Clamp(c.CycleStartDay, 1, 28);
            return s == 1 ? "전월 1일 ~ 전월 말일" : $"전전월 {s}일 ~ 전월 {s - 1}일";
        }

        public decimal CardPaid(string cardId, DateTime from, DateTime to) =>
            Data.Entries.Where(e => e.Type == EntryTypes.CardPayment && e.ToCardId == cardId && e.Date.Date >= from.Date && e.Date.Date <= to.Date)
                        .Sum(e => e.Amount);

        public record CardBill(CardInfo Card, DateTime PayDate, DateTime From, DateTime To, decimal Usage, decimal Paid)
        {
            public decimal Remaining => Math.Max(0, Usage - Paid);
        }

        /// <summary>해당 달 결제일 청구서 (이용액 - 이미 낸 대금)</summary>
        public CardBill BillFor(CardInfo c, DateTime payMonth)
        {
            var target = new DateTime(payMonth.Year, payMonth.Month, 1);
            var (from, to) = BillingPeriod(c, target);
            var pay = PayDate(c, target);
            var usage = CardUsage(c.Id, from, to);
            var paid = AllocatePayments(c).TryGetValue(target, out var p) ? p : 0;
            return new CardBill(c, pay, from, to, usage, paid);
        }

        /// <summary>결제월 → 그 청구서에 들어간 카드대금. 즉시결제/청구서 지정 납부는 해당 청구서에 먼저, 나머지는 오래된 청구서부터 차례로</summary>
        public Dictionary<DateTime, decimal> AllocatePayments(CardInfo c)
        {
            var result = new Dictionary<DateTime, decimal>();
            var pays = Data.Entries.Where(e => e.Type == EntryTypes.CardPayment && e.ToCardId == c.Id).OrderBy(e => e.Date).ToList();
            if (pays.Count == 0) return result;
            var uses = Data.Entries.Where(e => ChargesCard(e, c.Id)).ToList();

            // 사용일이 속한 청구서의 결제월
            DateTime BillMonthOf(DateTime d)
            {
                var m = new DateTime(d.Year, d.Month, 1);
                foreach (var cand in new[] { m, m.AddMonths(1), m.AddMonths(2) })
                {
                    var (f, t) = BillingPeriod(c, cand);
                    if (d.Date >= f && d.Date <= t) return cand;
                }
                return m.AddMonths(1);
            }

            var firstDate = uses.Select(e => e.Date).Concat(pays.Select(e => e.Date)).Min();
            var start = BillMonthOf(firstDate).AddMonths(-1);
            var lastBill = BillMonthOf(pays.Max(e => e.Date)).AddMonths(2);
            var remainingUse = new Dictionary<DateTime, decimal>();
            for (var m = start; m <= lastBill; m = m.AddMonths(1))
            {
                var (f, t) = BillingPeriod(c, m);
                remainingUse[m] = uses.Where(e => e.Date.Date >= f && e.Date.Date <= t).Sum(e => e.Amount);
                result[m] = 0;
            }
            void Put(DateTime m, decimal amt) { result[m] = result.GetValueOrDefault(m) + amt; remainingUse[m] = remainingUse.GetValueOrDefault(m) - amt; }

            var free = new List<(DateTime date, decimal left)>();
            foreach (var p in pays)
            {
                DateTime? linked = null;
                if (!string.IsNullOrEmpty(p.PaidForEntryId) && uses.FirstOrDefault(u => u.Id == p.PaidForEntryId) is { } u) linked = BillMonthOf(u.Date);
                else if (DateTime.TryParse(p.ForBill + "-01", out var fb)) linked = fb;
                if (linked is { } lm && result.ContainsKey(lm))
                {
                    var take = Math.Min(p.Amount, Math.Max(0, remainingUse[lm]));
                    Put(lm, take);
                    if (p.Amount - take > 0) free.Add((p.Date, p.Amount - take));
                }
                else free.Add((p.Date, p.Amount));
            }
            // 연결 안 된 납부: 납부일 기준 결제일이 다가온(또는 막 지난) 청구서부터, 남으면 다음 청구서로 (선결제)
            foreach (var (date, amount) in free)
            {
                var left = amount;
                // 납부일 기준 결제일이 다가온 청구서 → 그 다음엔 밀린 이전 청구서 (미래 청구서를 미리 갚은 걸로 치지 않음)
                var due = remainingUse.Keys.Where(k => PayDate(c, k) >= date.Date.AddDays(-7)).DefaultIfEmpty(remainingUse.Keys.Max()).Min();
                var order = new[] { due }.Concat(remainingUse.Keys.Where(k => k < due).OrderByDescending(k => k)).ToList();
                foreach (var m in order)
                {
                    if (left <= 0) break;
                    if (remainingUse[m] <= 0) continue;
                    var take = Math.Min(left, remainingUse[m]);
                    Put(m, take); left -= take;
                }
                if (left > 0) Put(due, left);   // 남는 금액은 해당 청구서의 초과 납부로
            }
            return result;
        }

        /// <summary>신용카드 사용을 바로 갚음 (즉시결제) → 카드대금으로 통장에서 출금</summary>
        public LedgerEntry PayNow(LedgerEntry usage)
        {
            var c = FindCard(usage.CardId)!;
            var p = NewCardPayment(c, usage.Date, usage.Amount);
            p.PaidForEntryId = usage.Id; p.Owner = usage.Owner;
            p.Description = $"{c.Display} 즉시결제 ({(usage.Description == "" ? usage.Category : usage.Description)})";
            Data.Entries.Add(p);
            return p;
        }

        public LedgerEntry? ImmediatePaymentOf(string entryId)
        {
            if (string.IsNullOrEmpty(entryId)) return null;
            // 목록 줄마다 불려서(내역 수 × 내역 수) 느렸음 → 즉시결제 목록을 데이터 버전마다 한 번만 만듦
            var key = (Version, Data.Entries.Count);
            if (_immediate == null || _immediateKey != key)
            {
                _immediate = new Dictionary<string, LedgerEntry>();
                foreach (var e in Data.Entries)
                    if (e.Type == EntryTypes.CardPayment && !string.IsNullOrEmpty(e.PaidForEntryId)) _immediate.TryAdd(e.PaidForEntryId, e);
                _immediateKey = key;
            }
            return _immediate.TryGetValue(entryId, out var p) ? p : null;
        }
        private Dictionary<string, LedgerEntry>? _immediate;
        private (int, int) _immediateKey;

        /// <summary>오늘 기준 다음 결제 (아직 안 낸 것)</summary>
        public CardBill NextBill(CardInfo c)
        {
            var today = DateTime.Today;
            var m = new DateTime(today.Year, today.Month, 1);
            var bill = BillFor(c, m);
            if (PayDate(c, m) < today || bill.Remaining == 0 && bill.Usage > 0) bill = BillFor(c, m.AddMonths(1));
            return bill;
        }

        /// <summary>앞으로 나갈(들어올) 예정 항목. 미기록된 지난 회차 포함</summary>
        public List<UpcomingItem> GetUpcoming(DateTime until, string ownerFilter)
        {
            var list = new List<UpcomingItem>();
            var today = DateTime.Today;

            foreach (var r in Data.Recurrings.Where(r => r.IsActive && OwnerMatch(r.Owner, ownerFilter)))
            {
                foreach (var d in PendingOccurrences(r, until))
                    list.Add(new UpcomingItem
                    {
                        Date = d, Name = r.Name, Amount = r.Amount, Type = r.Type, Owner = r.Owner,
                        Source = r.CycleText + (r.AutoRecord ? " · 날짜 되면 확인" : ""),
                        Method = r.Type == EntryTypes.Transfer ? $"{AccountName(r.AccountId)} → {AccountName(r.ToAccountId)}"
                               : MethodLabel(r.Method, r.CardId, r.AccountId),
                        Recurring = r, IsOverdue = d < today
                    });
            }

            // 신용카드 결제 예정 (이용기간 사용액 - 이미 낸 금액)
            foreach (var c in Data.Cards.Where(c => !c.IsClosed && c.Kind == PayMethods.Credit && OwnerMatch(c.Owner, ownerFilter)))
            {
                for (var m = new DateTime(today.Year, today.Month, 1).AddMonths(-1); m <= until; m = m.AddMonths(1))
                {
                    var bill = BillFor(c, m);
                    if (bill.PayDate > until || bill.Remaining <= 0) continue;
                    // 지난 결제일은 '최근 7일 이내 + 아직 안 냄'만 표시
                    if (bill.PayDate < today.AddDays(-7)) continue;
                    list.Add(new UpcomingItem
                    {
                        Date = bill.PayDate, Name = $"{c.Display} 카드대금", Amount = bill.Remaining, Type = EntryTypes.CardPayment,
                        Owner = c.Owner, Source = $"{bill.From:M.d}~{bill.To:M.d} 이용분" + (bill.Paid > 0 ? $" (일부 {bill.Paid:N0}원 납부)" : ""),
                        Method = string.IsNullOrEmpty(c.LinkedAccountId) ? "결제 계좌 미지정" : $"{AccountName(c.LinkedAccountId)}에서 출금",
                        IsCardBill = true, Card = c, IsOverdue = bill.PayDate < today
                    });
                }
            }

            // 대출 납입 (납입일을 정한 대출만, 이번 달 납입 기록이 없으면)
            foreach (var a in Data.Accounts.Where(a => !a.IsClosed && IsLoan(a) && a.PaymentDay > 0 && OwnerMatch(a.Owner, ownerFilter)))
            {
                for (var m = new DateTime(today.Year, today.Month, 1).AddMonths(-1); m <= until; m = m.AddMonths(1))
                {
                    var pd = LoanPayDate(a, m);
                    if (pd > until || pd < today.AddDays(-7)) continue;
                    if (a.StartDate.HasValue && pd <= a.StartDate.Value.Date) continue;
                    if (a.MaturityDate.HasValue && m > new DateTime(a.MaturityDate.Value.Year, a.MaturityDate.Value.Month, 1)) continue;
                    if (IsLoanPaid(a, m)) continue;
                    var (principal, interest) = LoanPaymentEstimate(a, pd);
                    if (principal + interest <= 0) continue;
                    list.Add(new UpcomingItem
                    {
                        Date = pd, Name = $"{a.Display} 납입", Amount = principal + interest, Type = "대출상환", Owner = a.Owner,
                        Source = principal > 0 ? $"원금 {principal:N0} + 이자 {interest:N0} (예상)" : $"이자 {interest:N0} (예상)",
                        Method = string.IsNullOrEmpty(a.RepayAccountId) ? "출금 통장 미지정" : $"{AccountName(a.RepayAccountId)}에서 출금",
                        IsLoan = true, Loan = a, IsOverdue = pd < today
                    });
                }
            }

            // 예적금 만기
            foreach (var a in Data.Accounts.Where(a => !a.IsClosed && a.MaturityDate.HasValue && AccountKinds.HasMaturity(a.Kind) && OwnerMatch(a.Owner, ownerFilter)))
            {
                var d = a.MaturityDate!.Value.Date;
                if (d < today || d > until) continue;
                list.Add(new UpcomingItem
                {
                    Date = d, Name = $"{a.Display} 만기", Amount = AccountBalance(a) + ExpectedInterest(a).afterTax,
                    Type = EntryTypes.Income, Owner = a.Owner, Source = $"연 {a.InterestRate:0.##}% · 세후 예상", Method = a.Kind,
                    IsMaturity = true
                });
            }

            return list.OrderBy(i => i.Date).ToList();
        }

        public void RecordOccurrence(RecurringItem r, DateTime date)
        {
            Data.Entries.Add(EntryFromRecurring(r, date));
            Compact(r);
            Save($"기록: {r.Name} {r.Amount:N0}원 → 내역 {date:yyyy.M.d}");
        }

        public void SkipOccurrence(RecurringItem r, DateTime date)
        {
            if (!r.SkippedDates.Contains(date.Date)) r.SkippedDates.Add(date.Date);
            Compact(r);
            Save($"건너뛰기: {r.Name} ({date:yyyy.M.d})");
        }

        /// <summary>실제로 남아있는 기록 기준으로 처리 상태를 다시 맞춤 (지운 회차는 다시 '예정'으로)</summary>
        public void ResyncRecurring(RecurringItem r)
        {
            UnprocessFuture(r);
            Save($"처리 상태 다시 맞춤: {r.Name}");
        }

        public LedgerEntry NewCardPayment(CardInfo c, DateTime date, decimal amount) => new()
        {
            Type = EntryTypes.CardPayment, Date = date, Owner = c.Owner, Amount = amount, Category = "카드대금",
            Description = $"{c.Display} 대금", AccountId = c.LinkedAccountId, ToCardId = c.Id
        };

        // ── 계산 ─────────────────────────────────────────────────────
        public static bool OwnerMatch(string owner, string filter) =>
            filter == Owners.All || string.IsNullOrEmpty(filter) || owner == filter;

        /// <summary>이 계좌(증권 계좌 등)에 연결된 보유 주식 평가금액 (원화)</summary>
        public decimal StockValueOf(AccountInfo a) =>
            Math.Round(Data.Stocks.Where(s => s.AccountId == a.Id).Sum(s => StockQuoteService.ValueKrw(s, Data.UsdKrw)), 0);

        /// <summary>계좌에 연결 안 된 주식인지 (연결된 계좌가 없거나 지워졌으면 true)</summary>
        public bool IsUnlinkedStock(StockHolding s) => string.IsNullOrEmpty(s.AccountId) || FindAccount(s.AccountId) == null;

        public decimal AccountBalance(AccountInfo a, DateTime? asOf = null)
        {
            var until = asOf ?? DateTime.MaxValue;
            decimal bal = a.OpeningBalance;
            foreach (var e in Data.Entries)
            {
                if (e.Date.Date < a.OpeningDate.Date || e.Date > until) continue;
                switch (e.Type)
                {
                    case EntryTypes.Income when e.AccountId == a.Id: bal += e.Amount; break;
                    case EntryTypes.Expense when EffectiveAccountId(e) == a.Id: bal -= e.Amount; break;   // 체크카드는 연결 계좌에서 바로 빠짐
                    case EntryTypes.CardPayment when e.AccountId == a.Id: bal -= e.Amount; break;
                    case EntryTypes.Transfer:
                        if (e.AccountId == a.Id) bal -= e.Amount;
                        if (e.ToAccountId == a.Id) bal += e.Amount;
                        break;
                }
            }
            return bal;
        }

        /// <summary>
        /// 통장 거래내역: 기준일부터 이 계좌에 들어오고 나간 내역을 날짜순으로, 그 뒤 잔액과 함께 (AccountBalance와 같은 규칙).
        /// PC 자산 › 통장 내역, 폰·맥 계좌 내역 화면이 같이 씀
        /// </summary>
        public List<StatementLine> AccountStatement(AccountInfo a)
        {
            var lines = new List<StatementLine>();
            decimal bal = a.OpeningBalance;
            foreach (var e in Data.Entries.Where(e => e.Date.Date >= a.OpeningDate.Date).OrderBy(e => e.Date).ThenBy(e => e.CreatedAt))
            {
                decimal d = 0;
                switch (e.Type)
                {
                    case EntryTypes.Income when e.AccountId == a.Id: d = e.Amount; break;
                    case EntryTypes.Expense when EffectiveAccountId(e) == a.Id: d = -e.Amount; break;
                    case EntryTypes.CardPayment when e.AccountId == a.Id: d = -e.Amount; break;
                    case EntryTypes.Transfer:
                        if (e.AccountId == a.Id) d -= e.Amount;
                        if (e.ToAccountId == a.Id) d += e.Amount;
                        break;
                }
                if (d == 0 && !(e.Type == EntryTypes.Transfer && (e.AccountId == a.Id || e.ToAccountId == a.Id))) continue;
                bal += d;
                lines.Add(new StatementLine(e, d, bal, AccountLineText(e, a)));
            }
            return lines;
        }

        /// <summary>통장 내역 한 줄 설명: "점심 (식비)" / "→ 신한 적금 이체" / "현대카드 M 대금"</summary>
        private string AccountLineText(LedgerEntry e, AccountInfo a)
        {
            var desc = string.IsNullOrWhiteSpace(e.Description) ? e.Category : e.Description;
            return e.Type switch
            {
                EntryTypes.Transfer => e.AccountId == a.Id ? $"이체 → {AccountName(e.ToAccountId)}" + (desc != "" ? $" · {desc}" : "")
                                                           : $"이체 ← {AccountName(e.AccountId)}" + (desc != "" ? $" · {desc}" : ""),
                EntryTypes.CardPayment => $"{CardName(e.ToCardId)} 카드대금" + (desc != "" && desc != e.Category ? $" · {desc}" : ""),
                _ => desc + (e.Category != "" && desc != e.Category ? $" ({e.Category})" : "") + (e.CardId != "" && e.Type == EntryTypes.Expense ? $" · {CardName(e.CardId)}" : ""),
            };
        }

        /// <summary>예상 이자 (단리, 세전/세후 15.4%)</summary>
        public (decimal beforeTax, decimal afterTax) ExpectedInterest(AccountInfo a)
        {
            if (!AccountKinds.HasMaturity(a.Kind) || a.InterestRate <= 0 || a.MaturityDate == null) return (0, 0);
            var start = a.StartDate ?? a.OpeningDate;
            var rate = a.InterestRate / 100m;
            decimal interest;
            if (a.Kind == AccountKinds.Savings && a.MonthlyDeposit > 0)
            {
                int n = Math.Max(1, (a.MaturityDate.Value.Year - start.Year) * 12 + a.MaturityDate.Value.Month - start.Month);
                interest = a.MonthlyDeposit * rate * n * (n + 1) / 2m / 12m;
            }
            else
            {
                var days = (decimal)(a.MaturityDate.Value - start).TotalDays;
                var principal = AccountBalance(a);
                interest = principal * rate * days / 365m;
            }
            interest = Math.Round(interest, 0);
            return (interest, Math.Round(interest * (1 - 0.154m), 0));
        }

        // ── 대출 ─────────────────────────────────────────────────────
        public static bool IsLoan(AccountInfo a) => AccountKinds.IsLoan(a.Kind);

        /// <summary>남은 대출 잔액 (양수 = 갚아야 할 돈)</summary>
        public decimal LoanRemaining(AccountInfo a, DateTime? asOf = null) => Math.Max(0, -AccountBalance(a, asOf));

        public static DateTime LoanPayDate(AccountInfo a, DateTime month) =>
            new(month.Year, month.Month, Math.Min(Math.Clamp(a.PaymentDay, 1, 31), DateTime.DaysInMonth(month.Year, month.Month)));

        /// <summary>이번 회차 포함 남은 납입 횟수 (만기일이 없으면 0)</summary>
        public static int LoanPaymentsLeft(AccountInfo a, DateTime payDate)
        {
            if (a.MaturityDate is not { } m) return 0;
            return Math.Max(1, (m.Year - payDate.Year) * 12 + m.Month - payDate.Month + 1);
        }

        /// <summary>이 납입일에 낼 원금·이자 예상 (상환 방식 · 금리 · 남은 잔액 기준)</summary>
        public (decimal principal, decimal interest) LoanPaymentEstimate(AccountInfo a, DateTime payDate)
        {
            var bal = LoanRemaining(a, payDate.Date.AddDays(-1));
            if (bal <= 0) return (0, 0);
            var r = a.InterestRate / 100m / 12m;
            var interest = Math.Round(bal * r, 0);
            int n = LoanPaymentsLeft(a, payDate);
            decimal principal = 0;
            switch (a.RepayMethod)
            {
                case RepayMethods.Annuity when n > 0:
                    if (r == 0) principal = bal / n;
                    else
                    {
                        var pay = bal * r / (1m - (decimal)Math.Pow(1 + (double)r, -n));
                        principal = pay - bal * r;
                    }
                    break;
                case RepayMethods.Principal when n > 0:
                    principal = bal / n;
                    break;
                case RepayMethods.Bullet when n == 1:
                    principal = bal;
                    break;
            }
            return (Math.Round(Math.Clamp(principal, 0, bal), 0), interest);
        }

        /// <summary>그 달 납입을 이미 기록했는지 (납입 기록 또는 그 달에 이 대출로 이체한 내역)</summary>
        public bool IsLoanPaid(AccountInfo a, DateTime month)
        {
            var ym = month.ToString("yyyy-MM");
            return Data.Entries.Any(e => (e.LoanId == a.Id && e.ForBill == ym)
                || (e.Type == EntryTypes.Transfer && e.ToAccountId == a.Id && e.Date.Year == month.Year && e.Date.Month == month.Month));
        }

        /// <summary>다음 납입 (아직 기록 안 한 가장 가까운 달)</summary>
        public (DateTime date, decimal principal, decimal interest)? LoanNextPayment(AccountInfo a)
        {
            if (a.PaymentDay <= 0 || LoanRemaining(a) <= 0) return null;
            var today = DateTime.Today;
            var m = new DateTime(today.Year, today.Month, 1);
            if (LoanPayDate(a, m) < today.AddDays(-7) || IsLoanPaid(a, m)) m = m.AddMonths(1);
            if (IsLoanPaid(a, m)) m = m.AddMonths(1);
            if (a.MaturityDate is { } md && m > new DateTime(md.Year, md.Month, 1)) return null;
            var d = LoanPayDate(a, m);
            var (p, i) = LoanPaymentEstimate(a, d);
            return (d, p, i);
        }

        /// <summary>만기까지 남은 이자 합계 예상 (만기·상환방식이 있을 때)</summary>
        public decimal LoanFutureInterest(AccountInfo a)
        {
            var bal = LoanRemaining(a);
            if (bal <= 0 || a.MaturityDate == null || a.InterestRate <= 0) return 0;
            var r = a.InterestRate / 100m / 12m;
            var today = DateTime.Today;
            int n = Math.Max(1, (a.MaturityDate.Value.Year - today.Year) * 12 + a.MaturityDate.Value.Month - today.Month);
            decimal total = 0;
            for (int k = 0; k < n && bal > 0; k++)
            {
                var interest = bal * r;
                int left = n - k;
                decimal principal = a.RepayMethod switch
                {
                    RepayMethods.Annuity => bal * r / (1m - (decimal)Math.Pow(1 + (double)r, -left)) - interest,
                    RepayMethods.Principal => bal / left,
                    _ => left == 1 ? bal : 0,
                };
                total += interest;
                bal -= Math.Clamp(principal, 0, bal);
            }
            return Math.Round(total, 0);
        }

        /// <summary>대출 납입 기록: 원금은 통장 → 대출 '이체'(지출 아님), 이자는 '대출이자' 지출</summary>
        public void RecordLoanPayment(AccountInfo loan, DateTime date, decimal principal, decimal interest, string fromAccountId, DateTime forMonth)
        {
            var ym = forMonth.ToString("yyyy-MM");
            if (principal > 0)
                Data.Entries.Add(new LedgerEntry
                {
                    Type = EntryTypes.Transfer, Date = date.Date, Owner = loan.Owner, Amount = principal, Category = "대출상환",
                    Description = $"{loan.Display} 원금 상환", AccountId = fromAccountId, ToAccountId = loan.Id, LoanId = loan.Id, ForBill = ym, Method = ""
                });
            if (interest > 0)
            {
                if (!Data.ExpenseCategories.Contains("대출이자")) Data.ExpenseCategories.Add("대출이자");
                Data.Entries.Add(new LedgerEntry
                {
                    Type = EntryTypes.Expense, Date = date.Date, Owner = loan.Owner, Amount = interest, Category = "대출이자",
                    Description = $"{loan.Display} 이자", Method = PayMethods.Auto, AccountId = fromAccountId, LoanId = loan.Id, ForBill = ym
                });
            }
            Save($"대출 납입: {loan.Display} {principal + interest:N0}원 ({forMonth.Month}월분)");
        }

        /// <summary>순자산 = 자산(대출 제외 계좌 + 계좌 미연결 주식) − 대출 잔액</summary>
        public (decimal assets, decimal debt) NetWorth(string ownerFilter, DateTime? asOf = null, bool includeStocks = true)
        {
            decimal assets = 0, debt = 0;
            // 과거 시점이면 그때 아직 등록 전(기준일 이후)인 계좌는 뺌
            foreach (var a in Data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && OwnerMatch(a.Owner, ownerFilter) && (asOf == null || a.OpeningDate.Date <= asOf.Value.Date)))
            {
                if (IsLoan(a)) debt += LoanRemaining(a, asOf);
                else assets += AccountBalance(a, asOf) + (includeStocks ? StockValueOf(a) : 0);
            }
            if (includeStocks)
                assets += Math.Round(Data.Stocks.Where(s => OwnerMatch(s.Owner, ownerFilter) && IsUnlinkedStock(s))
                                                .Sum(s => StockQuoteService.ValueKrw(s, Data.UsdKrw)), 0);
            return (assets, debt);
        }

        public decimal CardUsage(string cardId, DateTime from, DateTime to) =>
            Data.Entries.Where(e => ChargesCard(e, cardId) && e.Date.Date >= from.Date && e.Date.Date <= to.Date)
                        .Sum(e => e.Amount);

        public AccountInfo? FindAccount(string? id) => string.IsNullOrEmpty(id) ? null : Data.Accounts.FirstOrDefault(a => a.Id == id);
        public CardInfo?    FindCard(string? id)    => string.IsNullOrEmpty(id) ? null : Data.Cards.FirstOrDefault(c => c.Id == id);
        public string AccountName(string? id) => FindAccount(id)?.Display ?? "";
        public string CardName(string? id)    => FindCard(id)?.Display ?? "";

        public string MethodLabel(string method, string? cardId, string? accountId)
        {
            if (PayMethods.IsCard(method))
            {
                var c = CardName(cardId);
                return string.IsNullOrEmpty(c) ? method : $"{method} · {c}";
            }
            var a = AccountName(accountId);
            return string.IsNullOrEmpty(a) ? method : $"{method} · {a}";
        }

        /// <summary>
        /// 실제로 돈이 빠지는 계좌: 적어 둔 계좌가 있으면 그것, 체크카드 지출은 카드의 연결 계좌(바로 출금).
        /// (예전에 연결 계좌 없이 적은 체크카드 내역도, 나중에 카드에 계좌를 연결하면 그 계좌에서 빠진 걸로 계산)
        /// </summary>
        public string EffectiveAccountId(LedgerEntry e)
        {
            if (!string.IsNullOrEmpty(e.AccountId)) return e.AccountId;
            if (e.Type != EntryTypes.Expense) return "";
            var c = FindCard(e.CardId);
            if (c == null) return "";
            if (e.Method == PayMethods.Check) return c.LinkedAccountId;
            // 간편결제: 신용카드에 연결했으면 그 카드 청구서로, 아니면 연결 계좌에서 바로
            if (e.Method == PayMethods.EasyPay && string.IsNullOrEmpty(c.LinkedCardId)) return c.LinkedAccountId;
            return "";
        }

        /// <summary>
        /// 카드에서 돈이 어디로 나가는지 한 줄 설명 (PC·폰·맥 목록 공통):
        /// 신용카드 "매월 14일 결제 · 국민 통장" / 체크카드 "국민 통장에서 바로 출금" / 간편결제 "현대카드 M 청구로" 또는 "국민 통장에서 바로 출금"
        /// </summary>
        public string CardFlowText(CardInfo c)
        {
            var acc = AccountName(c.LinkedAccountId);
            if (c.Kind == PayMethods.Credit) return $"매월 {c.PaymentDay}일 결제" + (acc == "" ? "" : $" · {acc}");
            if (c.Kind == PayMethods.EasyPay && CardName(c.LinkedCardId) is { Length: > 0 } via) return $"{via} 청구로";
            return acc == "" ? "출금 통장 미지정" : $"{acc}에서 바로 출금";
        }

        /// <summary>이 지출이 그 신용카드 청구서에 들어가는지 (그 카드로 직접 썼거나, 그 카드에 연결한 간편결제로 씀)</summary>
        public bool ChargesCard(LedgerEntry e, string cardId)
        {
            if (e.Type != EntryTypes.Expense || string.IsNullOrEmpty(cardId)) return false;
            if (e.CardId == cardId) return true;   // 그 카드(간편결제 포함)로 직접 쓴 것
            return e.Method == PayMethods.EasyPay && FindCard(e.CardId)?.LinkedCardId == cardId;
        }

        public string EntryMethodLabel(LedgerEntry e) => e.Type switch
        {
            EntryTypes.Income      => string.IsNullOrEmpty(e.AccountId) ? "" : $"입금 · {AccountName(e.AccountId)}",
            EntryTypes.Transfer    => $"{AccountName(e.AccountId)} → {AccountName(e.ToAccountId)}",
            EntryTypes.CardPayment => $"{(string.IsNullOrEmpty(e.AccountId) ? "(계좌 미지정)" : AccountName(e.AccountId))} → {CardName(e.ToCardId)}",
            // 체크카드: 카드 + 연결 계좌에서 바로 출금 (PC·폰·맥 목록 모두 이 글자를 씀)
            EntryTypes.Expense when e.Method == PayMethods.EasyPay && FindCard(e.CardId)?.LinkedCardId is { Length: > 0 } viaCard =>
                MethodLabel(e.Method, e.CardId, e.AccountId) + $" → {CardName(viaCard)} 청구",
            EntryTypes.Expense when e.Method == PayMethods.Check || e.Method == PayMethods.EasyPay =>
                MethodLabel(e.Method, e.CardId, e.AccountId) + (EffectiveAccountId(e) is { Length: > 0 } acc ? $" → {AccountName(acc)}에서 바로 출금" : " (출금 계좌 미지정)"),
            _ => MethodLabel(e.Method, e.CardId, e.AccountId) + (e.Installment > 1 ? $" ({e.Installment}개월)" : "")
                 + (e.Method == PayMethods.Credit && ImmediatePaymentOf(e.Id) != null ? " · 즉시결제" : "")
        };

        /// <summary>내역 목록 왼쪽 작은 은행 아이콘: 카드로 쓴 건 카드사, 계좌는 은행, 현금은 ₩ (모르면 null)</summary>
        public BankIcons.Icon? EntryMethodIcon(LedgerEntry e)
        {
            if (e.Type == EntryTypes.CardPayment) return FindCard(e.ToCardId) is { } pc ? BankIcons.ForCard(pc) : null;
            if (e.Type == EntryTypes.Expense)
            {
                if (FindCard(e.CardId) is { } c) return BankIcons.ForCard(c);
                if (e.Method == PayMethods.Cash) return BankIcons.For("현금");
                if (PayMethods.IsCard(e.Method)) return null;   // 카드를 안 고른 카드 결제는 아이콘 없음
            }
            return FindAccount(e.AccountId) is { } a ? BankIcons.ForAccount(a) : null;
        }

        public IEnumerable<LedgerEntry> Query(DateTime from, DateTime to, string owner) =>
            Data.Entries.Where(e => e.Date.Date >= from.Date && e.Date.Date <= to.Date && OwnerMatch(e.Owner, owner));
    }

    /// <summary>통장 내역 한 줄: 내역, 이 통장 기준 들어온(+)/나간(-) 금액, 그 뒤 잔액, 설명</summary>
    public record StatementLine(LedgerEntry Entry, decimal Delta, decimal Balance, string Text);

    /// <summary>통장 내역 기간 (PC·폰·맥 공통)</summary>
    public static class StatementPeriods
    {
        public static readonly string[] List = { "이번 달", "3개월", "올해", "전체" };
        public const string Default = "3개월";
        public static DateTime From(string period, DateTime? today = null)
        {
            var t = (today ?? DateTime.Today).Date;
            return period switch
            {
                "이번 달" => new DateTime(t.Year, t.Month, 1),
                "3개월" => new DateTime(t.Year, t.Month, 1).AddMonths(-2),
                "올해" => new DateTime(t.Year, 1, 1),
                _ => DateTime.MinValue,
            };
        }
        /// <summary>기간·검색으로 거르고 최근 것이 위로</summary>
        public static List<StatementLine> Filter(List<StatementLine> all, string period, string? search)
        {
            var from = From(period);
            var s = search?.Trim() ?? "";
            var shown = all.Where(l => l.Entry.Date.Date >= from)
                .Where(l => s == "" || $"{l.Text} {l.Entry.Memo} {l.Entry.Amount}".Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
            shown.Reverse();
            return shown;
        }
        public static string Summary(List<StatementLine> shown) =>
            $"{shown.Count:N0}건 · 들어온 돈 +{shown.Where(l => l.Delta > 0).Sum(l => l.Delta):N0}원 · 나간 돈 -{-shown.Where(l => l.Delta < 0).Sum(l => l.Delta):N0}원";
    }

    public class UpcomingItem
    {
        public DateTime Date    { get; set; }
        public string   Name    { get; set; } = "";
        public decimal  Amount  { get; set; }
        public string   Type    { get; set; } = "";
        public string   Owner   { get; set; } = "";
        public string   Source  { get; set; } = "";
        public string   Method  { get; set; } = "";
        public bool     IsOverdue  { get; set; }
        public bool     IsCardBill { get; set; }
        public bool     IsMaturity { get; set; }
        public bool     IsLoan     { get; set; }
        public AccountInfo? Loan { get; set; }
        public RecurringItem? Recurring { get; set; }
        public CardInfo? Card { get; set; }

        public bool   CanRecord => Recurring != null || IsCardBill || IsLoan;
        public bool   CanSkip   => Recurring != null;
        public string RecordText => IsCardBill || IsLoan ? "납부" : "기록";
        public string DateText  => Date.ToString("MM.dd (ddd)");
        public string DDay
        {
            get
            {
                var d = (Date.Date - DateTime.Today).Days;
                return d == 0 ? "오늘" : d > 0 ? $"D-{d}" : $"{-d}일 지남";
            }
        }
        public string AmountText => (Type == EntryTypes.Income ? "+" : Type == EntryTypes.Expense || IsLoan ? "-" : "") + $"{Amount:N0}원";
        public string Badge => IsMaturity ? "만기" : IsLoan ? "대출" : IsCardBill ? "카드대금" : Type == EntryTypes.Income ? "수입" : Type == EntryTypes.Transfer ? "이체" : "고정";
    }
}
