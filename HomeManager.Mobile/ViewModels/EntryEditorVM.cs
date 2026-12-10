using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.ViewModels;

/// <summary>내역 입력/수정 (저장 규칙은 PC와 같은 EntryWriter)</summary>
public partial class EntryEditorVM : ObservableObject
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;
	private static string _lastMethod = PayMethods.Credit;
	private static string _lastCardId = "";

	private readonly LedgerEntry? _original;
	private string _recurringId = "";
	public bool IsEdit { get; }
	public Action<LedgerEntry>? BeforeSave { get; set; }
	public string? TitleOverride { get; set; }
	public string Title => TitleOverride ?? (IsEdit ? "내역 수정" : "내역 추가");
	/// <summary>화면 위 안내 (영수증으로 채웠을 때 무엇을 읽었는지)</summary>
	public string Notice { get; set; } = "";
	public bool HasNotice => Notice != "";
	public event Action? CloseRequested;

	[ObservableProperty] private string _type = EntryTypes.Expense;
	[ObservableProperty] private DateTime _date = DateTime.Today;
	[ObservableProperty] private string _owner = Owners.Husband;
	[ObservableProperty] private string _amountText = "";
	[ObservableProperty] private string _description = "";
	[ObservableProperty] private string _category = "";
	[ObservableProperty] private string _method = PayMethods.Credit;
	[ObservableProperty] private Opt? _card;
	[ObservableProperty] private Opt? _account;
	[ObservableProperty] private Opt? _toAccount;
	[ObservableProperty] private Opt? _toCard;
	[ObservableProperty] private string _installment = "일시불";
	[ObservableProperty] private bool _payImmediately;
	[ObservableProperty] private string _memo = "";
	// 메모는 접어 두고 '+ 메모 추가'를 누르거나 이미 메모가 있을 때만 보여 줌
	private bool _memoOpen;
	public bool ShowMemo => _memoOpen || !string.IsNullOrWhiteSpace(Memo);
	partial void OnMemoChanged(string value) => OnPropertyChanged(nameof(ShowMemo));
	[RelayCommand] private void OpenMemo() { _memoOpen = true; OnPropertyChanged(nameof(ShowMemo)); }
	[ObservableProperty] private string _error = "";

	public static readonly string[] Installments = { "일시불", "2개월", "3개월", "4개월", "5개월", "6개월", "10개월", "12개월", "18개월", "24개월", "36개월" };
	public string[] InstallmentList => Installments;

	public List<Chip> TypeChips => EntryTypes.List.Select(t => new Chip(t, t == Type, Color.FromArgb(t switch
		{ EntryTypes.Income => "#1E9E6A", EntryTypes.Expense => "#E2554F", _ => "#3D63DD" }))).ToList();
	public List<Chip> OwnerChips => Owners.List.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	public List<Chip> MethodChips => PayMethods.List.Select(m => new Chip(m, m == Method)).ToList();
	// 분류는 많이 쓴 것 먼저 8개만, "전체 보기"로 펼침 (스크롤 줄이기)
	private const int CategoryFold = 8;
	[ObservableProperty] private bool _showAllCategories;
	private List<string> OrderedCategories => EntryWriter.CategoriesByUse(Data, Type);
	public List<Chip> CategoryChips
	{
		get
		{
			var all = OrderedCategories;
			var shown = ShowAllCategories ? all : all.Take(CategoryFold).ToList();
			if (!string.IsNullOrEmpty(Category) && !shown.Contains(Category) && all.Contains(Category)) shown = shown.Append(Category).ToList();
			return shown.Select(c => new Chip(c, c == Category, Color.FromArgb("#1F2A44"))).ToList();
		}
	}
	public bool HasMoreCategories => OrderedCategories.Count > CategoryFold;
	public string MoreCategoriesText => ShowAllCategories ? "접기 ▴" : $"전체 보기 ({OrderedCategories.Count}) ▾";

	// 자주 쓰는 내역 (새로 쓸 때만): 누르면 내용·분류·금액·결제수단을 한 번에 채움
	private List<EntryWriter.QuickPick> _quick = new();
	public List<Chip> QuickChips => _quick.Select((q, i) => new Chip(q.Label, false, null, i.ToString())).ToList();
	public bool HasQuick => !IsEdit && _quick.Count > 0;
	private void LoadQuick()
	{
		_quick = IsEdit ? new() : EntryWriter.QuickPicks(Data, Type, Owner, 6);
		OnPropertyChanged(nameof(QuickChips)); OnPropertyChanged(nameof(HasQuick));
	}
	public List<Chip> DescriptionHints => string.IsNullOrWhiteSpace(Description) || IsEdit ? new() :
		Data.Entries.Where(e => e.Type == Type && e.Description != Description && e.Description.Contains(Description.Trim(), StringComparison.OrdinalIgnoreCase))
			.OrderByDescending(e => e.Date).Select(e => e.Description).Distinct().Take(5).Select(d => new Chip(d, false)).ToList();

	public List<Opt> Cards => Data.Cards.Where(c => !c.IsClosed && c.Kind == Method)
		.OrderByDescending(c => c.Owner == Owner).ThenBy(c => c.Owner).Select(Opt.Of).ToList();
	public List<Opt> CreditCards => Data.Cards.Where(c => !c.IsClosed && c.Kind == PayMethods.Credit)
		.OrderByDescending(c => c.Owner == Owner).Select(Opt.Of).ToList();
	public List<Opt> Accounts => new[] { Opt.None }.Concat(Data.Accounts.Where(a => !a.IsClosed)
		.OrderByDescending(a => a.Owner == Owner).ThenBy(a => Array.IndexOf(AccountKinds.List, a.Kind)).Select(Opt.Of)).ToList();

	private EntryInput Input => new()
	{
		Type = Type, Date = Date, Owner = Owner, Amount = MoneyText.Parse(AmountText) ?? 0,
		Category = Category, Description = Description, Memo = Memo, Method = Method,
		CardId = Card?.Id ?? "", AccountId = Account?.Id ?? "", ToAccountId = ToAccount?.Id ?? "", ToCardId = ToCard?.Id ?? "",
		Installment = int.TryParse(Installment.Replace("개월", ""), out var n) ? n : 0,
		PayImmediately = PayImmediately, RecurringId = _recurringId
	};

	public bool IsExpense => Type == EntryTypes.Expense;
	public bool IsTransfer => Type == EntryTypes.Transfer;
	public bool IsCardPayment => Type == EntryTypes.CardPayment;
	public bool ShowCard => EntryWriter.ShowCard(Input);
	public bool ShowAccount => !ShowCard;
	public bool ShowInstallment => EntryWriter.ShowInstallment(Input);
	public bool ShowPayNow => EntryWriter.ShowPayNow(Input);
	public bool ShowDescription => !IsCardPayment;
	public bool NoCards => ShowCard && Cards.Count == 0;
	public string AccountLabel => Type switch
	{
		EntryTypes.Income => "입금 계좌",
		EntryTypes.Transfer => "보내는 계좌",
		EntryTypes.CardPayment => "대금이 빠져나간 계좌",
		_ => Method == PayMethods.Cash ? "현금 지갑 (선택)" : "출금 계좌 (선택)"
	};
	public string MethodHint
	{
		get
		{
			if (IsCardPayment) return "카드대금은 지출로 세지 않아요 (카드로 쓸 때 이미 지출로 잡혔으니까요). 통장 잔액만 줄어요.";
			if (IsTransfer) return "이체는 지출/수입 합계에 들어가지 않고 계좌 잔액만 옮겨요.";
			if (!IsExpense) return "";
			var card = Store.FindCard(Card?.Id);
			return Method switch
			{
				PayMethods.Credit => "신용카드: 지금은 지출로만 잡히고, 통장에서는 결제일에 카드대금으로 빠져나가요." +
									 (card != null ? $" ({card.PaymentDay}일 결제 · {LedgerStore.BillingPeriodText(card)} 이용분)" : ""),
				PayMethods.Check => "체크카드: 연결 통장에서 바로 빠져나가요." +
									(card != null && !string.IsNullOrEmpty(card.LinkedAccountId) ? $" ({Store.AccountName(card.LinkedAccountId)})" : ""),
				_ => ""
			};
		}
	}
	public string BillHint
	{
		get
		{
			if (!IsCardPayment || EntryWriter.BillNear(Store, ToCard?.Id ?? "", Date) is not { } bill) return "";
			if (bill.Usage == 0) return $"{bill.PayDate:M월 d일} 결제분({bill.From:M.d}~{bill.To:M.d}) 기록된 사용액이 없어요.";
			return $"{bill.PayDate:M월 d일} 결제 예정 {bill.Remaining:N0}원 ({bill.From:M.d}~{bill.To:M.d} 이용 {bill.Usage:N0}원" +
				   (bill.Paid > 0 ? $", 이미 낸 금액 {bill.Paid:N0}원" : "") + ")";
		}
	}
	public List<EntryItem> BillEntries
	{
		get
		{
			if (!IsCardPayment || EntryWriter.BillNear(Store, ToCard?.Id ?? "", Date) is not { } b) return new();
			return Data.Entries.Where(e => e.Type == EntryTypes.Expense && e.CardId == b.Card.Id && e.Date.Date >= b.From && e.Date.Date <= b.To)
				.OrderByDescending(e => e.Date).Select(e => new EntryItem(e)).ToList();
		}
	}
	public string AmountPreview
	{
		get
		{
			var v = MoneyText.Parse(AmountText);
			if (v == null || v <= 0) return "";
			var n = Input.Installment;
			return $"{v:N0}원" + (ShowInstallment && n > 1 ? $"  (월 약 {Math.Round(v.Value / n, 0):N0}원 × {n}개월)" : "");
		}
	}

	public EntryEditorVM(LedgerEntry? entry, DateTime? date, string owner, bool isCopy = false)
	{
		if (entry != null)
		{
			_original = isCopy ? null : entry;
			IsEdit = !isCopy;
			_type = entry.Type; _date = entry.Date; _owner = entry.Owner; _amountText = entry.Amount == 0 ? "" : entry.Amount.ToString("N0");
			_description = entry.Description; _category = entry.Category;
			_method = string.IsNullOrEmpty(entry.Method) ? _lastMethod : entry.Method;
			_memo = entry.Memo; _recurringId = entry.RecurringId;
			_installment = entry.Installment > 1 ? $"{entry.Installment}개월" : "일시불";
			_payImmediately = Store.ImmediatePaymentOf(entry.Id) != null;
			_card = Cards.FirstOrDefault(c => c.Id == entry.CardId);
			_account = Accounts.FirstOrDefault(a => a.Id == entry.AccountId) ?? Opt.None;
			_toAccount = Accounts.FirstOrDefault(a => a.Id == entry.ToAccountId);
			_toCard = CreditCards.FirstOrDefault(c => c.Id == entry.ToCardId);
		}
		else
		{
			_date = date ?? DateTime.Today;
			_owner = owner == Owners.All ? AppState.Me : owner;
			_method = _lastMethod;
			_category = Data.ExpenseCategories.FirstOrDefault() ?? "";
			_card = Cards.FirstOrDefault(c => c.Id == _lastCardId) ?? Cards.FirstOrDefault();
			_account = Opt.None;
		}
		LoadQuick();
	}

	private void RefreshAll()
	{
		foreach (var p in new[] { nameof(TypeChips), nameof(OwnerChips), nameof(MethodChips), nameof(CategoryChips), nameof(Cards), nameof(CreditCards), nameof(Accounts),
								  nameof(IsExpense), nameof(IsTransfer), nameof(IsCardPayment), nameof(ShowCard), nameof(ShowAccount), nameof(ShowInstallment), nameof(ShowPayNow),
								  nameof(ShowDescription), nameof(NoCards), nameof(AccountLabel), nameof(MethodHint), nameof(BillHint), nameof(BillEntries), nameof(AmountPreview), nameof(HasMoreCategories), nameof(MoreCategoriesText) })
			OnPropertyChanged(p);
	}

	partial void OnTypeChanged(string value)
	{
		var cats = EntryWriter.CategoriesFor(Data, value);
		if (!cats.Contains(Category)) Category = cats.FirstOrDefault() ?? "";
		RefreshAll();
		if (value == EntryTypes.CardPayment && ToCard == null) ToCard = CreditCards.FirstOrDefault();
		ShowAllCategories = false; LoadQuick();
	}
	partial void OnMethodChanged(string value)
	{
		RefreshAll();
		if (ShowCard && (Card == null || !Cards.Any(c => c.Id == Card.Id))) Card = Cards.FirstOrDefault();
	}
	partial void OnOwnerChanged(string value) { RefreshAll(); LoadQuick(); }
	partial void OnShowAllCategoriesChanged(bool value) { OnPropertyChanged(nameof(CategoryChips)); OnPropertyChanged(nameof(MoreCategoriesText)); }
	partial void OnCategoryChanged(string value) => OnPropertyChanged(nameof(CategoryChips));
	partial void OnCardChanged(Opt? value) => OnPropertyChanged(nameof(MethodHint));
	partial void OnDateChanged(DateTime value) { OnPropertyChanged(nameof(BillHint)); OnPropertyChanged(nameof(BillEntries)); }
	partial void OnAmountTextChanged(string value) => OnPropertyChanged(nameof(AmountPreview));
	partial void OnInstallmentChanged(string value) => OnPropertyChanged(nameof(AmountPreview));
	partial void OnToCardChanged(Opt? value)
	{
		// 카드대금이면 결제 계좌 자동 선택
		var c = Store.FindCard(value?.Id);
		if (c != null && !string.IsNullOrEmpty(c.LinkedAccountId)) Account = Accounts.FirstOrDefault(a => a.Id == c.LinkedAccountId) ?? Account;
		if (c != null && !IsEdit && IsCardPayment) Owner = c.Owner;
		OnPropertyChanged(nameof(BillHint)); OnPropertyChanged(nameof(BillEntries));
	}
	partial void OnDescriptionChanged(string value)
	{
		OnPropertyChanged(nameof(DescriptionHints));
		if (IsEdit || string.IsNullOrWhiteSpace(value)) return;
		// 예전에 같은 내용으로 쓴 적이 있으면 분류/결제수단을 똑같이 맞춰줌 (PC와 같음)
		var prev = Data.Entries.Where(e => e.Type == Type && e.Description == value).OrderByDescending(e => e.Date).FirstOrDefault();
		if (prev == null) return;
		Category = prev.Category;
		if (Type == EntryTypes.Expense)
		{
			Method = prev.Method;
			if (Cards.FirstOrDefault(c => c.Id == prev.CardId) is { } pc) Card = pc;
		}
		if (Accounts.FirstOrDefault(a => a.Id == prev.AccountId) is { } pa) Account = pa;
	}

	[RelayCommand] private void SetType(string t) => Type = t;
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetMethod(string m) => Method = m;
	[RelayCommand] private void SetCategory(string c) => Category = c;
	[RelayCommand] private void PickDescription(string d) => Description = d;
	[RelayCommand] private void ToggleCategories() => ShowAllCategories = !ShowAllCategories;
	[RelayCommand] private void ApplyQuick(string idx)
	{
		if (!int.TryParse(idx, out var i) || i < 0 || i >= _quick.Count) return;
		var q = _quick[i];
		Description = q.Description; // 예전 내역으로 분류·결제수단이 먼저 맞춰지고
		Category = q.Category; AmountText = q.Amount.ToString("N0");
		if (IsExpense && !string.IsNullOrEmpty(q.Method))
		{
			Method = q.Method;
			if (Cards.FirstOrDefault(c => c.Id == q.CardId) is { } pc) Card = pc;
		}
		if (Accounts.FirstOrDefault(a => a.Id == q.AccountId) is { } pa) Account = pa;
		if (IsTransfer && Accounts.FirstOrDefault(a => a.Id == q.ToAccountId) is { } pt) ToAccount = pt;
	}
	[RelayCommand] private void SetDate(string s) => Date = s switch { "어제" => DateTime.Today.AddDays(-1), "그제" => DateTime.Today.AddDays(-2), _ => DateTime.Today };
	[RelayCommand] private void AddAmount(string s)
	{
		if (s == "C") { AmountText = ""; return; }
		var cur = MoneyText.Parse(AmountText) ?? 0;
		if (decimal.TryParse(s, out var add)) AmountText = (cur + add).ToString("N0");
	}
	[RelayCommand] private void UseBillAmount()
	{
		if (EntryWriter.BillNear(Store, ToCard?.Id ?? "", Date) is { Remaining: > 0 } b) AmountText = b.Remaining.ToString("N0");
	}

	/// <summary>저장 후 계속: 금액 칸에 다시 커서</summary>
	public event Action? FocusAmountRequested;

	[RelayCommand] private void Save() { if (Apply()) CloseRequested?.Invoke(); }
	[RelayCommand] private void SaveAndNew()
	{
		if (!Apply()) return;
		AmountText = ""; Description = ""; Memo = ""; Installment = "일시불"; Error = ""; LoadQuick();
		_memoOpen = false; OnPropertyChanged(nameof(ShowMemo));
		FocusAmountRequested?.Invoke();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_original == null) return;
		if (!await Shell.Current.DisplayAlert("삭제", $"'{EntryWriter.Label(_original)}' 내역을 지울까요?\n(지운 뒤에도 되돌리기로 살릴 수 있어요)", "지우기", "취소")) return;
		var cur = Current();
		if (cur == null) { CloseRequested?.Invoke(); return; }   // 동기화로 이미 지워짐
		EntryWriter.Delete(Store, cur);
		AppState.Save($"삭제: {EntryWriter.Label(cur)}");
		CloseRequested?.Invoke();
	}

	/// <summary>고치는 내역을 지금 가계부 데이터에서 Id로 찾음 (다시 읽혔을 수 있어서)</summary>
	private LedgerEntry? Current() => _original == null ? null
		: Store.Data.Entries.Contains(_original) ? _original : Store.Data.Entries.FirstOrDefault(x => x.Id == _original.Id);

	private bool Apply()
	{
		var input = Input;
		if (EntryWriter.Validate(input) is { } err) { Error = err; return false; }
		bool isNew = _original == null;
		// 편집 중에 동기화로 가계부를 다시 읽었으면 _original은 옛 객체 → Id로 지금 데이터에서 다시 찾기 (안 그러면 수정이 저장 안 됨)
		var cur = Current();
		if (!isNew && cur == null) { Error = "다른 기기에서 이 내역이 지워졌어요. 닫고 다시 적어 주세요."; return false; }
		var e = EntryWriter.Apply(Store, cur, input, BeforeSave);
		BeforeSave = null; _recurringId = "";
		if (IsExpense) { _lastMethod = Method; if (ShowCard) _lastCardId = Card?.Id ?? ""; }
		AppState.Save($"{(isNew ? "추가" : "수정")}: {EntryWriter.Label(e)}");
		if (Store.LastError != null) { Error = Store.LastError; return false; }
		return true;
	}
}
