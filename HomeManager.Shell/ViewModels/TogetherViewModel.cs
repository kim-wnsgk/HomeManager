using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Together;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Diagnostics;
using System.Windows;

namespace HomeManager.Shell.ViewModels
{
    // ── 목록 한 줄 ──────────────────────────────────────────────
    public class RequestRow
    {
        public RequestRow(TogetherRequest r) => R = r;
        public TogetherRequest R { get; }
        public string Text => R.Text;
        public string From => R.From;
        public string To => R.To;
        public bool Done => R.Done;
        public string DueText => TogetherLogic.DueText(R.Due);
        public bool HasDue => R.Due != null && !R.Done;
        public bool IsLate => TogetherLogic.IsLate(R);
        public string Sub => R.Done
            ? $"{TogetherLogic.Ga(R.To)} 했어요 · {R.DoneAt:M'/'d HH:mm}" + (R.Reply != "" ? $" · \"{R.Reply}\"" : "")
            : $"{R.From} → {R.To} · {R.CreatedAt:M'/'d HH:mm}";
    }

    public partial class WishRow : ObservableObject
    {
        public WishRow(TogetherWish w) { W = w; _answerText = w.Answer; }
        public TogetherWish W { get; }
        [ObservableProperty] private string _answerText;
        public string Name => W.Name;
        public string Owner => W.Owner;
        public string Status => W.Status;
        public string StatusFg => WishStatus.Color(W.Status);
        public string StatusBg => WishStatus.Bg(W.Status);
        public string PriceText => W.Price > 0 ? $"{W.Price:N0}원" : "";
        public bool HasLink => W.Link != "";
        public bool HasMemo => W.Memo != "";
        public string Memo => W.Memo;
        public bool HasAnswer => W.Answer != "" && W.Status is WishStatus.Ok or WishStatus.Hold;
        public string AnswerLine => $"{TogetherLogic.Other(W.Owner)}: \"{W.Answer}\"";
        public bool CanAsk => W.Status is WishStatus.Noted or WishStatus.Hold;
        public bool CanBuy => W.Status != WishStatus.Bought;
        public bool IsBought => W.Status == WishStatus.Bought;
        public string When => W.Status switch
        {
            WishStatus.Bought => $"{W.BoughtAt:M'/'d} 샀어요",
            WishStatus.Asked => $"{W.AskedAt:M'/'d} 상의 요청",
            WishStatus.Ok or WishStatus.Hold => $"{W.AnsweredAt:M'/'d} 답함",
            _ => $"{W.CreatedAt:M'/'d} 적음",
        };
    }

    public class SpendRow
    {
        public SpendRow(LedgerEntry e, LedgerStore s) { E = e; Method = s.EntryMethodLabel(e); }
        public LedgerEntry E { get; }
        public string Owner => E.Owner;
        public string Title => string.IsNullOrWhiteSpace(E.Description) ? E.Category : E.Description;
        public string Sub => $"{E.Date:M'/'d (ddd)} · {E.Category} · {Method}";
        public string Method { get; }
        public string AmountText => $"-{E.Amount:N0}원";
        public bool HasMemo => !string.IsNullOrWhiteSpace(E.Memo);
        public string Memo => E.Memo;
    }

    public class MemoryRow
    {
        public MemoryRow(TogetherMemory m, LedgerData ledger) { M = m; Cost = TogetherLogic.Cost(m, ledger); }
        public TogetherMemory M { get; }
        public decimal Cost { get; }
        public string Icon => MemoryKinds.Icon(M.Kind);
        public string Title => M.Title == "" ? (M.Place == "" ? M.Kind : M.Place) : M.Title;
        public string DateText => M.Date is { } d ? d.ToString(d.Year == DateTime.Today.Year ? "M월 d일 (ddd)" : "yyyy.M.d (ddd)") : M.IsPlan ? "언젠가" : "";
        public string Sub => string.Join(" · ", new[] { M.Kind, M.Place, M.IsPlan ? $"{TogetherLogic.Ga(M.By)} 가고 싶어요" : "" }.Where(s => !string.IsNullOrWhiteSpace(s) && s != Title));
        public string Hearts => TogetherLogic.HeartText(M.Hearts);
        public bool HasHearts => M.Hearts > 0;
        public string CostText => Cost > 0 ? $"{Cost:N0}원" : "";
        public bool HasNote => M.Note != "";
        public string Note => M.Note;
        public bool IsPlan => M.IsPlan;
    }

