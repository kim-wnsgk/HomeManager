using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Services;
using HomeManager.Wedding;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

// ═══════════════════════ 결혼 준비 (결혼가계부 · 혼수준비부 · 신행부) ═══════════════════════
// PC(WeddingView)·맥(WeddingDesk)과 같은 wedding.json · 같은 규칙(WeddingLogic)

public partial class WeddingVM : ObservableObject
{
	private static LifeStore<WeddingData>? _store;
	/// <summary>폰·맥 화면이 같이 쓰는 저장소</summary>
	public static LifeStore<WeddingData> Store => _store ??= new(WeddingBooks.FileName);
	private static WeddingData Data => Store.Data;

	public string Book { get; }
	public string Title => WeddingBooks.Title(Book);
	public string Help => WeddingBooks.Help(Book);
	public bool IsHoneymoon => Book == WeddingBooks.Honeymoon;
	public bool IsWedding => Book == WeddingBooks.Wedding;
	public string DateLabel => IsHoneymoon ? "출발일" : "결혼식 날";

	[ObservableProperty] private List<Section> _groups = new();
	[ObservableProperty] private string _statusFilter = "전체";
	[ObservableProperty] private string _expectedText = "";
	[ObservableProperty] private string _paidText = "";
	[ObservableProperty] private string _remainText = "";
	[ObservableProperty] private string _budgetLeftText = "";
	[ObservableProperty] private Color _budgetLeftColor = Color.FromArgb("#6B7280");
	[ObservableProperty] private string _incomeText = "";
	[ObservableProperty] private string _progressText = "";
	[ObservableProperty] private double _progress;
	[ObservableProperty] private string _ddayText = "";
	[ObservableProperty] private string _emptyText = "";
	// 예산·날짜 정하기
	[ObservableProperty] private bool _showSetup;
	[ObservableProperty] private string _budgetIn = "";
	[ObservableProperty] private bool _hasMainDate;
	[ObservableProperty] private DateTime _mainDate = DateTime.Today.AddMonths(3);
	[ObservableProperty] private bool _hasEndDate;
	[ObservableProperty] private DateTime _endDate = DateTime.Today.AddMonths(3).AddDays(6);
	[ObservableProperty] private string _place = "";

	// 한눈에 보기: 누가 얼마나 · 어떤 카드·계좌로 (PC·맥과 같은 WeddingSummary)
	private static bool _overviewOpen, _overviewAllMode;
	[ObservableProperty] private bool _showOverview = _overviewOpen;
	[ObservableProperty] private bool _overviewAll = _overviewAllMode;
	[ObservableProperty] private List<Section> _overviewSections = new();
	[ObservableProperty] private string _overviewHead = "";
	public string OverviewButton => ShowOverview ? "누가·어떤 카드로 냈나 ▴" : "누가·어떤 카드로 냈나 ▾";
	public List<Chip> ScopeChips => new[] { new Chip("이 장부", !OverviewAll, null, "False"), new Chip("세 장부 합쳐서", OverviewAll, null, "True") }.ToList();
	partial void OnShowOverviewChanged(bool value) { _overviewOpen = value; OnPropertyChanged(nameof(OverviewButton)); }
	partial void OnOverviewAllChanged(bool value) { _overviewAllMode = value; OnPropertyChanged(nameof(ScopeChips)); RefreshOverview(); }
	[RelayCommand] private void ToggleOverview() => ShowOverview = !ShowOverview;
	[RelayCommand] private void SetScope(string v) => OverviewAll = v == "True";
	[RelayCommand] private void Noop(object? _) { }
	private void RefreshOverview()
	{
		var items = WeddingSummary.Items(Data, OverviewAll ? null : Book);
		OverviewHead = $"지출 {items.Count}개 · 낸 돈 {items.Sum(i => i.Paid):N0}원 · 남은 돈 {items.Sum(i => i.Remaining):N0}원";
		var people = WeddingSummary.ByPerson(items).Select(p => new RowItem
		{
			Title = p.Who, Sub = p.CountText, Right = p.PaidText, RightSub = p.RemainText,
			RightColor = Color.FromArgb("#1F2A44"),
		});
		var pays = WeddingSummary.ByPay(AppState.Store, items).Select(p => new RowItem
		{
			Icon = p.Icon?.Text ?? "", IconBg = p.Icon == null ? null : Color.FromArgb(p.Icon.Bg), IconFg = p.Icon == null ? Colors.White : Color.FromArgb(p.Icon.Fg),
			Title = p.Text, Sub = string.Join(" · ", new[] { p.Owner, p.Sub, p.CountText }.Where(x => x != "")), Right = p.PaidText,
			RightColor = Color.FromArgb("#1F2A44"),
		});
		var owners = WeddingSummary.OwnerLine(AppState.Store, items);
		OverviewSections = new List<Section> { new("누가 얼마나 냈나", people), new("어떤 카드·계좌로 냈나", pays) };
		OwnerLine = owners;
	}
	[ObservableProperty] private string _ownerLine = "";

