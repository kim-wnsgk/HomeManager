using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using System.ComponentModel;
using System.Windows.Input;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

// 폰 '설정' 목록(계좌·카드·분류)의 '선택' 모드: 체크해서 여러 개 한 번에 삭제

/// <summary>목록 한 줄 + 체크 상태 (화면에서만, 저장 안 함)</summary>
public partial class PickItem : ObservableObject
{
	public PickItem(RowItem row) { Row = row; }
	public RowItem Row { get; }
	public string Title => Row.Title;
	[ObservableProperty] private bool _isChecked;
	/// <summary>선택 모드인지 (체크칸 보이기)</summary>
	[ObservableProperty] private bool _selecting;
	partial void OnIsCheckedChanged(bool value) => Chip();
	partial void OnSelectingChanged(bool value) => Chip();
	private void Chip() { foreach (var p in new[] { nameof(ChipText), nameof(ChipBg), nameof(ChipFg), nameof(ChipBorder) }) OnPropertyChanged(p); }

	// 분류 알약 모양
	public string ChipText => Selecting ? (IsChecked ? "☑ " : "☐ ") + Title : Title;
	public Color ChipBg => IsChecked ? Color.FromArgb("#3D63DD") : Colors.White;
	public Color ChipFg => IsChecked ? Colors.White : Color.FromArgb("#1F2A44");
	public Color ChipBorder => IsChecked ? Color.FromArgb("#3D63DD") : Color.FromArgb("#E5E8EE");
}

/// <summary>제목이 있는 묶음 (계좌 종류별 등)</summary>
public class PickSection
{
	public PickSection(string title, IEnumerable<PickItem> rows) { Title = title; Rows = rows.ToList(); }
	public string Title { get; }
	public List<PickItem> Rows { get; }
	public bool HasTitle => Title != "";
}

/// <summary>선택 모드 상태: [선택] → 줄 누르면 체크 → [선택 삭제 (N)] / [전체 선택] / [취소]</summary>
public partial class PickState : ObservableObject
{
	private readonly Func<List<PickItem>, Task> _delete;
	private List<PickItem> _items = new();
	public PickState(Func<List<PickItem>, Task> delete) { _delete = delete; }

	[ObservableProperty] private bool _active;
	public bool Inactive => !Active;
	public int CheckedCount => _items.Count(i => i.IsChecked);
	public bool HasChecked => CheckedCount > 0;
	public string DeleteText => $"선택 삭제 ({CheckedCount})";
	public bool AllChecked => _items.Count > 0 && _items.All(i => i.IsChecked);
	public string AllText => (AllChecked ? "☑ " : "☐ ") + "전체 선택";

	/// <summary>목록을 새로 그릴 때마다 연결</summary>
	public void Attach(IEnumerable<PickItem> items)
	{
		foreach (var i in _items) i.PropertyChanged -= OnItem;
		_items = items.ToList();
		foreach (var i in _items) { i.Selecting = Active; i.PropertyChanged += OnItem; }
		Notify();
	}
	private void OnItem(object? s, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(PickItem.IsChecked)) Notify(); }
	partial void OnActiveChanged(bool value)
	{
		foreach (var i in _items) { i.Selecting = value; if (!value) i.IsChecked = false; }
		OnPropertyChanged(nameof(Inactive));
		Notify();
	}
	private void Notify()
	{
		foreach (var p in new[] { nameof(CheckedCount), nameof(HasChecked), nameof(DeleteText), nameof(AllChecked), nameof(AllText) }) OnPropertyChanged(p);
	}

	/// <summary>줄을 눌렀을 때: 선택 모드면 체크를 바꾸고 true (아니면 false → 원래 동작)</summary>
	public bool Toggle(PickItem p)
	{
		if (!Active) return false;
		p.IsChecked = !p.IsChecked;
		return true;
	}

	[RelayCommand] private void Start() => Active = true;
	[RelayCommand] private void Cancel() => Active = false;
	[RelayCommand] private void ToggleAll() { var v = !AllChecked; foreach (var i in _items) i.IsChecked = v; }
	[RelayCommand]
	private async Task Delete()
	{
		var list = _items.Where(i => i.IsChecked).ToList();
		if (list.Count > 0) await _delete(list);
	}
}