    public class MemoryMonth
    {
        public string Header { get; init; } = "";
        public string Sub { get; init; } = "";
        public List<MemoryRow> Rows { get; init; } = new();
    }

    public record HeartItem(int N, bool On)
    {
        public string Color => On ? "#E5484D" : "#D5DAE1";
        public string Param => N.ToString();
    }

    public partial class CandidateRow : ObservableObject
    {
        public CandidateRow(LedgerEntry e, bool on) { E = e; _isChecked = on; }
        public LedgerEntry E { get; }
        [ObservableProperty] private bool _isChecked;
        public string Text => $"{E.Date:M'/'d} {(string.IsNullOrWhiteSpace(E.Description) ? E.Category : E.Description)}";
        public string AmountText => $"{E.Amount:N0}원";
        public string Owner => E.Owner;
    }

    /// <summary>
    /// '우리 둘': 부탁 · 사고 싶은 것과 상의(큰 지출 확인 포함) · 데이트·추억.
    /// 데이터는 together.json (공통 TogetherLogic). PC 전용 기능 (폰·맥에는 넣지 않음)
    /// </summary>
    public partial class TogetherViewModel : ModuleViewModelBase
    {
        private static LifeStore<TogetherData>? _store;
        public static LifeStore<TogetherData> Store
        {
            get
            {
                if (_store != null) return _store;
                _store = new LifeStore<TogetherData>(TogetherLogic.FileName);
                if (TogetherLogic.FixUp(_store.Data)) _store.Save("우리 둘 시작");
                return _store;
            }
        }
        /// <summary>저장할 때마다 (왼쪽 메뉴 숫자 갱신)</summary>
        public static event Action? Changed;
        /// <summary>내가 할 일 수 (받은 부탁 + 상의 요청 + 확인할 큰 지출)</summary>
        public static int Pending()
        {
            try { Store.ReloadIfChanged(); return TogetherLogic.PendingCount(Store.Data, LedgerStore.Instance.Data, DeviceSettings.Me) + HeartPending(); }
            catch { return 0; }
        }
        public static string PendingText()
        {
            try { return string.Join(" · ", new[] { TogetherLogic.PendingSummary(Store.Data, LedgerStore.Instance.Data, DeviceSettings.Me), HeartPendingText() }.Where(s => s != "")); } catch { return ""; }
        }

        private TogetherData Data => Store.Data;
        private static LedgerStore Ledger => LedgerStore.Instance;
        public string Me => DeviceSettings.Me;
        public string Other => TogetherLogic.Other(Me);
        public string OtherGa => TogetherLogic.Ga(Other);

        public TogetherViewModel() { _rTo = TogetherLogic.Other(DeviceSettings.Me); }

        protected override bool ReloadIfChanged() => Store.ReloadIfChanged() | Ledger.ReloadIfChanged() | Hearts.ReloadIfChanged();

        private void Save(string label)
        {
            Store.Save(label);
            Refresh();
            Changed?.Invoke();
        }

