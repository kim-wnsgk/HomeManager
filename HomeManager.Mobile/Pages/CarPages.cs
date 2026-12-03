using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.ViewModels;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

/// <summary>결제수단 고르기: 카드들 + 현금 + 계좌이체 + 가계부에 안 넣음</summary>
public static class PayOpts
{
	public static List<Opt> For(string owner) => AppState.Store.Data.Cards.Where(c => !c.IsClosed)
		.OrderByDescending(c => c.Owner == owner).ThenBy(c => c.Kind).Select(Opt.Of)
		.Concat(new[] { new Opt("cash", "현금"), new Opt("bank", "계좌이체"), new Opt("none", "가계부에 안 넣음") }).ToList();
	public static (string method, string cardId) Split(string id)
	{
		var c = AppState.Store.FindCard(id);
		return c != null ? (c.Kind, c.Id) : id == "bank" ? (PayMethods.Bank, "") : (PayMethods.Cash, "");
	}
}

// ═══════════════════════════════ 차계부 ═══════════════════════════════
public partial class CarVM : ObservableObject
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	[ObservableProperty] private string _vehicleId = "";
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private List<Chip> _vehicleChips = new();
	[ObservableProperty] private List<Section> _days = new();
	[ObservableProperty] private string _summary = "";
	[ObservableProperty] private string _summary2 = "";
	[ObservableProperty] private bool _noVehicle;

	// 빠른 입력
	[ObservableProperty] private DateTime _qDate = DateTime.Today;
	[ObservableProperty] private string _qOwner = AppState.Me;
	[ObservableProperty] private string _qPurpose = "출퇴근";
	[ObservableProperty] private string _qDistance = "";
	[ObservableProperty] private string _qToll = "";
	[ObservableProperty] private string _qParking = "";
	[ObservableProperty] private string _qFuel = "";
	[ObservableProperty] private string _qUnitPrice = "";
	[ObservableProperty] private Opt? _qPay;
	[ObservableProperty] private bool _showFuel;
	[ObservableProperty] private List<Opt> _payOptions = new();

	public string MonthLabel => Month.ToString("yyyy년 M월");
	public List<Chip> OwnerChips => new[] { Owners.Husband, Owners.Wife }.Select(o => new Chip(o, o == QOwner, AppState.OwnerColor(o))).ToList();
	public List<Chip> PurposeChips => Data.TripPurposes.Take(7).Select(p => new Chip(p, p == QPurpose)).ToList();
	public string Estimate => CarCalc.EstimateText(Data, VehicleId, MoneyText.Parse(QDistance) ?? 0, QDate);
	public string LitersPreview
	{
		get
		{
			var a = MoneyText.Parse(QFuel); var u = MoneyText.Parse(QUnitPrice);
			return a > 0 && u > 0 ? $"≈ {Math.Round(a.Value / u.Value, 2):0.##} L" : "";
		}
	}

	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
	partial void OnVehicleIdChanged(string value) { Refresh(); OnPropertyChanged(nameof(Estimate)); }
	partial void OnQOwnerChanged(string value) { OnPropertyChanged(nameof(OwnerChips)); PayOptions = PayOpts.For(value); }
	partial void OnQPurposeChanged(string value) => OnPropertyChanged(nameof(PurposeChips));
	partial void OnQDistanceChanged(string value) => OnPropertyChanged(nameof(Estimate));
	partial void OnQDateChanged(DateTime value) => OnPropertyChanged(nameof(Estimate));
	partial void OnQFuelChanged(string value) => OnPropertyChanged(nameof(LitersPreview));
	partial void OnQUnitPriceChanged(string value) => OnPropertyChanged(nameof(LitersPreview));

	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void SetVehicle(string id) => VehicleId = id;
	[RelayCommand] private void SetOwner(string o) => QOwner = o;
	[RelayCommand] private void SetPurpose(string p) => QPurpose = p;
	[RelayCommand] private void SetDate(string s) => QDate = s switch { "어제" => DateTime.Today.AddDays(-1), _ => DateTime.Today };
	[RelayCommand] private void ToggleFuel() => ShowFuel = !ShowFuel;
	[RelayCommand] private Task AddVehicle() => VmPage.Push(VehicleEditPage.Create(null));
	[RelayCommand] private Task EditVehicle() => VmPage.Push(VehicleEditPage.Create(Data.Vehicles.FirstOrDefault(v => v.Id == VehicleId)));
	[RelayCommand] private Task AddMaintenance() => VmPage.Push(CarRecordEditPage.Create(CarRecordKind.Maintenance, null, VehicleId));

	public void Refresh()
	{
		var vs = Data.Vehicles.Where(v => !v.IsSold).ToList();
		NoVehicle = vs.Count == 0;
		if (!vs.Any(v => v.Id == VehicleId)) { _vehicleId = vs.FirstOrDefault(v => v.Owner == AppState.Me)?.Id ?? vs.FirstOrDefault()?.Id ?? ""; OnPropertyChanged(nameof(VehicleId)); }
		VehicleChips = vs.Select(v => new Chip($"🚗 {v.Name}", v.Id == VehicleId, null, v.Id)).ToList();
		OnPropertyChanged(nameof(PurposeChips)); OnPropertyChanged(nameof(OwnerChips)); OnPropertyChanged(nameof(Estimate));
		if (PayOptions.Count == 0 || QPay == null)
		{
			PayOptions = PayOpts.For(QOwner);
			var last = CarWriter.LastPayId(Data);
			QPay = PayOptions.FirstOrDefault(o => o.Id == last) ?? PayOptions.FirstOrDefault();
		}
		if (QUnitPrice == "" && CarWriter.LastUnitPrice(Data) is var lp && lp > 0) QUnitPrice = lp.ToString("N0");

		var from = Month; var to = Month.AddMonths(1).AddDays(-1);
		bool In(DateTime d) => d.Date >= from && d.Date <= to;
		var trips = Data.Trips.Where(t => t.VehicleId == VehicleId && In(t.Date)).ToList();
		var fuels = Data.FuelLogs.Where(f => f.VehicleId == VehicleId && In(f.Date)).ToList();
		var maints = Data.Maintenances.Where(m => m.VehicleId == VehicleId && In(m.Date)).ToList();
		var dist = trips.Sum(t => t.Distance);
		var est = trips.Sum(t => CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) ?? 0);
		Summary = $"이번 달 {dist:0.#}km · 예상 기름값 {est:N0}원";
		Summary2 = $"주유 {fuels.Sum(f => f.Amount):N0}원 · 하이패스/주차 {trips.Sum(t => t.Toll + t.Parking):N0}원" + (maints.Count > 0 ? $" · 정비 {maints.Sum(m => m.Amount):N0}원" : "");

		// 다시 그려도 아직 보이는 기록의 체크는 유지
		var keep = _rows.Where(r => r.IsChecked).Select(r => r.Tag).ToHashSet();
		var items = new List<(DateTime date, int order, RowItem row, decimal cost)>();
		foreach (var t in trips)
		{
			var e = CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date);
			items.Add((t.Date, 0, new CarRowItem
			{
				Icon = "🛣", Title = $"{t.Purpose}" + (t.IsAuto ? " · 자동" : "") + (string.IsNullOrWhiteSpace(t.To) || t.IsAuto ? "" : $" ({t.To})"),
				Sub = string.Join(" · ", new[] { e is decimal x && x > 0 ? $"기름값 약 {x:N0}원" : "", t.Toll > 0 ? $"하이패스 {t.Toll:N0}" : "", t.Parking > 0 ? $"주차 {t.Parking:N0}" : "", t.Memo }.Where(s => !string.IsNullOrWhiteSpace(s))),
				Right = $"{t.Distance:0.#} km", Badge = t.Owner, BadgeColor = AppState.OwnerColor(t.Owner), Tag = t
			}, t.Toll + t.Parking));
		}
		foreach (var f in fuels)
			items.Add((f.Date, 1, new CarRowItem
			{
				Icon = "⛽", Title = string.IsNullOrWhiteSpace(f.Station) ? "주유" : f.Station,
				Sub = string.Join(" · ", new[] { f.Liters > 0 ? $"{f.Liters:0.##}L" : "", f.UnitPrice > 0 ? $"리터당 {f.UnitPrice:N0}원" : "" }.Where(s => s != "")),
				Right = $"{f.Amount:N0}원", RightColor = Color.FromArgb("#E5484D"), Badge = f.Owner, BadgeColor = AppState.OwnerColor(f.Owner), Tag = f
			}, f.Amount));
		foreach (var m in maints)
			items.Add((m.Date, 2, new CarRowItem
			{
				Icon = "🔧", Title = m.Item, Sub = m.Shop, Right = $"{m.Amount:N0}원", RightColor = Color.FromArgb("#C27C00"),
				Badge = m.Owner, BadgeColor = AppState.OwnerColor(m.Owner), Tag = m
			}, m.Amount));
		Days = items.GroupBy(i => i.date.Date).OrderByDescending(g => g.Key)
			.Select(g => new Section(g.Key.ToString("M월 d일 (ddd)"), g.OrderBy(i => i.order).Select(i => i.row),
				g.Sum(i => i.cost) is var c && c > 0 ? $"{c:N0}원" : "")).ToList();
		_rows = Days.SelectMany(s => s.Rows).OfType<CarRowItem>().ToList();
		foreach (var r in _rows) r.IsChecked = r.Tag != null && keep.Contains(r.Tag);
		UpdateChecked();
	}

	// ── 선택 모드: 체크해서 여러 개 지우기 ──
	private List<CarRowItem> _rows = new();
	[ObservableProperty] private bool _selectMode;
	[ObservableProperty] private int _checkedCount;
	public bool HasChecked => CheckedCount > 0;
	public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";
	public bool AllChecked => _rows.Count > 0 && CheckedCount == _rows.Count;
	public string AllText => AllChecked ? "전체 해제" : "전체 선택";
	public string SelectText => SelectMode ? "취소" : "선택";
	partial void OnCheckedCountChanged(int value)
	{
		OnPropertyChanged(nameof(HasChecked)); OnPropertyChanged(nameof(DeleteCheckedText));
		OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllText));
	}
	partial void OnSelectModeChanged(bool value)
	{
		if (!value) foreach (var r in _rows) r.IsChecked = false;
		UpdateChecked();
		OnPropertyChanged(nameof(SelectText));
	}
	private void UpdateChecked()
	{
		CheckedCount = _rows.Count(r => r.IsChecked);
		OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllText));
	}
	/// <summary>"선택" ↔ "취소"</summary>
	[RelayCommand] private void ToggleSelect() => SelectMode = !SelectMode;
	/// <summary>줄 누르기: 선택 모드면 체크, 아니면 원래대로 (수정/지우기 고르기)</summary>
	[RelayCommand] private Task Tap(RowItem? r)
	{
		if (r == null) return Task.CompletedTask;
		if (!SelectMode) return Open(r);
		if (r is CarRowItem c) { c.IsChecked = !c.IsChecked; UpdateChecked(); }
		return Task.CompletedTask;
	}
	/// <summary>지금 보이는 기록 모두 체크/해제</summary>
	[RelayCommand] private void ToggleAll()
	{
		var on = !AllChecked;
		foreach (var r in _rows) r.IsChecked = on;
		UpdateChecked();
	}
	[RelayCommand] private async Task DeleteChecked()
	{
		var list = _rows.Where(r => r.IsChecked && r.Tag != null).ToList();
		if (list.Count == 0) return;
		if (!await Shell.Current.DisplayAlert("삭제", $"{list.Count}개를 삭제할까요?\n(연결된 가계부 지출도 함께 삭제돼요)", "지우기", "취소")) return;
		// 한 개 지울 때와 같은 규칙 (연결된 가계부 지출도 같이), 저장은 한 번
		foreach (var r in list) CarWriter.Delete(Store, r.Tag!);
		foreach (var r in list) r.IsChecked = false;
		AppState.Save($"삭제: {list.Count}개");
		UpdateChecked();
	}

	[RelayCommand]
	private void QuickSave()
	{
		var (saved, error) = CarWriter.QuickSave(Store, new CarQuickInput
		{
			VehicleId = VehicleId, Date = QDate, Owner = QOwner, Purpose = QPurpose,
			Distance = MoneyText.Parse(QDistance) ?? 0, Toll = MoneyText.Parse(QToll) ?? 0, Parking = MoneyText.Parse(QParking) ?? 0,
			FuelAmount = MoneyText.Parse(QFuel) ?? 0, UnitPrice = MoneyText.Parse(QUnitPrice) ?? 0, PayId = QPay?.Id ?? "cash"
		});
		if (saved == null) { Toast.Show(error ?? ""); return; }
		AppState.Save($"차계부 {QDate:M.d}: {saved}");
		QDistance = ""; QToll = ""; QParking = ""; QFuel = "";
	}

	[RelayCommand]
	private async Task Open(RowItem r)
	{
		var a = await Shell.Current.DisplayActionSheet(r.Title, "닫기", "지우기", "수정");
		if (a == "수정")
		{
			var kind = r.Tag switch { FuelLog => CarRecordKind.Fuel, TripLog => CarRecordKind.Trip, _ => CarRecordKind.Maintenance };
			await VmPage.Push(CarRecordEditPage.Create(kind, r.Tag, VehicleId));
		}
		else if (a == "지우기")
		{
			CarWriter.Delete(Store, r.Tag!);
			AppState.Save("자동차 기록 삭제");
		}
	}
}

