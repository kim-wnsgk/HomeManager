using HomeManager.Helpers;
using HomeManager.Infrastructure.Alarm;
using HomeManager.Services;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace HomeManager.ViewModels
{
    public class TransactionViewModel : BaseViewModel
    {
        private readonly MainViewModel _main;

        public ObservableCollection<TransactionItem> Transactions { get; } = new();

        public decimal TotalExpense => Transactions.Where(t => t.IsExpense).Sum(t => t.Amount);
        public decimal TotalIncome  => Transactions.Where(t => !t.IsExpense).Sum(t => t.Amount);
        public decimal Remaining    => MonthlyBudget - TotalExpense;

        private decimal _monthlyBudget = 500_000m;
        public decimal MonthlyBudget
        {
            get => _monthlyBudget;
            set { Set(ref _monthlyBudget, value); RefreshSummary(); Save(); }
        }

        public double BudgetBarWidth
        {
            get
            {
                if (MonthlyBudget <= 0) return 0;
                return Math.Min((double)(TotalExpense / MonthlyBudget), 1.0) * 200;
            }
        }

        public Brush BudgetBarColor
        {
            get
            {
                if (MonthlyBudget <= 0) return Brushes.LightGray;
                var r = TotalExpense / MonthlyBudget;
                return r >= 1.0m ? Brushes.Crimson
                     : r >= 0.8m ? Brushes.Orange
                     : new SolidColorBrush(Color.FromRgb(0x4F, 0x6F, 0xA0));
            }
        }

        public string BudgetRatioText
        {
            get
            {
                if (MonthlyBudget <= 0) return "";
                return $"예산 {TotalExpense / MonthlyBudget * 100:F0}% 사용";
            }
        }

        private string _description = "";
        public string Description { get => _description; set => Set(ref _description, value); }

        private string _amountText = "";
        public string AmountText { get => _amountText; set => Set(ref _amountText, value); }

        public List<string> Categories { get; } =
            new() { "식비", "교통", "쇼핑", "문화", "의료", "저축", "기타" };

        private string _selectedCategory = "식비";
        public string SelectedCategory { get => _selectedCategory; set => Set(ref _selectedCategory, value); }

        public List<string> TypeOptions { get; } = new() { "지출", "수입" };

        private string _selectedType = "지출";
        public string SelectedType { get => _selectedType; set => Set(ref _selectedType, value); }

        public RelayCommand AddCommand { get; }

        public TransactionViewModel(MainViewModel main)
        {
            _main = main;

            // ★ 시작 시 JSON에서 불러오기
            var data = DataService.LoadTransactions();
            _monthlyBudget = data.MonthlyBudget;
            foreach (var dto in data.Items)
                Transactions.Add(new TransactionItem
                {
                    Description = dto.Description,
                    Amount      = dto.Amount,
                    Category    = dto.Category,
                    IsExpense   = dto.IsExpense,
                    Date        = dto.Date
                });

            AddCommand = new RelayCommand(Add,
                () => !string.IsNullOrWhiteSpace(Description) &&
                      decimal.TryParse(AmountText, out var v) && v > 0);
        }

        private void Add()
        {
            if (!decimal.TryParse(AmountText, out var amount)) return;

            Transactions.Insert(0, new TransactionItem
            {
                Description = Description,
                Amount      = amount,
                Category    = SelectedCategory,
                IsExpense   = SelectedType == "지출",
                Date        = DateTime.Now
            });

            _main.Logger.Info($"거래: [{SelectedCategory}] {Description} {amount:N0}원 ({SelectedType})");
            RefreshSummary();
            CheckBudget();
            Save(); // ★ 추가 후 즉시 저장

            Description = "";
            AmountText  = "";
        }

        private void Save() => DataService.SaveTransactions(Transactions, MonthlyBudget);

        private void RefreshSummary()
        {
            OnPropertyChanged(nameof(TotalExpense));
            OnPropertyChanged(nameof(TotalIncome));
            OnPropertyChanged(nameof(Remaining));
            OnPropertyChanged(nameof(BudgetBarWidth));
            OnPropertyChanged(nameof(BudgetBarColor));
            OnPropertyChanged(nameof(BudgetRatioText));
        }

        private void CheckBudget()
        {
            if (MonthlyBudget <= 0) return;
            var ratio = TotalExpense / MonthlyBudget;
            if (ratio >= 1.0m)
                EventAggregator.Instance.Publish(new BudgetExceededEvent(MonthlyBudget, TotalExpense));
            else if (ratio >= 0.8m)
                _main.AlarmMgr.Set(AlarmLevel.Warning, $"예산 {ratio:P0} 사용. 남은 금액 {Remaining:N0}원");
        }
    }

    public class TransactionItem
    {
        public string   Description { get; set; } = "";
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public bool     IsExpense   { get; set; }
        public DateTime Date        { get; set; }

        public string TypeLabel  => IsExpense ? "지출" : "수입";
        public string DateText   => Date.ToString("MM/dd HH:mm");
        public string AmountText => IsExpense ? $"-{Amount:N0}원" : $"+{Amount:N0}원";
        public Brush  AmountColor => IsExpense ? Brushes.Crimson : Brushes.SeaGreen;
    }
}
