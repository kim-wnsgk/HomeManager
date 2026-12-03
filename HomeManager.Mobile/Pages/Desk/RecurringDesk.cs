using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 '고정·예정' 탭 (PC RecurringView / RecurringViewModel).
/// 왼쪽: 매달/매주/매년 반복 목록, 오른쪽: 나갈 예정 / 들어올 예정
/// </summary>
public static class RecurringDesk
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;
	private static readonly int[] RangeList = { 30, 60, 90, 180, 365 };

	public static Page Create()
	{
		var host = new ContentView();
		int rangeDays = 60;
		void refresh() => host.Content = Build(rangeDays, d => { rangeDays = d; refresh(); });
		return new DK.DPage("고정·예정", refresh) { Content = host };
	}

	private record RecurringRow(RecurringItem Item, string MethodText, DateTime? NextDate)
	{
		public string AmountText => (Item.Type == EntryTypes.Income ? "+" : Item.Type == EntryTypes.Expense ? "-" : "") + $"{Item.Amount:N0}원";
		public string NextText => !Item.IsActive ? "중지됨" : NextDate.HasValue ? $"다음 {NextDate:yyyy.MM.dd (ddd)}" : "종료";
		public string ToggleText => Item.IsActive ? "중지" : "재개";
		public string PeriodText => Item.EndDate.HasValue ? $"~{Item.EndDate:yyyy.MM.dd}까지" : "";
		public decimal MonthlyEquivalent
		{
			get
			{
				var n = Math.Max(1, Item.Interval);
				return Item.Cycle switch
				{
					Cycles.Weekly => Math.Round(Item.Amount * 52m / 12m / n, 0),
					Cycles.Yearly => Math.Round(Item.Amount / 12m / n, 0),
					_ => Math.Round(Item.Amount / n, 0),
				};
			}
		}
	}

	private static RecurringRow Row(RecurringItem r) => new(r,
		r.Type == EntryTypes.Transfer ? $"{Store.AccountName(r.AccountId)} → {Store.AccountName(r.ToAccountId)}"
		: r.Type == EntryTypes.Income ? Store.AccountName(r.AccountId)
		: Store.MethodLabel(r.Method, r.CardId, r.AccountId),
		Store.PendingOccurrences(r, DateTime.Today.AddYears(5)).Cast<DateTime?>().FirstOrDefault());

	private static View Build(int rangeDays, Action<int> setRange)
	{
		var owner = AppState.Owner;
		var today = DateTime.Today;
		var items = Data.Recurrings.Where(r => LedgerStore.OwnerMatch(r.Owner, owner)).Select(Row)
			.OrderByDescending(r => r.Item.IsActive).ToList();   // 중지한 건 뒤로, 나머지는 저장된 순서 (끌어서 바꿈)
		var fixedExpense = items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Expense).Sum(i => i.MonthlyEquivalent);
		var fixedIncome = items.Where(i => i.Item.IsActive && i.Item.Type == EntryTypes.Income).Sum(i => i.MonthlyEquivalent);
		var upcoming = Store.GetUpcoming(today.AddDays(rangeDays), owner);
		var upcomingExpense = upcoming.Where(u => u.Type == EntryTypes.Expense).Sum(u => u.Amount);
		var overdue = upcoming.Count(u => u.IsOverdue);

		// ── 왼쪽: 고정 항목 ──
		var leftHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		var title = DK.CardTitle("매달/매주/매년 반복"); title.Margin = 0; title.VerticalOptions = LayoutOptions.Center;
		leftHead.Add(title, 0);
		leftHead.Add(DK.PrimaryButton("＋ 고정 항목 추가", () => _ = HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(null))), 1);

		var sums = DK.Row(16,
			Sum("월 고정지출 ", fixedExpense, DK.Expense),
			Sum("월 고정수입 ", fixedIncome, DK.Income));
		sums.Margin = new Thickness(0, 10, 0, 10);
		var leftTop = DK.Stack(0, leftHead, sums);
		if (items.Count == 0)
			leftTop.Add(CardsDesk.Empty("관리비, 통신비, 보험료, 구독료, 월급, 적금 자동이체처럼 정해진 날 반복되는 걸 등록하면\n날짜가 되면 가계부에 자동으로 적히고, 달력과 '예정'에 미리 보여요."));

		// 여러 개 선택 → 한 번에 삭제
		var recChecks = new Checks(keys => RecurringBulk.DeleteRecurringsAsync(keys.Cast<RecurringItem>().ToList()));
		if (items.Count > 0) leftTop.Add(recChecks.Bar);

		var list = new VerticalStackLayout();
		foreach (var r in items)
		{
			var line = recChecks.Wrap(r.Item, RecurringLine(r));
			Reorder.Enable(line, r.Item, (a, b) => DeskListKit.MoveAndSave(Data.Recurrings, (RecurringItem)a, (RecurringItem)b, "고정 항목"));
			list.Add(line);
		}
		var left = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		left.Add(leftTop, 0, 0);
		left.Add(new ScrollView { Content = list }, 0, 1);

		// ── 오른쪽: 예정 ──
		var rightHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		var rtitle = DK.CardTitle("⏰ 나갈 예정 / 들어올 예정"); rtitle.Margin = 0; rtitle.VerticalOptions = LayoutOptions.Center;
		rightHead.Add(rtitle, 0);
		var picker = new Picker
		{
			FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center,
			ItemsSource = RangeList.Select(d => $"앞으로 {d}일").ToList(), SelectedIndex = Array.IndexOf(RangeList, rangeDays),
		};
		picker.SelectedIndexChanged += (_, _) => { if (picker.SelectedIndex >= 0 && RangeList[picker.SelectedIndex] != rangeDays) setRange(RangeList[picker.SelectedIndex]); };
		var pickerBox = DK.Input(picker); pickerBox.WidthRequest = 120;
		rightHead.Add(pickerBox, 1);

		var rightTop = DK.Stack(0, rightHead);
		var total = Sum("예정 지출 합계 ", upcomingExpense, DK.Expense);
		total.Margin = new Thickness(0, 10, 0, 4);
		rightTop.Add(total);
		if (overdue > 0)
			rightTop.Add(new Border
			{
				BackgroundColor = Color.FromArgb("#FFF4E5"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
				Padding = new Thickness(10, 6), Margin = new Thickness(0, 4, 0, 6),
				Content = new Label { Text = $"날짜가 지났는데 아직 기록 안 된 항목이 {overdue}건 있어요. [기록] 또는 [건너뛰기]를 눌러주세요.", FontSize = 12, TextColor = Color.FromArgb("#9A5B00"), LineBreakMode = LineBreakMode.WordWrap },
			});
		var hint = DK.SubText("고정 항목 + 신용카드 결제 예정(이용기간 사용액 - 낸 대금) + 예적금 만기가 함께 보여요. 날짜가 안 된 회차의 [기록]은 확인 창이 떠요.");
		hint.FontSize = 11; hint.Margin = new Thickness(0, 0, 0, 8);
		rightTop.Add(hint);

		// 여러 개 선택 → 한 번에 삭제 (= 그 회차 건너뛰기, 고정 항목 회차만 체크 가능)
		var upChecks = new Checks(keys => RecurringBulk.SkipUpcomingAsync(keys.Cast<UpcomingItem>().ToList()));
		if (upcoming.Count > 0) rightTop.Add(upChecks.Bar);

		var upList = new VerticalStackLayout();
		if (upcoming.Count == 0) upList.Add(CardsDesk.Empty("예정된 항목이 없어요."));
		foreach (var u in upcoming) upList.Add(upChecks.Wrap(u, UpcomingLine(u), u.CanSkip));
		var right = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		right.Add(rightTop, 0, 0);
		right.Add(new ScrollView { Content = upList }, 0, 1);

		var main = new Grid { ColumnDefinitions = { new(GridLength.Star), new(new GridLength(16)), new(GridLength.Star) } };
		main.Add(DK.Card(left), 0);
		main.Add(DK.Card(right), 2);

		// PC 머리글의 보기 필터(전체/남편/아내/공동)가 맥 머리글엔 없어서 내용 위에 둠
		var (seg, _) = DK.Seg(new[] { Owners.All }.Concat(Owners.List), owner, o => AppState.Owner = o);
		seg.Margin = new Thickness(0, 0, 0, 8);
		seg.IsVisible = false; // PC처럼 머리글(Desktop.Header)로 옮김
		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		root.Add(seg, 0, 0);
		root.Add(main, 0, 1);
		return root;
	}

	private static Label Sum(string label, decimal v, Color color) => new()
	{
		FormattedText = new FormattedString
		{
			Spans =
			{
				new Span { Text = label, FontSize = 13, TextColor = DK.Sub },
				new Span { Text = DK.Won(v), FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = color },
			}
		}
	};

	/// <summary>고정 항목 한 줄: 누르면 수정, 오른쪽 '중지/재개'</summary>
	private static View RecurringLine(RecurringRow r)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Opacity = r.Item.IsActive ? 1 : 0.45 };
		g.Add(Reorder.Handle(), 0);   // 끌어서 순서 바꾸기
		var badge = CardsDesk.Badge(r.Item.Owner, AppState.OwnerColor(r.Item.Owner), Colors.White); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 1);
		g.Add(DK.Stack(0,
			new Label
			{
				FormattedText = new FormattedString
				{
					Spans =
					{
						new Span { Text = r.Item.Name, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text },
						new Span { Text = " " + r.Item.Category, FontSize = 11, TextColor = DK.Sub },
					}
				}
			},
			new Label
			{
				LineBreakMode = LineBreakMode.TailTruncation,
				FormattedText = new FormattedString
				{
					Spans =
					{
						new Span { Text = r.Item.CycleText, FontSize = 11, TextColor = DK.Primary },
						new Span { Text = $" · {r.NextText} · {r.MethodText} {r.PeriodText}", FontSize = 11, TextColor = DK.Sub },
					}
				}
			}), 2);
		g.Add(new Label { Text = r.AmountText, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = CardsDesk.TypeColor(r.Item.Type), VerticalOptions = LayoutOptions.Center }, 3);
		var row = new Border { BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Content = g };
		ToolTipProperties.SetText(row, "눌러서 수정");
		Desktop.Tap(row, () => _ = HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(r.Item)), Color.FromArgb("#F1F4F8"));

		var toggle = DK.LinkButton(r.ToggleText, () => Toggle(r));
		toggle.FontSize = 12; toggle.Margin = new Thickness(8, 0, 4, 0);
		var outer = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 2) };
		outer.Add(row, 0);
		outer.Add(toggle, 1);
		return outer;
	}

	private static void Toggle(RecurringRow r)
	{
		r.Item.IsActive = !r.Item.IsActive;
		if (r.Item.IsActive && r.Item.AutoRecord && r.Item.LastRecorded == null)
			r.Item.LastRecorded = DateTime.Today.AddDays(-1);  // 재개 시 과거 회차 일괄 생성 방지
		AppState.Save($"{(r.Item.IsActive ? "재개" : "중지")}: {r.Item.Name}");
	}

	/// <summary>예정 한 줄 (PC UpcomingTemplate)</summary>
	private static View UpcomingLine(UpcomingItem u)
	{
		var g = new Grid { ColumnDefinitions = { new(new GridLength(62)), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
		g.Add(new VerticalStackLayout
		{
			VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = u.DDay, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary },
				new Label { Text = u.DateText, FontSize = 10, TextColor = DK.Sub },
			}
		}, 0);

		var name = new Label { Text = u.Name, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
		ToolTipProperties.SetText(name, "자세히 보기");
		Desktop.Tap(name, () => Open(u), null);
		var badge = CardsDesk.Badge(u.Badge, Color.FromArgb("#EEF1F5"), DK.Sub, 10, false); badge.Margin = new Thickness(0, 0, 6, 0);
		g.Add(new VerticalStackLayout
		{
			Margin = new Thickness(4, 0, 0, 0),
			Children =
			{
				DK.Row(0, badge, name),
				new Label { Text = $"{u.Owner} · {u.Source} · {u.Method}", FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(0, 2, 0, 0) },
			}
		}, 1);
		g.Add(new Label { Text = u.AmountText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = CardsDesk.TypeColor(u.Type), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(8, 0) }, 2);

		var actions = new HorizontalStackLayout { Spacing = 4, WidthRequest = 122, VerticalOptions = LayoutOptions.Center };
		if (u.CanRecord)
		{
			var rec = SmallButton(u.RecordText, Colors.White, DK.Text, () => _ = UpcomingActions.RecordAsync(u));
			ToolTipProperties.SetText(rec, "가계부에 기록 (잘못 누르면 위의 되돌리기)");
			actions.Add(rec);
			if (u.CanSkip)
			{
				var skip = SmallButton("건너뛰기", Color.FromArgb("#F1F3F6"), DK.Sub, () => UpcomingActions.Skip(u));
				ToolTipProperties.SetText(skip, "이번 회차는 기록하지 않음");
				actions.Add(skip);
			}
		}
		g.Add(actions, 3);

		return new Border
		{
			BackgroundColor = u.IsOverdue ? Color.FromArgb("#FFF4E5") : Colors.Transparent, StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Margin = new Thickness(0, 0, 0, 2), Content = g,
		};
	}

	/// <summary>PC SmallButton: SecondaryButton 모양, 안쪽 8,3, 글자 12</summary>
	private static Border SmallButton(string text, Color bg, Color fg, Action onTap)
	{
		var b = new Border
		{
			BackgroundColor = bg, Stroke = DK.ButtonLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(8, 3), VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = text, FontSize = 12, TextColor = fg },
		};
		Desktop.Tap(b, onTap, DK.Bg);
		return b;
	}

	/// <summary>한 목록의 체크 묶음: 머리의 [전체 선택]·[선택 삭제 (N)] + 줄마다 체크 칸 (체크는 화면에서만)</summary>
	private sealed class Checks
	{
		private readonly Dictionary<object, CheckBox> _boxes = new();
		private readonly HashSet<object> _set = new();
		private readonly CheckBox _all;
		private readonly Border _del;
		private readonly Label _delLabel;
		private bool _sync;
		public View Bar { get; }

		public Checks(Func<IReadOnlyCollection<object>, Task<bool>> onDelete)
		{
			_all = Box(false);
			_all.CheckedChanged += (_, a) =>
			{
				if (_sync) return;
				_sync = true;
				foreach (var cb in _boxes.Values) cb.IsChecked = a.Value;
				_sync = false;
				Update();
			};
			var allLabel = new Label { Text = "전체 선택", FontSize = 12, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
			Desktop.Tap(allLabel, () => _all.IsChecked = !_all.IsChecked, null);
			_del = DK.DangerButton("선택 삭제 (0)", async () =>
			{
				if (await onDelete(_set.ToList())) _set.Clear();
			});
			_delLabel = (Label)((HorizontalStackLayout)_del.Content!).Children[0];
			_del.IsVisible = false;
			var g = DK.Cols("*,Auto", 10, DK.Row(2, _all, allLabel), _del);
			g.Margin = new Thickness(0, 0, 0, 6);
			Bar = g;
		}

		private static CheckBox Box(bool v) => new()
		{
			IsChecked = v, Color = DK.Primary, VerticalOptions = LayoutOptions.Center,
			MinimumHeightRequest = 0, MinimumWidthRequest = 0, HeightRequest = 26, WidthRequest = 26, Margin = new Thickness(2, 0, 4, 0),
		};

		/// <summary>줄 왼쪽에 체크 칸 (enabled=false면 빈 칸만 둬서 줄 맞춤)</summary>
		public View Wrap(object key, View row, bool enabled = true)
		{
			var g = new Grid { ColumnDefinitions = { new(new GridLength(32)), new(GridLength.Star) } };
			if (enabled)
			{
				var cb = Box(false);
				cb.CheckedChanged += (_, a) =>
				{
					if (a.Value) _set.Add(key); else _set.Remove(key);
					if (!_sync) Update();
				};
				_boxes[key] = cb;
				g.Add(cb, 0);
			}
			g.Add(row, 1);
			return g;
		}

		private void Update()
		{
			var n = _set.Count;
			_delLabel.Text = $"선택 삭제 ({n})";
			_del.IsVisible = n > 0;
			_sync = true;
			_all.IsChecked = _boxes.Count > 0 && _boxes.Keys.All(_set.Contains);
			_sync = false;
		}
	}

	/// <summary>예정 항목 이름 클릭: 대출 → 계좌 수정, 카드대금 → 청구서, 고정 → 수정, 만기 → 자산 탭</summary>
	private static void Open(UpcomingItem u)
	{
		var nav = Shell.Current.Navigation;
		if (u.Loan != null) _ = HomeManager.Mobile.Services.Nav.Push(AccountEditPage.Create(u.Loan));
		else if (u.Card != null) _ = HomeManager.Mobile.Services.Nav.Push(CardsDesk.Statement(u.Card));
		else if (u.Recurring != null) _ = HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(u.Recurring));
		else if (u.IsMaturity) Desktop.GoTo("assets");
	}
}
