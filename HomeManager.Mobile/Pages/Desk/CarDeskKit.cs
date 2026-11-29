using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>차계부(맥) 화면에서만 쓰는 작은 부품. 모양은 WPF LedgerTemplates.xaml(OwnerRadio, RowButton, EmptyText, BarRowTemplate)과 맞춤</summary>
internal static class CarKit
{
	// Segoe 아이콘 대신 쓰는 선 아이콘
	public const string IconRoad = "M5 21 L10 3 M19 21 L14 3 M12 6 V8 M12 11 V13 M12 16 V19";
	public const string IconFuel = "M4 21 V5 A2 2 0 0 1 6 3 H12 A2 2 0 0 1 14 5 V21 Z M3 21 H15 M4 10 H14 M14 8 H16 A2 2 0 0 1 18 10 V16 A1.5 1.5 0 0 0 21 16 V8 L18 5";
	public const string IconWrench = "M14.7 6.3 A4 4 0 0 0 9.3 11.7 L3 18 L6 21 L12.3 14.7 A4 4 0 0 0 17.7 9.3 L15 12 L12 9 Z";
	public const string IconSave = "M5 3 H16 L21 8 V21 H3 V3 Z M7 3 V9 H15 V3 M7 21 V14 H17 V21";
	public const string IconLeft = "M15 5 L8 12 L15 19";
	public const string IconRight = "M9 5 L16 12 L9 19";
	public const string IconDown = "M6 9 L12 15 L18 9";

	public static readonly Color EmptyColor = Color.FromArgb("#A0A8B3");
	public static readonly Color RowHover = Color.FromArgb("#F1F4F8");

	/// <summary>WPF EmptyText: 13, #A0A8B3, 여백 4,10</summary>
	public static Label Empty(string t) => new() { Text = t, FontSize = 13, TextColor = EmptyColor, Margin = new Thickness(4, 10), LineBreakMode = LineBreakMode.WordWrap };

	public static Label L(string t, double size, Color color, bool bold = false, Thickness? margin = null) => new()
	{
		Text = t, FontSize = size, TextColor = color, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
		Margin = margin ?? default, LineBreakMode = LineBreakMode.WordWrap,
	};

