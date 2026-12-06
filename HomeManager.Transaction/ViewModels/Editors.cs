using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>편집 창 공통: 닫기 요청</summary>
    public abstract partial class EditorBase : ObservableObject
    {
        protected LedgerStore Store => LedgerStore.Instance;
        protected LedgerData Data => Store.Data;
        public event Action<bool>? CloseRequested;
        protected void Close(bool ok) => CloseRequested?.Invoke(ok);
        [ObservableProperty] private string _error = "";
        [RelayCommand] private void Cancel() => Close(false);
        public string[] OwnerList => Owners.List;
    }

    /// <summary>콤보박스 항목: 사용자 색 뱃지 + 이름 + 부가정보</summary>
    /// <summary>Group이 있으면 선택칸에서 종류별로 묶여 보임 (ComboGrouping)</summary>
    public record Option(string Id, string Text, string Owner = "", string Sub = "", string Group = "", int GroupOrder = 0)
        : HomeManager.Core.Helpers.IGroupedItem
    {
        public bool HasOwner => Owner != "";
        public bool HasSub => Sub != "";
        /// <summary>은행·카드사 동그란 아이콘 (계좌·카드만)</summary>
        public BankIcons.Icon? Icon { get; init; }
        public bool HasIcon => Icon != null;
        public static Option Of(AccountInfo a) =>
            new Option(a.Id, BankIcons.ShortName(a), a.Owner, $"{a.Kind} · {LedgerStore.Instance.AccountBalance(a) + LedgerStore.Instance.StockValueOf(a):N0}원",
                a.Kind, Array.IndexOf(AccountKinds.List, a.Kind) is var i and >= 0 ? i : 90) { Icon = BankIcons.ForAccount(a) };
        public static Option Of(CardInfo c) =>
            new Option(c.Id, BankIcons.ShortName(c), c.Owner, c.Kind == PayMethods.Credit ? $"신용 · {c.PaymentDay}일 결제"
                : c.Kind == PayMethods.EasyPay ? (LedgerStore.Instance.CardName(c.LinkedCardId) is { Length: > 0 } via ? $"간편결제 → {via}" : "간편결제 · 바로 출금")
                : "체크 · 바로 출금",
                c.Kind == PayMethods.Credit ? "신용카드" : c.Kind == PayMethods.Check ? "체크카드" : c.Kind,
                c.Kind == PayMethods.Credit ? 100 : c.Kind == PayMethods.Check ? 101 : 102) { Icon = BankIcons.ForCard(c) };
        public static Option Of(VehicleInfo v) => new(v.Id, v.Name, v.Owner, v.Plate);
    }

    // ═════════════════════════════════════════════════════════════════
    //  내역 입력/수정
    // ═════════════════════════════════════════════════════════════════
    public partial class EntryEditorViewModel : EditorBase
    {
        /// <summary>새로 쓸 때 기본 사용자. 처음엔 설정의 '이 PC를 쓰는 사람', 이후엔 마지막으로 고른 사람</summary>
        public static string LastOwner = HomeManager.Core.Services.DeviceSettings.Me;
        private static string _lastMethod = PayMethods.Credit;
        private static string _lastCardId = "";

        private readonly LedgerEntry? _original;
        public bool IsEdit { get; }
        private string _recurringId = "";
        /// <summary>저장 직전에 실행 (같은 되돌리기 단위로 묶임)</summary>
        public Action<LedgerEntry>? BeforeSave { get; set; }
        public string? TitleOverride { get; set; }
        public string Title => TitleOverride ?? (IsEdit ? "내역 수정" : "내역 추가");
        /// <summary>창 위 안내 (영수증으로 채웠을 때 무엇을 읽었는지)</summary>
        public string Notice { get; set; } = "";
        public bool HasNotice => Notice != "";

        public string[] TypeList => EntryTypes.List;
        public string[] MethodList => PayMethods.List;
        public int[] InstallmentList { get; } = { 0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 18, 24, 36 };

        [ObservableProperty] private string _type = EntryTypes.Expense;
        [ObservableProperty] private DateTime _date = DateTime.Today;
        [ObservableProperty] private string _owner = Owners.Husband;
        [ObservableProperty] private string _amountText = "";
        [ObservableProperty] private string _description = "";
        [ObservableProperty] private string _category = "";
        [ObservableProperty] private string _method = PayMethods.Credit;
        [ObservableProperty] private string _cardId = "";
        [ObservableProperty] private string _accountId = "";
        [ObservableProperty] private string _toAccountId = "";
        [ObservableProperty] private string _toCardId = "";
        [ObservableProperty] private int _installment;
        [ObservableProperty] private bool _payImmediately;
        public bool ShowPayNow => ShowCard && Method == PayMethods.Credit;
        [ObservableProperty] private string _memo = "";

        // 분류는 최근 많이 쓴 순서 (폰·맥과 같음)
        public List<string> Categories => EntryWriter.CategoriesByUse(Data, Type);
        // 자주 쓰는 내역 (새로 쓸 때만): 누르면 내용·분류·금액·결제수단을 한 번에 채움
        public List<EntryWriter.QuickPick> QuickPicks => IsEdit ? new() : EntryWriter.QuickPicks(Data, Type, Owner, 8);
        public bool HasQuickPicks => QuickPicks.Count > 0;
        public List<Option> Cards => Data.Cards
            .Where(c => !c.IsClosed && c.Kind == Method)
            .OrderByDescending(c => c.Owner == Owner).ThenBy(c => c.Owner)
            .Select(c => Option.Of(c)).ToList();
        public List<Option> AllCreditCards => Data.Cards.Where(c => !c.IsClosed && c.Kind == PayMethods.Credit)
            .OrderByDescending(c => c.Owner == Owner)
            .Select(c => Option.Of(c)).ToList();
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts
            .Where(a => !a.IsClosed)
            .OrderByDescending(a => a.Owner == Owner).ThenBy(a => Array.IndexOf(AccountKinds.List, a.Kind))
            .Select(a => Option.Of(a))).ToList();
        public List<string> RecentDescriptions => Data.Entries.Where(e => e.Type == Type && !string.IsNullOrWhiteSpace(e.Description))
            .OrderByDescending(e => e.Date).Select(e => e.Description).Distinct().Take(80).ToList();

        public bool IsExpense     => Type == EntryTypes.Expense;
        public bool IsIncome      => Type == EntryTypes.Income;
        public bool IsTransfer    => Type == EntryTypes.Transfer;
        public bool IsCardPayment => Type == EntryTypes.CardPayment;
        public bool ShowCard      => IsExpense && PayMethods.IsCard(Method);
        public bool ShowAccount   => !ShowCard;
        public bool ShowInstallment => IsExpense && Method == PayMethods.Credit;
        public bool ShowDescription => !IsCardPayment;
        public bool NoCards => ShowCard && Cards.Count == 0;
        public bool NoCreditCards => IsCardPayment && AllCreditCards.Count == 0;
        public string AccountLabel => Type switch
        {
            EntryTypes.Income => "입금 계좌",
            EntryTypes.Transfer => "보내는 계좌",
            EntryTypes.CardPayment => "대금이 빠져나간 계좌",
            _ => Method == PayMethods.Cash ? "현금 지갑 (선택)" : "출금 계좌 (선택)"
        };

        /// <summary>결제수단별 설명 (신용 vs 체크 차이)</summary>
        public string MethodHint
        {
            get
            {
                if (IsCardPayment) return "카드대금은 '지출'로 세지 않아요. (이미 카드로 쓸 때 지출로 잡혔으니까요) 통장 잔액만 줄어듭니다.";
                if (IsTransfer) return "이체는 지출/수입 합계에 들어가지 않고 계좌 잔액만 옮깁니다.";
                if (!IsExpense) return "";
                var card = Store.FindCard(CardId);
                return Method switch
                {
                    PayMethods.Credit => "신용카드: 지금은 지출로만 잡히고, 통장에서는 결제일에 [카드대금]으로 빠져나가요." +
                                         (card != null ? $" ({card.PaymentDay}일 결제 · {LedgerStore.BillingPeriodText(card)} 이용분)" : ""),
                    PayMethods.Check  => "체크카드: 연결 통장에서 바로 빠져나가요." +
                                         (card != null && !string.IsNullOrEmpty(card.LinkedAccountId) ? $" ({Store.AccountName(card.LinkedAccountId)})" :
                                          card != null ? " ※ 이 카드에 연결 통장이 없어요. 설정 › 카드에서 지정하세요." : ""),
                    _ => ""
                };
            }
        }

        /// <summary>카드대금: 선택한 카드의 이번 청구 예상액</summary>
        public string BillHint
        {
            get
            {
                var c = Store.FindCard(ToCardId);
                if (!IsCardPayment || c == null) return "";
                var bill = CurrentBill!;
                if (bill.Usage == 0) return $"{bill.PayDate:M월 d일} 결제분({bill.From:M.d}~{bill.To:M.d}) 기록된 사용액이 없어요.";
                return $"{bill.PayDate:M월 d일} 결제 예정 {bill.Remaining:N0}원  ({bill.From:M.d}~{bill.To:M.d} 이용 {bill.Usage:N0}원" +
                       (bill.Paid > 0 ? $", 이미 낸 금액 {bill.Paid:N0}원" : "") + ")";
            }
        }
        public decimal BillAmount => CurrentBill?.Remaining ?? 0;

        /// <summary>카드대금 날짜에 가장 가까운 결제일의 청구서</summary>
        private LedgerStore.CardBill? CurrentBill
        {
            get
            {
                return IsCardPayment ? EntryWriter.BillNear(Store, ToCardId, Date) : null;
            }
        }
        public List<EntryRow> BillEntries
        {
            get
            {
                var b = CurrentBill;
                if (b == null) return new();
                return Data.Entries.Where(e => e.Type == EntryTypes.Expense && e.CardId == b.Card.Id && e.Date.Date >= b.From && e.Date.Date <= b.To)
                    .OrderByDescending(e => e.Date).Select(e => new EntryRow(e, Store)).ToList();
            }
        }
        [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowBillEntriesList))] private bool _showBillEntries;
        public bool ShowBillEntriesList => ShowBillEntries && BillEntries.Count > 0;
        public string BillEntriesSummary
        {
            get
            {
                var l = BillEntries;
                return l.Count == 0 ? "" : $"결제내역 {l.Count}건 · {l.Sum(r => r.Amount):N0}원 " + (ShowBillEntries ? "접기" : "보기");
            }
        }
        partial void OnShowBillEntriesChanged(bool value) => OnPropertyChanged(nameof(BillEntriesSummary));
        [RelayCommand] private void ShowStatement() { if (Store.FindCard(ToCardId) is { } c) Dialogs.ShowCardStatement(c); }
        partial void OnDateChanged(DateTime value) { OnPropertyChanged(nameof(BillHint)); OnPropertyChanged(nameof(BillEntries)); }

        public string AmountPreview
        {
            get
            {
                var v = Money.Parse(AmountText);
                if (v == null || v <= 0) return "";
                var s = $"{v:N0}원";
                if (ShowInstallment && Installment > 1) s += $"  (월 약 {Math.Round(v.Value / Installment, 0):N0}원 × {Installment}개월)";
                return s;
            }
        }

        public EntryEditorViewModel(LedgerEntry? entry, DateTime? date, string owner, bool isCopy = false)
        {
            if (entry != null)
            {
                _original = isCopy ? null : entry;
                IsEdit = !isCopy;
                _type = entry.Type; _date = entry.Date; _owner = entry.Owner; _amountText = entry.Amount == 0 ? "" : entry.Amount.ToString("N0");
                _description = entry.Description; _category = entry.Category; _method = entry.Method;
                _cardId = entry.CardId; _accountId = entry.AccountId; _toAccountId = entry.ToAccountId; _toCardId = entry.ToCardId;
                _installment = entry.Installment; _memo = entry.Memo;
                _recurringId = entry.RecurringId;
                _payImmediately = Store.ImmediatePaymentOf(entry.Id) != null;
                if (string.IsNullOrEmpty(_method)) _method = _lastMethod;
            }
            else
            {
                _date = date ?? DateTime.Today;
                _owner = owner == Owners.All ? LastOwner : owner;
                _method = _lastMethod;
                _category = Data.ExpenseCategories.FirstOrDefault() ?? "";
                _cardId = Cards.Any(c => c.Id == _lastCardId) ? _lastCardId : Cards.FirstOrDefault()?.Id ?? "";
            }
        }

        private void RefreshAll()
        {
            foreach (var p in new[] { nameof(Categories), nameof(Cards), nameof(Accounts), nameof(IsExpense), nameof(IsIncome),
                                      nameof(IsTransfer), nameof(IsCardPayment), nameof(ShowCard), nameof(ShowAccount), nameof(ShowInstallment), nameof(ShowPayNow),
                                      nameof(ShowDescription), nameof(AccountLabel), nameof(AmountPreview), nameof(MethodHint), nameof(BillHint), nameof(BillEntries), nameof(BillEntriesSummary), nameof(ShowBillEntriesList),
                                      nameof(NoCards), nameof(NoCreditCards), nameof(RecentDescriptions), nameof(AllCreditCards),
                                      nameof(QuickPicks), nameof(HasQuickPicks) })
                OnPropertyChanged(p);
        }

        [RelayCommand] private void ApplyQuick(EntryWriter.QuickPick? q)
        {
            if (q == null) return;
            Description = q.Description;   // 예전 내역으로 분류·결제수단이 먼저 맞춰지고
            Category = q.Category; AmountText = q.Amount.ToString("N0");
            if (IsExpense && !string.IsNullOrEmpty(q.Method))
            {
                Method = q.Method;
                if (Cards.Any(c => c.Id == q.CardId)) CardId = q.CardId;
            }
            if (!string.IsNullOrEmpty(q.AccountId)) AccountId = q.AccountId;
            if (IsTransfer && !string.IsNullOrEmpty(q.ToAccountId)) ToAccountId = q.ToAccountId;
        }

        partial void OnTypeChanged(string value)
        {
            RefreshAll();
            if (!Categories.Contains(Category)) Category = Categories.FirstOrDefault() ?? "";
            if (value == EntryTypes.CardPayment && string.IsNullOrEmpty(ToCardId))
                ToCardId = AllCreditCards.FirstOrDefault()?.Id ?? "";
        }
        partial void OnMethodChanged(string value)
        {
            RefreshAll();
            if (ShowCard && !Cards.Any(c => c.Id == CardId)) CardId = Cards.FirstOrDefault()?.Id ?? "";
        }
        partial void OnCardIdChanged(string value) => OnPropertyChanged(nameof(MethodHint));
        partial void OnOwnerChanged(string value) => RefreshAll();
        partial void OnAmountTextChanged(string value) => OnPropertyChanged(nameof(AmountPreview));
        partial void OnInstallmentChanged(int value) => OnPropertyChanged(nameof(AmountPreview));
        partial void OnToCardIdChanged(string value)
        {
            // 카드대금이면 결제 계좌 자동 선택
            var c = Store.FindCard(value);
            if (c != null && !string.IsNullOrEmpty(c.LinkedAccountId)) AccountId = c.LinkedAccountId;
            if (c != null && !IsEdit && IsCardPayment) Owner = c.Owner;
            OnPropertyChanged(nameof(BillHint)); OnPropertyChanged(nameof(BillEntries)); OnPropertyChanged(nameof(BillEntriesSummary)); OnPropertyChanged(nameof(ShowBillEntriesList));
        }
        partial void OnDescriptionChanged(string value)
        {
            if (IsEdit || string.IsNullOrWhiteSpace(value)) return;
            // 예전에 같은 내용으로 쓴 적이 있으면 분류/결제수단을 똑같이 맞춰줌
            var prev = Data.Entries.Where(e => e.Type == Type && e.Description == value).OrderByDescending(e => e.Date).FirstOrDefault();
            if (prev == null) return;
            Category = prev.Category;
            if (Type == EntryTypes.Expense)
            {
                Method = prev.Method;
                if (!string.IsNullOrEmpty(prev.CardId)) CardId = prev.CardId;
            }
            if (!string.IsNullOrEmpty(prev.AccountId)) AccountId = prev.AccountId;
        }

        [RelayCommand] private void UseBillAmount() { if (BillAmount > 0) AmountText = BillAmount.ToString("N0"); }
        [RelayCommand] private void AddAmount(string? s)
        {
            if (s == "C") { AmountText = ""; return; }
            var cur = Money.Parse(AmountText) ?? 0;
            if (decimal.TryParse(s, out var add)) AmountText = (cur + add).ToString("N0");
        }
        [RelayCommand] private void SetDate(string? s)
        {
            Date = s switch { "어제" => DateTime.Today.AddDays(-1), "그제" => DateTime.Today.AddDays(-2), _ => DateTime.Today };
        }

        [RelayCommand] private void Save() { if (Apply()) Close(true); }
        [RelayCommand] private void SaveAndNew()
        {
            if (!Apply()) return;
            AmountText = ""; Description = ""; Memo = ""; Installment = 0; Error = "";
            OnPropertyChanged(nameof(QuickPicks)); OnPropertyChanged(nameof(HasQuickPicks));
            Error = "✔ 저장했어요. 계속 입력하세요. (잘못 넣었으면 '되돌리기')";
        }
        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            EntryWriter.Delete(Store, _original);
            Store.Save($"삭제: {(_original.Description == "" ? _original.Category : _original.Description)} {_original.Amount:N0}원");
            Close(true);
        }

        private bool Apply()
        {
            // 저장 규칙은 폰 앱과 같은 EntryWriter (HomeManager.Shared)
            var input = new EntryInput
            {
                Type = Type, Date = Date, Owner = Owner, Amount = Money.Parse(AmountText) ?? 0,
                Category = Category ?? "", Description = Description ?? "", Memo = Memo ?? "",
                Method = Method, CardId = CardId, AccountId = AccountId, ToAccountId = ToAccountId, ToCardId = ToCardId,
                Installment = Installment, PayImmediately = PayImmediately, RecurringId = _recurringId
            };
            if (EntryWriter.Validate(input) is { } err) { Error = err; return false; }
            bool isNew = _original == null;
            var e = EntryWriter.Apply(Store, _original, input, BeforeSave);
            BeforeSave = null; _recurringId = "";   // '저장 후 계속 입력'의 다음 내역에는 적용 안 함

            LastOwner = Owner;
            if (IsExpense) { _lastMethod = Method; if (ShowCard) _lastCardId = CardId; }
            Store.Save($"{(isNew ? "추가" : "수정")}: {(e.Description == "" ? e.Category : e.Description)} {e.Amount:N0}원");
            if (Store.LastError != null) { Error = Store.LastError; return false; }
            return true;
        }
    }


    // ═════════════════════════════════════════════════════════════════
    //  계좌(자산) 등록/수정
    // ═════════════════════════════════════════════════════════════════
    public partial class AccountEditorViewModel : EditorBase
    {
        private readonly AccountInfo? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "계좌·자산 수정" : "계좌·자산 추가";
        public string[] KindList => AccountKinds.AssetList;
        public string[] BankList => Kind == AccountKinds.Point ? Defaults.Points : Defaults.Banks;   // 포인트는 네이버포인트 등

        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _kind = AccountKinds.Checking;
        [ObservableProperty] private string _bank = "";
        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _number = "";
        [ObservableProperty] private string _balanceText = "";
        [ObservableProperty] private DateTime _openingDate = DateTime.Today;
        [ObservableProperty] private string _rateText = "";
        [ObservableProperty] private DateTime? _startDate;
        [ObservableProperty] private DateTime? _maturityDate;
        [ObservableProperty] private string _monthlyText = "";
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private bool _isClosed;
        [ObservableProperty] private bool _excludeFromTotal;

        public bool HasMaturity => AccountKinds.HasMaturity(Kind);
        public bool IsSavings => Kind == AccountKinds.Savings;
        public bool ShowRate => HasMaturity || Kind == AccountKinds.Checking || Kind == AccountKinds.Pension;
        public string BalanceLabel => IsSavings ? "현재까지 납입한 금액" : Kind == AccountKinds.Deposit ? "예치 금액(원금)" : "현재 잔액";
        public string CurrentBalanceText => _original == null ? "" : $"기록 반영 현재 잔액: {Store.AccountBalance(_original):N0}원";
        partial void OnKindChanged(string value)
        {
            OnPropertyChanged(nameof(HasMaturity)); OnPropertyChanged(nameof(IsSavings));
            OnPropertyChanged(nameof(ShowRate)); OnPropertyChanged(nameof(BalanceLabel)); OnPropertyChanged(nameof(BankList));
            if (value == AccountKinds.Cash && string.IsNullOrEmpty(Bank)) Bank = "현금";
        }

        [RelayCommand] private void SetTerm(string? months)
        {
            var s = StartDate ?? DateTime.Today;
            StartDate = s;
            if (int.TryParse(months, out var m)) MaturityDate = s.AddMonths(m);
        }

        public AccountEditorViewModel(AccountInfo? a, string owner)
        {
            _original = a;
            _owner = owner == Owners.All ? Owners.Joint : owner;
            if (a == null) return;
            _owner = a.Owner; _kind = a.Kind; _bank = a.Bank; _name = a.Name; _number = a.Number;
            _balanceText = a.OpeningBalance.ToString("N0"); _openingDate = a.OpeningDate;
            _rateText = a.InterestRate == 0 ? "" : a.InterestRate.ToString("0.###");
            _startDate = a.StartDate; _maturityDate = a.MaturityDate; _monthlyText = Money.Format(a.MonthlyDeposit);
            _memo = a.Memo; _isClosed = a.IsClosed; _excludeFromTotal = a.ExcludeFromTotal;
        }

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrWhiteSpace(Bank) && string.IsNullOrWhiteSpace(Name)) { Error = "은행 또는 이름을 입력해 주세요."; return; }
            var a = _original ?? new AccountInfo();
            a.Owner = Owner; a.Kind = Kind; a.Bank = Bank.Trim(); a.Name = Name.Trim(); a.Number = Number.Trim();
            a.OpeningBalance = Money.Parse(BalanceText) ?? 0; a.OpeningDate = OpeningDate.Date;
            a.InterestRate = decimal.TryParse(RateText?.Replace("%", ""), out var r) ? r : 0;
            a.StartDate = HasMaturity ? StartDate : null; a.MaturityDate = HasMaturity ? MaturityDate : null;
            a.MonthlyDeposit = IsSavings ? Money.Parse(MonthlyText) ?? 0 : 0;
            a.Memo = Memo.Trim(); a.IsClosed = IsClosed; a.ExcludeFromTotal = ExcludeFromTotal;
            if (_original == null) Data.Accounts.Add(a);
            Store.Save($"계좌 {(IsEdit ? "수정" : "추가")}: {a.Display}");
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            var used = Data.Entries.Count(e => e.AccountId == _original.Id || e.ToAccountId == _original.Id);
            var msg = used > 0
                ? $"이 계좌를 쓴 내역이 {used}건 있습니다.\n삭제하면 그 내역들에서 계좌 정보가 빠집니다. (내역 자체는 남음)\n\n삭제 대신 '해지됨'으로 표시하는 걸 추천해요. 그래도 삭제할까요?"
                : "이 계좌를 삭제할까요?";
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Data.Accounts.Remove(_original);
            Store.Save($"계좌 삭제: {_original.Display}");
            Close(true);
        }
    }

    // ═════════════════════════════════════════════════════════════════
    //  카드 등록/수정
    // ═════════════════════════════════════════════════════════════════
    public partial class CardEditorViewModel : EditorBase
    {
        private readonly CardInfo? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "카드 수정" : "카드 추가";
        public string[] KindList { get; } = PayMethods.CardKinds;
        public string[] IssuerList => IsEasy ? Defaults.EasyPays : Defaults.CardIssuers;
        /// <summary>간편결제에 연결할 신용카드 (고르면 그 카드 청구서에 들어감)</summary>
        public List<Option> CreditCards => new[] { new Option("", "(연결 안 함 — 통장에서 바로 출금)") }.Concat(Data.Cards
            .Where(x => !x.IsClosed && x.Kind == PayMethods.Credit && x.Id != _original?.Id).Select(x => Option.Of(x))).ToList();
        [ObservableProperty] private string _linkedCardId = "";
        public int[] DayList { get; } = Enumerable.Range(1, 31).ToArray();
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts
            .Where(a => !a.IsClosed && a.Kind is AccountKinds.Checking or AccountKinds.Etc)
            .OrderByDescending(a => a.Owner == Owner)
            .Select(a => Option.Of(a))).ToList();

        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _kind = PayMethods.Credit;
        [ObservableProperty] private string _issuer = "";
        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _last4 = "";
        [ObservableProperty] private string _linkedAccountId = "";
        [ObservableProperty] private int _paymentDay = 14;
        [ObservableProperty] private int _cycleStartDay = 1;
        public int[] CycleDayList { get; } = Enumerable.Range(1, 28).ToArray();
        public string CycleText => CycleStartDay <= 1 ? "전월 1일 ~ 전월 말일 사용분을 결제" : $"전전월 {CycleStartDay}일 ~ 전월 {CycleStartDay - 1}일 사용분을 결제";
        partial void OnCycleStartDayChanged(int value) => OnPropertyChanged(nameof(CycleText));
        [ObservableProperty] private string _targetText = "";
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private bool _isClosed;

        public bool IsCredit => Kind == PayMethods.Credit;
        public bool IsEasy => Kind == PayMethods.EasyPay;
        public bool IsNotEasy => !IsEasy;
        public string IssuerLabel => IsEasy ? "간편결제 서비스" : "카드사";
        public string AccountLabel => IsCredit ? "결제 계좌 (카드값 빠지는 통장)" : IsEasy ? "출금 통장 (신용카드에 연결하지 않을 때 여기서 바로 빠짐)" : "연결 계좌 (쓰면 여기서 바로 빠짐)";
        partial void OnKindChanged(string value)
        {
            foreach (var p in new[] { nameof(IsCredit), nameof(IsEasy), nameof(IsNotEasy), nameof(AccountLabel), nameof(IssuerList), nameof(IssuerLabel) }) OnPropertyChanged(p);
        }
        partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(Accounts));

        public CardEditorViewModel(CardInfo? c, string owner)
        {
            _original = c;
            _owner = owner == Owners.All ? Owners.Husband : owner;
            if (c == null) return;
            _owner = c.Owner; _kind = c.Kind; _issuer = c.Issuer; _name = c.Name; _last4 = c.Last4;
            _linkedAccountId = c.LinkedAccountId; _linkedCardId = c.LinkedCardId; _paymentDay = c.PaymentDay > 0 ? c.PaymentDay : 14; _cycleStartDay = Math.Max(1, c.CycleStartDay); _targetText = Money.Format(c.MonthlyTarget);
            _memo = c.Memo; _isClosed = c.IsClosed;
        }

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrWhiteSpace(Issuer) && string.IsNullOrWhiteSpace(Name)) { Error = IsEasy ? "간편결제 이름을 입력해 주세요 (예: 네이버페이)." : "카드사 또는 카드 이름을 입력해 주세요."; return; }
            var c = _original ?? new CardInfo();
            c.LinkedCardId = IsEasy ? LinkedCardId ?? "" : "";
            c.Owner = Owner; c.Kind = Kind; c.Issuer = Issuer.Trim(); c.Name = Name.Trim(); c.Last4 = Last4.Trim();
            c.LinkedAccountId = LinkedAccountId ?? ""; c.PaymentDay = IsCredit ? PaymentDay : 0; c.CycleStartDay = IsCredit ? CycleStartDay : 0;   // 체크카드·간편결제는 결제일 없음 c.MonthlyTarget = Money.Parse(TargetText) ?? 0;
            c.Memo = Memo.Trim(); c.IsClosed = IsClosed;
            if (_original == null) Data.Cards.Add(c);
            Store.Save($"카드 {(IsEdit ? "수정" : "추가")}: {c.Display}");
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            var used = Data.Entries.Count(e => e.CardId == _original.Id);
            var msg = used > 0
                ? $"이 카드로 쓴 내역이 {used}건 있습니다.\n삭제하면 통계에서 카드 이름이 사라집니다. 삭제 대신 '해지됨' 표시를 추천해요.\n그래도 삭제할까요?"
                : "이 카드를 삭제할까요?";
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Data.Cards.Remove(_original);
            Store.Save($"카드 삭제: {_original.Display}");
            Close(true);
        }
    }

    // ═════════════════════════════════════════════════════════════════
    //  고정지출(정기 항목) 등록/수정
    // ═════════════════════════════════════════════════════════════════
    public partial class RecurringEditorViewModel : EditorBase
    {
        private readonly RecurringItem? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "고정 항목 수정" : "고정 항목 추가 (매달 나가는 돈 등)";
        public string[] TypeList => EntryTypes.List;
        public string[] MethodList => PayMethods.List;
        public string[] CycleList => Cycles.List;
        public int[] IntervalList { get; } = { 1, 2, 3, 4, 6, 12 };

        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _type = EntryTypes.Expense;
        [ObservableProperty] private string _amountText = "";
        [ObservableProperty] private string _category = "";
        [ObservableProperty] private string _method = PayMethods.Auto;
        [ObservableProperty] private string _cardId = "";
        [ObservableProperty] private string _accountId = "";
        [ObservableProperty] private string _toAccountId = "";
        [ObservableProperty] private string _cycle = Cycles.Monthly;
        [ObservableProperty] private int _interval = 1;
        [ObservableProperty] private DateTime _startDate = DateTime.Today;
        [ObservableProperty] private DateTime? _endDate;
        [ObservableProperty] private bool _autoRecord = true;
        [ObservableProperty] private bool _backfill;
        [ObservableProperty] private bool _isActive = true;
        [ObservableProperty] private string _memo = "";

        public List<string> Categories => Type switch
        {
            EntryTypes.Income => Data.IncomeCategories,
            EntryTypes.Transfer => new() { "저축", "카드대금", "생활비 이체", "용돈", "대출상환", "투자", "기타" },
            _ => Data.ExpenseCategories
        };
        public List<Option> Cards => Data.Cards.Where(c => !c.IsClosed && c.Kind == Method)
            .Select(c => Option.Of(c)).ToList();
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts.Where(a => !a.IsClosed)
            .OrderByDescending(a => a.Owner == Owner)
            .Select(a => Option.Of(a))).ToList();
        public bool IsExpense => Type == EntryTypes.Expense;
        public bool IsTransfer => Type == EntryTypes.Transfer;
        public bool ShowCard => IsExpense && PayMethods.IsCard(Method);
        public bool ShowAccount => !ShowCard;
        public string AccountLabel => Type == EntryTypes.Income ? "입금 계좌" : Type == EntryTypes.Transfer ? "보내는 계좌" : "출금 계좌";
        public string ProcessedText => _original?.LastRecorded is { } d ? $"{d:yyyy.MM.dd} 회차까지 기록/건너뛰기 처리됨" : "아직 처리된 회차 없음";
        [RelayCommand] private void Resync()
        {
            if (_original == null) return;
            Store.ResyncRecurring(_original);
            OnPropertyChanged(nameof(ProcessedText));
            Error = "✔ 앞으로의 회차 중 내역이 없는 것은 다시 '예정'으로 돌려놨어요.";
        }
        public bool ShowBackfill => !IsEdit && StartDate.Date < DateTime.Today;
        public string Preview
        {
            get
            {
                var tmp = new RecurringItem { Cycle = Cycle, Interval = Interval, StartDate = StartDate, EndDate = EndDate };
                var next = tmp.Occurrences(DateTime.Today, DateTime.Today.AddYears(3)).Take(3).ToList();
                return $"{tmp.CycleText}" + (next.Count > 0 ? $"  ·  다음: {string.Join(", ", next.Select(d => d.ToString("yy.MM.dd")))}" : "  ·  남은 회차 없음");
            }
        }

        private void RefreshAll()
        {
            foreach (var p in new[] { nameof(Categories), nameof(Cards), nameof(Accounts), nameof(IsExpense), nameof(IsTransfer),
                                      nameof(ShowCard), nameof(ShowAccount), nameof(AccountLabel), nameof(ShowBackfill), nameof(Preview) })
                OnPropertyChanged(p);
        }
        partial void OnTypeChanged(string value) { RefreshAll(); if (!Categories.Contains(Category)) Category = Categories.FirstOrDefault() ?? ""; }
        partial void OnMethodChanged(string value) { RefreshAll(); if (ShowCard && !Cards.Any(c => c.Id == CardId)) CardId = Cards.FirstOrDefault()?.Id ?? ""; }
        partial void OnOwnerChanged(string value) => RefreshAll();
        partial void OnCycleChanged(string value) => RefreshAll();
        partial void OnIntervalChanged(int value) => RefreshAll();
        partial void OnStartDateChanged(DateTime value) => RefreshAll();
        partial void OnEndDateChanged(DateTime? value) => RefreshAll();

        public RecurringEditorViewModel(RecurringItem? r, string owner)
        {
            _original = r;
            _owner = owner == Owners.All ? Owners.Joint : owner;
            _category = Data.ExpenseCategories.Contains("주거/관리비") ? "주거/관리비" : Data.ExpenseCategories.FirstOrDefault() ?? "";
            if (r == null) return;
            _name = r.Name; _owner = r.Owner; _type = r.Type; _amountText = r.Amount.ToString("N0"); _category = r.Category;
            _method = r.Method; _cardId = r.CardId; _accountId = r.AccountId; _toAccountId = r.ToAccountId;
            _cycle = r.Cycle; _interval = r.Interval; _startDate = r.StartDate; _endDate = r.EndDate;
            _autoRecord = r.AutoRecord; _isActive = r.IsActive; _memo = r.Memo;
        }

        [RelayCommand] private void Save()
        {
            var amt = Money.Parse(AmountText);
            if (string.IsNullOrWhiteSpace(Name)) { Error = "이름을 입력해 주세요 (예: 관리비, 넷플릭스)."; return; }
            if (amt == null || amt <= 0) { Error = "금액을 입력해 주세요."; return; }
            if (IsTransfer && (string.IsNullOrEmpty(AccountId) || string.IsNullOrEmpty(ToAccountId))) { Error = "보내는/받는 계좌를 선택해 주세요."; return; }

            var r = _original ?? new RecurringItem();
            bool scheduleChanged = _original != null && (r.StartDate.Date != StartDate.Date || r.Cycle != Cycle || r.Interval != Interval);
            r.Name = Name.Trim(); r.Owner = Owner; r.Type = Type; r.Amount = amt.Value; r.Category = Category ?? "";
            r.Method = IsExpense ? Method : ""; r.CardId = ShowCard ? CardId : "";
            r.AccountId = ShowCard ? (Method == PayMethods.Check ? Store.FindCard(CardId)?.LinkedAccountId ?? "" : "") : AccountId;
            r.ToAccountId = IsTransfer ? ToAccountId : "";
            r.Cycle = Cycle; r.Interval = Interval; r.StartDate = StartDate.Date; r.EndDate = EndDate?.Date;
            r.AutoRecord = AutoRecord; r.IsActive = IsActive; r.Memo = Memo.Trim();
            // 처리 상태 규칙은 폰 앱과 같은 RecurringRules (HomeManager.Shared)
            RecurringRules.BeforeSave(r, _original == null, scheduleChanged, Backfill);
            if (_original == null) Data.Recurrings.Add(r);
            Store.Save($"고정 항목 {(IsEdit ? "수정" : "추가")}: {r.Name}");
            Store.ProcessRecurrings();
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            if (MessageBox.Show("이 고정 항목을 삭제할까요?\n(이미 기록된 내역은 그대로 남습니다)", "삭제 확인",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Data.Recurrings.Remove(_original);
            Store.Save($"고정 항목 삭제: {_original.Name}");
            Close(true);
        }
    }
}