	public List<Chip> StatusChips => new[] { "전체" }.Concat(WeddingBooks.Statuses(Book)).Select(s => new Chip(s, s == StatusFilter)).ToList();
	partial void OnStatusFilterChanged(string value) { OnPropertyChanged(nameof(StatusChips)); Refresh(); }

	public WeddingVM(string book) => Book = book;

	public void Refresh()
	{
		Store.ReloadIfChanged();
		var cats = WeddingCategories.List(Data, Book);   // 사용자가 편집한 분류 순서
		int Ord(string c) { var k = Array.IndexOf(cats, c); return k < 0 ? 999 : k; }
		var all = Data.Items.Where(i => i.Book == Book).ToList();
		var shown = all.Where(i => StatusFilter == "전체" || i.Status == StatusFilter).ToList();
		Groups = shown.GroupBy(i => i.Category).OrderBy(g => Ord(g.Key)).ThenBy(g => g.Key)
			.Select(g => new Section(g.Key,
				g.OrderBy(WeddingLogic.SortDate).ThenBy(i => i.CreatedAt).Select(Row),
				g.All(i => i.IsIncome) ? $"+{g.Sum(i => i.Amount):N0}원" : $"{g.Where(i => !i.IsIncome).Sum(i => i.Amount):N0}원"))
			.ToList();
		EmptyText = all.Count == 0 ? $"아직 항목이 없어요. 아래 ＋ 버튼으로 추가해 보세요 (예: {WeddingLogic.Example(Book)})"
			: shown.Count == 0 ? $"'{StatusFilter}' 상태인 항목이 없어요" : "";

		RefreshOverview();
		var t = WeddingLogic.Totals(Data, Book);
		ExpectedText = $"{t.Expected:N0}원";
		PaidText = $"{t.Paid:N0}원";
		RemainText = $"{t.Remaining:N0}원";
		BudgetLeftText = t.BookBudget <= 0 ? "예산을 정하면 남은 예산이 보여요"
			: t.BudgetLeft >= 0 ? $"예산 {t.BookBudget:N0}원 중 {t.BudgetLeft:N0}원 남음" : $"예산보다 {-t.BudgetLeft:N0}원 초과 ⚠";
		BudgetLeftColor = t.BookBudget > 0 && t.BudgetLeft < 0 ? Col("Expense") : Col("Sub");
		IncomeText = IsWedding && t.Income > 0 ? $"받은 축의금·지원 +{t.Income:N0}원" : "";
		Progress = t.Progress;
		ProgressText = t.Count == 0 ? "" : $"{WeddingBooks.DoneStatus(Book)} {t.Done} / {t.Count}개";

		var main = IsHoneymoon ? Data.HoneymoonStart : Data.WeddingDate;
		DdayText = main is { } md ? $"{(IsHoneymoon ? "출발" : "결혼식")} {WeddingLogic.DDay(md)}" : "";
		if (!ShowSetup)
		{
			BudgetIn = t.BookBudget > 0 ? $"{t.BookBudget:N0}" : "";
			HasMainDate = main != null; if (main is { } m) MainDate = m;
			HasEndDate = Data.HoneymoonEnd != null; if (Data.HoneymoonEnd is { } e) EndDate = e;
			Place = Data.HoneymoonPlace;
		}
	}

