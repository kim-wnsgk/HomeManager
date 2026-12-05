using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>카드 탭: 왼쪽 카드 목록, 오른쪽 선택한 카드의 청구서(결제내역)</summary>
    public partial class CardsViewModel : LedgerPageBase
    {
        public CardsViewModel(LedgerViewModel root) : base(root) { }

        [ObservableProperty] private List<CardRow> _creditCards = new();
        [ObservableProperty] private List<CardRow> _checkCards = new();
        [ObservableProperty] private CardRow? _selected;
        [ObservableProperty] private CardStatementViewModel? _statement;
        [ObservableProperty] private decimal _nextBillTotal;
        [ObservableProperty] private decimal _creditThisMonth;
        [ObservableProperty] private decimal _checkThisMonth;
        private string? _selectedId;

        // 한눈에 보기 (카드가 많을 때: 사람별 표 + 결제일별 대금). 켜둔 상태는 프로그램이 켜져 있는 동안 기억
        private static bool _overviewMode;
        [ObservableProperty] private bool _overview = _overviewMode;
        [ObservableProperty] private List<CardOverview.OwnerGroup> _ownerGroups = new();
        [ObservableProperty] private List<CardOverview.PayDay> _payDays = new();
        [ObservableProperty] private string _countText = "";
        public bool IsStatementMode => !Overview;
        partial void OnOverviewChanged(bool value) { _overviewMode = value; OnPropertyChanged(nameof(IsStatementMode)); }
        [RelayCommand] private void SetOverview(string? on) => Overview = on == "True";
        [RelayCommand]
        private void OpenCard(CardOverview.Line? l)
        {
            if (l == null) return;
            _selectedId = l.Card.Id;
            Overview = false;
            Refresh();
        }

        public bool HasCards => CreditCards.Count + CheckCards.Count > 0;

        partial void OnSelectedChanged(CardRow? value)
        {
            if (value == null) return;
            _selectedId = value.Card.Id;
            Statement?.Detach();
            Statement = new CardStatementViewModel(value.Card) { IsEmbedded = true };
            foreach (var r in CreditCards.Concat(CheckCards)) r.IsSelected = r.Card.Id == value.Card.Id;
            CreditCards = CreditCards.ToList(); CheckCards = CheckCards.ToList();
        }

        [RelayCommand] private void Select(CardRow? r) { if (r != null) Selected = r; }
        [RelayCommand] private void AddCard() => Dialogs.EditCard(null, Root.DefaultOwner);
        [RelayCommand] private void ReorderCard(HomeManager.Core.Helpers.DragReorderArgs? a) =>
            Reorder(Data.Cards, (a?.Item as CardRow)?.Card, (a?.Target as CardRow)?.Card, "카드");

        public override void Refresh()
        {
            var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var rows = Data.Cards.Where(c => !c.IsClosed && LedgerStore.OwnerMatch(c.Owner, Owner))
                .Select(c => new CardRow(c, Store, Store.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)),
                                         Store.CardUsage(c.Id, m.AddMonths(-1), m.AddDays(-1)))).ToList();
            foreach (var r in rows) r.IsSelected = r.Card.Id == _selectedId;
            CreditCards = rows.Where(r => r.Card.Kind == PayMethods.Credit).ToList();
            CheckCards = rows.Where(r => r.Card.Kind != PayMethods.Credit).ToList();
            NextBillTotal = CreditCards.Sum(c => c.NextBill?.Remaining ?? 0);
            CreditThisMonth = CreditCards.Sum(c => c.ThisMonth);
            CheckThisMonth = CheckCards.Sum(c => c.ThisMonth);
            OnPropertyChanged(nameof(HasCards));

            var lines = CardOverview.Lines(Store, Owner);
            OwnerGroups = CardOverview.ByOwner(lines);
            PayDays = CardOverview.PayDays(lines);
            CountText = rows.Count == 0 ? "" : $"신용카드 {CreditCards.Count}장 · 체크카드·간편결제 {CheckCards.Count}장";

            var keep = rows.FirstOrDefault(r => r.Card.Id == _selectedId) ?? rows.FirstOrDefault();
            if (keep == null) { Statement?.Detach(); Statement = null; _selected = null; OnPropertyChanged(nameof(Selected)); return; }
            if (Statement == null || Statement.Card.Id != keep.Card.Id) Selected = keep;
            else { _selected = keep; OnPropertyChanged(nameof(Selected)); }
        }
    }
}
