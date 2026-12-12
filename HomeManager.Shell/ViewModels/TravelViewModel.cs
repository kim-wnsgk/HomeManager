using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Schedule.ViewModels;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Travel;
using System.Diagnostics;
using System.IO;

namespace HomeManager.Shell.ViewModels
{
    // ── 왼쪽 목록 ──
    public class TripRow
    {
        public TripRow(Trip t, bool selected) { T = t; IsSelected = selected; }
        public Trip T { get; }
        public bool IsSelected { get; }
        public string Emoji => T.Emoji;
        public string Title => T.Title == "" ? (T.Destination == "" ? "이름 없는 여행" : T.Destination) : T.Title;
        public string Sub => "";
        public string DateText => T.Start == null
            ? string.Join(" · ", new[] { TravelLogic.PlaceText(T), T.Theme }.Where(s => s != "" && s != Title).DefaultIfEmpty("언젠가"))
            : TravelLogic.DateRange(T) + (TravelLogic.Nights(T) > 0 ? $" · {TravelLogic.Nights(T)}박" : " · 당일");
        public string DDay => TravelLogic.DDay(T, DateTime.Today);
        public string Bg => IsSelected ? "#EDF2FE" : "Transparent";
        public string Border => IsSelected ? "#9DB4F5" : "Transparent";
    }
    public class TripGroup
    {
        public string Header { get; init; } = "";
        public List<TripRow> Rows { get; init; } = new();
    }

    // ── 일정 ──
    public class StopRow
    {
        public StopRow(TripStop s) => S = s;
        public TripStop S { get; }
        public string Icon => TravelLogic.StopIcon(S.Kind);
        public string Time => S.Time == "" ? "" : S.Time;
        public bool HasTime => S.Time != "";
        public string Place => S.Place;
        public string Sub => string.Join(" · ", new[] { S.Kind, S.Memo }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public string CostText => S.Cost > 0 ? $"{S.Cost:N0}원" : "";
        public string Hearts => S.Hearts > 0 ? new string('♥', S.Hearts) : "♡";
        public string HeartColor => S.Hearts > 0 ? "#E5484D" : "#C3CAD5";
        public bool Done => S.Done;
    }
    public partial class DayRow : ObservableObject
    {
        private readonly Action<int, string> _saveNote;
        public DayRow(int day, Trip t, Action<int, string> saveNote)
        {
            Day = day; _saveNote = saveNote;
            Stops = TravelLogic.StopsOf(t, day).Select(s => new StopRow(s)).ToList();
            _note = TravelLogic.NoteOf(t, day);
            var d = TravelLogic.DayDate(t, day);
            Header = day == 0 ? (t.Start == null ? "가고 싶은 곳 · 해 보고 싶은 것" : "날짜 안 정한 곳") : $"{day}일차";
            DateText = d is { } x ? x.ToString("M월 d일 (ddd)") + (KoreanHolidays.Name(x) is { } h ? $" · {h}" : "") : "";
            IsToday = d?.Date == DateTime.Today;
            var cost = Stops.Sum(s => s.S.Cost);
            CostText = cost > 0 ? $"{cost:N0}원" : "";
        }
        public int Day { get; }
        public string Header { get; }
        public string DateText { get; }
        public bool IsToday { get; }
        public string CostText { get; }
        public List<StopRow> Stops { get; }
        public bool Empty => Stops.Count == 0;
        public bool ShowNote => Day > 0;
        private string _note;
        /// <summary>그날의 한 줄 — 칸을 벗어나면 저장</summary>
        public string Note
        {
            get => _note;
            set { if (SetProperty(ref _note, value ?? "")) _saveNote(Day, _note); }
        }
    }
    public record DayChoice(int Day, string Label);

    // ── 준비 ──
    public class CheckRow
    {
        public CheckRow(TripCheck c) => C = c;
        public TripCheck C { get; }
        public string Text => C.Text;
        public string Group => C.Group;
        public string Who => C.Who == "공동" ? "" : C.Who;
        public bool HasWho => C.Who != "공동";
        public bool Done => C.Done;
    }
    public class CheckGroupRow
    {
        public string Header { get; init; } = "";
        public List<CheckRow> Rows { get; init; } = new();
    }
    public class BookingRow
    {
        public BookingRow(TripBooking b, Trip t) { B = b; HasCost = b.CostId != "" && t.Costs.Any(c => c.Id == b.CostId); }
        public TripBooking B { get; }
        public bool HasCost { get; }
        public string Icon => TravelLogic.BookingIcon(B.Kind);
        public string Title => B.Name == "" ? B.Kind : B.Name;
        public string Sub => string.Join(" · ", new[] { B.Kind, B.Date is { } d ? d.ToString("M.d (ddd)") + (B.Time != "" ? " " + B.Time : "") : "", B.Memo }.Where(s => !string.IsNullOrWhiteSpace(s)));
        public string Code => B.Code;
        public bool HasCode => B.Code != "";
        public string PriceText => B.Price > 0 ? $"{B.Price:N0}원" : "";
        public bool CanCost => B.Price > 0 && !HasCost;
        public string CancelText => B.CancelBy is { } c ? (c.Date < DateTime.Today ? $"무료 취소 지남 ({c:M.d})" : $"무료 취소 {c:M.d}까지" + ((c.Date - DateTime.Today).Days <= 3 ? " ⚠" : "")) : "";
        public bool HasCancel => B.CancelBy != null;
        public string CancelColor => B.CancelBy is { } c && (c.Date - DateTime.Today).Days <= 3 && c.Date >= DateTime.Today ? "#E8590C" : "#8A94A6";
    }

    // ── 비용 ──
    public class CostRow
    {
        public CostRow(TripCostLine l) => L = l;
        public TripCostLine L { get; }
        public string Kind => L.Kind;
        public string KindColor => TravelLogic.KindColor(L.Kind);
        public string Name => L.Name;
        public string DateText => L.Date is { } d ? d.ToString("M.d") : "";
        public string AmountText => $"{L.Amount:N0}원";
        public string Source => L.Source == "가계부" ? "가계부" : "직접 적음";
        public bool FromLedger => L.Source == "가계부";
    }
    public class KindRow
    {
        public KindRow(KindSum k, decimal total) { K = k; Share = total == 0 ? "" : $"{k.Amount / total:P0}"; }
        public KindSum K { get; }
        public string Share { get; }
        public string Kind => K.Kind;
        public string Color => TravelLogic.KindColor(K.Kind);
        public double Ratio => K.Ratio;
        public string AmountText => $"{K.Amount:N0}원";
    }
    public partial class CandRow : ObservableObject
    {
        public CandRow(LedgerEntry e, string method) { E = e; Method = method; }
        public LedgerEntry E { get; }
        public string Method { get; }
        [ObservableProperty] private bool _isChecked;
        public string Text => $"{E.Date:M.d} {(string.IsNullOrWhiteSpace(E.Description) ? E.Category : E.Description)}";
        public string Sub => $"{E.Owner} · {E.Category} · {Method}";
        public string AmountText => $"{E.Amount:N0}원";
    }