	private static RowItem Row(WeddingItem i)
	{
		var s = WeddingBooks.Statuses(i.Book);
		var done = i.Status == s[^1];
		var dday = WeddingLogic.DueDDay(i);
		var ic = WeddingPay.IconOf(AppState.Store, i);   // 어떤 카드·계좌로 냈는지 은행 아이콘
		return new RowItem
		{
			Icon = ic?.Text ?? "", IconBg = ic == null ? null : Color.FromArgb(ic.Bg), IconFg = ic == null ? Colors.White : Color.FromArgb(ic.Fg),
			Badge = i.Status, BadgeColor = Color.FromArgb(done ? "#2E9E6A" : i.Status == s[0] ? "#9AA3AF" : "#3B6FE0"),
			Title = i.Name,
			Sub = string.Join(" · ", new[] { WeddingLogic.SubLine(i), dday }.Where(x => x != "")),
			Right = i.Amount > 0 ? (i.IsIncome ? $"+{i.Amount:N0}원" : $"{i.Amount:N0}원") : "",
			RightColor = Color.FromArgb(i.IsIncome ? "#16A34A" : "#1F2A44"),
			RightSub = WeddingLogic.MoneyLine(i),
			Tag = i
		};
	}

	[RelayCommand] private void SetStatusFilter(string s) => StatusFilter = s;
	[RelayCommand] private void ToggleSetup() { ShowSetup = !ShowSetup; if (!ShowSetup) Refresh(); }
	[RelayCommand] private Task Add() => VmPage.Push(WeddingEditPage.Create(Book, null));
	[RelayCommand] private Task EditCategories() => VmPage.Push(WeddingCategoryPage.Create(Book));

	[RelayCommand]
	private void SaveSetup()
	{
		var b = MoneyText.Parse(BudgetIn ?? "");
		if (!string.IsNullOrWhiteSpace(BudgetIn) && b == null) { Toast.Show("예산은 숫자로 적어 주세요 (예: 3000만)"); return; }
		if (b is > 0) Data.Budgets[Book] = b.Value; else Data.Budgets.Remove(Book);
		if (IsHoneymoon)
		{
			Data.HoneymoonStart = HasMainDate ? MainDate.Date : null;
			Data.HoneymoonEnd = HasEndDate ? EndDate.Date : null;
			Data.HoneymoonPlace = (Place ?? "").Trim();
		}
		else Data.WeddingDate = HasMainDate ? MainDate.Date : null;
		Store.Save($"{Title} 예산·날짜");
		ShowSetup = false;
		Refresh();
		Toast.Show("저장했어요 ✔");
	}

	/// <summary>줄 누름: 다음 단계 / 수정 / 지우기</summary>
	[RelayCommand]
	private async Task Tap(RowItem r)
	{
		if (r.Tag is not WeddingItem i) return;
		var s = WeddingBooks.Statuses(i.Book);
		var next = s[(Array.IndexOf(s, i.Status) + 1) % s.Length];
		var a = await Shell.Current.DisplayActionSheet(i.Name, "닫기", "지우기", $"'{next}'(으)로 바꾸기", "수정");
		if (a == "수정") await VmPage.Push(WeddingEditPage.Create(Book, i));
		else if (a == "지우기") Delete(i);
		else if (a?.EndsWith("바꾸기") == true)
		{
			var snap = Snapshot();
			WeddingLogic.Advance(i);
			Store.Save($"{Title} 상태: {i.Name} → {i.Status}");
			Refresh();
			Toast.Show($"'{i.Name}' → {i.Status}", "되돌리기", () => Restore(snap));
		}
	}

	private void Delete(WeddingItem i)
	{
		var snap = Snapshot();
		Data.Items.Remove(i);
		Store.Save($"{Title} 삭제: {i.Name}");
		Refresh();
		Toast.Show($"'{i.Name}' 지웠어요", "되돌리기", () => Restore(snap));
	}

	internal static string Snapshot() => System.Text.Json.JsonSerializer.Serialize(Data);
	internal void Restore(string json)
	{
		var old = System.Text.Json.JsonSerializer.Deserialize<WeddingData>(json);
		if (old == null) return;
		Data.Items = old.Items; Data.Budgets = old.Budgets; Data.WeddingDate = old.WeddingDate;
		Data.HoneymoonStart = old.HoneymoonStart; Data.HoneymoonEnd = old.HoneymoonEnd; Data.HoneymoonPlace = old.HoneymoonPlace;
		Store.Save($"{Title} 되돌리기");
		MainThread.BeginInvokeOnMainThread(Refresh);
	}
}

