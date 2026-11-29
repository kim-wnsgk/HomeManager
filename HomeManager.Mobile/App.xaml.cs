using HomeManager.Core.Sync;
using HomeManager.Mobile.Services;

namespace HomeManager.Mobile;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		UserAppTheme = AppTheme.Light;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var w = new Window(new AppShell());
		// 켜질 때·다시 열 때 받아오기, 화면을 벗어날 때 올리기 (PC의 켤 때/끌 때 자동 동기화와 같음). 맥은 ⌘Q로 끌 때도 올림(AppDelegate)
		w.Created += async (_, _) => { await AppState.AutoSyncAsync(); await MobileUpdater.CheckOnStartAsync(); };
		w.Resumed += async (_, _) => await AppState.AutoSyncAsync();
		w.Stopped += async (_, _) =>
		{
			var s = SyncSettings.Load();
			if (s.IsConfigured && s.AutoOnExit && HasLocalChanges(s)) await AppState.SyncAsync(quiet: true);
		};
		return w;
	}

	/// <summary>마지막 동기화 뒤에 이 기기에서 저장한 게 있는지 (맥은 끌 때 AppDelegate.WillTerminate에서도 씀)</summary>
	internal static bool HasLocalChanges(SyncSettings s)
	{
		if (s.LastSync is not { } last) return true;
		var folder = HomeManager.Core.Services.LifeStore<object>.Folder;
		return GitHubSync.Files.Any(f => { var p = Path.Combine(folder, f); return File.Exists(p) && File.GetLastWriteTime(p) > last; });
	}
}
