using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;
using System.Collections;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 통장·카드 고르는 칸. 누르면 종류별(입출금·예금·적금… / 신용카드·체크카드)로 묶인 목록이 떠서 보기 좋게 고름.
/// 항목이 Opt(Group 있음)이면 묶어서, 아니면 그냥 목록으로 보여줌. 폰·맥 모두 씀 (PC는 WPF 콤보박스를 같은 방식으로 묶음)
/// </summary>
public class GroupPicker : ContentView
{
	public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(GroupPicker),
		propertyChanged: (b, _, _) => ((GroupPicker)b).UpdateText());
	public static readonly BindableProperty SelectedItemProperty = BindableProperty.Create(nameof(SelectedItem), typeof(object), typeof(GroupPicker),
		defaultBindingMode: BindingMode.TwoWay, propertyChanged: (b, _, _) => ((GroupPicker)b).UpdateText());
	public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(GroupPicker), "선택",
		propertyChanged: (b, _, _) => ((GroupPicker)b).UpdateText());
	public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(nameof(FontSize), typeof(double), typeof(GroupPicker), 15.0,
		propertyChanged: (b, _, n) => ((GroupPicker)b)._text.FontSize = (double)n);

	public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
	public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }
	public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
	public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

	private readonly Label _text = new() { FontSize = 15, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
	private readonly ContentView _icon = new() { VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 8, 0), IsVisible = false };
	private bool _opening;

	public GroupPicker()
	{
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, MinimumHeightRequest = 34, Padding = new Thickness(0, 8) };
		g.Add(_icon, 0);
		g.Add(_text, 1);
		g.Add(new Label { Text = "▾", FontSize = 13, TextColor = Color.FromArgb("#8A94A6"), VerticalOptions = LayoutOptions.Center, Margin = new Thickness(6, 0, 0, 0) }, 2);
		Content = g;
		var tap = new TapGestureRecognizer();
		tap.Tapped += async (_, _) => await OpenAsync();
		GestureRecognizers.Add(tap);
		UpdateText();
	}

	private void UpdateText()
	{
		var sel = SelectedItem;
		var empty = sel == null || (sel is Opt o && o.Id == "" && o.Text.StartsWith("("));
		_text.Text = sel == null ? Title : sel is Opt op ? op.Display : sel.ToString();
		_text.TextColor = empty && sel == null ? Color.FromArgb("#9AA3B2") : Color.FromArgb("#1F2937");
		// 고른 계좌·카드 앞에 은행 아이콘
		var icon = (sel as Opt)?.Icon;
		_icon.Content = icon == null ? null : UI.BankIconView(icon, 24);
		_icon.IsVisible = icon != null;
	}

	private async Task OpenAsync()
	{
		if (_opening || ItemsSource == null) return;
		_opening = true;
		try
		{
			var items = ItemsSource.Cast<object>().ToList();
			if (items.Count == 0) return;
			var page = new GroupPickPage(Title, items, SelectedItem, it => SelectedItem = it);
			var nav = Shell.Current?.Navigation ?? Navigation;
			await nav.PushModalAsync(page, false);
		}
		finally { _opening = false; }
	}

	/// <summary>묶음 순서: 계좌 종류 순서 → 신용카드 → 체크카드 → 나머지</summary>
	internal static int GroupOrder(string g)
	{
		var i = Array.IndexOf(AccountKinds.List, g);
		if (i >= 0) return i;
		return g switch { "신용카드" => 100, "체크카드" => 101, "간편결제" => 102, "" => -1, _ => 200 };
	}
}

/// <summary>GroupPicker가 띄우는 목록 창. 맥: 가운데 작은 창(뒤는 어둡게) / 폰: 전체 화면</summary>
internal class GroupPickPage : ContentPage
{
	private static readonly Color Text = Color.FromArgb("#1F2937");
	private static readonly Color Sub = Color.FromArgb("#6B7280");
	private static readonly Color Primary = Color.FromArgb("#3D63DD");

	public GroupPickPage(string title, List<object> items, object? selected, Action<object> onPick)
	{
		var desk = Desktop.IsDesktop;
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);
		BackgroundColor = desk ? Color.FromArgb("#66000000") : Colors.White;

		async Task Close() => await (Shell.Current?.Navigation ?? Navigation).PopModalAsync(false);

		var list = new VerticalStackLayout();
		var hasGroups = items.OfType<Opt>().Any(o => o.Group != "");
		var groups = hasGroups
			? items.GroupBy(i => i is Opt o ? o.Group : "").OrderBy(g => GroupPicker.GroupOrder(g.Key)).ToList()
			: new List<IGrouping<string, object>> { items.GroupBy(_ => "").First() };

