using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;

namespace HomeManager.Mobile.Pages;

// 탭 화면들: 보일 때마다 새로 그리고, 데이터가 바뀌면(저장·되돌리기·동기화) 다시 그림

public partial class HomePage : ContentPage
{
	private readonly HomeVM _vm = new();
	public HomePage() { InitializeComponent(); BindingContext = _vm; Desktop.Fit(this); }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; AppState.SyncStateChanged += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; AppState.SyncStateChanged -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => MainThread.BeginInvokeOnMainThread(_vm.RefreshAll);
}

public partial class HistoryPage : ContentPage
{
	private readonly HistoryVM _vm = new();
	public HistoryPage()
	{
		InitializeComponent(); BindingContext = _vm;
		// 맥 넓은 창: 내역을 두 줄씩 나란히
		if (Desktop.IsDesktop)
		{
			Desktop.Fit(this, 1300);
			EntryList.SizeChanged += (_, _) =>
			{
				var span = EntryList.Width >= Desktop.TwoColumnWidth ? 2 : 1;
				if (EntryList.ItemsLayout is GridItemsLayout g && g.Span == span) return;
				EntryList.ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Vertical);
			};
		}
	}
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.ApplyPending(); _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class CalendarPage : ContentPage
{
	private readonly CalendarVM _vm = new();
	public CalendarPage() { InitializeComponent(); BindingContext = _vm; Desktop.Fit(this, 1100); }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class AssetsPage : ContentPage
{
	private readonly AssetsVM _vm = new();
	public AssetsPage() { InitializeComponent(); BindingContext = _vm; Desktop.Fit(this); }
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
	public UpcomingPage() { InitializeComponent(); BindingContext = _vm; Desktop.Fit(this); }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.RefreshAll(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.RefreshAll();
}

public partial class MorePage : ContentPage
{
	private readonly MoreVM _vm = new();
	public MorePage() { InitializeComponent(); BindingContext = _vm; Desktop.Fit(this); }
	protected override void OnAppearing() { base.OnAppearing(); AppState.Changed += OnChanged; _vm.Refresh(); }
	protected override void OnDisappearing() { AppState.Changed -= OnChanged; base.OnDisappearing(); }
	private void OnChanged() => _vm.Refresh();
}

public partial class SyncPage : ContentPage
{
	public SyncPage() { InitializeComponent(); BindingContext = new SyncVM(); Desktop.Fit(this, 760); }
}

public partial class EntryPage : ContentPage
{
	public EntryPage(EntryEditorVM vm)
	{
		InitializeComponent();
		BindingContext = vm;
		Title = vm.Title;
		// 폰: 위아래로 한 줄 / 맥 넓은 창: 왼쪽(금액·날짜·누가·내용) 오른쪽(분류·결제·메모) 두 칸
		Desktop.TwoColumns(Form, LeftCol, RightCol);
		Desktop.Fit(this, 1100);
		vm.CloseRequested += async () => await HomeManager.Mobile.Services.Nav.Pop();
		vm.FocusAmountRequested += FocusAmount;
	}

	private bool _focused;
	// 새 내역: 화면이 열리면 바로 금액 칸에 커서 + 숫자 키패드 (한 번 더 누를 필요 없게)
	protected override void OnAppearing()
	{
		base.OnAppearing();
		if (_focused || BindingContext is not EntryEditorVM vm || vm.IsEdit || !string.IsNullOrEmpty(vm.AmountText)) return;
		_focused = true;
		FocusAmount();
	}

	private void FocusAmount() => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(350), () => AmountBox.Focus());

	/// <summary>내역 입력 화면 열기</summary>
	public static Task OpenAsync(EntryEditorVM vm) =>
		// 맥: PC와 같은 입력 대화상자 / 폰: 입력 화면
		Desktop.IsDesktop ? Desk.EntryDesk.OpenAsync(vm) : HomeManager.Mobile.Services.Nav.Push(new EntryPage(vm));
}
