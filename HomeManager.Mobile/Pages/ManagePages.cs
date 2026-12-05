using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

internal static class M
{
	public static LedgerStore Store => AppState.Store;
	public static LedgerData Data => Store.Data;
	public static List<Chip> OwnerChips(string sel, bool withJoint = true) =>
		(withJoint ? Owners.List : new[] { Owners.Husband, Owners.Wife }).Select(o => new Chip(o, o == sel, AppState.OwnerColor(o))).ToList();
	public static Button DeleteButton(System.Windows.Input.ICommand cmd, string isVisiblePath, string text = "삭제")
	{
		var b = new Button { Text = text, Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 14, 0, 0), Command = cmd };
		b.SetBinding(VisualElement.IsVisibleProperty, isVisiblePath);
		return b;
	}
	public static View Error(string path) => Bound(path, 13, color: "Up").Visible(path);
	public static string[] Days = Enumerable.Range(1, 31).Select(i => $"{i}일").ToArray();
}

// ═══════════════════════════════ 계좌 ═══════════════════════════════
public partial class AccountsVM : ObservableObject
{
	[ObservableProperty] private List<PickSection> _groups = new();
	[ObservableProperty] private bool _showClosed;
	partial void OnShowClosedChanged(bool value) => Refresh();
	public PickState Pick { get; }
	public AccountsVM() { Pick = new PickState(DeleteChecked); }
	public void Refresh()
	{
		Groups = M.Data.Accounts.Where(a => ShowClosed || !a.IsClosed)
			.GroupBy(a => a.Kind).OrderBy(g => Array.IndexOf(AccountKinds.List, g.Key))
			.Select(g => new PickSection(g.Key, g.OrderBy(a => a.IsClosed).Select(a => new PickItem(new RowItem
			{
				Title = BankIcons.ShortName(a), Sub = string.Join(" · ", new[] { a.Number, a.IsClosed ? "해지" : "", a.ExcludeFromTotal ? "합계 제외" : "" }.Where(s => s != "")),
				Badge = a.Owner, BadgeColor = AppState.OwnerColor(a.Owner),
				Icon = BankIcons.ForAccount(a).Text, IconBg = Color.FromArgb(BankIcons.ForAccount(a).Bg), IconFg = Color.FromArgb(BankIcons.ForAccount(a).Fg),
				Right = $"{M.Store.AccountBalance(a) + M.Store.StockValueOf(a):N0}원", Done = a.IsClosed, Tag = a
			})))).ToList();
		Pick.Attach(Groups.SelectMany(g => g.Rows));
	}
	[RelayCommand] private Task Add() => VmPage.Push(AccountEditPage.Create(null));
	[RelayCommand] private Task Open(RowItem r) => VmPage.Push(AccountEditPage.Create((AccountInfo)r.Tag!));
	/// <summary>길게 눌러 끌어서 순서 바꾸기 (보이는 순서 = 저장 순서)</summary>
	public void Move(PickItem a, PickItem b) => ReorderUI.MoveAndSave(M.Data.Accounts, (AccountInfo)a.Row.Tag!, (AccountInfo)b.Row.Tag!, "계좌");
	/// <summary>줄 누름: 선택 모드면 체크, 아니면 수정 화면</summary>
	[RelayCommand] private Task Tap(PickItem p) => Pick.Toggle(p) ? Task.CompletedTask : Open(p.Row);
	/// <summary>체크한 계좌 한꺼번에 삭제 (한 개 삭제와 같은 방법 · 저장은 한 번)</summary>
	private async Task DeleteChecked(List<PickItem> items)
	{
		var list = items.Select(p => (AccountInfo)p.Row.Tag!).ToList();
		var ids = list.Select(a => a.Id).ToHashSet();
		var used = M.Data.Entries.Count(e => ids.Contains(e.AccountId) || ids.Contains(e.ToAccountId));
		var msg = $"{list.Count}개를 삭제할까요?" + (used > 0 ? $"\n선택한 계좌를 쓴 내역이 {used}건 있어요. 삭제하면 그 내역에서 계좌 정보가 빠져요 (내역은 남음).\n삭제 대신 '해지'를 추천해요." : "");
		if (!await Shell.Current.DisplayAlert("삭제", msg, "삭제", "취소")) return;
		foreach (var a in list) M.Data.Accounts.Remove(a);
		Pick.Active = false;
		AppState.Save($"계좌 삭제: {list.Count}개");
	}
}

/// <summary>계좌번호 입력칸 + 복사 버튼 (폰)</summary>
internal static class AccountNumberView
{
	public static View Create(AccountEditVM vm)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
		g.Add(UI.Box(UI.Entry(nameof(AccountEditVM.Number))), 0);
		var b = Clip.Button(() => vm.Number ?? "", fontSize: 13); b.HeightRequest = 34;
		g.Add(b, 1);
		return g;
	}
}

public static class AccountsPage
{
	public static Page Create()
	{
		var vm = new AccountsVM();
		var page = new VmPage("계좌·자산 관리", vm, vm.Refresh);
		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(Pad(SwitchRow("해지한 계좌도 보기", nameof(AccountsVM.ShowClosed)), 16), Pad(Hint("길게 눌러 끌면 순서를 바꿀 수 있어요."), 16), PickUI.Bar(vm.Pick), PickUI.Sections(nameof(AccountsVM.Groups), vm.TapCommand, vm.Move)) },
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
}

public partial class AccountEditVM : ObservableObject
{
	private readonly AccountInfo? _original;
	[ObservableProperty] private string _owner = AppState.Me;
	[ObservableProperty] private string _kind = AccountKinds.Checking;
	[ObservableProperty] private string _bank = "";
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _number = "";
	[ObservableProperty] private string _balance = "";
	[ObservableProperty] private DateTime _openingDate = DateTime.Today;
	[ObservableProperty] private string _rate = "";
	[ObservableProperty] private DateTime _startDate = DateTime.Today;
	[ObservableProperty] private DateTime _maturityDate = DateTime.Today.AddYears(1);
	[ObservableProperty] private string _monthly = "";
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private bool _isClosed;
	[ObservableProperty] private bool _excludeFromTotal;
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _original != null;
	public bool HasMaturity => AccountKinds.HasMaturity(Kind);
	public bool IsSavings => Kind == AccountKinds.Savings;
	public bool IsLoan => AccountKinds.IsLoan(Kind);
	public bool ShowDates => HasMaturity || IsLoan;
	[ObservableProperty] private string _paymentDay = "";
	[ObservableProperty] private string _repayMethod = RepayMethods.Annuity;
	public List<Chip> RepayChips => RepayMethods.List.Select(k => new Chip(k, k == RepayMethod)).ToList();
	partial void OnRepayMethodChanged(string value) => OnPropertyChanged(nameof(RepayChips));
	[RelayCommand] private void SetRepay(string k) => RepayMethod = k;
	public string BalanceLabel => IsLoan ? "남은 대출 잔액 (갚을 돈)" : IsSavings ? "현재까지 납입한 금액" : Kind == AccountKinds.Deposit ? "예치 금액(원금)" : "기준일 잔액";
	public string CurrentText => _original == null ? "" : $"기록을 반영한 지금 잔액: {M.Store.AccountBalance(_original):N0}원 (아래 기준일 잔액 + 그 뒤 내역)";
	public List<Chip> OwnerChips => M.OwnerChips(Owner);
	public List<Chip> KindChips => AccountKinds.List.Select(k => new Chip(k, k == Kind)).ToList();
	public List<Chip> BankChips => (Kind == AccountKinds.Point ? Defaults.Points : Defaults.Banks.Take(14)).Select(b => new Chip(b, b == Bank)).ToList();
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnBankChanged(string value) => OnPropertyChanged(nameof(BankChips));
	partial void OnKindChanged(string value)
	{
		foreach (var p in new[] { nameof(KindChips), nameof(BankChips), nameof(HasMaturity), nameof(IsSavings), nameof(BalanceLabel), nameof(IsLoan), nameof(ShowDates) }) OnPropertyChanged(p);
		if (value == AccountKinds.Cash && string.IsNullOrEmpty(Bank)) Bank = "현금";
	}

