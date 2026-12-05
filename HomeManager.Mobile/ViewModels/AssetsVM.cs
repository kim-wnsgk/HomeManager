using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.ViewModels;

public partial class AssetsVM : PageVM
{
	[ObservableProperty] private decimal _total;
	[ObservableProperty] private string _ownerTotals = "";
	[ObservableProperty] private string _cashChange = "";
	[ObservableProperty] private List<AccountGroupLine> _groups = new();
	[ObservableProperty] private List<CardLine> _cards = new();
	/// <summary>카드가 많을 때 한눈에: 사람별 묶음 + 다가오는 결제일별 대금 (PC·맥 카드 탭 '한눈에 보기'와 같은 계산)</summary>
	[ObservableProperty] private List<CardGroupLine> _cardGroups = new();
	[ObservableProperty] private List<PayDayLine> _payDays = new();
	[ObservableProperty] private string _cardSummary = "";
	public bool HasPayDays => PayDays.Count > 0;
	partial void OnPayDaysChanged(List<PayDayLine> value) => OnPropertyChanged(nameof(HasPayDays));
	[ObservableProperty] private List<StockGroupLine> _stockGroups = new();
	[ObservableProperty] private string _stockSummary = "";
	[ObservableProperty] private string _quoteText = "";
	[ObservableProperty] private bool _quoting;
	private static DateTime _lastQuote;

	public bool HasCards => Cards.Count > 0;
	public bool HasStocks => StockGroups.Count > 0;

	[RelayCommand] private Task RefreshQuotes() => QuotesAsync(true);
	[RelayCommand]
	private Task Manage(string key) => HomeManager.Mobile.Services.Nav.Push(key switch
	{
		"cards" => CardsPage.Create(), "stocks" => StocksPage.Create(), _ => AccountsPage.Create()
	});
	/// <summary>계좌 누름 → 통장 내역 (그 화면에서 계좌 수정도 가능 · PC·맥의 "내역"과 같음)</summary>
	[RelayCommand] private Task EditAccount(AccountLine? a) => a == null ? Task.CompletedTask : HomeManager.Mobile.Services.Nav.Push(AccountStatementPage.Create(a.A));
	/// <summary>길게 눌러 끌어서 순서 바꾸기 (계좌·카드 관리 화면과 같은 순서)</summary>
	[RelayCommand] private void MoveAccount(ReorderPair p) { if (p.Dragged is AccountLine a && p.Target is AccountLine b) ReorderUI.MoveAndSave(Data.Accounts, a.A, b.A, "계좌"); }
	[RelayCommand] private void MoveCard(ReorderPair p) { if (p.Dragged is CardLine a && p.Target is CardLine b) ReorderUI.MoveAndSave(Data.Cards, a.Card, b.Card, "카드"); }
	[RelayCommand] private Task EditCard(CardLine? c) => c == null ? Task.CompletedTask : HomeManager.Mobile.Services.Nav.Push(CardEditPage.Create(c.Card));

	[RelayCommand]
	private async Task PayBill(CardLine? c)
	{
		if (c?.Bill == null) return;
		var date = c.Bill.PayDate <= DateTime.Today ? c.Bill.PayDate : DateTime.Today;
		await EntryPage.OpenAsync(new EntryEditorVM(Store.NewCardPayment(c.Card, date, c.Bill.Remaining), null, c.Card.Owner, isCopy: true));
	}

	/// <summary>주식 시세 받기 (화면 열 때 1분 넘었으면 자동)</summary>
	public async Task QuotesAsync(bool manual)
	{
		if (Quoting || Data.Stocks.Count == 0) return;
		if (!manual && DateTime.Now - _lastQuote < TimeSpan.FromMinutes(1)) return;
		Quoting = true;
		try
		{
			var ok = await StockQuoteService.RefreshAsync(Data);
			_lastQuote = DateTime.Now;
			if (manual) Toast.Show(ok > 0 ? $"시세를 새로 받았어요 ({ok}종목)" : "시세를 받지 못했어요. 인터넷 연결을 확인해 주세요.");
			Refresh();
		}
		finally { Quoting = false; }
	}

