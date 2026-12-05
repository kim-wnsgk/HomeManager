using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages;

/// <summary>
/// 날짜가 된 고정 지출·수입을 자동으로 넣지 않고 "빠져나갔나요?" 물어보는 창 (폰·맥, PC DueRecurringDialog와 같음).
/// 회차마다 [추가](그 날짜로 기록) / [아직](다음에 켤 때 다시 물음) / [취소](이번 회차는 안 빠져나감)
/// </summary>
public class DueRecurringPage : ContentPage
{
	private static bool _open;
	private static readonly Color Text = Color.FromArgb("#1F2937");
	private static readonly Color Sub = Color.FromArgb("#6B7280");
	private static readonly Color Primary = Color.FromArgb("#3D63DD");

	private static TaskCompletionSource? _closed;

	/// <summary>물어볼 게 있으면 창을 띄우고 닫힐 때까지 기다림 (이미 떠 있으면 무시)</summary>
	public static async Task ShowIfAnyAsync()
	{
		var wait = await MainThread.InvokeOnMainThreadAsync(async () =>
		{
			if (_open || Shell.Current == null) return null;
			var due = AppState.Store.DueRecurrings();
			if (due.Count == 0) return null;
			_open = true;
			_closed = new TaskCompletionSource();
			try { await Shell.Current.Navigation.PushModalAsync(new DueRecurringPage(due), false); }
			catch { _open = false; _closed.TrySetResult(); }
			return _closed.Task;
		});
		if (wait != null) await wait;
	}

	private readonly VerticalStackLayout _list = new() { Spacing = 10 };
	private readonly List<(View Card, LedgerStore.DueRecurring Due)> _rows = new();

	private DueRecurringPage(List<LedgerStore.DueRecurring> due)
	{
		var desk = Desktop.IsDesktop;
		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		Shell.SetNavBarIsVisible(this, false);
		BackgroundColor = desk ? Color.FromArgb("#66000000") : Color.FromArgb("#F4F6FA");

		foreach (var d in due) AddRow(d, desk);

		var head = new VerticalStackLayout
		{
			Spacing = 4, Padding = new Thickness(18, desk ? 16 : 22, 18, 6),
			Children =
			{
				new Label { Text = "빠져나갔나요?", FontSize = desk ? 18 : 21, FontAttributes = FontAttributes.Bold, TextColor = Text },
				new Label { Text = "날짜가 된 고정 항목이에요. 실제로 나갔으면 [추가], 아직이면 [아직](다음에 다시 물어요), 이번엔 안 나가면 [취소].", FontSize = 12.5, TextColor = Sub },
			}
		};
		var later = new Button { Text = "나중에", Style = UI.Sty("Secondary"), Command = new Command(async () => await CloseAsync()) };
		var all = new Button { Text = "모두 추가", Style = UI.Sty("Primary"), Command = new Command(async () =>
		{
			foreach (var (_, d) in _rows.ToList()) AppState.Store.ConfirmDue(d);
			_rows.Clear();
			Toast.Show("✔ 고정 항목을 가계부에 추가했어요");
			await CloseAsync();
		}) };
		var foot = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 10, Padding = new Thickness(16, 10, 16, desk ? 14 : 18) };
		foot.Add(later, 0); foot.Add(all, 1);