	public AccountEditVM(AccountInfo? a)
	{
		_original = a;
		if (a == null) return;
		_owner = a.Owner; _kind = a.Kind; _bank = a.Bank; _name = a.Name; _number = a.Number;
		_balance = (AccountKinds.IsLoan(a.Kind) ? Math.Abs(a.OpeningBalance) : a.OpeningBalance).ToString("N0");
		_paymentDay = a.PaymentDay > 0 ? a.PaymentDay.ToString() : ""; _repayMethod = string.IsNullOrEmpty(a.RepayMethod) ? RepayMethods.Annuity : a.RepayMethod; _openingDate = a.OpeningDate;
		_rate = a.InterestRate == 0 ? "" : a.InterestRate.ToString("0.###");
		_startDate = a.StartDate ?? a.OpeningDate; _maturityDate = a.MaturityDate ?? DateTime.Today.AddYears(1);
		_monthly = a.MonthlyDeposit > 0 ? a.MonthlyDeposit.ToString("N0") : "";
		_memo = a.Memo; _isClosed = a.IsClosed; _excludeFromTotal = a.ExcludeFromTotal;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetKind(string k) => Kind = k;
	[RelayCommand] private void SetBank(string b) => Bank = b;
	[RelayCommand] private void Term(string months) { if (int.TryParse(months, out var m)) MaturityDate = StartDate.AddMonths(m); }

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrWhiteSpace(Bank) && string.IsNullOrWhiteSpace(Name)) { Error = "은행 또는 이름을 입력해 주세요."; return; }
		var a = _original ?? new AccountInfo();
		a.Owner = Owner; a.Kind = Kind; a.Bank = Bank.Trim(); a.Name = Name.Trim(); a.Number = Number.Trim();
		a.OpeningBalance = MoneyText.Parse(Balance) ?? 0; a.OpeningDate = OpeningDate.Date;
		if (IsLoan)
		{
			a.OpeningBalance = -Math.Abs(a.OpeningBalance);   // 대출은 마이너스로 저장
			if (a.LoanAmount == 0) a.LoanAmount = Math.Abs(a.OpeningBalance);
			a.RepayMethod = RepayMethod; a.PaymentDay = int.TryParse(PaymentDay?.Replace("일", "").Trim(), out var pd) ? Math.Clamp(pd, 0, 31) : 0;
			if (string.IsNullOrEmpty(a.LoanType)) a.LoanType = "기타";
		}
		a.InterestRate = decimal.TryParse(Rate?.Replace("%", ""), out var r) ? r : 0;
		a.StartDate = ShowDates ? StartDate.Date : null; a.MaturityDate = ShowDates ? MaturityDate.Date : null;
		a.MonthlyDeposit = IsSavings ? MoneyText.Parse(Monthly) ?? 0 : 0;
		a.Memo = Memo.Trim(); a.IsClosed = IsClosed; a.ExcludeFromTotal = ExcludeFromTotal;
		if (_original == null) M.Data.Accounts.Add(a);
		AppState.Save($"계좌 {(IsEdit ? "수정" : "추가")}: {a.Display}");
		await VmPage.Pop();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_original == null) return;
		var used = M.Data.Entries.Count(e => e.AccountId == _original.Id || e.ToAccountId == _original.Id);
		var msg = used > 0 ? $"이 계좌를 쓴 내역이 {used}건 있어요. 삭제하면 그 내역에서 계좌 정보가 빠져요 (내역은 남음).\n삭제 대신 '해지'를 추천해요. 그래도 삭제할까요?" : "이 계좌를 삭제할까요?";
		if (!await Shell.Current.DisplayAlert("삭제", msg, "삭제", "취소")) return;
		M.Data.Accounts.Remove(_original);
		AppState.Save($"계좌 삭제: {_original.Display}");
		await VmPage.Pop();
	}
}

