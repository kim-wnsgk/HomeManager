using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>통계 탭 위쪽 전환: 지출 통계 / 공과금 추이 / 연말정산 (폰·맥 통계와 같음)</summary>
    public partial class StatsViewModel
    {
        public const string SecSpend = "지출 통계";
        public const string SecUtility = "관리비·공과금";
        public const string SecTax = "연말정산";
        public const string SecReview = "올해 결산";
        [ObservableProperty] private string _section = SecSpend;
        public bool IsSpend => Section == SecSpend;
        public bool IsUtility => Section == SecUtility;
        public bool IsTax => Section == SecTax;
        public bool IsReview => Section == SecReview;
        /// <summary>기간 표시줄은 지출 통계·공과금에서만</summary>
        public bool ShowPeriod => IsSpend || IsUtility;
        [RelayCommand] private void SetSection(string s) => Section = s;
        partial void OnSectionChanged(string value)
        {
            OnPropertyChanged(nameof(IsSpend)); OnPropertyChanged(nameof(IsUtility)); OnPropertyChanged(nameof(IsTax));
            OnPropertyChanged(nameof(IsReview)); OnPropertyChanged(nameof(ShowPeriod));
            Refresh();
        }

        // ── 관리비·공과금 (기간 표시줄의 끝 달 기준) ──
        [ObservableProperty] private UtilityTrend.Report? _utility;
        public List<UtilityTrend.MonthTotal> UtilityMonths => Utility?.Totals ?? new();
        public List<UtilityTrend.Row> UtilityRows => Utility?.Rows ?? new();
        public List<string> UtilityAlerts => Utility?.Alerts ?? new();
        public string UtilityTitle => Utility == null ? "" : $"{Utility.Month:yyyy년 M월} 관리비·공과금";

        [RelayCommand]
        private void DrillUtility(UtilityTrend.Row? r)
        {
            if (r == null || Utility == null) return;
            var list = UtilityTrend.EntriesOf(Store, r.Kind, Utility.Month, Owner);
            if (list.Count == 0) return;
            if (list.Count == 1) { Dialogs.EditEntry(list[0], null, list[0].Owner); return; }
            var h = Root.History;
            h.ShowMonth(Utility.Month);
            h.Search = ""; h.TypeFilter = EntryTypes.Expense;
            h.CategoryFilter = list.All(e => e.Category == list[0].Category) ? list[0].Category : "전체";
            Root.Tab = "History";
        }

        // ── 연말정산 ──
        public int[] TaxYears => new[] { DateTime.Today.Year, DateTime.Today.Year - 1, DateTime.Today.Year - 2 };
        [ObservableProperty] private int _taxYear = DateTime.Today.Month <= 2 ? DateTime.Today.Year - 1 : DateTime.Today.Year;
        partial void OnTaxYearChanged(int value) => Refresh();
        [ObservableProperty] private YearEndTax.Result? _tax;
        [ObservableProperty] private string _husbandSalary = "";
        [ObservableProperty] private string _wifeSalary = "";
        public List<YearEndTax.Person> TaxPeople => Tax?.People ?? new();
        public List<string> TaxTips => Tax?.Tips ?? new();
        public string TaxTotalText => Tax == null ? "" : $"{Tax.Year}년 예상 카드 소득공제 합계 {Tax.TotalDeduction:N0}원";

        [RelayCommand]
        private void SaveSalary()
        {
            static decimal P(string s) => decimal.TryParse(new string((s ?? "").Where(char.IsDigit).ToArray()), out var v) ? v : 0;
            YearEndTax.SetSalary(Data, TaxYear, Owners.Husband, P(HusbandSalary));
            YearEndTax.SetSalary(Data, TaxYear, Owners.Wife, P(WifeSalary));
            Store.Save($"{TaxYear}년 총급여");
            Refresh();
        }

        // ── 올해 결산 ──
        public int[] ReviewYears => new[] { DateTime.Today.Year, DateTime.Today.Year - 1, DateTime.Today.Year - 2 };
        [ObservableProperty] private int _reviewYear = DateTime.Today.Month <= 1 ? DateTime.Today.Year - 1 : DateTime.Today.Year;
        partial void OnReviewYearChanged(int value) => Refresh();
        [ObservableProperty] private YearReview.Result? _review;
        [RelayCommand] private void EditBiggest() { if (Review?.Biggest is { } e) Dialogs.EditEntry(e, null, e.Owner); }
        [RelayCommand]
        private void DrillReviewCategory(YearReview.Item? i)
        {
            if (i == null || Review == null) return;
            var h = Root.History;
            h.Period = Periods.Custom; h.From = Review.From; h.To = Review.To;
            h.Search = ""; h.TypeFilter = EntryTypes.Expense; h.CategoryFilter = i.Name;
            Root.Tab = "History";
        }

        private void RefreshExtras()
        {
            if (IsUtility)
            {
                var m = new DateTime(To.Year, To.Month, 1);
                if (m > DateTime.Today) m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                Utility = UtilityTrend.Compute(Store, m, Owner);
                OnPropertyChanged(nameof(UtilityMonths)); OnPropertyChanged(nameof(UtilityRows));
                OnPropertyChanged(nameof(UtilityAlerts)); OnPropertyChanged(nameof(UtilityTitle));
            }
            if (IsReview) Review = YearReview.Compute(Store, ReviewYear, Owner);
            if (IsTax)
            {
                Tax = YearEndTax.Compute(Store, TaxYear);
                HusbandSalary = YearEndTax.FindSalary(Data, TaxYear, Owners.Husband) is { } h ? $"{h.Amount:N0}" : "";
                WifeSalary = YearEndTax.FindSalary(Data, TaxYear, Owners.Wife) is { } w ? $"{w.Amount:N0}" : "";
                OnPropertyChanged(nameof(TaxPeople)); OnPropertyChanged(nameof(TaxTips)); OnPropertyChanged(nameof(TaxTotalText));
            }
        }
    }
}
