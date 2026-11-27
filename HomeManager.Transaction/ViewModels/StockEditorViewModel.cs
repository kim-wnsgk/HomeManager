using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Windows.Threading;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>보유 주식 추가/수정: 종목 검색 → 수량·평균 매수가</summary>
    public partial class StockEditorViewModel : EditorBase
    {
        private readonly StockHolding? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "보유 주식 수정" : "보유 주식 추가";

        [ObservableProperty] private string _search = "";
        [ObservableProperty] private List<StockQuoteService.SearchItem> _results = new();
        [ObservableProperty] private StockQuoteService.SearchItem? _picked;
        [ObservableProperty] private bool _searching;
        [ObservableProperty] private string _searchMessage = "";

        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _code = "";
        [ObservableProperty] private string _reutersCode = "";
        [ObservableProperty] private string _nation = "KOR";
        [ObservableProperty] private string _market = "";
        [ObservableProperty] private string _currency = "KRW";
        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _quantityText = "";
        [ObservableProperty] private string _avgPriceText = "";
        [ObservableProperty] private string _accountId = "";
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private decimal _price;
        [ObservableProperty] private decimal _changePct;
        [ObservableProperty] private string _priceInfo = "";

        public bool HasStock => !string.IsNullOrEmpty(ReutersCode);
        public string CurrencyUnit => Currency == "KRW" ? "원" : Currency == "USD" ? "달러($)" : Currency;
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts
            .Where(a => !a.IsClosed).OrderByDescending(a => a.Kind == AccountKinds.Invest).ThenByDescending(a => a.Owner == Owner)
            .Select(Option.Of)).ToList();
        public string Preview
        {
            get
            {
                var q = Money.Parse(QuantityText) ?? 0;
                if (q <= 0 || Price <= 0) return "";
                var fx = Currency == "USD" ? Data.UsdKrw : 1;
                var value = q * Price * (fx > 0 ? fx : 1);
                var s = $"지금 평가금액 약 {value:N0}원";
                var avg = Money.Parse(AvgPriceText) ?? 0;
                if (avg > 0)
                {
                    var pl = (Price - avg) * q * (fx > 0 ? fx : 1);
                    s += $"  ·  손익 {(pl >= 0 ? "+" : "")}{pl:N0}원 ({(Price - avg) / avg * 100:+0.00;-0.00}%)";
                }
                return s;
            }
        }

        private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(400) };

        public StockEditorViewModel(StockHolding? s, string owner)
        {
            _original = s;
            _owner = owner == Owners.All ? Owners.Husband : owner;
            _debounce.Tick += async (_, _) => { _debounce.Stop(); await DoSearch(); };
            if (s == null) return;
            _name = s.Name; _code = s.Code; _reutersCode = s.ReutersCode; _nation = s.Nation; _market = s.Market; _currency = s.Currency;
            _owner = s.Owner; _quantityText = s.Quantity.ToString("0.####"); _avgPriceText = s.AvgPrice == 0 ? "" : s.AvgPrice.ToString(s.Currency == "KRW" ? "N0" : "0.##");
            _accountId = s.AccountId; _memo = s.Memo; _price = s.LastPrice; _changePct = s.ChangePct;
            _priceInfo = s.LastPrice > 0 ? PriceLine(s.LastPrice, s.ChangePct, s.MarketStatus) : "";
            _ = LoadQuote();
        }

        partial void OnSearchChanged(string value)
        {
            _debounce.Stop();
            if (!string.IsNullOrWhiteSpace(value)) _debounce.Start(); else Results = new();
        }
        partial void OnQuantityTextChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnAvgPriceTextChanged(string value) => OnPropertyChanged(nameof(Preview));
        partial void OnPriceChanged(decimal value) => OnPropertyChanged(nameof(Preview));
        partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(Accounts));
        partial void OnCurrencyChanged(string value) => OnPropertyChanged(nameof(CurrencyUnit));
        partial void OnReutersCodeChanged(string value) => OnPropertyChanged(nameof(HasStock));

        [RelayCommand]
        private async Task DoSearch()
        {
            var q = Search.Trim();
            if (q == "") return;
            Searching = true; SearchMessage = "찾는 중...";
            Results = await StockQuoteService.SearchAsync(q);
            Searching = false;
            SearchMessage = Results.Count == 0 ? "검색 결과가 없어요. 종목명이나 코드(예: 005930, AAPL)를 확인해 주세요. (인터넷 연결 필요)" : "";
        }

        partial void OnPickedChanged(StockQuoteService.SearchItem? value)
        {
            if (value == null) return;
            Name = value.Name; Code = value.Code; ReutersCode = value.ReutersCode; Nation = value.Nation; Market = value.Market;
            Currency = value.Nation == "KOR" ? "KRW" : "USD";
            Results = new(); Search = "";
            _ = LoadQuote();
        }

        private string PriceLine(decimal price, decimal pct, string status)
        {
            var p = Currency == "KRW" ? $"{price:N0}원" : Currency == "USD" ? $"${price:N2}" : $"{price:N2} {Currency}";
            return $"현재가 {p}  {pct:+0.00;-0.00;0.00}%" + (string.IsNullOrEmpty(status) ? "" : $"  ({status})");
        }

        private async Task LoadQuote()
        {
            if (string.IsNullOrEmpty(ReutersCode)) return;
            PriceInfo = "시세 받는 중...";
            if (Nation != "KOR" && Data.UsdKrw <= 0 && await StockQuoteService.UsdKrwAsync() is decimal fx) Data.UsdKrw = fx;
            var q = await StockQuoteService.GetQuoteAsync(ReutersCode, Nation);
            if (q == null) { PriceInfo = "시세를 받지 못했어요 (인터넷 연결 확인). 저장은 할 수 있어요."; return; }
            Price = q.Price; ChangePct = q.ChangePct;
            if (!string.IsNullOrEmpty(q.Currency)) Currency = q.Currency;
            if (string.IsNullOrEmpty(Name)) Name = q.Name;
            PriceInfo = PriceLine(q.Price, q.ChangePct, q.Status) + (Currency == "USD" && Data.UsdKrw > 0 ? $"  · 환율 {Data.UsdKrw:N1}원" : "");
        }

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrEmpty(ReutersCode)) { Error = "종목을 검색해서 골라주세요."; return; }
            var qty = Money.Parse(QuantityText) ?? 0;
            if (qty <= 0) { Error = "보유 수량을 넣어주세요."; return; }
            var s = _original ?? new StockHolding();
            s.Name = Name.Trim(); s.Code = Code; s.ReutersCode = ReutersCode; s.Nation = Nation; s.Market = Market; s.Currency = Currency;
            s.Owner = Owner; s.Quantity = qty; s.AvgPrice = Money.Parse(AvgPriceText) ?? 0; s.AccountId = AccountId ?? ""; s.Memo = Memo.Trim();
            if (Price > 0) { s.LastPrice = Price; s.ChangePct = ChangePct; s.PriceTime = DateTime.Now; }
            if (_original == null) Data.Stocks.Add(s);
            Store.Save($"주식 {(IsEdit ? "수정" : "추가")}: {s.Name} {qty:0.####}주");
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            Data.Stocks.Remove(_original);
            Store.Save($"주식 삭제: {_original.Name}");
            Close(true);
        }
    }
}
