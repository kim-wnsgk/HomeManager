using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Wedding;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

// ── 결혼 준비 분류 편집 (PC·맥과 같은 WeddingCategories) ──

/// <summary>분류 한 줄</summary>
public class WeddingCatRow
{
	public string Name { get; init; } = "";
	public string CountText { get; init; } = "";
	public bool ShowIncome { get; init; }
	public bool IsIncome { get; init; }
	public bool CanUp { get; init; }
	public bool CanDown { get; init; }
	public string IncomeText => IsIncome ? "수입 ✓" : "수입";
	public Color IncomeBg => IsIncome ? Color.FromArgb("#16A34A") : Colors.White;
	public Color IncomeFg => IsIncome ? Colors.White : Color.FromArgb("#6B7280");
	public Color IncomeBorder => IsIncome ? Color.FromArgb("#16A34A") : Color.FromArgb("#E5E8EE");
	public double UpOpacity => CanUp ? 1 : 0.25;
	public double DownOpacity => CanDown ? 1 : 0.25;
}

public partial class WeddingCategoryVM : ObservableObject
{
	private static HomeManager.Core.Services.LifeStore<WeddingData> Store => WeddingVM.Store;
	private static WeddingData Data => Store.Data;

	public string Book { get; }
	public bool IsWedding => Book == WeddingBooks.Wedding;

	[ObservableProperty] private List<WeddingCatRow> _rows = new();
	[ObservableProperty] private string _newName = "";
	[ObservableProperty] private bool _newIncome;
	[ObservableProperty] private string _error = "";
	[ObservableProperty] private string _headText = "";
	[ObservableProperty] private bool _isCustom;

	partial void OnNewNameChanged(string value) => Error = "";

	public WeddingCategoryVM(string book) => Book = book;

	public void Refresh()
	{
		Store.ReloadIfChanged();
		var list = WeddingCategories.List(Data, Book);
		Rows = list.Select((c, k) => new WeddingCatRow
		{
			Name = c,
			CountText = $"{WeddingCategories.UseCount(Data, Book, c)}개",
			ShowIncome = IsWedding,
			IsIncome = WeddingCategories.IsIncome(Data, Book, c),
			CanUp = k > 0, CanDown = k < list.Length - 1,
		}).ToList();
		IsCustom = WeddingCategories.IsCustom(Data, Book);
		HeadText = $"분류 {list.Length}개" + (IsCustom ? " · 직접 바꾼 목록" : " · 기본 목록");
	}

	private void Done(string label)
	{
		Store.Save($"{Book} 분류: {label}");
		Refresh();
		AppState.RaiseChanged();
	}

	[RelayCommand]
	private void Add()
	{
		var name = (NewName ?? "").Trim();
		if (WeddingCategories.Add(Data, Book, name, IsWedding && NewIncome) is { } err) { Error = err; return; }
		NewName = ""; NewIncome = false; Error = "";
		Done($"추가 '{name}'");
		Toast.Show($"'{name}' 분류를 추가했어요 ✔");
	}

	[RelayCommand]
	private void Up(WeddingCatRow r)
	{
		if (!r.CanUp) return;
		WeddingCategories.Move(Data, Book, r.Name, -1);
		Done($"순서 '{r.Name}' ▲");
	}

	[RelayCommand]
	private void Down(WeddingCatRow r)
	{
		if (!r.CanDown) return;
		WeddingCategories.Move(Data, Book, r.Name, +1);
		Done($"순서 '{r.Name}' ▼");
	}

	[RelayCommand]
	private void ToggleIncome(WeddingCatRow r)
	{
		if (!IsWedding) return;
		WeddingCategories.SetIncome(Data, Book, r.Name, !r.IsIncome);
		Done($"'{r.Name}' {(r.IsIncome ? "지출로" : "수입으로")}");
	}

	/// <summary>줄 누름: 이름 바꾸기 / 지우기</summary>
	[RelayCommand]
	private async Task Tap(WeddingCatRow r)
	{
		var a = await Shell.Current.DisplayActionSheet(r.Name, "닫기", "지우기", "이름 바꾸기");
		if (a == "이름 바꾸기") await Rename(r);
		else if (a == "지우기") await Remove(r);
	}

	private async Task Rename(WeddingCatRow r)
	{
		var s = await Shell.Current.DisplayPromptAsync("이름 바꾸기", $"'{r.Name}' 분류의 새 이름", "바꾸기", "취소", initialValue: r.Name, maxLength: 20);
		if (s == null) return;
		var name = s.Trim();
		if (name == r.Name) return;
		if (WeddingCategories.Rename(Data, Book, r.Name, name) is { } err) { Error = err; Toast.Show(err); return; }
		Error = "";
		Done($"이름 '{r.Name}' → '{name}'");
		Toast.Show($"'{name}'(으)로 바꿨어요 ✔");
	}

	private async Task Remove(WeddingCatRow r)
	{
		var target = WeddingCategories.MoveTarget(Data, Book, r.Name);
		if (target == null) { Error = "분류는 하나 이상 있어야 해요"; Toast.Show(Error); return; }
		var n = WeddingCategories.UseCount(Data, Book, r.Name);
		var msg = n > 0 ? $"'{r.Name}' 분류의 항목 {n}개는 '{target}'(으)로 옮겨져요. 지울까요?" : $"'{r.Name}' 분류를 지울까요?";
		if (!await Shell.Current.DisplayAlert("분류 지우기", msg, "지우기", "취소")) return;
		if (WeddingCategories.Remove(Data, Book, r.Name) is { } err) { Error = err; Toast.Show(err); return; }
		Error = "";
		Done($"지우기 '{r.Name}'");
		Toast.Show($"'{r.Name}' 분류를 지웠어요");
	}