public static class WeddingPage
{
	public static Page Create(string book)
	{
		var vm = new WeddingVM(book);
		var page = new VmPage(vm.Title, vm, vm.Refresh);

		// ── 요약 카드: D-day · 예상 총액 · 낸 돈 / 남은 돈 · 예산 ──
		var dday = new Border
		{
			BackgroundColor = Color.FromArgb("#FDECEF"), StrokeThickness = 0, Padding = new Thickness(10, 4),
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center,
			Content = Bound(nameof(WeddingVM.DdayText), 13, true, "Expense")
		}.Visible(nameof(WeddingVM.DdayText));
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		head.Add(new VerticalStackLayout { Children = { Text("예상 총액", 12.5, color: "Sub"), Bound(nameof(WeddingVM.ExpectedText), 24, true) } });
		head.Add(dday, 1);

		Grid Stat(string label, string path, string color)
		{
			var g = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) } };
			g.Add(Text(label, 12, color: "Sub"), 0, 0); g.Add(Bound(path, 16, true, color), 0, 1);
			return g;
		}
		var stats = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, Margin = new Thickness(0, 10, 0, 4) };
		stats.Add(Stat("낸 돈", nameof(WeddingVM.PaidText), "Text"), 0);
		stats.Add(Stat("앞으로 낼 돈", nameof(WeddingVM.RemainText), "Expense"), 1);

		var bar = new ProgressBar { ProgressColor = Col("Brand"), HeightRequest = 6, Margin = new Thickness(0, 6, 0, 0) };
		bar.SetBinding(ProgressBar.ProgressProperty, nameof(WeddingVM.Progress));
		var budgetLeft = Bound(nameof(WeddingVM.BudgetLeftText), 12.5);
		budgetLeft.SetBinding(Label.TextColorProperty, nameof(WeddingVM.BudgetLeftColor));
		var income = Bound(nameof(WeddingVM.IncomeText), 13, true); income.TextColor = Color.FromArgb("#16A34A");
		income.Visible(nameof(WeddingVM.IncomeText));

		// ── 예산·날짜 정하기 (접었다 폈다) ──
		var setupBtn = new Button { Text = "예산·날짜 정하기 ▾", Style = Sty("Small"), BackgroundColor = Colors.Transparent, HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(0), Command = vm.ToggleSetupCommand };
		var mainDate = Date(nameof(WeddingVM.MainDate)).Visible(nameof(WeddingVM.HasMainDate));
		var setup = new VerticalStackLayout
		{
			Spacing = 2,
			Children =
			{
				Field("전체 예산 (원)", Money(nameof(WeddingVM.BudgetIn), "예: 3000만")),
				SwitchRow(vm.DateLabel + " 정하기", nameof(WeddingVM.HasMainDate)),
				Box(mainDate).Visible(nameof(WeddingVM.HasMainDate)),
			}
		};
		if (vm.IsHoneymoon)
		{
			setup.Children.Add(SwitchRow("돌아오는 날 정하기", nameof(WeddingVM.HasEndDate)));
			setup.Children.Add(Box(Date(nameof(WeddingVM.EndDate))).Visible(nameof(WeddingVM.HasEndDate)));
			setup.Children.Add(Field("어디로", Entry(nameof(WeddingVM.Place), "예: 발리")));
		}
		setup.Children.Add(new Button { Text = "저장", Style = Sty("Primary"), Margin = new Thickness(0, 8, 0, 0), Command = vm.SaveSetupCommand });
		setup.Visible(nameof(WeddingVM.ShowSetup));

		// ── 한눈에 보기 (접었다 폈다): 누가 얼마나 · 어떤 카드·계좌로 ──
		var ovBtn = new Button { Style = Sty("Small"), BackgroundColor = Colors.Transparent, HorizontalOptions = LayoutOptions.Start, Padding = new Thickness(0), Command = vm.ToggleOverviewCommand };
		ovBtn.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(WeddingVM.OverviewButton));
		var ownerLine = Bound(nameof(WeddingVM.OwnerLine), 12, color: "Sub"); ownerLine.Visible(nameof(WeddingVM.OwnerLine));
		var ovBody = new VerticalStackLayout
		{
			Spacing = 4,
			Children =
			{
				Pad(Chips(vm, nameof(WeddingVM.ScopeChips), nameof(WeddingVM.SetScopeCommand)), 12, 0, 0),
				Pad(Bound(nameof(WeddingVM.OverviewHead), 12.5, color: "Sub"), 16, 0, 0),
				Pad(ownerLine, 16, 0, 0),
				Sections(nameof(WeddingVM.OverviewSections), vm.NoopCommand),
			}
		}.Visible(nameof(WeddingVM.ShowOverview));

		// 항목 안내 + 분류 편집 버튼
		var tapHint = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		var hintLabel = Hint("항목을 누르면 다음 단계로 바꾸거나 고칠 수 있어요."); hintLabel.VerticalOptions = LayoutOptions.Center;
		tapHint.Add(hintLabel, 0);
		tapHint.Add(new Button { Text = "분류 편집 ›", Style = Sty("Small"), BackgroundColor = Colors.Transparent, Padding = new Thickness(6, 0, 0, 0), VerticalOptions = LayoutOptions.Center, Command = vm.EditCategoriesCommand }, 1);

		var empty = Bound(nameof(WeddingVM.EmptyText), 13.5, color: "Sub");
		empty.HorizontalTextAlignment = TextAlignment.Center; empty.Margin = new Thickness(24, 24);
		empty.Visible(nameof(WeddingVM.EmptyText));

		page.Content = new Grid
		{
			Children =
			{
				new ScrollView
				{
					Content = Stack(
						Pad(Hint(vm.Help), 16, 2, 2),
						Card(head, stats, budgetLeft, income, bar, BoundHint(nameof(WeddingVM.ProgressText)), setupBtn, setup, ovBtn),
						Pad(ovBody, 0, 0, 4),
						Pad(Chips(vm, nameof(WeddingVM.StatusChips), nameof(WeddingVM.SetStatusFilterCommand)), 12, 2, 0),
						Pad(tapHint, 16, 0, 0),
						empty,
						Sections(nameof(WeddingVM.Groups), vm.TapCommand))
				},
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
}

// ── 항목 추가·수정 ──
public partial class WeddingEditVM : ObservableObject
{
	private readonly WeddingItem? _item;
	public string Book { get; }
	public bool IsEdit => _item != null;
	public string NameHint => "예: " + WeddingLogic.Example(Book);
	public string DateLabel => WeddingLogic.DateLabel(Book);
	public bool HasContract => WeddingLogic.HasContract(Book);
	public string PriceLabel => Book == WeddingBooks.Honeymoon ? "결제 금액" : Book == WeddingBooks.Dowry ? "산 가격" : "계약 금액";

	[ObservableProperty] private string _category = "";
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _vendor = "";
	[ObservableProperty] private string _remain = "";   // 앞으로 낼 돈 (수입이면 받는 돈)
	public string RemainLabel => WeddingLogic.RemainLabel(IsIncome);
	public string MoneyHint => WeddingLogic.MoneyHint(IsIncome, M(Paid), M(Remain));
	partial void OnRemainChanged(string value) => OnPropertyChanged(nameof(MoneyHint));
	partial void OnPaidChanged(string value) => OnPropertyChanged(nameof(MoneyHint));
	[ObservableProperty] private string _paid = "";
	[ObservableProperty] private string _paidBy = "공동";
	[ObservableProperty] private string _status = "";
	[ObservableProperty] private bool _hasDate;
	[ObservableProperty] private DateTime _date = DateTime.Today;
	[ObservableProperty] private bool _hasContractDate;
	[ObservableProperty] private DateTime _contractDate = DateTime.Today;
	[ObservableProperty] private string _memo = "";
	// 결제: 우리 카드·계좌 한 목록 (가계부 목록을 읽기만, 가계부 내역엔 안 들어감)
	public List<Opt> PayChoices { get; } = WeddingPay.AllChoices(AppState.Store)
		.Select(c => new Opt(c.Key, c.Text, c.Owner, "", c.Group) { Icon = c.Icon }).ToList();
	[ObservableProperty] private Opt? _pay;

	private static WeddingData Data => WeddingVM.Store.Data;
	private const string EditCats = "\u0001분류편집";   // "+ 분류" 칩 값
	public bool IsIncome => WeddingCategories.IsIncome(Data, Book, Category);
	public bool NotIncome => !IsIncome;
	/// <summary>분류 칩 (편집한 목록 + 지금 분류가 목록에 없으면 그것도) + 끝에 "+ 분류"</summary>
	public List<Chip> CategoryChips
	{
		get
		{
			var cats = WeddingCategories.List(Data, Book).ToList();
			if (Category != "" && !cats.Contains(Category)) cats.Add(Category);
			return cats.Select(c => new Chip(c, c == Category)).Append(new Chip("+ 분류", false, null, EditCats)).ToList();
		}
	}
	/// <summary>분류 편집에서 돌아왔을 때: 칩·수입 여부 다시, 고른 분류가 없어졌으면 맞춤</summary>
	public void RefreshCategories()
	{
		var cats = WeddingCategories.List(Data, Book);
		if (!cats.Contains(Category))
		{
			if (_item != null && _item.Category != Category && cats.Contains(_item.Category)) Category = _item.Category;   // 이름 바뀜·지워져 옮겨짐
			else if (_item == null) Category = cats[0];
		}
		OnCategoryChanged(Category);
	}
	public List<Chip> StatusChips => WeddingBooks.Statuses(Book).Select(s => new Chip(s, s == Status)).ToList();
	public List<Chip> PayerChips => WeddingBooks.Payers.Select(p => new Chip(p, p == PaidBy)).ToList();
	partial void OnCategoryChanged(string value) { OnPropertyChanged(nameof(CategoryChips)); OnPropertyChanged(nameof(IsIncome)); OnPropertyChanged(nameof(NotIncome)); OnPropertyChanged(nameof(RemainLabel)); OnPropertyChanged(nameof(MoneyHint)); }
	partial void OnStatusChanged(string value) => OnPropertyChanged(nameof(StatusChips));
	partial void OnPaidByChanged(string value) => OnPropertyChanged(nameof(PayerChips));

	public WeddingEditVM(string book, WeddingItem? item)
	{
		Book = book; _item = item;
		Pay = PayChoices[0];
		if (item == null) { Category = WeddingCategories.List(Data, book)[0]; Status = WeddingBooks.FirstStatus(book); return; }
		Category = item.Category; Name = item.Name; Vendor = item.Vendor;
		(Paid, Remain) = WeddingLogic.MoneyInputs(item);
		PaidBy = item.PaidBy; Status = item.Status; HasDate = item.Date != null; Date = item.Date ?? DateTime.Today; Memo = item.Memo;
		HasContractDate = item.ContractDate != null; ContractDate = item.ContractDate ?? DateTime.Today;
		Pay = PayChoices.FirstOrDefault(o => o.Id == WeddingPay.ChoiceOf(WeddingPay.AllChoices(AppState.Store), item).Key);
	}

	[RelayCommand]
	private async Task SetCategory(string c)
	{
		if (c == EditCats) { await VmPage.Push(WeddingCategoryPage.Create(Book)); return; }
		Category = c;
	}
	[RelayCommand] private void SetStatus(string s) => Status = s;
	[RelayCommand] private void SetPaidBy(string p) => PaidBy = p;

	private static decimal? M(string? s) => string.IsNullOrWhiteSpace(s) ? 0 : MoneyText.Parse(s);

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrWhiteSpace(Name)) { Toast.Show("이름을 적어 주세요 (" + NameHint + ")"); return; }
		decimal? r = M(Remain), pd = M(Paid);
		if (r == null || pd == null) { Toast.Show("금액은 숫자로 적어 주세요 (예: 150만)"); return; }
		var title = WeddingBooks.Title(Book);
		var snap = WeddingVM.Snapshot();
		var isNew = _item == null;
		var i = _item ?? new WeddingItem { Book = Book };
		i.Category = Category; i.Name = Name; i.Vendor = Vendor ?? ""; WeddingLogic.ApplyMoney(i, IsIncome, pd.Value, r.Value);
		i.PaidBy = PaidBy; i.Status = Status; i.Date = HasDate ? Date.Date : null; i.ContractDate = HasContract && HasContractDate ? ContractDate.Date : null; i.Memo = (Memo ?? "").Trim();
		WeddingPay.Apply(i, Pay?.Id);
		WeddingLogic.FixUp(i, WeddingVM.Store.Data);
		if (isNew) WeddingVM.Store.Data.Items.Add(i);
		WeddingVM.Store.Save($"{title} {(isNew ? "추가" : "수정")}: {i.Name}");
		await VmPage.Pop();
		var undo = new WeddingVM(Book);
		Toast.Show(isNew ? $"'{i.Name}' 추가했어요 ✔" : $"'{i.Name}' 고쳤어요 ✔", "되돌리기", () => undo.Restore(snap));
		AppState.RaiseChanged();
	}

	[RelayCommand]
	private async Task Delete()
	{
		if (_item == null) return;
		if (!await Shell.Current.DisplayAlert("지우기", $"'{_item.Name}'을(를) 지울까요?", "지우기", "취소")) return;
		var snap = WeddingVM.Snapshot();
		WeddingVM.Store.Data.Items.Remove(_item);
		WeddingVM.Store.Save($"{WeddingBooks.Title(Book)} 삭제: {_item.Name}");
		await VmPage.Pop();
		var undo = new WeddingVM(Book);
		Toast.Show($"'{_item.Name}' 지웠어요", "되돌리기", () => undo.Restore(snap));
		AppState.RaiseChanged();
	}
}

