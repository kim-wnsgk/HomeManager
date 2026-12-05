using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Core.Sync;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.Services;

/// <summary>앱 전체 상태: 보는 사람(전체/남편/아내/공동), 이 폰 주인, 저장 + 되돌리기 알림, 동기화</summary>
public static class AppState
{
	public static LedgerStore Store => LedgerStore.Instance;

	/// <summary>이 폰을 쓰는 사람 (새 내역 기본값)</summary>
	public static string Me
	{
		get
		{
			// PC와 같은 곳(DeviceSettings)에 저장. 예전에 폰 설정(Preferences)에 저장한 값이 있으면 한 번 옮김
			if (DeviceSettings.IsNew) DeviceSettings.Me = Preferences.Default.Get("me", Owners.Husband);
			return DeviceSettings.Me;
		}
		set => DeviceSettings.Me = value;
	}

	/// <summary>화면에 보여줄 사람 필터</summary>
	public static string Owner
	{
		get => Preferences.Default.Get("owner", Owners.All);
		set { Preferences.Default.Set("owner", value); DataVersion++; Changed?.Invoke(); }
	}

	/// <summary>데이터·보기 필터가 바뀔 때마다 1씩 늘어남 — 맥 화면이 "안 바뀌었으면 다시 그리지 않기"에 씀</summary>
	public static int DataVersion { get; private set; }
	private static bool _raisePending;

	/// <summary>데이터나 보기 필터가 바뀜 → 화면 새로 그리기</summary>
	public static event Action? Changed;
	/// <summary>잇달아 여러 번 불려도(저장 + 화면에서 한 번 더 등) 화면은 한 번만 다시 그림</summary>
	public static void RaiseChanged()
	{
		DataVersion++;
		if (_raisePending) return;
		_raisePending = true;
		MainThread.BeginInvokeOnMainThread(() => { _raisePending = false; Changed?.Invoke(); });
	}

	static AppState()
	{
		Store.Changed += (_, _) => RaiseChanged();
		// 동기화로 받아오거나 날짜가 바뀌어 물어볼 고정 항목이 생기면 확인 창
		Store.RecurringsDue += (_, _) => _ = HomeManager.Mobile.Pages.DueRecurringPage.ShowIfAnyAsync();
	}

	/// <summary>가계부 저장 + "되돌리기" 알림</summary>
	public static void Save(string label)
	{
		Store.Save(label);
		if (Store.LastError != null) { Toast.Show(Store.LastError); return; }
		Toast.Show($"✔ {label}", "되돌리기", () =>
		{
			var l = Store.Undo();
			if (l != null) Toast.Show($"되돌렸어요: {l}");
		});
	}

	public static Color OwnerColor(string owner) => Color.FromArgb(owner switch
	{
		Owners.Husband => "#3D63DD",
		Owners.Wife => "#DB5C8A",
		Owners.Joint => "#8B6BD9",
		_ => "#475569"
	});

	// ── 동기화 ──
	public static bool Syncing { get; private set; }
	public static event Action? SyncStateChanged;

	/// <summary>동기화 (받기 + 합치기 + 올리기). quiet면 성공 알림 생략</summary>
	public static async Task<SyncResult?> SyncAsync(bool quiet)
	{
		var s = SyncSettings.Load();
		if (!s.IsConfigured) { if (!quiet) Toast.Show("더보기 › 동기화에서 먼저 연결해 주세요."); return null; }
		if (Syncing) return null;
		if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) { if (!quiet) Toast.Show("인터넷에 연결돼 있지 않아요."); return null; }
		Syncing = true; SyncStateChanged?.Invoke();
		try
		{
			var r = await SyncCenter.RunAsync();
			Store.ReloadIfChanged();
			RaiseChanged();
			if (!r.Ok) Toast.Show($"동기화: {r.Message}");
			// 다른 기기에서 바꾼 걸 받았으면 조용한 자동 동기화여도 알려주고, 변경 기록으로 바로 갈 수 있게
			// 두 기기가 같은 칸을 따로 고친 게 있으면 꼭 알림 (빠진 값은 변경 기록에)
			else if (r.Conflicts > 0) Toast.Show($"두 기기에서 같은 칸을 고친 {r.Conflicts}건이 있어요 — 빠진 값은 변경 기록에서 확인", "기록 보기", OpenChangeLog);
			else if (r.FromRemote > 0) Toast.Show($"동기화 · {r.Message}", "기록 보기", OpenChangeLog);
			else if (!quiet) Toast.Show($"동기화 · {r.Message}");
			return r;
		}
		catch (Exception ex) { AppLog.Error("동기화 실패", ex); if (!quiet) Toast.Show($"동기화 실패: {ex.Message}"); return null; }
		finally { Syncing = false; SyncStateChanged?.Invoke(); }
	}

	/// <summary>변경 기록 열기 (맥: 왼쪽 메뉴의 변경 기록 / 폰: 기록 화면)</summary>
	public static void OpenChangeLog() => MainThread.BeginInvokeOnMainThread(async () =>
	{
		if (Desktop.IsDesktop) Desktop.GoTo("changes");
		else if (Shell.Current != null) await HomeManager.Mobile.Services.Nav.Push(HomeManager.Mobile.Pages.ChangeLogPage.Create());
	});

	/// <summary>앱 켤 때/다시 열 때 자동 동기화 (마지막 동기화 후 1분 넘었을 때만)</summary>
	public static async Task AutoSyncAsync()
	{
		var s = SyncSettings.Load();
		if (!s.IsConfigured || !s.AutoOnStart) return;
		if (s.LastSync is { } t && DateTime.Now - t < TimeSpan.FromMinutes(1)) return;
		await SyncAsync(quiet: true);
	}
}