		var body = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, BackgroundColor = Color.FromArgb("#F4F6FA") };
		body.Add(head, 0, 0);
		body.Add(new ScrollView { Content = new ContentView { Padding = new Thickness(14, 6), Content = _list } }, 0, 1);
		body.Add(foot, 0, 2);

		if (desk)
			Content = new Grid
			{
				Children =
				{
					new Border
					{
						WidthRequest = 520, MaximumHeightRequest = 620, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
						StrokeThickness = 1, Stroke = Color.FromArgb("#EBEEF3"), StrokeShape = new RoundRectangle { CornerRadius = 12 },
						BackgroundColor = Color.FromArgb("#F4F6FA"), Content = body,
						Shadow = new Shadow { Brush = Colors.Black, Opacity = 0.2f, Radius = 24, Offset = new Point(0, 6) },
					}
				}
			};
		else Content = new Grid { Padding = new Thickness(0, 30, 0, 0), Children = { body } };
	}

	private void AddRow(LedgerStore.DueRecurring d, bool desk)
	{
		var store = AppState.Store;
		var r = d.Recurring;
		var icon = r.Type == EntryTypes.Expense && store.FindCard(r.CardId) is { } c ? BankIcons.ForCard(c)
				 : store.FindAccount(r.AccountId) is { } a ? BankIcons.ForAccount(a)
				 : r.Method == PayMethods.Cash ? BankIcons.For("현금") : null;
		var method = r.Type == EntryTypes.Transfer ? $"{store.AccountName(r.AccountId)} → {store.AccountName(r.ToAccountId)}" : store.MethodLabel(r.Method, r.CardId, r.AccountId);
		var sub = string.Join(" · ", new[] { d.DateText, r.Owner, r.Category, method }.Where(s => !string.IsNullOrWhiteSpace(s)));

		var top = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 10 };
		if (icon != null) top.Add(UI.BankIconView(icon, 34), 0);
		top.Add(new VerticalStackLayout
		{
			VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = r.Name, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Text, LineBreakMode = LineBreakMode.TailTruncation },
				new Label { Text = sub, FontSize = 12, TextColor = d.Date.Date < DateTime.Today ? Color.FromArgb("#C27C00") : Sub, LineBreakMode = LineBreakMode.TailTruncation },
			}
		}, 1);
		top.Add(new Label
		{
			Text = $"{(r.Type == EntryTypes.Income ? "+" : "")}{r.Amount:N0}원", FontSize = 15, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center,
			TextColor = r.Type == EntryTypes.Income ? Color.FromArgb("#1E9E6A") : Text,
		}, 2);

		Border? card = null;
		Button Btn(string text, Color bg, Color fg, Action act) => new()
		{
			Text = text, BackgroundColor = bg, TextColor = fg, FontSize = 14, CornerRadius = 10, HeightRequest = desk ? 34 : 42, Padding = new Thickness(0),
			Command = new Command(async () => { act(); await RemoveAsync(card!); }),
		};
		var btns = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8, Margin = new Thickness(0, 10, 0, 0) };
		btns.Add(Btn("추가", Primary, Colors.White, () => { if (AppState.Store.ConfirmDue(d)) Toast.Show($"✔ {r.Name} {d.RecordDate:M.d} 추가했어요"); }), 0);
		btns.Add(Btn("아직", Color.FromArgb("#EEF1F6"), Text, () => LedgerStore.SnoozeDue(d)), 1);
		btns.Add(Btn("취소", Color.FromArgb("#FDECEC"), Color.FromArgb("#E5484D"), () => AppState.Store.CancelDue(d)), 2);

		card = new Border
		{
			BackgroundColor = Colors.White, StrokeThickness = 1, Stroke = Color.FromArgb("#E6E9EE"), StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(14, 12), Content = new VerticalStackLayout { Children = { top, btns } },
		};
		_rows.Add((card, d));
		_list.Add(card);
	}

	private async Task RemoveAsync(View card)
	{
		_rows.RemoveAll(x => x.Card == card);
		_list.Remove(card);
		if (_rows.Count == 0) await CloseAsync();
	}

	private async Task CloseAsync()
	{
		// 그냥 닫으면 남은 것들은 "아직" (다음에 켤 때 다시 물음)
		foreach (var (_, d) in _rows) LedgerStore.SnoozeDue(d);
		_rows.Clear();
		try { await (Shell.Current?.Navigation ?? Navigation).PopModalAsync(false); } catch { }
		_open = false;
		_closed?.TrySetResult();
	}

	protected override bool OnBackButtonPressed() { _ = CloseAsync(); return true; }
}
