namespace HomeManager.Mobile.Services;

/// <summary>폰 알림 허락 받기 (안드로이드 13+). 맥은 아무것도 안 함</summary>
public static class Notify
{
	public static async Task AskPermissionAsync(bool onlyOnce = false)
	{
#if ANDROID
		try
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;
			if (onlyOnce && Preferences.Default.Get("notify_asked", false)) return;
			Preferences.Default.Set("notify_asked", true);
			if (await Permissions.CheckStatusAsync<Permissions.PostNotifications>() != PermissionStatus.Granted)
				await Permissions.RequestAsync<Permissions.PostNotifications>();
		}
		catch { }
#else
		await Task.CompletedTask;
#endif
	}
}