	public override void Refresh()
	{
		var accounts = Data.Accounts.Where(a => !a.IsClosed && LedgerStore.OwnerMatch(a.Owner, Owner)).Select(a => new AccountLine(a)).ToList();
		var counted = accounts.Where(a => !a.A.ExcludeFromTotal).ToList();
		var fx = Data.UsdKrw;
		var stocks = Data.Stocks.Where(s => LedgerStore.OwnerMatch(s.Owner, Owner)).Select(s => new StockLine(s, fx)).ToList();
		var unlinked = stocks.Where(s => Store.IsUnlinkedStock(s.H)).ToList();
		decimal Sum(string? owner) => counted.Where(a => owner == null || a.A.Owner == owner).Sum(a => a.Balance)
									  + unlinked.Where(s => owner == null || s.H.Owner == owner).Sum(s => s.ValueKrw);
		Total = Sum(null);
		OwnerTotals = Owner == Owners.All
			? $"남편 {Sum(Owners.Husband):N0} · 아내 {Sum(Owners.Wife):N0} · 공동 {Sum(Owners.Joint):N0}"
			: "";
		CashChange = MonthInsights.NetWorthChange(Store, Owner).Text;   // PC·맥 자산과 같은 "이번 달 +…원 (계좌 기준)"
		Groups = accounts.GroupBy(a => a.A.Kind).OrderBy(g => Array.IndexOf(AccountKinds.List, g.Key))
			.Select(g => new AccountGroupLine(g.Key, g.ToList())).ToList();

		var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		Cards = Data.Cards.Where(c => !c.IsClosed && LedgerStore.OwnerMatch(c.Owner, Owner))
			.OrderBy(c => c.Kind == PayMethods.Credit ? 0 : 1)
			.Select(c => new CardLine(c, Store.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)))).ToList();
		OnPropertyChanged(nameof(HasCards));
		var cardLines = CardOverview.Lines(Store, Owner);
		CardGroups = CardOverview.ByOwner(cardLines)
			.Select(g => new CardGroupLine(g, g.Lines.Select(l => Cards.First(c => c.Card.Id == l.Card.Id)).ToList())).ToList();
		PayDays = CardOverview.PayDays(cardLines).Select(d => new PayDayLine(d)).ToList();
		var bill = cardLines.Sum(l => l.BillAmount);
		CardSummary = Cards.Count == 0 ? "" : $"신용카드 {cardLines.Count(l => l.IsCredit)}장 · 체크·간편 {cardLines.Count(l => !l.IsCredit)}장" + (bill > 0 ? $" · 다음 결제 {bill:N0}원" : "");

		StockGroups = stocks.GroupBy(s => Store.IsUnlinkedStock(s.H) ? "" : s.H.AccountId!)
			.Select(g => new StockGroupLine(g.Key == "" ? null : Store.FindAccount(g.Key), g.ToList()))
			.OrderBy(g => g.Account == null).ThenByDescending(g => g.Total).ToList();
		OnPropertyChanged(nameof(HasStocks));
		var cost = stocks.Where(s => s.H.AvgPrice > 0).Sum(s => s.CostKrw);
		var profit = stocks.Where(s => s.H.AvgPrice > 0).Sum(s => s.ValueKrw - s.CostKrw);
		StockSummary = stocks.Count == 0 ? "" : $"평가 {stocks.Sum(s => s.ValueKrw):N0}원" +
			(cost > 0 ? $" · 손익 {(profit >= 0 ? "+" : "")}{profit:N0}원 ({profit / cost * 100:+0.00;-0.00}%)" : "");
		QuoteText = _lastQuote == default ? "" : $"{_lastQuote:HH:mm} 기준" + (fx > 0 && Data.Stocks.Any(s => s.Currency == "USD") ? $" · 환율 {fx:N1}" : "");
	}
}

public class AccountGroupLine
{
	public AccountGroupLine(string kind, List<AccountLine> items) { Kind = kind; Items = items; }
	public string Kind { get; }
	public List<AccountLine> Items { get; }
	public string SumText => $"{Items.Where(i => !i.A.ExcludeFromTotal).Sum(i => i.Balance):N0}원";
}

