using Foundation;

namespace HomeManager.Mobile;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// 참고: 끌 때(⌘Q) 동기화는 macOS가 통신을 기다려 주지 않아 실패함 (2026-12-03 확인).
	// 대신 맥은 바꾼 게 있으면 1분 안에, 그리고 다른 앱으로 넘어갈 때 자동으로 올림 (App.xaml.cs)
}