/// <summary>차계부 한 줄 + 체크 (체크는 화면에만, 저장 안 됨)</summary>
public class CarRowItem : RowItem, System.ComponentModel.INotifyPropertyChanged
{
	public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
	private bool _isChecked;
	public bool IsChecked
	{
		get => _isChecked;
		set
		{
			if (_isChecked == value) return;
			_isChecked = value;
			PropertyChanged?.Invoke(this, new(nameof(IsChecked)));
			PropertyChanged?.Invoke(this, new(nameof(CheckBg)));
		}
	}
	public Color CheckBg => IsChecked ? Color.FromArgb("#EEF2FD") : Colors.Transparent;
}

public static class CarPage
{
	/// <summary>날짜별 묶음 카드 (UI.Sections 모양 + 선택 모드 체크 칸)</summary>
	private static VerticalStackLayout CarSections(CarVM vm)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, nameof(CarVM.Days));
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(Bound(nameof(Section.Title), 15, true));
			head.Add(Bound(nameof(Section.Right), 13.5, true, "Sub"), 1);
			head.SetBinding(VisualElement.IsVisibleProperty, nameof(Section.HasTitle));
			var rows = new VerticalStackLayout();
			rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(Section.Rows));
			BindableLayout.SetItemTemplate(rows, new DataTemplate(() =>
			{
				// 체크 칸은 눌러도 직접 바뀌지 않고, 줄 누르기(TapCommand)로 바뀜
				var cb = new CheckBox { InputTransparent = true, VerticalOptions = LayoutOptions.Center, MinimumWidthRequest = 0, Margin = new Thickness(-8, 0, 4, 0) };
				cb.SetBinding(CheckBox.IsCheckedProperty, nameof(CarRowItem.IsChecked));
				cb.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(CarVM.SelectMode), source: vm));
				var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
				g.Add(cb, 0);
				g.Add(RowView(null), 1);
				g.SetBinding(VisualElement.BackgroundColorProperty, nameof(CarRowItem.CheckBg));
				var t = new TapGestureRecognizer { Command = vm.TapCommand };
				t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
				g.GestureRecognizers.Add(t);
				return g;
			}));
			return new Border { Style = Sty("Card"), Content = new VerticalStackLayout { Children = { head, rows } } };
		}));
		return v;
	}

	public static Page Create()
	{
		var vm = new CarVM();
		var page = new VmPage("차계부", vm, vm.Refresh);
		var dateRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 6 };
		dateRow.Add(Box(Date(nameof(CarVM.QDate))));
		dateRow.Add(new HorizontalStackLayout { Children = { Button("오늘", "Chip", vm.SetDateCommand, "오늘"), Button("어제", "Chip", vm.SetDateCommand, "어제") } }, 1);
		var nums = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
		nums.Add(Field("이동거리 km", Money(nameof(CarVM.QDistance))));
		nums.Add(Field("하이패스", Money(nameof(CarVM.QToll))), 1);
		nums.Add(Field("주차비", Money(nameof(CarVM.QParking))), 2);
		var fuelGrid = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
		fuelGrid.Add(Field("주유 금액", Money(nameof(CarVM.QFuel))));
		fuelGrid.Add(Field("리터당 가격", Money(nameof(CarVM.QUnitPrice))), 1);

		var quick = Card(
			CardTitle("오늘 운행 기록"),
			dateRow,
			Chips(vm, nameof(CarVM.OwnerChips), nameof(CarVM.SetOwnerCommand)),
			Chips(vm, nameof(CarVM.PurposeChips), nameof(CarVM.SetPurposeCommand)),
			nums,
			BoundHint(nameof(CarVM.Estimate)),
			new Button { Text = "⛽ 주유도 했어요", Style = Sty("Small"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 6, 0, 0), Command = vm.ToggleFuelCommand },
			new VerticalStackLayout { Children = { fuelGrid, BoundHint(nameof(CarVM.LitersPreview)) } }.Visible(nameof(CarVM.ShowFuel)),
			Field("결제 (하이패스·주차·주유를 가계부에 함께 기록)", Picker(nameof(CarVM.PayOptions), nameof(CarVM.QPay))),
			new Button { Text = "저장", Style = Sty("Primary"), Margin = new Thickness(0, 10, 0, 0), Command = vm.QuickSaveCommand });

		var noCar = Card(CardTitle("차량을 먼저 등록해 주세요"), Hint("차 이름과 연비를 넣으면 이동거리만으로 기름값을 계산해 드려요. 회사까지 거리를 넣으면 평일 출퇴근도 자동으로 기록돼요."),
			Button("＋ 차량 등록", "Primary", vm.AddVehicleCommand)).Visible(nameof(CarVM.NoVehicle));

		var vehicles = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Margin = new Thickness(12, 4, 12, 0) };
		vehicles.Add(Chips(vm, nameof(CarVM.VehicleChips), nameof(CarVM.SetVehicleCommand)));
		vehicles.Add(new HorizontalStackLayout { Spacing = 4, Children = { Button("차량 정보", "Small", vm.EditVehicleCommand), Button("＋", "Small", vm.AddVehicleCommand) } }, 1);

		// 기록 목록 머리: [전체 선택] (선택 모드일 때) / [선택] ↔ [취소]
		var listHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 6, Margin = new Thickness(16, 6, 16, 0) };
		listHead.Add(new Label { Text = "기록", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Col("Text"), VerticalOptions = LayoutOptions.Center });
		listHead.Add(BoundButton(nameof(CarVM.AllText), "Small", vm.ToggleAllCommand).Visible(nameof(CarVM.SelectMode)), 1);
		listHead.Add(BoundButton(nameof(CarVM.SelectText), "Small", vm.ToggleSelectCommand), 2);
		listHead.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(CarVM.Days) + ".Count", converter: new HasValueConverter()));

		var main = new VerticalStackLayout
		{
			Children =
			{
				quick,
				Nav(nameof(CarVM.MonthLabel), vm.PrevMonthCommand, vm.NextMonthCommand),
				Card(Bound(nameof(CarVM.Summary), 15, true), Bound(nameof(CarVM.Summary2), 13, color: "Sub"),
					new Button { Text = "🔧 정비 기록 추가", Style = Sty("Small"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 6, 0, 0), Command = vm.AddMaintenanceCommand }),
				listHead,
				CarSections(vm)
			}
		}.Visible(nameof(CarVM.NoVehicle), invert: true);

		// 선택 삭제 (체크가 1개 이상일 때, 화면 아래)
		var delChecked = new Button { BackgroundColor = Col("Expense"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 12, HeightRequest = 48, Margin = new Thickness(16, 6, 16, 12), Command = vm.DeleteCheckedCommand };
		delChecked.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(CarVM.DeleteCheckedText));
		delChecked.SetBinding(VisualElement.IsVisibleProperty, nameof(CarVM.HasChecked));
		var root = new Grid { RowDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		root.Add(new ScrollView { Content = Stack(noCar, vehicles, main) }, 0, 0);
		root.Add(delChecked, 0, 1);
		page.Content = root;
		return page;
	}
}

