using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Memo.ViewModels;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;
using MemoData = HomeManager.Memo.ViewModels.MemoData;
using MemoItem = HomeManager.Memo.ViewModels.MemoItem;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 메모 화면 = PC HomeManager.Memo/Views/MemoView.xaml.
/// 왼쪽: 검색·정렬·작성자 + 메모 카드 목록 / 오른쪽: 고른 메모를 바로 편집 (쓰는 대로 자동 저장)
/// </summary>
public static class MemoDesk
{
	private static readonly (string Name, string Bg, string Accent, string Dot)[] Palette =
	{
		("노랑", "#FFF8DB", "#F0B429", "#F0B429"), ("파랑", "#E7EFFE", "#3D63DD", "#3D63DD"), ("초록", "#E3F6EC", "#12A26B", "#12A26B"),
		("분홍", "#FCE8EF", "#DB5C8A", "#DB5C8A"), ("보라", "#EFE9FB", "#7C5CD6", "#7C5CD6"), ("회색", "#F1F3F6", "#6B7280", "#9CA3AF"),
	};
	private static readonly string[] SortList = { "내 순서", "최근 수정순", "만든 순", "제목순" };   // 내 순서 = 저장된 순서 (끌어서 바꿈)

	private static string BgOf(string c) => Palette.FirstOrDefault(p => p.Name == c).Bg ?? "#FFF8DB";
	private static string AccentOf(string c) => Palette.FirstOrDefault(p => p.Name == c).Accent ?? "#F0B429";

	public static Page Create()
	{
		var s = new State();
		var page = new FlushPage("메모", s.Refresh, s.Flush) { Content = s.Build() };
		return page;
	}

	/// <summary>메모 안의 체크 줄: "[ ] 할 일" / "[x] 한 일" (PC CheckLine)</summary>
	private record Check(int LineIndex, string Text, bool Done)
	{
		public static bool IsCheckLine(string l) { var t = l.TrimStart(); return t.StartsWith("[ ]") || t.StartsWith("[x]") || t.StartsWith("[X]"); }
		public static bool IsDoneLine(string l) { var t = l.TrimStart(); return t.StartsWith("[x]") || t.StartsWith("[X]"); }
		public static List<Check> Parse(string? content)
		{
			var list = new List<Check>();
			if (string.IsNullOrEmpty(content)) return list;
			var lines = content.Replace("\r\n", "\n").Split('\n');
			for (int i = 0; i < lines.Length; i++)
				if (IsCheckLine(lines[i])) list.Add(new Check(i, lines[i].TrimStart()[3..].Trim(), IsDoneLine(lines[i])));
			return list;
		}
	}

	private sealed class State
	{
		private readonly LifeStore<MemoData> _store = new("memos.json");
		private readonly Debounce _auto;
		private string _search = "", _author = "전체", _sort = "내 순서";
		private MemoItem? _sel;
		private bool _loading, _fixing, _first = true;
		private List<MemoItem> _order = new();

		// 편집 중인 값
		private string _eTitle = "", _eContent = "", _eAuthor = Owners.Husband, _eColor = "노랑", _savedText = "";
		private bool _ePinned;

