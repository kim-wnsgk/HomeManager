using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Wedding;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 결혼가계부·혼수준비부·신행부 = PC HomeManager.Shell/Views/WeddingView.xaml.
/// 위: 요약 카드 4개 (예산 / 예상 총액 / 낸 돈·남은 돈 / 진행·날짜) · 왼쪽: 분류별 항목 · 오른쪽: 항목 추가·수정
/// 데이터·규칙은 폰과 같음 (WeddingVM.Store, WeddingLogic)
/// </summary>
public static class WeddingDesk
{
	private static readonly Color Green = Color.FromArgb("#2E9E6A");
	private static readonly Color Blue = Color.FromArgb("#3B6FE0");
	private static readonly Color Gray = Color.FromArgb("#8A93A0");

	public static Page Create(string book)
	{
		var s = new State(book);
		return new DK.DPage(WeddingBooks.Title(book), s.Refresh) { Content = s.Build() };
	}

	private sealed class State
	{
		private readonly string _book;
		private static WeddingData Data => WeddingVM.Store.Data;
		private string Title => WeddingBooks.Title(_book);
		private bool IsHoneymoon => _book == WeddingBooks.Honeymoon;
		private string[] Cats => WeddingCategories.List(Data, _book);   // 사용자가 편집한 분류 (없으면 기본)
		private string[] Statuses => WeddingBooks.Statuses(_book);

		private string _catFilter = "전체", _statusFilter = "전체", _search = "";
		private WeddingItem? _editing;
		private bool _loading;

		// 혼수준비부: 살 것 / 산 것 두 칸 (PC와 같음, 화면 열려 있는 동안 유지)
		private bool IsDowry => _book == WeddingBooks.Dowry;
		private string _tab = WeddingLogic.ToBuyTab;
		private bool IsToBuyTab => _tab == WeddingLogic.ToBuyTab;
		private readonly ContentView _tabHost = new() { Margin = new Thickness(0, 0, 0, 6) };
		private View _statusFilterBox = null!;
		/// <summary>새 항목 상태: 혼수는 '살 것' 칸이면 살 것, '산 것' 칸이면 주문함</summary>
		private string NewStatus => IsDowry && !IsToBuyTab ? Statuses[1] : Statuses[0];

