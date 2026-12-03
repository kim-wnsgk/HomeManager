using System.Text;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 "내역" 탭 — PC HistoryView(HomeManager.Transaction/Views/HistoryView.xaml)를 옮김.
/// 기간 바 + 필터 카드(구분·분류·결제수단·카드·검색) + 합계/버튼 줄 + 표(날짜·사용자·구분·분류·내용·결제수단/계좌·금액)
/// </summary>
public static class HistoryDesk
{
	private const string All = "전체";
	/// <summary>한 번에 그리는 줄 수 (PC는 가상화 표라 제한 없음. 맥은 '더 보기'로 늘림)</summary>
	private const int PageSize = 300;

	private static LedgerStore Store => AppState.Store;

	public static Page Create()
	{
		// ── 상태 (PC HistoryViewModel + PeriodPageBase) ──
		var period = new PeriodState();
		string typeF = All, catF = All, methodF = All, cardF = "", search = "";
		LedgerEntry? selected = null;
		List<LedgerEntry> rows = new();
		int shown = PageSize;
		bool quiet = false;
		Action refresh = () => { };

		// ── 기간 바 + 사람 ──
		var periodBar = PeriodBar(period, () => refresh());
		var (ownerSeg, ownerDraw) = OwnerSeg();
		var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 12) };
		top.Add(periodBar.View, 0);
		top.Add(ownerSeg, 1);

		// ── 필터 카드 ──
		var typePicker = NewPicker(96, new[] { All }.Concat(EntryTypes.List).ToList());
		var catPicker = NewPicker(115, new List<string> { All });
		var methodPicker = NewPicker(100, new[] { All }.Concat(PayMethods.List).ToList());
		var cardPicker = NewPicker(150, new List<string> { "전체 카드" });
		List<string> cardIds = new() { "" };
		var searchBox = new Entry { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, WidthRequest = 130 };
		typePicker.Picker.SelectedIndex = 0; catPicker.Picker.SelectedIndex = 0; methodPicker.Picker.SelectedIndex = 0; cardPicker.Picker.SelectedIndex = 0;

		typePicker.Picker.SelectedIndexChanged += (_, _) => { if (quiet) return; typeF = typePicker.Picker.SelectedItem as string ?? All; refresh(); };
		catPicker.Picker.SelectedIndexChanged += (_, _) => { if (quiet) return; catF = catPicker.Picker.SelectedItem as string ?? All; refresh(); };
		methodPicker.Picker.SelectedIndexChanged += (_, _) => { if (quiet) return; methodF = methodPicker.Picker.SelectedItem as string ?? All; refresh(); };
		cardPicker.Picker.SelectedIndexChanged += (_, _) =>
		{
			if (quiet) return;
			var i = cardPicker.Picker.SelectedIndex;
			cardF = i > 0 && i < cardIds.Count ? cardIds[i] : "";
			refresh();
		};
		// PC: UpdateSourceTrigger=PropertyChanged, Delay=250
		CancellationTokenSource? cts = null;
		searchBox.TextChanged += (_, e) =>
		{
			if (quiet) return;
			cts?.Cancel();
			var c = cts = new CancellationTokenSource();
			Task.Delay(250, c.Token).ContinueWith(t =>
			{
				if (t.IsCanceled) return;
				MainThread.BeginInvokeOnMainThread(() => { search = e.NewTextValue ?? ""; refresh(); });
			});
		};

		var filters = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.End };
		filters.Add(FilterField("구분", typePicker.View));
		filters.Add(FilterField("분류", catPicker.View));
		filters.Add(FilterField("결제수단", methodPicker.View));
		filters.Add(FilterField("카드", cardPicker.View));
		var searchInput = DK.Input(searchBox); searchInput.WidthRequest = 150; searchInput.HeightRequest = 32; searchInput.Padding = new Thickness(8, 0);
		filters.Add(FilterField("검색 (내용·메모·금액)", searchInput));
		var clear = DK.LinkButton("필터 초기화", () =>
		{
			quiet = true;
			typeF = All; catF = All; methodF = All; cardF = ""; search = "";
			typePicker.Picker.SelectedIndex = 0; catPicker.Picker.SelectedIndex = 0; methodPicker.Picker.SelectedIndex = 0; cardPicker.Picker.SelectedIndex = 0;
			searchBox.Text = "";
			quiet = false;
			refresh();
		});
		clear.Margin = new Thickness(0, 0, 0, 12);
		filters.Add(clear);
		var filterCard = DK.Card(filters, 0);
		filterCard.Padding = new Thickness(14, 10);
		filterCard.Margin = new Thickness(0, 0, 0, 12);

		// ── 합계 / 버튼 ──
		var sumLabel = new Label { FontSize = 14, VerticalOptions = LayoutOptions.Center };
		var dupButton = DK.SecondaryButton("복사해서 새로", () => { if (Need(selected)) _ = Duplicate(selected!); });
		ToolTipProperties.SetText(dupButton, "선택한 내역을 오늘 날짜로 복사");
		// 체크해서 여러 개 지우기 (체크 상태는 화면에만, 저장 데이터에는 안 넣음)
		var checkedSet = new HashSet<LedgerEntry>();
		var rowChecks = new Dictionary<LedgerEntry, CheckBox>();
		bool checkSync = false;
		DateTime lastCheck = DateTime.MinValue;
		var allBox = new CheckBox { Color = DK.Primary, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center, MinimumHeightRequest = 0, MinimumWidthRequest = 0, HeightRequest = 26, WidthRequest = 26, Margin = new Thickness(4, 0) };
		ToolTipProperties.SetText(allBox, "전체 선택");
		var delChecked = DK.DangerButton("선택 삭제 (0)", () => _ = DeleteChecked());
		ToolTipProperties.SetText(delChecked, "체크한 내역을 한 번에 삭제");
		var delCheckedLabel = ((Layout)delChecked.Content).Children.OfType<Label>().First();
		delChecked.IsVisible = false;
		void updateChecked()
		{
			var n = checkedSet.Count;
			delChecked.IsVisible = n > 0;
			delCheckedLabel.Text = $"선택 삭제 ({n})";
			checkSync = true;
			allBox.IsChecked = rows.Count > 0 && n == rows.Count;
			checkSync = false;
		}
		allBox.CheckedChanged += (_, e) =>
		{
			if (checkSync) return;
			// 지금 보이는(필터된) 내역 모두
			if (e.Value) foreach (var r in rows) checkedSet.Add(r); else checkedSet.Clear();
			checkSync = true;
			foreach (var (en, cb) in rowChecks) cb.IsChecked = checkedSet.Contains(en);
			checkSync = false;
			updateChecked();
		};
		async Task DeleteChecked()
		{
			var list = rows.Where(checkedSet.Contains).ToList();
			if (list.Count == 0) return;
			if (!await Shell.Current.DisplayAlert("삭제 확인", $"{list.Count}개를 삭제할까요?", "삭제", "취소")) return;
			// 한 개 삭제와 같은 방법으로 지우고 한 번만 저장 (되돌리기 한 번에)
			foreach (var e in list) Store.Data.Entries.Remove(e);
			checkedSet.Clear();
			AppState.Save($"삭제: {list.Count}개");
		}
		var buttons = DK.Row(8,
			DK.SecondaryButton("엑셀(CSV)로 내보내기", () => _ = ExportCsvAsync(rows, period)),
			dupButton,
			DK.SecondaryButton("수정", () => { if (Need(selected)) _ = Edit(selected!); }),
			DK.DangerButton("삭제", () => { if (Need(selected)) Delete(selected!); }),
			delChecked);
		var sumRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(2, 0, 0, 10) };
		sumRow.Add(sumLabel, 0);
		sumRow.Add(buttons, 1);

		// ── 표 (PC LedgerGrid) ──
		var rowGrids = new Dictionary<LedgerEntry, Grid>();
		Grid? selGrid = null;
		void select(LedgerEntry e)
		{
			selected = e;
			if (selGrid != null) selGrid.Background = null;
			selGrid = rowGrids.GetValueOrDefault(e);
			if (selGrid != null) selGrid.Background = new SolidColorBrush(Color.FromArgb("#E3EAFB"));
		}

		var cols = new List<DK.Col>
		{
			// 체크 칸 (머리줄은 아래에서 "전체 선택" 체크로 바꿈)
			new("", "40", o =>
			{
				var e = (LedgerEntry)o;
				var cb = new CheckBox { IsChecked = checkedSet.Contains(e), Color = DK.Primary, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center, MinimumHeightRequest = 0, MinimumWidthRequest = 0, HeightRequest = 26, WidthRequest = 26, Margin = new Thickness(4, 0) };
				cb.CheckedChanged += (_, a) =>
				{
					if (checkSync) return;
					lastCheck = DateTime.Now;
					if (a.Value) checkedSet.Add(e); else checkedSet.Remove(e);
					updateChecked();
				};
				rowChecks[e] = cb;
				return cb;
			}),
			new("날짜", "125", o =>
			{
				var e = (LedgerEntry)o;
				var l = Cell(e.Date.ToString("yyyy.MM.dd (ddd)"));
				// 줄 Grid에 붙으면: 더블클릭 = 수정, 선택 표시용으로 기억
				l.ParentChanged += (_, _) =>
				{
					if (l.Parent is not Grid g) return;
					rowGrids[e] = g;
					var dbl = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
					// 체크 칸을 빠르게 두 번 눌렀을 때는 수정 창을 열지 않음
					dbl.Tapped += (_, _) => { if ((DateTime.Now - lastCheck).TotalMilliseconds > 600) _ = Edit(e); };
					g.GestureRecognizers.Add(dbl);
					if (ReferenceEquals(e, selected)) select(e);
				};
				return l;
			}),
			new("사용자", "70", o => DK.OwnerBadge(((LedgerEntry)o).Owner)),
			new("구분", "72", o => { var e = (LedgerEntry)o; var l = Cell(e.Type); l.TextColor = TypeColor(e.Type); l.FontAttributes = FontAttributes.Bold; return l; }),
			DK.TextCol("분류", "100", o => ((LedgerEntry)o).Category),
			new("내용", "*", o =>
			{
				var e = (LedgerEntry)o;
				var l = Cell("");
				var fs = new FormattedString();
				fs.Spans.Add(new Span { Text = Desc(e) });
				if (!string.IsNullOrEmpty(e.Memo)) fs.Spans.Add(new Span { Text = "  " + e.Memo, TextColor = DK.Sub, FontSize = 11 });
				l.FormattedText = fs;
				if (!string.IsNullOrEmpty(e.Memo)) ToolTipProperties.SetText(l, e.Memo);
				return l;
			}),
			new("결제수단 / 계좌", "250", o =>
			{
				var t = Store.EntryMethodLabel((LedgerEntry)o);
				var l = Cell(t);
				if (t != "") ToolTipProperties.SetText(l, t);
				return l;
			}),
			new("금액", "120", o =>
			{
				var e = (LedgerEntry)o;
				var l = Cell(AmountText(e));
				l.HorizontalTextAlignment = TextAlignment.End; l.FontAttributes = FontAttributes.Bold; l.TextColor = TypeColor(e.Type);
				return l;
			}, TextAlignment.End),
		};
		var (tableView, fill) = DK.Table(cols, null, o => select((LedgerEntry)o), "조건에 맞는 내역이 없어요.");
		// 머리줄 첫 칸 = "전체 선택" 체크
		if (tableView is VerticalStackLayout hv && hv.Children.Count > 0 && hv.Children[0] is Grid hg)
		{
			var old = hg.Children.OfType<View>().FirstOrDefault(c => Grid.GetColumn(c) == 0);
			if (old != null) hg.Children.Remove(old);
			hg.Add(allBox, 0, 0);
		}

		// 머리줄은 고정, 줄만 스크롤 (PC DataGrid처럼)
		Label more = null!;
		more = DK.LinkButton("", () => { shown += PageSize; draw(); });
		more.HorizontalOptions = LayoutOptions.Center; more.Margin = new Thickness(0, 10, 0, 14);
		var tableGrid = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		if (tableView is VerticalStackLayout tv && tv.Children.Count == 3 && tv.Children[2] is View body)
		{
			tv.Children.Remove(body);
			tableGrid.Add(tv, 0, 0);
			tableGrid.Add(new ScrollView { Content = new VerticalStackLayout { Children = { body, more } } }, 0, 1);
		}
		else
		{
			tableGrid.Add(new ScrollView { Content = new VerticalStackLayout { Children = { tableView, more } } }, 0, 1);
		}
		var tableCard = DK.Card(tableGrid, 0);
		// 둥근 모서리 안으로 머리줄이 넘치지 않게
		tableCard.StrokeShape = new RoundRectangle { CornerRadius = 12 };

		void draw()
		{
			rowGrids.Clear(); selGrid = null; rowChecks.Clear();
			fill(rows.Take(shown).ToList());
			var left = rows.Count - shown;
			more.IsVisible = left > 0;
			more.Text = $"더 보기 ({left:N0}건 남음)";
		}

		// ── 새로 그리기 (PC HistoryViewModel.Refresh) ──
		refresh = () =>
		{
			ownerDraw(AppState.Owner);
			periodBar.Update();

			// 분류/카드 목록은 설정에서 바뀔 수 있음
			quiet = true;
			var catList = new[] { All }.Concat(Store.Data.ExpenseCategories).Concat(Store.Data.IncomeCategories).Distinct().ToList();
			SetItems(catPicker.Picker, catList, catF);
			if (!catList.Contains(catF)) catF = All;
			var cards = Store.Data.Cards.ToList();
			cardIds = new[] { "" }.Concat(cards.Select(c => c.Id)).ToList();
			var cardNames = new[] { "전체 카드" }.Concat(cards.Select(c => Opt.Of(c).Display)).ToList();
			if (!cardIds.Contains(cardF)) cardF = "";
			SetItems(cardPicker.Picker, cardNames, cardNames[cardIds.IndexOf(cardF)]);
			quiet = false;

			var q = Store.Query(period.From, period.To, AppState.Owner);
			if (typeF != All) q = q.Where(e => e.Type == typeF);
			if (catF != All) q = q.Where(e => e.Category == catF);
			if (methodF != All) q = q.Where(e => e.Type == EntryTypes.Expense && e.Method == methodF);
			if (!string.IsNullOrEmpty(cardF)) q = q.Where(e => e.CardId == cardF || e.ToCardId == cardF);
			if (!string.IsNullOrWhiteSpace(search))
			{
				var s = search.Trim();
				q = q.Where(e => e.Description.Contains(s, StringComparison.OrdinalIgnoreCase)
							  || e.Memo.Contains(s, StringComparison.OrdinalIgnoreCase)
							  || e.Category.Contains(s, StringComparison.OrdinalIgnoreCase)
							  || e.Amount.ToString().Contains(s.Replace(",", "")));
			}
			rows = q.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList();
			if (selected != null && !rows.Contains(selected)) selected = null;
			// 다시 그려도 아직 보이는 내역의 체크는 유지
			var rowSet = rows.ToHashSet();
			checkedSet.RemoveWhere(e => !rowSet.Contains(e));
			updateChecked();

			decimal sum(string t) => rows.Where(e => e.Type == t).Sum(e => e.Amount);
			var fs = new FormattedString();
			fs.Spans.Add(new Span { Text = $"{rows.Count}건", FontAttributes = FontAttributes.Bold, TextColor = DK.Text });
			void part(string name, decimal v, Color c)
			{
				fs.Spans.Add(new Span { Text = $"   {name} ", TextColor = DK.Sub });
				fs.Spans.Add(new Span { Text = $"{v:N0}원", TextColor = c, FontAttributes = FontAttributes.Bold });
			}
			part("수입", sum(EntryTypes.Income), DK.Income);
			part("지출", sum(EntryTypes.Expense), DK.Expense);
			part("이체", sum(EntryTypes.Transfer), DK.Text);
			part("카드대금", sum(EntryTypes.CardPayment), DK.CardPay);
			sumLabel.FormattedText = fs;

			shown = PageSize;
			draw();
		};

		var root = new Grid
		{
			RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
		};
		root.Add(top, 0, 0);
		root.Add(filterCard, 0, 1);
		root.Add(sumRow, 0, 2);
		root.Add(tableCard, 0, 3);

		return new DK.DPage("내역", () => refresh()) { Content = root };
	}

	// ── 동작 (PC HistoryViewModel의 명령) ──
	private static bool Need(LedgerEntry? e)
	{
		if (e == null) Toast.Show("표에서 내역을 먼저 골라 주세요.");
		return e != null;
	}

	private static Task Edit(LedgerEntry e) => EntryPage.OpenAsync(new EntryEditorVM(e, null, e.Owner));

	private static Task Duplicate(LedgerEntry e)
	{
		var copy = new LedgerEntry
		{
			Date = DateTime.Today, Owner = e.Owner, Type = e.Type, Amount = e.Amount, Category = e.Category,
			Description = e.Description, Method = e.Method, CardId = e.CardId, AccountId = e.AccountId,
			ToAccountId = e.ToAccountId, ToCardId = e.ToCardId, Memo = e.Memo
		};
		return EntryPage.OpenAsync(new EntryEditorVM(copy, null, e.Owner, isCopy: true));
	}

	private static void Delete(LedgerEntry e)
	{
		// PC와 같이 바로 삭제 (되돌리기 가능)
		Store.Data.Entries.Remove(e);
		AppState.Save($"삭제: {Desc(e)} {AmountText(e)}");
	}

	/// <summary>PC CsvExport와 같은 형식. 맥에서는 파일을 만들어 공유 창(저장·보내기)을 띄움</summary>
	private static async Task ExportCsvAsync(List<LedgerEntry> rows, PeriodState p)
	{
		try
		{
			static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
			var sb = new StringBuilder();
			sb.AppendLine("날짜,사용자,구분,분류,내용,금액,결제수단,카드,계좌,받는계좌/카드,할부,메모");
			foreach (var e in rows.OrderBy(e => e.Date))
			{
				sb.AppendLine(string.Join(",",
					e.Date.ToString("yyyy-MM-dd"), Q(e.Owner), Q(e.Type), Q(e.Category), Q(e.Description),
					e.Amount.ToString("0"), Q(e.Type == EntryTypes.Expense ? e.Method : ""), Q(Store.CardName(e.CardId)),
					Q(Store.AccountName(e.AccountId)),
					Q(!string.IsNullOrEmpty(e.ToCardId) ? Store.CardName(e.ToCardId) : Store.AccountName(e.ToAccountId)),
					e.Installment > 1 ? e.Installment.ToString() : "", Q(e.Memo)));
			}
			var path = System.IO.Path.Combine(FileSystem.CacheDirectory, $"가계부_{p.From:yyyyMMdd}-{p.To:yyyyMMdd}.csv");
			await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(true));
			await Share.Default.RequestAsync(new ShareFileRequest { Title = "내보내기", File = new ShareFile(path, "text/csv") });
			Toast.Show($"{rows.Count}건을 CSV로 만들었어요.");
		}
		catch (Exception ex) { await Shell.Current.DisplayAlert("내보내기", ex.Message, "확인"); }
	}

	// ── 공통 조각 (달력 탭에서도 씀) ──
	internal static string Desc(LedgerEntry e) => string.IsNullOrWhiteSpace(e.Description) ? e.Category : e.Description;

	/// <summary>PC EntryRow.AmountText</summary>
	internal static string AmountText(LedgerEntry e) => e.Type switch
	{
		EntryTypes.Income => $"+{e.Amount:N0}원",
		EntryTypes.Transfer or EntryTypes.CardPayment => $"{e.Amount:N0}원",
		_ => $"-{e.Amount:N0}원",
	};

	/// <summary>PC EntryTypeBrushConverter</summary>
	internal static Color TypeColor(string type) => type switch
	{
		EntryTypes.Income => DK.Income,
		EntryTypes.Transfer => Color.FromArgb("#7F8C8D"),
		EntryTypes.CardPayment => DK.CardPay,
		_ => DK.Expense,
	};

	private static Label Cell(string text) => new()
	{
		Text = text, FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1,
	};

	/// <summary>PC 머리글의 사람 고르기(전체/남편/아내/공동) — 맥 머리글에 없어서 내용 위에 둠</summary>
	internal static (View View, Action<string> Draw) OwnerSeg()
	{
		var (v, draw) = DK.Seg(new[] { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint }, AppState.Owner, o => AppState.Owner = o);
		v.HorizontalOptions = LayoutOptions.End; v.VerticalOptions = LayoutOptions.Center;
		v.Margin = new Thickness(0, 6, 0, 0);
		v.IsVisible = false; // PC처럼 머리글(Desktop.Header)로 옮김
		return (v, draw);
	}

	/// <summary>PC SmallButton (SecondaryButton보다 작은 글씨·여백)</summary>
	internal static Border SmallButton(string text, Action onTap, Color? fg = null, Color? bg = null)
	{
		var b = DK.SecondaryButton(text, onTap);
		b.Padding = new Thickness(8, 3);
		if (bg != null) b.BackgroundColor = bg;
		if (b.Content is Layout l)
			foreach (var lab in l.Children.OfType<Label>()) { lab.FontSize = 12; if (fg != null) lab.TextColor = fg; }
		return b;
	}

	internal const string ChevronLeft = "M15 5 L8 12 L15 19";
	internal const string ChevronRight = "M9 5 L16 12 L9 19";

	/// <summary>PC IconButton (투명 바탕, 마우스 올리면 옅은 회색)</summary>
	internal static Border IconButton(string icon, Action onTap, string? tip = null)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(10, 6), VerticalOptions = LayoutOptions.Center, Content = Desktop.Icon(icon, DK.Text, 12),
		};
		if (tip != null) ToolTipProperties.SetText(b, tip);
		Desktop.Tap(b, onTap, DK.Hover);
		return b;
	}

	private static (View View, Picker Picker) NewPicker(double width, List<string> items)
	{
		var p = new Picker { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, ItemsSource = items };
		var b = DK.Input(p);
		b.WidthRequest = width; b.HeightRequest = 32;
		return (b, p);
	}

	private static void SetItems(Picker p, List<string> items, string sel)
	{
		if (p.ItemsSource is List<string> old && old.SequenceEqual(items)) { p.SelectedIndex = Math.Max(0, items.IndexOf(sel)); return; }
		p.ItemsSource = items;
		p.SelectedIndex = Math.Max(0, items.IndexOf(sel));
	}

	private static View FilterField(string label, View input)
	{
		var l = DK.FieldLabel(label); l.Margin = new Thickness(0, 0, 0, 3);
		var s = DK.Stack(0, l, input);
		s.Margin = new Thickness(0, 0, 12, 6);
		return s;
	}

	// ── 기간 바 (PC PeriodBar + PeriodPageBase) ──
	internal class PeriodState
	{
		public const string Monthly = "월별";
		public const string Custom = "직접 선택";
		public static readonly string[] List = { Monthly, "최근 3개월", "최근 6개월", "올해", "작년", "전체", Custom };

		public string Period = Monthly;
		public DateTime Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
		public DateTime From, To;
		public PeriodState() { From = Month; To = Month.AddMonths(1).AddDays(-1); }

		public bool IsMonthMode => Period == Monthly;
		public bool IsCustomMode => Period == Custom;
		public bool IsThisMonth => Month.Year == DateTime.Today.Year && Month.Month == DateTime.Today.Month;

		public void SetPeriod(string p)
		{
			Period = p;
			if (p == Custom) return;
			if (p == Monthly) { From = Month; To = Month.AddMonths(1).AddDays(-1); }
			else (From, To) = Range(p);
		}
		public void MoveMonth(int delta)
		{
			Period = Monthly;
			Month = delta == 0 ? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1) : Month.AddMonths(delta);
			From = Month; To = Month.AddMonths(1).AddDays(-1);
		}
		public static (DateTime from, DateTime to) Range(string p)
		{
			var t = DateTime.Today;
			var m = new DateTime(t.Year, t.Month, 1);
			return p switch
			{
				"최근 3개월" => (m.AddMonths(-2), m.AddMonths(1).AddDays(-1)),
				"최근 6개월" => (m.AddMonths(-5), m.AddMonths(1).AddDays(-1)),
				"올해" => (new DateTime(t.Year, 1, 1), new DateTime(t.Year, 12, 31)),
				"작년" => (new DateTime(t.Year - 1, 1, 1), new DateTime(t.Year - 1, 12, 31)),
				"전체" => (new DateTime(2000, 1, 1), new DateTime(2100, 12, 31)),
				_ => (m, m.AddMonths(1).AddDays(-1)),
			};
		}
	}

	internal static (View View, Action Update) PeriodBar(PeriodState s, Action changed)
	{
		bool quiet = false;
		var label = new Label { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, MinimumWidthRequest = 104, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center };
		var nav = new Border
		{
			BackgroundColor = Colors.White, Stroke = DK.FieldLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = 2, HeightRequest = 36, VerticalOptions = LayoutOptions.Center,
			Content = DK.Row(0,
				IconButton(ChevronLeft, () => { s.MoveMonth(-1); changed(); }, "이전 달"),
				label,
				IconButton(ChevronRight, () => { s.MoveMonth(1); changed(); }, "다음 달")),
		};
		var thisMonth = SmallButton("이번 달", () => { s.MoveMonth(0); changed(); });
		thisMonth.Margin = new Thickness(8, 0, 0, 0); thisMonth.Padding = new Thickness(12, 0); thisMonth.HeightRequest = 32; thisMonth.VerticalOptions = LayoutOptions.Center;

		var picker = new Picker { FontSize = 13, TextColor = DK.Text, ItemsSource = PeriodState.List, SelectedIndex = 0, VerticalOptions = LayoutOptions.Center };
		var pickerBox = DK.Input(picker); pickerBox.WidthRequest = 118; pickerBox.HeightRequest = 32; pickerBox.Margin = new Thickness(10, 0, 0, 0); pickerBox.VerticalOptions = LayoutOptions.Center;
		ToolTipProperties.SetText(pickerBox, "여러 달을 한 번에 보기");
		picker.SelectedIndexChanged += (_, _) => { if (quiet || picker.SelectedItem is not string p) return; s.SetPeriod(p); changed(); };

		var from = new DatePicker { FontSize = 13, Format = "yyyy.MM.dd", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		var to = new DatePicker { FontSize = 13, Format = "yyyy.MM.dd", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		from.DateSelected += (_, e) => { if (quiet) return; s.From = e.NewDate; changed(); };
		to.DateSelected += (_, e) => { if (quiet) return; s.To = e.NewDate; changed(); };
		var fromBox = DK.Input(from); fromBox.WidthRequest = 130; fromBox.HeightRequest = 32;
		var toBox = DK.Input(to); toBox.WidthRequest = 130; toBox.HeightRequest = 32;
		var custom = DK.Row(0, fromBox, new Label { Text = "~", TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0) }, toBox);
		custom.Margin = new Thickness(10, 0, 0, 0); custom.VerticalOptions = LayoutOptions.Center;
		var range = DK.SubText(""); range.VerticalOptions = LayoutOptions.Center; range.Margin = new Thickness(10, 0, 0, 0);

		var row = DK.Row(0, nav, thisMonth, pickerBox, custom, range);
		row.HorizontalOptions = LayoutOptions.Start; row.VerticalOptions = LayoutOptions.Center;

		void update()
		{
			quiet = true;
			label.Text = s.IsMonthMode ? s.Month.ToString("yyyy년 M월") : s.Period;
			label.TextColor = s.IsMonthMode ? DK.Text : DK.Sub;
			thisMonth.IsVisible = !s.IsThisMonth;
			picker.SelectedIndex = Array.IndexOf(PeriodState.List, s.Period);
			custom.IsVisible = s.IsCustomMode;
			from.Date = s.From; to.Date = s.To;
			range.IsVisible = !s.IsMonthMode && !s.IsCustomMode;
			range.Text = $"{s.From:yyyy.MM.dd} ~ {s.To:yyyy.MM.dd}";
			quiet = false;
		}
		update();
		return (row, update);
	}
}
