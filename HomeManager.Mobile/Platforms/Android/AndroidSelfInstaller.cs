using Android.App;
using Android.Content;
using Android.Content.PM;
using HomeManager.Core.Infrastructure.Logging;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 폰 앱이 자기 자신을 업데이트 (안드로이드 PackageInstaller 세션).
/// - 안드로이드 12(API 31) 이상: USER_ACTION_NOT_REQUIRED 로 요청 → 자기 자신 업데이트는 확인 창 없이 설치
///   (처음 한 번, 또는 안드로이드가 허락하지 않는 경우에만 확인 창이 뜸)
/// - 'HomeManager의 앱 설치 허용'이 꺼져 있으면 그 설정 화면으로 안내
/// </summary>
public static class AndroidSelfInstaller
{
	private const string UseScreenKey = "update_use_install_screen";
	/// <summary>설치 세션이 이 폰에서 바로 취소된 적이 있으면 true → 다음부터는 안드로이드 설치 화면으로 바로 설치</summary>
	public static bool PreferInstallScreen
	{
		get => Preferences.Default.Get(UseScreenKey, false);
		set => Preferences.Default.Set(UseScreenKey, value);
	}
	/// <summary>지금 설치 중인 apk (세션이 취소되면 설치 화면으로 다시 열 때 씀)</summary>
	internal static string? LastApk { get; private set; }
	/// <summary>설치 확인 창을 띄운 시각 (바로 취소됐는지 사용자가 취소했는지 구별)</summary>
	internal static DateTime ConfirmShownAt { get; set; }

	/// <summary>안드로이드 기본 설치 화면 열기 (매번 [설치]를 눌러야 하지만 어느 폰에서나 됨)</summary>
	public static Task OpenInstallScreenAsync(string apkPath)
	{
		AppLog.Info("업데이트: 안드로이드 설치 화면 열기");
		return MainThread.InvokeOnMainThreadAsync(() =>
			Launcher.Default.OpenAsync(new OpenFileRequest("HomeManager 업데이트", new ReadOnlyFile(apkPath, "application/vnd.android.package-archive"))));
	}

	/// <summary>설치 허용이 켜져 있으면 true. 꺼져 있으면 안내 후 설정 화면을 열고 false</summary>
	public static async Task<bool> EnsurePermissionAsync()
	{
		var ctx = Android.App.Application.Context;
		if (!OperatingSystem.IsAndroidVersionAtLeast(26) || ctx.PackageManager!.CanRequestPackageInstalls()) return true;
		if (Shell.Current != null)
			await Shell.Current.DisplayAlert("설치 허용이 필요해요",
				"처음 한 번만 하면 돼요.\n\n다음 화면에서 'HomeManager'의 [이 출처 허용](앱 설치 허용)을 켜고 돌아와서 다시 [설치]를 눌러 주세요.\n\n" +
				"켜 두면 다음 업데이트부터는 확인 창 없이 설치돼요.", "설정 열기");
		var intent = new Intent(Android.Provider.Settings.ActionManageUnknownAppSources, Android.Net.Uri.Parse("package:" + ctx.PackageName));
		intent.AddFlags(ActivityFlags.NewTask);
		ctx.StartActivity(intent);
		AppLog.Info("업데이트: 앱 설치 허용 설정 화면 열기");
		return false;
	}

	/// <summary>apk를 설치 세션에 써서 설치 요청. 결과는 InstallResultReceiver 가 받음</summary>
	public static async Task InstallAsync(string apkPath)
	{
		var ctx = Android.App.Application.Context;
		LastApk = apkPath; ConfirmShownAt = default;
		var installer = ctx.PackageManager!.PackageInstaller;
		var p = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
		p.SetAppPackageName(ctx.PackageName);
		if (OperatingSystem.IsAndroidVersionAtLeast(31)) p.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);

		int id = installer.CreateSession(p);
		using var session = installer.OpenSession(id);
		try
		{
			var len = new FileInfo(apkPath).Length;
			using (var outStream = session.OpenWrite("base.apk", 0, len))
			await using (var inStream = File.OpenRead(apkPath))
			{
				await inStream.CopyToAsync(outStream);
				session.Fsync(outStream);
			}
			var result = new Intent(ctx, typeof(InstallResultReceiver));
			var flags = PendingIntentFlags.UpdateCurrent;
			if (OperatingSystem.IsAndroidVersionAtLeast(31)) flags |= PendingIntentFlags.Mutable;   // 결과(상태)를 시스템이 채워 넣어야 함
			var pi = PendingIntent.GetBroadcast(ctx, id, result, flags)!;
			session.Commit(pi.IntentSender);
		}
		catch
		{
			session.Abandon();
			throw;
		}
	}
}