		// 요약
		private Entry _budget = null!;
		private readonly Label _budgetLeft = new() { FontSize = 12, TextColor = DK.Sub, Margin = new Thickness(0, 6, 0, 0) };
		private readonly Label _expected = new() { FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		private readonly Label _paid = new() { FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		private readonly Label _remain = new() { FontSize = 12, TextColor = DK.Expense, Margin = new Thickness(0, 6, 0, 0) };
		private readonly Label _progressText = new() { FontSize = 12, TextColor = DK.Sub };
		private readonly ContentView _progressBar = new() { Margin = new Thickness(0, 6, 0, 10) };
		private readonly Label _income = new() { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Income, Margin = new Thickness(0, 6, 0, 0) };
		private readonly Label _dday = new() { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense, VerticalOptions = LayoutOptions.Center };
		private Border _ddayBox = null!;
		private CheckBox _hasMain = null!, _hasEnd = null!;
		private readonly DatePicker _main = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private readonly DatePicker _end = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private Entry _place = null!;

		// 목록
		private Picker _catPicker = null!, _statusPicker = null!;
		private readonly VerticalStackLayout _list = new();
		private readonly Label _empty = Empty("");

		// 편집
		private readonly Label _editorTitle = new() { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		private Picker _eCat = null!, _eStatus = null!, _ePaidBy = null!;
		// 결제 방식 + 어떤 카드·계좌로 (누구 것) — PC·폰과 같음
		// 결제: 우리 카드·계좌 한 목록 (PC·폰과 같음, 가계부 내역엔 안 들어감)
		private GroupPicker _ePay = null!;
		private List<Opt> _payChoices = new();
		private void SetPay(WeddingItem? i)
		{
			var key = WeddingPay.ChoiceOf(WeddingPay.AllChoices(AppState.Store), i).Key;
			_ePay.SelectedItem = _payChoices.FirstOrDefault(o => o.Id == key) ?? _payChoices.FirstOrDefault();
		}
		private Entry _eName = null!, _eVendor = null!, _eRemain = null!, _ePaid = null!;
		private Label _eRemainLabel = null!, _eMoneyHint = null!;
		private CheckBox _eHasDate = null!;
		private CheckBox _eHasContract = null!;
		private readonly DatePicker _eContract = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private readonly DatePicker _eDate = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private Editor _eMemo = null!;
		private View _ePaidField = null!;
		// 혼수 '살 것': 예산 한 칸만 (주문함·받음이 되면 낸 돈·낼 돈 두 칸) — PC와 같음
		private Entry _eBudget = null!;
		private View _eBudgetField = null!, _ePairRow = null!;
		private bool _filling, _eWasBudgetOnly;
		private bool EBudgetOnly => WeddingLogic.BudgetOnly(_book, _eStatus?.SelectedItem as string ?? "");
		private readonly Label _error = new() { FontSize = 12, TextColor = DK.Error, IsVisible = false };
		private readonly ContentView _deleteHolder = new();
		private readonly ContentView _saveHolder = new();

		public State(string book) => _book = book;

		public View Build()
		{
			// ── 머리줄: 설명 | D-day ──
			_ddayBox = new Border
			{
				BackgroundColor = Color.FromArgb("#FDECEF"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 },
				Padding = new Thickness(12, 5), Content = _dday, VerticalOptions = LayoutOptions.Center,
			};
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 14) };
			var help = DK.SubText(WeddingBooks.Help(_book)); help.VerticalOptions = LayoutOptions.Center;
			top.Add(help); top.Add(_ddayBox, 1);

			// ── 요약 카드 4개 ──
			(var budgetBox, _budget) = TextBox("", "예: 3000만", Keyboard.Numeric, TextAlignment.End);
			_budget.Completed += (_, _) => SaveBudget();
			_budget.Unfocused += (_, _) => SaveBudget();
			var budgetCard = DK.Card(DK.Stack(0, CardLabel("전체 예산"), DK.Cols("*,6,Auto", 0, budgetBox, new ContentView(), L("원", 12, DK.Sub)), _budgetLeft), 16);
			var expectedCard = DK.Card(DK.Stack(0, CardLabel("예상 총액"), _expected, DK.SubText("낸 돈 + 앞으로 낼 돈")), 16);
			var paidCard = DK.Card(DK.Stack(0, CardLabel("낸 돈 / 남은 돈"), _paid, _remain, _income), 16);

			(var hasMainRow, _hasMain) = CheckRow(IsHoneymoon ? "출발" : "결혼식", false, _ => SaveDates());
			_main.DateSelected += (_, _) => SaveDates();
			var dates = DK.Stack(4, DK.Cols("Auto,8,*", 0, hasMainRow, new ContentView(), DK.Input(_main)));
			if (IsHoneymoon)
			{
				(var hasEndRow, _hasEnd) = CheckRow("도착", false, _ => SaveDates());
				_end.DateSelected += (_, _) => SaveDates();
				(var placeBox, _place) = TextBox("", "어디로 (예: 발리)");
				_place.Completed += (_, _) => SavePlace(); _place.Unfocused += (_, _) => SavePlace();
				dates.Add(DK.Cols("Auto,8,*", 0, hasEndRow, new ContentView(), DK.Input(_end)));
				dates.Add(placeBox);
			}
			var progressCard = DK.Card(DK.Stack(0, _progressText, _progressBar, dates), 16);
			var cards = DK.Cols("*,14,*,14,*,14,*", 0, budgetCard, new ContentView(), expectedCard, new ContentView(), paidCard, new ContentView(), progressCard);
			cards.Margin = new Thickness(0, 0, 0, 14);

			// ── 필터 ──
			(var catBox, _catPicker) = ComboBox(new[] { "전체" }.Concat(Cats).ToList(), "전체", c => { if (_loading) return; _catFilter = c; Redraw(); }, 160);
			// 상태 필터: 혼수는 '산 것' 칸에서만 보이니 주문함·받음만
			(var stBox, _statusPicker) = ComboBox(new[] { "전체" }.Concat(IsDowry ? Statuses.Skip(1) : Statuses).ToList(), "전체", c => { if (_loading) return; _statusFilter = c; Redraw(); }, 140);
			var (searchBox, searchEntry) = SearchBox("이름·업체·메모 검색", t => { _search = t; Redraw(); }, width: 200);
			var clear = DK.LinkButton("필터 초기화", () => { _loading = true; _catPicker.SelectedItem = "전체"; _statusPicker.SelectedItem = "전체"; searchEntry.Text = ""; _loading = false; _catFilter = _statusFilter = "전체"; _search = ""; Redraw(); });
			// 분류 편집 (이 장부만, PC와 같음)
			var editCats = DK.LinkButton("분류 편집", () => _ = WeddingCategoryDesk.ShowAsync(_book, AfterCategoriesChanged));
			ToolTipProperties.SetText(editCats, "이 장부의 분류를 추가·이름 바꾸기·순서·지우기");
			editCats.VerticalOptions = LayoutOptions.End; editCats.Margin = new Thickness(-4, 0, 4, 8);
			_statusFilterBox = Labeled("상태", stBox);
			var filterRow = new HorizontalStackLayout { Spacing = 10, Children = { Labeled("분류", catBox), editCats, _statusFilterBox, Labeled("검색", searchBox), clear } };
			// 항목 / 한눈에 보기 (PC와 같음)
			var (mode, _) = DK.Seg(new[] { "항목", "한눈에 보기" }, _overviewMode ? "한눈에 보기" : "항목", v =>
			{
				_overviewMode = v == "한눈에 보기";
				filterRow.IsVisible = !_overviewMode; _listCard.IsVisible = !_overviewMode; _overviewCard.IsVisible = _overviewMode;
				_tabHost.IsVisible = IsDowry && !_overviewMode;
				Redraw();
			});
			mode.VerticalOptions = LayoutOptions.End;
			filterRow.IsVisible = !_overviewMode;
			var filters = new HorizontalStackLayout { Spacing = 16, Children = { mode, filterRow } };
			clear.VerticalOptions = LayoutOptions.End; clear.Margin = new Thickness(4, 0, 0, 8);
			var filterCard = DK.Card(filters, 14);
			filterCard.Margin = new Thickness(0, 0, 0, 12);

			_listCard = DK.Card(new ScrollView { Content = DK.Stack(0, _empty, _list) }, 14);
			var (scope, _) = DK.Seg(new[] { "이 장부", "세 장부 합쳐서" }, _overviewAll ? "세 장부 합쳐서" : "이 장부", v => { _overviewAll = v == "세 장부 합쳐서"; Redraw(); });
			var ovHead = DK.Cols("*,Auto", 0, _ovHead, scope);
			_ovHead.VerticalOptions = LayoutOptions.Center;
			_overviewCard = DK.Card(new ScrollView { Content = DK.Stack(0, ovHead, _ovBody) }, 16);
			_listCard.IsVisible = !_overviewMode; _overviewCard.IsVisible = _overviewMode;
			_tabHost.IsVisible = IsDowry && !_overviewMode;
			var left = Rows(("Auto", filterCard), ("Auto", _tabHost), ("*", new Grid { Children = { _listCard, _overviewCard } }));

			// ── 오른쪽: 편집 ──
			(var eNameBox, _eName) = TextBox();
			(var eVendorBox, _eVendor) = TextBox();
			(var eRemainBox, _eRemain) = TextBox("", "", Keyboard.Numeric, TextAlignment.End);
			(var ePaidBox, _ePaid) = TextBox("", "", Keyboard.Numeric, TextAlignment.End);
			_eRemainLabel = DK.FieldLabel(WeddingLogic.RemainLabel(false));
			_eMoneyHint = DK.SubText("");
			_ePaid.TextChanged += (_, _) => UpdateMoneyHint();
			_eRemain.TextChanged += (_, _) => UpdateMoneyHint();
			(var eCatBox, _eCat) = ComboBox(Cats, Cats[0], c => UpdateIncome());
			(var eStatusBox, _eStatus) = ComboBox(Statuses, Statuses[0], _ => OnStatusPicked());
			(var eBudgetBox, _eBudget) = TextBox("", "예: 150만 (모르면 비워 두기)", Keyboard.Numeric, TextAlignment.End);
			_eBudget.Completed += (_, _) => SaveItem();
			(var ePaidByBox, _ePaidBy) = ComboBox(WeddingBooks.Payers, "공동", _ => { });
			_payChoices = WeddingPay.AllChoices(AppState.Store).Select(c => new Opt(c.Key, c.Text, c.Owner, "", c.Group) { Icon = c.Icon }).ToList();
			_ePay = new GroupPicker { Title = "카드·계좌 선택", FontSize = 13, ItemsSource = _payChoices };
			ToolTipProperties.SetText(_ePay, "가계부에 등록된 우리 카드·계좌 (여기 적은 건 가계부 내역에 안 들어가요)");
			(var eHasDateRow, _eHasDate) = CheckRow("정함", false, v => _eDate.IsEnabled = v);
			(var eHasContractRow, _eHasContract) = CheckRow("정함", false, v => _eContract.IsEnabled = v);
			_eMemo = new Editor { FontSize = 13, TextColor = DK.Text, HeightRequest = 70 };
			foreach (var e in new[] { _eName, _eVendor, _ePaid, _eRemain }) e.Completed += (_, _) => SaveItem();
			var newLink = DK.LinkButton("＋ 새로 쓰기", NewItem);
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(_editorTitle); head.Add(newLink, 1);
			_ePaidField = Fld(WeddingLogic.PaidLabel, ePaidBox);
			var priceLabel = _book == WeddingBooks.Honeymoon ? "결제 금액" : _book == WeddingBooks.Dowry ? "산 가격" : "계약 금액";
			var dateLabel = WeddingLogic.DateLabel(_book);
			var dateField = Fld(dateLabel, DK.Cols("Auto,*", 0, eHasDateRow, DK.Input(_eDate)));
			// 결혼: 상태 한 줄 + 계약일 · 잔금일 따로 / 혼수·신행: 상태 · 날짜
			View dateRows = WeddingLogic.HasContract(_book)
				? DK.Stack(0, DK.Cols("*,10,*", 0, Fld("상태", eStatusBox), new ContentView(), new ContentView()),
					DK.Cols("*,10,*", 0, Fld("계약일", DK.Cols("Auto,*", 0, eHasContractRow, DK.Input(_eContract))), new ContentView(), dateField))
				: DK.Cols("*,10,*", 0, Fld("상태", eStatusBox), new ContentView(), dateField);
			_eBudgetField = Fld(WeddingLogic.BudgetLabel, eBudgetBox);
			_ePairRow = DK.Cols("*,10,*", 0, _ePaidField, new ContentView(), DK.Stack(0, _eRemainLabel, eRemainBox));
			var editor = DK.Stack(0,
				Fld("분류", eCatBox),
				Fld("이름", eNameBox),
				Fld("업체 · 어디서", eVendorBox),
				_eBudgetField,
				_ePairRow,
				_eMoneyHint,
				Fld("누가", ePaidByBox),
				Fld("결제 (우리 카드·계좌)", DK.Input(_ePay)),
				dateRows,
				Fld("메모", DK.Input(_eMemo)));
			// 칸이 많아 창이 작으면 입력칸만 스크롤, 제목·저장 버튼은 항상 보이게 (PC와 같음)
			var buttons = DK.Cols("Auto,*,Auto", 0, _deleteHolder, new ContentView(), _saveHolder);
			buttons.Margin = new Thickness(0, 14, 0, 0);
			var editorCard = DK.Card(Rows(("Auto", head), ("*", new ScrollView { Content = editor }), ("Auto", DK.Stack(0, _error, buttons))), 16);

			var body = DK.Cols("*,16,330", 0, left, new ContentView(), editorCard);
			NewItem();
			return Rows(("Auto", top), ("Auto", cards), ("*", body));
		}

		private static Label CardLabel(string t) => new() { Text = t, FontSize = 12, TextColor = DK.Sub, Margin = new Thickness(0, 0, 0, 6) };
		private static View Labeled(string label, View v) { var l = DK.FieldLabel(label); l.Margin = new Thickness(0, 0, 0, 3); return DK.Stack(0, l, v); }
		private static View Fld(string label, View v) => DK.Field(label, v);

		public void Refresh()
		{
			WeddingVM.Store.ReloadIfChanged();
			Redraw();
		}

		// ── 한눈에 보기: 누가 얼마나 · 어떤 카드·계좌로 (PC WeddingView와 같음) ──
		private static bool _overviewMode, _overviewAll;
		private View _listCard = null!, _overviewCard = null!;
		private readonly Label _ovHead = new() { FontSize = 12.5, TextColor = DK.Sub };
		private readonly VerticalStackLayout _ovBody = new() { Spacing = 2 };

		private void RedrawOverview()
		{
			var items = WeddingSummary.Items(Data, _overviewAll ? null : _book);
			_ovHead.Text = $"{(_overviewAll ? "결혼·혼수·신행 합쳐서" : Title)} · 지출 {items.Count}개 · 낸 돈 {items.Sum(i => i.Paid):N0}원 · 남은 돈 {items.Sum(i => i.Remaining):N0}원";
			_ovBody.Children.Clear();
			var h1 = L("누가 얼마나 냈나", 14.5, DK.Text, true); h1.Margin = new Thickness(0, 14, 0, 6);
			_ovBody.Add(h1);
			foreach (var p in WeddingSummary.ByPerson(items))
			{
				var r = new Grid { ColumnDefinitions = { new(new GridLength(70)), new(GridLength.Star), new(new GridLength(130)), new(new GridLength(130)), new(new GridLength(44)) }, Padding = new Thickness(0, 4) };
				var badge = DK.OwnerBadge(p.Who); badge.HorizontalOptions = LayoutOptions.Start; badge.VerticalOptions = LayoutOptions.Center;
				r.Add(badge, 0);
				var bar = DK.Bar(p.Ratio, DK.Primary, 8); bar.Margin = new Thickness(6, 0, 12, 0); bar.VerticalOptions = LayoutOptions.Center;
				r.Add(bar, 1);
				r.Add(Right(L(p.PaidText, 13, DK.Text, true)), 2);
				r.Add(Right(L(p.RemainText, 12, DK.Expense)), 3);
				r.Add(Right(L(p.CountText, 11.5, DK.Sub)), 4);
				_ovBody.Add(r);
			}
			var h2 = L("어떤 카드·계좌로 냈나", 14.5, DK.Text, true); h2.Margin = new Thickness(0, 18, 0, 2);
			_ovBody.Add(h2);
			var owners = WeddingSummary.OwnerLine(AppState.Store, items);
			if (owners != "") _ovBody.Add(L(owners, 12, DK.Sub));
			foreach (var p in WeddingSummary.ByPay(AppState.Store, items))
			{
				var r = new Grid { ColumnDefinitions = { new(new GridLength(330)), new(GridLength.Star), new(new GridLength(130)), new(new GridLength(44)) }, Padding = new Thickness(0, 4) };
				var name = new HorizontalStackLayout { Spacing = 7, VerticalOptions = LayoutOptions.Center };
				if (p.Icon != null) name.Add(DK.BankIcon(p.Icon, 22));
				if (p.HasOwner) { var ob = DK.OwnerBadge(p.Owner); ob.VerticalOptions = LayoutOptions.Center; name.Add(ob); }
				var tx = L(p.Text, 13, DK.Text); tx.LineBreakMode = LineBreakMode.TailTruncation; tx.MaximumWidthRequest = 210; tx.VerticalOptions = LayoutOptions.Center;
				name.Add(tx);
				if (p.Sub != "") { var sb = L(p.Sub, 11, DK.Sub); sb.VerticalOptions = LayoutOptions.Center; name.Add(sb); }
				r.Add(name, 0);
				var bar = DK.Bar(p.Ratio, Green, 8); bar.Margin = new Thickness(6, 0, 12, 0); bar.VerticalOptions = LayoutOptions.Center;
				r.Add(bar, 1);
				r.Add(Right(L(p.PaidText, 13, DK.Text, true)), 2);
				r.Add(Right(L(p.CountText, 11.5, DK.Sub)), 3);
				_ovBody.Add(r);
			}
			var note = DK.SubText("낸 돈이 있는 항목만 세요. 항목을 눌러 '결제'에서 카드·계좌를 고르면 여기 나뉘어 보여요.");
			note.Margin = new Thickness(0, 12, 0, 0);
			_ovBody.Add(note);
		}

		private static View Right(Label l) { l.HorizontalOptions = LayoutOptions.End; l.VerticalOptions = LayoutOptions.Center; return l; }

		/// <summary>분류 칸(필터·입력)을 지금 분류 목록에 맞춤 — 바뀌었을 때만</summary>
		private void SyncCats()
		{
			if (_catPicker == null || _eCat == null) return;
			var was = _loading; _loading = true;
			var cats = Cats;
			// 입력칸: 고치는 항목의 분류가 목록에 없으면(기본으로 되돌린 뒤 등) 끝에 붙여 보여 줌
			var eList = cats.ToList();
			if (_editing != null && !eList.Contains(_editing.Category)) eList.Add(_editing.Category);
			if (_eCat.ItemsSource is not List<string> eOld || !eOld.SequenceEqual(eList))
			{
				var sel = _eCat.SelectedItem as string;
				_eCat.ItemsSource = eList;
				_eCat.SelectedItem = sel != null && eList.Contains(sel) ? sel : _editing?.Category ?? eList[0];
			}
			// 필터: 전체 + 분류 + 목록에 없는 분류를 쓰는 항목 (PC와 같음)
			var used = Data.Items.Where(i => i.Book == _book).Select(i => i.Category);
			var fList = new[] { "전체" }.Concat(cats).Concat(used.Where(c => !cats.Contains(c)).Distinct()).ToList();
			if (_catPicker.ItemsSource is not List<string> fOld || !fOld.SequenceEqual(fList))
			{
				if (!fList.Contains(_catFilter)) _catFilter = "전체";
				_catPicker.ItemsSource = fList;
				_catPicker.SelectedItem = _catFilter;
			}
			_loading = was;
		}

		/// <summary>분류 편집 창에서 바꿀 때마다: 목록·필터·입력칸 새로</summary>
		private void AfterCategoriesChanged()
		{
			Redraw();
			UpdateIncome();
		}

		private void Redraw()
		{
			_loading = true;
			SyncCats();
			if (_overviewCard != null) RedrawOverview();
			var all = Data.Items.Where(i => i.Book == _book).ToList();
			var s = _search.Trim();
			if (IsDowry) DrawTabs();
			if (_statusFilterBox != null) _statusFilterBox.IsVisible = !IsDowry || !IsToBuyTab;
			var shown = all.Where(i => !IsDowry || WeddingLogic.InTab(i, _tab))
				.Where(i => _catFilter == "전체" || i.Category == _catFilter)
				.Where(i => _statusFilter == "전체" || i.Status == _statusFilter)
				.Where(i => s == "" || $"{i.Name} {i.Vendor} {i.Memo} {i.Category}".Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
			int Ord(string c) { var k = Array.IndexOf(Cats, c); return k < 0 ? 999 : k; }
			_list.Children.Clear();
			foreach (var g in shown.GroupBy(i => i.Category).OrderBy(g => Ord(g.Key)).ThenBy(g => g.Key))
			{
				var gh = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(4, 10, 6, 4) };
				gh.Add(L(g.Key, 13.5, DK.Text, true));
				gh.Add(L(g.All(i => i.IsIncome) ? $"+{g.Sum(i => i.Amount):N0}원" : $"{g.Where(i => !i.IsIncome).Sum(i => i.Amount):N0}원", 13, DK.Text, true), 1);
				_list.Add(gh);
				_list.Add(new BoxView { HeightRequest = 1, Color = DK.RowLine });
				foreach (var i in g.OrderBy(WeddingLogic.SortDate).ThenBy(i => i.CreatedAt)) _list.Add(ItemRow(i));
			}
			_empty.Text = all.Count == 0 ? $"아직 항목이 없어요. 오른쪽에서 추가해 보세요 (예: {WeddingLogic.Example(_book)})"
				: IsDowry && IsToBuyTab && !all.Any(WeddingLogic.IsToBuy) ? "살 것이 없어요. 오른쪽에서 살 것을 추가해 보세요."
				: IsDowry && !IsToBuyTab && all.All(WeddingLogic.IsToBuy) ? "아직 산 것이 없어요. '살 것'의 상태를 누르면 주문함으로 넘어와요."
				: "조건에 맞는 항목이 없어요.";
			_empty.IsVisible = shown.Count == 0;

			var t = WeddingLogic.Totals(Data, _book);
			if (!_budget.IsFocused) _budget.Text = t.BookBudget > 0 ? $"{t.BookBudget:N0}" : "";
			_budgetLeft.Text = t.BookBudget <= 0 ? "전체 예산을 적으면 남은 예산이 보여요"
				: t.BudgetLeft >= 0 ? $"예산에서 {t.BudgetLeft:N0}원 남음" : $"예산보다 {-t.BudgetLeft:N0}원 초과";
			_budgetLeft.TextColor = t.BookBudget > 0 && t.BudgetLeft < 0 ? DK.Expense : DK.Sub;
			_expected.Text = $"{t.Expected:N0}원";
			_paid.Text = $"{t.Paid:N0}원";
			_remain.Text = $"앞으로 낼 돈 {t.Remaining:N0}원";
			_income.Text = $"받은 축의금·지원 {t.Income:N0}원";
			_income.IsVisible = _book == WeddingBooks.Wedding;
			_progressText.Text = t.Count == 0 ? "아직 항목이 없어요" : $"{WeddingBooks.DoneStatus(_book)} {t.Done} / {t.Count}개";
			_progressBar.Content = DK.Bar(t.Progress, Green, 8);

			var main = IsHoneymoon ? Data.HoneymoonStart : Data.WeddingDate;
			_hasMain.IsChecked = main != null; _main.IsEnabled = main != null;
			if (main is { } m) _main.Date = m;
			if (IsHoneymoon)
			{
				_hasEnd.IsChecked = Data.HoneymoonEnd != null; _end.IsEnabled = Data.HoneymoonEnd != null;
				if (Data.HoneymoonEnd is { } e) _end.Date = e;
				if (!_place.IsFocused) _place.Text = Data.HoneymoonPlace;
			}
			_dday.Text = main is { } md ? $"{(IsHoneymoon ? "출발" : "결혼식")} {WeddingLogic.DDay(md)}" : "";
			_ddayBox.IsVisible = main != null;
			_loading = false;
		}

		private View ItemRow(WeddingItem i)
		{
			var done = i.Status == Statuses[^1];
			var color = done ? Green : i.Status == Statuses[0] ? Gray : Blue;
			var pill = new Border
			{
				BackgroundColor = done ? Color.FromArgb("#E7F6EF") : Colors.White, Stroke = color, StrokeThickness = 1.2,
				StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(10, 3), MinimumWidthRequest = 74,
				VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
				Content = new Label { Text = i.Status, FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = color, HorizontalOptions = LayoutOptions.Center },
			};
			ToolTipProperties.SetText(pill, "눌러서 다음 단계로");
			Desktop.Tap(pill, () => Advance(i), DK.Hover);

			var name = new Label { FontSize = 13.5, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation };
			name.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = i.Name, FontAttributes = FontAttributes.Bold },
					new Span { Text = i.Vendor != "" ? "  " + i.Vendor : "", FontSize = 11.5, TextColor = DK.Sub },
				}
			};
			var dday = WeddingLogic.DueDDay(i);
			var sub = new Label { FontSize = 11.5, TextColor = DK.Sub };
			sub.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = string.Join(" · ", new[] { i.PaidBy, WeddingPay.Label(AppState.Store, i) }.Where(x => x != "")) },
					new Span { Text = i.Memo != "" ? "  📝 " + i.Memo : "" },
				}
			};
			// 혼수 '살 것': 금액 자리에 예산만 (PC와 같음)
			var toBuy = WeddingLogic.IsToBuy(i);
			var amount = L(toBuy ? WeddingLogic.MoneyLine(i) : i.Amount > 0 ? (i.IsIncome ? $"+{i.Amount:N0}원" : $"{i.Amount:N0}원") : "", 14, i.IsIncome && !toBuy ? DK.Income : DK.Text, true);
			amount.HorizontalOptions = LayoutOptions.End;
			var detail = new Label { FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, IsVisible = !toBuy };
			detail.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = WeddingLogic.MoneyLine(i), TextColor = i.Remaining > 0 ? DK.Expense : DK.Sub },
				}
			};

			// 계약일 / 잔금일 (남은 날) — PC와 같은 날짜 칸
			var contract = WeddingLogic.ContractLine(i);
			var dueText = WeddingLogic.DueLine(i);
			var due = new Label { FontSize = 11.5, TextColor = DK.Text };
			due.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = dueText },
					new Span { Text = dday != "" ? "  " + dday : "", TextColor = Color.FromArgb("#D6456A"), FontAttributes = FontAttributes.Bold },
				}
			};
			var dates = DK.Stack(1, new Label { Text = contract, FontSize = 11.5, TextColor = DK.Sub, IsVisible = contract != "" }, due);
			due.IsVisible = dueText != "";
			dates.VerticalOptions = LayoutOptions.Center;
			dates.MinimumWidthRequest = 150;

			var g = new Grid { ColumnDefinitions = { new(new GridLength(90)), new(GridLength.Star), new(new GridLength(190)), new(new GridLength(170)) }, ColumnSpacing = 8, Padding = new Thickness(4, 0) };
			g.Add(pill, 0);
			g.Add(DK.Stack(2, name, DK.WithPayIcon(sub, WeddingPay.IconOf(AppState.Store, i))), 1);   // 어떤 카드·계좌로 냈는지 은행 아이콘
			g.Add(dates, 2);
			g.Add(DK.Stack(2, amount, detail), 3);
			var row = RowButton(g, () => Edit(i));
			if (_editing == i) row.BackgroundColor = DK.PrimaryLight;
			return DK.Stack(0, row, new BoxView { HeightRequest = 1, Color = DK.RowLine });
		}

		// ── 편집 ──
		private void NewItem()
		{
			_editing = null;
			_editorTitle.Text = "새 항목";
			_eCat.SelectedItem = _catFilter != "전체" && Cats.Contains(_catFilter) ? _catFilter : Cats[0];
			_filling = true;
			_eName.Text = _eVendor.Text = _eRemain.Text = _ePaid.Text = _eBudget.Text = _eMemo.Text = "";
			_eName.Placeholder = "예: " + WeddingLogic.Example(_book);
			_ePaidBy.SelectedItem = "공동"; _eStatus.SelectedItem = NewStatus;
			_filling = false;
			SetPay(null);
			_eHasDate.IsChecked = false; _eDate.IsEnabled = false; _eDate.Date = DateTime.Today;
			_eHasContract.IsChecked = false; _eContract.IsEnabled = false; _eContract.Date = DateTime.Today;
			_error.IsVisible = false;
			_deleteHolder.Content = null;
			_saveHolder.Content = DK.PrimaryButton("추가", SaveItem);
			UpdateIncome();
			Redraw();
		}

		private void Edit(WeddingItem i)
		{
			_editing = i;
			_editorTitle.Text = "항목 수정";
			SyncCats();
			_eCat.SelectedItem = i.Category;
			_filling = true;
			_eName.Text = i.Name; _eVendor.Text = i.Vendor;
			if (WeddingLogic.IsToBuy(i)) { _ePaid.Text = _eRemain.Text = ""; _eBudget.Text = WeddingLogic.BudgetInput(i); }
			else { (_ePaid.Text, _eRemain.Text) = WeddingLogic.MoneyInputs(i); _eBudget.Text = ""; }
			_ePaidBy.SelectedItem = i.PaidBy; _eStatus.SelectedItem = i.Status;
			_filling = false;
			SetPay(i);
			_eHasDate.IsChecked = i.Date != null; _eDate.IsEnabled = i.Date != null; _eDate.Date = i.Date ?? DateTime.Today;
			_eHasContract.IsChecked = i.ContractDate != null; _eContract.IsEnabled = i.ContractDate != null; _eContract.Date = i.ContractDate ?? DateTime.Today;
			_eMemo.Text = i.Memo;
			_error.IsVisible = false;
			_deleteHolder.Content = DK.DangerButton("삭제", DeleteItem);
			_saveHolder.Content = DK.PrimaryButton("수정 저장", SaveItem);
			UpdateIncome();
			Redraw();
		}

		private void UpdateIncome()
		{
			if (_ePaidField == null) return;
			_ePaidField.IsVisible = !IsIncomeNow;
			_eRemainLabel.Text = WeddingLogic.RemainLabel(IsIncomeNow);
			UpdateMoneyFields();
		}

		/// <summary>상태를 고를 때: 살 것이면 예산 한 칸, 주문함·받음이면 낸 돈·낼 돈 두 칸</summary>
		private void OnStatusPicked()
		{
			if (_eBudget == null) return;
			var now = EBudgetOnly;
			if (!_filling && IsDowry)
			{
				// 살 것 → 주문함·받음: 두 칸이 비었으면 예산을 '앞으로 낼 돈'으로
				if (_eWasBudgetOnly && !now && string.IsNullOrWhiteSpace(_ePaid.Text) && string.IsNullOrWhiteSpace(_eRemain.Text)) _eRemain.Text = _eBudget.Text;
				// 주문함·받음 → 살 것: 예산이 비었으면 총액을 예산으로
				if (!_eWasBudgetOnly && now && string.IsNullOrWhiteSpace(_eBudget.Text))
				{
					var total = (Money(_ePaid.Text) ?? 0) + (Money(_eRemain.Text) ?? 0);
					if (total > 0) _eBudget.Text = $"{total:N0}";
				}
			}
			UpdateMoneyFields();
		}

		private void UpdateMoneyFields()
		{
			if (_eBudgetField == null) return;
			var b = _eWasBudgetOnly = EBudgetOnly;
			_eBudgetField.IsVisible = b; _ePairRow.IsVisible = !b;
			UpdateMoneyHint();
		}

		/// <summary>살 것 / 산 것 칸 (글자에 개수·예산 합계, 누를 때마다 다시 그림)</summary>
		private void DrawTabs()
		{
			var labels = new[] { WeddingLogic.TabText(Data, WeddingLogic.ToBuyTab), WeddingLogic.TabText(Data, WeddingLogic.BoughtTab) };
			_tabHost.Content = DK.Seg(labels, IsToBuyTab ? labels[0] : labels[1],
				v => SetTab(v == labels[0] ? WeddingLogic.ToBuyTab : WeddingLogic.BoughtTab)).View;
		}

		private void SetTab(string tab)
		{
			if (_tab == tab) return;
			_tab = tab;
			// 상태 필터는 칸마다 다르니 처음으로
			_loading = true; _statusPicker.SelectedItem = "전체"; _loading = false; _statusFilter = "전체";
			if (_editing == null) _eStatus.SelectedItem = NewStatus;   // 새 항목은 지금 칸의 상태로
			Redraw();
		}

		private bool IsIncomeNow => WeddingCategories.IsIncome(Data, _book, _eCat.SelectedItem as string ?? "");

		private void UpdateMoneyHint()
		{
			if (_eMoneyHint == null) return;
			_eMoneyHint.Text = WeddingLogic.MoneyHint(IsIncomeNow, Money(_ePaid.Text), Money(_eRemain.Text));
			_eMoneyHint.IsVisible = _eMoneyHint.Text != "" && !EBudgetOnly;
		}

		private static decimal? Money(string? s) => string.IsNullOrWhiteSpace(s) ? 0 : MoneyText.Parse(s);

		private void SaveItem()
		{
			if (string.IsNullOrWhiteSpace(_eName.Text)) { ShowError($"이름을 적어 주세요 (예: {WeddingLogic.Example(_book)})"); return; }
			var budgetOnly = EBudgetOnly;
			decimal? r = budgetOnly ? 0 : Money(_eRemain.Text), pd = budgetOnly ? 0 : Money(_ePaid.Text), bg = budgetOnly ? Money(_eBudget.Text) : 0;
			if (r == null || pd == null || bg == null) { ShowError("금액은 숫자로 적어 주세요 (예: 1500000, 150만)"); return; }
			var snap = Snapshot();
			var isNew = _editing == null;
			var i = _editing ?? new WeddingItem { Book = _book };
			i.Category = _eCat.SelectedItem as string ?? "기타";
			i.Name = _eName.Text ?? ""; i.Vendor = _eVendor.Text ?? "";
			if (budgetOnly) WeddingLogic.ApplyBudget(i, bg.Value);
			else WeddingLogic.ApplyMoney(i, IsIncomeNow, pd.Value, r.Value);
			i.PaidBy = _ePaidBy.SelectedItem as string ?? "공동"; i.Status = _eStatus.SelectedItem as string ?? "";
			WeddingPay.Apply(i, (_ePay.SelectedItem as Opt)?.Id);
			i.Date = _eHasDate.IsChecked ? _eDate.Date.Date : null;
			i.ContractDate = _eHasContract.IsChecked ? _eContract.Date.Date : null; i.Memo = (_eMemo.Text ?? "").Trim();
			WeddingLogic.FixUp(i, Data);
			if (isNew) Data.Items.Add(i);
			Save($"{Title} {(isNew ? "추가" : "수정")}: {i.Name}");
			ToastUndo(isNew ? $"✔ '{i.Name}' 추가했어요" : $"✔ '{i.Name}' 수정했어요", () => Restore(snap));
			NewItem();
		}

		private void DeleteItem()
		{
			if (_editing is not { } i) return;
			var snap = Snapshot();
			Data.Items.Remove(i);
			Save($"{Title} 삭제: {i.Name}");
			ToastUndo($"'{i.Name}' 삭제했어요", () => Restore(snap));
			NewItem();
		}

		private void Advance(WeddingItem i)
		{
			var snap = Snapshot();
			WeddingLogic.Advance(i);
			Save($"{Title} 상태: {i.Name} → {i.Status}");
			ToastUndo($"'{i.Name}' → {i.Status}", () => Restore(snap));
			Redraw();
		}

		private void ShowError(string m) { _error.Text = m; _error.IsVisible = true; }

		// ── 예산·날짜 ──
		private void SaveBudget()
		{
			if (_loading) return;
			var v = MoneyText.Parse(_budget.Text ?? "") ?? 0;
			var cur = Data.Budgets.TryGetValue(_book, out var b) ? b : 0;
			if (v == cur) return;
			var snap = Snapshot();
			if (v > 0) Data.Budgets[_book] = v; else Data.Budgets.Remove(_book);
			Save($"{Title} 예산");
			ToastUndo("예산을 저장했어요", () => Restore(snap));
			Redraw();
		}

		private void SaveDates()
		{
			if (_loading) return;
			_main.IsEnabled = _hasMain.IsChecked;
			DateTime? main = _hasMain.IsChecked ? _main.Date.Date : null;
			if (IsHoneymoon)
			{
				_end.IsEnabled = _hasEnd.IsChecked;
				DateTime? end = _hasEnd.IsChecked ? _end.Date.Date : null;
				if (Data.HoneymoonStart == main && Data.HoneymoonEnd == end) return;
				Data.HoneymoonStart = main; Data.HoneymoonEnd = end;
				Save("신행 날짜");
			}
			else
			{
				if (Data.WeddingDate == main) return;
				Data.WeddingDate = main;
				Save("결혼식 날짜");
			}
			Redraw();
		}

		private void SavePlace()
		{
			if (_loading) return;
			var p = (_place.Text ?? "").Trim();
			if (Data.HoneymoonPlace == p) return;
			Data.HoneymoonPlace = p; Save("신행 장소");
		}

		// ── 저장·되돌리기 ──
		private static void Save(string label)
		{
			WeddingVM.Store.Save(label);
			if (WeddingVM.Store.LastError != null) Toast.Show(WeddingVM.Store.LastError);
		}
		private static string Snapshot() => System.Text.Json.JsonSerializer.Serialize(Data);
		private void Restore(string json)
		{
			var old = System.Text.Json.JsonSerializer.Deserialize<WeddingData>(json);
			if (old == null) return;
			Data.Items = old.Items; Data.Budgets = old.Budgets; Data.WeddingDate = old.WeddingDate;
			Data.HoneymoonStart = old.HoneymoonStart; Data.HoneymoonEnd = old.HoneymoonEnd; Data.HoneymoonPlace = old.HoneymoonPlace;
			Data.Categories = old.Categories; Data.IncomeCategories = old.IncomeCategories;   // PC Restore(전부 복사)와 같게
			Save($"{Title} 되돌리기");
			_editing = null;
			NewItem();
		}
	}
}

