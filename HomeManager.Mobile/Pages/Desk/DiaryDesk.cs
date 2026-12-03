using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Diary.ViewModels;
using HomeManager.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;
using DiaryData = HomeManager.Diary.ViewModels.DiaryData;
using DiaryItem = HomeManager.Diary.ViewModels.DiaryItem;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 일기 화면 = PC HomeManager.Diary/Views/DiaryView.xaml.
/// 왼쪽: 달력(점 = 그날 쓴 일기·기분 색) + N년 전 오늘 + 이번 달 기분 / 오른쪽: 그날 남편 | 아내 일기 나란히 (자동 저장), 검색하면 검색 결과
/// </summary>
public static class DiaryDesk
{
	public static Page Create()
	{
		var s = new State();
		return new FlushPage("일기", s.Refresh, s.Flush) { Content = s.Build() };
	}

	private sealed class State
	{
		public readonly LifeStore<DiaryData> Store = new("diary.json");
		public DateTime Month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
		public DateTime SelectedDate = DateTime.Today;
		private string _search = "";
		private readonly Panel _husband, _wife;

		// 화면
		private readonly Label _summary = new() { FontSize = 12 };
		private readonly Label _monthLabel = new() { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0) };
		private readonly Border[] _cells = new Border[42];
		private readonly Label[] _dayLabels = new Label[42];
		private readonly Ellipse[] _hDots = new Ellipse[42], _wDots = new Ellipse[42];
		private readonly Color[] _cellBg = new Color[42];
		private readonly DateTime[] _cellDate = new DateTime[42];
		private readonly Border _memoriesCard;
		private readonly Label _memoriesTitle = new() { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		private readonly VerticalStackLayout _memories = new();
		private readonly VerticalStackLayout _moodBars = new();
		private readonly Label _selectedLabel = new() { FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0) };
		private readonly Grid _dayView = new();
		private readonly Border _searchCard;
		private readonly Label _resultTitle = new() { FontSize = 15, TextColor = DK.Text, Margin = new Thickness(0, 0, 0, 10) };
		private readonly VerticalStackLayout _results = new();
		private readonly Label _resultsEmpty = Empty("찾는 내용의 일기가 없어요.");

		public State()
		{
			FixUp();
			_husband = new Panel(this, "남편");
			_wife = new Panel(this, "아내");
			_memoriesCard = DK.Card(new View[0]);
			_searchCard = DK.Card(new View[0]);
			_bulk = new BulkSelect<DiaryItem>(d => d.Id, DeleteMany);
		}

		private readonly BulkSelect<DiaryItem> _bulk;   // 검색 결과 체크해서 한꺼번에 삭제

