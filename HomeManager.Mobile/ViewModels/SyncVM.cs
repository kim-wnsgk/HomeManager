using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Sync;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;

namespace HomeManager.Mobile.ViewModels;

/// <summary>동기화 설정: PC와 같은 GitHub 비공개 저장소를 씀</summary>
public partial class SyncVM : ObservableObject
{
	[ObservableProperty] private string _syncOwner = "";
	[ObservableProperty] private string _syncRepo = "";
	[ObservableProperty] private string _token = "";
	[ObservableProperty] private string _login = "";
	[ObservableProperty] private bool _hasToken;
	[ObservableProperty] private bool _autoStart = true;
	[ObservableProperty] private bool _autoExit = true;
	[ObservableProperty] private string _status = "";
	[ObservableProperty] private bool _statusOk;
	[ObservableProperty] private string _last = "";
	[ObservableProperty] private bool _busy;
	[ObservableProperty] private string _loginCode = "";
	[ObservableProperty] private bool _showAdvanced;
	private CancellationTokenSource? _cts;

	public bool CanDeviceLogin => GitHubAuth.EffectiveClientId(SyncSettings.Load()) != "";
	public bool LoginWaiting => LoginCode != "";
	partial void OnLoginCodeChanged(string value) => OnPropertyChanged(nameof(LoginWaiting));

	public SyncVM() => Load();

	private void Load()
	{
		var s = SyncSettings.Load();
		SyncOwner = s.Owner; SyncRepo = s.Repo; AutoStart = s.AutoOnStart; AutoExit = s.AutoOnExit;
		HasToken = s.TokenProtected != "";
		Login = HasToken ? s.Login : "";
		Last = s.LastSync is { } t ? $"마지막 동기화: {t:yyyy.MM.dd HH:mm} · {s.LastResult}" : "아직 동기화한 적 없어요";
		OnPropertyChanged(nameof(CanDeviceLogin));
	}

	private SyncSettings SaveSettings()
	{
		var s = SyncSettings.Load();
		s.Owner = SyncOwner.Trim(); s.Repo = SyncRepo.Trim();
		s.AutoOnStart = AutoStart; s.AutoOnExit = AutoExit;
		if (!string.IsNullOrWhiteSpace(Token)) { s.SetToken(Token); Token = ""; s.Login = ""; }
		s.Save();
		return s;
	}

	partial void OnAutoStartChanged(bool value) => SaveSettings();
	partial void OnAutoExitChanged(bool value) => SaveSettings();

	/// <summary>토큰 붙여넣고 연결</summary>
	[RelayCommand]
	private async Task Connect()
	{
		var s = SaveSettings();
		if (!s.IsConfigured) { Status = "토큰을 붙여넣어 주세요."; StatusOk = false; return; }
		await AfterLoginAsync(s);
	}

	/// <summary>GitHub로 로그인 (OAuth Client ID가 있을 때)</summary>
	[RelayCommand]
	private async Task DeviceLogin()
	{
		var s = SaveSettings();
		var clientId = GitHubAuth.EffectiveClientId(s);
		if (clientId == "") return;
		_cts?.Cancel(); _cts = new CancellationTokenSource();
		try
		{
			Busy = true; Status = "GitHub에 연결 중..."; StatusOk = true;
			var dc = await GitHubAuth.StartAsync(clientId);
			LoginCode = dc.UserCode;
			await Clipboard.Default.SetTextAsync(dc.UserCode);
			Status = $"열린 브라우저에 코드 {dc.UserCode} 를 붙여넣고(이미 복사됨) Authorize를 눌러주세요. 끝나면 이 앱으로 돌아오세요.";
			await Browser.Default.OpenAsync(dc.VerifyUrl, BrowserLaunchMode.SystemPreferred);
			var token = await GitHubAuth.WaitForTokenAsync(clientId, dc, _cts.Token);
			s = SyncSettings.Load(); s.SetToken(token); s.Login = ""; s.Save();
			LoginCode = "";
			await AfterLoginAsync(s);
		}
		catch (OperationCanceledException) { Status = "로그인을 취소했어요."; StatusOk = true; }
		catch (Exception ex) { Status = $"로그인 실패: {ex.Message}"; StatusOk = false; }
		finally { LoginCode = ""; Busy = false; }
	}
	[RelayCommand] private void CancelLogin() => _cts?.Cancel();

	private async Task AfterLoginAsync(SyncSettings s)
	{
		Busy = true; Status = "연결 확인 중..."; StatusOk = true;
		s.Login = await GitHubAuth.GetLoginAsync(s.GetToken()) ?? "";
		s.Save();
		var (ok, msg) = await GitHubSync.TestAsync(s);
		Busy = false; Status = msg; StatusOk = ok;
		AppLog.Info($"폰 동기화 연결: {s.Owner}/{s.Repo} → {msg}");
		Load();
		if (ok) await SyncNow();
	}

	[RelayCommand]
	private async Task SyncNow()
	{
		SaveSettings();
		Busy = true; Status = "동기화 중... (받기 → 합치기 → 올리기)"; StatusOk = true;
		var r = await AppState.SyncAsync(quiet: true);
		Busy = false;
		if (r != null) { Status = r.Message; StatusOk = r.Ok; }
		Load();
	}

