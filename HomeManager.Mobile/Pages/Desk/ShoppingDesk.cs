using HomeManager.Core.Helpers;
using System.Globalization;
using HomeManager.Core.Services;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Shopping.ViewModels;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;
using ShoppingData = HomeManager.Shopping.ViewModels.ShoppingData;
using ShopItem = HomeManager.Shopping.ViewModels.ShopItem;
using ShopHistory = HomeManager.Shopping.ViewModels.ShopHistory;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 쇼핑 리스트 화면 = PC HomeManager.Shopping/Views/ShoppingView.xaml.
/// 위: 한 줄 입력(살 것·수량·분류·예상 금액·메모) / 왼쪽: 분류별 살 것 / 오른쪽: 자주 사는 물건 + 산 것(가계부에 기록)
/// </summary>
public static class ShoppingDesk
{
	private static readonly Color Green = Color.FromArgb("#12A26B");

	public static Page Create()
	{
		var s = new State();
		return new DK.DPage("쇼핑 리스트", s.Refresh) { Content = s.Build() };
	}

	private sealed class State
	{
		private readonly LifeStore<ShoppingData> _store = new("shopping.json");
		private ShopItem? _editing;
		private bool _urgentOnly, _setting;
		private string _inCategory = "식품", _inBy = AppState.Me;
		private bool _inUrgent;

		// 화면
		private readonly Label _summary = new() { FontSize = 12, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center };
		private Entry _name = null!, _qty = null!, _price = null!, _memo = null!, _link = null!;
		private readonly Label _shopName = new() { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#12A26B"), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(10, 0, 0, 0) };
		private Picker _category = null!;
		private CheckBox _urgent = null!;
		private Action<string> _bySel = _ => { };
		private readonly ContentView _addHolder = new();
		private Border _cancel = null!;
		private readonly VerticalStackLayout _groups = new() { Margin = new Thickness(0, 0, 6, 0) };
		private readonly VerticalStackLayout _groupsEmpty = new() { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		private readonly Border _frequentCard = DK.Card(new View[0]);
		private readonly FlexLayout _frequent = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		private readonly Label _clearDone = DK.LinkButton("정리하기", () => { });
		private readonly ContentView _recordHolder = new();
		private readonly Label _doneEmpty = Empty("체크한 물건이 여기로 와요.");
		private readonly VerticalStackLayout _done = new();

		private readonly BulkSelect<ShopItem> _bulk;   // 살 것 체크해서 한꺼번에 삭제

		public State()
		{
			_bulk = new BulkSelect<ShopItem>(i => i.Id, DeleteMany);
			FixUp();
		}

		public View Build()
		{
			// ── 머리줄: 요약 | 급한 것만 · 목록 복사 ──
			var (urgentOnly, _) = CheckRow("급한 것만 보기", false, v => { _urgentOnly = v; Redraw(); });
			urgentOnly.Margin = new Thickness(0, 0, 14, 0);
			var copy = DK.SecondaryButton("목록 복사 (카톡 공유)", CopyList, Ic.Copy);
			ToolTipProperties.SetText(copy, "살 것 목록을 글자로 복사 → 카톡 등에 붙여넣기");
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 14) };
			top.Add(_summary);
			top.Add(new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { urgentOnly, copy } }, 1);

