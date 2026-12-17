using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using HomeManager.Mobile.Platforms.Android;

namespace HomeManager.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		FromWidget(Intent);
		// 일정·근무 알림 다시 걸기 (앱 업데이트·데이터 동기화 뒤에도 맞게)
		Task.Run(() => ScheduleAlarm.Reschedule(this));
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		FromWidget(intent);
	}

	protected override void OnPause()
	{
		base.OnPause();
		// 앱에서 나갈 때 위젯 숫자 맞추기
		HomeWidget.Refresh();
		CalWidget.Refresh();
		AgendaWidget.Refresh();
		Task.Run(() => ScheduleAlarm.Reschedule(this));   // 동기화로 받은 일정도 알림에
	}

	/// <summary>홈 화면 위젯 버튼으로 열렸으면 내역 추가 / 영수증</summary>
	private static void FromWidget(Intent? intent)
	{
		var act = intent?.GetStringExtra(HomeWidget.ExtraAction);
		if (string.IsNullOrEmpty(act)) return;
		intent!.RemoveExtra(HomeWidget.ExtraAction);   // 화면 돌리기 등으로 다시 만들어질 때 또 열리지 않게
		HomeWidget.Pending = act;
		_ = HomeWidget.RunPendingAsync();
	}
}