public static class AccountEditPage
{
	public static Page Create(AccountInfo? a)
	{
		var vm = new AccountEditVM(a);
		var page = new VmPage(a == null ? "계좌·자산 추가" : "계좌·자산 수정", vm, null);
		var bal = new Label { Style = Sty("Field") }; bal.SetBinding(Label.TextProperty, nameof(AccountEditVM.BalanceLabel));
		var maturity = new VerticalStackLayout
		{
			Children =
			{
				Field("가입일", Date(nameof(AccountEditVM.StartDate))),
				new HorizontalStackLayout { Margin = new Thickness(0, 6, 0, 0), Children = { Button("6개월", "Chip", vm.TermCommand, "6"), Button("1년", "Chip", vm.TermCommand, "12"), Button("2년", "Chip", vm.TermCommand, "24"), Button("3년", "Chip", vm.TermCommand, "36") } },
				Field("만기일", Date(nameof(AccountEditVM.MaturityDate))),
				Field("월 납입액 (적금)", Money(nameof(AccountEditVM.Monthly))).Visible(nameof(AccountEditVM.IsSavings))
			}
		}.Visible(nameof(AccountEditVM.ShowDates));
		var loan = new VerticalStackLayout
		{
			Children =
			{
				new Label { Text = "상환 방식", Style = Sty("Field") }, Chips(vm, nameof(AccountEditVM.RepayChips), nameof(AccountEditVM.SetRepayCommand)),
				Field("매달 납입일 (선택)", Entry(nameof(AccountEditVM.PaymentDay), "예: 25", Keyboard.Numeric)),
			}
		}.Visible(nameof(AccountEditVM.IsLoan));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				new Button { Text = "📒 이 통장 내역 보기", Style = Sty("Secondary"), IsVisible = a != null, Margin = new Thickness(0, 4, 0, 6),
					Command = new Command(() => { if (a != null) _ = VmPage.Push(AccountStatementPage.Create(a)); }) },
				new Label { Text = "누구 것", Style = Sty("Field") }, Chips(vm, nameof(AccountEditVM.OwnerChips), nameof(AccountEditVM.SetOwnerCommand)),
				new Label { Text = "종류", Style = Sty("Field") }, Chips(vm, nameof(AccountEditVM.KindChips), nameof(AccountEditVM.SetKindCommand)),
				Field("은행·증권사", Entry(nameof(AccountEditVM.Bank), "예: KB국민, 키움증권")),
				Chips(vm, nameof(AccountEditVM.BankChips), nameof(AccountEditVM.SetBankCommand)),
				Field("별칭 (예: 월급통장)", Entry(nameof(AccountEditVM.Name))),
				Field("계좌번호 (선택)", AccountNumberView.Create(vm), boxed: false),
				bal, Box(Money(nameof(AccountEditVM.Balance))),
				Field("기준일 (이 날의 잔액)", Date(nameof(AccountEditVM.OpeningDate))),
				BoundHint(nameof(AccountEditVM.CurrentText)),
				Field("연 이율 % (선택)", Entry(nameof(AccountEditVM.Rate), "예: 3.5", Keyboard.Numeric)),
				maturity,
				loan,
				Field("메모 (선택)", Entry(nameof(AccountEditVM.Memo))),
				SwitchRow("해지함", nameof(AccountEditVM.IsClosed)),
				SwitchRow("총 자산 합계에서 빼기", nameof(AccountEditVM.ExcludeFromTotal)),
				M.Error(nameof(AccountEditVM.Error)),
				M.DeleteButton(vm.DeleteCommand, nameof(AccountEditVM.IsEdit), "이 계좌 삭제")
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════════════ 카드 ═══════════════════════════════
public partial class CardsVM : ObservableObject
{
	[ObservableProperty] private List<PickSection> _groups = new();
	public PickState Pick { get; }
	public CardsVM() { Pick = new PickState(DeleteChecked); }
	public void Refresh()
	{
		Groups = M.Data.Cards.GroupBy(c => c.Kind).OrderBy(g => g.Key == PayMethods.Credit ? 0 : 1)
			.Select(g => new PickSection(g.Key, g.OrderBy(c => c.IsClosed).Select(c => new PickItem(new RowItem
			{
				Title = BankIcons.ShortName(c), Badge = c.Owner, BadgeColor = AppState.OwnerColor(c.Owner),
				Icon = BankIcons.ForCard(c).Text, IconBg = Color.FromArgb(BankIcons.ForCard(c).Bg), IconFg = Color.FromArgb(BankIcons.ForCard(c).Fg),
				Sub = string.Join(" · ", new[] { c.Kind == PayMethods.Credit ? $"{M.Store.CardFlowText(c)} · {LedgerStore.BillingPeriodText(c)}" : M.Store.CardFlowText(c), c.IsClosed ? "해지" : "" }.Where(s => s != "")),
				Right = string.IsNullOrEmpty(c.Last4) ? "" : $"··{c.Last4}", Done = c.IsClosed, Tag = c
			})))).ToList();
		Pick.Attach(Groups.SelectMany(g => g.Rows));
	}
	[RelayCommand] private Task Add() => VmPage.Push(CardEditPage.Create(null));
	[RelayCommand] private Task Open(RowItem r) => VmPage.Push(CardEditPage.Create((CardInfo)r.Tag!));
	/// <summary>길게 눌러 끌어서 순서 바꾸기</summary>
	public void Move(PickItem a, PickItem b) => ReorderUI.MoveAndSave(M.Data.Cards, (CardInfo)a.Row.Tag!, (CardInfo)b.Row.Tag!, "카드");
	/// <summary>줄 누름: 선택 모드면 체크, 아니면 수정 화면</summary>
	[RelayCommand] private Task Tap(PickItem p) => Pick.Toggle(p) ? Task.CompletedTask : Open(p.Row);
	/// <summary>체크한 카드 한꺼번에 삭제 (한 개 삭제와 같은 방법 · 저장은 한 번)</summary>
	private async Task DeleteChecked(List<PickItem> items)
	{
		var list = items.Select(p => (CardInfo)p.Row.Tag!).ToList();
		var ids = list.Select(c => c.Id).ToHashSet();
		var used = M.Data.Entries.Count(e => ids.Contains(e.CardId));
		var msg = $"{list.Count}개를 삭제할까요?" + (used > 0 ? $"\n선택한 카드로 쓴 내역이 {used}건 있어요. 삭제하면 통계에서 카드 이름이 사라져요. 삭제 대신 '해지'를 추천해요." : "");
		if (!await Shell.Current.DisplayAlert("삭제", msg, "삭제", "취소")) return;
		foreach (var c in list) M.Data.Cards.Remove(c);
		Pick.Active = false;
		AppState.Save($"카드 삭제: {list.Count}개");
	}
}

public static class CardsPage
{
	public static Page Create()
	{
		var vm = new CardsVM();
		var page = new VmPage("카드 관리", vm, vm.Refresh);
		page.Content = new Grid { Children = { new ScrollView { Content = Stack(Pad(Hint("길게 눌러 끌면 순서를 바꿀 수 있어요."), 16), PickUI.Bar(vm.Pick), PickUI.Sections(nameof(CardsVM.Groups), vm.TapCommand, vm.Move)) }, Fab(vm.AddCommand) } };
		return page;
	}
}

public partial class CardEditVM : ObservableObject
{
	private readonly CardInfo? _original;
	[ObservableProperty] private string _owner = AppState.Me;
	[ObservableProperty] private string _kind = PayMethods.Credit;
	[ObservableProperty] private string _issuer = "";
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _last4 = "";
	[ObservableProperty] private Opt? _account;
	[ObservableProperty] private Opt? _linkedCard;   // 간편결제: 연결한 신용카드
	[ObservableProperty] private string _payDay = "14일";
	[ObservableProperty] private string _cycleDay = "1일";
	[ObservableProperty] private string _target = "";
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private bool _isClosed;
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _original != null;
	public bool IsCredit => Kind == PayMethods.Credit;
	public bool IsEasy => Kind == PayMethods.EasyPay;
	public bool IsNotEasy => !IsEasy;
	public string IssuerLabel => IsEasy ? "간편결제 서비스" : "카드사";
	public string AccountLabel => IsEasy ? "출금 통장 (신용카드에 연결하지 않을 때 여기서 바로 빠짐)" : IsCredit ? "결제 통장 (카드대금이 빠지는 통장)" : "출금 통장 (쓰면 여기서 바로 빠짐)";
	/// <summary>간편결제에 연결할 신용카드 (고르면 그 카드 청구서에 들어감)</summary>
	public List<Opt> CreditCards => new[] { Opt.None }.Concat(M.Data.Cards.Where(x => !x.IsClosed && x.Kind == PayMethods.Credit && x.Id != _original?.Id).Select(Opt.Of)).ToList();
	public string[] DayList => M.Days;
	public List<Opt> Accounts { get; } = new[] { Opt.None }.Concat(M.Data.Accounts.Where(a => !a.IsClosed).Select(Opt.Of)).ToList();
	public List<Chip> OwnerChips => M.OwnerChips(Owner);
	public List<Chip> KindChips => PayMethods.CardKinds.Select(k => new Chip(k, k == Kind)).ToList();
	public List<Chip> IssuerChips => (IsEasy ? Defaults.EasyPays : Defaults.CardIssuers.Take(12)).Select(b => new Chip(b, b == Issuer)).ToList();
	public string PeriodHint => IsCredit ? $"이용 기간: {LedgerStore.BillingPeriodText(new CardInfo { PaymentDay = Day(PayDay), CycleStartDay = Day(CycleDay) })}" : "";
	private static int Day(string s) => int.TryParse(s.Replace("일", ""), out var d) ? d : 1;
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnKindChanged(string value)
	{
		foreach (var p in new[] { nameof(KindChips), nameof(IsCredit), nameof(IsEasy), nameof(IsNotEasy), nameof(PeriodHint), nameof(IssuerChips), nameof(IssuerLabel), nameof(AccountLabel) })
			OnPropertyChanged(p);
	}
	partial void OnIssuerChanged(string value) => OnPropertyChanged(nameof(IssuerChips));
	partial void OnPayDayChanged(string value) => OnPropertyChanged(nameof(PeriodHint));
	partial void OnCycleDayChanged(string value) => OnPropertyChanged(nameof(PeriodHint));

	public CardEditVM(CardInfo? c)
	{
		_original = c;
		_account = Opt.None;
		_linkedCard = Opt.None;
		if (c == null) return;
		_owner = c.Owner; _kind = c.Kind; _issuer = c.Issuer; _name = c.Name; _last4 = c.Last4;
		_account = Accounts.FirstOrDefault(a => a.Id == c.LinkedAccountId) ?? Opt.None;
		_linkedCard = CreditCards.FirstOrDefault(x => x.Id == c.LinkedCardId) ?? Opt.None;
		_payDay = $"{(c.PaymentDay > 0 ? c.PaymentDay : 14)}일"; _cycleDay = $"{Math.Max(1, c.CycleStartDay)}일";
		_target = c.MonthlyTarget > 0 ? c.MonthlyTarget.ToString("N0") : ""; _memo = c.Memo; _isClosed = c.IsClosed;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetKind(string k) => Kind = k;
	[RelayCommand] private void SetIssuer(string i) => Issuer = i;

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrWhiteSpace(Issuer) && string.IsNullOrWhiteSpace(Name)) { Error = IsEasy ? "간편결제 이름을 입력해 주세요 (예: 네이버페이)." : "카드사 또는 카드 이름을 입력해 주세요."; return; }
		var c = _original ?? new CardInfo();
		c.Owner = Owner; c.Kind = Kind; c.Issuer = Issuer.Trim(); c.Name = Name.Trim(); c.Last4 = Last4.Trim();
		c.LinkedAccountId = Account?.Id ?? ""; c.PaymentDay = IsCredit ? Day(PayDay) : 0; c.CycleStartDay = IsCredit ? Day(CycleDay) : 0;   // 체크카드·간편결제는 결제일 없음 c.MonthlyTarget = MoneyText.Parse(Target) ?? 0;
		c.LinkedCardId = IsEasy ? LinkedCard?.Id ?? "" : "";
		if (!IsCredit) c.Last4 = IsEasy ? "" : c.Last4;   // 체크카드·간편결제는 결제일·이용기간 없음 (값은 무시됨)
		c.Memo = Memo.Trim(); c.IsClosed = IsClosed;
		if (_original == null) M.Data.Cards.Add(c);
		AppState.Save($"카드 {(IsEdit ? "수정" : "추가")}: {c.Display}");
		await VmPage.Pop();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_original == null) return;
		var used = M.Data.Entries.Count(e => e.CardId == _original.Id);
		var msg = used > 0 ? $"이 카드로 쓴 내역이 {used}건 있어요. 삭제하면 통계에서 카드 이름이 사라져요. 삭제 대신 '해지'를 추천해요.\n그래도 삭제할까요?" : "이 카드를 삭제할까요?";
		if (!await Shell.Current.DisplayAlert("삭제", msg, "삭제", "취소")) return;
		M.Data.Cards.Remove(_original);
		AppState.Save($"카드 삭제: {_original.Display}");
		await VmPage.Pop();
	}
}

