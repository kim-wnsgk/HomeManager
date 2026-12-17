using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Schedule.ViewModels;
using HomeManager.Shift;
using AColor = Android.Graphics.Color;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;

namespace HomeManager.Mobile.Platforms.Android;

/// <summary>위젯 공통: 일정·근무표 읽기, 앱 열기</summary>
internal static class WidgetKit
{
	public static (ScheduleData S, ShiftData W) Load() =>
		(new LifeStore<ScheduleData>("schedule.json").Data, new LifeStore<ShiftData>(ShiftLogic.FileName).Data);

	/// <summary>앱을 열어 그날 일정으로 (date 비우면 오늘)</summary>
	public static PendingIntent Open(Context ctx, string tag, int code, DateTime? date = null, bool add = false)
	{
		var i = new Intent(ctx, typeof(MainActivity));
		i.SetAction($"hm.sched.{tag}.{code}");
		i.PutExtra(HomeWidget.ExtraAction, (add ? "schedadd" : HomeWidget.ActionSchedule) + (date is { } d ? ":" + d.ToString("yyyy-MM-dd") : ""));
		i.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
		return PendingIntent.GetActivity(ctx, code, i, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
	}

	public static AColor C(string hex) => AColor.ParseColor(hex.Length == 7 ? "#FF" + hex[1..] : hex);

	public static void Span(SpannableStringBuilder sb, string text, Java.Lang.Object what)
	{
		var s = sb.Length();
		sb.Append(text);
		sb.SetSpan(what, s, sb.Length(), SpanTypes.ExclusiveExclusive);
	}
	public static void Span(SpannableStringBuilder sb, string text, params Java.Lang.Object[] whats)
	{
		var s = sb.Length();
		sb.Append(text);
		foreach (var w in whats) sb.SetSpan(w, s, sb.Length(), SpanTypes.ExclusiveExclusive);
	}
}

/// <summary>
/// 달력 위젯 (4×4): ‹ 2026년 12월 › · 칸마다 날짜 + 근무(D·E·N 색 글자) + 전날 나이트 퇴근(🌙~07:30) + 일정 제목.
/// 날짜를 누르면 앱의 그날 일정, ‹ › 로 달 넘기기, ＋ 로 새 일정
/// </summary>
[BroadcastReceiver(Label = "우리 달력 · 근무표", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate, ActionMove })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/hm_cal_widget_info")]
public class CalWidget : AppWidgetProvider
{
	public const string ActionMove = "hm.calwidget.move";
	private const string Prefs = "hm_calwidget";

	public override void OnReceive(Context? context, Intent? intent)
	{
		if (context != null && intent?.Action == ActionMove)
		{
			var p = context.GetSharedPreferences(Prefs, FileCreationMode.Private)!;
			var off = intent.GetIntExtra("delta", 0) == 0 ? 0 : p.GetInt("offset", 0) + intent.GetIntExtra("delta", 0);
			p.Edit()!.PutInt("offset", Math.Clamp(off, -24, 24))!.Apply();
			Refresh();
			return;
		}
		base.OnReceive(context, intent);
	}

