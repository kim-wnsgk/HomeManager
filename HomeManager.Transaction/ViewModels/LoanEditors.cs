using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    // ═════════════════════════════════════════════════════════════════
    //  대출 등록/수정  (계좌 목록에 '대출' 종류로 저장, 잔액은 마이너스)
    // ═════════════════════════════════════════════════════════════════
    public partial class LoanEditorViewModel : EditorBase
    {
        private readonly AccountInfo? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "대출 수정" : "대출 추가";
        public string[] LoanTypeList => LoanTypes.List;
        public string[] RepayMethodList => RepayMethods.List;
        public string[] BankList => Defaults.Banks;
        public List<Option> RepayAccounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts
            .Where(a => !a.IsClosed && !LedgerStore.IsLoan(a))
            .OrderByDescending(a => a.Owner == Owner).ThenBy(a => Array.IndexOf(AccountKinds.List, a.Kind))
            .Select(Option.Of)).ToList();

        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _loanType = "신용대출";
        [ObservableProperty] private string _bank = "";
        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _number = "";
        [ObservableProperty] private string _loanAmountText = "";
        [ObservableProperty] private string _balanceText = "";
        [ObservableProperty] private DateTime _openingDate = DateTime.Today;
        [ObservableProperty] private string _rateText = "";
        [ObservableProperty] private DateTime? _startDate = DateTime.Today;
        [ObservableProperty] private DateTime? _maturityDate;
        [ObservableProperty] private string _repayMethod = RepayMethods.Annuity;
        [ObservableProperty] private string _paymentDayText = "";
        [ObservableProperty] private string _repayAccountId = "";
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private bool _isClosed;
        [ObservableProperty] private bool _excludeFromTotal;

        public string RepayHint => RepayMethods.Hint(RepayMethod);
        public string LoanAmountLabel => LoanType == "마이너스통장" ? "한도 금액" : "처음 빌린 금액";
        public string CurrentBalanceText => _original == null ? "" : $"기록 반영 현재 잔액: {Store.LoanRemaining(_original):N0}원";

        /// <summary>입력한 값으로 계산한 다음 달 납입 예상</summary>
        public string Preview
        {
            get
            {
                var a = Build(new AccountInfo { Id = _original?.Id ?? "__preview__" });
                if (Store.LoanRemaining(a) <= 0) return "";
                if (a.InterestRate <= 0) return "금리를 넣으면 매달 낼 이자를 계산해 드려요.";
                if (a.RepayMethod is RepayMethods.Annuity or RepayMethods.Principal && a.MaturityDate == null)
                    return "만기일을 넣으면 매달 낼 원금도 계산해 드려요.";
                var today = DateTime.Today;
                var pd = a.PaymentDay > 0 ? LedgerStore.LoanPayDate(a, new DateTime(today.Year, today.Month, 1)) : today;
                if (pd < today) pd = LedgerStore.LoanPayDate(a, new DateTime(today.Year, today.Month, 1).AddMonths(1));
                var (p, i) = Store.LoanPaymentEstimate(a, pd);
                var left = LedgerStore.LoanPaymentsLeft(a, pd);
                var future = Store.LoanFutureInterest(a);
                return $"예상 월 납입 {p + i:N0}원 (원금 {p:N0} + 이자 {i:N0})" +
                       (left > 0 ? $"\n남은 납입 {left}회" : "") + (future > 0 ? $" · 만기까지 낼 이자 약 {future:N0}원" : "");
            }
        }

        partial void OnRepayMethodChanged(string value) { OnPropertyChanged(nameof(RepayHint)); OnPropertyChanged(nameof(Preview)); }
        partial void OnBalanceTextChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnRateTextChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnMaturityDateChanged(DateTime? value) => OnPropertyChanged(nameof(Preview));
        partial void OnPaymentDayTextChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnOpeningDateChanged(DateTime value) => OnPropertyChanged(nameof(Preview));
        partial void OnLoanTypeChanged(string value)
        {
            OnPropertyChanged(nameof(LoanAmountLabel));
            if (value == "마이너스통장" && !IsEdit) RepayMethod = RepayMethods.Free;
            else if (value == "전세자금" && !IsEdit) RepayMethod = RepayMethods.Bullet;
        }
        private string _lastAutoBalance = "";
        partial void OnLoanAmountTextChanged(string value)
        {
            // 새로 등록할 때 잔액을 아직 안 적었으면 빌린 금액과 같게
            if (!IsEdit && LoanType != "마이너스통장" && (string.IsNullOrWhiteSpace(BalanceText) || BalanceText == _lastAutoBalance)) { BalanceText = value; _lastAutoBalance = value; }
            OnPropertyChanged(nameof(Preview));
        }

        [RelayCommand] private void SetTerm(string? years)
        {
            var s = StartDate ?? DateTime.Today;
            StartDate = s;
            if (int.TryParse(years, out var y)) MaturityDate = s.AddYears(y);
        }

        public LoanEditorViewModel(AccountInfo? a, string owner)
        {
            _original = a;
            _owner = owner == Owners.All ? Owners.Joint : owner;
            if (a == null) return;
            _owner = a.Owner; _loanType = string.IsNullOrEmpty(a.LoanType) ? "기타" : a.LoanType;
            _bank = a.Bank; _name = a.Name; _number = a.Number;
            _loanAmountText = Money.Format(a.LoanAmount);
            _balanceText = Math.Abs(a.OpeningBalance).ToString("N0"); _openingDate = a.OpeningDate;
            _rateText = a.InterestRate == 0 ? "" : a.InterestRate.ToString("0.###");
            _startDate = a.StartDate; _maturityDate = a.MaturityDate;
            _repayMethod = string.IsNullOrEmpty(a.RepayMethod) ? RepayMethods.Annuity : a.RepayMethod;
            _paymentDayText = a.PaymentDay > 0 ? a.PaymentDay.ToString() : "";
            _repayAccountId = a.RepayAccountId; _memo = a.Memo; _isClosed = a.IsClosed; _excludeFromTotal = a.ExcludeFromTotal;
        }

        private AccountInfo Build(AccountInfo a)
        {
            var bal = Math.Abs(Money.Parse(BalanceText) ?? 0);
            a.Owner = Owner; a.Kind = AccountKinds.Loan; a.LoanType = LoanType ?? ""; a.Bank = (Bank ?? "").Trim(); a.Name = Name.Trim(); a.Number = Number.Trim();
            a.OpeningBalance = -bal; a.OpeningDate = OpeningDate.Date;
            a.LoanAmount = Math.Abs(Money.Parse(LoanAmountText) ?? 0);
            if (a.LoanAmount == 0) a.LoanAmount = bal;
            a.InterestRate = decimal.TryParse(RateText?.Replace("%", "").Trim(), out var r) ? r : 0;
            a.StartDate = StartDate?.Date; a.MaturityDate = MaturityDate?.Date;
            a.RepayMethod = RepayMethod; a.PaymentDay = int.TryParse(PaymentDayText?.Replace("일", "").Trim(), out var d) ? Math.Clamp(d, 0, 31) : 0;
            a.RepayAccountId = RepayAccountId ?? ""; a.Memo = Memo.Trim(); a.IsClosed = IsClosed; a.ExcludeFromTotal = ExcludeFromTotal;
            a.MonthlyDeposit = 0;
            return a;
        }

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrWhiteSpace(Bank) && string.IsNullOrWhiteSpace(Name)) { Error = "은행 또는 대출 이름을 입력해 주세요."; return; }
            if (Money.Parse(BalanceText) is null && Money.Parse(LoanAmountText) is null) { Error = "남은 대출 잔액을 입력해 주세요."; return; }
            if (!string.IsNullOrWhiteSpace(PaymentDayText) && !int.TryParse(PaymentDayText.Replace("일", "").Trim(), out _)) { Error = "납입일은 숫자(1~31)로 입력해 주세요."; return; }
            if (StartDate.HasValue && MaturityDate.HasValue && MaturityDate <= StartDate) { Error = "만기일이 시작일보다 뒤여야 해요."; return; }
            var a = Build(_original ?? new AccountInfo());
            if (_original == null) Data.Accounts.Add(a);
            Store.Save($"대출 {(IsEdit ? "수정" : "추가")}: {a.Display}");
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            var used = Data.Entries.Count(e => e.AccountId == _original.Id || e.ToAccountId == _original.Id || e.LoanId == _original.Id);
            var msg = used > 0
                ? $"이 대출과 연결된 내역이 {used}건 있습니다.\n삭제하면 그 내역들에서 대출 정보가 빠집니다. (내역 자체는 남음)\n\n다 갚았다면 삭제 대신 '상환 완료'로 표시하는 걸 추천해요. 그래도 삭제할까요?"
                : "이 대출을 삭제할까요?";
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Data.Accounts.Remove(_original);
            Store.Save($"대출 삭제: {_original.Display}");
            Close(true);
        }
    }

    // ═════════════════════════════════════════════════════════════════
    //  대출 납입 기록 (원금 → 이체, 이자 → 지출)
    // ═════════════════════════════════════════════════════════════════
    public partial class LoanPaymentViewModel : EditorBase
    {
        private readonly AccountInfo _loan;
        private readonly DateTime _forMonth;
        public string Title => $"대출 납입: {_loan.Display}";
        public string SubTitle => $"{_forMonth:yyyy년 M월}분 · 남은 잔액 {Store.LoanRemaining(_loan):N0}원 · {(_loan.InterestRate > 0 ? $"연 {_loan.InterestRate:0.###}%" : "금리 미입력")}";
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts
            .Where(a => !a.IsClosed && !LedgerStore.IsLoan(a))
            .OrderByDescending(a => a.Id == _loan.RepayAccountId).ThenByDescending(a => a.Owner == _loan.Owner)
            .Select(Option.Of)).ToList();

        [ObservableProperty] private DateTime _date;
        [ObservableProperty] private string _principalText = "";
        [ObservableProperty] private string _interestText = "";
        [ObservableProperty] private string _accountId;

        public string TotalText => $"합계 {(Money.Parse(PrincipalText) ?? 0) + (Money.Parse(InterestText) ?? 0):N0}원";
        public string AfterText
        {
            get
            {
                var left = Store.LoanRemaining(_loan) - (Money.Parse(PrincipalText) ?? 0);
                return left <= 0 ? "이번 납입으로 다 갚아요! 🎉" : $"납입 후 남는 잔액 {left:N0}원";
            }
        }
        partial void OnPrincipalTextChanged(string value) { OnPropertyChanged(nameof(TotalText)); OnPropertyChanged(nameof(AfterText)); }
        partial void OnInterestTextChanged(string value) => OnPropertyChanged(nameof(TotalText));

        public LoanPaymentViewModel(AccountInfo loan, DateTime? payDate)
        {
            _loan = loan;
            var today = DateTime.Today;
            var d = payDate ?? (loan.PaymentDay > 0 ? LedgerStore.LoanPayDate(loan, new DateTime(today.Year, today.Month, 1)) : today);
            _forMonth = new DateTime(d.Year, d.Month, 1);
            _date = d <= today ? d : today;   // 미리 내는 경우 오늘 날짜
            var (p, i) = Store.LoanPaymentEstimate(loan, d);
            _principalText = Money.Format(p);
            _interestText = Money.Format(i);
            _accountId = loan.RepayAccountId;
        }

        [RelayCommand] private void FullRepay()
        {
            PrincipalText = Store.LoanRemaining(_loan).ToString("N0");
        }

        [RelayCommand] private void Save()
        {
            var p = Money.Parse(PrincipalText) ?? 0; var i = Money.Parse(InterestText) ?? 0;
            if (p < 0 || i < 0 || p + i <= 0) { Error = "원금이나 이자 금액을 입력해 주세요."; return; }
            if (string.IsNullOrEmpty(AccountId)) { Error = "돈이 빠져나간 통장을 골라 주세요."; return; }
            Store.RecordLoanPayment(_loan, Date, p, i, AccountId, _forMonth);
            Close(true);
        }
    }
}
