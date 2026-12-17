using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using HomeManager.Core.Services;
using HomeManager.Schedule.ViewModels;
using HomeManager.Shift;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;

namespace HomeManager.Mobile.Platforms.Android;

/// <summary>
/// 일정·근무 알림: 다음에 울릴 알림 하나만 AlarmManager에 걸어 두고, 울리면 그때 할 알림을 띄운 뒤 다음 것을 다시 검.
/// 일정·근무표를 저장할 때 · 앱을 켤 때 · 폰을 켤 때 다시 계산
/// </summary>
[BroadcastReceiver(Exported = false)]
public class ScheduleAlarm : BroadcastReceiver
{
	public const string ActionFire = "hm.alarm.fire";
	private const string Channel = "hm_schedule";
	private const string Prefs = "hm_alarm";

	public override void OnReceive(Context? context, Intent? intent)
	{
		if (context == null) return;
		try { Fire(context); } catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"알림 실패: {ex.Message}"); }
		try { CalWidget.Refresh(); AgendaWidget.Refresh(); } catch { }
	}

	private static DateTime Last(Context ctx)
	{
		var p = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!;
		var t = p.GetLong("last", 0);
		if (t == 0) { var now = DateTime.Now; SetLast(ctx, now); return now; }
		return new DateTime(t);
	}
	private static void SetLast(Context ctx, DateTime d) { var e = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!; e.PutLong("last", d.Ticks); e.Apply(); }

	/// <summary>from ~ to 사이 일정·근무 알림</summary>
	private static List<ScheduleLogic.Notice> Compute(DateTime from, DateTime to)
	{
		var sched = new LifeStore<ScheduleData>("schedule.json").Data;
		var shifts = new LifeStore<ShiftData>(ShiftLogic.FileName).Data;
		return ScheduleLogic.Notices(sched, from, to).Concat(ShiftLogic.Notices(shifts, from, to, shifts.Owner)).OrderBy(n => n.When).ToList();
	}

	private static void Fire(Context ctx)
	{
		var last = Last(ctx);
		var now = DateTime.Now.AddSeconds(30);
		// 폰이 꺼져 있었으면 지난 지 6시간 넘은 알림은 건너뜀
		var from = last < now.AddHours(-6) ? now.AddHours(-6) : last;
		foreach (var n in Compute(from, now)) Show(ctx, n);
		SetLast(ctx, now);
		Reschedule(ctx);
	}

	private static void EnsureChannel(Context ctx)
	{
		if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
		var nm = (NotificationManager)ctx.GetSystemService(Context.NotificationService)!;
		if (nm.GetNotificationChannel(Channel) != null) return;
		var ch = new NotificationChannel(Channel, "일정·근무 알림", NotificationImportance.High) { Description = "일정 시작 전, 며칠 전 알림과 출근 알림" };
		ch.EnableVibration(true);
		nm.CreateNotificationChannel(ch);
	}

	private static void Show(Context ctx, ScheduleLogic.Notice n)
	{
		EnsureChannel(ctx);
		var k = n.Key.Split(':');
		var date = "";
		if (k[0] == "shift" && k.Length > 1) date = k[1];
		else if (k.Length >= 2 && DateTime.TryParseExact(k[1], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d)) date = d.ToString("yyyy-MM-dd");
		var open = new Intent(ctx, typeof(MainActivity));
		open.SetAction("hm.notify." + n.Key);
		open.PutExtra(HomeWidget.ExtraAction, HomeWidget.ActionSchedule + (date == "" ? "" : ":" + date));
		open.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
		var pi = PendingIntent.GetActivity(ctx, n.Key.GetHashCode(), open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
		var b = new NotificationCompat.Builder(ctx, Channel)
			.SetSmallIcon(Resource.Mipmap.appicon)
			.SetContentTitle(n.Title)
			.SetContentText(n.Body)
			.SetPriority(NotificationCompat.PriorityHigh)
			.SetCategory(NotificationCompat.CategoryReminder)
			.SetAutoCancel(true)
			.SetContentIntent(pi);
		NotificationManagerCompat.From(ctx).Notify(n.Key.GetHashCode(), b.Build());
	}

	/// <summary>다음 알림 하나를 걸어 둠 (35일 안에 없으면 아무것도 안 검)</summary>
	public static void Reschedule(Context? ctx = null)
	{
		try
		{
			ctx ??= global::Android.App.Application.Context;
			var now = DateTime.Now;
			var last = Last(ctx);
			var from = last > now ? last : now;
			var next = Compute(from, now.AddDays(35)).FirstOrDefault();
			var am = (AlarmManager)ctx.GetSystemService(Context.AlarmService)!;
			var i = new Intent(ctx, typeof(ScheduleAlarm)); i.SetAction(ActionFire);
			var pi = PendingIntent.GetBroadcast(ctx, 7001, i, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
			am.Cancel(pi);
			if (next == null) return;
			var ms = (long)(next.When.ToUniversalTime() - DateTime.UnixEpoch).TotalMilliseconds;
			if (Build.VERSION.SdkInt >= BuildVersionCodes.S && !am.CanScheduleExactAlarms())
				am.SetAndAllowWhileIdle(AlarmType.RtcWakeup, ms, pi);
			else
				am.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, ms, pi);
		}
		catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"알림 예약 실패: {ex.Message}"); }
	}
}

/// <summary>폰을 다시 켜면 알림 다시 걸기</summary>
[BroadcastReceiver(Exported = true, Enabled = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, "android.intent.action.MY_PACKAGE_REPLACED" })]
public class ScheduleBoot : BroadcastReceiver
{
	public override void OnReceive(Context? context, Intent? intent)
	{
		if (context == null) return;
		ScheduleAlarm.Reschedule(context);
	}
}
