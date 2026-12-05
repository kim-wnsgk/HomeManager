using Microsoft.Maui.Controls.Shapes;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 한눈에·통계 화면 공통 부품 (PC LedgerTemplates.xaml의 BarRowTemplate·EntryRowTemplate·UpcomingTemplate·TileLabel/TileValue·EmptyText를 옮김)
/// </summary>
internal static class DeskLedgerParts
{
	// PC Segoe 아이콘 대신 쓰는 선 아이콘
	public static class Icons
	{
		public const string Prev = "M15 5 L8 12 L15 19";
		public const string Next = "M9 5 L16 12 L9 19";
		public const string ArrowUp = "M12 20 V4 M5 11 L12 4 L19 11";
		public const string ArrowDown = "M12 4 V20 M5 13 L12 20 L19 13";
		public const string Calc = "M6 3 H18 V21 H6 Z M9 7 H15 M9 12 H9.01 M12 12 H12.01 M15 12 H15.01 M9 16 H9.01 M12 16 H12.01 M15 16 H15.01";
	}

	public static readonly Color EmptyColor = Color.FromArgb("#A0A8B3");
	public static readonly Color RowHover = Color.FromArgb("#F1F4F8");
	public static readonly Color Transfer = Color.FromArgb("#7F8C8D");

	/// <summary>PC EntryTypeBrushConverter</summary>
	public static Color TypeColor(string type) => type switch
	{
		EntryTypes.Income => DK.Income,
		EntryTypes.Transfer => Transfer,
		EntryTypes.CardPayment => DK.CardPay,
		_ => DK.Expense,
	};

	/// <summary>PC EmptyText: 13, #A0A8B3, 여백 4,10</summary>
	public static Label Empty(string t) => new()
	{
		Text = t, FontSize = 13, TextColor = EmptyColor, Margin = new Thickness(4, 10), LineBreakMode = LineBreakMode.WordWrap,
	};

	/// <summary>PC TileLabel: 12 회색</summary>
	public static Label TileLabel(string t) => new() { Text = t, FontSize = 12, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center };

	/// <summary>PC TileValue: 22 굵게, 위 4</summary>
	public static Label TileValue(string t, Color? color = null, double size = 22) => new()
	{
		Text = t, FontSize = size, FontAttributes = FontAttributes.Bold, TextColor = color ?? DK.Text, Margin = new Thickness(0, 4, 0, 0),
	};

	public static Label Sub(string t, double size = 12, Color? color = null, bool bold = false, double top = 0) => new()
	{
		Text = t, FontSize = size, TextColor = color ?? DK.Sub, Margin = new Thickness(0, top, 0, 0),
		FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, LineBreakMode = LineBreakMode.WordWrap,
	};

	/// <summary>타일 머리: 28x28 둥근 색 칸 + 아이콘 + 글자</summary>
	public static View TileHead(string icon, string bgHex, Color fg, string label)
	{
		var badge = new Border
		{
			WidthRequest = 28, HeightRequest = 28, StrokeThickness = 0, BackgroundColor = Color.FromArgb(bgHex),
			StrokeShape = new RoundRectangle { CornerRadius = 8 }, Margin = new Thickness(0, 0, 8, 0),
			Content = new Grid { Children = { Center(Desktop.Icon(icon, fg, 13)) } },
		};
		return new HorizontalStackLayout { Children = { badge, TileLabel(label) } };
	}

	private static View Center(View v) { v.HorizontalOptions = LayoutOptions.Center; v.VerticalOptions = LayoutOptions.Center; return v; }

	/// <summary>카드 제목 + 오른쪽 링크 (PC DockPanel: LinkButton Dock=Right)</summary>
	public static View CardHead(string title, string? link = null, Action? onLink = null)
	{
		var t = DK.CardTitle(title);
		if (link == null) return t;
		var l = new Label { Text = link, FontSize = 12, TextColor = DK.Primary, Padding = new Thickness(4, 2), VerticalOptions = LayoutOptions.Start };
		LinkHover(l, onLink!);
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(t, 0); g.Add(l, 1);
		return g;
	}

	/// <summary>PC LinkButton: 마우스 올리면 흐려짐</summary>
	public static void LinkHover(View v, Action onTap)
	{
		var t = new TapGestureRecognizer(); t.Tapped += (_, _) => onTap();
		v.GestureRecognizers.Add(t);
		var p = new PointerGestureRecognizer();
		p.PointerEntered += (_, _) => v.Opacity = 0.7;
		p.PointerExited += (_, _) => v.Opacity = 1;
		v.GestureRecognizers.Add(p);
	}