// ═══════════════════════════════ 차계부 기록 수정 ═══════════════════════════════
public partial class CarRecordEditVM : ObservableObject
{
	private static LedgerStore Store => AppState.Store;
	private readonly object? _original;
	public CarRecordKind Kind { get; }
	public bool IsTrip => Kind == CarRecordKind.Trip;
	public bool IsFuel => Kind == CarRecordKind.Fuel;
	public bool IsMaint => Kind == CarRecordKind.Maintenance;
	private readonly string _vehicleId;

	[ObservableProperty] private DateTime _date = DateTime.Today;
	[ObservableProperty] private string _owner = AppState.Me;
	[ObservableProperty] private string _purpose = "출퇴근";
	[ObservableProperty] private string _distance = "";
	[ObservableProperty] private string _toll = "";
	[ObservableProperty] private string _parking = "";
	[ObservableProperty] private string _amount = "";
	[ObservableProperty] private string _unitPrice = "";
	[ObservableProperty] private string _liters = "";
	[ObservableProperty] private string _station = "";
	[ObservableProperty] private string _item = "엔진오일";
	[ObservableProperty] private string _shop = "";
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private bool _link = true;
	[ObservableProperty] private Opt? _pay;
	[ObservableProperty] private List<Opt> _payOptions = new();
	[ObservableProperty] private string _error = "";
	public List<Chip> OwnerChips => Owners.List.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	public List<Chip> PurposeChips => Store.Data.TripPurposes.Select(p => new Chip(p, p == Purpose)).ToList();
	public List<Chip> ItemChips => Defaults.MaintenanceItems.Select(p => new Chip(p, p == Item)).ToList();
	partial void OnOwnerChanged(string value) { OnPropertyChanged(nameof(OwnerChips)); }
	partial void OnPurposeChanged(string value) => OnPropertyChanged(nameof(PurposeChips));
	partial void OnItemChanged(string value) => OnPropertyChanged(nameof(ItemChips));