public static class CardEditPage
{
	public static Page Create(CardInfo? c)
	{
		var vm = new CardEditVM(c);
		var page = new VmPage(c == null ? "카드 추가" : "카드 수정", vm, null);
		var credit = new VerticalStackLayout
		{
			Children =
			{
				Field("결제일", Picker(nameof(CardEditVM.DayList), nameof(CardEditVM.PayDay), null)),
				Field("이용기간 시작일 (보통 1일 = 전월 1일~말일)", Picker(nameof(CardEditVM.DayList), nameof(CardEditVM.CycleDay), null)),
				BoundHint(nameof(CardEditVM.PeriodHint)),
				Field("월 실적 목표 (선택)", Money(nameof(CardEditVM.Target)))
			}
		}.Visible(nameof(CardEditVM.IsCredit));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				new Label { Text = "누구 카드", Style = Sty("Field") }, Chips(vm, nameof(CardEditVM.OwnerChips), nameof(CardEditVM.SetOwnerCommand)),
				new Label { Text = "종류", Style = Sty("Field") }, Chips(vm, nameof(CardEditVM.KindChips), nameof(CardEditVM.SetKindCommand)),
				Bound(nameof(CardEditVM.IssuerLabel), 13, color: "Sub"),
				Box(Entry(nameof(CardEditVM.Issuer), "예: 현대카드 / 네이버페이")),
				Chips(vm, nameof(CardEditVM.IssuerChips), nameof(CardEditVM.SetIssuerCommand)),
				Field("이름 (선택)", Entry(nameof(CardEditVM.Name), "예: M, 딥드림, 생활비용")),
				Field("끝 4자리 (선택)", Entry(nameof(CardEditVM.Last4), "", Keyboard.Numeric)).Visible(nameof(CardEditVM.IsNotEasy)),
				Field("연결한 신용카드 (선택 — 고르면 그 카드 청구서에 들어가요)", Picker(nameof(CardEditVM.CreditCards), nameof(CardEditVM.LinkedCard))).Visible(nameof(CardEditVM.IsEasy)),
				Bound(nameof(CardEditVM.AccountLabel), 13, color: "Sub"),
				Box(Picker(nameof(CardEditVM.Accounts), nameof(CardEditVM.Account))),
				credit,
				Field("메모 (선택)", Entry(nameof(CardEditVM.Memo))),
				SwitchRow("해지함", nameof(CardEditVM.IsClosed)),
				M.Error(nameof(CardEditVM.Error)),
				M.DeleteButton(vm.DeleteCommand, nameof(CardEditVM.IsEdit), "이 카드 삭제")
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════════════ 주식 ═══════════════════════════════
public partial class StocksVM : ObservableObject
{
	[ObservableProperty] private List<Section> _groups = new();
	public void Refresh()
	{
		var fx = M.Data.UsdKrw;
		Groups = M.Data.Stocks.GroupBy(s => M.Store.IsUnlinkedStock(s) ? "" : s.AccountId!)
			.Select(g => new Section(g.Key == "" ? "계좌 미지정" : M.Store.AccountName(g.Key), g.Select(s => new RowItem
			{
				Title = s.Name, Sub = $"{s.Quantity:0.####}주 · {s.Market}" + (s.AvgPrice > 0 ? $" · 평단 {s.AvgPrice:N0}" : ""),
				Badge = s.Owner, BadgeColor = AppState.OwnerColor(s.Owner), Right = $"{Math.Round(StockQuoteService.ValueKrw(s, fx), 0):N0}원", Tag = s
			}))).ToList();
	}
	[RelayCommand] private Task Add() => VmPage.Push(StockEditPage.Create(null));
	[RelayCommand] private Task Open(RowItem r) => VmPage.Push(StockEditPage.Create((StockHolding)r.Tag!));
}

public static class StocksPage
{
	public static Page Create()
	{
		var vm = new StocksVM();
		var page = new VmPage("주식 관리", vm, vm.Refresh);
		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(Pad(Hint("종목과 수량을 넣으면 실시간 시세로 평가금액을 계산해요. 증권 계좌를 고르면 그 계좌 잔액에 합쳐져요."), 16), Sections(nameof(StocksVM.Groups), vm.OpenCommand)) },
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
}

public partial class StockEditVM : ObservableObject
{
	private readonly StockHolding? _original;
	[ObservableProperty] private string _search = "";
	[ObservableProperty] private List<RowItem> _results = new();
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _code = "";
	[ObservableProperty] private string _reuters = "";
	[ObservableProperty] private string _nation = "KOR";
	[ObservableProperty] private string _market = "";
	[ObservableProperty] private string _currency = "KRW";
	[ObservableProperty] private string _quantity = "";
	[ObservableProperty] private string _avgPrice = "";
	[ObservableProperty] private string _owner = AppState.Me;
	[ObservableProperty] private Opt? _account;
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private string _priceInfo = "";
	[ObservableProperty] private string _error = "";
	private decimal _price, _pct;
	public bool IsEdit => _original != null;
	public string Picked => Name == "" ? "아직 종목을 고르지 않았어요" : $"{Name}  ({Code} · {Market})";
	public List<Opt> Accounts { get; } = new[] { Opt.None }.Concat(M.Data.Accounts.Where(a => !a.IsClosed)
		.OrderBy(a => a.Kind == AccountKinds.Invest ? 0 : 1).Select(Opt.Of)).ToList();
	public List<Chip> OwnerChips => M.OwnerChips(Owner);
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnNameChanged(string value) => OnPropertyChanged(nameof(Picked));

	public StockEditVM(StockHolding? s)
	{
		_original = s; _account = Opt.None;
		if (s == null) return;
		_name = s.Name; _code = s.Code; _reuters = s.ReutersCode; _nation = s.Nation; _market = s.Market; _currency = s.Currency;
		_quantity = s.Quantity.ToString("0.####"); _avgPrice = s.AvgPrice > 0 ? s.AvgPrice.ToString("0.##") : ""; _owner = s.Owner; _memo = s.Memo;
		_account = Accounts.FirstOrDefault(a => a.Id == s.AccountId) ?? Opt.None;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;

	[RelayCommand]
	private async Task Find()
	{
		if (string.IsNullOrWhiteSpace(Search)) return;
		var list = await StockQuoteService.SearchAsync(Search.Trim());
		Results = list.Take(10).Select(x => new RowItem { Title = x.Name, Sub = $"{x.Code} · {x.Market}", Tag = x }).ToList();
		if (Results.Count == 0) Toast.Show("찾는 종목이 없어요");
	}

	[RelayCommand]
	private async Task Pick(RowItem r)
	{
		if (r.Tag is not StockQuoteService.SearchItem x) return;
		Name = x.Name; Code = x.Code; Reuters = x.ReutersCode; Nation = x.Nation; Market = x.Market; Currency = x.Nation == "KOR" ? "KRW" : "USD";
		Results = new(); Search = "";
		PriceInfo = "시세 받는 중...";
		if (Nation != "KOR" && M.Data.UsdKrw <= 0 && await StockQuoteService.UsdKrwAsync() is decimal fx) M.Data.UsdKrw = fx;
		var q = await StockQuoteService.GetQuoteAsync(Reuters, Nation);
		if (q == null) { PriceInfo = "시세를 받지 못했어요. 저장은 할 수 있어요."; return; }
		_price = q.Price; _pct = q.ChangePct;
		if (!string.IsNullOrEmpty(q.Currency)) Currency = q.Currency;
		PriceInfo = $"현재가 {(Currency == "KRW" ? $"{q.Price:N0}원" : $"${q.Price:N2}")}  {q.ChangePct:+0.00;-0.00;0.00}%";
	}

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrEmpty(Reuters)) { Error = "종목을 검색해서 골라주세요."; return; }
		var qty = MoneyText.Parse(Quantity) ?? 0;
		if (qty <= 0) { Error = "보유 수량을 넣어주세요."; return; }
		var s = _original ?? new StockHolding();
		s.Name = Name.Trim(); s.Code = Code; s.ReutersCode = Reuters; s.Nation = Nation; s.Market = Market; s.Currency = Currency;
		s.Owner = Owner; s.Quantity = qty; s.AvgPrice = MoneyText.Parse(AvgPrice) ?? 0; s.AccountId = Account?.Id ?? ""; s.Memo = Memo.Trim();
		if (_price > 0) { s.LastPrice = _price; s.ChangePct = _pct; s.PriceTime = DateTime.Now; }
		if (_original == null) M.Data.Stocks.Add(s);
		AppState.Save($"주식 {(IsEdit ? "수정" : "추가")}: {s.Name} {qty:0.####}주");
		await VmPage.Pop();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_original == null || !await Shell.Current.DisplayAlert("삭제", $"{_original.Name}을(를) 목록에서 지울까요?", "삭제", "취소")) return;
		M.Data.Stocks.Remove(_original);
		AppState.Save($"주식 삭제: {_original.Name}");
		await VmPage.Pop();
	}
}

