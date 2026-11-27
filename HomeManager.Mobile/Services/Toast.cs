using Google.Android.Material.Snackbar;

namespace HomeManager.Mobile.Services;

/// <summary>화면 아래 알림 (안드로이드 스낵바). 되돌리기 같은 버튼 하나를 붙일 수 있음</summary>
public static class Toast
{
	public static void Show(string message, string? action = null, Action? onAction = null)
	{
		MainThread.BeginInvokeOnMainThread(() =>
		{
			try
			{
				var activity = Platform.CurrentActivity;
				var root = activity?.FindViewById(Android.Resource.Id.Content);
				if (root == null) return;
				var bar = Snackbar.Make(root, message, action == null ? Snackbar.LengthShort : 8000);
				if (action != null && onAction != null) bar.SetAction(action, _ => onAction());
				bar.SetActionTextColor(Android.Graphics.Color.ParseColor("#9DB7FF"));
				bar.Show();
			}
			catch { /* 알림 실패는 무시 */ }
		});
	}
}
