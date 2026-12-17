using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using HomeManager.Core.Services;
using HomeManager.Schedule.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.Text.Json;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;

namespace HomeManager.Mobile.Platforms.Android;

/// <summary>
/// 폰 홈 화면 위젯: 이번 달 지출(오늘·예산) + 이번 달 달력(일정 표시) + 다가오는 일정 + [내역] [영수증] [일정] 버튼.
/// 앱이 저장할 때·나갈 때·안드로이드가 갱신을 부를 때 가계부·일정 파일로 계산해서 그림.
/// 계산이 안 되면 마지막으로 그린 값(SharedPreferences)을 씀
/// </summary>
[BroadcastReceiver(Label = "우리집 가계부·달력", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/hm_widget_info")]
public class HomeWidget : AppWidgetProvider
{
	private const string Prefs = "hm_widget";
	public const string ExtraAction = "hm_widget_action";
	public const string ActionAdd = "add";
	public const string ActionReceipt = "receipt";
	public const string ActionSchedule = "schedule";

	/// <summary>위젯에 그릴 내용</summary>
	public sealed class Model
	{
		public string Title { get; set; } = "이번 달 지출";
		public string Amount { get; set; } = "-";
		public string Sub { get; set; } = "";
		public string Month { get; set; } = "";
		public List<Cell> Cells { get; set; } = new();
		public string Next { get; set; } = "";
	}
	public sealed class Cell
	{
		public int Day { get; set; }
		public bool InMonth { get; set; }
		public bool Today { get; set; }
		public int Dow { get; set; }
		public string Label { get; set; } = "";
		public string Color { get; set; } = "";
		public int More { get; set; }
		public bool Holiday { get; set; }
	}

	public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids)
	{
		if (context == null || manager == null || ids == null) return;
		var m = Compute() ?? Saved(context);
		foreach (var id in ids) manager.UpdateAppWidget(id, Build(context, m));
	}

	// ── 계산 ──
	private static Model? Compute()
	{
		try
		{
			var today = DateTime.Today;
			var m = Money(LedgerStore.Instance, today);
			var sched = new LifeStore<ScheduleData>("schedule.json").Data;
			Calendar(m, sched, today);
			return m;
		}
		catch (Exception ex)
		{
			HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"위젯 계산 실패: {ex.Message}");
			return null;
		}
	}

	/// <summary>이번 달 지출 · 오늘 · 예산 (가족 전체)</summary>
	public static Model Money(LedgerStore store, DateTime today)
	{
		var from = new DateTime(today.Year, today.Month, 1);
		var to = from.AddMonths(1).AddDays(-1);
		var month = store.Query(from, to, Owners.All).Where(e => e.Type == EntryTypes.Expense).ToList();
		var spent = month.Sum(e => e.Amount);
		var todaySpent = month.Where(e => e.Date.Date == today.Date).Sum(e => e.Amount);
		var parts = new List<string> { $"오늘 {todaySpent:N0}원" };
		var budget = store.Data.Budgets.FirstOrDefault(b => b.Owner == Owners.All && b.Category == "전체" && b.Amount > 0);
		if (budget != null)
		{
			var left = budget.Amount - spent;
			parts.Add(left >= 0 ? $"예산 {left:N0}원 남음" : $"예산 {-left:N0}원 넘음");
		}
		return new Model { Title = $"{today:M월} 지출 · {DateTime.Now:HH:mm}", Amount = $"{spent:N0}원", Sub = string.Join("\n", parts) };
	}

	/// <summary>이번 달 달력 칸 (일정 첫 줄 제목 + 더 있으면 +n) + 다가오는 일정 3개</summary>
	public static void Calendar(Model m, ScheduleData sched, DateTime today)
	{
		var first = new DateTime(today.Year, today.Month, 1);
		var start = first.AddDays(-(int)first.DayOfWeek);
		var days = DateTime.DaysInMonth(today.Year, today.Month);
		var weeks = (int)Math.Ceiling(((int)first.DayOfWeek + days) / 7.0);
		var end = start.AddDays(weeks * 7 - 1);
		var occ = ScheduleLogic.Expand(sched.Items, start, end).Where(o => !o.IsDone).ToList();
		m.Month = $"{today:yyyy년 M월} 일정";
		m.Cells = Enumerable.Range(0, weeks * 7).Select(i =>
		{
			var d = start.AddDays(i);
			var on = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
			var hol = HomeManager.Core.Helpers.KoreanHolidays.Name(d);
			// 일정이 없으면 공휴일 이름 (앱 달력과 같음)
			return new Cell
			{
				Day = d.Day, InMonth = d.Month == today.Month, Today = d == today, Dow = (int)d.DayOfWeek, Holiday = hol != null,
				Label = on.FirstOrDefault()?.Title ?? hol ?? "", Color = on.FirstOrDefault()?.Color ?? (hol != null ? "#E5484D" : ""), More = Math.Max(0, on.Count - 1),
			};
		}).ToList();
		var next = ScheduleLogic.Expand(sched.Items, today, today.AddDays(60)).Where(o => !o.IsDone && o.End >= today)
			.OrderBy(o => o.Start).ThenBy(o => o.Item.StartTime).Take(3)
			.Select(o => $"{o.DDay}  {o.Title} · {o.Start:M.d (ddd)}" + (o.Item.IsAllDay ? "" : $" {o.Item.StartTime}")).ToList();
		m.Next = next.Count == 0 ? "다가오는 일정이 없어요" : string.Join("\n", next);
	}

	// ── 그리기 ──
	private static Model Saved(Context ctx)
	{
		try
		{
			var json = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.GetString("model", null);
			if (!string.IsNullOrEmpty(json) && JsonSerializer.Deserialize<Model>(json) is { } m) return m;
		}
		catch { }
		return new Model { Sub = "앱을 한 번 열면 채워져요" };
	}

	private static RemoteViews Build(Context ctx, Model m)
	{
		var pkg = ctx.PackageName;
		var v = new RemoteViews(pkg, Resource.Layout.hm_widget);
		v.SetTextViewText(Resource.Id.w_title, m.Title);
		v.SetTextViewText(Resource.Id.w_amount, m.Amount);
		v.SetTextViewText(Resource.Id.w_sub, m.Sub);
		v.SetTextViewText(Resource.Id.w_month, m.Month);
		v.SetTextViewText(Resource.Id.w_next, m.Next);

		int[] cellIds = { Resource.Id.c0, Resource.Id.c1, Resource.Id.c2, Resource.Id.c3, Resource.Id.c4, Resource.Id.c5, Resource.Id.c6 };
		v.RemoveAllViews(Resource.Id.w_cal);
		for (int w = 0; w * 7 < m.Cells.Count; w++)
		{
			var row = new RemoteViews(pkg, Resource.Layout.hm_widget_row);
			for (int k = 0; k < 7 && w * 7 + k < m.Cells.Count; k++)
			{
				var c = m.Cells[w * 7 + k];
				var id = cellIds[k];
				row.SetTextViewText(id, CellText(c));
				row.SetInt(id, "setBackgroundResource", c.Today ? Resource.Drawable.hm_widget_today : Resource.Drawable.hm_widget_cell);
			}
			v.AddView(Resource.Id.w_cal, row);
		}

		v.SetOnClickPendingIntent(Resource.Id.w_money, Launch(ctx, "", 0));
		v.SetOnClickPendingIntent(Resource.Id.w_calbox, Launch(ctx, ActionSchedule, 3));
		v.SetOnClickPendingIntent(Resource.Id.w_add, Launch(ctx, ActionAdd, 1));
		v.SetOnClickPendingIntent(Resource.Id.w_receipt, Launch(ctx, ActionReceipt, 2));
		v.SetOnClickPendingIntent(Resource.Id.w_sched, Launch(ctx, ActionSchedule, 4));
		return v;
	}

	/// <summary>날짜 숫자(일요일 빨강·토요일 파랑·다른 달 흐리게) + 일정 제목(일정 색)</summary>
	private static SpannableString CellText(Cell c)
	{
		var day = c.Day.ToString();
		var label = c.Label == "" ? "" : (c.Label.Length > 4 ? c.Label[..4] : c.Label) + (c.More > 0 ? $"+{c.More}" : "");
		var s = new SpannableString(label == "" ? day : day + "\n" + label);
		var dayColor = !c.InMonth ? "#FFC4C9D2" : c.Dow == 0 || c.Holiday ? "#FFE5484D" : c.Dow == 6 ? "#FF3D63DD" : "#FF1F2937";
		s.SetSpan(new ForegroundColorSpan(global::Android.Graphics.Color.ParseColor(dayColor)), 0, day.Length, SpanTypes.ExclusiveExclusive);
		if (c.Today) s.SetSpan(new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), 0, day.Length, SpanTypes.ExclusiveExclusive);
		if (label != "")
		{
			var col = string.IsNullOrEmpty(c.Color) ? "#FF8B6BD9" : c.Color;
			if (!c.InMonth) col = "#FFC4C9D2";
			s.SetSpan(new ForegroundColorSpan(global::Android.Graphics.Color.ParseColor(col)), day.Length + 1, s.Length(), SpanTypes.ExclusiveExclusive);
			s.SetSpan(new RelativeSizeSpan(0.82f), day.Length + 1, s.Length(), SpanTypes.ExclusiveExclusive);
		}
		return s;
	}

	private static PendingIntent Launch(Context ctx, string action, int code)
	{
		var i = new Intent(ctx, typeof(MainActivity));
		i.SetAction("hm.widget." + (action == "" ? "open" : action));
		i.PutExtra(ExtraAction, action);
		i.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
		return PendingIntent.GetActivity(ctx, code, i, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
	}

	/// <summary>지금 가계부·일정으로 다시 계산해 모든 위젯에 반영 (앱에서 부름)</summary>
	public static void Refresh()
	{
		try
		{
			var ctx = global::Android.App.Application.Context;
			var mgr = AppWidgetManager.GetInstance(ctx);
			var ids = mgr?.GetAppWidgetIds(new ComponentName(ctx, Java.Lang.Class.FromType(typeof(HomeWidget))));
			var m = Compute();
			if (m == null) return;
			var e = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!;
			e.PutString("model", JsonSerializer.Serialize(m));
			e.Apply();
			if (mgr == null || ids == null || ids.Length == 0) return;
			foreach (var id in ids) mgr.UpdateAppWidget(id, Build(ctx, m));
		}
		catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"위젯 갱신 실패: {ex.Message}"); }
	}

	/// <summary>위젯 버튼으로 앱이 열렸을 때 할 일 (MainActivity에서 넘겨줌)</summary>
	public static string? Pending;

	/// <summary>앱 화면이 준비되면 내역 추가 창 / 영수증 고르기 / 일정을 엶</summary>
	public static async Task RunPendingAsync()
	{
		var act = Pending; Pending = null;
		if (string.IsNullOrEmpty(act)) return;
		// 처음 켜질 때는 첫 화면(Shell)이 다 뜰 때까지 기다림 (최대 15초) — 먼저 열면 Shell이 덮어써서 안 보임
		bool Ready() => Shell.Current?.CurrentPage is { } p && p.IsLoaded;
		var cold = !Ready();
		for (int i = 0; i < 150 && !Ready(); i++) await Task.Delay(100);
		await Task.Delay(cold ? 1200 : 200);
		await MainThread.InvokeOnMainThreadAsync(async () =>
		{
			var owner = HomeManager.Mobile.Services.AppState.Me;
			if (act == ActionAdd)
				await HomeManager.Mobile.Pages.EntryPage.OpenAsync(new HomeManager.Mobile.ViewModels.EntryEditorVM(null, DateTime.Today, owner));
			else if (act == ActionReceipt)
				await HomeManager.Mobile.Services.ReceiptFlow.StartAsync(owner);
			else if (act.StartsWith(ActionSchedule) || act.StartsWith("schedadd"))
			{
				// "schedule:2026-12-17" → 그날 일정, "schedadd:..." → 그날 새 일정
				DateTime? day = act.Split(':') is { Length: 2 } p && DateTime.TryParse(p[1], out var d) ? d : null;
				var page = HomeManager.Mobile.Pages.SchedulePage.Create(day);
				await HomeManager.Mobile.Services.Nav.Push(page);
				if (act.StartsWith("schedadd") && page.BindingContext is HomeManager.Mobile.Pages.ScheduleVM vm)
					await HomeManager.Mobile.Services.Nav.Push(HomeManager.Mobile.Pages.ScheduleEditPage.Create(vm, null, day ?? DateTime.Today));
			}
		});
	}
}