			// ── 입력 ──
			(var nameBox, _name) = TextBox();
			(var qtyBox, _qty) = TextBox();
			(var priceBox, _price) = TextBox("", "", Keyboard.Numeric, TextAlignment.End);
			(var memoBox, _memo) = TextBox();
			(var catBox, _category) = ComboBox(ShopCategories.Of(_store.Data), _inCategory, c => { if (!_setting) _inCategory = c; });
			if (!ShopCategories.Of(_store.Data).Contains(_inCategory)) SetCategory(ShopCategories.First(_store.Data));
			(var linkBox, _link) = TextBox();
			_link.Keyboard = Keyboard.Url;
			ToolTipProperties.SetText(linkBox, "쇼핑몰 상품 주소 (쇼핑앱의 '공유' 글을 통째로 붙여넣어도 주소만 골라 넣어요)");
			_link.TextChanged += (_, e) => OnLinkChanged(e.OldTextValue, e.NewTextValue ?? "");
			foreach (var e in new[] { _name, _qty, _price, _memo, _link }) e.Completed += (_, _) => Add();
			_name.TextChanged += (_, e) => OnNameChanged(e.OldTextValue, e.NewTextValue ?? "");
			_cancel = DK.SecondaryButton("취소", CancelEdit);
			_cancel.Margin = new Thickness(0, 0, 6, 0);
			_cancel.IsVisible = false;
			UpdateAddButton();
			var buttons = new HorizontalStackLayout { VerticalOptions = LayoutOptions.End, Children = { _cancel, _addHolder } };
			var fields = DK.Cols("2.2*,8,0.8*,8,1.2*,8,*,8,1.6*,10,Auto", 0,
				Field("살 것", nameBox), new ContentView(), Field("수량", qtyBox), new ContentView(), Field("분류", catBox), new ContentView(),
				Field("예상 금액", priceBox), new ContentView(), Field("메모 (브랜드·가게 등)", memoBox), new ContentView(), buttons);
			// 분류 칸 이름 옆 "편집" (PC와 같음)
			var catEdit = new Label { Text = "편집", FontSize = 11.5, TextColor = DK.Primary, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start };
			ToolTipProperties.SetText(catEdit, "분류 추가·이름 바꾸기·순서·지우기");
			Desktop.Tap(catEdit, () => _ = EditCategories(), null);
			fields.Add(catEdit, 4, 0);

