using Foundation;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Sync;
using UIKit;

namespace HomeManager.Mobile;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	/// <summary>
	/// 맥: 앱을 끌 때(⌘Q, 메뉴 › 종료) PC처럼 올리기 동기화.
	/// 끄는 중이라 비동기로 기다릴 수 없어서, 최대 20초까지 이 자리에서 기다렸다가 끔
	/// </summary>
	public override void WillTerminate(UIApplication application)
	{
		try
		{
			var s = SyncSettings.Load();
			if (s.IsConfigured && s.AutoOnExit && (SyncCenter.IsRunning || App.HasLocalChanges(s)))
			{
				AppLog.Info("맥 앱 종료: 동기화 후 끔");
				var t = Task.Run(() => SyncCenter.RunAsync());
				if (!t.Wait(TimeSpan.FromSeconds(20))) AppLog.Warn("맥 앱 종료: 동기화가 20초 안에 안 끝나서 그냥 끔 (다음에 켤 때 다시 동기화)");
				else AppLog.Info($"맥 앱 종료 동기화: {t.Result.Message}");
			}
		}
		catch (Exception ex) { AppLog.Warn($"맥 앱 종료 동기화 실패: {ex.Message}"); }
		base.WillTerminate(application);
	}
}
