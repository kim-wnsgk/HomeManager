using HomeManager.Mobile.Services;
using HomeManager.Wedding;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Pages.Desk.LifeKit;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 결혼 준비 분류 편집 창 = PC HomeManager.Shell/Views/WeddingCategoryDialog.cs (지금 장부만).
/// 순서(▲▼)·이름 바꾸기·지우기·추가·기본으로, 결혼 장부는 '수입' 체크. 바뀔 때마다 바로 저장 → onChanged로 화면 새로
/// </summary>
public static class WeddingCategoryDesk
{
	/// <summary>창을 띄우고 닫힐 때까지 기다림</summary>
	public static async Task ShowAsync(string book, Action onChanged)
	{
		var page = new WeddingCategoryDeskPage(book, onChanged);
		try { await Shell.Current.Navigation.PushModalAsync(page, false); }
		catch { return; }
		await page.Closed.Task;
	}
}

internal class WeddingCategoryDeskPage : ContentPage
{
	private const double DialogWidth = 520;   // PC 창 폭과 같음

	private readonly string _book;
	private readonly Action _changed;
	private readonly bool _isWedding;
	private readonly VerticalStackLayout _list = new();
	private readonly Label _msg = new() { FontSize = 12, TextColor = DK.Expense, Margin = new Thickness(2, 6, 0, 0), IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
	private readonly Entry _add;
	private string? _renaming;   // 이름 바꾸는 중인 분류
	private bool _closing;
	public readonly TaskCompletionSource Closed = new();

	private static WeddingData D => WeddingVM.Store.Data;

	public WeddingCategoryDeskPage(string book, Action onChanged)
	{
		_book = book; _changed = onChanged;
		_isWedding = book == WeddingBooks.Wedding;
		var title = $"{WeddingBooks.Title(book)} 분류 편집";
		Title = title;
		BackgroundColor = Color.FromArgb("#66000000");
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);

		// ── 머리 ──
		var head = DK.Stack(4,
			L(title, 18, DK.Text, true),
			DK.SubText("▲▼로 순서, 이름을 바꾸면 그 분류 항목도 같이 바뀌어요. 지우면 항목은 '기타'로 옮겨져요." + (_isWedding ? " '수입'은 받은 돈(축의금 등)이에요." : "")));
		head.Margin = new Thickness(0, 0, 0, 12);

		// ── 목록 (흰 칸) ──
		var listCard = new Border
		{
			BackgroundColor = Colors.White, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(12, 8, 8, 4), Content = new ScrollView { Content = _list, MaximumHeightRequest = 440 },
		};

		// ── 추가 ──
		(var addBox, _add) = TextBox("", "새 분류 이름");
		_add.Completed += (_, _) => AddCat();
		var addBtn = DK.PrimaryButton("추가", AddCat);
		addBtn.Padding = new Thickness(16, 6);
		var addRow = DK.Cols("*,8,Auto", 0, addBox, new ContentView(), addBtn);
		addRow.Margin = new Thickness(0, 10, 0, 0);

		// ── 아래: 기본으로 되돌리기 | 닫기 ──
		var reset = DK.LinkButton("기본으로 되돌리기", async () =>
		{
			if (!await DisplayAlert("기본으로 되돌리기", "분류 목록을 처음 기본 목록으로 되돌릴까요?\n(항목의 분류는 그대로예요)", "되돌리기", "취소")) return;
			_renaming = null;
			WeddingCategories.Reset(D, _book); Error(null); Save("기본으로");
		});
		reset.FontSize = 12; reset.VerticalOptions = LayoutOptions.Center;
		var close = DK.SecondaryButton("닫기", Close);
		close.Padding = new Thickness(18, 7);
		var foot = DK.Cols("*,Auto", 0, reset, close);
		foot.Margin = new Thickness(0, 14, 0, 0);

		var body = DK.Stack(0, head, listCard, addRow, _msg, foot);

		// ── 창 (EntryDesk와 같은 모양: 제목줄 + 회색 바탕) ──
		var closeX = new Label { Text = "✕", FontSize = 13, TextColor = DK.Sub, Padding = new Thickness(10, 4), VerticalOptions = LayoutOptions.Center };
		Desktop.Tap(closeX, Close, DK.Hover);
		var titleBar = DK.Cols("*,Auto", 0, DK.T(title, 12.5, false, DK.Text), closeX);
		titleBar.Padding = new Thickness(14, 6, 6, 6);
		titleBar.BackgroundColor = Colors.White;
		var frame = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
		frame.Add(titleBar, 0, 0);
		frame.Add(new BoxView { HeightRequest = 1, Color = DK.Line }, 0, 1);
		frame.Add(new ScrollView { Content = new ContentView { Padding = new Thickness(22, 18), Content = body } }, 0, 2);
		var dialog = new Border
		{
			WidthRequest = DialogWidth, BackgroundColor = DK.Bg, Stroke = Color.FromArgb("#C9CED8"), StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 10 }, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
			Content = frame,
			Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.25f, Radius = 30, Offset = new Point(0, 8) },
		};
		SizeChanged += (_, _) => { if (Height > 0) dialog.MaximumHeightRequest = Height - 40; };
		Content = new Grid { Children = { dialog } };
		Draw();
	}

	private void Error(string? e) { _msg.Text = e ?? ""; _msg.IsVisible = !string.IsNullOrEmpty(e); }

	private void Save(string what)
	{
		WeddingVM.Store.Save($"{_book} 분류: {what}");
		if (WeddingVM.Store.LastError != null) Error(WeddingVM.Store.LastError);
		_changed();
		Draw();
	}

	/// <summary>작은 글자 버튼 (PC IconButton 모양): 바탕 없음, 마우스 올리면 연한 회색</summary>
	private static View Btn(string text, Color color, Action act, bool enabled = true)
	{
		var b = new Border
		{
			BackgroundColor = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(6, 3), Margin = new Thickness(2, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = text, FontSize = 12, TextColor = color, Opacity = enabled ? 1 : 0.3 },
		};
		if (enabled) Desktop.Tap(b, act, IconHover);
		return b;
	}

	private void Draw()
	{
		_list.Children.Clear();
		var cats = WeddingCategories.List(D, _book);
		for (int i = 0; i < cats.Length; i++)
		{
			var c = cats[i];
			var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, MinimumHeightRequest = 32, Margin = new Thickness(0, 0, 0, 4) };
			var btns = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center };

			if (_renaming == c)
			{
				// 이름 바꾸기: 칸 + 저장/취소
				var (box, entry) = TextBox(c);
				void Apply()
				{
					var nw = (entry.Text ?? "").Trim();
					if (nw == c) { CancelRename(); return; }
					var err = WeddingCategories.Rename(D, _book, c, entry.Text ?? "");
					Error(err);
					if (err != null) return;
					_renaming = null;
					Save($"이름 '{c}' → '{nw}'");
				}
				entry.Completed += (_, _) => Apply();
				g.Add(box, 0);
				var ok = SmallButton("저장", Apply); ok.Margin = new Thickness(6, 0, 0, 0);
				var cancel = SmallButton("취소", CancelRename); cancel.Margin = new Thickness(4, 0, 0, 0);
				btns.Add(ok); btns.Add(cancel);
				g.Add(btns, 1);
				_list.Add(g);
				Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), () => { entry.Focus(); entry.CursorPosition = 0; entry.SelectionLength = entry.Text?.Length ?? 0; });
				continue;
			}

			var n = WeddingCategories.UseCount(D, _book, c);
			var name = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { L(c, 13.5, DK.Text), L($"{n}개", 11.5, DK.Sub) } };
			g.Add(name, 0);

			if (_isWedding)
			{
				var cat = c;
				var (incRow, _) = CheckRow("수입", WeddingCategories.IsIncome(D, _book, c), on =>
					// 그리는 중에 줄을 다시 만들지 않게 한 박자 뒤에
					Dispatcher.Dispatch(() =>
					{
						WeddingCategories.SetIncome(D, _book, cat, on);
						Save($"'{cat}' {(on ? "수입으로" : "지출로")}");
					}));
				incRow.Margin = new Thickness(0, 0, 8, 0);
				ToolTipProperties.SetText(incRow, "받은 돈 (축의금·부모님 지원처럼)");
				btns.Add(incRow);
			}
			btns.Add(Btn("▲", DK.Sub, () => { WeddingCategories.Move(D, _book, c, -1); Save("순서"); }, i > 0));
			btns.Add(Btn("▼", DK.Sub, () => { WeddingCategories.Move(D, _book, c, 1); Save("순서"); }, i < cats.Length - 1));
			btns.Add(Btn("이름 바꾸기", DK.Primary, () => { _renaming = c; Error(null); Draw(); }));
			btns.Add(Btn("지우기", DK.Expense, () => _ = RemoveAsync(c), cats.Length > 1));
			g.Add(btns, 1);
			_list.Add(g);
		}
	}

	private void CancelRename() { _renaming = null; Error(null); Draw(); }

	private async Task RemoveAsync(string c)
	{
		var used = WeddingCategories.UseCount(D, _book, c);
		var text = used > 0
			? $"'{c}' 분류의 항목 {used}개는 '{WeddingCategories.MoveTarget(D, _book, c)}'(으)로 옮겨져요. 지울까요?"
			: $"'{c}' 분류를 지울까요?";
		if (!await DisplayAlert("분류 지우기", text, "지우기", "취소")) return;
		var err = WeddingCategories.Remove(D, _book, c);
		Error(err);
		if (err == null) Save($"지움 '{c}'");
	}

	private void AddCat()
	{
		var err = WeddingCategories.Add(D, _book, _add.Text ?? "");
		Error(err);
		if (err != null) return;
		var n = _add.Text!.Trim();
		_add.Text = "";
		Save($"추가 '{n}'");
		_add.Focus();
	}

	private async void Close()
	{
		if (_closing) return;
		_closing = true;
		try { if (Navigation.ModalStack.Contains(this)) await Navigation.PopModalAsync(false); } catch { }
		Closed.TrySetResult();
	}

	protected override bool OnBackButtonPressed() { Close(); return true; }
}