	public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids)
	{
		if (context == null || manager == null || ids == null) return;
		RemoteViews v;
		try { v = Build(context); } catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"달력 위젯 실패: {ex.Message}"); return; }
		foreach (var id in ids) manager.UpdateAppWidget(id, v);
	}

	public static void Refresh()
	{
		try
		{
			var ctx = global::Android.App.Application.Context;
			var mgr = AppWidgetManager.GetInstance(ctx);
			var ids = mgr?.GetAppWidgetIds(new ComponentName(ctx, Java.Lang.Class.FromType(typeof(CalWidget))));
			if (mgr == null || ids == null || ids.Length == 0) return;
			var v = Build(ctx);
			foreach (var id in ids) mgr.UpdateAppWidget(id, v);
		}
		catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"달력 위젯 갱신 실패: {ex.Message}"); }
	}

	private static PendingIntent Move(Context ctx, int delta)
	{
		var i = new Intent(ctx, typeof(CalWidget));
		i.SetAction(ActionMove);
		i.PutExtra("delta", delta);
		return PendingIntent.GetBroadcast(ctx, 7100 + delta + 10, i, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
	}

	private static RemoteViews Build(Context ctx)
	{
		var pkg = ctx.PackageName;
		var (sched, shifts) = WidgetKit.Load();
		var today = DateTime.Today;
		var off = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.GetInt("offset", 0);
		var month = new DateTime(today.Year, today.Month, 1).AddMonths(off);
		var v = new RemoteViews(pkg, Resource.Layout.hm_cal_widget);
		v.SetTextViewText(Resource.Id.cw_title, month.ToString("yyyy년 M월") + (off == 0 ? "" : "  · 오늘로"));
		var now = shifts.Days.Count == 0 ? "" : ShiftLogic.NowText(shifts, DateTime.Now, shifts.Owner);
		v.SetTextViewText(Resource.Id.cw_shift, now);
		v.SetViewVisibility(Resource.Id.cw_shift, now == "" ? global::Android.Views.ViewStates.Gone : global::Android.Views.ViewStates.Visible);

		var start = month.AddDays(-(int)month.DayOfWeek);
		var weeks = (int)Math.Ceiling(((int)month.DayOfWeek + DateTime.DaysInMonth(month.Year, month.Month)) / 7.0);
		var occ = ScheduleLogic.Expand(sched.Items, start, start.AddDays(weeks * 7)).Where(o => !o.IsDone).ToList();
		int[] ids = { Resource.Id.k0, Resource.Id.k1, Resource.Id.k2, Resource.Id.k3, Resource.Id.k4, Resource.Id.k5, Resource.Id.k6 };
		v.RemoveAllViews(Resource.Id.cw_grid);
		for (int w = 0; w < weeks; w++)
		{
			var row = new RemoteViews(pkg, Resource.Layout.hm_cal_row);
			for (int k = 0; k < 7; k++)
			{
				var d = start.AddDays(w * 7 + k);
				var on = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
				row.SetTextViewText(ids[k], Cell(d, d.Month == month.Month, on, ShiftLogic.On(shifts, d), ShiftLogic.CarryIn(shifts, d)));
				row.SetInt(ids[k], "setBackgroundResource", d == today ? Resource.Drawable.hm_widget_today : Resource.Drawable.hm_widget_cell);
				row.SetOnClickPendingIntent(ids[k], WidgetKit.Open(ctx, "cal", 8000 + w * 7 + k, d));
			}
			v.AddView(Resource.Id.cw_grid, row);
		}
		v.SetOnClickPendingIntent(Resource.Id.cw_prev, Move(ctx, -1));
		v.SetOnClickPendingIntent(Resource.Id.cw_next, Move(ctx, 1));
		v.SetOnClickPendingIntent(Resource.Id.cw_title, Move(ctx, 0));
		v.SetOnClickPendingIntent(Resource.Id.cw_add, WidgetKit.Open(ctx, "caladd", 8100, today, add: true));
		return v;
	}

	/// <summary>"17 [N]\n🌙~07:30\n치과" — 근무 글자는 근무 색 바탕 흰 글자</summary>
	private static SpannableStringBuilder Cell(DateTime d, bool inMonth, List<Occurrence> on, ShiftInfo? sh, ShiftInfo? carry)
	{
		var sb = new SpannableStringBuilder();
		var hol = KoreanHolidays.Name(d);
		var dayCol = !inMonth ? "#FFC4C9D2" : d.DayOfWeek == DayOfWeek.Sunday || hol != null ? "#FFE5484D" : d.DayOfWeek == DayOfWeek.Saturday ? "#FF3D63DD" : "#FF1F2937";
		WidgetKit.Span(sb, d.Day.ToString(), new ForegroundColorSpan(WidgetKit.C(dayCol)), new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold));
		if (sh != null)
		{
			sb.Append(" ");
			WidgetKit.Span(sb, $" {sh.Type.Code} ", new BackgroundColorSpan(WidgetKit.C(inMonth ? sh.Type.Color : "#C4C9D2")), new ForegroundColorSpan(AColor.White),
				new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), new RelativeSizeSpan(0.82f));
		}
		if (carry != null && inMonth)
		{
			sb.Append("\n");
			WidgetKit.Span(sb, $"🌙~{carry.Type.End}", new ForegroundColorSpan(WidgetKit.C(carry.Type.Color)), new RelativeSizeSpan(0.78f));
		}
		foreach (var o in on.Take(carry != null ? 1 : 2))
		{
			sb.Append("\n");
			var t = o.Title.Length > 5 ? o.Title[..5] : o.Title;
			WidgetKit.Span(sb, t, new ForegroundColorSpan(WidgetKit.C(inMonth ? o.Color : "#C4C9D2")), new RelativeSizeSpan(0.82f));
		}
		if (on.Count == 0 && hol != null && inMonth)
		{
			sb.Append("\n");
			WidgetKit.Span(sb, hol.Length > 4 ? hol[..4] : hol, new ForegroundColorSpan(WidgetKit.C("#FFE5484D")), new RelativeSizeSpan(0.78f));
		}
		return sb;
	}
}

