using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥: 변경 기록 창 — 누가·언제·어느 기기에서·무엇을 추가/수정/삭제했는지 (changes.json, 동기화로 PC·폰·맥이 공유).
/// 다른 기기에서 한 변경 중 아직 안 본 것은 노란 바탕 + "새로" 표시. PC(WPF)도 같은 모양으로 맞출 것
/// </summary>
public static class ChangeLogDesk
{
	private static readonly string[] Periods = { "오늘", "7일", "30일", "전체" };

	public static Page Create()
	{
		string period = "7일", who = Owners.All, area = "전체", search = "";
		bool onlyNew = false;
		DK.DPage? page = null;

		var summary = DK.T("", 13, true);
		var (tableView, fill) = DK.Table(new List<DK.Col>
		{
			new("", "54", o => NewMark((Row)o)),
			DK.TextCol("시간", "130", o => { var t = ((Row)o).R.Time; return $"{t.Month}/{t.Day} ({t:ddd}) {t:HH:mm}"; }),
			new("누가", "70", o => ((Row)o).R.Who is { Length: > 0 } w ? DK.OwnerBadge(w) : DK.T("-", 12, false, DK.Sub)),
			DK.TextCol("기기", "170", o => ((Row)o).R.Device, color: _ => DK.Sub),
			DK.TextCol("구분", "70", o => ((Row)o).R.Area),
			new("작업", "64", o => ActionBadge(((Row)o).R.Action)),
			new("내용", "*", o => Content(((Row)o).R)),
		}, empty: "조건에 맞는 변경 기록이 없어요.");

		var areaPicker = new Picker { FontSize = 13, WidthRequest = 110, TextColor = DK.Text };
		areaPicker.SelectedIndexChanged += (_, _) => { if (areaPicker.SelectedItem is string s && s != area) { area = s; Refresh(); } };

		var searchEntry = new Entry { Placeholder = "검색 (내용·기기)", FontSize = 13, WidthRequest = 220, TextColor = DK.Text };
		searchEntry.TextChanged += (_, e) => { search = e.NewTextValue?.Trim() ?? ""; Refresh(); };

		var (periodSeg, _) = DK.Seg(Periods, period, p => { period = p; Refresh(); });
		var (whoSeg, _) = DK.Seg(new[] { Owners.All, Owners.Husband, Owners.Wife }, who, w => { who = w; Refresh(); });
		var (newSeg, _) = DK.Seg(new[] { "모두", "새로 받은 것" }, "모두", v => { onlyNew = v != "모두"; Refresh(); });
		var markSeen = DK.SecondaryButton("모두 확인함", () => { ChangeLog.MarkAllSeen(); Refresh(); });

		var filters = DK.Card(DK.Stack(10,
			DK.Row(18, Labeled("기간", periodSeg), Labeled("사람", whoSeg), Labeled("구분", DK.Input(areaPicker))),
			DK.Row(18, Labeled("검색", DK.Input(searchEntry)), Labeled("보기", newSeg))), 14);

		var head = DK.Cols("*,Auto", 12, summary, markSeen);
		head.Margin = new Thickness(0, 14, 0, 8);
		var help = DK.SubText("저장할 때마다 자동으로 남고, 동기화하면 PC·폰·맥의 기록이 모두 모여요. 최근 400일 / 5,000건까지 보관해요.");
		help.Margin = new Thickness(0, 10, 0, 0);

		var root = new ScrollView
		{
			Content = DK.Stack(0, filters, head, DK.Card(tableView, 0), help),
		};

		void Refresh()
		{
			var all = ChangeLog.Load();
			var unseen = ChangeLog.UnseenIds(all);
			var areas = new[] { "전체" }.Concat(all.Select(r => r.Area).Where(a => a != "").Distinct().OrderBy(a => a)).ToList();
			if (!areaPicker.ItemsSource?.Cast<string>().SequenceEqual(areas) ?? true)
			{
				areaPicker.ItemsSource = areas;
				areaPicker.SelectedItem = areas.Contains(area) ? area : "전체";
			}
			var from = period switch { "오늘" => DateTime.Today, "7일" => DateTime.Today.AddDays(-6), "30일" => DateTime.Today.AddDays(-29), _ => DateTime.MinValue };
			var rows = all.Where(r => r.Time >= from)
				.Where(r => who == Owners.All || r.Who == who)
				.Where(r => area == "전체" || r.Area == area)
				.Where(r => !onlyNew || unseen.Contains(r.Id))
				.Where(r => search == "" || $"{r.Summary} {r.Detail} {r.Device} {r.Label}".Contains(search, StringComparison.OrdinalIgnoreCase))
				.OrderByDescending(r => r.Time)
				.Select(r => new Row(r, unseen.Contains(r.Id)))
				.ToList();
			var shown = rows.Take(200).ToList();
			summary.Text = $"{rows.Count:N0}건" + (unseen.Count > 0 ? $"  ·  새로 받은 것 {unseen.Count}건" : "") + (rows.Count > 200 ? "  (최근 200건만 표시 — 기간·검색으로 좁혀 보세요)" : "");
			fill(shown);
		}

		page = new DK.DPage("변경 기록", Refresh) { Content = root };
		// 보이는 동안만 다시 그리기 (숨어 있을 때 저장마다 200줄 표를 새로 그리지 않게)
		void OnLog() => MainThread.BeginInvokeOnMainThread(Refresh);
		page.Appearing += (_, _) => ChangeLog.Changed += OnLog;
		page.Disappearing += (_, _) => ChangeLog.Changed -= OnLog;
		return page;
	}

	private record Row(ChangeRecord R, bool IsNew);

	private static View Labeled(string label, View v) => DK.Stack(4, DK.T(label, 12, false, DK.Sub), v);

	private static View NewMark(Row r) => r.IsNew
		? new Border
		{
			BackgroundColor = Color.FromArgb("#FFF1C2"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
			Padding = new Thickness(6, 1), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = "새로", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#9A5B00") },
		}
		: new ContentView();

	public static Color ActionColor(string action) => action switch
	{
		"추가" => DK.Income, "삭제" => DK.Expense, "수정" => DK.Primary, "동기화" => DK.Sub, _ => DK.Warning,
	};

	private static View ActionBadge(string action) => new Border
	{
		BackgroundColor = ActionColor(action).WithAlpha(0.12f), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
		Padding = new Thickness(7, 2), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center,
		Content = new Label { Text = action, FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = ActionColor(action) },
	};

	private static View Content(ChangeRecord r)
	{
		var s = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Padding = new Thickness(0, 6) };
		s.Add(new Label { Text = r.Summary, FontSize = 13, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation });
		if (r.Detail != "") s.Add(new Label { Text = r.Detail, FontSize = 12, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation });
		return s;
	}
}