public class AccountLine
{
	public AccountInfo A { get; }
	public decimal Cash { get; }
	public decimal StockValue { get; }
	public decimal Balance => Cash + StockValue;
	private readonly decimal _interestAfter;
	public AccountLine(AccountInfo a)
	{
		A = a;
		Cash = AppState.Store.AccountBalance(a);
		StockValue = AppState.Store.StockValueOf(a);
		(_, _interestAfter) = AppState.Store.ExpectedInterest(a);
	}
	public string Title => BankIcons.ShortName(A);   // 아이콘에 은행이 보이면 은행은 빼고 이름만
	public string Sub => string.Join(" · ", new[]
	{
		A.Number,
		StockValue != 0 ? $"예수금 {Cash:N0} · 주식 {StockValue:N0}" : "",
		A.InterestRate > 0 ? $"연 {A.InterestRate:0.###}%" : "",
		A.MaturityDate is { } md ? $"{md:yy.M.d} 만기 ({DDay})" : "",
		_interestAfter > 0 ? $"세후 이자 {_interestAfter:N0}" : "",
		AccountKinds.IsLoan(A.Kind) && AppState.Store.LoanNextPayment(A) is { } n ? $"{n.date:M.d} 납입 약 {n.principal + n.interest:N0}" : "",
		A.ExcludeFromTotal ? "합계 제외" : ""
	}.Where(s => !string.IsNullOrWhiteSpace(s)));
	private string DDay
	{
		get
		{
			var d = (A.MaturityDate!.Value.Date - DateTime.Today).Days;
			return d > 0 ? $"D-{d}" : d == 0 ? "오늘" : "지남";
		}
	}
	public string BalanceText => $"{Balance:N0}원";
	// 은행 아이콘 (대표 색 + 짧은 이름, PC·맥과 같음)
	private BankIcons.Icon Ic => BankIcons.ForAccount(A);
	public string IconText => Ic.Text;
	public Color IconBg => Color.FromArgb(Ic.Bg);
	public Color IconFg => Color.FromArgb(Ic.Fg);
	/// <summary>이번 달 들어온·나간 돈 (대출 제외)</summary>
	public string Flow => AccountKinds.IsLoan(A.Kind) ? "" : MonthInsights.AccountMonthFlow(AppState.Store, A);
	public bool HasFlow => Flow != "";
	public string Owner => A.Owner;
	public Color OwnerColor => AppState.OwnerColor(A.Owner);
}

public class CardLine
{
	public CardInfo Card { get; }
	public LedgerStore.CardBill? Bill { get; }
	public decimal ThisMonth { get; }
	public CardLine(CardInfo c, decimal thisMonth)
	{
		Card = c; ThisMonth = thisMonth;
		if (c.Kind == PayMethods.Credit) Bill = AppState.Store.NextBill(c);
	}
	public string Title => BankIcons.ShortName(Card);
	private BankIcons.Icon Ic => BankIcons.ForCard(Card);
	public string IconText => Ic.Text;
	public Color IconBg => Color.FromArgb(Ic.Bg);
	public Color IconFg => Color.FromArgb(Ic.Fg);
	public string Sub => string.Join(" · ", new[] { Card.Kind, Card.Kind == PayMethods.Credit ? $"매월 {Card.PaymentDay}일" : "", $"이번 달 {ThisMonth:N0}원",
		Card.MonthlyTarget > 0 ? (ThisMonth >= Card.MonthlyTarget ? "실적 달성 ✔" : $"실적까지 {Card.MonthlyTarget - ThisMonth:N0}") : "" }.Where(s => s != ""));
	public bool HasBill => Bill is { Remaining: > 0 };
	public string BillText => Bill == null ? "" : Bill.Remaining > 0 ? $"{Bill.PayDate:M.d} 결제 {Bill.Remaining:N0}원" : $"{Bill.PayDate:M.d} 결제분 없음";
	public string BillSub => Bill == null ? "" : $"{Bill.From:M.d}~{Bill.To:M.d} 이용분";
	public string Owner => Card.Owner;
	public Color OwnerColor => AppState.OwnerColor(Card.Owner);
}

/// <summary>사람 하나의 카드 묶음 (폰 자산 화면)</summary>
public class CardGroupLine
{
	public CardGroupLine(CardOverview.OwnerGroup g, List<CardLine> items) { Owner = g.Owner; SumText = g.SumText; Items = items; }
	public string Owner { get; }
	public Color OwnerColor => AppState.OwnerColor(Owner);
	public string SumText { get; }
	public List<CardLine> Items { get; }
}