    // ── 통계 ──
    public record PlaceRow(string Name, string Sub, double Ratio, string Icon);
    public record YearRow(string Year, string Text);
    /// <summary>한눈에: 숫자 칸 (누르면 그 탭으로)</summary>
    public record OverTile(string Key, string Icon, string Title, string Value, string Sub, double Ratio, bool HasRatio, string Color);
    /// <summary>한눈에: 챙길 것</summary>
    public record AlertRow(string Icon, string Text, string Color, string Key);
    /// <summary>한눈에: 하루 한 줄</summary>
    public record DayLine(int Day, string Header, string DateText, string Places, bool IsToday, bool Empty, string Note)
    {
        public bool HasNote => Note != "";
    }

    /// <summary>
    /// 우리 여행: 여행마다 날짜별 일정 · 준비물 · 예약 · 비용(가계부 연결) · 후기 + 우리 여행 통계.
    /// 데이터는 travel.json (공통 TravelLogic). PC 전용 기능
    /// </summary>
    public partial class TravelViewModel : ModuleViewModelBase
    {
        private static LifeStore<TravelData>? _store;
        public static LifeStore<TravelData> Store => _store ??= new LifeStore<TravelData>(TravelLogic.FileName);
        private static LifeStore<ScheduleData>? _schedule;
        private static LifeStore<ScheduleData> Schedule => _schedule ??= new LifeStore<ScheduleData>("schedule.json");
        private TravelData Data => Store.Data;
        private static LedgerStore Ledger => LedgerStore.Instance;

        protected override bool ReloadIfChanged() => Store.ReloadIfChanged() | Ledger.ReloadIfChanged() | Schedule.ReloadIfChanged();

        private void Save(string label)
        {
            Store.Save(label);
            if (Store.LastError is { } err) ShowToast(err);
            Refresh();
        }

        // 선택한 여행 (Id로 기억 — 다시 읽어도 유지)
        private string _selectedId = "";
        private Trip? Sel => Data.Trips.FirstOrDefault(t => t.Id == _selectedId);
        public bool HasTrip => Sel != null && !IsEditing;
        public bool ShowStats => Sel == null && !IsEditing;
        [ObservableProperty] private bool _isEditing;
        partial void OnIsEditingChanged(bool value) { OnPropertyChanged(nameof(HasTrip)); OnPropertyChanged(nameof(ShowStats)); }

        // ── 상세 탭 ──
        public const string SecOver = "한눈에", SecPlan = "일정", SecPrep = "준비", SecCost = "비용", SecReview = "후기";
        private static string _lastSection = SecOver;

        // ── 한눈에 ──
        [ObservableProperty] private List<OverTile> _tiles = new();
        [ObservableProperty] private List<AlertRow> _alerts = new();
        [ObservableProperty] private List<DayLine> _dayLines = new();
        [ObservableProperty] private string _oHearts = "";
        [ObservableProperty] private string _oReview = "";
        public bool HasAlerts => Alerts.Count > 0;
        public bool HasOReview => OHearts != "" || OReview != "";
        partial void OnAlertsChanged(List<AlertRow> value) => OnPropertyChanged(nameof(HasAlerts));
        [RelayCommand] private void Go(string? key)
        {
            if (key == "edit") { EditTrip(); return; }
            if (!string.IsNullOrEmpty(key)) Section = key;
        }
        [ObservableProperty] private string _section = _lastSection;
        partial void OnSectionChanged(string value) => _lastSection = value;

        // ── 머리 ──
        [ObservableProperty] private List<TripGroup> _groups = new();
        [ObservableProperty] private string _summary = "";
        [ObservableProperty] private int _importCount;
        public bool CanImport => ImportCount > 0;
        public string ImportText => $"일정에서 가져오기 ({ImportCount})";
        partial void OnImportCountChanged(int value) { OnPropertyChanged(nameof(CanImport)); OnPropertyChanged(nameof(ImportText)); }
        public bool NoTrips => Data.Trips.Count == 0;

        // ── 상세 ──
        [ObservableProperty] private string _hEmoji = "";
        [ObservableProperty] private string _hTitle = "";
        [ObservableProperty] private string _hDate = "";
        [ObservableProperty] private string _hDDay = "";
        [ObservableProperty] private string _hStatus = "";
        [ObservableProperty] private string _hSub = "";
        [ObservableProperty] private string _hInfo = "";
        [ObservableProperty] private bool _hInSchedule;
        [ObservableProperty] private bool _hHasDates;
        public bool CanAddSchedule => HHasDates && !HInSchedule;
        partial void OnHInScheduleChanged(bool value) => OnPropertyChanged(nameof(CanAddSchedule));
        partial void OnHHasDatesChanged(bool value) => OnPropertyChanged(nameof(CanAddSchedule));

        public override void Refresh()
        {
            var today = DateTime.Today;
            var trips = Data.Trips;
            var sel = Sel;
            if (sel == null && _selectedId != "") _selectedId = "";
            TripRow R(Trip t) => new(t, t.Id == _selectedId);
            var groups = new List<TripGroup>();
            void Add(string h, IEnumerable<Trip> ts) { var l = ts.Select(R).ToList(); if (l.Count > 0) groups.Add(new TripGroup { Header = h, Rows = l }); }
            Add("✈ 여행 중", trips.Where(t => TravelLogic.Status(t, today) == TravelLogic.StNow).OrderBy(t => t.Start));
            Add("다가오는 여행", trips.Where(t => TravelLogic.Status(t, today) == TravelLogic.StSoon).OrderBy(t => t.Start));
            Add("가고 싶은 곳", trips.Where(t => TravelLogic.Status(t, today) == TravelLogic.StWish).OrderByDescending(t => t.CreatedAt));
            foreach (var y in trips.Where(t => TravelLogic.Status(t, today) == TravelLogic.StDone).GroupBy(t => t.Start!.Value.Year).OrderByDescending(g => g.Key))
                Add($"{y.Key}년 다녀온 여행", y.OrderByDescending(t => t.Start));
            Groups = groups;

            var st = TravelLogic.Stats(Data, Ledger.Data, today);
            Summary = st.Done == 0 && st.Next == null ? "우리가 함께한 여행을 날짜별로 남겨요"
                : string.Join(" · ", new[]
                {
                    st.Done > 0 ? $"다녀온 여행 {st.Done}번" : "",
                    st.Nights > 0 ? $"함께 {st.Nights}박" : "",
                    st.Next is { } n ? $"다음 여행 {(n.Title == "" ? n.Destination : n.Title)} {TravelLogic.DDay(n, today)}" : "",
                }.Where(s => s != ""));
            try { ImportCount = TravelLogic.Importable(Data, Schedule.Data).Count; } catch { ImportCount = 0; }
            OnPropertyChanged(nameof(NoTrips));
            RefreshStats(st);
            RefreshDetail();
            OnPropertyChanged(nameof(HasTrip)); OnPropertyChanged(nameof(ShowStats));
        }

