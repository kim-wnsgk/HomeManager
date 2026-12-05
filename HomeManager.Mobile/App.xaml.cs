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
		// 켜질 때·다시 열 때 받아오기, 화면을 벗어날 때 올리기 (PC의 켤 때/끌 때 자동 동기화와 같음)
		// 받아온 다음에 "빠져나갔나요?" 물어봄 (다른 기기에서 이미 추가한 건 안 물음)
		w.Created += async (_, _) => { await AppState.AutoSyncAsync(); await Pages.DueRecurringPage.ShowIfAnyAsync(); await MobileUpdater.CheckOnStartAsync(); };
		w.Resumed += async (_, _) => { await AppState.AutoSyncAsync(); await Pages.DueRecurringPage.ShowIfAnyAsync(); };
		w.Stopped += async (_, _) => await UploadIfChangedAsync();
		if (Desktop.IsDesktop)
		{
			// 맥: 끌 때(⌘Q)는 macOS가 통신을 기다려 주지 않아서, 바꾼 게 있으면 1분 안에 / 다른 앱으로 넘어갈 때 올림
			w.Deactivated += async (_, _) => await UploadIfChangedAsync();
			Dispatcher.StartTimer(TimeSpan.FromMinutes(1), () => { _ = UploadIfChangedAsync(); return true; });
		}
		return w;
	}

	/// <summary>'끌 때 자동 동기화'가 켜져 있고 마지막 동기화 뒤에 바꾼 게 있으면 올리기</summary>
	private static async Task UploadIfChangedAsync()
	{
		try
		{
			var s = SyncSettings.Load();
			if (s.IsConfigured && s.AutoOnExit && !AppState.Syncing && HasLocalChanges(s)) await AppState.SyncAsync(quiet: true);
		}
		catch (Exception ex) { HomeManager.Core.Infrastructure.Logging.AppLog.Warn($"자동 올리기 실패: {ex.Message}"); }
	}

	/// <summary>마지막 동기화 뒤에 이 기기에서 저장한 게 있는지</summary>
	internal static bool HasLocalChanges(SyncSettings s)
	{
		if (s.LastSync is not { } last) return true;
		var folder = HomeManager.Core.Services.LifeStore<object>.Folder;
		// 변경 기록(changes.json)만 바뀐 건 빼기 — 동기화 기록 한 줄 때문에 계속 다시 동기화하지 않게
		return GitHubSync.Files.Where(f => f != ChangeLog.FileName).Any(f => { var p = Path.Combine(folder, f); return File.Exists(p) && File.GetLastWriteTime(p) > last; });
	}
}