public static class WeddingEditPage
{
	public static Page Create(string book, WeddingItem? item)
	{
		var vm = new WeddingEditVM(book, item);
		var page = new VmPage(item == null ? $"{WeddingBooks.Title(book)} · 새 항목" : "항목 고치기", vm, vm.RefreshCategories);
		var paidRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10 };
		paidRow.Add(Field(WeddingLogic.PaidLabel, Money(nameof(WeddingEditVM.Paid))).Visible(nameof(WeddingEditVM.NotIncome)), 0);
		var remainLabel = new Label { Style = Sty("Field") };
		remainLabel.SetBinding(Label.TextProperty, nameof(WeddingEditVM.RemainLabel));
		paidRow.Add(new VerticalStackLayout { Children = { remainLabel, Box(Money(nameof(WeddingEditVM.Remain))) } }, 1);
		var moneyHint = new Label { Style = Sty("SubText") };
		moneyHint.SetBinding(Label.TextProperty, nameof(WeddingEditVM.MoneyHint));
		var content = new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20), Spacing = 2,
			Children =
			{
				new Label { Text = "분류", Style = Sty("Field") }, Chips(vm, nameof(WeddingEditVM.CategoryChips), nameof(WeddingEditVM.SetCategoryCommand)),
				Field("이름", Entry(nameof(WeddingEditVM.Name), vm.NameHint)),
				Field("업체 · 어디서", Entry(nameof(WeddingEditVM.Vendor), "선택")),
				paidRow,
				moneyHint,
				new Label { Text = "누가", Style = Sty("Field") }, Chips(vm, nameof(WeddingEditVM.PayerChips), nameof(WeddingEditVM.SetPaidByCommand)),
				Field("결제 (우리 카드·계좌)", Picker(nameof(WeddingEditVM.PayChoices), nameof(WeddingEditVM.Pay), title: "카드·계좌 선택")),
				new Label { Text = "상태", Style = Sty("Field") }, Chips(vm, nameof(WeddingEditVM.StatusChips), nameof(WeddingEditVM.SetStatusCommand)),
				SwitchRow("계약일 정하기", nameof(WeddingEditVM.HasContractDate)).Visible(nameof(WeddingEditVM.HasContract)),
				Box(Date(nameof(WeddingEditVM.ContractDate))).Visible(nameof(WeddingEditVM.HasContractDate)),
				SwitchRow(vm.DateLabel + " 정하기", nameof(WeddingEditVM.HasDate)),
				Box(Date(nameof(WeddingEditVM.Date))).Visible(nameof(WeddingEditVM.HasDate)),
				Field("메모", Editor(nameof(WeddingEditVM.Memo), "선택", 70)),
			}
		};
		var save = Button(item == null ? "추가" : "저장", "Primary", vm.SaveCommand);
		page.Content = item == null ? WithBottomBar(content, save)
			: WithBottomBar(content, new Button { Text = "지우기", Style = Sty("Secondary"), TextColor = Col("Expense"), Command = vm.DeleteCommand }, save);
		return page;
	}
}

