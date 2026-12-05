using HomeManager.Core.Services;
using HomeManager.Mobile.Services;
using HomeManager.Shopping.ViewModels;
using Microsoft.Maui.Controls.Shapes;
using ShoppingData = HomeManager.Shopping.ViewModels.ShoppingData;

namespace HomeManager.Mobile.Pages;

/// <summary>
/// 쇼핑 분류 편집 (폰·맥, PC ShopCategoryDialog와 같음): 추가·이름 바꾸기·순서(↑↓)·지우기(물건은 '기타'로).
/// 바뀔 때마다 바로 저장. 맥: 가운데 작은 창 / 폰: 전체 화면
/// </summary>
public class ShopCategoryPage : ContentPage
{
	private static readonly Color Text = Color.FromArgb("#1F2937");
	private static readonly Color Sub = Color.FromArgb("#6B7280");
	private static readonly Color Primary = Color.FromArgb("#3D63DD");
	private static readonly Color Red = Color.FromArgb("#E5484D");

	private readonly LifeStore<ShoppingData> _store;
	private readonly Action _changed;
	private readonly VerticalStackLayout _list = new();
	private readonly Entry _add = new() { Placeholder = "새 분류 이름", FontSize = 15, TextColor = Text };
	private readonly bool _desk = Desktop.IsDesktop;
	private TaskCompletionSource? _closed;

	/// <summary>창을 띄우고 닫힐 때까지 기다림 (닫으면 onChanged로 화면 새로고침)</summary>
	public static async Task ShowAsync(LifeStore<ShoppingData> store, Action onChanged)
	{
		var page = new ShopCategoryPage(store, onChanged) { _closed = new TaskCompletionSource() };
		try { await (Shell.Current?.Navigation ?? Application.Current!.Windows[0].Page!.Navigation).PushModalAsync(page, false); }
		catch { return; }
		await page._closed.Task;
	}

	private ShopCategoryPage(LifeStore<ShoppingData> store, Action onChanged)
	{
		_store = store; _changed = onChanged;
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);
		BackgroundColor = _desk ? Color.FromArgb("#66000000") : Color.FromArgb("#F4F6FA");

		var head = new VerticalStackLayout
		{
			Spacing = 4, Padding = new Thickness(18, _desk ? 16 : 22, 18, 8),
			Children =
			{
				new Label { Text = "쇼핑 분류 편집", FontSize = _desk ? 18 : 21, FontAttributes = FontAttributes.Bold, TextColor = Text },
				new Label { Text = "✎ 이름 바꾸기 · ↑↓ 순서 · ✕ 지우기 (그 분류 물건은 '기타'로 옮겨져요)", FontSize = 12.5, TextColor = Sub },
			}
		};