public static class StockEditPage
{
	public static Page Create(StockHolding? s)
	{
		var vm = new StockEditVM(s);
		var page = new VmPage(s == null ? "주식 추가" : "주식 수정", vm, null);
		var search = Entry(nameof(StockEditVM.Search), "종목 이름이나 코드 (예: 삼성전자, AAPL)");
		search.ReturnCommand = vm.FindCommand;
		var row = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
		row.Add(Box(search)); row.Add(new Button { Text = "검색", Style = Sty("Primary"), WidthRequest = 76, Command = vm.FindCommand }, 1);
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				new Label { Text = "종목", Style = Sty("Field") }, row,
				Rows(nameof(StockEditVM.Results), vm.PickCommand),
				Bound(nameof(StockEditVM.Picked), 15, true), BoundHint(nameof(StockEditVM.PriceInfo)),
				Field("보유 수량", Entry(nameof(StockEditVM.Quantity), "예: 10", Keyboard.Numeric)),
				Field("평균 매수가 (선택, 해외는 달러)", Entry(nameof(StockEditVM.AvgPrice), "", Keyboard.Numeric)),
				new Label { Text = "누구 것", Style = Sty("Field") }, Chips(vm, nameof(StockEditVM.OwnerChips), nameof(StockEditVM.SetOwnerCommand)),
				Field("증권 계좌", Picker(nameof(StockEditVM.Accounts), nameof(StockEditVM.Account))),
				Field("메모 (선택)", Entry(nameof(StockEditVM.Memo))),
				M.Error(nameof(StockEditVM.Error)),
				M.DeleteButton(vm.DeleteCommand, nameof(StockEditVM.IsEdit), "목록에서 삭제")
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════════════ 고정 항목 ═══════════════════════════════
public partial class RecurringEditVM : ObservableObject
{
	private readonly RecurringItem? _original;
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _owner = Owners.Joint;
	[ObservableProperty] private string _type = EntryTypes.Expense;
	[ObservableProperty] private string _amount = "";
	[ObservableProperty] private string _category = "";
	[ObservableProperty] private string _method = PayMethods.Auto;
	[ObservableProperty] private Opt? _card;
	[ObservableProperty] private Opt? _account;
	[ObservableProperty] private Opt? _toAccount;
	[ObservableProperty] private string _cycle = Cycles.Monthly;
	[ObservableProperty] private DateTime _startDate = DateTime.Today;
	[ObservableProperty] private bool _hasEnd;
	[ObservableProperty] private DateTime _endDate = DateTime.Today.AddYears(1);
	[ObservableProperty] private bool _autoRecord = true;
	[ObservableProperty] private bool _isActive = true;
	[ObservableProperty] private bool _backfill;
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _original != null;
	public bool IsNew => _original == null;
	public bool IsExpense => Type == EntryTypes.Expense;
	public bool IsTransfer => Type == EntryTypes.Transfer;
	public bool ShowCard => IsExpense && PayMethods.IsCard(Method);
	public bool ShowAccount => !ShowCard;
	public List<Chip> OwnerChips => M.OwnerChips(Owner);
	public List<Chip> TypeChips => new[] { EntryTypes.Expense, EntryTypes.Income, EntryTypes.Transfer }.Select(t => new Chip(t, t == Type)).ToList();
	public List<Chip> CategoryChips => EntryWriter.CategoriesFor(M.Data, Type).Select(c => new Chip(c, c == Category, Color.FromArgb("#1F2A44"))).ToList();
	public List<Chip> MethodChips => PayMethods.List.Select(m => new Chip(m, m == Method)).ToList();
	public List<Chip> CycleChips => Cycles.List.Select(c => new Chip(c, c == Cycle)).ToList();
	public List<Opt> Cards => M.Data.Cards.Where(c => !c.IsClosed && c.Kind == Method).Select(Opt.Of).ToList();
	public List<Opt> Accounts { get; } = new[] { Opt.None }.Concat(M.Data.Accounts.Where(a => !a.IsClosed).Select(Opt.Of)).ToList();
	private void All() { foreach (var p in new[] { nameof(OwnerChips), nameof(TypeChips), nameof(CategoryChips), nameof(MethodChips), nameof(CycleChips), nameof(Cards), nameof(IsExpense), nameof(IsTransfer), nameof(ShowCard), nameof(ShowAccount) }) OnPropertyChanged(p); }
	partial void OnOwnerChanged(string value) => All();
	partial void OnTypeChanged(string value) { var c = EntryWriter.CategoriesFor(M.Data, value); if (!c.Contains(Category)) Category = c.FirstOrDefault() ?? ""; All(); }
	partial void OnCategoryChanged(string value) => OnPropertyChanged(nameof(CategoryChips));
	partial void OnMethodChanged(string value) { All(); if (ShowCard && (Card == null || !Cards.Any(c => c.Id == Card.Id))) Card = Cards.FirstOrDefault(); }
	partial void OnCycleChanged(string value) => OnPropertyChanged(nameof(CycleChips));

	public RecurringEditVM(RecurringItem? r)
	{
		_original = r;
		_category = M.Data.ExpenseCategories.Contains("주거/관리비") ? "주거/관리비" : M.Data.ExpenseCategories.FirstOrDefault() ?? "";
		_account = Opt.None; _toAccount = Opt.None;
		if (r == null) return;
		_name = r.Name; _owner = r.Owner; _type = r.Type; _amount = r.Amount.ToString("N0"); _category = r.Category;
		_method = string.IsNullOrEmpty(r.Method) ? PayMethods.Auto : r.Method;
		_card = Cards.FirstOrDefault(c => c.Id == r.CardId);
		_account = Accounts.FirstOrDefault(a => a.Id == r.AccountId) ?? Opt.None; _toAccount = Accounts.FirstOrDefault(a => a.Id == r.ToAccountId) ?? Opt.None;
		_cycle = r.Cycle; _startDate = r.StartDate; _hasEnd = r.EndDate != null; _endDate = r.EndDate ?? DateTime.Today.AddYears(1);
		_autoRecord = r.AutoRecord; _isActive = r.IsActive; _memo = r.Memo;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetType(string t) => Type = t;
	[RelayCommand] private void SetCategory(string c) => Category = c;
	[RelayCommand] private void SetMethod(string m) => Method = m;
	[RelayCommand] private void SetCycle(string c) => Cycle = c;

	[RelayCommand]
	private async Task Save()
	{
		var amt = MoneyText.Parse(Amount);
		if (string.IsNullOrWhiteSpace(Name)) { Error = "이름을 입력해 주세요 (예: 관리비, 넷플릭스)."; return; }
		if (amt == null || amt <= 0) { Error = "금액을 입력해 주세요."; return; }
		if (IsTransfer && (string.IsNullOrEmpty(Account?.Id) || string.IsNullOrEmpty(ToAccount?.Id))) { Error = "보내는/받는 계좌를 선택해 주세요."; return; }
		var r = _original ?? new RecurringItem();
		bool scheduleChanged = _original != null && (r.StartDate.Date != StartDate.Date || r.Cycle != Cycle);
		r.Name = Name.Trim(); r.Owner = Owner; r.Type = Type; r.Amount = amt.Value; r.Category = Category ?? "";
		r.Method = IsExpense ? Method : ""; r.CardId = ShowCard ? Card?.Id ?? "" : "";
		r.AccountId = ShowCard ? (Method == PayMethods.Check ? M.Store.FindCard(Card?.Id)?.LinkedAccountId ?? "" : "") : Account?.Id ?? "";
		r.ToAccountId = IsTransfer ? ToAccount?.Id ?? "" : "";
		r.Cycle = Cycle; r.StartDate = StartDate.Date; r.EndDate = HasEnd ? EndDate.Date : null;
		r.AutoRecord = AutoRecord; r.IsActive = IsActive; r.Memo = Memo.Trim();
		// 처리 상태 규칙은 PC와 같은 RecurringRules
		RecurringRules.BeforeSave(r, _original == null, scheduleChanged, Backfill);
		if (_original == null) M.Data.Recurrings.Add(r);
		AppState.Save($"고정 항목 {(IsEdit ? "수정" : "추가")}: {r.Name}");
		M.Store.ProcessRecurrings();
		await VmPage.Pop();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_original == null || !await Shell.Current.DisplayAlert("삭제", "이 고정 항목을 삭제할까요?\n(이미 기록된 내역은 그대로 남아요)", "삭제", "취소")) return;
		M.Data.Recurrings.Remove(_original);
		AppState.Save($"고정 항목 삭제: {_original.Name}");
		await VmPage.Pop();
	}
}

public static class RecurringEditPage
{
	public static Page Create(RecurringItem? r)
	{
		var vm = new RecurringEditVM(r);
		var page = new VmPage(r == null ? "고정 항목 추가" : "고정 항목 수정", vm, null);
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				Chips(vm, nameof(RecurringEditVM.TypeChips), nameof(RecurringEditVM.SetTypeCommand)),
				Field("이름", Entry(nameof(RecurringEditVM.Name), "예: 관리비, 넷플릭스, 월급")),
				Field("금액", Money(nameof(RecurringEditVM.Amount))),
				new Label { Text = "누구", Style = Sty("Field") }, Chips(vm, nameof(RecurringEditVM.OwnerChips), nameof(RecurringEditVM.SetOwnerCommand)),
				new Label { Text = "분류", Style = Sty("Field") }, Chips(vm, nameof(RecurringEditVM.CategoryChips), nameof(RecurringEditVM.SetCategoryCommand)),
				new VerticalStackLayout { Children = { new Label { Text = "결제 수단", Style = Sty("Field") }, Chips(vm, nameof(RecurringEditVM.MethodChips), nameof(RecurringEditVM.SetMethodCommand)) } }.Visible(nameof(RecurringEditVM.IsExpense)),
				Field("카드", Picker(nameof(RecurringEditVM.Cards), nameof(RecurringEditVM.Card))).Visible(nameof(RecurringEditVM.ShowCard)),
				Field("계좌", Picker(nameof(RecurringEditVM.Accounts), nameof(RecurringEditVM.Account))).Visible(nameof(RecurringEditVM.ShowAccount)),
				Field("받는 계좌", Picker(nameof(RecurringEditVM.Accounts), nameof(RecurringEditVM.ToAccount))).Visible(nameof(RecurringEditVM.IsTransfer)),
				new Label { Text = "주기", Style = Sty("Field") }, Chips(vm, nameof(RecurringEditVM.CycleChips), nameof(RecurringEditVM.SetCycleCommand)),
				Field("시작일 (첫 회차 날짜)", Date(nameof(RecurringEditVM.StartDate))),
				SwitchRow("끝나는 날 있음", nameof(RecurringEditVM.HasEnd)),
				Field("끝나는 날", Date(nameof(RecurringEditVM.EndDate))).Visible(nameof(RecurringEditVM.HasEnd)),
				SwitchRow("날짜가 되면 빠져나갔는지 물어보기", nameof(RecurringEditVM.AutoRecord), "[추가]·[아직]·[취소] 중 고름. 끄면 '다가오는 예정'에서 직접 [기록]을 눌러요"),
				SwitchRow("사용 중", nameof(RecurringEditVM.IsActive)),
				SwitchRow("지난 회차도 기록", nameof(RecurringEditVM.Backfill), "시작일이 과거일 때 그동안의 회차도 내역에 넣어요").Visible(nameof(RecurringEditVM.IsNew)),
				Field("메모 (선택)", Entry(nameof(RecurringEditVM.Memo))),
				M.Error(nameof(RecurringEditVM.Error)),
				M.DeleteButton(vm.DeleteCommand, nameof(RecurringEditVM.IsEdit), "이 고정 항목 삭제")
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════════════ 예산 ═══════════════════════════════
public partial class BudgetsVM : ObservableObject
{
	[ObservableProperty] private List<RowItem> _rows = new();
	public void Refresh()
	{
		var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		Rows = M.Data.Budgets.Select(b =>
		{
			var spent = M.Store.Query(m, m.AddMonths(1).AddDays(-1), b.Owner).Where(e => e.Type == EntryTypes.Expense && (b.Category == "전체" || e.Category == b.Category)).Sum(e => e.Amount);
			return new RowItem
			{
				Title = b.Category == "전체" ? "월 전체 예산" : b.Category, Badge = b.Owner, BadgeColor = AppState.OwnerColor(b.Owner),
				Sub = $"이번 달 {spent:N0}원 사용", Right = $"{b.Amount:N0}원",
				RightColor = Color.FromArgb(spent > b.Amount && b.Amount > 0 ? "#E2554F" : "#1F2A44"), Tag = b
			};
		}).ToList();
	}

	[RelayCommand]
	private async Task Add()
	{
		var owner = await Shell.Current.DisplayActionSheet("누구 예산?", "취소", null, Owners.All, Owners.Husband, Owners.Wife, Owners.Joint);
		if (owner is null or "취소") return;
		var cat = await Shell.Current.DisplayActionSheet("어떤 분류?", "취소", null, new[] { "전체" }.Concat(M.Data.ExpenseCategories).ToArray());
		if (cat is null or "취소") return;
		var amt = await Shell.Current.DisplayPromptAsync("예산", $"[{owner}] {cat} 한 달 예산 (원)", "저장", "취소", keyboard: Keyboard.Numeric);
		if (MoneyText.Parse(amt) is not decimal a || a <= 0) return;
		M.Data.Budgets.RemoveAll(b => b.Owner == owner && b.Category == cat);
		M.Data.Budgets.Add(new BudgetItem { Owner = owner, Category = cat, Amount = a });
		AppState.Save($"예산: [{owner}] {cat} {a:N0}원");
	}

	/// <summary>길게 눌러 끌어서 순서 바꾸기</summary>
	public void Move(RowItem a, RowItem b) { if (a.Tag is BudgetItem x && b.Tag is BudgetItem y) ReorderUI.MoveAndSave(M.Data.Budgets, x, y, "예산"); }

	[RelayCommand]
	private async Task Open(RowItem r)
	{
		if (r.Tag is not BudgetItem b) return;
		var act = await Shell.Current.DisplayActionSheet($"[{b.Owner}] {r.Title}", "닫기", "삭제", "금액 바꾸기");
		if (act == "금액 바꾸기")
		{
			var amt = await Shell.Current.DisplayPromptAsync("예산", "한 달 예산 (원)", "저장", "취소", keyboard: Keyboard.Numeric, initialValue: b.Amount.ToString("0"));
			if (MoneyText.Parse(amt) is decimal a && a > 0) { b.Amount = a; AppState.Save($"예산 수정: {r.Title} {a:N0}원"); }
		}
		else if (act == "삭제") { M.Data.Budgets.Remove(b); AppState.Save($"예산 삭제: {r.Title}"); }
	}
}

public static class BudgetsPage
{
	public static Page Create()
	{
		var vm = new BudgetsVM();
		var page = new VmPage("예산", vm, vm.Refresh);
		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(Pad(Hint("한 달 예산을 정하면 '한눈에'에서 얼마나 썼는지 보여줘요. 눌러서 금액을 바꾸거나 지울 수 있어요. 길게 눌러 끌면 순서를 바꿔요."), 16),
					Card(ReorderUI.Rows(nameof(BudgetsVM.Rows), vm.OpenCommand, vm.Move), Hint("예산이 없어요. + 로 추가하세요.").Visible($"{nameof(BudgetsVM.Rows)}.Count", invert: true))) },
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
}

// ═══════════════════════════════ 분류 ═══════════════════════════════
public partial class CategoriesVM : ObservableObject
{
	[ObservableProperty] private List<PickItem> _expense = new();
	[ObservableProperty] private List<PickItem> _income = new();
	public PickState Pick { get; }
	public CategoriesVM() { Pick = new PickState(DeleteChecked); }
	public void Refresh()
	{
		// Tag = 어느 목록인지 ("지출"/"수입")
		Expense = M.Data.ExpenseCategories.Select(c => new PickItem(new RowItem { Title = c, Tag = "지출" })).ToList();
		Income = M.Data.IncomeCategories.Select(c => new PickItem(new RowItem { Title = c, Tag = "수입" })).ToList();
		Pick.Attach(Expense.Concat(Income));
	}
	private static List<string> ListOf(PickItem p) => (string?)p.Row.Tag == "수입" ? M.Data.IncomeCategories : M.Data.ExpenseCategories;
	/// <summary>길게 눌러 끌어서 순서 바꾸기 (지출·수입 각 목록 안에서만)</summary>
	public void Move(PickItem a, PickItem b)
	{
		if ((string?)a.Row.Tag != (string?)b.Row.Tag) return;
		ReorderUI.MoveAndSave(ListOf(a), a.Title, b.Title, $"{a.Row.Tag} 분류");
	}
	[RelayCommand] private Task AddExpense() => AddTo(M.Data.ExpenseCategories, "지출");
	[RelayCommand] private Task AddIncome() => AddTo(M.Data.IncomeCategories, "수입");
	/// <summary>분류 누름: 선택 모드면 체크, 아니면 한 개 빼기</summary>
	[RelayCommand] private Task TapCategory(PickItem p) => Pick.Toggle(p) ? Task.CompletedTask : Remove(ListOf(p), p.Title);
	/// <summary>체크한 분류 한꺼번에 빼기 (한 개 삭제와 같은 방법 · 저장은 한 번)</summary>
	private async Task DeleteChecked(List<PickItem> items)
	{
		var names = items.Select(p => p.Title).ToHashSet();
		var used = M.Data.Entries.Count(e => names.Contains(e.Category));
		if (!await Shell.Current.DisplayAlert("분류 삭제", $"{items.Count}개를 삭제할까요?" + (used > 0 ? $"\n(이 분류로 적은 내역 {used}건은 그대로 남아요)" : ""), "삭제", "취소")) return;
		int n = items.Count(p => ListOf(p).Remove(p.Title));
		Pick.Active = false;
		if (n > 0) AppState.Save($"분류 삭제: {n}개");
	}
	private static async Task AddTo(List<string> list, string kind)
	{
		var n = (await Shell.Current.DisplayPromptAsync($"{kind} 분류 추가", "새 분류 이름", "추가", "취소"))?.Trim();
		if (string.IsNullOrEmpty(n) || list.Contains(n)) return;
		list.Add(n);
		AppState.Save($"{kind} 분류 추가: {n}");
	}
	private static async Task Remove(List<string> list, string c)
	{
		var used = M.Data.Entries.Count(e => e.Category == c);
		if (!await Shell.Current.DisplayAlert("분류 삭제", $"'{c}' 분류를 목록에서 뺄까요?" + (used > 0 ? $"\n(이 분류로 적은 내역 {used}건은 그대로 남아요)" : ""), "빼기", "취소")) return;
		list.Remove(c);
		AppState.Save($"분류 삭제: {c}");
	}
}

public static class CategoriesPage
{
	public static Page Create()
	{
		var vm = new CategoriesVM();
		var page = new VmPage("분류", vm, vm.Refresh);
		page.Content = new ScrollView
		{
			Content = Stack(
				Pad(Hint("분류를 누르면 목록에서 뺄 수 있어요. 길게 눌러 끌면 순서를 바꿔요. [선택]을 누르면 여러 개를 골라 한 번에 지울 수 있어요."), 16),
				PickUI.Bar(vm.Pick),
				Card(CardTitle("지출 분류"), PickUI.Chips(nameof(CategoriesVM.Expense), vm.TapCategoryCommand, vm.Move), Button("＋ 지출 분류 추가", "Small", vm.AddExpenseCommand)),
				Card(CardTitle("수입 분류"), PickUI.Chips(nameof(CategoriesVM.Income), vm.TapCategoryCommand, vm.Move), Button("＋ 수입 분류 추가", "Small", vm.AddIncomeCommand)))
		};
		return page;
	}
}
