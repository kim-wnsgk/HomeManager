using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Infrastructure.Alarm;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace HomeManager.Transaction.ViewModels
{
    public partial class TransactionViewModel : ObservableObject
    {
        private readonly AlarmManager _alarmMgr;
        private readonly AppLogger    _logger;

        public ObservableCollection<TransactionItem> Transactions { get; } = new();

        public decimal TotalExpense  => Transactions.Where(t => t.IsExpense).Sum(t => t.Amount);
        public decimal TotalIncome   => Transactions.Where(t => !t.IsExpense).Sum(t => t.Amount);
        public decimal Remaining     => MonthlyBudget - TotalExpense;
        public double  BudgetBarWidth => MonthlyBudget <= 0 ? 0 : Math.Min((double)(TotalExpense / MonthlyBudget), 1.0) * 200;
        public string  BudgetRatioText => MonthlyBudget <= 0 ? "" : $"예산 {TotalExpense / MonthlyBudget * 100:F0}% 사용";
        public Brush   BudgetBarColor
        {
            get
            {
                if (MonthlyBudget <= 0) return Brushes.LightGray;
                var r = TotalExpense / MonthlyBudget;
                return r >= 1.0m ? Brushes.Crimson : r >= 0.8m ? Brushes.Orange
                     : new SolidColorBrush(Color.FromRgb(0x4F, 0x6F, 0xA0));
            }
        }

        [ObservableProperty] private decimal _monthlyBudget   = 500_000m;
        [ObservableProperty] private string  _description     = "";
        [ObservableProperty] private string  _amountText      = "";
        [ObservableProperty] private string  _selectedCategory = "식비";
        [ObservableProperty] private string  _selectedType     = "지출";

        partial void OnMonthlyBudgetChanged(decimal v) { RefreshSummary(); Save(); }
        partial void OnDescriptionChanged(string v)    => AddCommand.NotifyCanExecuteChanged();
        partial void OnAmountTextChanged(string v)     => AddCommand.NotifyCanExecuteChanged();

        public List<string> Categories  { get; } = new() { "식비", "교통", "쇼핑", "문화", "의료", "저축", "기타" };
        public List<string> TypeOptions { get; } = new() { "지출", "수입" };

        public TransactionViewModel(AlarmManager alarmMgr, AppLogger logger)
        {
            _alarmMgr = alarmMgr;
            _logger   = logger;

            var data = DataService.Load<TransactionData>(DataService.TransactionFile);
            _monthlyBudget = data.MonthlyBudget;
            foreach (var dto in data.Items)
                Transactions.Add(new TransactionItem
                {
                    Description = dto.Description, Amount = dto.Amount,
                    Category = dto.Category, IsExpense = dto.IsExpense, Date = dto.Date
                });
        }

        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void Add()
        {
            if (!decimal.TryParse(AmountText, out var amount)) return;
            Transactions.Insert(0, new TransactionItem
            {
                Description = Description, Amount = amount,
                Category = SelectedCategory, IsExpense = SelectedType == "지출", Date = DateTime.Now
            });
            _logger.Info($"거래: [{SelectedCategory}] {Description} {amount:N0}원");
            RefreshSummary(); CheckBudget(); Save();
            Description = ""; AmountText = "";
        }

        private bool CanAdd() =>
            !string.IsNullOrWhiteSpace(Description) &&
            decimal.TryParse(AmountText, out var v) && v > 0;

        private void Save() => DataService.Save(DataService.TransactionFile,
            new TransactionData
            {
                MonthlyBudget = MonthlyBudget,
                Items = Transactions.Select(t => new TransactionDto
                {
                    Description = t.Description, Amount = t.Amount,
                    Category = t.Category, IsExpense = t.IsExpense, Date = t.Date
                }).ToList()
            });

        private void RefreshSummary()
        {
            OnPropertyChanged(nameof(TotalExpense)); OnPropertyChanged(nameof(TotalIncome));
            OnPropertyChanged(nameof(Remaining));    OnPropertyChanged(nameof(BudgetBarWidth));
            OnPropertyChanged(nameof(BudgetBarColor)); OnPropertyChanged(nameof(BudgetRatioText));
        }

        private void CheckBudget()
        {
            if (MonthlyBudget <= 0) return;
            var r = TotalExpense / MonthlyBudget;
            if (r >= 1.0m) EventAggregator.Instance.Publish(new BudgetExceededEvent(MonthlyBudget, TotalExpense));
            else if (r >= 0.8m) _alarmMgr.Set(AlarmLevel.Warning, $"예산 {r:P0} 사용. 남은 금액 {Remaining:N0}원");
        }
    }

    public class TransactionItem
    {
        public string   Description { get; set; } = "";
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public bool     IsExpense   { get; set; }
        public DateTime Date        { get; set; }
        public string   TypeLabel   => IsExpense ? "지출" : "수입";
        public string   DateText    => Date.ToString("MM/dd HH:mm");
        public string   AmountText  => IsExpense ? $"-{Amount:N0}원" : $"+{Amount:N0}원";
        public Brush    AmountColor => IsExpense ? Brushes.Crimson : Brushes.SeaGreen;
    }
}
