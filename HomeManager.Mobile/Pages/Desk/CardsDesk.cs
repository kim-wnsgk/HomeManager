using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 전용 '카드' 탭 (PC CardsView + CardStatementView).
/// 왼쪽: 요약 타일 2개 + 신용/체크카드 목록 + 카드 등록, 오른쪽: 선택한 카드 청구서
/// </summary>
public static class CardsDesk
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	public static Page Create()
	{
		var host = new ContentView();
		string? selectedId = null;
		DateTime? payMonth = null;     // 선택 카드의 결제월 (카드가 바뀌면 초기화)

		DK.DPage? page = null;
		void refresh()
		{
			host.Content = Build(selectedId, payMonth,
				id => { if (id != selectedId) { selectedId = id; payMonth = null; } refresh(); },
				m => { payMonth = m; refresh(); },
				(id, m) => { selectedId = id; payMonth ??= m; },
				refresh);
		}
		page = new DK.DPage("카드", refresh) { Content = host };
		return page;
	}

	/// <summary>카드 청구서만 따로 연 화면 (예정 목록에서 카드대금 이름을 눌렀을 때, PC의 청구서 창)</summary>
	public static Page Statement(CardInfo card)
	{
		var host = new ContentView();
		DateTime? payMonth = null;
		void refresh()
		{
			var c = Data.Cards.FirstOrDefault(x => x.Id == card.Id) ?? card;
			var month = payMonth ?? StartMonth(c);
			var close = DK.SecondaryButton("닫기", () => _ = HomeManager.Mobile.Services.Nav.Pop());
			close.HorizontalOptions = LayoutOptions.End;
			close.Margin = new Thickness(0, 16, 0, 0);
			var body = DK.Stack(0, StatementView(c, month, m => { payMonth = m; refresh(); }), close);
			host.Content = new ScrollView
			{
				Content = new Border
				{
					BackgroundColor = Colors.White, StrokeThickness = 0, Padding = new Thickness(22, 18),
					MaximumWidthRequest = 720, HorizontalOptions = LayoutOptions.Center, Content = body,
				},
			};
		}
		return new DK.DPage($"{card.Display} 청구서", refresh) { Content = host, BackgroundColor = Colors.White };
	}

	// ── 화면 만들기 ──

	private record CardRow(CardInfo Card, decimal ThisMonth, LedgerStore.CardBill? NextBill, string LinkedAccount)
	{
		public bool IsCredit => Card.Kind == PayMethods.Credit;
		public string NextBillText => NextBill == null ? "" : NextBill.Remaining > 0
			? $"{NextBill.PayDate:M.d} 결제 예정 {NextBill.Remaining:N0}원"
			: $"{NextBill.PayDate:M.d} 결제분 없음";
	}

	/// <summary>한눈에 보기 (카드가 많을 때: 사람별 표 + 결제일별 대금). 앱이 켜져 있는 동안 기억</summary>
	private static bool _overview;

	private static View Build(string? selectedId, DateTime? payMonth, Action<string> select, Action<DateTime> setMonth, Action<string?, DateTime?> remember, Action redraw)
	{
		var owner = AppState.Owner;
		var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var rows = Data.Cards.Where(c => !c.IsClosed && LedgerStore.OwnerMatch(c.Owner, owner))
			// 순서 = 저장된 순서 (끌어서 바꿈)
			.Select(c => new CardRow(c, Store.CardUsage(c.Id, m, m.AddMonths(1).AddDays(-1)),
				c.Kind == PayMethods.Credit ? Store.NextBill(c) : null, Store.AccountName(c.LinkedAccountId)))
			.ToList();
		var credit = rows.Where(r => r.IsCredit).ToList();
		var check = rows.Where(r => !r.IsCredit).ToList();

		var keep = rows.FirstOrDefault(r => r.Card.Id == selectedId) ?? rows.FirstOrDefault();
		if (keep != null && keep.Card.Id != selectedId) payMonth = null;
		var month = keep == null ? (DateTime?)null : payMonth ?? StartMonth(keep.Card);
		remember(keep?.Card.Id, month);

		// ── 왼쪽 ──
		var tiles = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10, Margin = new Thickness(0, 0, 0, 12) };
		tiles.Add(Tile("다음 카드대금", DK.Won(credit.Sum(c => c.NextBill?.Remaining ?? 0)), DK.CardPay, null), 0);
		tiles.Add(Tile("이번 달 카드 사용", DK.Won(credit.Sum(c => c.ThisMonth)), DK.Expense, $"체크카드 {check.Sum(c => c.ThisMonth):N0}원 별도"), 1);

		var list = new VerticalStackLayout { Margin = new Thickness(0, 0, 4, 0) };
		list.Add(GroupTitle("신용카드", new Thickness(2, 0, 0, 8)));
		if (credit.Count == 0) list.Add(Empty("등록된 신용카드가 없어요."));
		foreach (var r in credit) list.Add(CardPick(r, r.Card.Id == keep?.Card.Id, select));
		list.Add(GroupTitle("체크카드", new Thickness(2, 10, 0, 8)));
		if (check.Count == 0) list.Add(Empty("등록된 체크카드가 없어요."));
		foreach (var r in check) list.Add(CardPick(r, r.Card.Id == keep?.Card.Id, select));

		var add = DK.SecondaryButton("카드 등록", AddCard, Desktop.Icons.Plus);
		add.HorizontalOptions = LayoutOptions.Fill;
		add.Margin = new Thickness(0, 8, 0, 0);

		var left = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		left.Add(tiles, 0, 0);
		left.Add(new ScrollView { Content = list }, 0, 1);
		left.Add(add, 0, 2);

		// ── 오른쪽 ──
		View rightContent;
		if (keep == null)
		{
			var emptyBtn = DK.PrimaryButton("카드 등록하기", AddCard);
			emptyBtn.HorizontalOptions = LayoutOptions.Center;
			emptyBtn.Margin = new Thickness(0, 6, 0, 0);
			var icon = Desktop.Icon(Desktop.Icons.Card, Color.FromArgb("#C5CDDA"), 40);
			icon.HorizontalOptions = LayoutOptions.Center;
			var msg = Empty("카드를 등록하면 카드별 사용 내역과\n결제일에 나갈 카드대금을 여기서 볼 수 있어요.");
			msg.HorizontalTextAlignment = TextAlignment.Center;
			rightContent = new VerticalStackLayout
			{
				HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
				Children = { icon, msg, emptyBtn },
			};
		}
		else
		{
			rightContent = new ScrollView { Content = new ContentView { Margin = new Thickness(0, 0, 6, 0), Content = StatementView(keep.Card, month!.Value, setMonth) } };
		}
		var right = DK.Card(rightContent, 0);
		right.Padding = new Thickness(22, 18);

		var main = new Grid
		{
			ColumnDefinitions = { new(new GridLength(360)), new(new GridLength(18)), new(GridLength.Star) },
		};
		main.Add(left, 0);
		main.Add(right, 2);

		// PC 머리글의 보기 필터(전체/남편/아내/공동)가 맥 머리글엔 없어서 내용 위에 둠
		var (seg, _) = DK.Seg(new[] { Owners.All }.Concat(Owners.List), owner, o => AppState.Owner = o);
		seg.Margin = new Thickness(0, 0, 0, 8);
		seg.IsVisible = false; // PC처럼 머리글(Desktop.Header)로 옮김

		// 보기 방식 (PC와 같음): 카드별 청구서 / 한눈에 보기
		const string ByCard = "카드별 청구서", All = "한눈에 보기";
		var (mode, _) = DK.Seg(new[] { ByCard, All }, _overview ? All : ByCard, v => { _overview = v == All; redraw(); });
		var modeBar = new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(0, 0, 0, 6), IsVisible = rows.Count > 0 };
		modeBar.Add(mode);
		modeBar.Add(new Label { Text = $"신용카드 {credit.Count}장 · 체크카드·간편결제 {check.Count}장", FontSize = 12, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0, 0, 6) });

		var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
		root.Add(seg, 0, 0);
		root.Add(modeBar, 0, 1);
		root.Add(_overview && rows.Count > 0 ? Overview(owner, id => { _overview = false; select(id); }) : main, 0, 2);
		return root;
	}

	// ── 한눈에 보기 (PC CardsView 한눈에 보기) ──

	private static View Overview(string owner, Action<string> open)
	{
		var lines = CardOverview.Lines(Store, owner);
		var credit = lines.Where(l => l.IsCredit).ToList();
		var stack = new VerticalStackLayout { Spacing = 12, Margin = new Thickness(0, 0, 4, 0) };

		var tiles = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10 };
		tiles.Add(Tile("다음 카드대금", DK.Won(credit.Sum(l => l.BillAmount)), DK.CardPay, null), 0);
		tiles.Add(Tile("이번 달 신용카드", DK.Won(credit.Sum(l => l.ThisMonth)), DK.Expense, null), 1);
		tiles.Add(Tile("이번 달 체크카드·간편결제", DK.Won(lines.Where(l => !l.IsCredit).Sum(l => l.ThisMonth)), DK.Text, null), 2);
		stack.Add(tiles);

		// 결제일별 카드대금
		var days = CardOverview.PayDays(lines);
		if (days.Count > 0)
		{
			var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
			foreach (var d in days)
			{
				var icons = new HorizontalStackLayout { Spacing = 3 };
				foreach (var l in d.Lines) icons.Add(DK.BankIcon(l.Icon, 16));
				var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
				head.Add(new Label { Text = d.DateText, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Text }, 0);
				head.Add(new Label { Text = d.DDay, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#C27C00"), Margin = new Thickness(8, 0, 0, 0) }, 1);
				wrap.Add(new Border
				{
					BackgroundColor = Color.FromArgb("#FFF8EC"), Stroke = Color.FromArgb("#F6E3BF"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
					Padding = new Thickness(12, 9), Margin = new Thickness(0, 0, 10, 8), MinimumWidthRequest = 170,
					Content = DK.Stack(0, head,
						new Label { Text = d.TotalText, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = DK.CardPay, Margin = new Thickness(0, 3, 0, 4) },
						icons,
						new Label { Text = d.CardsText, FontSize = 11, TextColor = DK.Sub, Margin = new Thickness(0, 3, 0, 0), LineBreakMode = LineBreakMode.TailTruncation, MaximumWidthRequest = 200 }),
				});
			}
			var payCard = DK.Card(DK.Stack(0, new Label { Text = "다가오는 결제일", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(0, 0, 0, 10) }, wrap), 0);
			payCard.Padding = new Thickness(18, 14);
			stack.Add(payCard);
		}

		// 사람별 카드 표
		static Grid Cols() => new()
		{
			ColumnDefinitions = { new(new GridLength(40)), new(GridLength.Star), new(new GridLength(80)), new(new GridLength(150)), new(new GridLength(120)), new(new GridLength(140)), new(new GridLength(190)) },
		};
		foreach (var g in CardOverview.ByOwner(lines))
		{
			var box = new VerticalStackLayout();
			var gh = new HorizontalStackLayout { Spacing = 10, Margin = new Thickness(6, 0, 6, 8) };
			gh.Add(DK.OwnerBadge(g.Owner));
			gh.Add(new Label { Text = g.SumText, FontSize = 12.5, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center });
			box.Add(gh);
			var hdr = Cols(); hdr.Margin = new Thickness(8, 0, 8, 4);
			string[] heads = { "", "카드", "결제일", "다음 결제", "이번 달 사용", "실적", "출금 통장" };
			for (int i = 1; i < heads.Length; i++) hdr.Add(new Label { Text = heads[i], FontSize = 11, TextColor = DK.Sub }, i);
			box.Add(hdr);
			box.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF1F5"), Margin = new Thickness(8, 0, 8, 2) });
			foreach (var l in g.Lines)
			{
				var r = Cols(); r.Padding = new Thickness(8, 7);
				var icon = DK.BankIcon(l.Icon, 32); icon.HorizontalOptions = LayoutOptions.Start;
				r.Add(icon, 0);
				var name = DK.Stack(0, new Label { Text = l.Title, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation },
					new Label { Text = l.Kind, FontSize = 11, TextColor = DK.Sub });
				name.VerticalOptions = LayoutOptions.Center;
				r.Add(name, 1);
				r.Add(new Label { Text = l.PayDayText, FontSize = 12.5, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center }, 2);
				var bill = DK.Stack(0, new Label { Text = l.BillText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.CardPay },
					new Label { Text = l.BillDate, FontSize = 11, TextColor = DK.Sub });
				bill.VerticalOptions = LayoutOptions.Center;
				r.Add(bill, 3);
				var use = DK.Stack(0, new Label { Text = l.ThisMonthText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense },
					new Label { Text = $"지난달 {l.LastMonthText}", FontSize = 11, TextColor = DK.Sub });
				use.VerticalOptions = LayoutOptions.Center;
				r.Add(use, 4);
				var target = DK.Stack(0, new Label { Text = l.HasTarget ? l.TargetText : "-", FontSize = 11.5, TextColor = DK.Sub });
				if (l.HasTarget) target.Add(new ProgressBar { Progress = l.TargetRatio, ProgressColor = DK.Primary, HeightRequest = 5, Margin = new Thickness(0, 3, 14, 0) });
				target.VerticalOptions = LayoutOptions.Center;
				r.Add(target, 5);
				r.Add(new Label { Text = l.Linked, FontSize = 11.5, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center }, 6);
				var row = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, BackgroundColor = Colors.Transparent, Content = r };
				var id = l.Card.Id;
				Desktop.Tap(row, () => open(id), DK.Hover);
				box.Add(row);
			}
			var card = DK.Card(box, 0); card.Padding = new Thickness(14, 12);
			stack.Add(card);
		}
		return new ScrollView { Content = stack };
	}

	private static DateTime StartMonth(CardInfo c)
	{
		var start = c.Kind == PayMethods.Credit ? Store.NextBill(c).PayDate : DateTime.Today;
		return new DateTime(start.Year, start.Month, 1);
	}

	private static View Tile(string label, string value, Color color, string? sub)
	{
		var s = DK.Stack(0,
			new Label { Text = label, FontSize = 12, TextColor = DK.Sub },
			new Label { Text = value, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = color, Margin = new Thickness(0, 4, 0, 0) });
		if (sub != null) s.Add(new Label { Text = sub, FontSize = 11, TextColor = DK.Sub });
		return DK.Card(s, 0).Also(b => b.Padding = new Thickness(14, 12));
	}

	private static Label GroupTitle(string t, Thickness margin) =>
		new() { Text = t, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = margin };

	/// <summary>PC EmptyText: 13, #A0A8B3, 여백 4,10</summary>
	internal static Label Empty(string t) =>
		new() { Text = t, FontSize = 13, TextColor = Color.FromArgb("#A0A8B3"), Margin = new Thickness(4, 10), LineBreakMode = LineBreakMode.WordWrap };

	/// <summary>PC Badge (둥글기 9, 안쪽 7,1)</summary>
	internal static Border Badge(string text, Color bg, Color fg, double size = 11, bool bold = true) => new()
	{
		BackgroundColor = bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 }, Padding = new Thickness(7, 1),
		VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
		Content = new Label { Text = text, FontSize = size, TextColor = fg, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None },
	};

	internal static Color TypeColor(string type) => type switch
	{
		EntryTypes.Income => DK.Income,
		EntryTypes.Transfer => Color.FromArgb("#7F8C8D"),
		EntryTypes.CardPayment => DK.CardPay,
		_ => DK.Expense,
	};

	/// <summary>왼쪽 카드 하나 (PC CardPickTemplate)</summary>
	private static View CardPick(CardRow r, bool selected, Action<string> select)
	{
		var normalStroke = selected ? DK.Primary : Color.FromArgb("#E6E9EF");
		var top = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		top.Add(Reorder.Handle(), 0);   // 끌어서 순서 바꾸기
		var badge = DK.BankAndOwner(BankIcons.ForCard(r.Card), r.Card.Owner); badge.Margin = new Thickness(0, 0, 8, 0);
		top.Add(badge, 1);
		top.Add(new Label { Text = BankIcons.ShortName(r.Card), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center }, 2);
		top.Add(new Label { Text = $"{r.ThisMonth:N0}원", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense, VerticalOptions = LayoutOptions.Center }, 3);

		var bottom = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 6, 0, 0) };
		bottom.Add(r.IsCredit
			? new Label { Text = r.NextBillText, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.CardPay }
			: new Label { Text = Store.CardFlowText(r.Card), FontSize = 12, TextColor = DK.Sub }, 0);   // 체크카드: ○○에서 바로 출금
		bottom.Add(new Label { Text = "이번 달 사용", FontSize = 11, TextColor = DK.Sub }, 1);

		var b = new Border
		{
			BackgroundColor = selected ? Color.FromArgb("#F7F9FF") : Colors.White, Stroke = normalStroke, StrokeThickness = 1.5,
			StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 0, 8),
			Content = DK.Stack(0, top, bottom),
		};
		Reorder.Enable(b, r.Card, (x, y) => DeskListKit.MoveAndSave(Data.Cards, (CardInfo)x, (CardInfo)y, "카드"));
		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => select(r.Card.Id);
		b.GestureRecognizers.Add(tap);
		if (!selected)
		{
			var p = new PointerGestureRecognizer();
			p.PointerEntered += (_, _) => b.Stroke = Color.FromArgb("#B9C7EE");
			p.PointerExited += (_, _) => b.Stroke = normalStroke;
			b.GestureRecognizers.Add(p);
		}
		return b;
	}

	// ── 청구서 (PC CardStatementView / CardStatementViewModel) ──

	internal static View StatementView(CardInfo card, DateTime payMonth, Action<DateTime> setMonth)
	{
		bool isCredit = card.Kind == PayMethods.Credit;
		DateTime from, to;
		decimal usage, paid;
		string periodText, headline;
		List<LedgerEntry> payments;
		if (isCredit)
		{
			var bill = Store.BillFor(card, payMonth);
			from = bill.From; to = bill.To; usage = bill.Usage; paid = bill.Paid;
			periodText = $"이용기간 {from:yyyy.MM.dd} ~ {to:yyyy.MM.dd}  ·  결제일 {bill.PayDate:yyyy.MM.dd (ddd)}";
			headline = $"{payMonth:yyyy년 M월} 결제분";
			payments = Data.Entries.Where(e => e.Type == EntryTypes.CardPayment && e.ToCardId == card.Id
					&& (e.ForBill == payMonth.ToString("yyyy-MM")
						|| (!string.IsNullOrEmpty(e.PaidForEntryId) && Data.Entries.Any(u => u.Id == e.PaidForEntryId && u.Date.Date >= from && u.Date.Date <= to))
						|| (string.IsNullOrEmpty(e.ForBill) && string.IsNullOrEmpty(e.PaidForEntryId) && e.Date.Date >= bill.PayDate.AddDays(-28) && e.Date.Date <= bill.PayDate.AddDays(7))))
				.OrderBy(e => e.Date).ToList();
		}
		else
		{
			from = payMonth; to = payMonth.AddMonths(1).AddDays(-1);
			usage = Store.CardUsage(card.Id, from, to); paid = usage;
			periodText = $"{from:yyyy.MM.dd} ~ {to:yyyy.MM.dd}  ·  {Store.CardFlowText(card)}";
			headline = $"{payMonth:yyyy년 M월} 사용";
			payments = new();
		}
		var usages = Data.Entries.Where(e => (isCredit ? Store.ChargesCard(e, card.Id) : e.Type == EntryTypes.Expense && e.CardId == card.Id) && e.Date.Date >= from.Date && e.Date.Date <= to.Date)
			.OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList();
		var remaining = Math.Max(0, usage - paid);
		var payDate = LedgerStore.PayDate(card, payMonth);
		var status = !isCredit ? $"{card.Kind}는 청구서·결제일이 없어요 ({Store.CardFlowText(card)}). 아래는 이 달 사용 내역입니다."
			: usage == 0 ? "이 기간 사용 내역이 없어요."
			: remaining == 0 ? "✔ 다 냈어요"
			: payDate < DateTime.Today ? $"⚠ 결제일이 지났는데 {remaining:N0}원이 아직 기록되지 않았어요"
			: $"{(payDate - DateTime.Today).Days}일 뒤 결제 예정";

		var root = new VerticalStackLayout();

		// 머리: 사람 · 카드 이름 · 종류 / 카드 정보 수정
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 4) };
		var ownerBadge = Badge(card.Owner, AppState.OwnerColor(card.Owner), Colors.White); ownerBadge.Margin = new Thickness(0, 0, 8, 0);
		var kindBadge = Badge(card.Kind, Color.FromArgb("#EEF1F5"), DK.Sub, 11, false); kindBadge.Margin = new Thickness(8, 0, 0, 0);
		head.Add(DK.Row(0, ownerBadge, new Label { Text = card.Display, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center }, kindBadge), 0);
		var editLink = DK.LinkButton("카드 정보 수정", () => _ = HomeManager.Mobile.Services.Nav.Push(CardEditPage.Create(card)));
		editLink.FontSize = 12;
		head.Add(editLink, 1);
		root.Add(head);

		// 결제월 이동 + 금액
		var nav = DK.Row(0,
			NavArrow("M5,0 L0,5 L5,10", () => setMonth(payMonth.AddMonths(-1))),
			new Label { Text = headline, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0) },
			NavArrow("M0,0 L5,5 L0,10", () => setMonth(payMonth.AddMonths(1))));
		var amounts = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) } };
		amounts.Add(Amount("이용 금액", usage, DK.Expense), 0);
		if (isCredit)
		{
			amounts.Add(Amount("낸 대금", paid, DK.CardPay), 1);
			amounts.Add(Amount("남은 금액", remaining, DK.Text), 2);
		}
		var monthBox = new Border
		{
			BackgroundColor = Colors.White, Stroke = Color.FromArgb("#E3E7EE"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(16, 12), Margin = new Thickness(0, 10, 0, 0),
			Content = DK.Stack(0, nav,
				DK.SubText(periodText).Also(l => l.Margin = new Thickness(4, 4, 0, 10)),
				amounts,
				new Label { Text = status, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, Margin = new Thickness(0, 10, 0, 0), LineBreakMode = LineBreakMode.WordWrap }),
		};
		root.Add(monthBox);

		// 버튼
		var buttons = DK.Row(8, DK.PrimaryButton("＋ 결제금액 추가", () => AddUsage(card, payMonth)));
		if (isCredit)
		{
			buttons.Add(DK.SecondaryButton("즉시결제", () => _ = PayNow(card, payMonth, headline, remaining)));
			buttons.Add(DK.SecondaryButton("카드대금 납부", () =>
			{
				var date = payDate <= DateTime.Today ? payDate : DateTime.Today;
				_ = EntryPage.OpenAsync(new EntryEditorVM(Store.NewCardPayment(card, date, remaining), null, card.Owner, isCopy: true));
			}));
		}
		buttons.Margin = new Thickness(0, 12, 0, 0);
		root.Add(buttons);

		// 낸 대금
		if (payments.Count > 0)
		{
			root.Add(new Label { Text = "낸 대금", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(4, 14, 0, 4) });
			foreach (var e in payments) root.Add(EntryRow(e));
		}

		// 사용 내역
		root.Add(new Label
		{
			Margin = new Thickness(4, 14, 0, 4),
			FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = "결제내역 (이 기간 카드 사용) ", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text },
					new Span { Text = $"{usages.Count}건", FontSize = 13, TextColor = DK.Sub },
				}
			}
		});
		if (usages.Count == 0) root.Add(Empty("이 기간에 이 카드로 기록된 사용 내역이 없어요."));
		else
		{
			var list = new VerticalStackLayout();
			foreach (var e in usages) list.Add(EntryRow(e));
			root.Add(new ScrollView { Content = list, MaximumHeightRequest = 360 });
		}
		return root;
	}

	private static View NavArrow(string data, Action onTap)
	{
		var path = new Microsoft.Maui.Controls.Shapes.Path
		{
			Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
			Stroke = DK.Text, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
			WidthRequest = 6, HeightRequest = 11, Aspect = Stretch.Uniform,
		};
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(10, 6), VerticalOptions = LayoutOptions.Center, Content = path,
		};
		Desktop.Tap(b, onTap, Color.FromArgb("#EEF1F5"));
		return b;
	}

	private static View Amount(string label, decimal v, Color color) => DK.Stack(0,
		DK.SubText(label),
		new Label { Text = DK.Won(v), FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = color, Margin = new Thickness(0, 2, 0, 0) });

	/// <summary>내역 한 줄 (PC EntryRowTemplate) — 누르면 수정</summary>
	internal static View EntryRow(LedgerEntry e)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = Badge(e.Owner, AppState.OwnerColor(e.Owner), Colors.White); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var desc = string.IsNullOrWhiteSpace(e.Description) ? e.Category : e.Description;
		g.Add(DK.Stack(0,
			new Label
			{
				LineBreakMode = LineBreakMode.TailTruncation,
				FormattedText = new FormattedString
				{
					Spans =
					{
						new Span { Text = desc, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text },
						new Span { Text = " " + e.Category, FontSize = 11, TextColor = DK.Sub },
					}
				}
			},
			new Label { Text = $"{e.Date:MM.dd (ddd)}  {Store.EntryMethodLabel(e)}", FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation }).Also(st =>
			{
				if (DeskListKit.MemoLine(e.Memo) is { } memo) st.Add(memo);   // 메모 둘째 줄
			}), 1);
		var amount = e.Type switch
		{
			EntryTypes.Income => $"+{e.Amount:N0}원",
			EntryTypes.Transfer or EntryTypes.CardPayment => $"{e.Amount:N0}원",
			_ => $"-{e.Amount:N0}원",
		};
		g.Add(new Label { Text = amount, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TypeColor(e.Type), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(10, 0, 0, 0) }, 2);
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(8, 7), Content = g,
		};
		Desktop.Tap(b, () => _ = EntryPage.OpenAsync(new EntryEditorVM(e, null, e.Owner)), Color.FromArgb("#F1F4F8"));
		return b;
	}

	// ── 동작 ──

	private static void AddCard() => _ = HomeManager.Mobile.Services.Nav.Push(CardEditPage.Create(null));

	/// <summary>이 카드로 쓴 내역 추가 (이용기간 안의 날짜로)</summary>
	private static void AddUsage(CardInfo card, DateTime payMonth)
	{
		var bill = card.Kind == PayMethods.Credit ? Store.BillFor(card, payMonth) : null;
		var date = DateTime.Today;
		if (bill != null && (date < bill.From || date > bill.To)) date = bill.To;
		var e = new LedgerEntry
		{
			Type = EntryTypes.Expense, Date = date, Owner = card.Owner, Method = card.Kind, CardId = card.Id,
			AccountId = card.Kind == PayMethods.Check ? card.LinkedAccountId : "",
			Category = Data.ExpenseCategories.FirstOrDefault() ?? "",
		};
		_ = EntryPage.OpenAsync(new EntryEditorVM(e, null, card.Owner, isCopy: true));
	}

	/// <summary>즉시결제: 이 청구서의 남은 금액을 지금 바로 갚음</summary>
	private static async Task PayNow(CardInfo card, DateTime payMonth, string headline, decimal remaining)
	{
		if (remaining <= 0) { await Shell.Current.DisplayAlert("즉시결제", "갚을 금액이 없어요.", "확인"); return; }
		var acc = string.IsNullOrEmpty(card.LinkedAccountId) ? "(결제 계좌 미지정)" : Store.AccountName(card.LinkedAccountId);
		if (!await Shell.Current.DisplayAlert("즉시결제",
				$"{card.Display} {headline} 남은 {remaining:N0}원을\n오늘 {acc}에서 바로 갚은 것으로 기록할까요?\n(잘못 눌렀으면 되돌리기로 취소할 수 있어요)", "예", "아니요")) return;
		var p = Store.NewCardPayment(card, DateTime.Today, remaining);
		p.ForBill = payMonth.ToString("yyyy-MM");
		p.Description = $"{card.Display} 즉시결제 ({payMonth:M}월 결제분)";
		Data.Entries.Add(p);
		AppState.Save($"즉시결제: {card.Display} {p.Amount:N0}원");
	}

	private static T Also<T>(this T v, Action<T> a) { a(v); return v; }
}
