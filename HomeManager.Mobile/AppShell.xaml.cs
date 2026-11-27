using HomeManager.Mobile.Pages;

namespace HomeManager.Mobile;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		Routing.RegisterRoute("entry", typeof(EntryPage));
		Routing.RegisterRoute("sync", typeof(SyncPage));
		Routing.RegisterRoute("upcoming", typeof(UpcomingPage));
	}
}