        // ── 탭 ──
        public const string TabRequest = "부탁", TabWish = "상의", TabMemory = "추억";
        private static string _lastTab = TabRequest;
        [ObservableProperty] private string _tab = _lastTab == "게임" ? TabRequest : _lastTab;   // 게임은 이제 왼쪽 메뉴
        partial void OnTabChanged(string value)
        {
            _lastTab = value;
            if (value is TabQuestion or TabNotes) _lastHeart = value;
            if (value is TabMemory or TabDate) _lastMemory = value;
            foreach (var p in new[] { nameof(Group), nameof(IsHeartGroup), nameof(IsMemoryGroup), nameof(IsSingleGroup) }) OnPropertyChanged(p);
        }
        // ── 큰 탭 4개: 부탁 · 상의 · 마음(오늘의 질문·마음 쪽지) · 추억(추억 기록·데이트 뽑기). 게임은 왼쪽 메뉴로 따로 ──
        public const string GroupHeart = "마음";
        private static string _lastHeart = TabQuestion, _lastMemory = TabMemory;
        public string Group
        {
            get => Tab is TabQuestion or TabNotes ? GroupHeart : Tab is TabDate ? TabMemory : Tab;
            set { if (value != null) Tab = value switch { GroupHeart => _lastHeart, TabMemory => _lastMemory, _ => value }; }
        }
        public bool IsHeartGroup => Group == GroupHeart;
        public bool IsMemoryGroup => Group == TabMemory;
        public bool IsSingleGroup => !IsHeartGroup && !IsMemoryGroup;
        [ObservableProperty] private string _heartTabText = "마음";
        [ObservableProperty] private string _memorySubText = "추억 기록";
        [ObservableProperty] private string _requestTabText = "부탁";
        [ObservableProperty] private string _wishTabText = "사고 싶은 것 · 상의";
        [ObservableProperty] private string _memoryTabText = "추억";
        [ObservableProperty] private string _summary = "";

        // ═══════════════ 부탁 ═══════════════
        [ObservableProperty] private List<RequestRow> _forMe = new();
        [ObservableProperty] private List<RequestRow> _fromMe = new();
        [ObservableProperty] private List<RequestRow> _doneRows = new();
        [ObservableProperty] private string _rText = "";
        [ObservableProperty] private string _rTo;
        [ObservableProperty] private DateTime? _rDue;
        [ObservableProperty] private string _rError = "";
        public string[] People { get; } = { "남편", "아내" };
        public bool NoRequests => ForMe.Count == 0 && FromMe.Count == 0;

        [RelayCommand] private void SetDue(string? when)
        {
            var t = DateTime.Today;
            RDue = when switch
            {
                "오늘" => t, "내일" => t.AddDays(1),
                "주말" => t.AddDays((6 - (int)t.DayOfWeek + 7) % 7),   // 이번 토요일 (오늘이 토요일이면 오늘)
                _ => null,
            };
        }

        [RelayCommand] private void SendRequest()
        {
            var text = RText.Trim();
            if (text == "") { RError = "부탁할 내용을 적어 주세요."; return; }
            var r = new TogetherRequest { From = Me, To = RTo == Me ? Me : RTo, Text = text, Due = RDue };
            Data.Requests.Add(r);
            RText = ""; RDue = null; RError = "";
            Save($"부탁: {r.From} → {r.To} {text}");
            ShowToast(r.To == Me ? "내 할 일로 적었어요" : $"{r.To}에게 부탁했어요. 동기화되면 {r.To} 화면에 떠요");
        }

        [RelayCommand] private void ToggleRequest(RequestRow? row)
        {
            if (row == null) return;
            var r = row.R;
            TogetherLogic.MarkDone(r, !r.Done);
            Save(r.Done ? $"부탁 했어요: {r.Text}" : $"부탁 다시 할 일로: {r.Text}");
            if (r.Done) ShowToast($"'{r.Text}' 했어요 ✔", () => { TogetherLogic.MarkDone(r, false); Save($"부탁 되돌림: {r.Text}"); });
        }

        [RelayCommand] private void DeleteRequest(RequestRow? row)
        {
            if (row == null) return;
            var r = row.R; var idx = Data.Requests.IndexOf(r);
            Data.Requests.Remove(r);
            Save($"부탁 지움: {r.Text}");
            ShowToast($"'{r.Text}' 지웠어요", () => { Data.Requests.Insert(Math.Min(idx, Data.Requests.Count), r); Save($"부탁 되살림: {r.Text}"); });
        }

        [RelayCommand] private void ClearDone()
        {
            var done = Data.Requests.Where(r => r.Done).ToList();
            if (done.Count == 0) return;
            Data.Requests.RemoveAll(r => r.Done);
            Save($"끝난 부탁 {done.Count}개 정리");
            ShowToast($"끝난 부탁 {done.Count}개를 정리했어요", () => { Data.Requests.AddRange(done); Save("끝난 부탁 정리 취소"); });
        }