/// <summary>같은 날 빠져나가는 카드대금 (가로로 넘겨 봄)</summary>
public class PayDayLine
{
	public PayDayLine(CardOverview.PayDay d)
	{
		DateText = d.DateText; DDay = d.DDay; TotalText = d.TotalText; CardsText = d.CardsText;
		Icons = d.Lines.Select(l => new IconLine(l.Icon)).ToList();
	}
	public string DateText { get; }
	public string DDay { get; }
	public string TotalText { get; }
	public string CardsText { get; }
	public List<IconLine> Icons { get; }
}

public class IconLine
{
	public IconLine(BankIcons.Icon i) { Text = i.Text; Bg = Color.FromArgb(i.Bg); Fg = Color.FromArgb(i.Fg); }
	public string Text { get; }
	public Color Bg { get; }
	public Color Fg { get; }
}

public class StockLine
{
	public StockHolding H { get; }
	public decimal ValueKrw { get; }
	public decimal CostKrw { get; }
	public StockLine(StockHolding s, decimal fx)
	{
		H = s;
		ValueKrw = Math.Round(StockQuoteService.ValueKrw(s, fx), 0);
		CostKrw = Math.Round(StockQuoteService.CostKrw(s, fx), 0);
	}
	private string Money(decimal v) => H.Currency == "KRW" ? $"{v:N0}원" : H.Currency == "USD" ? $"${v:N2}" : $"{v:N2} {H.Currency}";
	public string Name => H.Name;
	public string Sub => $"{H.Quantity:0.####}주 · {(H.LastPrice > 0 ? Money(H.LastPrice) : "시세 없음")} {(H.LastPrice > 0 ? $"{H.ChangePct:+0.00;-0.00;0.00}%" : "")}";
	public string ValueText => $"{ValueKrw:N0}원";
	public decimal Profit => ValueKrw - CostKrw;
	public string ProfitText => H.AvgPrice > 0 && H.LastPrice > 0 ? $"{(Profit >= 0 ? "+" : "")}{Profit:N0} ({(CostKrw == 0 ? 0 : Profit / CostKrw * 100):+0.0;-0.0;0.0}%)" : "";
	public Color ProfitColor => Color.FromArgb(Profit > 0 ? "#E5484D" : Profit < 0 ? "#3D63DD" : "#6B7280");   // 한국식: 상승 빨강
	public Color OwnerColor => AppState.OwnerColor(H.Owner);
}

public class StockGroupLine
{
	public AccountInfo? Account { get; }
	public List<StockLine> Rows { get; }
	public decimal Total { get; }
	public StockGroupLine(AccountInfo? account, List<StockLine> rows)
	{
		Account = account;
		Rows = rows.OrderByDescending(r => r.ValueKrw).ToList();
		Total = Rows.Sum(r => r.ValueKrw);
		var cost = Rows.Where(r => r.H.AvgPrice > 0).Sum(r => r.CostKrw);
		var profit = Rows.Where(r => r.H.AvgPrice > 0).Sum(r => r.ValueKrw - r.CostKrw);
		ProfitText = cost > 0 ? $"{(profit >= 0 ? "+" : "")}{profit:N0}원 ({profit / cost * 100:+0.00;-0.00;0.00}%)" : "";
		ProfitColor = Color.FromArgb(profit > 0 ? "#E5484D" : profit < 0 ? "#3D63DD" : "#6B7280");
		if (account != null) Cash = AppState.Store.AccountBalance(account);
	}
	public decimal Cash { get; }
	public string Title => Account == null ? "계좌 미지정" : string.IsNullOrWhiteSpace(Account.Bank) ? Account.Name : Account.Bank;
	public string Sub => Account == null ? "증권 계좌를 고르면 그 계좌 잔액에 합쳐져요"
		: string.Join(" · ", new[] { Account.Bank == "" ? "" : Account.Name, $"{Rows.Count}종목", $"예수금 {Cash:N0}원" }.Where(s => !string.IsNullOrWhiteSpace(s)));
	public string TotalText => $"{Total:N0}원";
	public string ProfitText { get; }
	public Color ProfitColor { get; }
}
