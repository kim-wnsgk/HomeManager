using HomeManager.Core.Helpers;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 달력 제목("2026년 11월")을 누르면 뜨는 날짜 고르기 창 (폰·맥 공통).
/// 월 고르기로 시작 → 위 "2026년"을 누르면 연도 고르기 → 연도 → 월 → 일 순서로 고름.
/// PC는 HomeManager.Core/Helpers/DateJumpPopup.cs (같은 모양·순서).
/// </summary>
public static class DateJumpPicker
{
	/// <summary>고른 날짜. 취소하면 null.</summary>
	public static async Task<DateTime?> PickAsync(DateTime initial)
	{
		var page = new DateJumpPage(initial.Date);
		await Shell.Current.Navigation.PushModalAsync(page, false);
		return await page.Result.Task;
	}

	/// <summary>라벨을 누르면 창을 띄우고, 고르면 picked 실행</summary>
	public static void Attach(View label, Func<DateTime> current, Action<DateTime> picked)
	{
		var t = new TapGestureRecognizer();
		t.Tapped += async (_, _) => { if (await PickAsync(current()) is { } d) picked(d); };
		label.GestureRecognizers.Add(t);
	}
}

internal class DateJumpPage : ContentPage
{
	private enum Mode { Year, Month, Day }

	private static readonly Color Primary = Color.FromArgb("#3D63DD");
	private static readonly Color PrimaryLight = Color.FromArgb("#EEF2FD");
	private static readonly Color Text = Color.FromArgb("#1F2937");
	private static readonly Color Sub = Color.FromArgb("#6B7280");
	private static readonly Color Sun = Color.FromArgb("#E5484D");
	private static readonly Color Sat = Color.FromArgb("#3D63DD");

	public readonly TaskCompletionSource<DateTime?> Result = new();

	private readonly DateTime _initial;
	private Mode _mode = Mode.Month;
	private int _year, _month, _yearPage;   // _yearPage: 12년 묶음의 첫 해
	private readonly Label _title = new() { FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Text, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
	private readonly Label _caret = new() { Text = "▾", FontSize = 12, TextColor = Sub, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0, 0, 0) };
	private readonly Grid _body = new();
	private bool _done;

	public DateJumpPage(DateTime initial)
	{
		_initial = initial;
		_year = initial.Year; _month = initial.Month;
		_yearPage = initial.Year - 4;
		BackgroundColor = Color.FromArgb("#66000000");
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);

