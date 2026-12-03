using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>카드 청구서: 결제월별 이용 내역 / 낸 대금 / 남은 금액</summary>
    public partial class CardStatementViewModel : EditorBase
    {
        public CardInfo Card { get; }
        public bool IsCredit => Card.Kind == PayMethods.Credit;
        public string Title => $"{Card.Display} 청구서";
        /// <summary>카드 탭 안에 들어가 있으면 true (닫기 버튼 숨김)</summary>
        public bool IsEmbedded { get; set; }

        [ObservableProperty] private DateTime _payMonth;
        [ObservableProperty] private List<EntryRow> _usages = new();
        [ObservableProperty] private List<EntryRow> _payments = new();
        [ObservableProperty] private decimal _usage;
        [ObservableProperty] private decimal _paid;
        [ObservableProperty] private string _periodText = "";
        [ObservableProperty] private string _headline = "";

        public decimal Remaining => Math.Max(0, Usage - Paid);
        public string StatusText => !IsCredit ? $"{Card.Kind}는 청구서·결제일이 없어요 ({Store.CardFlowText(Card)}). 아래는 이 달 사용 내역입니다."
            : Usage == 0 ? "이 기간 사용 내역이 없어요."
            : Remaining == 0 ? "✔ 다 냈어요"
            : PayDate < DateTime.Today ? $"⚠ 결제일이 지났는데 {Remaining:N0}원이 아직 기록되지 않았어요"
            : $"{(PayDate - DateTime.Today).Days}일 뒤 결제 예정";
        public DateTime PayDate => LedgerStore.PayDate(Card, PayMonth);

        public CardStatementViewModel(CardInfo card)
        {
            Card = card;
            var today = DateTime.Today;
            var start = IsCredit ? Store.NextBill(card).PayDate : today;
            _payMonth = new DateTime(start.Year, start.Month, 1);
            Store.Changed += OnStoreChanged;
            Load();
        }

        private void OnStoreChanged(object? s, EventArgs e) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(Load);
        public void Detach() => Store.Changed -= OnStoreChanged;

        partial void OnPayMonthChanged(DateTime value) => Load();

        private void Load()
        {
            DateTime from, to;
            if (IsCredit)
            {
                var bill = Store.BillFor(Card, PayMonth);
                from = bill.From; to = bill.To;
                Usage = bill.Usage; Paid = bill.Paid;
                PeriodText = $"이용기간 {from:yyyy.MM.dd} ~ {to:yyyy.MM.dd}  ·  결제일 {bill.PayDate:yyyy.MM.dd (ddd)}";
                Headline = $"{PayMonth:yyyy년 M월} 결제분";
                Payments = Data.Entries.Where(e => e.Type == EntryTypes.CardPayment && e.ToCardId == Card.Id
                                                && (e.ForBill == PayMonth.ToString("yyyy-MM")
                                                    || (!string.IsNullOrEmpty(e.PaidForEntryId) && Data.Entries.Any(u => u.Id == e.PaidForEntryId && u.Date.Date >= from && u.Date.Date <= to))
                                                    || (string.IsNullOrEmpty(e.ForBill) && string.IsNullOrEmpty(e.PaidForEntryId) && e.Date.Date >= bill.PayDate.AddDays(-28) && e.Date.Date <= bill.PayDate.AddDays(7))))
                               .OrderBy(e => e.Date).Select(e => new EntryRow(e, Store)).ToList();
            }
            else
            {
                from = PayMonth; to = PayMonth.AddMonths(1).AddDays(-1);
                Usage = Store.CardUsage(Card.Id, from, to); Paid = Usage;
                PeriodText = $"{from:yyyy.MM.dd} ~ {to:yyyy.MM.dd}  ·  {Store.CardFlowText(Card)}";
                Headline = $"{PayMonth:yyyy년 M월} 사용";
                Payments = new();
            }
            Usages = Data.Entries.Where(e => (IsCredit ? Store.ChargesCard(e, Card.Id) : e.Type == EntryTypes.Expense && e.CardId == Card.Id) && e.Date.Date >= from.Date && e.Date.Date <= to.Date)
                                 .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt)
                                 .Select(e => new EntryRow(e, Store)).ToList();
            OnPropertyChanged(nameof(Remaining)); OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(PayDate));
        }

        [RelayCommand] private void PrevMonth() => PayMonth = PayMonth.AddMonths(-1);
        [RelayCommand] private void NextMonth() => PayMonth = PayMonth.AddMonths(1);

        /// <summary>이 카드로 쓴 내역 추가 (이용기간 안의 날짜로)</summary>
        [RelayCommand] private void AddUsage()
        {
            var bill = IsCredit ? Store.BillFor(Card, PayMonth) : null;
            var date = DateTime.Today;
            if (bill != null && (date < bill.From || date > bill.To)) date = bill.To;
            var e = new LedgerEntry
            {
                Type = EntryTypes.Expense, Date = date, Owner = Card.Owner, Method = Card.Kind, CardId = Card.Id,
                AccountId = Card.Kind == PayMethods.Check ? Card.LinkedAccountId : "",
                Category = Data.ExpenseCategories.FirstOrDefault() ?? ""
            };
            Dialogs.EditEntry(e, null, Card.Owner, isCopy: true);
        }

        [RelayCommand] private void Pay()
        {
            var date = PayDate <= DateTime.Today ? PayDate : DateTime.Today;
            Dialogs.EditEntry(Store.NewCardPayment(Card, date, Remaining), null, Card.Owner, isCopy: true);
        }

        /// <summary>즉시결제: 이 청구서의 남은 금액을 지금 바로 갚음</summary>
        [RelayCommand] private void PayNow()
        {
            if (!IsCredit || Remaining <= 0) { System.Windows.MessageBox.Show("갚을 금액이 없어요.", "즉시결제"); return; }
            var acc = string.IsNullOrEmpty(Card.LinkedAccountId) ? "(결제 계좌 미지정)" : Store.AccountName(Card.LinkedAccountId);
            if (System.Windows.MessageBox.Show($"{Card.Display} {Headline} 남은 {Remaining:N0}원을\n오늘 {acc}에서 바로 갚은 것으로 기록할까요?\n(잘못 눌렀으면 되돌리기로 취소할 수 있어요)",
                    "즉시결제", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes) return;
            var p = Store.NewCardPayment(Card, DateTime.Today, Remaining);
            p.ForBill = PayMonth.ToString("yyyy-MM");
            p.Description = $"{Card.Display} 즉시결제 ({PayMonth:M}월 결제분)";
            Data.Entries.Add(p);
            Store.Save($"즉시결제: {Card.Display} {p.Amount:N0}원");
        }

        [RelayCommand] private void Edit(EntryRow? row) { if (row != null) Dialogs.EditEntry(row.Entry, null, row.Owner); }
        [RelayCommand] private void EditCard() => Dialogs.EditCard(Card, Card.Owner);
        [RelayCommand] private void Done() => Close(true);
    }
}
