using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Mobile.Services;
using HomeManager.Schedule.ViewModels;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;
using ScheduleItem = HomeManager.Schedule.ViewModels.ScheduleItem;
using Occurrence = HomeManager.Schedule.ViewModels.Occurrence;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 일정 화면 = PC HomeManager.Schedule/Views/ScheduleView.xaml.
/// 왼쪽: 큰 달력(날짜 칸에 일정 이름) / 오른쪽: 그날 일정 + 다가오는 일정, 검색 결과, 또는 바로 편집
/// </summary>
public static class ScheduleDesk
{
	public static Page Create()
	{
		var s = new State();
		return new DK.DPage("일정", s.Refresh) { Content = s.Build() };
	}

	private sealed class State
	{
		private readonly LifeStore<ScheduleData> _store = new("schedule.json");
		private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
		private DateTime _selected = DateTime.Today;
		private string _ownerFilter = "전체", _search = "";
		private bool _editing;
		private ScheduleItem? _editItem;
		private string _eOwner = Owners.Joint;

		// 화면
		private readonly Label _summary = new() { FontSize = 12, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center };
		private Entry _searchEntry = null!;
		private readonly Label _monthLabel = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0) };
		private readonly Border[] _cells = new Border[42];
		private readonly Label[] _dayLabels = new Label[42];
		private readonly Label[] _holidays = new Label[42];
		private readonly VerticalStackLayout[] _chips = new VerticalStackLayout[42];
		private readonly DateTime[] _cellDate = new DateTime[42];

		private readonly Grid _view = new();
		private readonly Label _selectedLabel = new() { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
		private readonly Label _dayEmpty = Empty("이 날은 일정이 없어요.");
		private readonly VerticalStackLayout _dayRows = new();
		private readonly VerticalStackLayout _upcoming = new();
		private readonly Label _upcomingEmpty = Empty("앞으로 60일 동안 일정이 없어요.");

		private readonly Border _searchCard = DK.Card(new View[0]);
		private readonly Label _searchTitle = new() { FontSize = 14, VerticalOptions = LayoutOptions.Center };
		private readonly VerticalStackLayout _results = new();
		private readonly Label _resultsEmpty = Empty("찾는 일정이 없어요.");

		private readonly Border _editCard = DK.Card(new View[0]);
		private readonly Label _editTitle = new() { FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = DK.Text };
		private Entry _eTitle = null!, _ePlace = null!, _eStartTime = null!, _eEndTime = null!;
		private readonly Editor _eMemo = new BareEditor { FontSize = 13, TextColor = DK.Text, MinimumHeightRequest = 60, AutoSize = EditorAutoSizeOption.TextChanges };
		private Picker _eCategory = null!, _eRepeat = null!, _eRemind = null!;
		private readonly DatePicker _eStart = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private readonly DatePicker _eEnd = new() { FontSize = 13, Format = "yyyy.MM.dd (ddd)", TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private CheckBox _eAllDay = null!;
		private View _times = null!;
		private Action<string> _eOwnerSel = _ => { };
		private readonly Label _eError = new() { FontSize = 13, TextColor = DK.Error, Margin = new Thickness(0, 10, 0, 0) };
		private Border _delBtn = null!, _copyBtn = null!;

		// 체크해서 한꺼번에 삭제: 그날 일정 / 검색 결과
		private readonly BulkSelect<Occurrence> _dayBulk, _searchBulk;

		public State()
		{
			if (ScheduleLogic.FixUp(_store.Data)) _store.Save("일정 형식 정리");
			_dayBulk = new BulkSelect<Occurrence>(o => o.Item.Id, DeleteMany, ConfirmText);
			_searchBulk = new BulkSelect<Occurrence>(o => o.Item.Id, DeleteMany, ConfirmText);
		}

		public View Build()
		{
			// ── 머리줄: 요약 | 검색 · 사람 · 일정 추가 ──
			(var search, _searchEntry) = SearchBox("일정 검색 (이름·장소·메모)", t => { if (t == _search) return; _search = t; Redraw(); }, 250, 220);
			search.Margin = new Thickness(0, 0, 14, 0);
			var (owners, _) = OwnerRadio(new[] { "전체", Owners.Husband, Owners.Wife }, _ownerFilter, o => { _ownerFilter = o; Redraw(); });
			owners.Margin = new Thickness(0, 0, 16, 0);
			var add = DK.PrimaryButton("일정 추가", New, Desktop.Icons.Plus);
			add.Padding = new Thickness(18, 9);
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 14) };
			top.Add(_summary);
			top.Add(new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { search, owners, add } }, 1);

			// ── 왼쪽: 달력 ──
			var today = SmallButton("오늘", () => { _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); Select(DateTime.Today); });
			today.Margin = new Thickness(6, 0, 0, 0);
			DateJumpPicker.Attach(_monthLabel, () => _selected, Select);
			var nav = new HorizontalStackLayout
			{
				Margin = new Thickness(0, 0, 0, 8),
				Children = { IconButton(Ic.Left, DK.Text, () => { _month = _month.AddMonths(-1); Redraw(); }, 12), _monthLabel, IconButton(Ic.Right, DK.Text, () => { _month = _month.AddMonths(1); Redraw(); }, 12), today }
			};
			var week = WeekHeader(12, true);
			week.Margin = new Thickness(0, 0, 0, 4);
			var grid = Uniform(7, 6);
			for (int i = 0; i < 42; i++)
			{
				var idx = i;
				_dayLabels[i] = new Label { FontSize = 12.5 };
				_holidays[i] = new Label { FontSize = 10, TextColor = DK.Expense, Margin = new Thickness(4, 1, 0, 0), LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center };
				_chips[i] = new VerticalStackLayout();
				var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
				head.Add(_dayLabels[i]); head.Add(_holidays[i], 1);
				var inner = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, Padding = new Thickness(5, 3) };
				inner.Add(head, 0, 0); inner.Add(_chips[i], 0, 1);
				var cell = new Border
				{
					Margin = 2, StrokeShape = new RoundRectangle { CornerRadius = 8 }, StrokeThickness = 1.5, Stroke = Colors.Transparent,
					BackgroundColor = DK.RowAlt, MinimumHeightRequest = 70, Content = inner,
				};
				// 한 번 클릭 = 선택, 두 번 = 그 날 일정 추가
				Desktop.Tap(cell, () => Select(_cellDate[idx]), null);
				var dbl = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
				dbl.Tapped += (_, _) => { Select(_cellDate[idx]); New(); };
				cell.GestureRecognizers.Add(dbl);
				_cells[i] = cell;
				grid.Add(cell, i % 7, i / 7);
			}
			var foot = DK.SubText("날짜를 누르면 오른쪽에 그날 일정 · 두 번 누르면 바로 추가 · 색: 남편 파랑 / 아내 분홍 / 공동 보라 / 기념일 빨강 / 병원 초록 / 여행 주황");
			foot.FontSize = 11; foot.Margin = new Thickness(2, 8, 0, 0);
			var cal = DK.Card(Rows(("Auto", nav), ("Auto", week), ("*", grid), ("Auto", foot)), 14);

			// ── 오른쪽: 보기 ──
			var addDay = SmallButton("＋ 이 날 추가", New);
			var dayHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
			dayHead.Add(_selectedLabel); dayHead.Add(addDay, 1);
			_dayBulk.Header.Margin = new Thickness(0, 0, 0, 6);
			var dayCard = DK.Card(DK.Stack(0, dayHead, _dayEmpty, _dayBulk.Header, _dayRows));
			dayCard.Margin = new Thickness(0, 0, 0, 14);
			_upcomingEmpty.VerticalOptions = LayoutOptions.Start;
			var upCard = DK.Card(Rows(
				("Auto", new Label { Text = "다가오는 일정 (60일)", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(0, 0, 0, 8) }),
				("*", new Grid { Children = { new ScrollView { Content = _upcoming }, _upcomingEmpty } })));
			_view.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			_view.RowDefinitions.Add(new RowDefinition(GridLength.Star));
			_view.Add(dayCard, 0, 0); _view.Add(upCard, 0, 1);

			// 검색 결과
			var close = DK.LinkButton("닫기", () => _searchEntry.Text = "");
			close.FontSize = 12;
			var sHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
			sHead.Add(_searchTitle); sHead.Add(close, 1);
			var sHint = DK.SubText("누르면 그 날짜로 가요 · 반복 일정은 다음 회차");
			sHint.FontSize = 11; sHint.Margin = new Thickness(0, 0, 0, 6);
			_resultsEmpty.VerticalOptions = LayoutOptions.Start;
			_searchBulk.Header.Margin = new Thickness(0, 0, 0, 6);
			_searchCard.Content = Rows(("Auto", sHead), ("Auto", sHint), ("Auto", _searchBulk.Header), ("*", new Grid { Children = { new ScrollView { Content = _results }, _resultsEmpty } }));

			// 편집
			_editCard.VerticalOptions = LayoutOptions.Start;
			_editCard.Content = new ScrollView { Content = BuildEditor() };

			var right = new Grid { Children = { _searchCard, _view, _editCard } };
			var body = DK.Cols("*,18,380", 0, cal, new ContentView(), right);
			return Rows(("Auto", top), ("*", body));
		}

		private View BuildEditor()
		{
			(var titleBox, _eTitle) = TextBox();
			_eTitle.Completed += (_, _) => SaveEdit();
			var (owner, ownerSel) = OwnerRadio(Owners.List, _eOwner, o => _eOwner = o);
			_eOwnerSel = ownerSel;
			(var catBox, _eCategory) = ComboBox(ScheduleLogic.Categories, "일반", _ => { });
			(var repBox, _eRepeat) = ComboBox(ScheduleLogic.Repeats, "없음", _ => { });
			_eStart.DateSelected += (_, e) => { if (_eEnd.Date < e.NewDate) _eEnd.Date = e.NewDate; };
			(var allDay, _eAllDay) = CheckRow("하루 종일", true, v => _times.IsVisible = !v);
			allDay.Margin = new Thickness(0, 10, 0, 0);
			(var stBox, _eStartTime) = TextBox();
			(var etBox, _eEndTime) = TextBox();
			foreach (var e in new[] { _eStartTime, _eEndTime })
			{
				var en = e;
				en.Unfocused += (_, _) => { if (SmartInput.ParseTime(en.Text) is { } t) en.Text = t; };
			}
			_times = Two(DK.Field("시작 시간 (예: 1430, 오후 2시)", stBox), DK.Field("끝 시간 (선택)", etBox));
			(var placeBox, _ePlace) = TextBox();
			(var remBox, _eRemind) = ComboBox(ScheduleLogic.Reminds.Select(r => r.Text).ToList(), "하루 전", _ => { });
			var memoBox = DK.Input(_eMemo); memoBox.Padding = new Thickness(8, 4);

			_delBtn = DK.DangerButton("삭제", DeleteEdit);
			_copyBtn = DK.SecondaryButton("복사", CopyEdit);
			_copyBtn.Margin = new Thickness(6, 0, 0, 0);
			ToolTipProperties.SetText(_copyBtn, "이 일정을 그대로 복사해서 다른 날짜로 저장");
			var save = DK.PrimaryButton("저장", SaveEdit);
			save.Padding = new Thickness(20, 8); save.Margin = new Thickness(8, 0, 0, 0);
			var buttons = DK.Cols("Auto,Auto,*,Auto,Auto", 0, _delBtn, _copyBtn, new ContentView(), DK.SecondaryButton("취소", CancelEdit), save);
			buttons.Margin = new Thickness(0, 16, 0, 0);

			return new VerticalStackLayout
			{
				Margin = new Thickness(0, 0, 4, 0),
				Children =
				{
					_editTitle,
					DK.Field("무엇을?", titleBox),
					DK.Field("누구?", owner),
					Two(DK.Field("분류", catBox), DK.Field("반복", repBox)),
					Two(DK.Field("시작일", DK.Input(_eStart)), DK.Field("종료일", DK.Input(_eEnd))),
					allDay,
					_times,
					Two(DK.Field("장소 (선택)", placeBox), DK.Field("알림", remBox)),
					DK.Field("메모", memoBox),
					_eError,
					buttons,
				}
			};
		}

		private static Grid Two(View a, View b) => DK.Cols("*,10,*", 0, a, new ContentView(), b);

		// ── 데이터 ──
		public void Refresh()
		{
			if (_store.ReloadIfChanged() && ScheduleLogic.FixUp(_store.Data)) _store.Save("일정 형식 정리");
			Redraw();
		}

		private IEnumerable<ScheduleItem> Filtered => _store.Data.Items.Where(i => _ownerFilter == "전체" || i.Owner == _ownerFilter || i.Owner == Owners.Joint);

		private void Select(DateTime d)
		{
			_selected = d.Date;
			if (d.Year != _month.Year || d.Month != _month.Month) _month = new DateTime(d.Year, d.Month, 1);
			Redraw();
		}

		private void Redraw()
		{
			_monthLabel.Text = _month.ToString("yyyy년 M월") + " ▾";
			var start = _month.AddDays(-(int)_month.DayOfWeek);
			var end = start.AddDays(41);
			var occ = ScheduleLogic.Expand(Filtered, start, end).ToList();
			for (int i = 0; i < 42; i++)
			{
				var d = start.AddDays(i);
				_cellDate[i] = d;
				var isToday = d == DateTime.Today;
				var isSel = d == _selected.Date;
				var holiday = KoreanHolidays.Name(d) ?? "";
				var cell = _cells[i];
				cell.BackgroundColor = isSel ? DK.PrimaryLight : isToday ? Color.FromArgb("#FFF8E1") : DK.RowAlt;
				cell.Stroke = isSel ? DK.Primary : Colors.Transparent;
				cell.Opacity = d.Month == _month.Month ? 1 : 0.4;
				var lbl = _dayLabels[i];
				lbl.Text = d.Day.ToString();
				lbl.TextColor = d.DayOfWeek == DayOfWeek.Sunday || holiday != "" ? DK.Expense : d.DayOfWeek == DayOfWeek.Saturday ? DK.Primary : DK.Text;
				lbl.FontAttributes = isToday ? FontAttributes.Bold : FontAttributes.None;
				_holidays[i].Text = holiday;
				var evs = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
				var chips = _chips[i];
				chips.Children.Clear();
				foreach (var o in evs.Take(3))
					chips.Add(new Border
					{
						BackgroundColor = Color.FromArgb(o.Color), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 4 },
						Padding = new Thickness(4, 0), Margin = new Thickness(0, 1, 0, 0),
						Content = new Label { Text = o.Title, FontSize = 10.5, TextColor = Colors.White, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
					});
				if (evs.Count > 3) chips.Add(new Label { Text = $"+{evs.Count - 3}", FontSize = 10, TextColor = DK.Sub });
			}

			// 그날 일정
			_selectedLabel.Text = _selected.ToString("M월 d일 dddd") + (KoreanHolidays.Name(_selected) is { } h ? $" · {h}" : "");
			var day = ScheduleLogic.Expand(Filtered, _selected.Date, _selected.Date).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
			_dayBulk.SetRows(day);
			_dayRows.Children.Clear();
			foreach (var o in day) _dayRows.Add(EventRow(o));
			_dayEmpty.IsVisible = day.Count == 0;

			// 다가오는 일정
			var up = ScheduleLogic.Expand(Filtered, DateTime.Today, DateTime.Today.AddDays(60)).Where(o => !o.IsDone).OrderBy(o => o.Start).ThenBy(o => o.Item.StartTime).Take(15).ToList();
			_upcoming.Children.Clear();
			foreach (var o in up) _upcoming.Add(JumpRow(o, o.DateText));
			_upcomingEmpty.IsVisible = up.Count == 0;

			// 검색: 제목·장소·메모·분류 (반복 일정은 다가오는 회차, 없으면 마지막 회차)
			var q = _search.Trim();
			var results = q == "" ? new List<Occurrence>() : Filtered
				.Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Place.Contains(q, StringComparison.OrdinalIgnoreCase)
						 || i.Memo.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
				.Select(i => ScheduleLogic.Expand(new[] { i }, DateTime.Today, DateTime.Today.AddYears(2)).FirstOrDefault()
						  ?? ScheduleLogic.Expand(new[] { i }, i.StartDate.Date, DateTime.Today).LastOrDefault())
				.OfType<Occurrence>()
				.OrderBy(o => o.End < DateTime.Today ? 1 : 0).ThenBy(o => o.End < DateTime.Today ? -o.Start.Ticks : o.Start.Ticks)
				.Take(80).ToList();
			_searchTitle.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = "검색 결과 ", FontAttributes = FontAttributes.Bold, TextColor = DK.Text },
					new Span { Text = $"{results.Count}건", TextColor = DK.Sub },
				}
			};
			_searchBulk.SetRows(results);
			_results.Children.Clear();
			foreach (var o in results) _results.Add(JumpRow(o, o.Start.ToString("yyyy.M.d (ddd)"), _searchBulk.Box(o)));
			_resultsEmpty.IsVisible = results.Count == 0;

			// 요약: 오늘 · 이번 주
			var t = DateTime.Today;
			var weekEnd = t.AddDays(6 - (int)t.DayOfWeek);
			var todayN = ScheduleLogic.Expand(Filtered, t, t).Count(o => !o.IsDone);
			var weekN = ScheduleLogic.Expand(Filtered, t, weekEnd).Count(o => !o.IsDone);
			_summary.Text = (todayN > 0 ? $"오늘 일정 {todayN}개" : "오늘은 일정이 없어요") + (weekN > todayN ? $" · 이번 주 {weekN}개" : "");

			UpdateMode();
		}

		private void UpdateMode()
		{
			var searching = !string.IsNullOrWhiteSpace(_search);
			_editCard.IsVisible = _editing;
			_searchCard.IsVisible = searching && !_editing;
			_view.IsVisible = !searching && !_editing;
			_editTitle.Text = _editItem == null ? "새 일정" : "일정 수정";
			_delBtn.IsVisible = _copyBtn.IsVisible = _editItem != null;
			_eError.IsVisible = !string.IsNullOrEmpty(_eError.Text);
		}

		/// <summary>PC EventRow: 색 막대 + 이름·설명·메모 + 사람</summary>
		private View EventRow(Occurrence o)
		{
			var title = new Label { Text = o.Title, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation };
			if (o.IsDone) { title.TextDecorations = TextDecorations.Strikethrough; title.Opacity = 0.5; }
			var text = DK.Stack(0, title, new Label { Text = o.Sub, FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation });
			if (!string.IsNullOrEmpty(o.Item.Memo)) text.Add(new Label { Text = o.Item.Memo, FontSize = 11, TextColor = Body2, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
			var badge = DK.OwnerBadge(o.Owner);
			badge.VerticalOptions = LayoutOptions.Start; badge.Margin = new Thickness(8, 2, 0, 0);
			var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
			g.Add(new Border { WidthRequest = 4, BackgroundColor = Color.FromArgb(o.Color), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 2 }, Margin = new Thickness(0, 2, 10, 2) });
			g.Add(text, 1); g.Add(badge, 2);
			var rb = RowButton(g, () => Edit(o));
			ToolTipProperties.SetText(rb, "눌러서 수정");
			return WithBox(_dayBulk.Box(o), rb);
		}

		/// <summary>체크 칸은 줄 버튼 밖 왼쪽에 (체크만 바뀌고 일정은 안 열림)</summary>
		private static View WithBox(CheckBox cb, View row)
		{
			cb.VerticalOptions = LayoutOptions.Start;
			cb.Margin = new Thickness(0, 6, 0, 0);
			var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
			g.Add(cb); g.Add(row, 1);
			return g;
		}

		/// <summary>다가오는 일정·검색 결과 한 줄: D-day | 이름·설명 (누르면 그 날짜로). 검색 결과는 왼쪽에 체크 칸</summary>
		private View JumpRow(Occurrence o, string date, CheckBox? box = null)
		{
			var left = DK.Stack(0,
				new Label { Text = o.DDay, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(o.Color) },
				new Label { Text = date, FontSize = 10.5, TextColor = DK.Sub });
			var right = DK.Stack(0,
				new Label { Text = o.Title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation },
				new Label { Text = o.Sub, FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation });
			var rb = RowButton(DK.Cols("96,*", 0, left, right), () => Jump(o));
			return box == null ? rb : WithBox(box, rb);
		}

		private void Jump(Occurrence o)
		{
			_search = "";
			_searchEntry.Text = "";
			Select(o.Start);
		}

		// ── 추가/수정 ──
		private void New()
		{
			_editItem = null;
			_eTitle.Text = ""; _eMemo.Text = ""; _ePlace.Text = "";
			_eOwner = _ownerFilter == "전체" ? Owners.Joint : _ownerFilter; _eOwnerSel(_eOwner);
			_eCategory.SelectedItem = "일반"; _eRepeat.SelectedItem = "없음"; _eRemind.SelectedItem = "하루 전";
			_eStart.Date = _selected.Date; _eEnd.Date = _selected.Date;
			_eAllDay.IsChecked = true; _times.IsVisible = false;
			_eStartTime.Text = ""; _eEndTime.Text = ""; _eError.Text = "";
			_editing = true;
			UpdateMode();
			_eTitle.Focus();
		}

		private void Edit(Occurrence o)
		{
			var i = o.Item;
			_editItem = i;
			_eTitle.Text = i.Title; _eMemo.Text = i.Memo; _ePlace.Text = i.Place;
			_eOwner = string.IsNullOrEmpty(i.Owner) ? Owners.Joint : i.Owner; _eOwnerSel(_eOwner);
			_eCategory.SelectedItem = ScheduleLogic.Categories.Contains(i.Category) ? i.Category : null;
			_eRepeat.SelectedItem = ScheduleLogic.Repeats.Contains(i.Repeat) ? i.Repeat : "없음";
			_eStart.Date = i.StartDate.Date; _eEnd.Date = i.EndDate.Date;
			_eAllDay.IsChecked = i.IsAllDay; _times.IsVisible = !i.IsAllDay;
			_eStartTime.Text = i.StartTime; _eEndTime.Text = i.EndTime;
			_eRemind.SelectedItem = ScheduleLogic.Reminds.FirstOrDefault(r => r.Days == i.RemindDays).Text ?? "하루 전";
			_eError.Text = "";
			_editing = true;
			UpdateMode();
		}

		private void CancelEdit() { _editing = false; _editItem = null; UpdateMode(); }

		/// <summary>보고 있는 일정을 그대로 복사해 새 일정으로 (날짜만 바꿔 저장)</summary>
		private void CopyEdit()
		{
			if (_editItem == null) return;
			_editItem = null;
			_eError.Text = "복사본이에요. 날짜를 바꾸고 저장하세요.";
			UpdateMode();
			_eTitle.Focus();
		}

		private static bool ValidTime(string? t) => string.IsNullOrWhiteSpace(t) || SmartInput.ParseTime(t) != null;
		private static string NormTime(string? t) => SmartInput.ParseTime(t) ?? "";

		private void SaveEdit()
		{
			var title = (_eTitle.Text ?? "").Trim();
			var allDay = _eAllDay.IsChecked;
			if (title == "") { _eError.Text = "일정 이름을 넣어주세요."; UpdateMode(); return; }
			if (!allDay && (!ValidTime(_eStartTime.Text) || !ValidTime(_eEndTime.Text) || string.IsNullOrWhiteSpace(_eStartTime.Text)))
			{ _eError.Text = "시간을 알아볼 수 없어요. 1430, 14:30, 오후 2시 처럼 넣어주세요."; UpdateMode(); return; }
			var isNew = _editItem == null;
			var it = _editItem ?? new ScheduleItem { Id = Guid.NewGuid().ToString("N") };
			it.Title = title; it.Memo = (_eMemo.Text ?? "").Trim(); it.Place = (_ePlace.Text ?? "").Trim(); it.Owner = _eOwner;
			it.Category = _eCategory.SelectedItem as string ?? "일반";
			it.StartDate = _eStart.Date.Date; it.EndDate = _eEnd.Date.Date < _eStart.Date.Date ? _eStart.Date.Date : _eEnd.Date.Date; it.IsAllDay = allDay;
			it.StartTime = allDay ? "" : NormTime(_eStartTime.Text); it.EndTime = allDay ? "" : NormTime(_eEndTime.Text);
			it.Repeat = _eRepeat.SelectedItem as string ?? "없음";
			it.RemindDays = ScheduleLogic.Reminds.FirstOrDefault(r => r.Text == (_eRemind.SelectedItem as string ?? "하루 전")).Days;
			if (isNew) _store.Data.Items.Add(it);
			_store.Save($"일정 {(isNew ? "추가" : "수정")}: {it.Title} ({it.StartDate:yyyy.M.d})");
			if (_store.LastError != null) Toast.Show(_store.LastError);
			_editing = false; _editItem = null;
			Select(it.StartDate);
			Toast.Show($"'{it.Title}' 저장했어요");
		}

		private void DeleteEdit()
		{
			var it = _editItem;
			if (it == null) return;
			_store.Data.Items.Remove(it);
			_store.Save($"일정 삭제: {it.Title}");
			_editing = false; _editItem = null;
			Redraw();
			ToastUndo($"'{it.Title}' 일정을 지웠어요", () => { _store.Data.Items.Add(it); _store.Save($"일정 복구: {it.Title}"); Redraw(); });
		}

		private static string ConfirmText(List<Occurrence> list)
		{
			var items = list.Select(o => o.Item).Distinct().ToList();
			return $"{items.Count}개를 삭제할까요?" + (items.Any(i => i.Repeat != "없음") ? "\n(반복 일정은 모든 회차가 지워져요)" : "");
		}

		/// <summary>체크한 일정 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
		private void DeleteMany(List<Occurrence> list)
		{
			var del = list.Select(o => o.Item).Distinct().ToList();
			foreach (var it in del) _store.Data.Items.Remove(it);
			_store.Save($"일정 삭제: {del.Count}개");
			if (_store.LastError != null) Toast.Show(_store.LastError);
			Redraw();
			ToastUndo($"일정 {del.Count}개를 지웠어요", () => { _store.Data.Items.AddRange(del); _store.Save($"일정 복구: {del.Count}개"); Redraw(); });
		}
	}
}