		public View Build()
		{
			// ── 머리줄: 이번 달 요약 · 연속 작성 | 검색 ──
			var (search, searchEntry) = SearchBox("일기 검색 (제목·내용)", t => { if (t == _search) return; _search = t; RedrawSearch(); }, 250, 240);
			_searchEntryClear = () => searchEntry.Text = "";
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 16) };
			top.Add(_summary); top.Add(search, 1);

			// ── 왼쪽: 달력 ──
			var nav = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
			nav.Add(IconButton(Ic.Left, DK.Text, () => { Month = Month.AddMonths(-1); Redraw(); }, 12));
			nav.Add(_monthLabel, 1);
			DateJumpPicker.Attach(_monthLabel, () => SelectedDate, SelectDate);
			nav.Add(IconButton(Ic.Right, DK.Text, () => { Month = Month.AddMonths(1); Redraw(); }, 12), 2);
			nav.Add(SmallButton("오늘", () => SelectDate(DateTime.Today)), 4);
			var week = WeekHeader(11, false);
			week.Margin = new Thickness(0, 0, 0, 4);
			var grid = Uniform(7, 6, 48);
			for (int i = 0; i < 42; i++)
			{
				var idx = i;
				_dayLabels[i] = new Label { FontSize = 13, HorizontalOptions = LayoutOptions.Center };
				_hDots[i] = new Ellipse { WidthRequest = 8, HeightRequest = 8, Margin = new Thickness(1, 0) };
				_wDots[i] = new Ellipse { WidthRequest = 8, HeightRequest = 8, Margin = new Thickness(1, 0) };
				ToolTipProperties.SetText(_hDots[i], "남편 일기");
				ToolTipProperties.SetText(_wDots[i], "아내 일기");
				var cell = new Border
				{
					StrokeShape = new RoundRectangle { CornerRadius = 9 }, StrokeThickness = 1.5, Margin = 1, Stroke = Colors.Transparent,
					Content = new VerticalStackLayout
					{
						VerticalOptions = LayoutOptions.Center,
						Children = { _dayLabels[i], new HorizontalStackLayout { HeightRequest = 8, Margin = new Thickness(0, 3, 0, 0), HorizontalOptions = LayoutOptions.Center, Children = { _hDots[i], _wDots[i] } } }
					}
				};
				Desktop.Tap(cell, () => SelectDate(_cellDate[idx]), null);
				var p = new PointerGestureRecognizer();
				p.PointerEntered += (_, _) => { if (_cellBg[idx] == Colors.Transparent) cell.BackgroundColor = DK.Bg; };
				p.PointerExited += (_, _) => cell.BackgroundColor = _cellBg[idx];
				cell.GestureRecognizers.Add(p);
				_cells[i] = cell;
				grid.Add(cell, i % 7, i / 7);
			}
			var foot = DK.SubText("점 = 그날 쓴 일기 (왼쪽 남편, 오른쪽 아내) · 점 색 = 그날 기분");
			foot.FontSize = 11; foot.Margin = new Thickness(4, 8, 0, 0);
			var cal = DK.Card(DK.Stack(0, nav, week, grid, foot), 14);

			// N년 전 오늘
			_memoriesCard.Padding = new Thickness(16, 12);
			_memoriesCard.Margin = new Thickness(0, 14, 0, 0);
			var heart = Icon(Ic.Heart, Color.FromArgb("#DB5C8A"), 13);
			_memoriesCard.Content = DK.Stack(0, new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(0, 0, 0, 6), Children = { heart, _memoriesTitle } }, _memories);

			// 이번 달 기분
			var moodCard = DK.Card(DK.Stack(0, new Label { Text = "이번 달 기분", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Margin = new Thickness(0, 0, 0, 8) }, _moodBars));
			moodCard.Padding = new Thickness(16, 12);
			moodCard.Margin = new Thickness(0, 14, 0, 0);

			var left = new ScrollView { Content = DK.Stack(0, cal, _memoriesCard, moodCard) };

			// ── 오른쪽: 그날 일기 (남편 | 아내) ──
			var dayNav = new HorizontalStackLayout { Margin = new Thickness(0, 0, 0, 12) };
			var prev = IconButton(Ic.Left, DK.Text, () => SelectDate(SelectedDate.AddDays(-1)), 12);
			ToolTipProperties.SetText(prev, "전날");
			var next = IconButton(Ic.Right, DK.Text, () => SelectDate(SelectedDate.AddDays(1)), 12);
			ToolTipProperties.SetText(next, "다음날");
			dayNav.Add(prev); dayNav.Add(_selectedLabel); dayNav.Add(next);
			var pages = DK.Cols("*,14,*", 0, _husband.Root, new ContentView(), _wife.Root);
			_dayView.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			_dayView.RowDefinitions.Add(new RowDefinition(GridLength.Star));
			_dayView.Add(dayNav, 0, 0); _dayView.Add(pages, 0, 1);

			// 검색 결과
			var resultsArea = new Grid { Children = { new ScrollView { Content = _results }, _resultsEmpty } };
			_resultsEmpty.HorizontalOptions = LayoutOptions.Center;
			_resultsEmpty.VerticalOptions = LayoutOptions.Start;
			_bulk.Header.Margin = new Thickness(0, 0, 0, 8);
			_searchCard.Content = Rows(("Auto", _resultTitle), ("Auto", _bulk.Header), ("*", resultsArea));
			_searchCard.IsVisible = false;

			var right = new Grid { Children = { _dayView, _searchCard } };
			var body = DK.Cols("370,18,*", 0, left, new ContentView(), right);
			return Rows(("Auto", top), ("*", body));
		}

		private void FixUp()
		{
			bool changed = false;
			foreach (var d in Store.Data.Items)
			{
				if (string.IsNullOrEmpty(d.Id)) { d.Id = Guid.NewGuid().ToString("N"); changed = true; }
				var m = Moods.Normalize(d.Mood);
				if (m != d.Mood) { d.Mood = m; changed = true; }
				if (d.Date.TimeOfDay != TimeSpan.Zero) { d.Date = d.Date.Date; changed = true; }
			}
			if (changed) Store.Save("일기 형식 정리");
		}

		public void Refresh()
		{
			if (Store.ReloadIfChanged()) FixUp();
			Redraw();
		}

		public void Flush() { _husband.Flush(); _wife.Flush(); }

		private void SelectDate(DateTime d)
		{
			Flush();
			SelectedDate = d.Date;
			if (d.Year != Month.Year || d.Month != Month.Month) Month = new DateTime(d.Year, d.Month, 1);
			Redraw();
		}

		public void Redraw()
		{
			var first = Month;
			var start = first.AddDays(-(int)first.DayOfWeek);
			var items = Store.Data.Items;
			_monthLabel.Text = Month.ToString("yyyy년 M월") + " ▾";
			for (int i = 0; i < 42; i++)
			{
				var d = start.AddDays(i);
				_cellDate[i] = d;
				var h = items.FirstOrDefault(x => x.Date.Date == d && x.Author == "남편");
				var w = items.FirstOrDefault(x => x.Date.Date == d && x.Author == "아내");
				var isToday = d == DateTime.Today;
				var isSel = d == SelectedDate.Date;
				var holiday = KoreanHolidays.Name(d) ?? "";
				var cell = _cells[i];
				_cellBg[i] = isSel ? DK.PrimaryLight : isToday ? Color.FromArgb("#FFF8E1") : Colors.Transparent;
				cell.BackgroundColor = _cellBg[i];
				cell.Stroke = isSel ? DK.Primary : Colors.Transparent;
				cell.Opacity = d.Month == first.Month ? 1 : 0.35;
				ToolTipProperties.SetText(cell, holiday == "" ? null! : holiday);
				var lbl = _dayLabels[i];
				lbl.Text = d.Day.ToString();
				lbl.TextColor = d.DayOfWeek == DayOfWeek.Sunday || holiday != "" ? DK.Expense : d.DayOfWeek == DayOfWeek.Saturday ? DK.Primary : DK.Text;
				lbl.FontAttributes = isToday ? FontAttributes.Bold : FontAttributes.None;
				_hDots[i].IsVisible = h != null; if (h != null) _hDots[i].Fill = Color.FromArgb(Moods.ColorOf(h.Mood));
				_wDots[i].IsVisible = w != null; if (w != null) _wDots[i].Fill = Color.FromArgb(Moods.ColorOf(w.Mood));
			}

			var inMonth = items.Where(x => x.Date.Year == first.Year && x.Date.Month == first.Month).ToList();
			var monthSummary = $"이번 달 남편 {inMonth.Count(x => x.Author == "남편")}편 · 아내 {inMonth.Count(x => x.Author == "아내")}편";

			// 이번 달 기분
			var max = Math.Max(1, Moods.List.Max(m => inMonth.Count(x => x.Mood == m.Name)));
			_moodBars.Children.Clear();
			foreach (var m in Moods.List)
			{
				var n = inMonth.Count(x => x.Mood == m.Name);
				var bar = DK.Bar((double)n / max, Color.FromArgb(m.Color), 8);
				bar.Margin = new Thickness(4, 0); bar.VerticalOptions = LayoutOptions.Center;
				var row = DK.Cols("44,*,40", 0,
					L(m.Name, 12), bar,
					new Label { Text = $"{n}일", FontSize = 12, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center });
				row.Margin = new Thickness(0, 3);
				_moodBars.Add(row);
			}

			// 지난 해 같은 날 일기 (N년 전 오늘)
			var sel = SelectedDate.Date;
			var mem = items.Where(x => x.Date.Year < sel.Year && x.Date.Month == sel.Month && x.Date.Day == sel.Day).OrderByDescending(x => x.Date).ToList();
			_memoriesCard.IsVisible = mem.Count > 0;
			_memoriesTitle.Text = $"{sel:M월 d일}의 지난 일기";
			_memories.Children.Clear();
			foreach (var d in mem)
			{
				var dot = Dot(Color.FromArgb(Moods.ColorOf(d.Mood)), 9);
				dot.VerticalOptions = LayoutOptions.Start; dot.Margin = new Thickness(0, 5, 8, 0);
				var txt = DK.Stack(0,
					new Label { Text = $"{Math.Max(1, DateTime.Today.Year - d.Date.Year)}년 전 · {d.Date:yyyy.M.d} · {d.Author}", FontSize = 11, TextColor = Color.FromArgb("#DB5C8A"), FontAttributes = FontAttributes.Bold },
					new Label { Text = TitleOf(d), FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation },
					new Label { Text = Snippet(d, ""), FontSize = 11.5, TextColor = Body2, LineBreakMode = LineBreakMode.TailTruncation });
				var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
				row.Add(dot); row.Add(txt, 1);
				var rb = RowButton(row, () => OpenResult(d));
				ToolTipProperties.SetText(rb, "그 날 일기 보기");
				_memories.Add(rb);
			}

			// 연속 작성 (오늘 또는 어제까지 끊기지 않은 날 수)
			var dates = items.Select(x => x.Date.Date).ToHashSet();
			var d0 = dates.Contains(DateTime.Today) ? DateTime.Today : DateTime.Today.AddDays(-1);
			int streak = 0;
			while (dates.Contains(d0.AddDays(-streak))) streak++;
			var streakText = streak >= 2 ? $"🔥 {streak}일 연속으로 쓰고 있어요" : dates.Contains(DateTime.Today) ? "오늘 일기 썼어요 ✔" : "오늘 일기를 아직 안 썼어요";
			_summary.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = monthSummary, TextColor = DK.Sub },
					new Span { Text = "  ·  ", TextColor = DK.Sub },
					new Span { Text = streakText, TextColor = Color.FromArgb("#C27C00"), FontAttributes = FontAttributes.Bold },
				}
			};

			_selectedLabel.Text = SelectedDate.ToString("yyyy년 M월 d일 dddd") + (KoreanHolidays.Name(SelectedDate) is { } hn ? $" · {hn}" : "");
			_husband.Load(); _wife.Load();
			RedrawSearch();
		}

		private void RedrawSearch()
		{
			var s = _search.Trim();
			var searching = s != "";
			_dayView.IsVisible = !searching;
			_searchCard.IsVisible = searching;
			if (!searching) return;
			var results = Store.Data.Items
				.Where(d => d.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || d.Body.Contains(s, StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(d => d.Date).Take(100).ToList();
			_resultTitle.FormattedText = new FormattedString
			{
				Spans =
				{
					new Span { Text = "검색 결과 ", FontAttributes = FontAttributes.Bold, TextColor = DK.Text },
					new Span { Text = $"{results.Count}건", TextColor = DK.Sub },
				}
			};
			_bulk.SetRows(results);
			_results.Children.Clear();
			foreach (var d in results)
			{
				var dot = Dot(Color.FromArgb(Moods.ColorOf(d.Mood)), 10);
				dot.VerticalOptions = LayoutOptions.Start; dot.Margin = new Thickness(0, 5, 10, 0);
				var head = new Label
				{
					FontSize = 13, TextColor = DK.Text,
					FormattedText = new FormattedString
					{
						Spans =
						{
							new Span { Text = TitleOf(d), FontAttributes = FontAttributes.Bold },
							new Span { Text = $" {d.Date:yyyy.M.d (ddd)}", FontSize = 11, TextColor = DK.Sub },
							new Span { Text = $" {d.Author}", FontSize = 11, TextColor = DK.Sub },
						}
					}
				};
				var snip = new Label { Text = Snippet(d, s), FontSize = 12, TextColor = Body2, LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(0, 2, 0, 0) };
				var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
				row.Add(dot); row.Add(DK.Stack(0, head, snip), 1);
				// 체크 칸은 줄 버튼 밖 왼쪽에 (체크만 바뀌고 일기는 안 열림)
				var cb = _bulk.Box(d);
				cb.VerticalOptions = LayoutOptions.Start;
				cb.Margin = new Thickness(0, 6, 0, 0);
				var line = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
				line.Add(cb); line.Add(RowButton(row, () => OpenResult(d)), 1);
				_results.Add(line);
			}
			_resultsEmpty.IsVisible = results.Count == 0;
		}

		private static string TitleOf(DiaryItem d) => string.IsNullOrWhiteSpace(d.Title) ? "(제목 없음)" : d.Title;

		private static string Snippet(DiaryItem d, string q)
		{
			var i = q == "" ? -1 : d.Body.IndexOf(q, StringComparison.OrdinalIgnoreCase);
			var s = i < 0 ? d.Body : d.Body.Substring(Math.Max(0, i - 20));
			s = s.Replace("\n", " ");
			return s.Length > 80 ? s[..80] + "…" : s;
		}

		private void OpenResult(DiaryItem d)
		{
			_search = "";
			_searchEntryClear?.Invoke();
			SelectDate(d.Date);
		}
		private Action? _searchEntryClear;

		public void Saved(string label)
		{
			Store.Save(label);
			if (Store.LastError != null) Toast.Show(Store.LastError);
			Redraw();
		}

		/// <summary>체크한 일기 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
		private void DeleteMany(List<DiaryItem> del)
		{
			Flush();
			foreach (var d in del) Store.Data.Items.Remove(d);
			Store.Save($"일기 삭제: {del.Count}개");
			if (Store.LastError != null) Toast.Show(Store.LastError);
			Redraw();
			ToastUndo($"일기 {del.Count}개를 지웠어요", () =>
			{
				Store.Data.Items.AddRange(del);
				Store.Save($"일기 복구: {del.Count}개");
				Redraw();
			});
		}

		public void Deleted(DiaryItem d)
		{
			Store.Data.Items.Remove(d);
			Store.Save($"일기 삭제: {d.Author} {d.Date:yyyy.M.d}");
			Redraw();
			ToastUndo($"{d.Author}의 {d.Date:M월 d일} 일기를 지웠어요", () =>
			{
				Store.Data.Items.Add(d);
				Store.Save($"일기 복구: {d.Author} {d.Date:yyyy.M.d}");
				Redraw();
			});
		}
	}

	/// <summary>선택한 날짜의 한 사람 일기 (자동 저장) — PC DiaryPage + PageTemplate</summary>
	private sealed class Panel
	{
		private static readonly string[] Prompts =
		{
			"오늘 있었던 일을 적어보세요", "오늘 가장 고마웠던 일은?", "오늘 웃었던 순간은?", "오늘 먹은 것 중 제일 맛있었던 건?",
			"요즘 가장 신경 쓰이는 일은?", "오늘 배우자에게 하고 싶은 말은?", "이번 주에 꼭 하고 싶은 것은?", "오늘 나를 칭찬한다면?",
			"오늘 하루를 한 단어로 표현하면?", "내일의 나에게 한마디", "최근에 새로 알게 된 것은?", "오늘 힘들었던 일과, 그래도 버틴 나에게",
		};

		private readonly State _vm;
		private readonly string _author;
		private readonly Debounce _auto;
		private DiaryItem? _item;
		private bool _loading;
		private string _title = "", _body = "", _mood = "보통", _weather = "", _savedText = "";

		public readonly Border Root;
		private readonly View _empty, _page;
		private readonly Entry _titleBox = new BareEntry { FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Placeholder = "제목", PlaceholderColor = Placeholder };
		private readonly Editor _bodyBox = new BareEditor { FontSize = 14, TextColor = DK.Text, AutoSize = EditorAutoSizeOption.Disabled, PlaceholderColor = Placeholder };
		private readonly Label _info = new() { FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 8, 0) };
		private readonly Border _moodPill = new() { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(10, 3), Margin = new Thickness(6, 0, 0, 0), VerticalOptions = LayoutOptions.Center };
		private readonly Label _moodText = new() { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
		private readonly Picker _weatherBox;

		public Panel(State vm, string author)
		{
			_vm = vm; _author = author;
			_auto = new Debounce(900, Save);

			// 아직 안 씀
			var write = DK.PrimaryButton($"{author}의 일기 쓰기", Create, Ic.Pencil);
			write.HorizontalOptions = LayoutOptions.Center;
			var badge = DK.OwnerBadge(author); badge.HorizontalOptions = LayoutOptions.Center;
			var none = Empty("아직 이 날 일기가 없어요"); none.HorizontalOptions = LayoutOptions.Center;
			_empty = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Children = { badge, none, write } };

			// 일기
			var del = IconButton(Ic.Trash, DK.Expense, Delete, 14);
			ToolTipProperties.SetText(del, "삭제 (되돌리기 가능)");
			var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 8) };
			head.Add(DK.OwnerBadge(author)); head.Add(_info, 1); head.Add(del, 2);

			var moods = new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center };
			foreach (var m in Moods.List)
			{
				var b = new Border
				{
					BackgroundColor = Colors.White, Stroke = Color.FromArgb("#E2E6EC"), StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 12 },
					Padding = new Thickness(10, 3), Content = new Label { Text = m.Name, FontSize = 12, TextColor = Body2 },
				};
				var name = m.Name;
				Desktop.Tap(b, () => { if (_mood == name) return; _mood = name; UpdateMood(); Touch(true); }, null);
				HoverStroke(b, () => Color.FromArgb("#E2E6EC"), Color.FromArgb("#B9C2D0"));
				moods.Add(b);
			}
			_moodPill.Content = _moodText;
			var moodRow = new HorizontalStackLayout { Margin = new Thickness(0, 0, 0, 6), Children = { Sub("기분"), moods, _moodPill } };

			var (wBox, wPicker) = ComboBox(Moods.Weathers, "", w => { if (_loading || _weather == w) return; _weather = w; Touch(true); }, 110);
			_weatherBox = wPicker;
			var weatherRow = new HorizontalStackLayout { Margin = new Thickness(0, 0, 0, 10), Children = { Sub("날씨"), wBox } };

			_titleBox.TextChanged += (_, e) => { if (_loading) return; _title = e.NewTextValue ?? ""; Touch(); };
			_bodyBox.TextChanged += (_, e) => { if (_loading) return; _body = e.NewTextValue ?? ""; UpdateInfo(); Touch(); };

			_page = Rows(
				("Auto", head), ("Auto", moodRow), ("Auto", weatherRow), ("Auto", _titleBox),
				("Auto", new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF0F4"), Margin = new Thickness(0, 8, 0, 10) }),
				("*", _bodyBox));

			Root = new Border
			{
				BackgroundColor = Colors.White, Stroke = DK.CardLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 14 },
				Padding = new Thickness(20, 16), Content = new Grid { Children = { _empty, _page } },
			};
		}

		private static Label Sub(string t) { var l = DK.SubText(t); l.VerticalOptions = LayoutOptions.Center; l.Margin = new Thickness(0, 0, 8, 0); return l; }

		private string Prompt => Prompts[Math.Abs(_vm.SelectedDate.DayOfYear * 7 + _vm.SelectedDate.Year + (_author == "아내" ? 5 : 0)) % Prompts.Length];

		public void Load()
		{
			if (_auto.Pending) return;   // 입력 중이면 덮어쓰지 않음
			_loading = true;
			_item = _vm.Store.Data.Items.FirstOrDefault(d => d.Date.Date == _vm.SelectedDate.Date && d.Author == _author);
			_title = _item?.Title ?? ""; _body = _item?.Body ?? ""; _mood = _item?.Mood ?? "보통"; _weather = _item?.Weather ?? "";
			_savedText = _item == null ? "" : $"{_item.UpdatedAt:M.d HH:mm} 저장됨";
			if (_titleBox.Text != _title) _titleBox.Text = _title;
			if (_bodyBox.Text != _body) _bodyBox.Text = _body;
			_bodyBox.Placeholder = Prompt;
			_weatherBox.SelectedItem = Moods.Weathers.Contains(_weather) ? _weather : null;
			_loading = false;
			_empty.IsVisible = _item == null;
			_page.IsVisible = _item != null;
			UpdateMood();
			UpdateInfo();
		}

		private void UpdateMood()
		{
			_moodPill.BackgroundColor = Color.FromArgb(Moods.ColorOf(_mood));
			_moodText.Text = _mood;
		}

		private void UpdateInfo()
		{
			var count = _body.Length == 0 ? "" : $"{_body.Replace("\r", "").Replace("\n", "").Length:N0}자";
			_info.Text = (count + "   " + _savedText).Trim();
		}

		public void Flush() => _auto.Flush();

		private void Touch(bool now = false)
		{
			if (_loading || _item == null) return;
			_savedText = "입력 중...";
			UpdateInfo();
			_auto.Stop();
			if (now) Save(); else _auto.Start();
		}

		private void Save()
		{
			if (_item == null) return;
			if (_item.Title == _title && _item.Body == _body && _item.Mood == _mood && _item.Weather == _weather) { _savedText = $"{_item.UpdatedAt:HH:mm} 저장됨"; UpdateInfo(); return; }
			_item.Title = _title; _item.Body = _body; _item.Mood = _mood; _item.Weather = _weather; _item.UpdatedAt = DateTime.Now;
			_vm.Saved($"일기 저장: {_author} {_item.Date:yyyy.M.d}");
			_savedText = $"{_item.UpdatedAt:HH:mm} 자동 저장됨";
			UpdateInfo();
		}

		private void Create()
		{
			_item = new DiaryItem { Id = Guid.NewGuid().ToString("N"), Date = _vm.SelectedDate.Date, Author = _author, Mood = "좋음" };
			_vm.Store.Data.Items.Add(_item);
			_vm.Saved($"일기 쓰기: {_author} {_item.Date:yyyy.M.d}");
			_titleBox.Focus();
		}

		private void Delete()
		{
			if (_item == null) return;
			_auto.Stop();
			var d = _item; _item = null;
			_vm.Deleted(d);
		}
	}
}
