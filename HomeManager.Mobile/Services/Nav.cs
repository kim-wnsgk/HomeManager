namespace HomeManager.Mobile.Services;

/// <summary>
/// 화면 열기·닫기. 맥은 밀려 들어오는 애니메이션 없이 바로(빠르게), 폰은 기존처럼 애니메이션.
/// </summary>
public static class Nav
{
	private static INavigation N => Shell.Current?.Navigation ?? Application.Current!.Windows[0].Page!.Navigation;
	public static Task Push(Page page) => N.PushAsync(page, animated: !Desktop.IsDesktop);
	public static Task<Page?> Pop() => N.PopAsync(animated: !Desktop.IsDesktop)!;
}