// ═══════════════════════ 통장 내역 (PC·맥과 같은 LedgerStore.AccountStatement) ═══════════════════════
public partial class AccountStatementVM : ObservableObject
{
	public HomeManager.Transaction.Models.AccountInfo Account { get; }
	[ObservableProperty] private string _period = HomeManager.Transaction.Services.StatementPeriods.Default;
	[ObservableProperty] private string _search = "";
	[ObservableProperty] private List<Section> _groups = new();
	[ObservableProperty] private string _summary = "";
	[ObservableProperty] private string _balanceText = "";
	[ObservableProperty] private string _openingText = "";
	[ObservableProperty] private bool _isEmpty;
	public List<Chip> PeriodChips => HomeManager.Transaction.Services.StatementPeriods.List.Select(p => new Chip(p, p == Period)).ToList();
	partial void OnPeriodChanged(string value) { OnPropertyChanged(nameof(PeriodChips)); Refresh(); }
	partial void OnSearchChanged(string value) => Refresh();

	public AccountStatementVM(HomeManager.Transaction.Models.AccountInfo a) => Account = a;

	public void Refresh()
	{
		var S = AppState.Store;
		var shown = HomeManager.Transaction.Services.StatementPeriods.Filter(S.AccountStatement(Account), Period, Search);
		Groups = shown.GroupBy(l => new DateTime(l.Entry.Date.Year, l.Entry.Date.Month, 1))
			.Select(g => new Section($"{g.Key:yyyy년 M월}", g.Select(l => new RowItem
			{
				Title = l.Text,
				Sub = $"{l.Entry.Date:M.d (ddd)}" + (string.IsNullOrWhiteSpace(l.Entry.Memo) ? "" : $" · {l.Entry.Memo}"),
				Right = l.Delta > 0 ? $"+{l.Delta:N0}" : l.Delta < 0 ? $"-{-l.Delta:N0}" : "0",
				RightColor = l.Delta > 0 ? Color.FromArgb("#16A34A") : l.Delta < 0 ? Color.FromArgb("#E5484D") : Col("Sub"),
				RightSub = $"잔액 {l.Balance:N0}",
				Tag = l.Entry
			}), $"{g.Sum(l => l.Delta):+#,0;-#,0;0}원")).ToList();
		IsEmpty = shown.Count == 0;
		Summary = HomeManager.Transaction.Services.StatementPeriods.Summary(shown);
		BalanceText = $"{S.AccountBalance(Account):N0}원";
		OpeningText = $"기준 잔액 {Account.OpeningBalance:N0}원 ({Account.OpeningDate:yyyy.MM.dd}부터 계산)";
	}