	/// <summary>PC IconButton (투명, 마우스 올리면 #EEF1F5)</summary>
	public static Border IconButton(string icon, Action onTap, Thickness? padding = null, string? tip = null)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = padding ?? new Thickness(8, 4), VerticalOptions = LayoutOptions.Center,
			Content = Desktop.Icon(icon, DK.Text, 12),
		};
		if (tip != null) ToolTipProperties.SetText(b, tip);
		Desktop.Tap(b, onTap, DK.RowLine);
		return b;
	}

	/// <summary>PC SmallButton (SecondaryButton + 안쪽 8,3, 글자 12)</summary>
	public static Border SmallButton(string text, Action onTap, Color? fg = null, Color? bg = null, Thickness? padding = null)
	{
		var b = new Border
		{
			BackgroundColor = bg ?? Colors.White, Stroke = DK.ButtonLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = padding ?? new Thickness(8, 3), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
			Content = new Label { Text = text, FontSize = 12, TextColor = fg ?? DK.Text, VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center },
		};
		Desktop.Tap(b, onTap, DK.Bg);
		return b;
	}

	/// <summary>보는 사람 (PC 머리글의 전체/남편/아내/공동). 맥 머리글에는 없어서 화면 오른쪽 위에 둠</summary>
	public static View OwnerSeg()
	{
		var (v, _) = DK.Seg(new[] { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint }, AppState.Owner, o => AppState.Owner = o);
		v.HorizontalOptions = LayoutOptions.End; v.VerticalOptions = LayoutOptions.Center;
		v.Margin = new Thickness(0, 6, 0, 0);
		v.IsVisible = false; // PC처럼 머리글(Desktop.Header)로 옮김
		return v;
	}

	/// <summary>PC UniformGrid(Columns=n, 칸 사이 12)</summary>
	public static Grid Uniform(int n, params View[] children)
	{
		var g = new Grid { ColumnSpacing = 12 };
		for (int i = 0; i < n; i++) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int i = 0; i < children.Length; i++) g.Add(children[i], i, 0);
		return g;
	}

	/// <summary>PC 두 칸 (* 16 *)</summary>
	public static Grid TwoCols(View left, View right)
	{
		var g = new Grid { ColumnSpacing = 16, ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) } };
		g.Add(left, 0); g.Add(right, 1);
		return g;
	}

	// ── 막대 한 줄 (PC BarRowTemplate: 110 / * / Auto(최소 120)) ──
	public static View BarRow(DeskBar b, Action? onTap = null)
	{
		var g = new Grid
		{
			Margin = new Thickness(0, 5),
			ColumnDefinitions = { new(new GridLength(110)), new(GridLength.Star), new(GridLength.Auto) },
		};
		g.Add(new Label { Text = b.Label, FontSize = 13, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center }, 0);
		var bar = DK.Bar(b.Ratio, Color.FromArgb(b.Color));
		bar.Margin = new Thickness(6, 0, 10, 0); bar.VerticalOptions = LayoutOptions.Center;
		g.Add(bar, 1);
		var right = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.End, MinimumWidthRequest = 120 };
		right.Add(new Label { Text = b.AmountText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center });
		right.Add(new Label { Text = b.Sub, FontSize = 11, TextColor = DK.Sub, Margin = new Thickness(6, 1, 0, 0), VerticalOptions = LayoutOptions.Center });
		g.Add(right, 2);
		if (!string.IsNullOrEmpty(b.Sub)) ToolTipProperties.SetText(g, b.Sub);
		if (onTap == null) return g;
		// PC RowButton (안쪽 8,7, 마우스 올리면 #F1F4F8)
		g.Margin = 0;
		var btn = new Border { BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Content = g };
		Desktop.Tap(btn, onTap, RowHover);
		return btn;
	}

	public static View Bars(IEnumerable<DeskBar> bars, Action<DeskBar>? onTap = null)
	{
		var s = new VerticalStackLayout();
		foreach (var b in bars) s.Add(BarRow(b, onTap == null ? null : () => onTap(b)));
		return s;
	}

	// ── 내역 한 줄 (PC EntryRowTemplate, 누르면 수정) ──
	public static View EntryRow(LedgerEntry e)
	{
		var store = AppState.Store;
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		var badge = DK.OwnerBadge(e.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
		g.Add(badge, 0);
		var desc = string.IsNullOrWhiteSpace(e.Description) ? e.Category : e.Description;
		var line1 = new Label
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
		};
		// 날짜 · 은행 아이콘 · 결제수단 (PC 내역 줄과 같음)
		var line2 = new HorizontalStackLayout { Spacing = 6, Children = { new Label { Text = $"{e.Date:MM.dd (ddd)}", FontSize = 11, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center } } };
		var method = new Label { Text = store.EntryMethodLabel(e), FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
		var line2g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 6 };
		line2g.Add(line2, 0); line2g.Add(DK.WithPayIcon(method, store.EntryMethodIcon(e)), 1);
		var texts = new VerticalStackLayout { Children = { line1, line2g } };
		if (DeskListKit.MemoLine(e.Memo) is { } memo) texts.Add(memo);   // 메모 둘째 줄
		g.Add(texts, 1);
		var amount = e.Type switch
		{
			EntryTypes.Income => $"+{e.Amount:N0}원",
			EntryTypes.Transfer or EntryTypes.CardPayment => $"{e.Amount:N0}원",
			_ => $"-{e.Amount:N0}원",
		};
		g.Add(new Label { Text = amount, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TypeColor(e.Type), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(10, 0, 0, 0) }, 2);
		var btn = new Border { BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Content = g };
		Desktop.Tap(btn, () => _ = EntryPage.OpenAsync(new EntryEditorVM(e, null, e.Owner)), RowHover);
		return btn;
	}

	// ── 예정 한 줄 (PC UpcomingTemplate) ──
	public static View UpcomingRow(UpcomingItem u)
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

		var badge = new Border
		{
			BackgroundColor = DK.RowLine, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 }, Padding = new Thickness(7, 1),
			Margin = new Thickness(0, 0, 6, 0), VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = u.Badge, FontSize = 10, TextColor = DK.Sub },
		};
		var name = new Label { Text = u.Name, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
		ToolTipProperties.SetText(name, "자세히 보기");
		LinkHover(name, () => _ = OpenUpcoming(u));
		var mid = new VerticalStackLayout
		{
			Margin = new Thickness(4, 0, 0, 0),
			Children =
			{
				new HorizontalStackLayout { Children = { badge, name } },
				new Label { Text = $"{u.Owner} · {u.Source} · {u.Method}", FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(0, 2, 0, 0) },
			}
		};
		g.Add(mid, 1);
		var amtColor = u.IsLoan ? DK.Expense : TypeColor(u.Type);
		g.Add(new Label { Text = u.AmountText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = amtColor, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(8, 0) }, 2);
		if (u.CanRecord)
		{
			var btns = new HorizontalStackLayout { WidthRequest = 122, VerticalOptions = LayoutOptions.Center };
			var rec = SmallButton(u.RecordText, () => _ = UpcomingActions.RecordAsync(u));
			ToolTipProperties.SetText(rec, "가계부에 기록 (잘못 누르면 위의 되돌리기)");
			btns.Add(rec);
			if (u.CanSkip)
			{
				var skip = SmallButton("건너뛰기", () => UpcomingActions.Skip(u), DK.Sub, Color.FromArgb("#F1F3F6"));
				skip.Margin = new Thickness(4, 0, 0, 0);
				ToolTipProperties.SetText(skip, "이번 회차는 기록하지 않음");
				btns.Add(skip);
			}
			g.Add(btns, 3);
		}
		return new Border
		{
			BackgroundColor = u.IsOverdue ? Color.FromArgb("#FFF4E5") : Colors.Transparent, StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 6 }, Padding = new Thickness(8, 7), Margin = new Thickness(0, 0, 0, 2), Content = g,
		};
	}

	/// <summary>PC OpenUpcoming: 대출→대출 수정, 카드→카드, 고정→고정 수정, 만기→자산 탭</summary>
	public static Task OpenUpcoming(UpcomingItem u)
	{
		var nav = Shell.Current.Navigation;
		if (u.Loan != null) return HomeManager.Mobile.Services.Nav.Push(AccountEditPage.Create(u.Loan));
		if (u.Card != null) return HomeManager.Mobile.Services.Nav.Push(CardEditPage.Create(u.Card));
		if (u.Recurring != null) return HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(u.Recurring));
		if (u.IsMaturity) Desktop.GoTo("assets");
		return Task.CompletedTask;
	}
}

/// <summary>막대 그래프 한 줄 (PC DeskBar과 같은 계산)</summary>
internal class DeskBar
{
	public string Label { get; set; } = "";
	public decimal Amount { get; set; }
	public double Ratio { get; set; }
	public string Sub { get; set; } = "";
	public string Color { get; set; } = "#4F6FA0";
	public string AmountText => $"{Amount:N0}원";

	public static List<DeskBar> From(IEnumerable<(string label, decimal amount, string sub)> src, decimal? total = null, string color = "#4F6FA0")
	{
		var list = src.Where(x => x.amount != 0).OrderByDescending(x => x.amount).ToList();
		var max = list.Count == 0 ? 0 : list.Max(x => x.amount);
		var sum = total ?? list.Sum(x => x.amount);
		return list.Select(x => new DeskBar
		{
			Label = x.label, Amount = x.amount, Color = color,
			Ratio = max == 0 ? 0 : (double)(x.amount / max),
			Sub = (sum == 0 ? "" : $"{x.amount / sum:P0}") + (string.IsNullOrEmpty(x.sub) ? "" : $" · {x.sub}")
		}).ToList();
	}
}