        [RelayCommand] private void Select(TripRow? row)
        {
            if (row == null) return;
            if (_selectedId != row.T.Id) Section = SecOver;   // 다른 여행을 고르면 '한눈에'부터
            _selectedId = row.T.Id; IsEditing = false;
            Refresh();
        }
        [RelayCommand] private void ShowAll() { _selectedId = ""; IsEditing = false; Refresh(); }

        private void RefreshDetail()
        {
            var t = Sel;
            if (t == null) return;
            var today = DateTime.Today;
            HEmoji = t.Emoji; HTitle = t.Title == "" ? t.Destination : t.Title;
            HDate = TravelLogic.DateRange(t) + (TravelLogic.LengthText(t) is { Length: > 0 } l ? $"  ·  {l}" : "");
            HDDay = TravelLogic.DDay(t, today);
            HStatus = TravelLogic.Status(t, today);
            HSub = string.Join(" · ", new[] { t.Region, TravelLogic.PlaceText(t), t.Cities }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
            HInfo = string.Join(" · ", new[] { t.Companions, t.Theme, t.By == "공동" ? "" : $"{t.By}가 적음" }.Where(s => !string.IsNullOrWhiteSpace(s)));
            HHasDates = t.Start != null;
            HInSchedule = t.ScheduleId != "" && Schedule.Data.Items.Any(i => i.Id == t.ScheduleId);

            // 일정
            var days = new List<DayRow>();
            var n = TravelLogic.DayCount(t);
            for (int d = 1; d <= n; d++) days.Add(new DayRow(d, t, SaveNote));
            if (n == 0 || t.Stops.Any(s => s.Day == 0 || s.Day > n)) days.Add(new DayRow(0, t, SaveNote));
            Days = days;
            DayChoices = (n == 0 ? new[] { new DayChoice(0, "언젠가") } : Enumerable.Range(1, n).Select(d => new DayChoice(d, $"{d}일차 · {TravelLogic.DayDate(t, d):M.d (ddd)}")).Append(new DayChoice(0, "날짜 미정"))).ToList();
            if (!DayChoices.Any(c => c.Day == SDay?.Day)) SDay = DayChoices.FirstOrDefault(c => c.Day == Math.Clamp((today.Date - (t.Start ?? today).Date).Days + 1, 1, Math.Max(1, n))) ?? DayChoices[0];
            else SDay = DayChoices.First(c => c.Day == SDay!.Day);
            var stops = t.Stops.Count; var done = t.Stops.Count(s => s.Done);
            PlanSummary = stops == 0 ? "아직 일정이 없어요. 아래에서 하루씩 채워 보세요." : $"일정 {stops}곳" + (done > 0 ? $" · 다녀온 곳 {done}" : "");

            // 준비
            CheckGroups = t.Checks.GroupBy(c => c.Group).OrderBy(g => Array.IndexOf(TravelLogic.CheckGroups, g.Key) is var i && i < 0 ? 99 : i)
                .Select(g => new CheckGroupRow { Header = g.Key, Rows = g.OrderBy(c => c.Done).Select(c => new CheckRow(c)).ToList() }).ToList();
            var cd = t.Checks.Count(c => c.Done);
            CheckRatio = t.Checks.Count == 0 ? 0 : (double)cd / t.Checks.Count;
            CheckText = t.Checks.Count == 0 ? "준비물이 없어요. '기본 준비물 넣기'를 눌러 보세요." : cd == t.Checks.Count ? $"다 챙겼어요! ({cd}개) 🎒" : $"{cd} / {t.Checks.Count}개 챙김";
            Bookings = t.Bookings.OrderBy(b => b.Date ?? DateTime.MaxValue).ThenBy(b => b.Time).Select(b => new BookingRow(b, t)).ToList();
            var bp = t.Bookings.Sum(b => b.Price);
            BookingText = t.Bookings.Count == 0 ? "항공·숙소·렌터카 예약을 적어 두면 예약 번호와 무료 취소 날짜를 한눈에 볼 수 있어요." : $"예약 {t.Bookings.Count}개" + (bp > 0 ? $" · 금액 {bp:N0}원" : "");

            // 비용
            var lines = TravelLogic.CostLines(t, Ledger.Data);
            var spent = lines.Sum(l => l.Amount);
            CostRows = lines.Select(l => new CostRow(l)).ToList();
            KindRows = TravelLogic.ByKind(t, Ledger.Data).Select(k => new KindRow(k, spent)).ToList();
            SpentText = $"{spent:N0}원";
            BudgetRatio = t.Budget > 0 ? Math.Min(1, (double)(spent / t.Budget)) : 0;
            HasBudget = t.Budget > 0;
            BudgetText = t.Budget <= 0 ? "예산을 정하지 않았어요 (여행 고치기에서 정할 수 있어요)"
                : spent <= t.Budget ? $"예산 {t.Budget:N0}원 중 {spent / t.Budget:P0} · {t.Budget - spent:N0}원 남음"
                : $"예산 {t.Budget:N0}원보다 {spent - t.Budget:N0}원 더 썼어요";
            BudgetColor = t.Budget > 0 && spent > t.Budget ? "#E5484D" : spent > t.Budget * 0.9m && t.Budget > 0 ? "#E8590C" : "#3D63DD";
            PerText = string.Join(" · ", new[]
            {
                TravelLogic.Nights(t) > 0 && spent > 0 ? $"1박에 {spent / TravelLogic.Nights(t):N0}원" : "",
                TravelLogic.DayCount(t) > 0 && spent > 0 ? $"하루 {spent / TravelLogic.DayCount(t):N0}원" : "",
                t.Companions == "둘이서" && spent > 0 ? $"한 사람 {spent / 2:N0}원" : "",
            }.Where(s => s != ""));
            var cands = TravelLogic.Candidates(t, Ledger.Data);
            Candidates = cands.Select(e => new CandRow(e, Ledger.EntryMethodLabel(e))).ToList();
            CandText = t.Start == null ? "날짜를 정하면 그 기간의 가계부 지출을 찾아 줘요."
                : cands.Count == 0 ? "연결할 만한 가계부 지출이 없어요 (여행 기간 ±1일, 출발 전 90일의 여행·항공·숙소)."
                : $"여행 기간에 쓴 가계부 지출 {cands.Count}개 — 이 여행에 쓴 것을 골라 연결하세요.";

            // 후기
            RHearts = t.Hearts; RBestH = t.BestHusband; RBestW = t.BestWife; RReview = t.Review; RAgain = t.Again; RPhoto = t.PhotoFolder;
            BestStops = t.Stops.Where(s => s.Hearts > 0).OrderByDescending(s => s.Hearts).ThenBy(s => s.Day).Take(5).Select(s => new StopRow(s)).ToList();
            ReviewDirty = false;
            OnPropertyChanged(nameof(HeartItems)); OnPropertyChanged(nameof(PhotoExists)); OnPropertyChanged(nameof(HasBestStops));
            OnPropertyChanged(nameof(HasCandidates)); OnPropertyChanged(nameof(HasCosts)); OnPropertyChanged(nameof(HasBookings));
            RefreshOverview(t, n, spent, cands.Count);
        }

        private void RefreshOverview(Trip t, int n, decimal spent, int candCount)
        {
            var today = DateTime.Today;
            var status = TravelLogic.Status(t, today);
            bool done = status == TravelLogic.StDone, wish = status == TravelLogic.StWish;
            var emptyDays = Enumerable.Range(1, n).Where(d => !t.Stops.Any(s => s.Day == d)).ToList();
            var stops = t.Stops.Count; var visited = t.Stops.Count(s => s.Done);
            var cd = t.Checks.Count(c => c.Done);
            var tiles = new List<OverTile>
            {
                new(SecPlan, "📅", "일정", stops == 0 ? "비어 있음" : $"{stops}곳",
                    n == 0 ? (stops == 0 ? "가고 싶은 곳을 적어 보세요" : "날짜를 정하면 하루씩 나눠요")
                    : emptyDays.Count == 0 ? $"{n}일 모두 채움" + (visited > 0 ? $" · 다녀옴 {visited}" : "") : $"{n}일 중 {emptyDays.Count}일 비어 있음",
                    0, false, "#1098AD"),
            };
            if (done)
                tiles.Add(new(SecReview, "💌", "후기", t.Hearts > 0 ? new string('♥', t.Hearts) : "아직",
                    t.Review != "" || t.BestHusband != "" || t.BestWife != "" ? "이야기 적음" + (t.Again ? " · 다시 가고 싶어요" : "") : "어땠는지 남겨 보세요", 0, false, "#E5484D"));
            else
                tiles.Add(new(SecPrep, "🎒", "준비물", t.Checks.Count == 0 ? "없음" : $"{cd} / {t.Checks.Count}",
                    t.Checks.Count == 0 ? "기본 준비물을 넣어 보세요" : cd == t.Checks.Count ? "다 챙겼어요" : $"{t.Checks.Count - cd}개 남음",
                    t.Checks.Count == 0 ? 0 : (double)cd / t.Checks.Count, t.Checks.Count > 0, "#12A26B"));
            var next = t.Bookings.Where(b => b.Date is { } d && d.Date >= today).OrderBy(b => b.Date).ThenBy(b => b.Time).FirstOrDefault();
            tiles.Add(new(SecPrep, "🎫", "예약", t.Bookings.Count == 0 ? "없음" : $"{t.Bookings.Count}개",
                next != null ? $"다음: {next.Kind} {next.Date:M.d} {next.Time}".TrimEnd()
                : t.Bookings.Count == 0 ? "항공·숙소를 적어 두세요" : string.Join(", ", t.Bookings.Select(b => b.Kind).Distinct()),
                0, false, "#7048E8"));
            tiles.Add(new(SecCost, "💰", "쓴 돈", spent > 0 ? $"{spent:N0}원" : "0원",
                t.Budget > 0 ? (spent == 0 ? $"예산 {t.Budget:N0}원" : spent <= t.Budget ? $"예산의 {spent / t.Budget:P0}" : $"예산 {spent - t.Budget:N0}원 넘음") : spent > 0 ? (PerText == "" ? "예산 없음" : PerText.Split(" · ")[0]) : "가계부에서 연결해요",
                BudgetRatio, t.Budget > 0, BudgetColor));
            Tiles = tiles;

            // 챙길 것
            var al = new List<AlertRow>();
            if (wish) al.Add(new("📅", "날짜를 정하면 다가오는 여행으로 옮겨지고 날짜별 일정을 짤 수 있어요", "#1098AD", "edit"));
            if (!done && !wish)
            {
                foreach (var b in t.Bookings.Where(b => b.CancelBy is { } c && c.Date >= today && (c.Date - today).Days <= 7).OrderBy(b => b.CancelBy))
                    al.Add(new("⚠", $"{b.Name} 무료 취소 {b.CancelBy:M.d}까지 (D-{(b.CancelBy!.Value.Date - today).Days})", "#E8590C", SecPrep));
                if (t.Checks.Count == 0) al.Add(new("🎒", "준비물 목록이 아직 없어요", "#12A26B", SecPrep));
                else if (cd < t.Checks.Count && status == TravelLogic.StSoon && (t.Start!.Value.Date - today).Days <= 14)
                    al.Add(new("🎒", $"아직 안 챙긴 준비물 {t.Checks.Count - cd}개", "#12A26B", SecPrep));
                if (emptyDays.Count > 0)
                    al.Add(new("📅", "일정이 빈 날: " + string.Join(", ", emptyDays.Take(5).Select(d => $"{d}일차")) + (emptyDays.Count > 5 ? " …" : ""), "#1098AD", SecPlan));
                if (t.Bookings.Count == 0 && t.Region == TravelLogic.Abroad) al.Add(new("🎫", "항공·숙소 예약을 적어 두면 예약 번호를 바로 볼 수 있어요", "#7048E8", SecPrep));
            }
            if (t.Budget > 0 && spent > t.Budget) al.Add(new("💰", $"예산보다 {spent - t.Budget:N0}원 더 썼어요", "#E5484D", SecCost));
            else if (t.Budget > 0 && spent > t.Budget * 0.9m) al.Add(new("💰", $"예산이 {t.Budget - spent:N0}원 남았어요", "#E8590C", SecCost));
            if (candCount > 0 && !wish) al.Add(new("💰", $"연결할 만한 가계부 지출 {candCount}개가 있어요", "#3D63DD", SecCost));
            if (done && t.Hearts == 0 && t.Review == "" && t.BestHusband == "" && t.BestWife == "") al.Add(new("💌", "아직 후기를 안 적었어요", "#E5484D", SecReview));
            Alerts = al;

            // 하루 한 줄
            var lines = new List<DayLine>();
            for (int d = 1; d <= n; d++)
            {
                var ss = TravelLogic.StopsOf(t, d).ToList();
                var dt = TravelLogic.DayDate(t, d);
                lines.Add(new(d, $"{d}일차", dt is { } x ? x.ToString("M.d (ddd)") : "",
                    ss.Count == 0 ? "비어 있어요" : string.Join("  →  ", ss.Select(s => $"{TravelLogic.StopIcon(s.Kind)} {s.Place}")),
                    dt?.Date == today, ss.Count == 0, TravelLogic.NoteOf(t, d)));
            }
            var und = t.Stops.Where(s => s.Day == 0 || s.Day > n).ToList();
            if (und.Count > 0)
                lines.Add(new(0, n == 0 ? "하고 싶은 것" : "날짜 미정", "", string.Join("  ·  ", und.Select(s => $"{TravelLogic.StopIcon(s.Kind)} {s.Place}")), false, false, ""));
            DayLines = lines;

            OHearts = t.Hearts > 0 ? new string('♥', t.Hearts) : "";
            OReview = string.Join("\n", new[]
            {
                t.BestHusband != "" ? $"남편: {t.BestHusband}" : "",
                t.BestWife != "" ? $"아내: {t.BestWife}" : "",
                t.Review,
            }.Where(s => s != ""));
            OnPropertyChanged(nameof(HasOReview));
        }

        // ═══════════════ 새 여행 · 고치기 ═══════════════
        [ObservableProperty] private string _fTitle = "";
        [ObservableProperty] private string _fEmoji = "✈️";
        [ObservableProperty] private string _fRegion = TravelLogic.Domestic;
        [ObservableProperty] private string _fCountry = "";
        [ObservableProperty] private string _fDest = "";
        [ObservableProperty] private string _fCities = "";
        [ObservableProperty] private DateTime? _fStart;
        [ObservableProperty] private DateTime? _fEnd;
        [ObservableProperty] private string _fCompanions = "둘이서";
        [ObservableProperty] private string _fTheme = "";
        [ObservableProperty] private string _fBudget = "";
        [ObservableProperty] private string _fError = "";
        [ObservableProperty] private bool _isNew;
        public string[] Emojis => TravelLogic.Emojis;
        public string[] Regions { get; } = { TravelLogic.Domestic, TravelLogic.Abroad };
        public string[] Companions => TravelLogic.CompanionList;
        public string[] Themes => TravelLogic.Themes;
        public bool IsAbroad => FRegion == TravelLogic.Abroad;
        partial void OnFRegionChanged(string value) => OnPropertyChanged(nameof(IsAbroad));
        partial void OnFStartChanged(DateTime? value) { if (value is { } s && (FEnd == null || FEnd < s)) FEnd = s; OnPropertyChanged(nameof(FLength)); }
        partial void OnFEndChanged(DateTime? value) => OnPropertyChanged(nameof(FLength));
        public string FLength => FStart is { } s ? TravelLogic.LengthText(new Trip { Start = s, End = FEnd ?? s }) : "날짜를 비워 두면 '가고 싶은 곳'에 들어가요";
        public string FormTitle => IsNew ? "새 여행" : "여행 고치기";
        partial void OnIsNewChanged(bool value) => OnPropertyChanged(nameof(FormTitle));

        [RelayCommand] private void NewTrip()
        {
            IsNew = true;
            FTitle = ""; FEmoji = "✈️"; FRegion = TravelLogic.Domestic; FCountry = ""; FDest = ""; FCities = "";
            FStart = null; FEnd = null; FCompanions = "둘이서"; FTheme = ""; FBudget = ""; FError = "";
            IsEditing = true;
        }
        [RelayCommand] private void EditTrip()
        {
            if (Sel is not { } t) return;
            IsNew = false;
            FTitle = t.Title; FEmoji = t.Emoji; FRegion = t.Region; FCountry = t.Country; FDest = t.Destination; FCities = t.Cities;
            FStart = t.Start; FEnd = t.End; FCompanions = t.Companions; FTheme = t.Theme; FBudget = t.Budget > 0 ? t.Budget.ToString("N0") : ""; FError = "";
            IsEditing = true;
        }
        [RelayCommand] private void PickEmoji(string e) => FEmoji = e;
        [RelayCommand] private void CancelEdit() { IsEditing = false; Refresh(); }
        [RelayCommand] private void SaveTrip()
        {
            var title = FTitle.Trim(); var dest = FDest.Trim();
            if (title == "" && dest == "") { FError = "여행 이름이나 여행지를 적어 주세요."; return; }
            if (FStart is { } s && FEnd is { } e && e < s) { FError = "끝나는 날이 시작하는 날보다 빨라요."; return; }
            decimal budget = 0;
            if (FBudget.Trim() != "" && !decimal.TryParse(FBudget.Replace(",", "").Replace("원", "").Trim(), out budget)) { FError = "예산은 숫자로 적어 주세요."; return; }
            var t = IsNew ? new Trip { By = DeviceSettings.Me } : Sel!;
            if (t == null) { IsEditing = false; return; }
            t.Title = title; t.Emoji = FEmoji; t.Region = FRegion; t.Country = FRegion == TravelLogic.Abroad ? FCountry.Trim() : ""; t.Destination = dest; t.Cities = FCities.Trim();
            t.Start = FStart?.Date; t.End = FStart == null ? null : (FEnd ?? FStart)?.Date; t.Companions = FCompanions; t.Theme = FTheme ?? ""; t.Budget = Math.Max(0, budget);
            if (IsNew) Data.Trips.Add(t);
            // 날짜를 줄였으면 넘친 일정은 '날짜 안 정한 곳'으로
            var nd = TravelLogic.DayCount(t);
            foreach (var st in t.Stops.Where(x => x.Day > nd)) st.Day = 0;
            // 일정에 넣은 여행이면 일정 날짜도 같이
            if (t.ScheduleId != "" && Schedule.Data.Items.FirstOrDefault(i => i.Id == t.ScheduleId) is { } si && t.Start is { } ts)
            {
                si.StartDate = ts; si.EndDate = t.End ?? ts; si.Title = $"{t.Emoji} {(t.Title == "" ? t.Destination : t.Title)}"; si.Place = t.Destination;
                Schedule.Save($"여행 날짜 맞춤: {si.Title}");
            }
            _selectedId = t.Id; IsEditing = false;
            Save(IsNew ? $"여행 추가: {(title == "" ? dest : title)}" : $"여행 고침: {(title == "" ? dest : title)}");
            ShowToast(IsNew ? (t.Start == null ? "가고 싶은 곳에 담았어요" : "여행을 만들었어요. 일정·준비물을 채워 보세요") : "고쳤어요");
        }
        [RelayCommand] private void DeleteTrip()
        {
            if (Sel is not { } t) return;
            if (System.Windows.MessageBox.Show($"'{(t.Title == "" ? t.Destination : t.Title)}' 여행 기록을 지울까요?\n일정·준비물·비용·후기가 모두 지워져요. (바로 아래 '되돌리기'로 살릴 수 있어요)",
                    "여행 지우기", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
            var idx = Data.Trips.IndexOf(t);
            Data.Trips.Remove(t);
            _selectedId = ""; IsEditing = false;
            Save($"여행 지움: {t.Title}");
            ShowToast("여행을 지웠어요", () => { Data.Trips.Insert(Math.Min(idx, Data.Trips.Count), t); _selectedId = t.Id; Save($"여행 되살림: {t.Title}"); });
        }

        // ── 일정(달력)과 잇기 ──
        [RelayCommand] private void AddToSchedule()
        {
            if (Sel is not { } t || t.Start is not { } s) return;
            if (t.ScheduleId != "" && Schedule.Data.Items.Any(i => i.Id == t.ScheduleId)) { ShowToast("이미 일정에 있어요"); return; }
            var item = new ScheduleItem
            {
                Id = Guid.NewGuid().ToString("N"), Title = $"{t.Emoji} {(t.Title == "" ? t.Destination : t.Title)}", Place = t.Destination,
                Category = "여행", Owner = "공동", StartDate = s, EndDate = t.End ?? s, IsAllDay = true, RemindDays = 3,
                Memo = "여행 기록에서 넣음",
            };
            Schedule.Data.Items.Add(item);
            Schedule.Save($"일정 추가: {item.Title}");
            t.ScheduleId = item.Id;
            Save($"여행 일정 연결: {item.Title}");
            ShowToast("일정(달력)에 넣었어요. 3일 전부터 알려 줘요");
        }
        [RelayCommand] private void ImportSchedule()
        {
            var list = TravelLogic.Importable(Data, Schedule.Data);
            if (list.Count == 0) return;
            var added = list.Select(TravelLogic.FromSchedule).ToList();
            Data.Trips.AddRange(added);
            _selectedId = added[0].Id;
            Save($"일정에서 여행 {added.Count}개 가져옴");
            ShowToast($"일정의 여행 {added.Count}개를 가져왔어요", () => { foreach (var a in added) Data.Trips.Remove(a); _selectedId = ""; Save("일정에서 가져오기 취소"); });
        }

        // ═══════════════ 일정 (날짜별) ═══════════════
        [ObservableProperty] private List<DayRow> _days = new();
        [ObservableProperty] private List<DayChoice> _dayChoices = new();
        [ObservableProperty] private DayChoice? _sDay;
        [ObservableProperty] private string _sTime = "";
        [ObservableProperty] private string _sKind = "관광";
        [ObservableProperty] private string _sPlace = "";
        [ObservableProperty] private string _sMemo = "";
        [ObservableProperty] private string _sCost = "";
        [ObservableProperty] private string _sError = "";
        [ObservableProperty] private string _planSummary = "";
        public string[] StopKinds => TravelLogic.StopKinds;

        private void SaveNote(int day, string text)
        {
            if (Sel is not { } t || TravelLogic.NoteOf(t, day) == text.Trim()) return;
            TravelLogic.SetNote(t, day, text);
            Store.Save($"여행 {day}일차 기록");
        }
        [RelayCommand] private void AddStopTo(DayRow? d) { if (d != null) SDay = DayChoices.FirstOrDefault(c => c.Day == d.Day) ?? SDay; }
        [RelayCommand] private void AddStop()
        {
            if (Sel is not { } t) return;
            var place = SPlace.Trim();
            if (place == "") { SError = "어디인지(무엇을 할지) 적어 주세요."; return; }
            decimal cost = 0;
            if (SCost.Trim() != "" && !decimal.TryParse(SCost.Replace(",", "").Replace("원", "").Trim(), out cost)) { SError = "비용은 숫자로 적어 주세요."; return; }
            var s = new TripStop { Day = SDay?.Day ?? 0, Time = TravelLogic.NormalizeTime(STime), Kind = SKind, Place = place, Memo = SMemo.Trim(), Cost = Math.Max(0, cost) };
            t.Stops.Add(s);
            SPlace = ""; SMemo = ""; SCost = ""; STime = ""; SError = "";
            Save($"여행 일정 추가: {place}");
        }
        [RelayCommand] private void ToggleStop(StopRow? r)
        {
            if (r == null || Sel is null) return;
            r.S.Done = !r.S.Done;
            Save(r.S.Done ? $"다녀왔어요: {r.S.Place}" : $"다녀옴 취소: {r.S.Place}");
        }
        [RelayCommand] private void HeartStop(StopRow? r)
        {
            if (r == null) return;
            r.S.Hearts = (r.S.Hearts + 1) % 4;   // ♡ → ♥ → ♥♥ → ♥♥♥ → ♡
            Save($"여행 장소 하트: {r.S.Place}");
        }
        [RelayCommand] private void MoveStop(StopRow? r)
        {
            // 다른 날로 옮기기: 지금 위쪽 '일차'에서 고른 날로
            if (r == null || SDay == null || r.S.Day == SDay.Day) return;
            var from = r.S.Day; r.S.Day = SDay.Day;
            Save($"여행 일정 옮김: {r.S.Place}");
            ShowToast($"'{r.S.Place}'을(를) {SDay.Label}(으)로 옮겼어요", () => { r.S.Day = from; Save("여행 일정 옮김 취소"); });
        }
        [RelayCommand] private void EditStop(StopRow? r)
        {
            // 고치기: 아래 칸으로 꺼내고 지움 (다시 '추가'를 누르면 들어감)
            if (r == null || Sel is not { } t) return;
            SDay = DayChoices.FirstOrDefault(c => c.Day == r.S.Day) ?? SDay; STime = r.S.Time; SKind = r.S.Kind; SPlace = r.S.Place; SMemo = r.S.Memo; SCost = r.S.Cost > 0 ? r.S.Cost.ToString("N0") : "";
            t.Stops.Remove(r.S);
            Save($"여행 일정 고치는 중: {r.S.Place}");
            ShowToast("아래 칸에서 고친 뒤 '추가'를 누르세요", () => { t.Stops.Add(r.S); SPlace = ""; SMemo = ""; SCost = ""; STime = ""; Save("여행 일정 고치기 취소"); });
        }
        [RelayCommand] private void DeleteStop(StopRow? r)
        {
            if (r == null || Sel is not { } t) return;
            var idx = t.Stops.IndexOf(r.S);
            t.Stops.Remove(r.S);
            Save($"여행 일정 지움: {r.S.Place}");
            ShowToast($"'{r.S.Place}' 지웠어요", () => { t.Stops.Insert(Math.Min(idx, t.Stops.Count), r.S); Save("여행 일정 되살림"); });
        }

        // ═══════════════ 준비 (준비물 · 예약) ═══════════════
        [ObservableProperty] private List<CheckGroupRow> _checkGroups = new();
        [ObservableProperty] private double _checkRatio;
        [ObservableProperty] private string _checkText = "";
        [ObservableProperty] private string _cText = "";
        [ObservableProperty] private string _cGroup = "기타";
        [ObservableProperty] private string _cWho = "공동";
        public string[] CheckGroupNames => TravelLogic.CheckGroups;
        public string[] Owners3 => ModuleViewModelBase.Owners;

        [RelayCommand] private void AddCheck()
        {
            if (Sel is not { } t || CText.Trim() == "") return;
            foreach (var x in CText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                t.Checks.Add(new TripCheck { Text = x, Group = CGroup, Who = CWho });
            CText = "";
            Save("여행 준비물 추가");
        }
        [RelayCommand] private void AddPacking()
        {
            if (Sel is not { } t) return;
            var n = TravelLogic.AddPacking(t);
            if (n == 0) { ShowToast("기본 준비물은 이미 다 있어요"); return; }
            Save($"기본 준비물 {n}개 넣음");
            ShowToast($"{(t.Region == TravelLogic.Abroad ? "해외" : "국내")} 여행 기본 준비물 {n}개를 넣었어요");
        }
        [RelayCommand] private void ToggleCheck(CheckRow? r) { if (r == null) return; r.C.Done = !r.C.Done; Save(r.C.Done ? $"챙김: {r.C.Text}" : $"챙김 취소: {r.C.Text}"); }
        [RelayCommand] private void DeleteCheck(CheckRow? r)
        {
            if (r == null || Sel is not { } t) return;
            t.Checks.Remove(r.C);
            Save($"준비물 지움: {r.C.Text}");
            ShowToast($"'{r.C.Text}' 지웠어요", () => { t.Checks.Add(r.C); Save("준비물 되살림"); });
        }
        [RelayCommand] private void ResetChecks()
        {
            if (Sel is not { } t || !t.Checks.Any(c => c.Done)) return;
            var done = t.Checks.Where(c => c.Done).ToList();
            foreach (var c in done) c.Done = false;
            Save("준비물 체크 모두 풀기");
            ShowToast("체크를 모두 풀었어요 (돌아올 때 다시 챙기기)", () => { foreach (var c in done) c.Done = true; Save("체크 풀기 취소"); });
        }

        [ObservableProperty] private List<BookingRow> _bookings = new();
        [ObservableProperty] private string _bookingText = "";
        [ObservableProperty] private string _bKind = "숙소";
        [ObservableProperty] private string _bName = "";
        [ObservableProperty] private DateTime? _bDate;
        [ObservableProperty] private string _bTime = "";
        [ObservableProperty] private string _bCode = "";
        [ObservableProperty] private string _bPrice = "";
        [ObservableProperty] private DateTime? _bCancel;
        [ObservableProperty] private string _bMemo = "";
        [ObservableProperty] private string _bError = "";
        public string[] BookingKinds => TravelLogic.BookingKinds;
        public bool HasBookings => Bookings.Count > 0;

        [RelayCommand] private void AddBooking()
        {
            if (Sel is not { } t) return;
            decimal price = 0;
            if (BPrice.Trim() != "" && !decimal.TryParse(BPrice.Replace(",", "").Replace("원", "").Trim(), out price)) { BError = "금액은 숫자로 적어 주세요."; return; }
            if (BName.Trim() == "" && BCode.Trim() == "") { BError = "이름(예: 신라호텔, 대한항공 KE123)이나 예약 번호를 적어 주세요."; return; }
            t.Bookings.Add(new TripBooking
            {
                Kind = BKind, Name = BName.Trim(), Date = BDate?.Date ?? t.Start, Time = TravelLogic.NormalizeTime(BTime), Code = BCode.Trim(),
                Price = Math.Max(0, price), CancelBy = BCancel?.Date, Memo = BMemo.Trim(),
            });
            BName = ""; BTime = ""; BCode = ""; BPrice = ""; BCancel = null; BMemo = ""; BDate = null; BError = "";
            Save($"여행 예약 추가: {BKind}");
        }
        [RelayCommand] private void BookingToCost(BookingRow? r)
        {
            if (r == null || Sel is not { } t) return;
            if (TravelLogic.CostFromBooking(t, r.B) is null) { ShowToast("이미 비용에 들어 있어요"); return; }
            Save($"예약 금액을 비용에: {r.Title}");
            ShowToast($"{r.PriceText}을(를) 여행 비용에 넣었어요");
        }
        [RelayCommand] private void CopyCode(BookingRow? r)
        {
            if (r == null || r.B.Code == "") return;
            try { System.Windows.Clipboard.SetText(r.B.Code); ShowToast($"예약 번호 {r.B.Code} 복사했어요"); } catch { }
        }
        [RelayCommand] private void DeleteBooking(BookingRow? r)
        {
            if (r == null || Sel is not { } t) return;
            t.Bookings.Remove(r.B);
            Save($"여행 예약 지움: {r.Title}");
            ShowToast($"'{r.Title}' 예약을 지웠어요", () => { t.Bookings.Add(r.B); Save("여행 예약 되살림"); });
        }

        // ═══════════════ 비용 ═══════════════
        [ObservableProperty] private List<CostRow> _costRows = new();
        [ObservableProperty] private List<KindRow> _kindRows = new();
        [ObservableProperty] private List<CandRow> _candidates = new();
        [ObservableProperty] private string _candText = "";
        [ObservableProperty] private string _spentText = "";
        [ObservableProperty] private string _budgetText = "";
        [ObservableProperty] private string _budgetColor = "#3D63DD";
        [ObservableProperty] private double _budgetRatio;
        [ObservableProperty] private bool _hasBudget;
        [ObservableProperty] private string _perText = "";
        [ObservableProperty] private string _kKind = "식비";
        [ObservableProperty] private string _kName = "";
        [ObservableProperty] private string _kAmount = "";
        [ObservableProperty] private string _kError = "";
        public string[] CostKinds => TravelLogic.CostKinds;
        public bool HasCandidates => Candidates.Count > 0;
        public bool HasCosts => CostRows.Count > 0;

        [RelayCommand] private void LinkChecked()
        {
            if (Sel is not { } t) return;
            var pick = Candidates.Where(c => c.IsChecked).ToList();
            if (pick.Count == 0) { ShowToast("연결할 지출을 체크해 주세요"); return; }
            t.EntryIds.AddRange(pick.Select(c => c.E.Id));
            Save($"여행 비용 연결 {pick.Count}개");
            ShowToast($"가계부 지출 {pick.Count}개({pick.Sum(c => c.E.Amount):N0}원)를 연결했어요", () => { foreach (var c in pick) t.EntryIds.Remove(c.E.Id); Save("여행 비용 연결 취소"); });
        }
        [RelayCommand] private void CheckAllCands() { var on = !Candidates.All(c => c.IsChecked); foreach (var c in Candidates) c.IsChecked = on; }
        [RelayCommand] private void AddCost()
        {
            if (Sel is not { } t) return;
            if (!decimal.TryParse(KAmount.Replace(",", "").Replace("원", "").Trim(), out var amt) || amt <= 0) { KError = "금액을 숫자로 적어 주세요."; return; }
            t.Costs.Add(new TripCost { Kind = KKind, Name = KName.Trim(), Amount = amt, Who = DeviceSettings.Me, Date = t.Start != null && DateTime.Today >= t.Start && DateTime.Today <= (t.End ?? t.Start) ? DateTime.Today : t.Start });
            KName = ""; KAmount = ""; KError = "";
            Save($"여행 비용 추가: {KKind} {amt:N0}");
        }
        [RelayCommand] private void RemoveCost(CostRow? r)
        {
            if (r == null || Sel is not { } t) return;
            if (r.FromLedger)
            {
                t.EntryIds.Remove(r.L.Id);
                Save($"여행 비용 연결 끊음: {r.Name}");
                ShowToast($"'{r.Name}' 연결을 끊었어요 (가계부 내역은 그대로)", () => { t.EntryIds.Add(r.L.Id); Save("연결 끊기 취소"); });
                return;
            }
            var c = t.Costs.FirstOrDefault(x => x.Id == r.L.Id);
            if (c == null) return;
            t.Costs.Remove(c);
            Save($"여행 비용 지움: {r.Name}");
            ShowToast($"'{r.Name}' 비용을 지웠어요", () => { t.Costs.Add(c); Save("여행 비용 되살림"); });
        }

        // ═══════════════ 후기 ═══════════════
        [ObservableProperty] private int _rHearts;
        [ObservableProperty] private string _rBestH = "";
        [ObservableProperty] private string _rBestW = "";
        [ObservableProperty] private string _rReview = "";
        [ObservableProperty] private bool _rAgain;
        [ObservableProperty] private string _rPhoto = "";
        [ObservableProperty] private bool _reviewDirty;
        [ObservableProperty] private List<StopRow> _bestStops = new();
        public bool HasBestStops => BestStops.Count > 0;
        public List<HeartItem> HeartItems => Enumerable.Range(1, 5).Select(i => new HeartItem(i, i <= RHearts)).ToList();
        public bool PhotoExists => RPhoto != "" && Directory.Exists(RPhoto);
        partial void OnRHeartsChanged(int value) { OnPropertyChanged(nameof(HeartItems)); ReviewDirty = true; }
        partial void OnRBestHChanged(string value) => ReviewDirty = true;
        partial void OnRBestWChanged(string value) => ReviewDirty = true;
        partial void OnRReviewChanged(string value) => ReviewDirty = true;
        partial void OnRAgainChanged(bool value) => ReviewDirty = true;
        partial void OnRPhotoChanged(string value) { OnPropertyChanged(nameof(PhotoExists)); ReviewDirty = true; }

        [RelayCommand] private void SetHearts(string n) => RHearts = int.TryParse(n, out var v) ? (v == RHearts ? 0 : v) : 0;
        [RelayCommand] private void PickPhoto()
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "이 여행 사진이 있는 폴더" };
            if (dlg.ShowDialog() == true) RPhoto = dlg.FolderName;
        }
        [RelayCommand] private void OpenPhoto()
        {
            if (!PhotoExists) { ShowToast("이 PC에는 그 폴더가 없어요"); return; }
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{RPhoto}\"") { UseShellExecute = true }); } catch { }
        }
        [RelayCommand] private void SaveReview()
        {
            if (Sel is not { } t) return;
            t.Hearts = RHearts; t.BestHusband = RBestH.Trim(); t.BestWife = RBestW.Trim(); t.Review = RReview.Trim(); t.Again = RAgain; t.PhotoFolder = RPhoto.Trim();
            Save($"여행 후기: {(t.Title == "" ? t.Destination : t.Title)}");
            ShowToast("후기를 남겼어요 💌");
        }

