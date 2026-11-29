namespace HomeManager.Mobile.Services;

/// <summary>
/// 화면 아래 알림. 되돌리기 같은 버튼 하나를 붙일 수 있음.
/// 폰: 안드로이드 스낵바 / 맥: 창 아래에 잠깐 떴다 사라지는 띠
/// </summary>
public static class Toast
{
	public static void Show(string message, string? action = null, Action? onAction = null)
	{
		MainThread.BeginInvokeOnMainThread(() =>
		{
			try { ShowCore(message, action, onAction); }
			catch { /* 알림 실패는 무시 */ }
		});
	}

#if ANDROID
	private static void ShowCore(string message, string? action, Action? onAction)
	{
		var activity = Platform.CurrentActivity;
		var root = activity?.FindViewById(Android.Resource.Id.Content);
		if (root == null) return;
		var bar = Google.Android.Material.Snackbar.Snackbar.Make(root, message, action == null ? Google.Android.Material.Snackbar.Snackbar.LengthShort : 8000);
		if (action != null && onAction != null) bar.SetAction(action, _ => onAction());
		bar.SetActionTextColor(Android.Graphics.Color.ParseColor("#9DB7FF"));
		bar.Show();
	}
#elif MACCATALYST
	private static UIKit.UIView? _current;

	private static void ShowCore(string message, string? action, Action? onAction)
	{
		var window = UIKit.UIApplication.SharedApplication.ConnectedScenes.ToArray()
			.OfType<UIKit.UIWindowScene>().SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow)
			?? UIKit.UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIKit.UIWindowScene>().SelectMany(s => s.Windows).FirstOrDefault();
		var root = window?.RootViewController?.View;
		if (root == null) return;

		_current?.RemoveFromSuperview();
		var bar = new UIKit.UIView
		{
			BackgroundColor = UIKit.UIColor.FromRGB(0x1F, 0x2A, 0x44),
			TranslatesAutoresizingMaskIntoConstraints = false,
			Alpha = 0,
		};
		bar.Layer.CornerRadius = 10;
		var label = new UIKit.UILabel
		{
			Text = message, TextColor = UIKit.UIColor.White, Lines = 0,
			Font = UIKit.UIFont.SystemFontOfSize(14), TranslatesAutoresizingMaskIntoConstraints = false,
		};
		bar.AddSubview(label);
		root.AddSubview(bar);
		_current = bar;

		var cons = new List<UIKit.NSLayoutConstraint>
		{
			bar.CenterXAnchor.ConstraintEqualTo(root.CenterXAnchor),
			bar.BottomAnchor.ConstraintEqualTo(root.SafeAreaLayoutGuide.BottomAnchor, -24),
			bar.WidthAnchor.ConstraintLessThanOrEqualTo(560),
			bar.LeadingAnchor.ConstraintGreaterThanOrEqualTo(root.LeadingAnchor, 16),
			label.LeadingAnchor.ConstraintEqualTo(bar.LeadingAnchor, 16),
			label.TopAnchor.ConstraintEqualTo(bar.TopAnchor, 12),
			label.BottomAnchor.ConstraintEqualTo(bar.BottomAnchor, -12),
		};
		if (action != null && onAction != null)
		{
			var btn = UIKit.UIButton.FromType(UIKit.UIButtonType.System);
			btn.SetTitle(action, UIKit.UIControlState.Normal);
			btn.SetTitleColor(UIKit.UIColor.FromRGB(0x9D, 0xB7, 0xFF), UIKit.UIControlState.Normal);
			btn.TranslatesAutoresizingMaskIntoConstraints = false;
			btn.TouchUpInside += (_, _) => { onAction(); Hide(bar); };
			bar.AddSubview(btn);
			cons.Add(btn.LeadingAnchor.ConstraintEqualTo(label.TrailingAnchor, 16));
			cons.Add(btn.TrailingAnchor.ConstraintEqualTo(bar.TrailingAnchor, -12));
			cons.Add(btn.CenterYAnchor.ConstraintEqualTo(bar.CenterYAnchor));
		}
		else cons.Add(label.TrailingAnchor.ConstraintEqualTo(bar.TrailingAnchor, -16));
		UIKit.NSLayoutConstraint.ActivateConstraints(cons.ToArray());

		UIKit.UIView.Animate(0.2, () => bar.Alpha = 1);
		var ms = action == null ? 2500 : 8000;
		_ = Task.Delay(ms).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => Hide(bar)));
	}

	private static void Hide(UIKit.UIView bar) =>
		UIKit.UIView.Animate(0.25, () => bar.Alpha = 0, () => { bar.RemoveFromSuperview(); if (_current == bar) _current = null; });
#else
	private static void ShowCore(string message, string? action, Action? onAction) { }
#endif
}
