using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 메모·일기·쇼핑·일정 맥 화면이 같이 쓰는 작은 부품 (PC LedgerTemplates.xaml의 OwnerRadio·IconButton·RowButton·EmptyText 등).
/// 공통 모양은 DK(DesktopKit)를 쓰고, 여기는 DK에 없는 것만.
/// </summary>
public static class LifeKit
{
	// ── 아이콘 (PC Segoe 글리프 대신 선 그림) ──
	public static class Ic
	{
		public const string Search = "M10 3 A7 7 0 1 1 10 17 A7 7 0 1 1 10 3 Z M15 15 L21 21";
		public const string Left = "M15 5 L8 12 L15 19";
		public const string Right = "M9 5 L16 12 L9 19";
		public const string Check = "M5 12 L10 17 L19 7";
		public const string Copy = "M8 8 H20 V20 H8 Z M4 16 V4 H16";
		public const string Pin = "M9 3 H15 M10 3 V9 L7 13 H17 L14 9 V3 M12 13 V21";
		public const string Trash = "M4 7 H20 M9 7 V4 H15 V7 M6 7 L7 20 H17 L18 7 M10 11 V16 M14 11 V16";
		public const string Close = "M6 6 L18 18 M18 6 L6 18";
		public const string Pencil = "M4 20 L8 19 L20 7 L17 4 L5 16 Z M15 6 L18 9";
		public const string Heart = "M12 20 L4 12 A4.5 4.5 0 0 1 12 6 A4.5 4.5 0 0 1 20 12 Z";
	}

	public static readonly Color EmptyColor = Color.FromArgb("#A0A8B3");
	public static readonly Color Placeholder = Color.FromArgb("#B8BEC8");
	public static readonly Color Body2 = Color.FromArgb("#4B5563");
	public static readonly Color IconHover = Color.FromArgb("#EEF1F5");
	public static readonly Color RowHover = Color.FromArgb("#F1F4F8");

	public static Microsoft.Maui.Controls.Shapes.Path Icon(string path, Color color, double size = 15) => Desktop.Icon(path, color, size);

	/// <summary>PC EmptyText: 13, #A0A8B3</summary>
	public static Label Empty(string text) => new()
	{
		Text = text, FontSize = 13, TextColor = EmptyColor, Margin = new Thickness(4, 10), LineBreakMode = LineBreakMode.WordWrap,
	};

	public static Label L(string text, double size = 13, Color? color = null, bool bold = false) => new()
	{
		Text = text, FontSize = size, TextColor = color ?? DK.Text, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
		VerticalOptions = LayoutOptions.Center,
	};