        // ═══════════════ 우리 여행 통계 ═══════════════
        [ObservableProperty] private string _statDone = "";
        [ObservableProperty] private string _statNights = "";
        [ObservableProperty] private string _statAbroad = "";
        [ObservableProperty] private string _statSpent = "";
        [ObservableProperty] private string _statPerNight = "";
        [ObservableProperty] private string _statNext = "";
        [ObservableProperty] private string _statLongest = "";
        [ObservableProperty] private string _statLoved = "";
        [ObservableProperty] private List<PlaceRow> _places = new();
        [ObservableProperty] private List<YearRow> _years = new();
        public bool HasPlaces => Places.Count > 0;

        private void RefreshStats(TravelStats st)
        {
            StatDone = $"{st.Done}번";
            StatNights = st.Days == 0 ? "-" : $"{st.Nights}박 {st.Days}일";
            StatAbroad = st.Overseas == 0 ? "아직 없어요" : $"{st.Overseas}번 · {st.Countries}개 나라";
            StatSpent = st.Spent > 0 ? $"{st.Spent:N0}원" : "-";
            StatPerNight = st.PerNight > 0 ? $"1박에 평균 {st.PerNight:N0}원" : "비용을 연결하면 1박 평균이 나와요";
            string Name(Trip t) => $"{t.Emoji} {(t.Title == "" ? t.Destination : t.Title)}";
            StatNext = st.Next is { } n ? $"{Name(n)} · {TravelLogic.DateRange(n)} · {TravelLogic.DDay(n, DateTime.Today)}" : "다음 여행을 정해 보세요";
            StatLongest = st.Longest is { } l ? $"{Name(l)} ({TravelLogic.LengthText(l)})" : "-";
            StatLoved = st.Loved is { } v ? $"{Name(v)} {new string('♥', v.Hearts)}" : "후기에 하트를 남겨 보세요";
            var max = st.Places.Select(p => p.Trips).DefaultIfEmpty(1).Max();
            Places = st.Places.Take(10).Select(p => new PlaceRow(p.Name, $"{p.Trips}번" + (p.Nights > 0 ? $" · {p.Nights}박" : ""), (double)p.Trips / max, p.Overseas ? "🌏" : "📍")).ToList();
            Years = st.Years.Select(y => new YearRow($"{y.Year}년", $"{y.Count}번 · {y.Nights}박")).ToList();
            OnPropertyChanged(nameof(HasPlaces));
        }
    }
}