			var (by, bySel) = OwnerRadio(Owners.List, _inBy, o => _inBy = o);
			_bySel = bySel;
			(var urgentRow, _urgent) = CheckRow("급해요", false, v => _inUrgent = v);
			urgentRow.Margin = new Thickness(12, 0, 0, 0);
			var hint = DK.SubText("Enter로 바로 추가 · 쉼표로 여러 개 한 번에 (우유, 계란, 두부) · 예전에 산 물건은 분류·가격 자동 · 링크를 붙여넣으면 이름도 채워요");
			hint.VerticalOptions = LayoutOptions.Center; hint.Margin = new Thickness(16, 0, 0, 0);
			var row2 = new HorizontalStackLayout { Margin = new Thickness(0, 10, 0, 0), Children = { by, urgentRow, hint } };
			var linkRow = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 8, 0, 0) };
			var linkLabel = DK.FieldLabel("링크"); linkLabel.VerticalOptions = LayoutOptions.Center; linkLabel.Margin = new Thickness(0, 0, 10, 0);
			linkRow.Add(linkLabel, 0); linkRow.Add(linkBox, 1); linkRow.Add(_shopName, 2);
			var input = DK.Card(DK.Stack(0, fields, linkRow, row2));
			input.Padding = new Thickness(16, 12);
			input.Margin = new Thickness(0, 0, 0, 14);

			// ── 왼쪽: 살 것 (분류별) ──
			_groupsEmpty.Add(Icon(Desktop.Icons.Cart, Color.FromArgb("#C5CDDA"), 40));
			var emptyText = Empty("살 것이 없어요. 위에서 추가하거나\n오른쪽 '자주 사는 물건'을 눌러보세요.");
			emptyText.HorizontalTextAlignment = TextAlignment.Center;
			_groupsEmpty.Add(emptyText);
			_bulk.Header.Margin = new Thickness(4, 0, 6, 10);
			var todoCard = DK.Card(Rows(("Auto", _bulk.Header), ("*", new Grid { Children = { new ScrollView { Content = _groups }, _groupsEmpty } })));

			// ── 오른쪽: 자주 사는 물건 + 산 것 ──
			_frequentCard.Margin = new Thickness(0, 0, 0, 14);
			_frequentCard.Content = DK.Stack(0, new Label { Text = "자주 사는 물건 (누르면 추가)", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(0, 0, 0, 8) }, _frequent);

			_clearDone.FontSize = 12;
			_clearDone.GestureRecognizers.Clear();
			Desktop.Tap(_clearDone, ClearDone, null);
			ToolTipProperties.SetText(_clearDone, "산 것 목록 비우기 (되돌리기 가능)");
			var doneHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
			doneHead.Add(L("산 것", 13, null, true)); doneHead.Add(_clearDone, 1);
			var doneCard = DK.Card(DK.Stack(0, doneHead, _recordHolder, _doneEmpty, _done));

			var right = new ScrollView { Content = new VerticalStackLayout { Margin = new Thickness(0, 0, 4, 0), Children = { _frequentCard, doneCard } } };
			var body = DK.Cols("*,18,380", 0, todoCard, new ContentView(), right);
			return Rows(("Auto", top), ("Auto", input), ("*", body));
		}

		private static View Field(string label, View input)
		{
			var l = DK.FieldLabel(label);
			l.Margin = new Thickness(0, 0, 0, 3);
			return DK.Stack(0, l, input);
		}

		private void FixUp()
		{
			bool changed = false;
			foreach (var i in _store.Data.Items.Where(i => string.IsNullOrEmpty(i.Id))) { i.Id = Guid.NewGuid().ToString("N"); changed = true; }
			_store.Data.History ??= new();
			if (changed) _store.Save("쇼핑 형식 정리");
		}

		public void Refresh()
		{
			if (_store.ReloadIfChanged()) FixUp();
			Redraw();
		}

		private void Save(string label)
		{
			_store.Save(label);
			if (_store.LastError != null) Toast.Show(_store.LastError);
		}

		private List<(string Category, List<ShopItem> Items)> MakeGroups(IEnumerable<ShopItem> items) => items.GroupBy(i => i.Category)
			.OrderBy(g => ShopCategories.Order(_store.Data, g.Key))
			.Select(g => (g.Key, g.ToList()))   // 분류 안에서는 저장된 순서 (끌어서 바꿈)
			.ToList();

		private static string NameOf(ShopItem i) => i.Name + (string.IsNullOrWhiteSpace(i.Qty) ? "" : $"  ×{i.Qty}");
		private static string PriceText(ShopItem i) => i.Price > 0 ? $"{i.Price:N0}원" : "";

		private void Redraw()
		{
			var todo = _store.Data.Items.Where(i => !i.IsDone).ToList();
			var total = todo.Sum(i => i.Price);
			_summary.Text = todo.Count == 0 ? "살 것이 없어요" : $"살 것 {todo.Count}개" + (todo.Count(i => i.Urgent) is var u && u > 0 ? $" (급한 것 {u}개)" : "") + (total > 0 ? $" · 예상 {total:N0}원" : "");

			// 살 것
			var groups = MakeGroups(_urgentOnly ? todo.Where(i => i.Urgent) : todo);
			_bulk.SetRows(groups.SelectMany(g => g.Items));
			_groups.Children.Clear();
			foreach (var (cat, items) in groups)
			{
				var g = new VerticalStackLayout { Margin = new Thickness(0, 0, 0, 12) };
				g.Add(new Label { Text = $"{cat}  {items.Count}", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Sub, Margin = new Thickness(4, 0, 0, 6) });
				foreach (var it in items) g.Add(TodoRow(it));
				_groups.Add(g);
			}
			_groupsEmpty.IsVisible = groups.Count == 0;

			// 자주 사는 물건
			var inList = todo.Select(i => i.Name).ToHashSet();
			var freq = _store.Data.History.Where(h => !inList.Contains(h.Name)).OrderByDescending(h => h.Count).ThenByDescending(h => h.Last).Take(14).ToList();
			_frequentCard.IsVisible = freq.Count > 0;
			_frequent.Children.Clear();
			foreach (var h in freq) _frequent.Children.Add(FrequentChip(h));

			// 산 것
			var done = _store.Data.Items.Where(i => i.IsDone).OrderByDescending(i => i.DoneAt).ToList();
			var unrec = done.Where(i => string.IsNullOrEmpty(i.LedgerEntryId)).ToList();
			_clearDone.IsVisible = done.Count > 0;
			_doneEmpty.IsVisible = done.Count == 0;
			if (unrec.Count > 0)
			{
				var rec = DK.PrimaryButton($"가계부에 기록 ({unrec.Sum(i => i.Price):N0}원)", () => _ = RecordToLedger(), Desktop.Icons.Wallet);
				rec.Margin = new Thickness(0, 0, 0, 10);
				_recordHolder.Content = rec;
			}
			else _recordHolder.Content = null;
			_recordHolder.IsVisible = unrec.Count > 0;
			_done.Children.Clear();
			foreach (var it in done) _done.Add(DoneRow(it));
		}

		/// <summary>동그란 체크 버튼 (PC CheckCircle)</summary>
		private View CheckCircle(ShopItem it, string tip)
		{
			var ck = Icon(Ic.Check, it.IsDone ? Colors.White : Green, 12);
			ck.HorizontalOptions = LayoutOptions.Center;
			ck.IsVisible = it.IsDone;
			var o = new Border
			{
				WidthRequest = 24, HeightRequest = 24, StrokeShape = new RoundRectangle { CornerRadius = 12 }, StrokeThickness = 2,
				Stroke = it.IsDone ? Green : Color.FromArgb("#C3CAD5"), BackgroundColor = it.IsDone ? Green : Colors.White,
				VerticalOptions = LayoutOptions.Center, Content = ck,
			};
			ToolTipProperties.SetText(o, tip);
			Desktop.Tap(o, () => Toggle(it), null);
			if (!it.IsDone)
			{
				var p = new PointerGestureRecognizer();
				p.PointerEntered += (_, _) => { o.Stroke = Green; ck.IsVisible = true; };
				p.PointerExited += (_, _) => { o.Stroke = Color.FromArgb("#C3CAD5"); ck.IsVisible = false; };
				o.GestureRecognizers.Add(p);
			}
			return o;
		}

		private View TodoRow(ShopItem it)
		{
			var nameRow = new HorizontalStackLayout { Children = { new Label { Text = NameOf(it), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Text } } };
			if (it.Urgent)
				nameRow.Add(new Border
				{
					BackgroundColor = Color.FromArgb("#FDECEC"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
					Padding = new Thickness(6, 0), Margin = new Thickness(8, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
					Content = new Label { Text = "급함", FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense },
				});
			var text = DK.Stack(0, nameRow);
			if (!string.IsNullOrWhiteSpace(it.Memo)) text.Add(new Label { Text = it.Memo, FontSize = 11.5, TextColor = DK.Sub });
			var edit = RowButton(text, () => Edit(it));
			edit.Margin = new Thickness(8, -6, 8, -6);
			edit.VerticalOptions = LayoutOptions.Center;
			ToolTipProperties.SetText(edit, "눌러서 수정");

			var price = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center };
			price.Add(LinkPill(it));
			if (it.Price > 0) price.Add(new Label { Text = PriceText(it), FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(0, 0, 10, 0), VerticalOptions = LayoutOptions.Center });
			price.Add(DK.OwnerBadge(it.AddedBy));

			var del = IconButton(Ic.Close, Color.FromArgb("#9CA3AF"), () => Delete(it), 11);
			del.Margin = new Thickness(6, 0, 0, 0);
			ToolTipProperties.SetText(del, "지우기");

			var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
			g.Add(Reorder.Handle()); g.Add(_bulk.Box(it), 1); g.Add(CheckCircle(it, "샀어요"), 2); g.Add(edit, 3); g.Add(price, 4); g.Add(del, 5);
			var row = new Border
			{
				BackgroundColor = Color.FromArgb("#F8F9FB"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
				Padding = new Thickness(10, 8), Margin = new Thickness(0, 0, 0, 4), Content = g,
			};
			Reorder.Enable(row, it, (a, b) => MoveItem((ShopItem)a, (ShopItem)b));   // 끌어서 순서 바꾸기
			return row;
		}

		/// <summary>링크 버튼: 링크 있으면 "🔗 쿠팡"(열기), 없으면 흐린 "찾기"(네이버 쇼핑 검색) — PC와 같음</summary>
		private static View LinkPill(ShopItem it)
		{
			var has = !string.IsNullOrWhiteSpace(it.Link);
			var bg = has ? Color.FromArgb("#E3F6EC") : Colors.Transparent;
			var pill = new Border
			{
				BackgroundColor = bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(8, 2),
				Margin = new Thickness(0, 0, 10, 0), VerticalOptions = LayoutOptions.Center,
				Content = new Label { Text = has ? $"🔗 {ShopLinks.ShopName(it.Link)}" : "🔍 찾기", FontSize = 11.5, FontAttributes = has ? FontAttributes.Bold : FontAttributes.None, TextColor = has ? Green : Color.FromArgb("#9CA3AF") },
			};
			ToolTipProperties.SetText(pill, has ? $"{it.Link}\n눌러서 열기" : "네이버 쇼핑에서 찾아보기");
			Desktop.Tap(pill, () => _ = OpenUrl(has ? it.Link : ShopLinks.SearchUrl(it.Name)), Color.FromArgb("#CFF0DF"));
			return pill;
		}

		private static async Task OpenUrl(string url)
		{
			var u = ShopLinks.Normalize(url);
			if (u == "") { Toast.Show("링크 주소가 올바르지 않아요"); return; }
			try { await Launcher.Default.OpenAsync(new Uri(u)); }
			catch { Toast.Show("링크를 열지 못했어요"); }
		}

		/// <summary>끌어다 놓기: 저장된 목록에서 자리 옮기기. 다른 분류 위에 놓으면 그 분류로 바뀜</summary>
		private void MoveItem(ShopItem item, ShopItem target)
		{
			var moved = ListOrder.Move(_store.Data.Items, item, target);
			var recat = item.Category != target.Category;
			if (recat) item.Category = target.Category;
			if (!moved && !recat) return;
			Save(recat ? $"쇼핑 분류 바꾸기: {item.Name} → {target.Category}" : ListOrder.Label("쇼핑"));
			Redraw();
		}

		private View DoneRow(ShopItem it)
		{
			var sub = new Label { FontSize = 10.5 };
			var fs = new FormattedString();
			fs.Spans.Add(new Span { Text = it.DoneAt is { } d ? (d.Date == DateTime.Today ? d.ToString("오늘 HH:mm") : d.ToString("M월 d일")) : "", TextColor = DK.Sub });
			if (!string.IsNullOrEmpty(it.LedgerEntryId)) fs.Spans.Add(new Span { Text = " · 가계부 기록됨", TextColor = Green });
			sub.FormattedText = fs;
			var text = new VerticalStackLayout
			{
				Margin = new Thickness(10, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
				Children = { new Label { Text = NameOf(it), FontSize = 13, TextColor = DK.Sub, TextDecorations = TextDecorations.Strikethrough }, sub }
			};
			var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 3) };
			g.Add(CheckCircle(it, "다시 살 것으로")); g.Add(text, 1);
			g.Add(new Label { Text = PriceText(it), FontSize = 12.5, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center }, 2);
			return g;
		}

		private View FrequentChip(ShopHistory h)
		{
			var b = new Border
			{
				BackgroundColor = Color.FromArgb("#F1F4F8"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 },
				Padding = new Thickness(11, 5), Margin = new Thickness(0, 0, 6, 6),
				Content = new HorizontalStackLayout
				{
					Children =
					{
						new Label { Text = "+", FontAttributes = FontAttributes.Bold, TextColor = Green, Margin = new Thickness(0, 0, 5, 0), VerticalOptions = LayoutOptions.Center },
						new Label { Text = h.Name, FontSize = 12.5, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center },
					}
				}
			};
			ToolTipProperties.SetText(b, $"{h.Count}번 샀어요");
			Desktop.Tap(b, () => QuickAdd(h), Color.FromArgb("#E3F6EC"));
			var forget = new MenuFlyoutItem { Text = "목록에서 빼기" };
			forget.Clicked += (_, _) => ForgetFrequent(h);
			FlyoutBase.SetContextFlyout(b, new MenuFlyout { forget });
			return b;
		}

		// ── 입력 ──
		/// <summary>링크 칸에 공유 글 통째로 붙여넣으면 주소만 남기고, 이름이 비었으면 글로 채움 (PC와 같음)</summary>
		private void OnLinkChanged(string? before, string value)
		{
			if (!_setting && ShopLinks.Pasted(before, value) && !value.TrimStart().StartsWith("http", StringComparison.OrdinalIgnoreCase))
			{
				var (text, url) = ShopLinks.Split(value);
				if (string.IsNullOrWhiteSpace(_name.Text) && text != "") _name.Text = text;
				_link.Text = url;
				return;
			}
			_shopName.Text = ShopLinks.ShopName(value) is { Length: > 0 } s ? $"🔗 {s}" : "";
		}

		private void OnNameChanged(string? before, string value)
		{
			// 이름 칸에 링크(공유 글)를 붙여넣으면 링크는 링크 칸으로
			if (!_setting && ShopLinks.Pasted(before, value))
			{
				var (text, url) = ShopLinks.Split(value);
				if (url != "") { _link.Text = url; _name.Text = text; return; }
			}
			if (_setting || _editing != null) return;
			// 예전에 산 적 있으면 분류·가격 채우기
			var h = _store.Data.History.FirstOrDefault(x => x.Name == value.Trim());
			if (h != null)
			{
				SetCategory(h.Category);
				if (string.IsNullOrEmpty(_price.Text) && h.Price > 0) _price.Text = h.Price.ToString("N0");
			}
		}

		/// <summary>분류 편집 창 (폰과 같은 ShopCategoryPage) → 닫으면 분류 칸·목록 새로</summary>
		private async Task EditCategories()
		{
			await ShopCategoryPage.ShowAsync(_store, Redraw);
			var cats = ShopCategories.Of(_store.Data);
			_setting = true;
			_category.ItemsSource = cats;
			_setting = false;
			SetCategory(cats.Contains(_inCategory) ? _inCategory : ShopCategories.First(_store.Data));
			Redraw();
		}

		private void SetCategory(string c)
		{
			_inCategory = c;
			_setting = true;
			_category.SelectedItem = ShopCategories.Of(_store.Data).Contains(c) ? c : null;
			_setting = false;
		}

		private void UpdateAddButton()
		{
			var b = DK.PrimaryButton(_editing != null ? "수정 저장" : "추가", Add);
			b.Padding = new Thickness(18, 8);
			_addHolder.Content = b;
			if (_cancel != null) _cancel.IsVisible = _editing != null;
		}

		private void ClearInputs()
		{
			_setting = true;
			_name.Text = ""; _qty.Text = ""; _price.Text = ""; _memo.Text = ""; _link.Text = "";
			_setting = false;
			_inUrgent = false; _urgent.IsChecked = false;
		}

		private static decimal ParsePrice(string? s) =>
			decimal.TryParse((s ?? "").Replace(",", "").Replace("원", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0;

		private void Add()
		{
			var name = (_name.Text ?? "").Trim();
			if (name == "") { _name.Focus(); return; }

			// "우유, 계란, 두부" 처럼 쉼표로 여러 개를 한 번에
			var names = name.Split(new[] { ',', '，', '、', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
			if (_editing == null && names.Count > 1)
			{
				foreach (var n in names)
				{
					var h = _store.Data.History.FirstOrDefault(x => x.Name == n);
					var item = new ShopItem
					{
						Id = Guid.NewGuid().ToString("N"), AddedDate = DateTime.Now, Name = n, AddedBy = _inBy, Urgent = _inUrgent,
						Category = h?.Category ?? _inCategory, Price = h?.Price ?? 0,
					};
					_store.Data.Items.Add(item);
					Remember(item);
				}
				Save($"쇼핑 추가 {names.Count}개: {string.Join(", ", names)}");
				ClearInputs();
				Redraw();
				Toast.Show($"{names.Count}개를 한 번에 추가했어요");
				_name.Focus();
				return;
			}
			var it = _editing ?? new ShopItem { Id = Guid.NewGuid().ToString("N"), AddedDate = DateTime.Now };
			it.Name = name; it.Qty = (_qty.Text ?? "").Trim(); it.Category = _inCategory; it.Price = ParsePrice(_price.Text); it.Memo = (_memo.Text ?? "").Trim();
			it.AddedBy = _inBy; it.Urgent = _inUrgent; it.Link = ShopLinks.Normalize(_link.Text);
			bool isNew = _editing == null;
			if (isNew) _store.Data.Items.Add(it);
			Remember(it);
			Save($"쇼핑 {(isNew ? "추가" : "수정")}: {name}");
			_editing = null;
			UpdateAddButton();
			ClearInputs();
			Redraw();
			_name.Focus();
		}

		private void Remember(ShopItem it)
		{
			var h = _store.Data.History.FirstOrDefault(x => x.Name == it.Name);
			if (h == null) { h = new ShopHistory { Name = it.Name }; _store.Data.History.Add(h); }
			h.Category = it.Category; if (it.Price > 0) h.Price = it.Price; h.Count++; h.Last = DateTime.Now;
		}

		private void CancelEdit()
		{
			_editing = null;
			UpdateAddButton();
			ClearInputs();
		}

		private void Edit(ShopItem it)
		{
			_editing = it;
			UpdateAddButton();
			_setting = true;
			_name.Text = it.Name; _qty.Text = it.Qty; _price.Text = it.Price > 0 ? it.Price.ToString("N0") : ""; _memo.Text = it.Memo; _link.Text = it.Link ?? "";
			_setting = false;
			_shopName.Text = ShopLinks.ShopName(it.Link) is { Length: > 0 } sn ? $"🔗 {sn}" : "";
			SetCategory(it.Category);
			_inBy = it.AddedBy; _bySel(it.AddedBy);
			_inUrgent = it.Urgent; _urgent.IsChecked = it.Urgent;
			_name.Focus();
		}

		private void Toggle(ShopItem it)
		{
			it.IsDone = !it.IsDone; it.DoneAt = it.IsDone ? DateTime.Now : null;
			Save($"쇼핑 {(it.IsDone ? "샀음" : "다시 살 것")}: {it.Name}");
			Redraw();
			if (it.IsDone) ToastUndo($"'{it.Name}' 샀어요 ✔", () => { it.IsDone = false; it.DoneAt = null; Save($"쇼핑 되돌림: {it.Name}"); Redraw(); });
		}

		private void QuickAdd(ShopHistory h)
		{
			var it = new ShopItem { Id = Guid.NewGuid().ToString("N"), Name = h.Name, Category = h.Category, Price = h.Price, AddedBy = _inBy };
			_store.Data.Items.Add(it); Remember(it);
			Save($"쇼핑 추가: {h.Name}");
			Redraw();
		}

		private void Delete(ShopItem it)
		{
			var idx = _store.Data.Items.IndexOf(it);
			_store.Data.Items.Remove(it);
			Save($"쇼핑 삭제: {it.Name}");
			if (_editing == it) CancelEdit();
			Redraw();
			ToastUndo($"'{it.Name}' 지웠어요", () => { _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it); Save($"쇼핑 복구: {it.Name}"); Redraw(); });
		}

		/// <summary>체크한 살 것 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
		private void DeleteMany(List<ShopItem> del)
		{
			var removed = del.Select(it => (Idx: _store.Data.Items.IndexOf(it), Item: it)).Where(x => x.Idx >= 0).OrderBy(x => x.Idx).ToList();
			foreach (var it in del) _store.Data.Items.Remove(it);
			Save($"쇼핑 삭제: {removed.Count}개");
			if (_editing != null && del.Contains(_editing)) CancelEdit();
			Redraw();
			ToastUndo($"{removed.Count}개를 지웠어요", () =>
			{
				foreach (var (idx, it) in removed) _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it);
				Save($"쇼핑 복구: {removed.Count}개");
				Redraw();
			});
		}

		private void ClearDone()
		{
			var done = _store.Data.Items.Where(i => i.IsDone).ToList();
			if (done.Count == 0) return;
			_store.Data.Items.RemoveAll(i => i.IsDone);
			Save($"산 것 정리 {done.Count}개");
			Redraw();
			ToastUndo($"산 것 {done.Count}개를 정리했어요", () => { _store.Data.Items.AddRange(done); Save("산 것 정리 취소"); Redraw(); });
		}

		private void ForgetFrequent(ShopHistory h)
		{
			_store.Data.History.Remove(h);
			Save($"자주 사는 물건에서 뺌: {h.Name}");
			Redraw();
		}

		/// <summary>살 것 목록을 글자로 복사 (카톡으로 보내기 좋게)</summary>
		private async void CopyList()
		{
			var todo = _store.Data.Items.Where(i => !i.IsDone).ToList();
			if (todo.Count == 0) { Toast.Show("복사할 살 것이 없어요"); return; }
			var sb = new System.Text.StringBuilder();
			sb.AppendLine($"🛒 장볼 것 ({DateTime.Today:M/d}) · {todo.Count}개");
			foreach (var (cat, items) in MakeGroups(todo))
			{
				sb.AppendLine();
				sb.AppendLine($"[{cat}]");
				foreach (var i in items)
				{
					sb.AppendLine($"☐ {NameOf(i)}" + (i.Urgent ? " ‼급함" : "") + (string.IsNullOrWhiteSpace(i.Memo) ? "" : $" ({i.Memo})") + (i.Price > 0 ? $" · {i.Price:N0}원" : ""));
					if (!string.IsNullOrWhiteSpace(i.Link)) sb.AppendLine($"   {i.Link}");
				}
			}
			var total = todo.Sum(i => i.Price);
			if (total > 0) { sb.AppendLine(); sb.AppendLine($"예상 {total:N0}원"); }
			try { await Clipboard.Default.SetTextAsync(sb.ToString().TrimEnd()); Toast.Show("목록을 복사했어요. 카톡에 붙여넣기(⌘V) 하세요"); }
			catch { Toast.Show("복사하지 못했어요. 잠시 뒤 다시 눌러주세요"); }
		}

		/// <summary>산 것(가계부에 아직 안 적은 것)을 한 번에 가계부 지출로 (PC와 같은 규칙, 입력은 내역 화면에서)</summary>
		private async Task RecordToLedger()
		{
			var items = _store.Data.Items.Where(i => i.IsDone && string.IsNullOrEmpty(i.LedgerEntryId)).ToList();
			if (items.Count == 0) { Toast.Show("가계부에 적을 산 것이 없어요"); return; }
			var food = items.Count(i => i.Category is "식품" or "간식/음료");
			var names = string.Join(", ", items.Select(i => i.Name).Take(6)) + (items.Count > 6 ? $" 외 {items.Count - 6}개" : "");
			var entry = new LedgerEntry
			{
				Type = EntryTypes.Expense, Date = DateTime.Today, Amount = items.Sum(i => i.Price),
				Category = food * 2 >= items.Count ? "식비" : "생활용품",
				Description = "장보기", Memo = names, Owner = items.GroupBy(i => i.AddedBy).OrderByDescending(g => g.Count()).First().Key,
			};
			var vm = new EntryEditorVM(entry, null, entry.Owner, isCopy: true)
			{
				TitleOverride = "장본 것 가계부에 기록",
				BeforeSave = e =>
				{
					foreach (var i in items) i.LedgerEntryId = e.Id;
					Save($"쇼핑 → 가계부 기록 {items.Count}개");
					Toast.Show($"가계부에 기록했어요 ({items.Count}개)");
				},
			};
			await EntryPage.OpenAsync(vm);
		}
	}
}