        // ═══════════════ 사고 싶은 것 · 상의 ═══════════════
        [ObservableProperty] private List<SpendRow> _spendRows = new();
        [ObservableProperty] private List<WishRow> _askedRows = new();
        [ObservableProperty] private List<WishRow> _mineRows = new();
        [ObservableProperty] private List<WishRow> _theirRows = new();
        [ObservableProperty] private string _wName = "";
        [ObservableProperty] private string _wPrice = "";
        [ObservableProperty] private string _wLink = "";
        [ObservableProperty] private string _wMemo = "";
        [ObservableProperty] private string _wError = "";
        [ObservableProperty] private string _bigSpendText = "";
        public bool HasSpends => SpendRows.Count > 0;
        public bool HasAsked => AskedRows.Count > 0;
        public string BigSpendHint => Data.BigSpend > 0
            ? $"{Data.BigSpend:N0}원 넘는 지출은 상대 화면에 '확인해 주세요'로 떠요 ({Data.BigSpendSince:M'/'d}부터)"
            : "큰 지출 확인을 껐어요";

        private void AddWish(bool ask)
        {
            var name = WName.Trim();
            if (name == "") { WError = "무엇을 사고 싶은지 적어 주세요."; return; }
            var w = new TogetherWish { Owner = Me, Name = name, Price = MoneyText.Parse(WPrice) ?? 0, Link = WLink.Trim(), Memo = WMemo.Trim() };
            if (ask) TogetherLogic.Ask(w);
            Data.Wishes.Add(w);
            WName = ""; WPrice = ""; WLink = ""; WMemo = ""; WError = "";
            Save(ask ? $"상의 요청: {name}" : $"사고 싶은 것: {name}");
            ShowToast(ask ? $"{Other}에게 상의를 요청했어요" : "적어 뒀어요");
        }
        [RelayCommand] private void NoteWish() => AddWish(false);
        [RelayCommand] private void AskNewWish() => AddWish(true);

        [RelayCommand] private void AskWish(WishRow? row)
        {
            if (row == null) return;
            TogetherLogic.Ask(row.W);
            Save($"상의 요청: {row.W.Name}");
            ShowToast($"{Other}에게 상의를 요청했어요");
        }
        [RelayCommand] private void AnswerOk(WishRow? row) => Answer(row, true);
        [RelayCommand] private void AnswerHold(WishRow? row) => Answer(row, false);
        private void Answer(WishRow? row, bool ok)
        {
            if (row == null) return;
            TogetherLogic.AnswerWish(row.W, ok, row.AnswerText ?? "");
            Save($"상의 답: {row.W.Name} — {row.W.Status}");
            ShowToast(ok ? $"좋다고 답했어요 👍" : "보류라고 답했어요");
        }

        [RelayCommand] private void BuyWish(WishRow? row)
        {
            if (row == null) return;
            var w = row.W;
            var ask = MessageBox.Show($"'{w.Name}'을(를) 샀다고 표시할게요.\n\n가계부에도 지출로 적을까요?", "샀어요", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (ask == MessageBoxResult.Cancel) return;
            string entryId = "";
            if (ask == MessageBoxResult.Yes)
            {
                var e = new LedgerEntry { Type = EntryTypes.Expense, Date = DateTime.Today, Owner = w.Owner, Amount = w.Price, Description = w.Name, Memo = w.Memo, Category = "쇼핑/의류" };
                HomeManager.Transaction.Views.Dialogs.EditEntry(e, null, w.Owner, isCopy: true, beforeSave: saved => entryId = saved.Id, title: $"산 것 가계부에 기록: {w.Name}");
            }
            TogetherLogic.Bought(w, entryId);
            Save($"샀어요: {w.Name}");
        }

        [RelayCommand] private void DeleteWish(WishRow? row)
        {
            if (row == null) return;
            var w = row.W; var idx = Data.Wishes.IndexOf(w);
            Data.Wishes.Remove(w);
            Save($"사고 싶은 것 지움: {w.Name}");
            ShowToast($"'{w.Name}' 지웠어요", () => { Data.Wishes.Insert(Math.Min(idx, Data.Wishes.Count), w); Save($"사고 싶은 것 되살림: {w.Name}"); });
        }

        [RelayCommand] private void OpenLink(WishRow? row)
        {
            if (row?.W.Link is not { Length: > 0 } link) return;
            if (!link.StartsWith("http", StringComparison.OrdinalIgnoreCase)) link = "https://" + link;
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); } catch { ShowToast("링크를 열지 못했어요"); }
        }