/// <summary>설치 세션 결과: 확인이 필요하면 확인 창을 띄우고, 실패하면 알려줌. 성공하면 앱이 새 버전으로 바뀌며 닫힘</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public class InstallResultReceiver : BroadcastReceiver
{
	public override void OnReceive(Context? context, Intent? intent)
	{
		if (context == null || intent == null) return;
		var status = intent.GetIntExtra(PackageInstaller.ExtraStatus, -999);
		var message = intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? "";
		switch (status)
		{
			case (int)PackageInstallStatus.PendingUserAction:
				// 안드로이드가 확인을 원함 (처음 한 번 등) → 확인 창 띄우기
				AppLog.Info("업데이트: 설치 확인 창 표시");
				var confirm = OperatingSystem.IsAndroidVersionAtLeast(33)
					? intent.GetParcelableExtra(Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent))) as Intent
#pragma warning disable CA1422
					: intent.GetParcelableExtra(Intent.ExtraIntent) as Intent;
#pragma warning restore CA1422
				if (confirm == null) { FallBack("확인 창 정보 없음"); return; }
				AndroidSelfInstaller.ConfirmShownAt = DateTime.Now;
				// 앱 화면(액티비티)에서 띄움 — 앱 전체(Context)+NewTask로 띄우면 일부 폰(안드로이드 14 이상·삼성 등)에서
				// 확인 창이 뜨자마자 닫히며 '취소됨'으로 끝남
				MainThread.BeginInvokeOnMainThread(() =>
				{
					try
					{
						if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is { IsFinishing: false } act) act.StartActivity(confirm);
						else { confirm.AddFlags(ActivityFlags.NewTask); context.StartActivity(confirm); }
					}
					catch (Exception ex) { FallBack($"확인 창 실패: {ex.Message}"); }
				});
				break;
			case (int)PackageInstallStatus.Success:
				AppLog.Info("업데이트 설치 완료");
				break;
			case (int)PackageInstallStatus.FailureAborted:
				// 확인 창이 뜨자마자(몇 초 안에) 취소됨 = 사용자가 누른 게 아님 → 설치 화면으로 바로 다시 열고, 다음부터는 설치 화면 방식
				var shown = AndroidSelfInstaller.ConfirmShownAt;
				var quick = shown == default || (DateTime.Now - shown).TotalSeconds < 5;
				AppLog.Info($"업데이트 설치 취소됨 (확인 창 후 {(shown == default ? "-" : $"{(DateTime.Now - shown).TotalSeconds:0.0}초")}) {message}");
				AndroidSelfInstaller.PreferInstallScreen = true;
				if (quick) FallBack("설치 세션이 바로 취소됨");
				else Toast.Show("업데이트 설치를 취소했어요. 다시 [설치]를 누르면 설치 화면이 열려요");
				break;
			default:
				AppLog.Warn($"업데이트 설치 실패 ({status}): {message}");
				Toast.Show($"업데이트 설치 실패: {message}");
				break;
		}
	}

	/// <summary>설치 세션이 안 되면 안드로이드 기본 설치 화면으로</summary>
	private static void FallBack(string why)
	{
		AppLog.Warn($"업데이트: {why} → 설치 화면으로");
		AndroidSelfInstaller.PreferInstallScreen = true;
		var apk = AndroidSelfInstaller.LastApk;
		if (apk == null || !File.Exists(apk)) { Toast.Show("설치가 취소됐어요. 다시 [설치]를 눌러 주세요"); return; }
		Toast.Show("설치 화면을 열게요. [설치]를 눌러 주세요");
		_ = AndroidSelfInstaller.OpenInstallScreenAsync(apk).ContinueWith(t =>
		{
			if (t.Exception != null) { AppLog.Warn($"설치 화면 열기 실패: {t.Exception.GetBaseException().Message}"); Toast.Show("설치 화면을 열지 못했어요"); }
		});
	}
}