	[RelayCommand] private void SetPeriod(string p) => Period = p;
	[RelayCommand] private Task EditAccount() => VmPage.Push(AccountEditPage.Create(Account));
	[RelayCommand] private Task Copy() => string.IsNullOrWhiteSpace(Account.Number) ? Task.CompletedTask : Clip.CopyAsync(Account.Number);

	[RelayCommand]
	private Task Tap(RowItem r) => r.Tag is HomeManager.Transaction.Models.LedgerEntry e
		? EntryPage.OpenAsync(new EntryEditorVM(e, null, e.Owner)) : Task.CompletedTask;
}

public static class AccountStatementPage
{
	public static Page Create(HomeManager.Transaction.Models.AccountInfo a)
	{
		var vm = new AccountStatementVM(a);
		var page = new VmPage($"{a.Display} 내역", vm, vm.Refresh);
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		head.Add(new VerticalStackLayout { Children = { Text("지금 잔액", 12.5, color: "Sub"), Bound(nameof(AccountStatementVM.BalanceText), 24, true) } });
		var btns = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
		if (!string.IsNullOrWhiteSpace(a.Number)) btns.Add(new Button { Text = "번호 복사", Style = Sty("Small"), Command = vm.CopyCommand });
		btns.Add(new Button { Text = "계좌 수정", Style = Sty("Small"), Command = vm.EditAccountCommand });
		head.Add(btns, 1);
		var search = Entry(nameof(AccountStatementVM.Search), "내용·메모·금액 검색");
		var empty = Text("이 기간에 들어오고 나간 내역이 없어요.", 13.5, color: "Sub").Visible(nameof(AccountStatementVM.IsEmpty));
		empty.HorizontalOptions = LayoutOptions.Center; empty.Margin = new Thickness(0, 24);
		page.Content = new ScrollView
		{
			Content = Stack(
				Card(head, BoundHint(nameof(AccountStatementVM.OpeningText))),
				Pad(Chips(vm, nameof(AccountStatementVM.PeriodChips), nameof(AccountStatementVM.SetPeriodCommand)), 12, 2, 0),
				Pad(Box(search), 16, 4, 4),
				Pad(Bound(nameof(AccountStatementVM.Summary), 13, true, "Sub"), 18, 2, 2),
				empty,
				Sections(nameof(AccountStatementVM.Groups), vm.TapCommand),
				Pad(Hint("줄을 누르면 그 내역을 고칠 수 있어요."), 16))
		};
		return page;
	}
}