        [RelayCommand] private void CheckSpend(SpendRow? row)
        {
            if (row == null) return;
            TogetherLogic.CheckSpend(Data, row.E.Id, Me);
            Save($"큰 지출 확인: {row.Title} {row.E.Amount:N0}원");
            ShowToast("확인했어요 👍", () => { Data.SpendChecks.RemoveAll(c => c.Id == row.E.Id); Save("큰 지출 확인 취소"); });
        }
        [RelayCommand] private void CheckAllSpends()
        {
            foreach (var r in SpendRows) TogetherLogic.CheckSpend(Data, r.E.Id, Me);
            Save($"큰 지출 {SpendRows.Count}건 확인");
        }
        [RelayCommand] private void SaveBigSpend()
        {
            var v = MoneyText.Parse(BigSpendText) ?? 0;
            if (v < 0) v = 0;
            var turnedOn = Data.BigSpend <= 0 && v > 0;
            Data.BigSpend = v;
            if (turnedOn) Data.BigSpendSince = DateTime.Today;
            Save(v > 0 ? $"큰 지출 기준 {v:N0}원" : "큰 지출 확인 끔");
            ShowToast(v > 0 ? $"{v:N0}원 넘는 지출을 서로 확인해요" : "큰 지출 확인을 껐어요");
        }

        // ═══════════════ 추억 ═══════════════
        [ObservableProperty] private List<MemoryRow> _planRows = new();
        [ObservableProperty] private List<MemoryMonth> _pastMonths = new();
        [ObservableProperty] private string _memorySummary = "";
        public string[] KindList => MemoryKinds.List;
        [ObservableProperty] private TogetherMemory? _editing;
        [ObservableProperty] private bool _mIsPlan;
        [ObservableProperty] private string _mTitle = "";
        [ObservableProperty] private string _mPlace = "";
        [ObservableProperty] private string _mKind = "데이트";
        [ObservableProperty] private DateTime? _mDate = DateTime.Today;
        [ObservableProperty] private int _mHearts;
        [ObservableProperty] private string _mNote = "";
        [ObservableProperty] private string _mError = "";
        [ObservableProperty] private List<CandidateRow> _candidates = new();
        [ObservableProperty] private string _candidateSum = "";
        public bool IsEditingMemory => Editing != null;
        public string EditorTitle => Editing != null ? (MIsPlan ? "가고 싶은 곳 수정" : "추억 수정") : MIsPlan ? "가고 싶은 곳 적기" : "추억 남기기";
        public string SaveMemoryText => Editing != null ? "저장" : MIsPlan ? "적어두기" : "남기기";
        public bool HasCandidates => Candidates.Count > 0;
        public string HeartsText => MHearts == 0 ? "♡♡♡♡♡" : new string('♥', MHearts) + new string('♡', 5 - MHearts);

        partial void OnEditingChanged(TogetherMemory? value) => NotifyEditor();
        partial void OnMIsPlanChanged(bool value) { NotifyEditor(); LoadCandidates(); }
        partial void OnMDateChanged(DateTime? value) => LoadCandidates();
        partial void OnMHeartsChanged(int value) { OnPropertyChanged(nameof(HeartsText)); OnPropertyChanged(nameof(HeartItems)); }
        /// <summary>하트 다섯 개 (고른 만큼 빨강)</summary>
        public List<HeartItem> HeartItems => Enumerable.Range(1, 5).Select(n => new HeartItem(n, n <= MHearts)).ToList();
        private void NotifyEditor()
        {
            foreach (var p in new[] { nameof(IsEditingMemory), nameof(EditorTitle), nameof(SaveMemoryText) }) OnPropertyChanged(p);
        }