		// 머리: ‹  2026년 ▾  ›   (제목 누르면 한 단계 위로: 일 → 월 → 연도)
		var titleRow = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Padding = new Thickness(10, 6), Children = { _title, _caret } };
		var titleBox = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, BackgroundColor = Colors.Transparent, Content = titleRow, HorizontalOptions = LayoutOptions.Center };
		Desktop.Tap(titleBox, Up, PrimaryLight);
		var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
		head.Add(Arrow("‹", () => Move(-1)), 0);
		head.Add(titleBox, 1);
		head.Add(Arrow("›", () => Move(1)), 2);

		// 아래: 오늘 · 취소
		var foot = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 10, 0, 0) };
		foot.Add(FootButton("오늘", Primary, () => Finish(DateTime.Today)), 0);
		foot.Add(FootButton("취소", Sub, () => Finish(null)), 1);
		((View)foot.Children[0]).HorizontalOptions = LayoutOptions.Start;

		var card = new Border
		{
			BackgroundColor = Colors.White, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 16 },
			Padding = new Thickness(14, 12, 14, 10), WidthRequest = 330,
			HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
			Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.18f, Radius = 24, Offset = new Point(0, 6) },
			Content = new VerticalStackLayout { Children = { head, _body, foot } },
		};
		// 바깥(어두운 곳) 누르면 닫기
		var root = new Grid { Children = { card } };
		var outside = new TapGestureRecognizer();
		outside.Tapped += (_, _) => Finish(null);
		root.GestureRecognizers.Add(outside);
		card.GestureRecognizers.Add(new TapGestureRecognizer());   // 카드 안쪽 누름은 막기
		Content = root;
		Draw();
	}

	protected override bool OnBackButtonPressed() { Finish(null); return true; }

	private async void Finish(DateTime? d)
	{
		if (_done) return;
		_done = true;
		await Navigation.PopModalAsync(false);
		Result.TrySetResult(d);
	}

	private void Up()
	{
		if (_mode == Mode.Day) _mode = Mode.Month;
		else if (_mode == Mode.Month) { _mode = Mode.Year; _yearPage = _year - 4; }
		Draw();
	}

	private void Move(int dir)
	{
		switch (_mode)
		{
			case Mode.Year: _yearPage += 12 * dir; break;
			case Mode.Month: _year += dir; break;
			default:
				var m = new DateTime(_year, _month, 1).AddMonths(dir);
				_year = m.Year; _month = m.Month; break;
		}
		Draw();
	}

	private void Draw()
	{
		_body.Children.Clear();
		_body.RowDefinitions.Clear(); _body.ColumnDefinitions.Clear();
		_caret.IsVisible = _mode != Mode.Year;
		switch (_mode)
		{
			case Mode.Year: DrawYears(); break;
			case Mode.Month: DrawMonths(); break;
			default: DrawDays(); break;
		}
	}

	private void DrawYears()
	{
		_title.Text = $"{_yearPage}년 ~ {_yearPage + 11}년";
		Grid(3, 4, 54);
		for (int i = 0; i < 12; i++)
		{
			int y = _yearPage + i;
			Add(Cell($"{y}", y == _year, y == DateTime.Today.Year, Text, () => { _year = y; _mode = Mode.Month; Draw(); }), i / 3, i % 3);
		}
	}

	private void DrawMonths()
	{
		_title.Text = $"{_year}년";
		Grid(3, 4, 54);
		for (int i = 0; i < 12; i++)
		{
			int m = i + 1;
			bool sel = _year == _initial.Year && m == _initial.Month;
			bool now = _year == DateTime.Today.Year && m == DateTime.Today.Month;
			Add(Cell($"{m}월", sel, now, Text, () => { _month = m; _mode = Mode.Day; Draw(); }), i / 3, i % 3);
		}
	}

	private void DrawDays()
	{
		_title.Text = $"{_year}년 {_month}월";
		Grid(7, 7, 38);
		string[] wd = { "일", "월", "화", "수", "목", "금", "토" };
		for (int c = 0; c < 7; c++)
			Add(new Label { Text = wd[c], FontSize = 12, TextColor = c == 0 ? Sun : c == 6 ? Sat : Sub, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }, 0, c);
		var first = new DateTime(_year, _month, 1);
		int offset = (int)first.DayOfWeek, days = DateTime.DaysInMonth(_year, _month);
		for (int d = 1; d <= days; d++)
		{
			int idx = offset + d - 1;
			var date = new DateTime(_year, _month, d);
			var color = date.DayOfWeek == DayOfWeek.Sunday || KoreanHolidays.Name(date) != null ? Sun : date.DayOfWeek == DayOfWeek.Saturday ? Sat : Text;
			Add(Cell($"{d}", date == _initial, date == DateTime.Today, color, () => Finish(date)), 1 + idx / 7, idx % 7);
		}
	}

	private void Grid(int cols, int rows, double h)
	{
		for (int c = 0; c < cols; c++) _body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int r = 0; r < rows; r++) _body.RowDefinitions.Add(new RowDefinition(new GridLength(r == 0 && cols == 7 ? 26 : h)));
		_body.RowSpacing = 4; _body.ColumnSpacing = 4;
	}

	private void Add(View v, int row, int col) => _body.Add(v, col, row);

	private static View Cell(string text, bool selected, bool today, Color fg, Action tap)
	{
		var b = new Border
		{
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			StrokeThickness = today && !selected ? 1.5 : 0, Stroke = Primary,
			BackgroundColor = selected ? Primary : Colors.Transparent,
			Content = new Label { Text = text, FontSize = 15, FontAttributes = selected || today ? FontAttributes.Bold : FontAttributes.None, TextColor = selected ? Colors.White : fg, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
		};
		Desktop.Tap(b, tap, selected ? null : PrimaryLight);
		return b;
	}

	private static View Arrow(string s, Action tap)
	{
		var b = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, BackgroundColor = Colors.Transparent, WidthRequest = 40, HeightRequest = 36,
			Content = new Label { Text = s, FontSize = 22, TextColor = Text, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } };
		Desktop.Tap(b, tap, PrimaryLight);
		return b;
	}

	private static View FootButton(string s, Color fg, Action tap)
	{
		var b = new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, BackgroundColor = Colors.Transparent, Padding = new Thickness(12, 7),
			Content = new Label { Text = s, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = fg } };
		Desktop.Tap(b, tap, PrimaryLight);
		return b;
	}
}