	/// <summary>WPF RowButton: 투명, 둥글기 6, 안쪽 8,7, 마우스 올리면 #F1F4F8</summary>
	public static Border RowButton(View content, Action onTap, string? tip = null)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(8, 7), Content = content,
		};
		Desktop.Tap(b, onTap, RowHover);
		if (tip != null) ToolTipProperties.SetText(b, tip);
		return b;
	}

	/// <summary>남편/아내/공동 알약 (WPF OwnerRadio)</summary>
	public static View OwnerRadios(Func<string> get, Action<string> set)
	{
		var row = new HorizontalStackLayout();
		void draw()
		{
			row.Children.Clear();
			foreach (var o in Owners.List)
			{
				var on = get() == o;
				var c = AppState.OwnerColor(o);
				var b = new Border
				{
					BackgroundColor = on ? c : Colors.White, Stroke = on ? c : DK.FieldLine, StrokeThickness = 1.5,
					StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = new Thickness(12, 6), Margin = new Thickness(0, 0, 6, 0),
					Content = new HorizontalStackLayout
					{
						Spacing = 6,
						Children =
						{
							new Ellipse { WidthRequest = 8, HeightRequest = 8, Fill = new SolidColorBrush(on ? Colors.White : c), VerticalOptions = LayoutOptions.Center },
							new Label { Text = o, FontSize = 13, TextColor = on ? Colors.White : DK.Text, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center },
						}
					}
				};
				var v = o;
				Desktop.Tap(b, () => { set(v); draw(); }, null);
				if (!on)
				{
					var p = new PointerGestureRecognizer();
					p.PointerEntered += (_, _) => b.Stroke = c;
					p.PointerExited += (_, _) => b.Stroke = DK.FieldLine;
					b.GestureRecognizers.Add(p);
				}
				row.Add(b);
			}
		}
		draw();
		return row;
	}

	/// <summary>글자 입력칸 (WPF InputBox)</summary>
	public static (Border View, Entry Entry) Text(string value, Action<string> changed, bool right = false, bool bold = false, bool number = false)
	{
		var e = new Entry
		{
			Text = value, FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center,
			HorizontalTextAlignment = right ? TextAlignment.End : TextAlignment.Start,
			FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
			Keyboard = number ? Keyboard.Numeric : Keyboard.Default,
		};
		e.TextChanged += (_, a) => changed(a.NewTextValue ?? "");
		return (DK.Input(e), e);
	}

	/// <summary>직접 입력도 되는 콤보 (WPF ComboBox IsEditable) — 오른쪽 ▾를 누르면 목록에서 고름</summary>
	public static (Border View, Entry Entry) Combo(string value, Func<IList<string>> items, Action<string> changed, string title)
	{
		var (box, e) = Text(value, changed);
		box.Content = null;
		var chev = Desktop.Icon(IconDown, DK.Sub, 12);
		chev.Margin = new Thickness(6, 0, 0, 0);
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(e, 0); g.Add(chev, 1);
		box.Content = g;
		Desktop.Tap(chev, async () =>
		{
			var list = items().Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
			if (list.Length == 0) return;
			var r = await Shell.Current.DisplayActionSheet(title, "취소", null, list);
			if (r != null && r != "취소") e.Text = r;
		}, null);
		return (box, e);
	}

	/// <summary>목록에서 고르기 (WPF ComboBox). 반환된 Set(texts, index)로 목록을 다시 채움 (이때는 changed 안 부름)</summary>
	public static (Border View, Picker Picker, Action<IList<string>, int> Set) Pick(IList<string> texts, int selected, Action<int> changed)
	{
		var p = new Picker { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		bool quiet = false;
		void set(IList<string> t, int i)
		{
			quiet = true;
			p.ItemsSource = t.ToList();
			p.SelectedIndex = t.Count == 0 ? -1 : Math.Clamp(i, 0, t.Count - 1);
			quiet = false;
		}
		set(texts, selected);
		p.SelectedIndexChanged += (_, _) => { if (!quiet && p.SelectedIndex >= 0) changed(p.SelectedIndex); };
		return (DK.Input(p), p, set);
	}

	public static (Border View, DatePicker Picker) Date(DateTime value, Action<DateTime> changed)
	{
		var d = new DatePicker { Date = value, FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		d.DateSelected += (_, a) => changed(a.NewDate);
		return (DK.Input(d), d);
	}

	/// <summary>체크박스 + 글자</summary>
	public static View Check(string text, bool value, Action<bool> changed, bool bold = false)
	{
		var cb = new CheckBox { IsChecked = value, Color = DK.Primary, VerticalOptions = LayoutOptions.Center };
		cb.CheckedChanged += (_, a) => changed(a.Value);
		var l = new Label { Text = text, FontSize = 13, TextColor = DK.Text, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center };
		Desktop.Tap(l, () => cb.IsChecked = !cb.IsChecked, null);
		return new HorizontalStackLayout { Spacing = 2, Children = { cb, l } };
	}

	/// <summary>작은 파란 글자 버튼 (WPF LinkButton: 12, 안쪽 4,2)</summary>
	public static Label Link(string text, Action onTap)
	{
		var l = DK.LinkButton(text, onTap);
		l.FontSize = 12; l.Padding = new Thickness(4, 2);
		return l;
	}

	/// <summary>두 칸 (WPF Grid *,gap,*)</summary>
	public static Grid Two(View a, View b, double gap = 16)
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(new GridLength(gap)), new(GridLength.Star) } };
		g.Add(a, 0); g.Add(b, 2);
		return g;
	}

	public static View Field(string label, View input, Thickness? labelMargin = null)
	{
		var l = DK.FieldLabel(label);
		if (labelMargin != null) l.Margin = labelMargin.Value;
		return DK.Stack(0, l, input);
	}

	// ── 막대 한 줄 (WPF BarRowTemplate: 110 / * / Auto(최소 120)) ──
	public record BarItem(string Label, decimal Amount, double Ratio, string Sub, Color Color, string Unit)
	{
		public string AmountText => Unit == "원" ? $"{Amount:N0}원" : $"{Amount:N1} {Unit}";
	}

	public static List<BarItem> Bars(IEnumerable<(string label, decimal amount, string sub)> src, decimal? total, string color, string unit = "원")
	{
		var list = src.Where(x => x.amount != 0).OrderByDescending(x => x.amount).ToList();
		var max = list.Count == 0 ? 0 : list.Max(x => x.amount);
		var sum = total ?? list.Sum(x => x.amount);
		return list.Select(x => new BarItem(x.label, x.amount, max == 0 ? 0 : (double)(x.amount / max),
			(sum == 0 ? "" : $"{x.amount / sum:P0}") + (string.IsNullOrEmpty(x.sub) ? "" : $" · {x.sub}"), Color.FromArgb(color), unit)).ToList();
	}

	public static View BarRow(BarItem b)
	{
		var g = new Grid
		{
			Margin = new Thickness(0, 5),
			ColumnDefinitions = { new(new GridLength(110)), new(GridLength.Star), new(GridLength.Auto) },
		};
		g.Add(new Label { Text = b.Label, FontSize = 13, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center }, 0);
		var bar = DK.Bar(b.Ratio, b.Color);
		bar.Margin = new Thickness(6, 0, 10, 0); bar.VerticalOptions = LayoutOptions.Center;
		g.Add(bar, 1);
		g.Add(new HorizontalStackLayout
		{
			MinimumWidthRequest = 120, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = b.AmountText, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center },
				new Label { Text = b.Sub, FontSize = 11, TextColor = DK.Sub, Margin = new Thickness(6, 1, 0, 0), VerticalOptions = LayoutOptions.Center },
			}
		}, 2);
		ToolTipProperties.SetText(g, b.Sub);
		return g;
	}

	/// <summary>둥근 작은 표시 (날짜 머리줄의 km·하이패스·기름값·주유)</summary>
	public static View Chip(string text, string bg, Color fg) => new Border
	{
		BackgroundColor = Color.FromArgb(bg), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 },
		Padding = new Thickness(8, 1), Margin = new Thickness(0, 0, 6, 0), VerticalOptions = LayoutOptions.Center,
		Content = new Label { Text = text, FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = fg },
	};

	/// <summary>제목(굵게) + 날짜(작게 회색) 한 줄</summary>
	public static Label TitleWithDate(string title, string date) => new()
	{
		FontSize = 13, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation,
		FormattedText = new FormattedString
		{
			Spans =
			{
				new Span { Text = title, FontAttributes = FontAttributes.Bold },
				new Span { Text = " " },
				new Span { Text = date, FontSize = 11, TextColor = DK.Sub },
			}
		}
	};

	/// <summary>편집 창 바탕 (WPF Dialogs.Show: 배경 Bg, 안쪽 24,18, 너비 width)</summary>
	public static ContentPage DialogPage(string title, View content, double width)
	{
		var page = new ContentPage { Title = title, BackgroundColor = DK.Bg };
		Shell.SetNavBarIsVisible(page, false);
		page.Content = new ScrollView
		{
			Content = new ContentView
			{
				WidthRequest = width, HorizontalOptions = LayoutOptions.Center, Padding = new Thickness(24, 18, 24, 18), Content = content,
			}
		};
		return page;
	}
}