        private void LoadCandidates()
        {
            foreach (var c in Candidates) c.PropertyChanged -= OnCandidateChanged;
            if (MIsPlan || MDate is not { } d) { Candidates = new(); CandidateSum = ""; OnPropertyChanged(nameof(HasCandidates)); return; }
            var linked = Editing?.EntryIds ?? new List<string>();
            Candidates = TogetherLogic.CandidateEntries(Ledger.Data, d).Select(e => new CandidateRow(e, linked.Contains(e.Id))).ToList();
            foreach (var c in Candidates) c.PropertyChanged += OnCandidateChanged;
            UpdateCandidateSum();
            OnPropertyChanged(nameof(HasCandidates));
        }
        private void OnCandidateChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(CandidateRow.IsChecked)) UpdateCandidateSum(); }
        private void UpdateCandidateSum()
        {
            var sum = Candidates.Where(c => c.IsChecked).Sum(c => c.E.Amount);
            CandidateSum = sum > 0 ? $"이날 쓴 돈 {sum:N0}원" : "";
        }

        [RelayCommand] private void NewMemory(string? plan)
        {
            Editing = null;
            MIsPlan = plan == "plan";
            MTitle = ""; MPlace = ""; MKind = "데이트"; MDate = MIsPlan ? null : DateTime.Today; MHearts = 0; MNote = ""; MError = "";
            LoadCandidates(); NotifyEditor();
        }
        [RelayCommand] private void EditMemory(MemoryRow? row)
        {
            if (row == null) return;
            var m = row.M;
            Editing = m;
            MIsPlan = m.IsPlan; MTitle = m.Title; MPlace = m.Place; MKind = m.Kind; MDate = m.Date; MHearts = m.Hearts; MNote = m.Note; MError = "";
            LoadCandidates(); NotifyEditor();
        }
        [RelayCommand] private void SetHearts(string? n) { if (int.TryParse(n, out var v)) MHearts = MHearts == v ? 0 : v; }
        [RelayCommand] private void SaveMemory()
        {
            if (MTitle.Trim() == "" && MPlace.Trim() == "") { MError = "어디서 · 무엇을 했는지 적어 주세요."; return; }
            if (!MIsPlan && MDate == null) { MError = "날짜를 골라 주세요."; return; }
            var m = Editing ?? new TogetherMemory { By = Me };
            m.IsPlan = MIsPlan; m.Title = MTitle.Trim(); m.Place = MPlace.Trim(); m.Kind = MKind; m.Date = MDate?.Date; m.Hearts = MHearts; m.Note = MNote.Trim();
            if (!MIsPlan) m.EntryIds = Candidates.Where(c => c.IsChecked).Select(c => c.E.Id)
                    .Concat(m.EntryIds.Where(id => Candidates.All(c => c.E.Id != id)))   // 후보 밖(날짜 바꾸기 전) 연결은 그대로
                    .Distinct().ToList();
            bool isNew = Editing == null;
            if (isNew) Data.Memories.Add(m);
            Save($"{(m.IsPlan ? "가고 싶은 곳" : "추억")} {(isNew ? "추가" : "수정")}: {m.Title} {m.Place}".Trim());
            ShowToast(m.IsPlan ? "가고 싶은 곳에 적었어요" : "추억을 남겼어요 💕");
            NewMemory(m.IsPlan ? "plan" : "");
        }
        [RelayCommand] private void DeleteMemory()
        {
            var m = Editing; if (m == null) return;
            var idx = Data.Memories.IndexOf(m);
            Data.Memories.Remove(m);
            Save($"추억 지움: {m.Title}");
            NewMemory(m.IsPlan ? "plan" : "");
            ShowToast($"'{m.Title}' 지웠어요", () => { Data.Memories.Insert(Math.Min(idx, Data.Memories.Count), m); Save($"추억 되살림: {m.Title}"); });
        }
        /// <summary>가고 싶은 곳 → 다녀왔어요: 추억으로 바꾸고 오늘 날짜로 편집</summary>
        [RelayCommand] private void Visited(MemoryRow? row)
        {
            if (row == null) return;
            TogetherLogic.MarkVisited(row.M, DateTime.Today);
            Save($"다녀왔어요: {row.M.Title}");
            EditMemory(new MemoryRow(row.M, Ledger.Data));
            ShowToast("추억으로 옮겼어요. 하트·메모·쓴 돈을 채워 보세요");
        }

        // ═══════════════ 새로 그리기 ═══════════════
        public override void Refresh()
        {
            var me = Me; var ledger = Ledger.Data;
            ForMe = TogetherLogic.ForMe(Data, me).Select(r => new RequestRow(r)).ToList();
            FromMe = TogetherLogic.FromMe(Data, me).Select(r => new RequestRow(r)).ToList();
            DoneRows = TogetherLogic.DoneRecent(Data).Select(r => new RequestRow(r)).ToList();
            OnPropertyChanged(nameof(NoRequests));

            SpendRows = TogetherLogic.SpendsToCheck(Data, ledger, me).Select(e => new SpendRow(e, Ledger)).ToList();
            AskedRows = TogetherLogic.AskedToMe(Data, me).Select(w => new WishRow(w)).ToList();
            MineRows = TogetherLogic.Mine(Data, me).Select(w => new WishRow(w)).ToList();
            TheirRows = TogetherLogic.Theirs(Data, me).Select(w => new WishRow(w)).ToList();
            BigSpendText = Data.BigSpend > 0 ? Data.BigSpend.ToString("N0") : "";
            foreach (var p in new[] { nameof(HasSpends), nameof(HasAsked), nameof(BigSpendHint), nameof(Me), nameof(Other), nameof(OtherGa) }) OnPropertyChanged(p);

            PlanRows = TogetherLogic.Plans(Data).Select(m => new MemoryRow(m, ledger)).ToList();
            var past = TogetherLogic.Past(Data).Select(m => new MemoryRow(m, ledger)).ToList();
            PastMonths = past.GroupBy(r => r.M.Date is { } d ? new DateTime(d.Year, d.Month, 1) : DateTime.MinValue)
                .Select(g => new MemoryMonth
                {
                    Header = g.Key == DateTime.MinValue ? "날짜 없음" : g.Key.ToString("yyyy년 M월"),
                    Sub = $"{g.Count()}번" + (g.Sum(r => r.Cost) is var c && c > 0 ? $" · {c:N0}원" : ""),
                    Rows = g.ToList()
                }).ToList();
            var year = past.Where(r => r.M.Date?.Year == DateTime.Today.Year).ToList();
            MemorySummary = past.Count == 0 ? "" : $"올해 추억 {year.Count}개" + (year.Sum(r => r.Cost) is var yc && yc > 0 ? $" · 함께 쓴 돈 {yc:N0}원" : "");
            if (Editing != null && !Data.Memories.Contains(Editing)) NewMemory("");

            var nReq = ForMe.Count; var nWish = AskedRows.Count + SpendRows.Count;
            RequestTabText = nReq > 0 ? $"부탁  {nReq}" : "부탁";
            WishTabText = nWish > 0 ? $"사고 싶은 것 · 상의  {nWish}" : "사고 싶은 것 · 상의";
            MemoryTabText = "추억 · 데이트";
            MemorySubText = PlanRows.Count > 0 ? $"추억 · 가고 싶은 곳 {PlanRows.Count}" : "추억 기록";
            RefreshHearts();   // 오늘의 질문 · 마음 쪽지 (TogetherViewModel.Heart.cs)
            var heartN = (QuestionTabText.EndsWith("1") ? 1 : 0) + UnreadCount;
            HeartTabText = heartN > 0 ? $"마음  {heartN}" : "마음";
            var pend = PendingText();
            Summary = $"나는 {me} · " + (pend == "" ? "확인할 게 없어요 🙂" : pend);
        }
    }
}