		// 화면
		private readonly Label _count = new() { FontSize = 12, TextColor = DK.Sub };
		private readonly VerticalStackLayout _list = new() { Margin = new Thickness(0, 0, 6, 0) };
		private readonly Label _listEmpty = Empty("메모가 없어요.\n[새 메모]를 눌러 시작해 보세요.");
		private readonly Border _editor = new() { StrokeShape = new RoundRectangle { CornerRadius = 14 }, Stroke = DK.CardLine, StrokeThickness = 1 };
		private readonly VerticalStackLayout _noSel = new() { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 4 };
		private readonly Entry _title = new BareEntry { FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, Placeholder = "제목", PlaceholderColor = Placeholder };
		private readonly Editor _content = new BareEditor
		{
			FontSize = 14.5, TextColor = DK.Text, AutoSize = EditorAutoSizeOption.Disabled,
			Placeholder = "내용을 입력하세요 (체크리스트는 위 ✓ 버튼 또는 줄 앞에 [ ] )", PlaceholderColor = Placeholder,
		};
		private readonly Label _footer = new() { FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 8, 0, 0) };
		private readonly Border _checksBox = new()
		{
			BackgroundColor = Colors.White.WithAlpha(0.5f), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 10),
		};
		private readonly Label _checksText = new() { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Sub, VerticalOptions = LayoutOptions.Center };
		private readonly VerticalStackLayout _checks = new();
		private readonly HorizontalStackLayout _colors = new() { VerticalOptions = LayoutOptions.Center };
		private readonly ContentView _pinHolder = new();
		private Action<string> _ownerSel = _ => { };
		private Entry? _searchEntry;
		private readonly BulkSelect<MemoItem> _bulk;   // 체크해서 한꺼번에 삭제

		public State()
		{
			_auto = new Debounce(800, SaveCurrent);
			_bulk = new BulkSelect<MemoItem>(m => m.Id, DeleteMany);
			FixIds();
		}

		public View Build()
		{
			// ── 머리줄: 메모 개수 + 새 메모 ──
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 16) };
			top.Add(_count);
			var newBtn = DK.PrimaryButton("새 메모", New, Desktop.Icons.Plus);
			newBtn.Padding = new Thickness(18, 9);
			top.Add(newBtn, 1);

			// ── 왼쪽: 검색 + 정렬 + 작성자 + 목록 ──
			var (search, searchEntry) = SearchBox("메모 검색", t => { if (t == _search) return; Flush(); _search = t; RebuildList(); });
			_searchEntry = searchEntry;
			var (sortBox, _) = ComboBox(SortList, _sort, v => { Flush(); _sort = v; RebuildList(); }, 108);
			sortBox.Margin = new Thickness(8, 0, 0, 0);
			var searchRow = DK.Cols("*,Auto", 0, search, sortBox);
			searchRow.Margin = new Thickness(0, 0, 0, 10);
			var (authors, _) = OwnerRadio(new[] { "전체", Owners.Husband, Owners.Wife, Owners.Joint }, _author, a => { Flush(); _author = a; RebuildList(); });
			((View)authors).Margin = new Thickness(0, 0, 0, 12);
			_listEmpty.HorizontalTextAlignment = TextAlignment.Center;
			_listEmpty.HorizontalOptions = LayoutOptions.Center;
			_listEmpty.Margin = new Thickness(0, 30, 0, 0);
			var listArea = new Grid { Children = { new ScrollView { Content = _list }, _listEmpty } };
			_bulk.Header.Margin = new Thickness(2, 0, 6, 8);
			var left = Rows(("Auto", searchRow), ("Auto", authors), ("Auto", _bulk.Header), ("*", listArea));

			// ── 오른쪽: 편집 ──
			_editor.Content = BuildEditor();
			_noSel.Add(Icon(Desktop.Icons.Memo, Color.FromArgb("#C5CDDA"), 44));
			var noSelText = Empty("왼쪽에서 메모를 고르거나 [새 메모]를 눌러주세요.");
			noSelText.HorizontalTextAlignment = TextAlignment.Center;
			_noSel.Add(noSelText);
			var right = new Grid { Children = { _editor, _noSel } };

			var body = DK.Cols("360,18,*", 0, left, new ContentView(), right);
			return Rows(("Auto", top), ("*", body));
		}

		private View BuildEditor()
		{
			// 도구 모음: 색 · 작성자 | 체크리스트 · 복제 · 고정 · 삭제
			foreach (var p in Palette)
			{
				var dot = new Border { BackgroundColor = Color.FromArgb(p.Dot), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 }, Margin = 2 };
				var ring = new Border
				{
					WidthRequest = 24, HeightRequest = 24, StrokeShape = new RoundRectangle { CornerRadius = 12 }, StrokeThickness = 2, Stroke = Colors.Transparent,
					BackgroundColor = Colors.Transparent, Margin = new Thickness(0, 0, 6, 0), Content = dot,
				};
				ToolTipProperties.SetText(ring, p.Name);
				var name = p.Name;
				Desktop.Tap(ring, () => SetColor(name), null);
				HoverStroke(ring, () => Colors.Transparent, Color.FromArgb("#C5CCD8"));
				_colors.Add(ring);
			}
			var (owners, sel) = OwnerRadio(Owners.List, _eAuthor, a => { if (_eAuthor == a) return; _eAuthor = a; Touch(true); });
			_ownerSel = sel;
			var leftTools = new HorizontalStackLayout
			{
				VerticalOptions = LayoutOptions.Center,
				Children = { _colors, new BoxView { WidthRequest = 1, HeightRequest = 20, Color = Color.FromArgb("#D6DCE6"), Margin = new Thickness(8, 0, 14, 0), VerticalOptions = LayoutOptions.Center }, owners }
			};
			var check = IconButton(Ic.Check, Body2, MakeChecklist);
			ToolTipProperties.SetText(check, "체크리스트 (줄마다 체크 상자) — 이미 있으면 항목 하나 추가");
			var dup = IconButton(Ic.Copy, Body2, Duplicate);
			ToolTipProperties.SetText(dup, "복제");
			ToolTipProperties.SetText(_pinHolder, "맨 위에 고정");
			var del = IconButton(Ic.Trash, DK.Expense, Delete);
			ToolTipProperties.SetText(del, "삭제 (되돌리기 가능)");
			var rightTools = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { check, dup, _pinHolder, del } };
			var tools = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 10) };
			tools.Add(leftTools); tools.Add(rightTools, 1);

			// 체크리스트 상자
			var clear = DK.LinkButton("체크한 것 지우기", ClearChecked);
			clear.FontSize = 12;
			var checksHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(0, 0, 0, 4) };
			checksHead.Add(_checksText); checksHead.Add(clear, 1);
			_checksBox.Content = new VerticalStackLayout { Children = { checksHead, new ScrollView { Content = _checks, MaximumHeightRequest = 220 } } };

			_title.TextChanged += (_, e) => { if (_loading) return; _eTitle = e.NewTextValue ?? ""; Touch(); };
			_content.TextChanged += (_, e) => OnContentChanged(e.OldTextValue ?? "", e.NewTextValue ?? "");

			var grid = Rows(
				("Auto", tools),
				("Auto", _title),
				("Auto", new BoxView { HeightRequest = 1, Color = Colors.Black.WithAlpha(0.1f), Margin = new Thickness(0, 8, 0, 10) }),
				("Auto", _checksBox),
				("*", _content),
				("Auto", _footer));
			grid.Padding = new Thickness(24, 18, 24, 16);
			return grid;
		}

		// ── 데이터 ──
		private void FixIds()
		{
			bool changed = false;
			foreach (var m in _store.Data.Items.Where(m => string.IsNullOrEmpty(m.Id))) { m.Id = Guid.NewGuid().ToString("N"); changed = true; }
			if (changed) _store.Save("메모 형식 정리");
		}

		/// <summary>DPage가 부름 (처음 보일 때, 저장·되돌리기·동기화 뒤)</summary>
		public void Refresh()
		{
			if (_store.ReloadIfChanged())
			{
				FixIds();
				if (!_auto.Pending)
				{
					var id = _sel?.Id;
					_sel = _store.Data.Items.FirstOrDefault(m => m.Id == id);
					LoadEditor();
				}
			}
			RebuildList();
			if (_first)
			{
				_first = false;
				_sel = _order.FirstOrDefault();
				LoadEditor();
				RebuildList(keepOrder: true);
			}
		}

		public void Flush() => _auto.Flush();

		private void RebuildList(bool keepOrder = false)
		{
			List<MemoItem> cards;
			if (keepOrder)
				cards = _order.Where(m => _store.Data.Items.Contains(m)).ToList();
			else
			{
				IEnumerable<MemoItem> q = _store.Data.Items;
				if (_author != "전체") q = q.Where(m => m.Author == _author);
				if (!string.IsNullOrWhiteSpace(_search))
				{
					var s = _search.Trim();
					q = q.Where(m => m.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || m.Content.Contains(s, StringComparison.OrdinalIgnoreCase));
				}
				var ordered = q.OrderByDescending(m => m.Pinned);
				cards = (_sort switch
				{
					"내 순서" => ordered,   // 고정한 것 먼저, 나머지는 저장된 순서
					"만든 순" => ordered.ThenByDescending(m => m.CreatedAt),
					"제목순" => ordered.ThenBy(m => string.IsNullOrWhiteSpace(m.Title) ? "￿" : m.Title, StringComparer.CurrentCulture),
					"최근 수정순" => ordered.ThenByDescending(m => m.UpdatedAt),
					_ => ordered,
				}).ToList();
			}
			_order = cards;
			if (_sel != null && !cards.Contains(_sel)) { _auto.Flush(); _sel = null; UpdateVisibility(); }
			_count.Text = $"메모 {_store.Data.Items.Count}개 · 쓰는 대로 자동 저장돼요";
			_bulk.SetRows(cards);
			_list.Children.Clear();
			foreach (var m in cards) _list.Add(Card(m));
			_listEmpty.IsVisible = cards.Count == 0;
		}

		private View Card(MemoItem m)
		{
			var accent = Color.FromArgb(AccentOf(m.Color));
			var on = m == _sel;
			var title = new Label
			{
				Text = string.IsNullOrWhiteSpace(m.Title) ? "(제목 없음)" : m.Title, FontSize = 14, FontAttributes = FontAttributes.Bold,
				TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation,
			};
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(title);
			if (m.Pinned) { var pin = Icon(Ic.Pin, accent, 12); pin.Margin = new Thickness(6, 0, 0, 0); head.Add(pin, 1); }

			var preview = new Label { Text = Preview(m.Content), FontSize = 12, TextColor = Body2, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(0, 4, 0, 6) };

			var foot = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
			foot.Add(DK.OwnerBadge(m.Author));
			var checks = Check.Parse(m.Content);
			if (checks.Count > 0)
				foot.Add(new Border
				{
					BackgroundColor = Colors.White.WithAlpha(0.5f), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
					Padding = new Thickness(7, 1), Margin = new Thickness(6, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
					Content = new Label { Text = $"✔ {checks.Count(x => x.Done)}/{checks.Count}", FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = accent },
				}, 1);
			foot.Add(new Label { Text = DateText(m.UpdatedAt), FontSize = 11, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center }, 2);

			// 왼쪽 체크 칸은 탭 영역 밖 (체크만 바뀌고 메모는 안 열림)
			var main = new VerticalStackLayout { BackgroundColor = Colors.Transparent, Padding = new Thickness(4, 11, 14, 11), Children = { head, preview, foot } };
			Desktop.Tap(main, () => Select(m), null);
			var cb = _bulk.Box(m);
			cb.VerticalOptions = LayoutOptions.Start;
			cb.Margin = new Thickness(8, 8, 2, 0);
			var canDrag = _sort == "내 순서";   // 끌어서 순서 바꾸기는 '내 순서'일 때만
			var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
			if (canDrag)
			{
				var grip = Reorder.Handle(); grip.VerticalOptions = LayoutOptions.Start; grip.Margin = new Thickness(8, 13, 0, 0);
				row.Add(grip, 0);
			}
			row.Add(cb, 1); row.Add(main, 2);
			var b = new Border
			{
				BackgroundColor = Color.FromArgb(BgOf(m.Color)), StrokeShape = new RoundRectangle { CornerRadius = 12 }, StrokeThickness = 2,
				Stroke = on ? accent : Colors.Transparent, Padding = 0, Margin = new Thickness(0, 0, 0, 8),
				Content = row,
			};
			if (!on) HoverStroke(b, () => Colors.Transparent, Color.FromArgb("#D6DCE6"));
			if (canDrag) Reorder.Enable(b, m, (x, y) => MoveMemo((MemoItem)x, (MemoItem)y));
			return b;
		}

		/// <summary>끌어다 놓기: 저장된 목록에서 자리 옮기고 저장 (되돌리기·변경 기록·동기화)</summary>
		private void MoveMemo(MemoItem item, MemoItem target)
		{
			_auto.Flush();
			if (!ListOrder.Move(_store.Data.Items, item, target)) return;
			_store.Save(ListOrder.Label("메모"));
			if (_store.LastError != null) Toast.Show(_store.LastError);
			RebuildList();
		}

		private static string Preview(string content)
		{
			var s = string.Join(" ", content.Split('\n').Select(l => l.Trim()).Where(l => l != "")
				.Select(l => l.StartsWith("[ ]") ? "☐" + l[3..] : l.StartsWith("[x]") || l.StartsWith("[X]") ? "☑" + l[3..] : l));
			return s.Length > 0 ? (s.Length > 70 ? s[..70] + "…" : s) : "내용 없음";
		}

		private static string DateText(DateTime d) => d.Date == DateTime.Today ? d.ToString("오늘 HH:mm")
			: d.Year == DateTime.Today.Year ? d.ToString("M월 d일") : d.ToString("yyyy.M.d");

		private static string Display(MemoItem m) => string.IsNullOrWhiteSpace(m.Title) ? (m.Content.Length > 20 ? m.Content[..20] + "…" : m.Content) : m.Title;

		// ── 편집 ──
		private void Select(MemoItem m)
		{
			if (m == _sel) return;
			_auto.Flush();
			_sel = m;
			LoadEditor();
			RebuildList(keepOrder: true);
		}

		private void LoadEditor()
		{
			_loading = true;
			var m = _sel;
			_eTitle = m?.Title ?? ""; _eContent = m?.Content ?? ""; _eAuthor = m?.Author ?? Owners.Husband; _eColor = m?.Color ?? "노랑"; _ePinned = m?.Pinned ?? false;
			_savedText = m == null ? "" : $"{m.UpdatedAt:yyyy.MM.dd HH:mm} 저장됨";
			if (_title.Text != _eTitle) _title.Text = _eTitle;
			if (_content.Text != _eContent) _content.Text = _eContent;
			_ownerSel(_eAuthor);
			_loading = false;
			UpdateEditorLook();
			UpdateChecks();
			UpdateVisibility();
		}

		private void UpdateVisibility()
		{
			_editor.IsVisible = _sel != null;
			_noSel.IsVisible = _sel == null;
		}

		private void UpdateEditorLook()
		{
			_editor.BackgroundColor = Color.FromArgb(BgOf(_eColor));
			_pinHolder.Content = IconButton(Ic.Pin, Color.FromArgb(_ePinned ? "#3D63DD" : "#9CA3AF"), () => { _ePinned = !_ePinned; UpdateEditorLook(); Touch(true); });
		}

		private void UpdateChecks()
		{
			var checks = Check.Parse(_eContent);
			_checksBox.IsVisible = checks.Count > 0;
			_checksText.Text = checks.Count > 0 ? $"체크리스트 {checks.Count(c => c.Done)}/{checks.Count}" : "";
			_checks.Children.Clear();
			foreach (var c in checks)
			{
				var box = new Border
				{
					WidthRequest = 16, HeightRequest = 16, StrokeShape = new RoundRectangle { CornerRadius = 3 }, StrokeThickness = 1.2,
					Stroke = c.Done ? DK.Primary : Color.FromArgb("#9CA3AF"), BackgroundColor = c.Done ? DK.Primary : Colors.White,
					VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 2, 8, 0),
					Content = c.Done ? Icon(Ic.Check, Colors.White, 10) : null,
				};
				var text = new Label
				{
					Text = c.Text, FontSize = 13.5, TextColor = c.Done ? Color.FromArgb("#9CA3AF") : DK.Text, LineBreakMode = LineBreakMode.WordWrap,
					TextDecorations = c.Done ? TextDecorations.Strikethrough : TextDecorations.None,
				};
				var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, Margin = new Thickness(0, 3), BackgroundColor = Colors.Transparent };
				row.Add(box); row.Add(text, 1);
				var cc = c;
				Desktop.Tap(row, () => ToggleCheck(cc), null);
				_checks.Add(row);
			}
			UpdateFooter();
		}

		private void UpdateFooter()
		{
			var count = _eContent.Length == 0 ? "" : $"{_eContent.Replace("\r", "").Replace("\n", "").Length:N0}자";
			_footer.Text = (count + "   " + _savedText).Trim();
		}

		/// <summary>체크 줄에서 Enter → 다음 줄도 "[ ] " 로 시작 (빈 체크 줄에서 Enter면 체크 표시만 지움). PC ContentBox_PreviewKeyDown</summary>
		private void OnContentChanged(string oldT, string newT)
		{
			if (_loading || _fixing) return;
			if (newT.Length == oldT.Length + 1)
			{
				int i = 0;
				while (i < oldT.Length && oldT[i] == newT[i]) i++;
				if (newT[i] == '\n')
				{
					var lineStart = i == 0 ? 0 : newT.LastIndexOf('\n', i - 1) + 1;
					var line = newT[lineStart..i];
					if (Check.IsCheckLine(line))
					{
						int caret;
						if (line.Trim().Length <= 3) { newT = newT.Remove(lineStart, i + 1 - lineStart); caret = lineStart; }
						else { newT = newT.Insert(i + 1, "[ ] "); caret = i + 5; }
						_fixing = true;
						_content.Text = newT;
						_content.CursorPosition = Math.Min(caret, newT.Length);
						_fixing = false;
					}
				}
			}
			_eContent = newT;
			UpdateChecks();
			Touch();
		}

		private void SetContent(string t)
		{
			_loading = true;
			_content.Text = t;
			_loading = false;
			_eContent = t;
			UpdateChecks();
		}

		private void Touch(bool immediate = false)
		{
			if (_loading || _sel == null) return;
			_savedText = "입력 중...";
			UpdateFooter();
			_auto.Stop();
			if (immediate) SaveCurrent(); else _auto.Start();
		}

		private void SaveCurrent()
		{
			var m = _sel;
			if (m == null) return;
			if (m.Title == _eTitle && m.Content == _eContent && m.Author == _eAuthor && m.Color == _eColor && m.Pinned == _ePinned)
			{ _savedText = $"{m.UpdatedAt:HH:mm} 저장됨"; UpdateFooter(); return; }
			bool reorder = m.Pinned != _ePinned;
			m.Title = _eTitle; m.Content = _eContent; m.Author = _eAuthor; m.Color = _eColor; m.Pinned = _ePinned;
			m.UpdatedAt = DateTime.Now;
			_store.Save($"메모 수정: {Display(m)}");
			if (_store.LastError != null) Toast.Show(_store.LastError);
			_savedText = $"{m.UpdatedAt:HH:mm} 자동 저장됨";
			UpdateFooter();
			RebuildList(keepOrder: !reorder);
		}

		private void SetColor(string c)
		{
			if (_sel == null || _eColor == c) return;
			_eColor = c;
			UpdateEditorLook();
			Touch(true);
		}

		private void New()
		{
			_auto.Flush();
			var m = new MemoItem
			{
				Id = Guid.NewGuid().ToString("N"),
				Author = _author == "전체" ? AppState.Me : _author,
				Color = "노랑",
			};
			_store.Data.Items.Insert(0, m);   // 새 메모는 맨 위 ('내 순서')
			_store.Save("메모 추가");
			_search = "";
			if (_searchEntry != null) _searchEntry.Text = "";
			RebuildList();
			_sel = m;
			LoadEditor();
			RebuildList(keepOrder: true);
			_title.Focus();
		}

		private void Delete()
		{
			var m = _sel;
			if (m == null) return;
			_auto.Stop();
			var idx = _store.Data.Items.IndexOf(m);
			_store.Data.Items.Remove(m);
			_store.Save($"메모 삭제: {Display(m)}");
			_sel = null;
			RebuildList();
			_sel = _order.FirstOrDefault();
			LoadEditor();
			RebuildList(keepOrder: true);
			ToastUndo($"메모를 지웠어요: {Display(m)}", () =>
			{
				_store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), m);
				_store.Save($"메모 복구: {Display(m)}");
				RebuildList();
				_auto.Flush();
				_sel = m;
				LoadEditor();
				RebuildList(keepOrder: true);
			});
		}

		/// <summary>체크한 메모 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
		private void DeleteMany(List<MemoItem> del)
		{
			if (_sel != null && del.Contains(_sel)) _auto.Stop(); else _auto.Flush();
			var removed = del.Select(m => (Idx: _store.Data.Items.IndexOf(m), Item: m)).Where(x => x.Idx >= 0).OrderBy(x => x.Idx).ToList();
			foreach (var m in del) _store.Data.Items.Remove(m);
			_store.Save($"메모 삭제: {removed.Count}개");
			if (_store.LastError != null) Toast.Show(_store.LastError);
			if (_sel != null && del.Contains(_sel)) _sel = null;
			RebuildList();
			if (_sel == null)
			{
				_sel = _order.FirstOrDefault();
				LoadEditor();
				RebuildList(keepOrder: true);
			}
			ToastUndo($"메모 {removed.Count}개를 지웠어요", () =>
			{
				foreach (var (idx, m) in removed) _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), m);
				_store.Save($"메모 복구: {removed.Count}개");
				RebuildList();
			});
		}

		private static string[] Lines(string s) => s.Replace("\r\n", "\n").Split('\n');

		private void ToggleCheck(Check c)
		{
			var lines = Lines(_eContent);
			if (c.LineIndex >= lines.Length) return;
			var t = lines[c.LineIndex].TrimStart();
			if (t.Length < 3) return;
			var indent = lines[c.LineIndex][..(lines[c.LineIndex].Length - t.Length)];
			lines[c.LineIndex] = indent + (c.Done ? "[ ] " : "[x] ") + t[3..].TrimStart();
			SetContent(string.Join("\n", lines));
			Touch(true);
		}

		private void MakeChecklist()
		{
			if (_sel == null) return;
			var has = Check.Parse(_eContent).Count > 0;
			if (!has && _eContent.Trim() != "")
				SetContent(string.Join("\n", Lines(_eContent).Select(l => l.Trim() == "" ? l : "[ ] " + l.Trim())));
			else
				SetContent((_eContent.TrimEnd() == "" ? "" : _eContent.TrimEnd() + "\n") + "[ ] ");
			Touch(true);
			_content.Focus();
			_content.CursorPosition = _eContent.Length;
		}

		private void ClearChecked()
		{
			var lines = Lines(_eContent);
			var keep = lines.Where(l => !Check.IsDoneLine(l)).ToList();
			if (keep.Count == lines.Length) return;
			SetContent(string.Join("\n", keep));
			Touch(true);
			Toast.Show($"체크한 항목 {lines.Length - keep.Count}개를 지웠어요");
		}

		private void Duplicate()
		{
			_auto.Flush();
			var src = _sel;
			if (src == null) return;
			var m = new MemoItem
			{
				Id = Guid.NewGuid().ToString("N"), Title = src.Title == "" ? "" : src.Title + " (복사본)", Content = src.Content,
				Author = src.Author, Color = src.Color,
			};
			_store.Data.Items.Insert(Math.Max(0, _store.Data.Items.IndexOf(src) + 1), m);   // 복제본은 원본 바로 아래
			_store.Save($"메모 복제: {Display(src)}");
			_search = "";
			if (_searchEntry != null) _searchEntry.Text = "";
			RebuildList();
			_sel = m;
			LoadEditor();
			RebuildList(keepOrder: true);
			Toast.Show("메모를 복제했어요");
		}
	}
}