/// <summary>선택 모드 화면 부품</summary>
public static class PickUI
{
	/// <summary>목록 머리 줄: 평소 [선택], 선택 모드면 [전체 선택] [선택 삭제 (N)] [취소]</summary>
	public static View Bar(PickState s)
	{
		var start = new Button { Text = "선택", Style = Sty("Small"), Command = s.StartCommand, HorizontalOptions = LayoutOptions.End };
		start.SetBinding(VisualElement.IsVisibleProperty, nameof(PickState.Inactive));

		var all = new Button { Style = Sty("Small"), Command = s.ToggleAllCommand };
		all.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(PickState.AllText));
		var del = new Button { Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), Command = s.DeleteCommand };
		del.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(PickState.DeleteText));
		del.SetBinding(VisualElement.IsVisibleProperty, nameof(PickState.HasChecked));
		var cancel = new Button { Text = "취소", Style = Sty("Small"), Command = s.CancelCommand };
		var on = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.End, Children = { all, del, cancel } };
		on.SetBinding(VisualElement.IsVisibleProperty, nameof(PickState.Active));

		var g = new Grid { BindingContext = s, Margin = new Thickness(16, 2, 16, 2) };
		g.Add(start); g.Add(on);
		return g;
	}

	/// <summary>한 줄: (선택 모드면) 체크칸 + 원래 줄 모양. 줄을 누르면 tap(PickItem)</summary>
	public static View Row(ICommand tap, Action<PickItem, PickItem>? onDrop = null)
	{
		var cb = new CheckBox { InputTransparent = true, VerticalOptions = LayoutOptions.Center, Color = Col("Brand") };
		cb.SetBinding(CheckBox.IsCheckedProperty, nameof(PickItem.IsChecked));
		cb.SetBinding(VisualElement.IsVisibleProperty, nameof(PickItem.Selecting));
		var row = RowView(null);
		row.SetBinding(BindableObject.BindingContextProperty, nameof(PickItem.Row));
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, BackgroundColor = Colors.Transparent };
		g.Add(cb, 0); g.Add(row, 1);
		var t = new TapGestureRecognizer { Command = tap };
		t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
		g.GestureRecognizers.Add(t);
		if (onDrop != null) ReorderUI.Attach(g, (a, b) => { if (a is PickItem x && b is PickItem y) onDrop(x, y); });   // 길게 눌러 끌어서 순서 바꾸기
		return g;
	}

	/// <summary>PickSection 목록: 묶음마다 카드 하나 (UI.Sections와 같은 모양)</summary>
	public static VerticalStackLayout Sections(string itemsPath, ICommand tap, Action<PickItem, PickItem>? onDrop = null)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var head = Bound(nameof(PickSection.Title), 15, true);
			head.SetBinding(VisualElement.IsVisibleProperty, nameof(PickSection.HasTitle));
			var rows = new VerticalStackLayout();
			rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(PickSection.Rows));
			BindableLayout.SetItemTemplate(rows, new DataTemplate(() => Row(tap, onDrop)));
			return new Border { Style = Sty("Card"), Content = new VerticalStackLayout { Children = { head, rows } } };
		}));
		return v;
	}

	/// <summary>분류 알약 목록 (선택 모드면 ☐/☑ 표시)</summary>
	public static FlexLayout Chips(string itemsPath, ICommand tap, Action<PickItem, PickItem>? onDrop = null)
	{
		var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
		f.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(f, new DataTemplate(() =>
		{
			var b = new Button { Style = Sty("Chip"), Command = tap };
			b.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(PickItem.ChipText));
			b.SetBinding(VisualElement.BackgroundColorProperty, nameof(PickItem.ChipBg));
			b.SetBinding(Microsoft.Maui.Controls.Button.TextColorProperty, nameof(PickItem.ChipFg));
			b.SetBinding(Microsoft.Maui.Controls.Button.BorderColorProperty, nameof(PickItem.ChipBorder));
			b.SetBinding(Microsoft.Maui.Controls.Button.CommandParameterProperty, ".");
			if (onDrop == null) return b;
			// 끌어서 순서 바꾸기: 버튼은 터치를 먹으므로 알약 모양 Border + 누르기로 대신
			var l = new Label { FontSize = 13, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center };
			l.SetBinding(Label.TextProperty, nameof(PickItem.ChipText));
			l.SetBinding(Label.TextColorProperty, nameof(PickItem.ChipFg));
			var chip = new Border
			{
				StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }, StrokeThickness = 1,
				Padding = new Thickness(12, 0), HeightRequest = 40, Margin = new Thickness(0, 0, 6, 6), Content = l   // 'Chip' 버튼 모양과 같게
			};
			FlexLayout.SetShrink(chip, 0);
			chip.SetBinding(VisualElement.BackgroundColorProperty, nameof(PickItem.ChipBg));
			chip.SetBinding(Border.StrokeProperty, nameof(PickItem.ChipBorder));
			var t = new TapGestureRecognizer { Command = tap };
			t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
			chip.GestureRecognizers.Add(t);
			ReorderUI.Attach(chip, (x, y) => { if (x is PickItem p && y is PickItem q) onDrop(p, q); });
			return chip;
		}));
		return f;
	}
}