/// <summary>
/// 오늘 일정 위젯 (4×2): 12월 17일 목요일 · 지금 근무 · 오늘·내일·다가오는 일정 · 고정한 D-day
/// </summary>
[BroadcastReceiver(Label = "오늘 일정 · D-day", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/hm_agenda_widget_info")]
public class AgendaWidget : AppWidgetProvider
{
	public override void OnUpdate(Context? context, AppWidgetManager? manager, int[]? ids)
	{
		if (context == null || manager == null || ids == null) return;
		RemoteViews v;
		try { v = Build(context); } catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"일정 위젯 실패: {ex.Message}"); return; }
		foreach (var id in ids) manager.UpdateAppWidget(id, v);
	}

	public static void Refresh()
	{
		try
		{
			var ctx = global::Android.App.Application.Context;
			var mgr = AppWidgetManager.GetInstance(ctx);
			var ids = mgr?.GetAppWidgetIds(new ComponentName(ctx, Java.Lang.Class.FromType(typeof(AgendaWidget))));
			if (mgr == null || ids == null || ids.Length == 0) return;
			var v = Build(ctx);
			foreach (var id in ids) mgr.UpdateAppWidget(id, v);
		}
		catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"일정 위젯 갱신 실패: {ex.Message}"); }
	}

	private static RemoteViews Build(Context ctx)
	{
		var (sched, shifts) = WidgetKit.Load();
		var today = DateTime.Today;
		var v = new RemoteViews(ctx.PackageName, Resource.Layout.hm_agenda_widget);
		v.SetTextViewText(Resource.Id.aw_date, today.ToString("M월 d일 dddd") + (KoreanHolidays.Name(today) is { } h ? $" · {h}" : ""));
		var now = shifts.Days.Count == 0 ? "" : ShiftLogic.NowText(shifts, DateTime.Now, shifts.Owner);
		v.SetTextViewText(Resource.Id.aw_shift, now);
		v.SetViewVisibility(Resource.Id.aw_shift, now == "" ? global::Android.Views.ViewStates.Gone : global::Android.Views.ViewStates.Visible);

		var sb = new SpannableStringBuilder();
		var occ = ScheduleLogic.Expand(sched.Items, today, today.AddDays(14)).Where(o => !o.IsDone && o.End >= today)
			.OrderBy(o => o.Start < today ? today : o.Start).ThenBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).Take(6).ToList();
		DateTime? lastDay = null;
		foreach (var o in occ)
		{
			var day = o.Start < today ? today : o.Start;
			if (day != lastDay)
			{
				if (sb.Length() > 0) sb.Append("\n");
				var label = day == today ? "오늘" : day == today.AddDays(1) ? "내일" : day.ToString("M.d (ddd)");
				WidgetKit.Span(sb, label + "  ", new ForegroundColorSpan(WidgetKit.C(day == today ? "#FF3D63DD" : "#FF6B7280")), new StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), new RelativeSizeSpan(0.9f));
				lastDay = day;
			}
			else sb.Append("\n      ");
			WidgetKit.Span(sb, "● ", new ForegroundColorSpan(WidgetKit.C(o.Color)));
			if (!o.Item.IsAllDay) WidgetKit.Span(sb, o.Item.StartTime + " ", new ForegroundColorSpan(WidgetKit.C("#FF6B7280")));
			sb.Append(o.Title);
		}
		if (occ.Count == 0) WidgetKit.Span(sb, "2주 안에 일정이 없어요 · ＋로 추가", new ForegroundColorSpan(WidgetKit.C("#FF9CA3AF")));
		v.SetTextViewText(Resource.Id.aw_list, sb);

		var dd = ScheduleLogic.DDays(sched, today).Take(2).Select(r => $"📌 {r.Title} {r.Text}").ToList();
		v.SetTextViewText(Resource.Id.aw_dday, string.Join("   ", dd));
		v.SetViewVisibility(Resource.Id.aw_dday, dd.Count == 0 ? global::Android.Views.ViewStates.Gone : global::Android.Views.ViewStates.Visible);
		v.SetOnClickPendingIntent(Resource.Id.aw_root, WidgetKit.Open(ctx, "agenda", 8200, today));
		v.SetOnClickPendingIntent(Resource.Id.aw_add, WidgetKit.Open(ctx, "agendaadd", 8201, today, add: true));
		return v;
	}
}
