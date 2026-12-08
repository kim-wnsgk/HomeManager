using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

/// <summary>
/// 폰: 변경 기록 — 누가·언제·어느 기기에서·무엇을 추가/수정/삭제했는지 (맥 ChangeLogDesk, PC와 같은 내용).
/// 다른 기기에서 한 변경 중 아직 안 본 것은 "새로" 표시
/// </summary>
public static class ChangeLogPage
{
	private static readonly string[] Periods = { "오늘", "7일", "30일", "전체" };

	public static Page Create()
	{
		string period = "7일", who = Owners.All, search = "";
		bool onlyNew = false;
		var list = new VerticalStackLayout { Spacing = 0 };
		var summary = Hint("");
		ContentPage? page = null;

		View ChipRow(string[] items, Func<string> get, Action<string> set)
		{
			var row = new HorizontalStackLayout { Spacing = 6 };
			void draw()
			{
				row.Children.Clear();
				foreach (var it in items)
				{
					var on = it == get();
					var b = new Button
					{
						Text = it, FontSize = 13, Padding = new Thickness(12, 4), HeightRequest = 34, CornerRadius = 17,
						BackgroundColor = on ? Col("Brand") : Colors.White, TextColor = on ? Colors.White : Col("Text"),
						BorderColor = on ? Col("Brand") : Col("Line"), BorderWidth = 1,
					};
					var v = it;
					b.Clicked += (_, _) => { set(v); draw(); Refresh(); };
					row.Children.Add(b);
				}
			}
			draw();
			return new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = row };
		}

		var searchEntry = new Entry { Placeholder = "검색 (내용·기기)", FontSize = 14, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
		searchEntry.TextChanged += (_, e) => { search = e.NewTextValue?.Trim() ?? ""; Refresh(); };
		var seenBtn = new Button { Text = "모두 확인함", Style = Sty("Small"), HorizontalOptions = LayoutOptions.End };
		seenBtn.Clicked += (_, _) => { ChangeLog.MarkAllSeen(); Refresh(); };

		void Refresh()
		{
			var all = ChangeLog.Load();
			var unseen = ChangeLog.UnseenIds(all);
			var from = period switch { "오늘" => DateTime.Today, "7일" => DateTime.Today.AddDays(-6), "30일" => DateTime.Today.AddDays(-29), _ => DateTime.MinValue };
			var rows = all.Where(r => r.Time >= from)
				.Where(r => who == Owners.All || r.Who == who)
				.Where(r => !onlyNew || unseen.Contains(r.Id))
				.Where(r => search == "" || $"{r.Summary} {r.Detail} {r.Device} {r.Label}".Contains(search, StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(r => r.Time).ToList();
			summary.Text = $"{rows.Count:N0}건" + (unseen.Count > 0 ? $" · 새로 받은 것 {unseen.Count}건" : "") + (rows.Count > 300 ? " (최근 300건만)" : "");
			list.Children.Clear();
			if (rows.Count == 0) { list.Add(Pad(Hint("조건에 맞는 변경 기록이 없어요."), 16, 20)); return; }
			foreach (var day in rows.Take(300).GroupBy(r => r.Time.Date))
			{
				list.Add(new Label { Text = day.Key.ToString("M월 d일 (ddd)"), FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Col("Text"), Margin = new Thickness(16, 12, 16, 4) });
				foreach (var r in day) list.Add(RowView(r, unseen.Contains(r.Id)));
			}
		}

		page = new VmPage("변경 기록", new object(), Refresh)
		{
			Content = new ScrollView
			{
				Content = Stack(
					Pad(ChipRow(Periods, () => period, p => period = p), 12, 8, 2),
					Pad(ChipRow(new[] { Owners.All, Owners.Husband, Owners.Wife }, () => who, w => who = w), 12, 2, 2),
					Pad(ChipRow(new[] { "모두", "새로 받은 것" }, () => onlyNew ? "새로 받은 것" : "모두", v => onlyNew = v != "모두"), 12, 2, 2),
					Pad(Box(searchEntry), 12, 4, 4),
					Pad(new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Children = { summary } }.Also(g => g.Add(seenBtn, 1)), 16, 4, 0),
					list,
					Pad(Hint("저장할 때마다 자동으로 남고, 동기화하면 PC·폰·맥의 기록이 모두 모여요."), 16, 12, 24))
			}
		};
		// 보이는 동안만 받기 (닫힌 화면이 정적 이벤트에 붙어 남지 않게)
		void OnLog() => MainThread.BeginInvokeOnMainThread(Refresh);
		page.Appearing += (_, _) => ChangeLog.Changed += OnLog;
		page.Disappearing += (_, _) => ChangeLog.Changed -= OnLog;
		return page;
	}

	private static View RowView(ChangeRecord r, bool isNew)
	{
		var color = r.Action switch { "추가" => "#12A26B", "삭제" => "#E5484D", "수정" => "#3D63DD", "동기화" => "#6B7280", _ => "#F39C12" };
		var badge = new Border
		{
			BackgroundColor = Color.FromArgb(color).WithAlpha(0.12f), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(6, 1), VerticalOptions = LayoutOptions.Start,
			Content = new Label { Text = r.Action, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(color) },
		};
		var text = new VerticalStackLayout { Spacing = 1 };
		text.Add(new Label { Text = r.Summary, FontSize = 14, TextColor = Col("Text") });
		if (r.Detail != "") text.Add(new Label { Text = r.Detail, FontSize = 12, TextColor = Col("Sub") });
		var who = r.Who is { Length: > 0 } w ? $"{w} · " : "";
		text.Add(new Label { Text = $"{r.Time:HH:mm} · {who}{r.Device} · {r.Area}" + (isNew ? "  · 새로" : ""), FontSize = 11.5, TextColor = isNew ? Color.FromArgb("#9A5B00") : Col("Sub") });
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 10 };
		g.Add(badge, 0); g.Add(text, 1);
		return new Border
		{
			BackgroundColor = isNew ? Color.FromArgb("#FFF8E1") : Colors.White, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Margin = new Thickness(12, 2), Padding = new Thickness(12, 10), Content = g,
		};
	}

	private static T Also<T>(this T v, Action<T> a) { a(v); return v; }
}