	[RelayCommand]
	private async Task Reset()
	{
		if (!await Shell.Current.DisplayAlert("기본으로 되돌리기",
			"분류 목록을 처음 기본 분류로 되돌릴까요? (기본에 없는 분류를 쓰던 항목은 그대로 남아요)", "되돌리기", "취소")) return;
		WeddingCategories.Reset(Data, Book);
		Error = "";
		Done("기본으로 되돌리기");
		Toast.Show("기본 분류로 되돌렸어요");
	}
}

public static class WeddingCategoryPage
{
	public static Page Create(string book)
	{
		var vm = new WeddingCategoryVM(book);
		var page = new VmPage($"{WeddingBooks.Title(book)} · 분류 편집", vm, vm.Refresh);

		// 분류 줄: 이름 · N개 · [수입] · ▲ ▼
		var rows = new VerticalStackLayout();
		rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(WeddingCategoryVM.Rows));
		BindableLayout.SetItemTemplate(rows, new DataTemplate(() =>
		{
			var name = Bound(nameof(WeddingCatRow.Name), 14.5);
			name.LineBreakMode = LineBreakMode.TailTruncation;
			var count = Bound(nameof(WeddingCatRow.CountText), 12, color: "Sub");
			var left = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { name, count } };
			var tap = new TapGestureRecognizer { Command = vm.TapCommand };
			tap.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
			left.GestureRecognizers.Add(tap);

			var inc = new Button { Style = Sty("Chip"), Command = vm.ToggleIncomeCommand, VerticalOptions = LayoutOptions.Center };
			inc.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(WeddingCatRow.IncomeText));
			inc.SetBinding(VisualElement.BackgroundColorProperty, nameof(WeddingCatRow.IncomeBg));
			inc.SetBinding(Microsoft.Maui.Controls.Button.TextColorProperty, nameof(WeddingCatRow.IncomeFg));
			inc.SetBinding(Microsoft.Maui.Controls.Button.BorderColorProperty, nameof(WeddingCatRow.IncomeBorder));
			inc.SetBinding(Microsoft.Maui.Controls.Button.CommandParameterProperty, ".");
			inc.SetBinding(VisualElement.IsVisibleProperty, nameof(WeddingCatRow.ShowIncome));

			Button Arrow(string text, System.Windows.Input.ICommand cmd, string opacity)
			{
				var b = new Button
				{
					Text = text, Style = Sty("Small"), BackgroundColor = Colors.Transparent, TextColor = Col("Text"),
					WidthRequest = 40, Padding = new Thickness(0), Command = cmd, VerticalOptions = LayoutOptions.Center,
				};
				b.SetBinding(Microsoft.Maui.Controls.Button.CommandParameterProperty, ".");
				b.SetBinding(VisualElement.OpacityProperty, opacity);
				return b;
			}

			var g = new Grid
			{
				ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
				ColumnSpacing = 4, Padding = new Thickness(0, 6),
			};
			g.Add(left, 0); g.Add(inc, 1);
			g.Add(Arrow("▲", vm.UpCommand, nameof(WeddingCatRow.UpOpacity)), 2);
			g.Add(Arrow("▼", vm.DownCommand, nameof(WeddingCatRow.DownOpacity)), 3);
			return g;
		}));

		var error = Bound(nameof(WeddingCategoryVM.Error), 13, color: "Expense");
		error.Visible(nameof(WeddingCategoryVM.Error));

		var addRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
		var entry = Entry(nameof(WeddingCategoryVM.NewName), "새 분류 이름 (20자까지)");
		entry.ReturnCommand = vm.AddCommand;
		addRow.Add(Box(entry), 0);
		addRow.Add(new Button { Text = "추가", Style = Sty("Primary"), Command = vm.AddCommand, VerticalOptions = LayoutOptions.Center }, 1);

		var addCard = new VerticalStackLayout { Spacing = 4, Children = { CardTitle("분류 추가"), addRow } };
		if (vm.IsWedding) addCard.Children.Add(SwitchRow("수입 분류로 추가", nameof(WeddingCategoryVM.NewIncome), "축의금·지원처럼 받은 돈"));
		addCard.Children.Add(error);

		var help = vm.IsWedding
			? "분류를 누르면 이름을 바꾸거나 지울 수 있어요. ▲▼로 순서를 바꾸고, '수입'을 켜면 그 분류는 받은 돈으로 계산돼요."
			: "분류를 누르면 이름을 바꾸거나 지울 수 있어요. ▲▼로 순서를 바꿔요.";

		var content = Stack(
			Pad(Hint(help), 16, 2, 2),
			Card(Bound(nameof(WeddingCategoryVM.HeadText), 13, color: "Sub"), rows),
			Card(addCard),
			Pad(new Button { Text = "기본으로 되돌리기", Style = Sty("Secondary"), Command = vm.ResetCommand }, 16, 8, 4));
		page.Content = new ScrollView { Content = content };
		return page;
	}
}