		foreach (var grp in groups)
		{
			if (grp.Key != "")
				list.Add(new Label
				{
					Text = grp.Key, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Sub,
					BackgroundColor = Color.FromArgb("#F3F5F8"), Padding = new Thickness(16, 7),
				});
			// 같은 묶음 안에서는 사람 순서(남편·아내·공동)로
			var rows = grp.Key == "" ? grp.ToList() : grp.OrderBy(i => i is Opt o ? Array.IndexOf(Owners.List, o.Owner) : 0).ToList();
			foreach (var it in rows)
			{
				var on = Equals(it, selected);
				var row = new Grid
				{
					ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
					ColumnSpacing = 10, Padding = new Thickness(16, desk ? 9 : 13), BackgroundColor = on ? Color.FromArgb("#EEF2FD") : Colors.White,
				};
				if (it is Opt o)
				{
					// 은행 아이콘 + 사람 뱃지
					var lead = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
					if (o.Icon != null) lead.Add(UI.BankIconView(o.Icon, desk ? 26 : 30));
					if (o.Owner != "")
						lead.Add(new Border
						{
							BackgroundColor = AppState.OwnerColor(o.Owner), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
							Padding = new Thickness(7, 2), VerticalOptions = LayoutOptions.Center,
							Content = new Label { Text = o.Owner, FontSize = 11, TextColor = Colors.White },
						});
					if (lead.Count > 0) row.Add(lead, 0);
					row.Add(new Label { Text = o.Text, FontSize = desk ? 13.5 : 15, TextColor = Text, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }, 1);
					row.Add(new Label { Text = o.Sub, FontSize = 12, TextColor = Sub, VerticalOptions = LayoutOptions.Center }, 2);
				}
				else row.Add(new Label { Text = it?.ToString(), FontSize = desk ? 13.5 : 15, TextColor = Text, VerticalOptions = LayoutOptions.Center }, 1);
				if (on) row.Add(new Label { Text = "✓", FontSize = 15, TextColor = Primary, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }, 3);

				var item = it;
				var tap = new TapGestureRecognizer();
				tap.Tapped += async (_, _) => { onPick(item); await Close(); };
				row.GestureRecognizers.Add(tap);
				if (desk && !on)
				{
					var hover = new PointerGestureRecognizer();
					hover.PointerEntered += (_, _) => row.BackgroundColor = Color.FromArgb("#F1F4FA");
					hover.PointerExited += (_, _) => row.BackgroundColor = Colors.White;
					row.GestureRecognizers.Add(hover);
				}
				list.Add(row);
				list.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#EEF1F5") });
			}
		}

		var closeBtn = new Label { Text = desk ? "✕" : "닫기", FontSize = desk ? 15 : 16, TextColor = desk ? Sub : Primary, VerticalOptions = LayoutOptions.Center };
		var closeTap = new TapGestureRecognizer();
		closeTap.Tapped += async (_, _) => await Close();
		closeBtn.GestureRecognizers.Add(closeTap);
		var head = new Grid
		{
			ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(16, desk ? 12 : 16),
			BackgroundColor = Colors.White,
		};
		head.Add(new Label { Text = title, FontSize = desk ? 14 : 17, FontAttributes = FontAttributes.Bold, TextColor = Text, VerticalOptions = LayoutOptions.Center }, 0);
		head.Add(closeBtn, 1);

		var body = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) }, BackgroundColor = Colors.White };
		body.Add(head, 0, 0);
		body.Add(new BoxView { HeightRequest = 1, Color = Color.FromArgb("#E6E9EE") }, 0, 1);
		body.Add(new ScrollView { Content = list }, 0, 2);

		if (desk)
		{
			var card = new Border
			{
				WidthRequest = 460, MaximumHeightRequest = 560, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
				StrokeThickness = 1, Stroke = Color.FromArgb("#EBEEF3"), StrokeShape = new RoundRectangle { CornerRadius = 12 },
				BackgroundColor = Colors.White, Content = body,
				Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.2f, Radius = 24, Offset = new Point(0, 6) },
			};
			// 바깥(어두운 곳)을 누르면 닫기
			var dim = new Grid();
			var outside = new TapGestureRecognizer();
			outside.Tapped += async (_, _) => await Close();
			dim.GestureRecognizers.Add(outside);
			var root = new Grid();
			root.Add(dim); root.Add(card);
			Content = root;
		}
		else Content = new Grid { Padding = new Thickness(0, 30, 0, 0), Children = { body } };
	}
}
