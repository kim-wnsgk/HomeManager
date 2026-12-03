namespace HomeManager.Mobile.Services;

/// <summary>클립보드 복사 (계좌번호 등). 복사하면 아래 알림으로 알려줌 — 폰·맥 공통</summary>
public static class Clip
{
	public static async Task CopyAsync(string text, string what = "계좌번호")
	{
		if (string.IsNullOrWhiteSpace(text)) return;
		try
		{
			await Clipboard.Default.SetTextAsync(text.Trim());
			Toast.Show($"{what}를 복사했어요: {text.Trim()}");
		}
		catch (Exception ex) { Toast.Show($"복사 실패: {ex.Message}"); }
	}

	/// <summary>작은 "복사" 버튼 (줄 전체를 누르면 수정이 열리는 곳에서도 이 버튼만 따로 눌림)</summary>
	public static Button Button(Func<string> text, string what = "계좌번호", double fontSize = 11.5) 
	{
		var b = new Button
		{
			Text = "복사", FontSize = fontSize, Padding = new Thickness(8, 2), HeightRequest = 24, MinimumHeightRequest = 24, CornerRadius = 6,
			BackgroundColor = Color.FromArgb("#EEF2FD"), TextColor = Color.FromArgb("#3D63DD"), BorderWidth = 0,
			VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Start,
		};
		ToolTipProperties.SetText(b, $"{what} 복사");
		b.Clicked += async (_, _) => await CopyAsync(text(), what);
		return b;
	}
}