/// <summary>
/// 맥 통장 내역 = PC AccountStatementView (자산 › 계좌 줄의 "내역").
/// 그동안 들어오고 나간 돈 + 그때 잔액. 기간·검색 규칙은 PC·폰과 같음 (StatementPeriods)
/// </summary>
public static class AccountStatementDesk
{
	public static Page Create(AccountInfo account)
	{
		var host = new ContentView();
		string period = StatementPeriods.Default, search = "";
		Action<System.Collections.IEnumerable>? fill = null;
		var summary = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(2, 0, 0, 8) };
		var balance = new Label { FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, HorizontalOptions = LayoutOptions.End };

		void load()
		{
			var S = AppState.Store;
			var a = S.Data.Accounts.FirstOrDefault(x => x.Id == account.Id) ?? account;
			var shown = StatementPeriods.Filter(S.AccountStatement(a), period, search);
			summary.Text = StatementPeriods.Summary(shown);
			balance.Text = $"{S.AccountBalance(a):N0}원";
			fill?.Invoke(shown);
		}

		var cols = new List<DK.Col>
		{
			DK.TextCol("날짜", "120", o => $"{((StatementLine)o).Entry.Date:yyyy.MM.dd (ddd)}"),
			new("내용", "*", o =>
			{
				var l = (StatementLine)o;
				var st = DK.Stack(0, new Label { Text = l.Text, FontSize = 13, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation });
				if (!string.IsNullOrWhiteSpace(l.Entry.Memo)) st.Add(new Label { Text = "📝 " + l.Entry.Memo, FontSize = 11.5, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation });
				st.VerticalOptions = LayoutOptions.Center; st.Margin = new Thickness(8, 4);
				return st;
			}),
			DK.TextCol("들어온 돈", "110", o => ((StatementLine)o).Delta > 0 ? $"+{((StatementLine)o).Delta:N0}" : "", TextAlignment.End, _ => DK.Income, true),
			DK.TextCol("나간 돈", "110", o => ((StatementLine)o).Delta < 0 ? $"-{-((StatementLine)o).Delta:N0}" : "", TextAlignment.End, _ => DK.Expense, true),
			DK.TextCol("잔액", "120", o => $"{((StatementLine)o).Balance:N0}", TextAlignment.End),
		};
		var (table, f) = DK.Table(cols, null, o => _ = EntryPage.OpenAsync(new HomeManager.Mobile.ViewModels.EntryEditorVM(((StatementLine)o).Entry, null, ((StatementLine)o).Entry.Owner)),
			"이 기간에 들어오고 나간 내역이 없어요.", scroll: true, maxHeight: 520);
		fill = f;