	public CarRecordEditVM(CarRecordKind kind, object? log, string vehicleId)
	{
		Kind = kind; _original = log; _vehicleId = vehicleId;
		string entryId = "";
		switch (log)
		{
			case TripLog t:
				_vehicleId = t.VehicleId; _date = t.Date; _owner = t.Owner; _purpose = t.Purpose; _distance = t.Distance.ToString("0.#");
				_toll = t.Toll > 0 ? t.Toll.ToString("N0") : ""; _parking = t.Parking > 0 ? t.Parking.ToString("N0") : ""; _memo = t.Memo; entryId = t.EntryId; break;
			case FuelLog f:
				_vehicleId = f.VehicleId; _date = f.Date; _owner = f.Owner; _amount = f.Amount.ToString("N0"); _unitPrice = f.UnitPrice > 0 ? f.UnitPrice.ToString("N0") : "";
				_liters = f.Liters > 0 ? f.Liters.ToString("0.##") : ""; _station = f.Station; _memo = f.Memo; entryId = f.EntryId; break;
			case MaintenanceLog m:
				_vehicleId = m.VehicleId; _date = m.Date; _owner = m.Owner; _item = m.Item; _amount = m.Amount > 0 ? m.Amount.ToString("N0") : ""; _shop = m.Shop; _memo = m.Memo; entryId = m.EntryId; break;
		}
		_payOptions = PayOpts.For(_owner);
		var e = Store.Data.Entries.FirstOrDefault(x => x.Id == entryId);
		if (log != null) _link = e != null;
		var pid = e == null ? CarWriter.LastPayId(Store.Data) : !string.IsNullOrEmpty(e.CardId) ? e.CardId : e.Method == PayMethods.Bank ? "bank" : "cash";
		_pay = _payOptions.FirstOrDefault(o => o.Id == pid) ?? _payOptions.FirstOrDefault();
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetPurpose(string p) => Purpose = p;
	[RelayCommand] private void SetItem(string p) => Item = p;

	[RelayCommand]
	private async Task Save()
	{
		var d = Store.Data;
		var vName = d.Vehicles.FirstOrDefault(v => v.Id == _vehicleId)?.Name ?? "차량";
		var (method, cardId) = PayOpts.Split(Pay?.Id ?? "cash");
		bool link = Link && Pay?.Id != "none";
		string Sync(string entryId, decimal cost, string cat, string desc) =>
			CarWriter.SyncEntry(Store, entryId, link, cost, cat, desc, Date, Owner, method, cardId, "", Memo);
		if (IsFuel)
		{
			var amount = MoneyText.Parse(Amount) ?? 0; var liters = MoneyText.Parse(Liters) ?? 0; var unit = MoneyText.Parse(UnitPrice) ?? 0;
			if (amount <= 0) { Error = "결제 금액을 입력해 주세요."; return; }
			if (liters <= 0 && unit > 0) liters = Math.Round(amount / unit, 2);
			var f = _original as FuelLog ?? new FuelLog { VehicleId = _vehicleId, FuelType = d.Vehicles.FirstOrDefault(v => v.Id == _vehicleId)?.FuelType ?? "휘발유" };
			f.Date = Date.Date; f.Owner = Owner; f.Amount = amount; f.Liters = liters; f.UnitPrice = unit > 0 ? unit : liters > 0 ? Math.Round(amount / liters, 0) : 0;
			f.Station = Station.Trim(); f.Memo = Memo.Trim();
			if (_original == null) d.FuelLogs.Add(f);
			f.EntryId = Sync(f.EntryId, amount, "주유비", $"{vName} 주유" + (f.Station != "" ? $" · {f.Station}" : "") + (liters > 0 ? $" ({liters:0.#}L)" : ""));
		}
		else if (IsTrip)
		{
			var dist = MoneyText.Parse(Distance) ?? 0;
			if (dist <= 0) { Error = "이동 거리(km)를 입력해 주세요."; return; }
			var t = _original as TripLog ?? new TripLog { VehicleId = _vehicleId };
			t.Date = Date.Date; t.Owner = Owner; t.Purpose = string.IsNullOrWhiteSpace(Purpose) ? "기타" : Purpose.Trim(); t.Distance = dist;
			t.Toll = MoneyText.Parse(Toll) ?? 0; t.Parking = MoneyText.Parse(Parking) ?? 0; t.Memo = Memo.Trim();
			if (!d.TripPurposes.Contains(t.Purpose)) d.TripPurposes.Add(t.Purpose);
			if (_original == null) d.Trips.Add(t);
			t.EntryId = Sync(t.EntryId, t.Toll + t.Parking, "주차/통행료", $"{vName} {t.Purpose}" + (t.To != "" ? $" ({t.To})" : "") + " 하이패스/주차");
		}
		else
		{
			if (string.IsNullOrWhiteSpace(Item)) { Error = "정비 항목을 입력해 주세요."; return; }
			var amount = MoneyText.Parse(Amount) ?? 0;
			var m = _original as MaintenanceLog ?? new MaintenanceLog { VehicleId = _vehicleId };
			m.Date = Date.Date; m.Owner = Owner; m.Item = Item.Trim(); m.Shop = Shop.Trim(); m.Amount = amount; m.Memo = Memo.Trim();
			if (_original == null) d.Maintenances.Add(m);
			m.EntryId = Sync(m.EntryId, amount, m.Item is "자동차보험" or "자동차세" ? "자동차보험/세금" : "차량정비", $"{vName} {m.Item}" + (m.Shop != "" ? $" · {m.Shop}" : ""));
		}
		AppState.Save($"{(IsFuel ? "주유" : IsTrip ? "운행" : "정비")} 기록 {(_original == null ? "추가" : "수정")}");
		await VmPage.Pop();
	}
}

public static class CarRecordEditPage
{
	public static Page Create(CarRecordKind kind, object? log, string vehicleId)
	{
		var vm = new CarRecordEditVM(kind, log, vehicleId);
		var name = kind switch { CarRecordKind.Fuel => "주유", CarRecordKind.Trip => "운행", _ => "정비" };
		var page = new VmPage($"{name} 기록", vm, null);
		var trip = new VerticalStackLayout
		{
			Children =
			{
				new Label { Text = "목적", Style = Sty("Field") }, Chips(vm, nameof(CarRecordEditVM.PurposeChips), nameof(CarRecordEditVM.SetPurposeCommand)),
				Field("이동거리 km", Money(nameof(CarRecordEditVM.Distance))),
				Field("하이패스", Money(nameof(CarRecordEditVM.Toll))),
				Field("주차비", Money(nameof(CarRecordEditVM.Parking)))
			}
		}.Visible(nameof(CarRecordEditVM.IsTrip));
		var fuel = new VerticalStackLayout
		{
			Children =
			{
				Field("주유 금액", Money(nameof(CarRecordEditVM.Amount))),
				Field("리터당 가격", Money(nameof(CarRecordEditVM.UnitPrice))),
				Field("주유량 L (선택)", Entry(nameof(CarRecordEditVM.Liters), "", Keyboard.Numeric)),
				Field("주유소 (선택)", Entry(nameof(CarRecordEditVM.Station)))
			}
		}.Visible(nameof(CarRecordEditVM.IsFuel));
		var maint = new VerticalStackLayout
		{
			Children =
			{
				new Label { Text = "항목", Style = Sty("Field") }, Chips(vm, nameof(CarRecordEditVM.ItemChips), nameof(CarRecordEditVM.SetItemCommand)),
				Field("직접 입력", Entry(nameof(CarRecordEditVM.Item))),
				Field("금액", Money(nameof(CarRecordEditVM.Amount))),
				Field("정비소 (선택)", Entry(nameof(CarRecordEditVM.Shop)))
			}
		}.Visible(nameof(CarRecordEditVM.IsMaint));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				Field("날짜", Date(nameof(CarRecordEditVM.Date))),
				new Label { Text = "누가", Style = Sty("Field") }, Chips(vm, nameof(CarRecordEditVM.OwnerChips), nameof(CarRecordEditVM.SetOwnerCommand)),
				trip, fuel, maint,
				Field("메모 (선택)", Entry(nameof(CarRecordEditVM.Memo))),
				SwitchRow("가계부 지출로도 기록", nameof(CarRecordEditVM.Link)),
				Field("결제", Picker(nameof(CarRecordEditVM.PayOptions), nameof(CarRecordEditVM.Pay))),
				Bound(nameof(CarRecordEditVM.Error), 13, color: "Up").Visible(nameof(CarRecordEditVM.Error))
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════════════ 차량 정보 ═══════════════════════════════
public partial class VehicleEditVM : ObservableObject
{
	private static LedgerStore Store => AppState.Store;
	private readonly VehicleInfo? _original;
	[ObservableProperty] private string _name = "";
	[ObservableProperty] private string _owner = AppState.Me;
	[ObservableProperty] private string _plate = "";
	[ObservableProperty] private string _fuelType = "휘발유";
	[ObservableProperty] private string _efficiency = "";
	[ObservableProperty] private string _defaultPrice = "";
	[ObservableProperty] private bool _commute;
	[ObservableProperty] private string _commuteKm = "";
	[ObservableProperty] private string _commuteOwner = AppState.Me;
	[ObservableProperty] private DateTime _commuteStart = DateTime.Today;
	[ObservableProperty] private bool _isSold;
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _original != null;
	public List<Chip> OwnerChips => Owners.List.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	public List<Chip> FuelChips => Defaults.FuelTypes.Select(f => new Chip(f, f == FuelType)).ToList();
	public List<Chip> CommuteOwnerChips => new[] { Owners.Husband, Owners.Wife }.Select(o => new Chip(o, o == CommuteOwner, AppState.OwnerColor(o))).ToList();
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnFuelTypeChanged(string value) => OnPropertyChanged(nameof(FuelChips));
	partial void OnCommuteOwnerChanged(string value) => OnPropertyChanged(nameof(CommuteOwnerChips));

	public VehicleEditVM(VehicleInfo? v)
	{
		_original = v;
		if (v == null) return;
		_name = v.Name; _owner = v.Owner; _plate = v.Plate; _fuelType = v.FuelType;
		_efficiency = v.OfficialEfficiency > 0 ? v.OfficialEfficiency.ToString("0.#") : ""; _defaultPrice = v.DefaultFuelPrice > 0 ? v.DefaultFuelPrice.ToString("N0") : "";
		_commute = v.CommuteEnabled; _commuteKm = v.CommuteOneWayKm > 0 ? v.CommuteOneWayKm.ToString("0.#") : "";
		_commuteOwner = string.IsNullOrEmpty(v.CommuteOwner) ? v.Owner : v.CommuteOwner;
		_commuteStart = v.CommuteLastDate?.AddDays(1) ?? DateTime.Today;
		if (_commuteStart > DateTime.Today) _commuteStart = DateTime.Today;
		_isSold = v.IsSold;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetFuel(string f) => FuelType = f;
	[RelayCommand] private void SetCommuteOwner(string o) => CommuteOwner = o;

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrWhiteSpace(Name)) { Error = "차 이름을 입력해 주세요 (예: 아반떼)."; return; }
		var km = MoneyText.Parse(CommuteKm) ?? 0;
		if (Commute && km <= 0) { Error = "회사까지 거리(편도 km)를 넣어주세요."; return; }
		var v = _original ?? new VehicleInfo();
		v.Name = Name.Trim(); v.Owner = Owner; v.Plate = Plate.Trim(); v.FuelType = FuelType;
		v.OfficialEfficiency = MoneyText.Parse(Efficiency) ?? 0; v.DefaultFuelPrice = MoneyText.Parse(DefaultPrice) ?? 0;
		bool turningOn = Commute && !v.CommuteEnabled;
		v.CommuteEnabled = Commute; v.CommuteOneWayKm = km; v.CommuteOwner = CommuteOwner;
		// PC와 같은 규칙: 새로 켰거나 시작일을 앞당기면 그 날부터 생성 (이미 있는 날은 건너뜀)
		if (turningOn || (Commute && (v.CommuteLastDate == null || CommuteStart.Date <= v.CommuteLastDate.Value.Date)))
			v.CommuteLastDate = CommuteStart.Date.AddDays(-1);
		v.IsSold = IsSold;
		if (_original == null) Store.Data.Vehicles.Add(v);
		AppState.Save($"차량 {(IsEdit ? "수정" : "등록")}: {v.Name}");
		Store.ProcessCommutes();
		await VmPage.Pop();
	}
}

public static class VehicleEditPage
{
	public static Page Create(VehicleInfo? v)
	{
		var vm = new VehicleEditVM(v);
		var page = new VmPage(v == null ? "차량 등록" : "차량 정보", vm, null);
		var commute = new VerticalStackLayout
		{
			Children =
			{
				Field("회사까지 거리 (편도 km)", Entry(nameof(VehicleEditVM.CommuteKm), "예: 18", Keyboard.Numeric)),
				new Label { Text = "출퇴근하는 사람", Style = Sty("Field") }, Chips(vm, nameof(VehicleEditVM.CommuteOwnerChips), nameof(VehicleEditVM.SetCommuteOwnerCommand)),
				Field("이 날부터 기록", Date(nameof(VehicleEditVM.CommuteStart))),
				Hint("주말·공휴일은 빼고 평일마다 왕복 거리가 자동으로 기록돼요. 연차 등으로 안 간 날은 그 기록을 지우면 다시 생기지 않아요.")
			}
		}.Visible(nameof(VehicleEditVM.Commute));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				Field("차 이름", Entry(nameof(VehicleEditVM.Name), "예: 우리 아반떼")),
				new Label { Text = "주인", Style = Sty("Field") }, Chips(vm, nameof(VehicleEditVM.OwnerChips), nameof(VehicleEditVM.SetOwnerCommand)),
				Field("차량번호 (선택)", Entry(nameof(VehicleEditVM.Plate))),
				new Label { Text = "연료", Style = Sty("Field") }, Chips(vm, nameof(VehicleEditVM.FuelChips), nameof(VehicleEditVM.SetFuelCommand)),
				Field("내 차 연비 (km/L)", Entry(nameof(VehicleEditVM.Efficiency), "예: 13.5", Keyboard.Numeric)),
				Field("기준 기름값 (주유 기록이 없을 때)", Money(nameof(VehicleEditVM.DefaultPrice))),
				SwitchRow("평일 출퇴근 자동 기록", nameof(VehicleEditVM.Commute)),
				commute,
				SwitchRow("판매함 (목록에서 숨김)", nameof(VehicleEditVM.IsSold)),
				Bound(nameof(VehicleEditVM.Error), 13, color: "Up").Visible(nameof(VehicleEditVM.Error))
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}
