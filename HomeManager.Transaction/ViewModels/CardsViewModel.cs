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

            var keep = rows.FirstOrDefault(r => r.Card.Id == _selectedId) ?? rows.FirstOrDefault();
            if (keep == null) { Statement?.Detach(); Statement = null; _selected = null; OnPropertyChanged(nameof(Selected)); return; }
            if (Statement == null || Statement.Card.Id != keep.Card.Id) Selected = keep;
            else { _selected = keep; OnPropertyChanged(nameof(Selected)); }
        }
    }
}