	/// <summary>PC IconButton: 바탕 없음, 둥글기 6, 마우스 올리면 #EEF1F5</summary>
	public static Border IconButton(string icon, Color color, Action onTap, double size = 15)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(8, 6), Content = Icon(icon, color, size), VerticalOptions = LayoutOptions.Center,
		};
		Desktop.Tap(b, onTap, IconHover);
		return b;
	}

	/// <summary>PC SmallButton: SecondaryButton 모양, 안쪽 8,3, 글자 12</summary>
	public static Border SmallButton(string text, Action onTap)
	{
		var b = new Border
		{
			BackgroundColor = Colors.White, Stroke = DK.ButtonLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(9, 4), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
			Content = new Label { Text = text, FontSize = 12, TextColor = DK.Text },
		};
		Desktop.Tap(b, onTap, DK.Bg);
		return b;
	}

	/// <summary>PC RowButton: 바탕 없음, 둥글기 6, 안쪽 8,7, 마우스 올리면 #F1F4F8</summary>
	public static Border RowButton(View content, Action onTap)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(8, 7), Content = content,
		};
		Desktop.Tap(b, onTap, RowHover);
		return b;
	}

	/// <summary>테두리 색이 바뀌는 마우스 올림</summary>
	public static void HoverStroke(Border b, Func<Color> normal, Color hover)
	{
		var p = new PointerGestureRecognizer();
		p.PointerEntered += (_, _) => b.Stroke = hover;
		p.PointerExited += (_, _) => b.Stroke = normal();
		b.GestureRecognizers.Add(p);
	}

	public static View Dot(Color c, double size = 8) => new Ellipse { Fill = c, WidthRequest = size, HeightRequest = size, VerticalOptions = LayoutOptions.Center };

	/// <summary>
	/// PC OwnerRadio: 흰 바탕 테두리 1.5 #D7DCE4, 둥글기 16, 앞에 사람 색 점. 선택되면 사람 색 바탕 + 흰 글씨
	/// </summary>
	public static (View View, Action<string> Select) OwnerRadio(IEnumerable<string> owners, string selected, Action<string> onPick)
	{
		var row = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
		var list = owners.ToList();
		void draw(string sel)
		{
			row.Children.Clear();
			foreach (var o in list)
			{
				var on = o == sel;
				var color = AppState.OwnerColor(o);
				var b = new Border
				{
					BackgroundColor = on ? color : Colors.White, Stroke = on ? color : DK.FieldLine, StrokeThickness = 1.5,
					StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = new Thickness(12, 5),
					Content = new HorizontalStackLayout
					{
						Spacing = 6,
						Children =
						{
							Dot(on ? Colors.White : color),
							new Label { Text = o, FontSize = 13, TextColor = on ? Colors.White : DK.Text, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center },
						}
					}
				};
				var v = o;
				Desktop.Tap(b, () => { draw(v); onPick(v); }, null);
				if (!on) HoverStroke(b, () => DK.FieldLine, color);
				row.Add(b);
			}
		}
		draw(selected);
		return (row, draw);
	}

	/// <summary>검색칸 (돋보기 + 흐린 안내글). 입력이 멈추면 onChanged</summary>
	public static (View View, Entry Entry) SearchBox(string placeholder, Action<string> onChanged, int delayMs = 200, double width = -1)
	{
		var e = new BareEntry { FontSize = 13, Placeholder = placeholder, PlaceholderColor = Color.FromArgb("#9CA3AF"), TextColor = DK.Text, VerticalOptions = LayoutOptions.Center };
		var deb = new Debounce(delayMs, () => onChanged(e.Text ?? ""));
		e.TextChanged += (_, _) => deb.Start();
		var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 8 };
		row.Add(Icon(Ic.Search, Color.FromArgb("#9CA3AF"), 13));
		row.Add(e, 1);
		var box = DK.Input(row);
		e.Focused += (_, _) => box.Stroke = DK.Primary;
		e.Unfocused += (_, _) => box.Stroke = DK.FieldLine;
		if (width > 0) box.WidthRequest = width;
		box.VerticalOptions = LayoutOptions.Center;
		return (box, e);
	}

	/// <summary>입력칸 (PC InputBox)</summary>
	public static (Border Box, Entry Entry) TextBox(string text = "", string placeholder = "", Keyboard? kb = null, TextAlignment align = TextAlignment.Start)
	{
		var e = new BareEntry { FontSize = 13, Text = text, Placeholder = placeholder, TextColor = DK.Text, Keyboard = kb ?? Keyboard.Default, HorizontalTextAlignment = align, VerticalOptions = LayoutOptions.Center };
		return (DK.Input(e), e);
	}

	/// <summary>콤보박스 (PC ComboBox → Picker)</summary>
	public static (Border Box, Picker Picker) ComboBox(IList<string> items, string selected, Action<string> onPick, double width = -1)
	{
		var p = new BarePicker { FontSize = 13, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center, ItemsSource = items.ToList() };
		p.SelectedItem = items.Contains(selected) ? selected : null;
		p.SelectedIndexChanged += (_, _) => { if (p.SelectedItem is string s) onPick(s); };
		var box = DK.Input(p);
		if (width > 0) box.WidthRequest = width;
		return (box, p);
	}

	/// <summary>체크 상자 + 글자</summary>
	public static (View View, CheckBox Box) CheckRow(string text, bool value, Action<bool> onChanged)
	{
		var cb = new CheckBox { IsChecked = value, Color = DK.Primary, VerticalOptions = LayoutOptions.Center };
		cb.CheckedChanged += (_, e) => onChanged(e.Value);
		var lbl = L(text, 13);
		Desktop.Tap(lbl, () => cb.IsChecked = !cb.IsChecked, null);
		return (new HorizontalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { cb, lbl } }, cb);
	}

	/// <summary>달력 칸처럼 줄·칸을 같은 크기로 나눈 Grid (PC UniformGrid)</summary>
	public static Grid Uniform(int cols, int rows, double rowHeight = -1)
	{
		var g = new Grid();
		for (int i = 0; i < cols; i++) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
		for (int i = 0; i < rows; i++) g.RowDefinitions.Add(new RowDefinition(rowHeight > 0 ? new GridLength(rowHeight) : GridLength.Star));
		return g;
	}

	/// <summary>요일 머리줄 (일 빨강, 토 파랑)</summary>
	public static Grid WeekHeader(double size, bool bold)
	{
		var g = Uniform(7, 1);
		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		for (int i = 0; i < 7; i++)
			g.Add(new Label
			{
				Text = names[i], FontSize = size, HorizontalTextAlignment = TextAlignment.Center, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
				TextColor = i == 0 ? DK.Expense : i == 6 ? DK.Primary : DK.Sub,
			}, i, 0);
		return g;
	}

	public static Grid Rows(params (string Height, View View)[] rows)
	{
		var g = new Grid();
		for (int i = 0; i < rows.Length; i++)
		{
			g.RowDefinitions.Add(new RowDefinition(DK.ParseLen(rows[i].Height)));
			g.Add(rows[i].View, 0, i);
		}
		return g;
	}

	/// <summary>입력이 멈추고 잠시 뒤 한 번 실행 (PC DispatcherTimer 자동 저장)</summary>
	public sealed class Debounce
	{
		private readonly IDispatcherTimer _t;
		private readonly Action _a;
		public Debounce(int ms, Action a)
		{
			_a = a;
			var d = Dispatcher.GetForCurrentThread() ?? Application.Current!.Dispatcher;
			_t = d.CreateTimer();
			_t.Interval = TimeSpan.FromMilliseconds(ms);
			_t.IsRepeating = false;
			_t.Tick += (_, _) => { _t.Stop(); _a(); };
		}
		public bool Pending => _t.IsRunning;
		public void Start() { _t.Stop(); _t.Start(); }
		public void Stop() => _t.Stop();
		public void Flush() { if (_t.IsRunning) { _t.Stop(); _a(); } }
	}

	/// <summary>화면을 떠날 때·동기화 전에 입력 중인 내용을 저장하는 DPage</summary>
	public sealed class FlushPage : DK.DPage
	{
		private readonly Action _flush;
		public FlushPage(string title, Action refresh, Action flush) : base(title, refresh) => _flush = flush;
		protected override void OnAppearing() { base.OnAppearing(); SyncCenter.BeforeSync += OnBeforeSync; }
		protected override void OnDisappearing() { SyncCenter.BeforeSync -= OnBeforeSync; _flush(); base.OnDisappearing(); }
		private void OnBeforeSync()
		{
			if (MainThread.IsMainThread) _flush(); else MainThread.BeginInvokeOnMainThread(_flush);
		}
	}

	/// <summary>되돌리기 버튼이 있는 알림 (PC ShowToast(msg, undo))</summary>
	public static void ToastUndo(string message, Action undo) =>
		Toast.Show(message, "되돌리기", () => MainThread.BeginInvokeOnMainThread(undo));

	/// <summary>
	/// 체크해서 여러 개 한꺼번에 삭제 (PC 목록의 체크 칸 + "전체 선택" + "선택 삭제 (N)").
	/// 체크 상태는 화면에만 두고 저장 데이터에는 안 넣음. key로 기억해서 목록을 다시 그려도 유지.
	/// 쓰는 법: 목록 그리기 전에 SetRows(보이는 줄들), 줄마다 Box(item)을 왼쪽에, Header는 목록 위에.
	/// </summary>
	public sealed class BulkSelect<T>
	{
		private readonly Func<T, string> _key;
		private readonly Action<List<T>> _delete;
		private readonly Func<List<T>, string>? _confirm;
		private readonly HashSet<string> _checked = new();
		private readonly Dictionary<string, CheckBox> _boxes = new();
		private List<T> _rows = new();
		private bool _sync;
		private readonly CheckBox _all;
		private readonly Border _delBtn;
		private readonly Label _delLabel;
		public View Header { get; }

		public BulkSelect(Func<T, string> key, Action<List<T>> delete, Func<List<T>, string>? confirm = null)
		{
			_key = key; _delete = delete; _confirm = confirm;
			var (allRow, all) = CheckRow("전체 선택", false, v => { if (!_sync) SetAll(v); });
			_all = all;
			((View)allRow).HorizontalOptions = LayoutOptions.Start;
			_delBtn = DK.DangerButton("선택 삭제 (0)", () => _ = DeleteAsync());
			_delBtn.Padding = new Thickness(12, 5);
			_delBtn.VerticalOptions = LayoutOptions.Center;
			_delLabel = ((Layout)_delBtn.Content).Children.OfType<Label>().First();
			_delLabel.FontSize = 12;
			_delBtn.IsVisible = false;
			var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, MinimumHeightRequest = 30 };
			g.Add(allRow); g.Add(_delBtn, 1);
			Header = g;
			Header.IsVisible = false;
		}

		/// <summary>목록을 다시 그리기 전에: 지금 보이는(필터된) 줄. 안 보이게 된 줄의 체크는 지움</summary>
		public void SetRows(IEnumerable<T> rows)
		{
			_rows = rows.ToList();
			_checked.IntersectWith(_rows.Select(_key));
			_boxes.Clear();
			Header.IsVisible = _rows.Count > 0;
			Update();
		}

		/// <summary>한 줄의 체크 칸 (누르면 체크만 바뀌고 항목은 안 열림 → 줄의 탭 영역 밖에 둘 것)</summary>
		public CheckBox Box(T item)
		{
			var k = _key(item);
			var cb = new CheckBox
			{
				IsChecked = _checked.Contains(k), Color = DK.Primary, VerticalOptions = LayoutOptions.Center,
				MinimumHeightRequest = 0, MinimumWidthRequest = 0, HeightRequest = 26, WidthRequest = 26, Margin = new Thickness(0, 0, 6, 0),
			};
			ToolTipProperties.SetText(cb, "선택");
			cb.CheckedChanged += (_, e) =>
			{
				if (_sync) return;
				if (e.Value) _checked.Add(k); else _checked.Remove(k);
				Update();
			};
			_boxes[k] = cb;
			return cb;
		}

		public int Count => _rows.Count(r => _checked.Contains(_key(r)));

		private void SetAll(bool on)
		{
			if (on) foreach (var r in _rows) _checked.Add(_key(r)); else _checked.Clear();
			_sync = true;
			foreach (var (k, cb) in _boxes) cb.IsChecked = _checked.Contains(k);
			_sync = false;
			Update();
		}

		private void Update()
		{
			var n = Count;
			_delBtn.IsVisible = n > 0;
			_delLabel.Text = $"선택 삭제 ({n})";
			_sync = true;
			_all.IsChecked = _rows.Count > 0 && n == _rows.Count;
			_sync = false;
		}

		private async Task DeleteAsync()
		{
			var list = _rows.Where(r => _checked.Contains(_key(r))).ToList();
			if (list.Count == 0) return;
			var msg = _confirm?.Invoke(list) ?? $"{list.Count}개를 삭제할까요?";
			if (!await Shell.Current.DisplayAlert("삭제 확인", msg, "삭제", "취소")) return;
			_checked.Clear();
			_delete(list);
			Update();
		}
	}
}

/// <summary>테두리 없는 글자칸 (PC TextBox BorderThickness=0). 테두리는 DK.Input이 그림</summary>
public class BareEntry : Entry
{
	static BareEntry()
	{
#if MACCATALYST || IOS
		Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("HmBareEntry", (h, v) =>
		{
			if (v is BareEntry) { h.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None; h.PlatformView.BackgroundColor = UIKit.UIColor.Clear; }
		});
#endif
	}
}

public class BareEditor : Editor
{
	static BareEditor()
	{
#if MACCATALYST || IOS
		Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("HmBareEditor", (h, v) =>
		{
			if (v is BareEditor) h.PlatformView.BackgroundColor = UIKit.UIColor.Clear;
		});
#endif
	}
}

public class BarePicker : Picker
{
	static BarePicker()
	{
#if MACCATALYST || IOS
		Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("HmBarePicker", (h, v) =>
		{
			if (v is BarePicker) { h.PlatformView.BorderStyle = UIKit.UITextBorderStyle.None; h.PlatformView.BackgroundColor = UIKit.UIColor.Clear; }
		});
#endif
	}
}