	[RelayCommand]
	private async Task Logout()
	{
		if (!await Shell.Current.DisplayAlert("로그아웃", "이 폰에서 GitHub 연결을 끊을까요? (폰에 있는 데이터는 그대로예요)", "끊기", "취소")) return;
		var s = SyncSettings.Load();
		s.TokenProtected = ""; s.Login = ""; s.Save();
		TokenStore.Clear();
		Load();
		Status = "연결을 끊었어요."; StatusOk = true;
	}

	[RelayCommand] private Task OpenUrl(string url) => Browser.Default.OpenAsync(url, BrowserLaunchMode.SystemPreferred);
}

/// <summary>더보기 메뉴</summary>
public partial class MoreVM : ObservableObject
{
	[ObservableProperty] private string _me = AppState.Me;
	[ObservableProperty] private string _undoText = "";
	[ObservableProperty] private string _redoText = "";
	[ObservableProperty] private string _syncText = "";
	public string Version => $"버전 {AppInfo.Current.VersionString}";
	public List<Chip> MeChips => new[] { Owners.Husband, Owners.Wife }.Select(o => new Chip(o, o == Me, AppState.OwnerColor(o))).ToList();
	public bool CanUndo => AppState.Store.CanUndo;
	public bool CanRedo => AppState.Store.CanRedo;

	public void Refresh()
	{
		UndoText = AppState.Store.UndoLabel is { } u ? $"되돌리기: {u}" : "되돌릴 작업 없음";
		RedoText = AppState.Store.RedoLabel is { } r ? $"다시 하기: {r}" : "다시 할 작업 없음";
		OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo));
		var s = SyncSettings.Load();
		SyncText = !s.IsConfigured ? "연결 안 됨 — 눌러서 설정" : s.LastSync is { } t ? $"{s.Login} · 마지막 {t:M.d HH:mm}" : $"{s.Login} · 아직 안 함";
	}

	[RelayCommand] private void SetMe(string o) { AppState.Me = o; Me = o; OnPropertyChanged(nameof(MeChips)); }
	[RelayCommand] private void Undo() { var l = AppState.Store.Undo(); if (l != null) Toast.Show($"되돌렸어요: {l}"); Refresh(); }
	[RelayCommand] private void Redo() { var l = AppState.Store.Redo(); if (l != null) Toast.Show($"다시 했어요: {l}"); Refresh(); }
	[RelayCommand] private Task OpenSync() => HomeManager.Mobile.Services.Nav.Push(new SyncPage());
	[RelayCommand] private Task OpenUpcoming() => HomeManager.Mobile.Services.Nav.Push(new UpcomingPage());
	[RelayCommand] private Task SyncNow() => AppState.SyncAsync(quiet: false);
	[RelayCommand]
	private async Task CheckUpdate()
	{
		Toast.Show("새 버전 확인 중...");
		var info = await MobileUpdater.CheckAsync();
		if (info == null) { Toast.Show($"최신 버전이에요 ({AppInfo.Current.VersionString})"); return; }
		if (await Shell.Current.DisplayAlert("새 버전", $"새 버전 {info.VersionText}이 나왔어요.", MobileUpdater.ActionText, "취소"))
			await MobileUpdater.InstallAsync(info);
	}
	public record Tile(string Icon, string Title, string Key, string Bg);
	public List<Tile> LifeTiles { get; } = new()
	{
		// 메모·쇼핑은 한 화면에 탭 두 개 (PC·맥과 같음)
		new("📝", "메모·쇼핑", "memoshop", "#FFF8DB"), new("📔", "일기", "diary", "#FCE8EF"),
		new("🗓", "일정", "schedule", "#E7EFFE"),
	};
	public List<Tile> MoneyTiles { get; } = new()
	{
		new("🚗", "차계부", "car", "#E7EFFE"), new("📊", "통계", "stats", "#EFE9FB"),
		new("📅", "고정·예정", "upcoming", "#FFF1E0"), new("🎯", "예산", "budget", "#E3F6EC"),
	};
	public List<Tile> WeddingTiles { get; } = new()
	{
		new("💍", "결혼가계부", "wedding:결혼", "#FDECEF"), new("🛋", "혼수준비부", "wedding:혼수", "#FFF1E0"),
		new("✈️", "신행부", "wedding:신행", "#E7EFFE"),
	};
	public List<Tile> SetupTiles { get; } = new()
	{
		new("🏦", "계좌", "accounts", "#F1F3F6"), new("💳", "카드", "cards", "#F1F3F6"),
		new("📈", "주식", "stocks", "#F1F3F6"), new("🏷", "분류", "categories", "#F1F3F6"),
		new("🕘", "변경 기록", "changes", "#FFF8E1"),
	};
	[RelayCommand]
	private Task Open(string key) => HomeManager.Mobile.Services.Nav.Push(key switch
	{
		"memoshop" => MemoShopPage.Create(), "memo" => MemoShopPage.Create(0), "shopping" => MemoShopPage.Create(1), "diary" => DiaryPageBuilder.Create(), "schedule" => SchedulePage.Create(),
		"car" => CarPage.Create(), "stats" => StatsPage.Create(), "budget" => BudgetsPage.Create(),
		"accounts" => AccountsPage.Create(), "changes" => ChangeLogPage.Create(), "cards" => CardsPage.Create(), "stocks" => StocksPage.Create(), "categories" => CategoriesPage.Create(),
		_ when key.StartsWith("wedding:") => WeddingPage.Create(key[8..]),
		_ => new UpcomingPage()
	});
}