		var title = new Label { Text = $"{account.Display} 내역", FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		var opening = DK.SubText($"기준 잔액 {account.OpeningBalance:N0}원 ({account.OpeningDate:yyyy.MM.dd}부터 계산)");
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
		head.Add(DK.Stack(4, title, opening));
		var nowLabel = DK.FieldLabel("지금 잔액"); nowLabel.Margin = new Thickness(0); nowLabel.HorizontalOptions = LayoutOptions.End;
		head.Add(DK.Stack(0, nowLabel, balance), 1);

		var (seg, _) = DK.Seg(StatementPeriods.List, period, p => { period = p; load(); });
		var (searchBox, _) = SearchBox("내용·메모·금액 검색", t => { search = t; load(); }, width: 200);
		var tools = new HorizontalStackLayout { Spacing = 10, Margin = new Thickness(0, 0, 0, 8), Children = { seg, searchBox } };

		var edit = DK.SecondaryButton("계좌 수정", () => _ = HomeManager.Mobile.Services.Nav.Push(AccountEditPage.Create(account)));
		var close = DK.PrimaryButton("닫기", () => _ = HomeManager.Mobile.Services.Nav.Pop());
		var bottom = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 8, Margin = new Thickness(0, 12, 0, 0) };
		bottom.Add(DK.SubText("줄을 누르면 그 내역을 고칠 수 있어요."), 0); bottom.Add(edit, 1); bottom.Add(close, 2);
		((View)bottom.Children[0]).VerticalOptions = LayoutOptions.Center;

		var body = DK.Stack(0, head, tools, summary, DK.Card(table, 0), bottom);
		host.Content = new ScrollView
		{
			Content = new Border
			{
				BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(22, 18),
				MaximumWidthRequest = 860, HorizontalOptions = LayoutOptions.Center, Content = body,
			},
		};
		return new DK.DPage($"{account.Display} 내역", load) { Content = host, BackgroundColor = Colors.White };
	}
}