		_add.Completed += (_, _) => AddCat();
		var addBtn = new Button { Text = "추가", Style = UI.Sty("Primary"), WidthRequest = 80, Command = new Command(AddCat) };
		var addRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(16, 8, 16, 0) };
		addRow.Add(new Border { BackgroundColor = Colors.White, Stroke = Color.FromArgb("#E6E9EE"), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(10, 0), Content = _add }, 0);
		addRow.Add(addBtn, 1);

		var reset = new Button { Text = "기본으로", Style = UI.Sty("Secondary"), Command = new Command(async () =>
		{
			if (!await DisplayAlert("되돌리기", "분류 목록을 처음 기본 목록으로 되돌릴까요?\n(물건의 분류는 그대로예요)", "되돌리기", "취소")) return;
			ShopCategories.Reset(_store.Data); Save("쇼핑 분류 기본으로");
		}) };
		var close = new Button { Text = "닫기", Style = UI.Sty("Primary"), Command = new Command(async () => await CloseAsync()) };
		var foot = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10, Padding = new Thickness(16, 10, 16, _desk ? 14 : 18) };
		foot.Add(reset, 0); foot.Add(close, 1);

		var body = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) }, BackgroundColor = Color.FromArgb("#F4F6FA") };
		body.Add(head, 0, 0);
		body.Add(new ScrollView { Content = new Border { BackgroundColor = Colors.White, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 }, Margin = new Thickness(14, 4), Content = _list } }, 0, 1);
		body.Add(addRow, 0, 2);
		body.Add(foot, 0, 3);

		Content = _desk
			? new Grid
			{
				Children =
				{
					new Border
					{
						WidthRequest = 440, MaximumHeightRequest = 640, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
						StrokeThickness = 1, Stroke = Color.FromArgb("#EBEEF3"), StrokeShape = new RoundRectangle { CornerRadius = 12 },
						BackgroundColor = Color.FromArgb("#F4F6FA"), Content = body,
						Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.2f, Radius = 24, Offset = new Point(0, 6) },
					}
				}
			}
			: new Grid { Padding = new Thickness(0, 30, 0, 0), Children = { body } };
		Draw();
	}

	private ShoppingData D => _store.Data;

	private void Save(string what)
	{
		_store.Save(what);
		_changed();
		Draw();
	}

	private View Btn(string text, Color color, Func<Task> act, bool enabled = true)
	{
		var l = new Label
		{
			Text = text, FontSize = _desk ? 14 : 17, TextColor = color, Opacity = enabled ? 1 : 0.25,
			WidthRequest = _desk ? 30 : 40, HeightRequest = _desk ? 30 : 40, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
		};
		if (enabled)
		{
			var t = new TapGestureRecognizer();
			t.Tapped += async (_, _) => await act();
			l.GestureRecognizers.Add(t);
		}
		return l;
	}

	private void Draw()
	{
		_list.Children.Clear();
		var cats = ShopCategories.Of(D);
		for (int i = 0; i < cats.Count; i++)
		{
			var c = cats[i];
			var n = ShopCategories.CountOf(D, c);
			var row = new Grid
			{
				ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
				Padding = new Thickness(14, _desk ? 4 : 6, 6, _desk ? 4 : 6),
			};
			row.Add(new HorizontalStackLayout
			{
				Spacing = 8, VerticalOptions = LayoutOptions.Center,
				Children =
				{
					new Label { Text = c, FontSize = _desk ? 14 : 15.5, TextColor = Text, VerticalOptions = LayoutOptions.Center },
					new Label { Text = n > 0 ? $"{n}개" : "", FontSize = 12, TextColor = Sub, VerticalOptions = LayoutOptions.Center },
				}
			}, 0);
			row.Add(Btn("✎", Primary, () => RenameAsync(c)), 1);
			row.Add(Btn("↑", Sub, () => { if (ShopCategories.Move(D, c, -1)) Save("쇼핑 분류 순서"); return Task.CompletedTask; }, i > 0), 2);
			row.Add(Btn("↓", Sub, () => { if (ShopCategories.Move(D, c, 1)) Save("쇼핑 분류 순서"); return Task.CompletedTask; }, i < cats.Count - 1), 3);
			row.Add(Btn("✕", Red, () => DeleteAsync(c), cats.Count > 1), 4);
			_list.Add(row);
			if (i < cats.Count - 1) _list.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF1F5"), Margin = new Thickness(14, 0) });
		}
	}

	private async Task RenameAsync(string c)
	{
		var s = await DisplayPromptAsync("이름 바꾸기", $"'{c}'의 새 이름 (그 분류 물건도 같이 바뀌어요)", "저장", "취소", initialValue: c, maxLength: 12);
		if (s == null || s.Trim() == c) return;
		var err = ShopCategories.Rename(D, c, s);
		if (err != null) { Toast.Show(err); return; }
		Save($"쇼핑 분류 이름: {c} → {s.Trim()}");
	}

	private async Task DeleteAsync(string c)
	{
		var used = ShopCategories.CountOf(D, c);
		if (used > 0 && !await DisplayAlert("분류 지우기", $"'{c}' 분류를 지울까요?\n이 분류의 물건 {used}개는 '{ShopCategories.MoveTarget(D, c)}'(으)로 옮겨져요.", "지우기", "취소")) return;
		var err = ShopCategories.Delete(D, c);
		if (err != null) { Toast.Show(err); return; }
		Save($"쇼핑 분류 지움: {c}");
	}

	private void AddCat()
	{
		var err = ShopCategories.Add(D, _add.Text);
		if (err != null) { Toast.Show(err); return; }
		var n = _add.Text!.Trim();
		_add.Text = "";
		Save($"쇼핑 분류 추가: {n}");
	}

	private async Task CloseAsync()
	{
		try { await (Shell.Current?.Navigation ?? Navigation).PopModalAsync(false); } catch { }
		_closed?.TrySetResult();
	}

	protected override bool OnBackButtonPressed() { _ = CloseAsync(); return true; }
}
