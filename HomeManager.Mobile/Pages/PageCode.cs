using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;

namespace HomeManager.Mobile.Pages;

// 탭 화면들: 보일 때마다 새로 그리고, 데이터가 바뀌면(저장·되돌리기·동기화) 다시 그림

public partial class HomePage : ContentPage
{
	private readonly HomeVM _vm = new();
	public HomePage() { InitializeComponent(); BindingContext = _vm; }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; AppState.SyncStateChanged += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; AppState.SyncStateChanged -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => MainThread.BeginInvokeOnMainThread(_vm.RefreshAll);
}

public partial class HistoryPage : ContentPage
{
	private readonly HistoryVM _vm = new();
	public HistoryPage() { InitializeComponent(); BindingContext = _vm; }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class CalendarPage : ContentPage
{
	private readonly CalendarVM _vm = new();
	public CalendarPage() { InitializeComponent(); BindingContext = _vm; }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class AssetsPage : ContentPage
{
	private readonly AssetsVM _vm = new();
	public AssetsPage() { InitializeComponent(); BindingContext = _vm; }
	protected override async void OnAppearing()
	{
		base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll();
		await _vm.QuotesAsync(false);
	}
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class UpcomingPage : ContentPage
{
	private readonly UpcomingVM _vm = new();
	public UpcomingPage() { InitializeComponent(); BindingContext = _vm; }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class MorePage : ContentPage
{
	private readonly MoreVM _vm = new();
	public MorePage() { InitializeComponent(); BindingContext = _vm; }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.Refresh(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.Refresh();
}

public partial class SyncPage : ContentPage
{
	public SyncPage() { InitializeComponent(); BindingContext = new SyncVM(); }
}

public partial class EntryPage : ContentPage
{
	public EntryPage(EntryEditorVM vm)
	{
		InitializeComponent();
		BindingContext = vm;
		Title = vm.Title;
		vm.CloseRequested += async () => await Navigation.PopAsync();
	}

	/// <summary>내역 입력 화면 열기</summary>
	public static Task OpenAsync(EntryEditorVM vm) => Shell.Current.Navigation.PushAsync(new EntryPage(vm));
}
