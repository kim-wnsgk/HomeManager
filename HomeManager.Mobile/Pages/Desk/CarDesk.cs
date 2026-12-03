using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>
/// 맥 차계부 화면 — PC(WPF) HomeManager.Transaction/Views/CarView.xaml 을 옮김.
/// 머리글(아이콘·"차계부"·날짜·되돌리기)은 Desktop.Frame이 붙이고, 여기서는 내용만 만듦.
/// </summary>
public static class CarDesk
{
	public static Page Create()
	{
		CarDeskView? v = null;
		var page = new DK.DPage("차계부", () => v?.Refresh());
		v = new CarDeskView();
		page.Content = v.Root;
		return page;
	}
}

/// <summary>CarView + CarViewModel(+CarDaily) 를 코드로 옮긴 것</summary>
internal sealed class CarDeskView
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	// ── 기간 (WPF PeriodPageBase) ──
	private const string Monthly = "월별", Custom = "직접 선택";
	private static readonly string[] PeriodList = { Monthly, "최근 3개월", "최근 6개월", "올해", "작년", "전체", Custom };
	private static (DateTime from, DateTime to) Range(string p)
	{
		var t = DateTime.Today; var m = new DateTime(t.Year, t.Month, 1);
		return p switch
		{
			"최근 3개월" => (m.AddMonths(-2), m.AddMonths(1).AddDays(-1)),
			"최근 6개월" => (m.AddMonths(-5), m.AddMonths(1).AddDays(-1)),
			"올해" => (new DateTime(t.Year, 1, 1), new DateTime(t.Year, 12, 31)),
			"작년" => (new DateTime(t.Year - 1, 1, 1), new DateTime(t.Year - 1, 12, 31)),
			"전체" => (new DateTime(2000, 1, 1), new DateTime(2100, 12, 31)),
			_ => (m, m.AddMonths(1).AddDays(-1)),
		};
	}

	private string _period = Monthly;
	private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	private DateTime _from, _to;
	private string _vehicleId = "";
	private string _subTab = "날짜별";

	// ── 빠른 입력 ──
	private DateTime _qDate = DateTime.Today;
	private string _qOwner = "";
	private string _qVehicleId = "";
	private string _qPurpose = "출퇴근";
	private string _qDistance = "", _qToll = "", _qFuel = "", _qUnitPrice = "";
	private string _qPayId = "";
	private List<Opt> _payOptions = new();
	private List<VehicleInfo> _qVehicles = new();
	private List<VehicleInfo> _vehicleList = new();

	private static string Owner => AppState.Owner;
	private static string DefaultOwner => Owner == Owners.All ? AppState.Me : Owner;
	private string DefaultVehicle => !string.IsNullOrEmpty(_vehicleId) ? _vehicleId
		: Data.Vehicles.Where(v => !v.IsSold).OrderByDescending(v => v.Owner == DefaultOwner).FirstOrDefault()?.Id ?? "";

	// ── 화면 ──
	public View Root { get; }
	private readonly ContentView _summary = new(), _reminders = new(), _list = new(), _vehicles = new(), _costBars = new(), _purposeBars = new(), _monthly = new();
	private Action<IList<string>, int> _setVehiclePicker = null!;
	private Label _monthLabel = null!;
	private View _thisMonthButton = null!, _customRange = null!;
	private Label _rangeText = null!;
	private DatePicker _fromPicker = null!, _toPicker = null!;
	private Action<IList<string>, int> _setPeriodPicker = null!;
	private Action<string> _drawTabs = null!;
	// 빠른 입력 칸
	private DatePicker _qDatePicker = null!;
	private Action<IList<string>, int> _setQVehicle = null!, _setQPay = null!;
	private ContentView _qOwnerBox = null!;
	private Entry _qDistanceEntry = null!, _qTollEntry = null!, _qFuelEntry = null!, _qUnitEntry = null!;
	private Label _qEstimate = null!, _qLiters = null!, _qMessage = null!;

	public CarDeskView()
	{
		(_from, _to) = (_month, _month.AddMonths(1).AddDays(-1));

		// 왼쪽: 기록 목록 카드 / 오른쪽: 빠른 입력·우리 차·통계 (WPF Grid * / 16 / 360)
		var left = DK.Card(DK.Stack(0, BuildTabs(), BuildSelectBar(), _list));
		left.VerticalOptions = LayoutOptions.Start;
		var right = new VerticalStackLayout
		{
			Children =
			{
				WithMargin(BuildQuick(), 0, 0, 0, 16),
				WithMargin(DK.Card(_vehicles), 0, 0, 0, 16),
				WithMargin(DK.Card(DK.Stack(0, DK.CardTitle("비용 구성"), _costBars)), 0, 0, 0, 16),
				WithMargin(DK.Card(DK.Stack(0, DK.CardTitle("이동 목적별 거리"), _purposeBars)), 0, 0, 0, 16),
				DK.Card(DK.Stack(0, DK.CardTitle("월별 차량비 (주유+정비)"), _monthly)),
			}
		};
		var body = DK.Cols("*,16,360", 0, left, new ContentView(), right);

		_reminders.Margin = new Thickness(0, 0, 0, 12);
		_summary.Margin = new Thickness(0, 0, 0, 10);
		Root = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(0, 0, 6, 10),
				Children = { BuildTop(), _summary, _reminders, body }
			}
		};
	}

	private static T WithMargin<T>(T v, double l, double t, double r, double b) where T : View { v.Margin = new Thickness(l, t, r, b); return v; }

	// ═════════════ 위: 차량 / 기간 / 버튼 ═════════════
	private View BuildTop()
	{
		var (vehBox, _, setVeh) = CarKit.Pick(new[] { "모든 차량" }, 0, i =>
		{
			_vehicleId = i <= 0 || i > _vehicleList.Count ? "" : _vehicleList[i - 1].Id;
			Refresh();
		});
		_setVehiclePicker = setVeh;
		vehBox.WidthRequest = 140; vehBox.Margin = new Thickness(0, 0, 10, 0);

		// PeriodBar: ◀ 2026년 11월 ▶ [이번 달] [월별▾] (직접 선택 날짜) (기간 글자)
		_monthLabel = new Label { FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, MinimumWidthRequest = 104, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center };
		View arrow(string icon, int step)
		{
			var b = new Border { StrokeThickness = 0, BackgroundColor = Colors.Transparent, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(10, 4), Content = Desktop.Icon(icon, DK.Text, 12) };
			Desktop.Tap(b, () => { _period = Monthly; _month = _month.AddMonths(step); SetMonthRange(); }, DK.Hover);
			ToolTipProperties.SetText(b, step < 0 ? "이전 달" : "다음 달");
			return b;
		}
		var monthBox = new Border
		{
			BackgroundColor = Colors.White, Stroke = DK.FieldLine, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = 2, HeightRequest = 36, VerticalOptions = LayoutOptions.Center,
			Content = new HorizontalStackLayout { Children = { arrow(CarKit.IconLeft, -1), _monthLabel, arrow(CarKit.IconRight, 1) } }
		};
		var thisMonth = DK.SecondaryButton("이번 달", () => { _period = Monthly; _month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); SetMonthRange(); });
		thisMonth.Padding = new Thickness(12, 0); thisMonth.HeightRequest = 32; thisMonth.Margin = new Thickness(8, 0, 0, 0);
		thisMonth.VerticalOptions = LayoutOptions.Center;
		((Label)((HorizontalStackLayout)thisMonth.Content!).Children[0]).FontSize = 12;
		_thisMonthButton = thisMonth;

		var (perBox, _, setPer) = CarKit.Pick(PeriodList, 0, i =>
		{
			_period = PeriodList[i];
			if (_period == Monthly) SetMonthRange();
			else if (_period == Custom) Refresh();
			else { (_from, _to) = Range(_period); Refresh(); }
		});
		_setPeriodPicker = setPer;
		perBox.WidthRequest = 118; perBox.Margin = new Thickness(10, 0, 0, 0);
		ToolTipProperties.SetText(perBox, "여러 달을 한 번에 보기");

		var (fromBox, fromP) = CarKit.Date(_from, d => { if (_refreshing) return; _from = d; Refresh(); });
		var (toBox, toP) = CarKit.Date(_to, d => { if (_refreshing) return; _to = d; Refresh(); });
		_fromPicker = fromP; _toPicker = toP;
		fromBox.WidthRequest = 130; toBox.WidthRequest = 130;
		_customRange = new HorizontalStackLayout
		{
			Margin = new Thickness(10, 0, 0, 0),
			Children = { fromBox, new Label { Text = "~", TextColor = DK.Sub, Margin = new Thickness(6, 0), VerticalOptions = LayoutOptions.Center }, toBox }
		};
		_rangeText = DK.SubText("");
		_rangeText.VerticalOptions = LayoutOptions.Center; _rangeText.Margin = new Thickness(10, 0, 0, 0);

		var leftRow = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { vehBox, monthBox, thisMonth, perBox, _customRange, _rangeText } };

		// 오른쪽: ＋ 운행 (상세) / ＋ 주유 (상세) / ＋ 정비 + (PC 머리글의) 운행·주유 기록
		var rightRow = new HorizontalStackLayout
		{
			Spacing = 6, VerticalOptions = LayoutOptions.Center,
			Children =
			{
				DK.SecondaryButton("＋ 운행 (상세)", () => AddRecord(CarRecordKind.Trip)),
				DK.SecondaryButton("＋ 주유 (상세)", () => AddRecord(CarRecordKind.Fuel)),
				DK.SecondaryButton("＋ 정비", () => AddRecord(CarRecordKind.Maintenance)),
				WithMargin(DK.PrimaryButton("운행·주유 기록", FocusQuickInput, Desktop.Icons.Plus), 6, 0, 0, 0),
			}
		};
		var g = DK.Cols("*,Auto", 10, leftRow, rightRow);
		g.Margin = new Thickness(0, 0, 0, 12);
		return g;
	}

	private void SetMonthRange()
	{
		(_from, _to) = (_month, _month.AddMonths(1).AddDays(-1));
		Refresh();
	}

	private void RefreshTop()
	{
		_vehicleList = Data.Vehicles.Where(v => !v.IsSold).ToList();
		if (_vehicleId != "" && !_vehicleList.Any(v => v.Id == _vehicleId)) _vehicleId = "";
		_setVehiclePicker(new[] { "모든 차량" }.Concat(_vehicleList.Select(v => v.Name)).ToList(), _vehicleList.FindIndex(v => v.Id == _vehicleId) + 1);

		bool monthMode = _period == Monthly;
		_monthLabel.Text = monthMode ? _month.ToString("yyyy년 M월") : _period;
		_monthLabel.TextColor = monthMode ? DK.Text : DK.Sub;
		_thisMonthButton.IsVisible = !(_month.Year == DateTime.Today.Year && _month.Month == DateTime.Today.Month);
		_setPeriodPicker(PeriodList, Array.IndexOf(PeriodList, _period));
		_customRange.IsVisible = _period == Custom;
		_fromPicker.Date = _from; _toPicker.Date = _to;
		_rangeText.IsVisible = !monthMode && _period != Custom;
		_rangeText.Text = $"{_from:yyyy.MM.dd} ~ {_to:yyyy.MM.dd}";
	}

	// ═════════════ 기록 목록 탭 ═════════════
	private View BuildTabs()
	{
		var row = new HorizontalStackLayout();
		var items = new[] { ("날짜별", "날짜별", (string?)Desktop.Icons.Calendar), ("주유", "주유 기록", null), ("운행", "운행 기록", null), ("정비", "정비 기록", null) };
		void draw(string sel)
		{
			row.Children.Clear();
			foreach (var (key, title, icon) in items)
			{
				var on = key == sel;
				var fg = on ? Colors.White : DK.Sub;
				var h = new HorizontalStackLayout { Spacing = 7 };
				if (icon != null) h.Add(Desktop.Icon(icon, fg, 14));
				h.Add(new Label { Text = title, FontSize = 14, TextColor = fg, FontAttributes = on ? FontAttributes.Bold : FontAttributes.None, VerticalOptions = LayoutOptions.Center });
				var b = new Border
				{
					BackgroundColor = on ? DK.Primary : Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 },
					Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 2, 0), Content = h,
				};
				var k = key;
				Desktop.Tap(b, () => { _subTab = k; _checked.Clear(); draw(k); Refresh(); }, on ? null : DK.Bg);
				row.Add(b);
			}
		}
		draw(_subTab);
		_drawTabs = draw;
		return new Border
		{
			BackgroundColor = DK.Bg, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 11 }, Padding = 4,
			Margin = new Thickness(0, 0, 0, 10), HorizontalOptions = LayoutOptions.Start, Content = row,
		};
	}

	// ═════════════ 빠른 입력 (오른쪽 위) ═════════════
	private View BuildQuick()
	{
		var title = new HorizontalStackLayout
		{
			Margin = new Thickness(0, 0, 0, 4),
			Children =
			{
				WithMargin(Desktop.Icon(Desktop.Icons.Memo, DK.Primary, 15), 0, 0, 8, 0),
				new Label { Text = "빠른 입력", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center },
			}
		};

		var (dateBox, dp) = CarKit.Date(_qDate, d => { _qDate = d; UpdateEstimate(); });
		_qDatePicker = dp;
		var (vehBox, _, setVeh) = CarKit.Pick(Array.Empty<string>(), 0, i =>
		{
			if (i >= 0 && i < _qVehicles.Count) _qVehicleId = _qVehicles[i].Id;
			UpdateEstimate();
		});
		_setQVehicle = setVeh;
		var dateLinks = new HorizontalStackLayout
		{
			Margin = new Thickness(0, 4, 0, 0),
			Children = { CarKit.Link("오늘", () => SetQDate(0)), CarKit.Link("어제", () => SetQDate(-1)), CarKit.Link("그제", () => SetQDate(-2)) }
		};

		_qOwnerBox = new ContentView { Margin = new Thickness(0, 8, 0, 0) };

		var (distBox, distE) = CarKit.Text("", s => { _qDistance = s; UpdateEstimate(); }, right: true, number: true);
		var (tollBox, tollE) = CarKit.Text("", s => _qToll = s, right: true, number: true);
		_qDistanceEntry = distE; _qTollEntry = tollE;
		_qEstimate = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, Margin = new Thickness(0, 6, 0, 0), LineBreakMode = LineBreakMode.WordWrap };
		var (purposeBox, _) = CarKit.Combo(_qPurpose, () => Data.TripPurposes, s => _qPurpose = s, "목적");

		var (fuelBox, fuelE) = CarKit.Text("", s => { _qFuel = s; UpdateLiters(); }, right: true, number: true);
		var (unitBox, unitE) = CarKit.Text("", s => { _qUnitPrice = s; UpdateLiters(); }, right: true, number: true);
		_qFuelEntry = fuelE; _qUnitEntry = unitE;
		_qLiters = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 6, 0, 0) };

		var (payBox, _, setPay) = CarKit.Pick(Array.Empty<string>(), 0, i => { if (i >= 0 && i < _payOptions.Count) _qPayId = _payOptions[i].Id; });
		_setQPay = setPay;
		var payLabel = DK.FieldLabel("결제 (하이패스·주유 → 가계부 지출로 자동 기록)");
		payLabel.Margin = new Thickness(0, 14, 0, 4);

		var save = DK.PrimaryButton("저장", () => _ = QuickSave(), CarKit.IconSave);
		save.Margin = new Thickness(0, 14, 0, 0); save.Padding = new Thickness(16, 10); save.HorizontalOptions = LayoutOptions.Fill;
		_qMessage = new Label { FontSize = 12, TextColor = DK.Success, Margin = new Thickness(0, 8, 0, 0), LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };

		var card = DK.Card(DK.Stack(0,
			title,
			CarKit.Two(CarKit.Field("날짜", dateBox), CarKit.Field("차량", vehBox), 10),
			dateLinks,
			_qOwnerBox,
			CarKit.L("운행", 12.5, DK.Primary, true, new Thickness(0, 14, 0, 0)),
			CarKit.Two(CarKit.Field("이동거리 (km)", distBox), CarKit.Field("하이패스 (원)", tollBox), 10),
			_qEstimate,
			CarKit.Field("목적", purposeBox),
			CarKit.L("주유", 12.5, DK.Expense, true, new Thickness(0, 14, 0, 0)),
			CarKit.Two(CarKit.Field("주유 금액 (원)", fuelBox), CarKit.Field("리터당 가격 (선택)", unitBox), 10),
			_qLiters,
			payLabel, payBox,
			save,
			_qMessage));
		card.Stroke = Color.FromArgb("#C9D6F7"); card.StrokeThickness = 1.5;
		return card;
	}

	private void SetQDate(int days) { _qDate = DateTime.Today.AddDays(days); _qDatePicker.Date = _qDate; UpdateEstimate(); }

	private void UpdateEstimate()
	{
		var t = CarCalc.EstimateText(Data, _qVehicleId, MoneyText.Parse(_qDistance) ?? 0, _qDate);
		_qEstimate.Text = t; _qEstimate.IsVisible = t != "";
	}

	private void UpdateLiters()
	{
		var a = MoneyText.Parse(_qFuel); var u = MoneyText.Parse(_qUnitPrice);
		_qLiters.Text = a > 0 && u > 0 ? $"≈ {Math.Round(a.Value / u.Value, 2):0.##} L" : "";
		_qLiters.IsVisible = _qLiters.Text != "";
	}

	private void DrawQuickOwner() =>
		_qOwnerBox.Content = CarKit.OwnerRadios(() => _qOwner, o => { _qOwner = o; RefreshPay(); });

	private void RefreshPay()
	{
		_payOptions = PayOpts.For(_qOwner);
		if (string.IsNullOrEmpty(_qPayId) || !_payOptions.Any(o => o.Id == _qPayId))
		{
			var last = CarWriter.LastPayId(Data);
			_qPayId = _payOptions.FirstOrDefault(o => o.Id == last)?.Id ?? _payOptions.FirstOrDefault()?.Id ?? "cash";
		}
		_setQPay(_payOptions.Select(o => o.Display).ToList(), _payOptions.FindIndex(o => o.Id == _qPayId));
	}

	/// <summary>WPF RefreshQuick</summary>
	private void RefreshQuick()
	{
		if (string.IsNullOrEmpty(_qOwner) || Owner != Owners.All) _qOwner = DefaultOwner;
		if (string.IsNullOrEmpty(_qVehicleId) || !Data.Vehicles.Any(v => v.Id == _qVehicleId)) _qVehicleId = DefaultVehicle;
		_qVehicles = Data.Vehicles.Where(v => !v.IsSold).ToList();
		_setQVehicle(_qVehicles.Select(v => v.Name).ToList(), Math.Max(0, _qVehicles.FindIndex(v => v.Id == _qVehicleId)));
		DrawQuickOwner();
		RefreshPay();
		if (string.IsNullOrEmpty(_qUnitPrice) && CarWriter.LastUnitPrice(Data) is var lp && lp > 0) _qUnitEntry.Text = lp.ToString("N0");
		UpdateEstimate(); UpdateLiters();
	}

	private void FocusQuickInput()
	{
		if (_subTab != "날짜별") { _subTab = "날짜별"; _checked.Clear(); _drawTabs(_subTab); Refresh(); }
		_qDistanceEntry.Focus();
	}

	private async Task QuickSave()
	{
		if (!await EnsureVehicle()) return;
		if (string.IsNullOrEmpty(_qVehicleId)) _qVehicleId = DefaultVehicle;
		var (saved, error) = CarWriter.QuickSave(Store, new CarQuickInput
		{
			VehicleId = _qVehicleId, Date = _qDate, Owner = _qOwner, Purpose = _qPurpose,
			Distance = MoneyText.Parse(_qDistance) ?? 0, Toll = MoneyText.Parse(_qToll) ?? 0,
			FuelAmount = MoneyText.Parse(_qFuel) ?? 0, UnitPrice = MoneyText.Parse(_qUnitPrice) ?? 0, Full = true, PayId = _qPayId,
		});
		if (saved == null) { ShowMessage(error ?? "", DK.Error); return; }
		var date = _qDate;
		_qDistanceEntry.Text = ""; _qTollEntry.Text = ""; _qFuelEntry.Text = "";
		AppState.Save($"차계부 {date:M.d}: {saved}");
		ShowMessage($"✔ {date:M월 d일} 저장: {saved}", DK.Success);
	}

	private void ShowMessage(string text, Color color)
	{
		_qMessage.Text = text; _qMessage.TextColor = color; _qMessage.IsVisible = text != "";
	}

	// ═════════════ 편집 창 열기 ═════════════
	private async Task<bool> EnsureVehicle()
	{
		if (Data.Vehicles.Any(v => !v.IsSold)) return true;
		await Shell.Current.DisplayAlert("자동차", "먼저 차량을 등록해 주세요. ('＋ 차량 등록' 버튼)", "확인");
		await Open(VehicleEditorDesk.Create(null, DefaultOwner));
		return false;
	}

	private async void AddRecord(CarRecordKind kind)
	{
		if (!await EnsureVehicle()) return;
		await Open(CarRecordEditorDesk.Create(kind, null, DefaultVehicle, DefaultOwner));
	}

	private static Task Open(Page p) => HomeManager.Mobile.Services.Nav.Push(p);

	private static void EditLog(object log)
	{
		var (kind, vid, owner) = log switch
		{
			FuelLog f => (CarRecordKind.Fuel, f.VehicleId, f.Owner),
			TripLog t => (CarRecordKind.Trip, t.VehicleId, t.Owner),
			MaintenanceLog m => (CarRecordKind.Maintenance, m.VehicleId, m.Owner),
			_ => (CarRecordKind.Trip, "", ""),
		};
		_ = Open(CarRecordEditorDesk.Create(kind, log, vid, owner));
	}

	// ═════════════ 새로 그리기 (WPF CarViewModel.Refresh) ═════════════
	private bool _refreshing;

	public void Refresh()
	{
		_refreshing = true;
		try { RefreshTop(); } finally { _refreshing = false; }
		bool VMatch(string id) => string.IsNullOrEmpty(_vehicleId) || id == _vehicleId;
		bool OMatch(string o) => LedgerStore.OwnerMatch(o, Owner);
		bool InRange(DateTime d) => d.Date >= _from.Date && d.Date <= _to.Date;
		string VName(string id) => Data.Vehicles.FirstOrDefault(v => v.Id == id)?.Name ?? "";
		bool multi = Data.Vehicles.Count > 1 && string.IsNullOrEmpty(_vehicleId);

		var fuels = Data.FuelLogs.Where(f => VMatch(f.VehicleId) && OMatch(f.Owner) && InRange(f.Date)).OrderByDescending(f => f.Date).ThenByDescending(f => f.Odometer).ToList();
		var trips = Data.Trips.Where(t => VMatch(t.VehicleId) && OMatch(t.Owner) && InRange(t.Date)).OrderByDescending(t => t.Date).ThenByDescending(t => t.EndOdometer).ToList();
		var maints = Data.Maintenances.Where(m => VMatch(m.VehicleId) && OMatch(m.Owner) && InRange(m.Date)).OrderByDescending(m => m.Date).ToList();
		decimal Est(TripLog t) => CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) ?? 0;

		var fuelCost = fuels.Sum(f => f.Amount);
		var liters = fuels.Sum(f => f.Liters);
		var avgUnit = liters > 0 ? Math.Round(fuelCost / liters, 0) : 0;
		var maintCost = maints.Sum(m => m.Amount);
		var tollParking = trips.Sum(t => t.Toll + t.Parking);
		var distance = trips.Sum(t => t.Distance);
		var estimated = trips.Sum(Est);
		var veh = Data.Vehicles.FirstOrDefault(v => v.Id == _vehicleId)
			   ?? Data.Vehicles.Where(v => !v.IsSold).OrderByDescending(v => trips.Count(t => t.VehicleId == v.Id)).FirstOrDefault();
		var price = veh == null ? null : CarCalc.PriceAt(Data, veh.Id, DateTime.Today);
		var effText = veh != null && veh.OfficialEfficiency > 0 ? $"{veh.OfficialEfficiency:0.#} km/L" : "-";
		var effSub = veh == null ? "" : veh.OfficialEfficiency <= 0 ? "차량 정보에서 연비를 넣어주세요"
				   : price is { } p ? $"1km당 기름값 약 {p.price / veh.OfficialEfficiency:N0}원" : "기름값 기록이 없어요";
		var costPerKm = distance > 0 ? $"{(estimated + maintCost + tollParking) / distance:N0}원/km" : "-";
		var lastPrice = price is { } lp ? $"기준 기름값 {lp.price:N0}원/L ({lp.source})" : "";

		// 요약 5칸
		View tile(string label, string value, Color color, string sub)
		{
			var v = new Label { Text = value, FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = color, Margin = new Thickness(0, 4, 0, 0), LineBreakMode = LineBreakMode.WordWrap };
			var s = DK.SubText(sub); s.Margin = new Thickness(0, 4, 0, 0);
			return DK.Card(DK.Stack(0, new Label { Text = label, FontSize = 12, TextColor = DK.Sub }, v, s));
		}
		_summary.Content = DK.Cols("*,*,*,*,*", 12,
			tile("차량 총비용", $"{fuelCost + maintCost + tollParking:N0}원", DK.Expense, $"주유비 {fuelCost:N0}원"),
			tile("운행 거리", $"{distance:N0} km", DK.Text, $"예상 기름값 약 {estimated:N0}원"),
			tile("내 차 연비", effText, DK.Income, effSub),
			tile("평균 기름값", $"{avgUnit:N0}원/L", DK.Text, $"총 {liters:N1} L 주유"),
			tile("1km당 비용", costPerKm, DK.Primary, "주유+정비+하이패스/주차"));

		// 정비 알림 + 우리 차
		var rem = new List<string>();
		foreach (var v in Data.Vehicles)
			foreach (var m in Data.Maintenances.Where(m => m.VehicleId == v.Id).GroupBy(m => m.Item).Select(g => g.OrderByDescending(x => x.Date).First()))
				if (m.NextDate.HasValue && (m.NextDate.Value - DateTime.Today).TotalDays <= 30)
					rem.Add($"{v.Name} · {m.Item}: {(m.NextDate < DateTime.Today ? "예정일 지남" : $"D-{(m.NextDate.Value - DateTime.Today).Days}")} ({m.NextDate:yyyy.MM.dd})");
		_reminders.IsVisible = rem.Count > 0;
		var remColor = Color.FromArgb("#9A5B00");
		var remStack = DK.Stack(0, CarKit.L("정비/교체 알림", 13, remColor, true, new Thickness(0, 0, 0, 4)));
		foreach (var r in rem) remStack.Add(CarKit.L($"• {r}", 13, remColor, false, new Thickness(0, 1)));
		_reminders.Content = new Border
		{
			BackgroundColor = Color.FromArgb("#FFF4E5"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
			Padding = new Thickness(14, 10), Content = remStack,
		};

		BuildVehicles();

		// 기록 목록
		Func<string, string>? vn = multi ? VName : null;
		_boxes.Clear();
		_list.Content = _subTab switch
		{
			"주유" => FuelList(fuels, vn, lastPrice),
			"운행" => TripList(trips, vn),
			"정비" => MaintList(maints, vn),
			_ => DayList(fuels, trips, maints, vn),
		};
		_checked.IntersectWith(_boxes.Keys);   // 안 보이는(지워진) 줄의 체크는 버림
		UpdateSelectBar();

		// 비용 구성 / 목적별 거리
		var cost = CarKit.Bars(new[]
		{
			("예상 기름값", estimated, "운행 기준"),
			("실제 주유", fuelCost, $"{fuels.Count}회"),
			("정비/수리", maintCost, $"{maints.Count}건"),
			("하이패스/주차", tollParking, ""),
		}, null, "#F0A500");
		var costStack = new VerticalStackLayout();
		foreach (var b in cost) costStack.Add(CarKit.BarRow(b));
		_costBars.Content = costStack;

		var purpose = CarKit.Bars(trips.GroupBy(t => t.Purpose).Select(g => (g.Key, g.Sum(t => t.Distance), $"{g.Count()}회")), distance, "#8E7CC3", "km");
		var pStack = new VerticalStackLayout();
		if (purpose.Count == 0) pStack.Add(CarKit.Empty("운행 기록이 없어요."));
		foreach (var b in purpose) pStack.Add(CarKit.BarRow(b));
		_purposeBars.Content = pStack;

		// 최근 12개월 차량비
		var end = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
		var months = Enumerable.Range(0, 12).Select(i => end.AddMonths(i - 11)).Select(m => (m,
			Data.FuelLogs.Where(f => VMatch(f.VehicleId) && OMatch(f.Owner) && f.Date.Year == m.Year && f.Date.Month == m.Month).Sum(f => f.Amount)
			+ Data.Maintenances.Where(x => VMatch(x.VehicleId) && OMatch(x.Owner) && x.Date.Year == m.Year && x.Date.Month == m.Month).Sum(x => x.Amount)
			+ Data.Trips.Where(x => VMatch(x.VehicleId) && OMatch(x.Owner) && x.Date.Year == m.Year && x.Date.Month == m.Month).Sum(x => x.Toll + x.Parking))).ToList();
		var max = months.Max(x => x.Item2);
		var chart = new Grid { HeightRequest = 130, RowDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		for (int i = 0; i < months.Count; i++)
		{
			chart.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			var (m, exp) = months[i];
			var h = max == 0 ? 0 : (double)(exp / max) * 100;
			var cell = new Grid { BackgroundColor = Colors.Transparent };
			if (h > 0)
				cell.Add(new Border
				{
					WidthRequest = 12, HeightRequest = h, BackgroundColor = Color.FromArgb("#F0A500"), StrokeThickness = 0,
					StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(3, 3, 0, 0) }, VerticalOptions = LayoutOptions.End, HorizontalOptions = LayoutOptions.Center,
				});
			ToolTipProperties.SetText(cell, $"{exp:N0}원");
			chart.Add(cell, i, 0);
			chart.Add(new Label { Text = m.Month.ToString(), FontSize = 10, TextColor = DK.Sub, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 3, 0, 0) }, i, 1);
		}
		_monthly.Content = chart;

		RefreshQuick();
	}

	private void BuildVehicles()
	{
		var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		head.Add(DK.CardTitle("우리 차"), 0);
		var add = CarKit.Link("＋ 차량 등록", () => _ = Open(VehicleEditorDesk.Create(null, DefaultOwner)));
		add.VerticalOptions = LayoutOptions.Start;
		head.Add(add, 1);
		var stack = DK.Stack(0, head);
		if (Data.Vehicles.Count == 0) stack.Add(CarKit.Empty("차를 먼저 등록해 주세요."));
		foreach (var v in Data.Vehicles)
		{
			var price = CarCalc.PriceAt(Data, v.Id, DateTime.Today)?.price;
			var top = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			top.Add(new Label { Text = v.Name + (v.IsSold ? " (처분)" : ""), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Text }, 0);
			top.Add(new Label { Text = v.OfficialEfficiency > 0 ? $"{v.OfficialEfficiency:0.#} km/L" : "연비 미입력", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary }, 1);
			var sub = DK.SubText(string.Join(" · ", new[] { v.Plate, v.FuelType, v.Owner }.Where(s => !string.IsNullOrWhiteSpace(s))));
			sub.FontSize = 11;
			var eff = v.OfficialEfficiency <= 0 ? "눌러서 내 차 연비를 넣어주세요 (기름값 계산에 사용)"
				: price is { } p ? $"기준 기름값 {p:N0}원/L · 1km당 약 {p / v.OfficialEfficiency:N0}원" : "기름값 기록 없음";
			var vv = v;
			stack.Add(CarKit.RowButton(DK.Stack(0, top, sub, CarKit.L(eff, 11, DK.Income, false, new Thickness(0, 2, 0, 0))),
				() => _ = Open(VehicleEditorDesk.Create(vv, vv.Owner)), "눌러서 수정"));
		}
		_vehicles.Content = stack;
	}

	// ── 날짜별 (WPF CarDaily.BuildDays) ──
	private record CarItem(DateTime Date, CarRecordKind Kind, object Log, string Owner, string Icon, string Title, string Detail, string Main, decimal Cost, string Color);

	private View DayList(List<FuelLog> fuels, List<TripLog> trips, List<MaintenanceLog> maints, Func<string, string>? vName)
	{
		string V(string id) => vName == null ? "" : " · " + vName(id);
		var items = new List<CarItem>();
		items.AddRange(trips.Select(t => new CarItem(t.Date, CarRecordKind.Trip, t, t.Owner, CarKit.IconRoad,
			(string.IsNullOrWhiteSpace(t.From) && string.IsNullOrWhiteSpace(t.To) ? t.Purpose : $"{t.From} → {t.To}") + (t.IsAuto ? " · 자동" : "") + V(t.VehicleId),
			string.Join(" · ", new[] { t.Purpose,
				CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) is decimal est && est > 0 ? $"기름값 약 {est:N0}원" : "",
				t.Toll > 0 ? $"하이패스 {t.Toll:N0}원" : "", t.Parking > 0 ? $"주차 {t.Parking:N0}원" : "", t.Memo }.Where(s => !string.IsNullOrWhiteSpace(s))),
			$"{t.Distance:0.#} km", t.Toll + t.Parking, "#3D63DD")));
		items.AddRange(fuels.Select(f => new CarItem(f.Date, CarRecordKind.Fuel, f, f.Owner, CarKit.IconFuel,
			(string.IsNullOrWhiteSpace(f.Station) ? "주유" : f.Station) + V(f.VehicleId),
			string.Join(" · ", new[] { f.FuelType, f.Liters > 0 ? $"{f.Liters:0.##}L" : "", f.UnitPrice > 0 ? $"리터당 {f.UnitPrice:N0}원" : "" }.Where(s => s != "")),
			$"{f.Amount:N0}원", f.Amount, "#E5484D")));
		items.AddRange(maints.Select(m => new CarItem(m.Date, CarRecordKind.Maintenance, m, m.Owner, CarKit.IconWrench,
			m.Item + V(m.VehicleId), string.Join(" · ", new[] { m.Shop }.Where(s => s != "")),
			$"{m.Amount:N0}원", m.Amount, "#F0A500")));

		var stack = new VerticalStackLayout();
		if (items.Count == 0)
		{
			stack.Add(CarKit.Empty("오른쪽 [빠른 입력]에 오늘 이동거리·하이패스·주유비를 적어보세요. 날짜별로 모여서 보여요."));
			return stack;
		}
		foreach (var g in items.GroupBy(i => i.Date.Date).OrderByDescending(g => g.Key))
		{
			var t = trips.Where(x => x.Date.Date == g.Key).ToList();
			var f = fuels.Where(x => x.Date.Date == g.Key).ToList();
			var dist = t.Sum(x => x.Distance);
			var est = t.Sum(x => CarCalc.EstimateFuel(Data, x.VehicleId, x.Distance, x.Date) ?? 0);
			var toll = t.Sum(x => x.Toll);
			var fuel = f.Sum(x => x.Amount); var lit = f.Sum(x => x.Liters);
			var cost = g.Sum(x => x.Cost);

			var chips = new HorizontalStackLayout { Margin = new Thickness(12, 0, 0, 0), VerticalOptions = LayoutOptions.Center };
			if (dist > 0) chips.Add(CarKit.Chip($"{dist:0.#} km", "#E8EEFC", DK.Primary));
			if (toll > 0) chips.Add(CarKit.Chip($"하이패스 {toll:N0}", "#EAF6F0", Color.FromArgb("#12A26B")));
			if (est > 0) chips.Add(CarKit.Chip($"기름값 약 {est:N0}", "#FFF4E0", Color.FromArgb("#C27C00")));
			if (fuel > 0) chips.Add(CarKit.Chip($"주유 {fuel:N0}" + (lit > 0 ? $" ({lit:0.#}L)" : ""), "#FDECEC", DK.Expense));
			var headGrid = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
			headGrid.Add(new Label { Text = g.Key.ToString("M월 d일 (ddd)"), FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, VerticalOptions = LayoutOptions.Center }, 0);
			headGrid.Add(chips, 1);
			headGrid.Add(new Label { Text = cost > 0 ? $"{cost:N0}원" : "", FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense, VerticalOptions = LayoutOptions.Center }, 2);
			var head = new Border
			{
				BackgroundColor = Color.FromArgb("#F7F8FB"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10, 10, 0, 0) },
				Padding = new Thickness(12, 8), Content = headGrid,
			};

			var rows = new VerticalStackLayout { Margin = new Thickness(4, 2, 4, 4) };
			foreach (var it in g.OrderBy(x => x.Kind))
			{
				var color = Color.FromArgb(it.Color);
				var icon = new Grid
				{
					WidthRequest = 30, HeightRequest = 30, VerticalOptions = LayoutOptions.Center,
					Children =
					{
						new Border { BackgroundColor = color, Opacity = 0.12, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 9 } },
						Center(Desktop.Icon(it.Icon, color, 14)),
					}
				};
				var mid = new VerticalStackLayout
				{
					Margin = new Thickness(10, 0, 0, 0), VerticalOptions = LayoutOptions.Center,
					Children =
					{
						new Label { Text = it.Title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = DK.Text, LineBreakMode = LineBreakMode.TailTruncation },
						new Label { Text = it.Detail, FontSize = 11, TextColor = DK.Sub, LineBreakMode = LineBreakMode.TailTruncation, IsVisible = it.Detail != "" },
					}
				};
				var badge = DK.OwnerBadge(it.Owner); badge.Margin = new Thickness(0, 0, 10, 0);
				var right = new HorizontalStackLayout
				{
					VerticalOptions = LayoutOptions.Center,
					Children = { badge, new Label { Text = it.Main, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = color, MinimumWidthRequest = 70, HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center } }
				};
				var row = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
				row.Add(icon, 0); row.Add(mid, 1); row.Add(right, 2);
				var log = it.Log;
				rows.Add(WithCheck(log, CarKit.RowButton(row, () => EditLog(log), "눌러서 수정")));
			}

			stack.Add(new Border
			{
				Margin = new Thickness(0, 0, 0, 10), Stroke = Color.FromArgb("#ECEFF4"), StrokeThickness = 1,
				StrokeShape = new RoundRectangle { CornerRadius = 10 }, BackgroundColor = Colors.White,
				Content = new VerticalStackLayout { Children = { head, rows } },
			});
		}
		return stack;
	}

	private static View Center(View v) { v.HorizontalOptions = LayoutOptions.Center; v.VerticalOptions = LayoutOptions.Center; return v; }

	/// <summary>주유/운행/정비 탭 한 줄: 사람 표시 / 제목+날짜, 설명 / 오른쪽 금액</summary>
	private static View LogRow(string owner, string title, string date, string detail, View right, Action open, string? tip = null)
	{
		var badge = DK.OwnerBadge(owner); badge.Margin = new Thickness(0, 0, 10, 0);
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(badge, 0);
		g.Add(new VerticalStackLayout { Children = { CarKit.TitleWithDate(title, date), new Label { Text = detail, FontSize = 11, TextColor = DK.Sub } } }, 1);
		g.Add(right, 2);
		return CarKit.RowButton(g, open, string.IsNullOrWhiteSpace(tip) ? null : tip);
	}

	private View FuelList(List<FuelLog> fuels, Func<string, string>? vName, string lastPrice)
	{
		var s = new VerticalStackLayout();
		if (lastPrice != "") { var l = DK.SubText(lastPrice); l.Margin = new Thickness(8, 0, 0, 6); s.Add(l); }
		if (fuels.Count == 0) s.Add(CarKit.Empty("주유할 때마다 금액과 리터당 가격을 적으면, 운행거리 기름값 계산에 그 가격을 써요."));
		foreach (var f in fuels)
		{
			var title = (string.IsNullOrWhiteSpace(f.Station) ? "주유" : f.Station) + (vName == null ? "" : $" · {vName(f.VehicleId)}");
			var right = new Label { Text = $"{f.Amount:N0}원", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start };
			var log = f;
			s.Add(WithCheck(log, LogRow(f.Owner, title, f.Date.ToString("yyyy.MM.dd (ddd)"), $"{f.FuelType} {f.Liters:0.##}L × {f.UnitPrice:N0}원", right, () => EditLog(log))));
		}
		return s;
	}

	private View TripList(List<TripLog> trips, Func<string, string>? vName)
	{
		var s = new VerticalStackLayout();
		if (trips.Count == 0) s.Add(CarKit.Empty("[＋ 운행]으로 날짜·목적·출발/도착·거리를 적으면 목적별 주행거리와 하이패스·주차비를 정리해 드려요."));
		foreach (var t in trips)
		{
			var est = CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) ?? 0;
			var route = string.IsNullOrWhiteSpace(t.From) && string.IsNullOrWhiteSpace(t.To) ? t.Purpose : $"{t.From} → {t.To}";
			var detail = string.Join(" · ", new[]
			{
				t.Purpose, est > 0 ? $"기름값 약 {est:N0}원" : "", t.Toll > 0 ? $"하이패스 {t.Toll:N0}원" : "",
				t.Parking > 0 ? $"주차 {t.Parking:N0}원" : "", vName == null ? "" : vName(t.VehicleId),
			}.Where(x => x != ""));
			var right = new Label { Text = $"{t.Distance:N1} km", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, VerticalOptions = LayoutOptions.Center };
			var log = t;
			s.Add(WithCheck(log, LogRow(t.Owner, route, t.Date.ToString("yyyy.MM.dd (ddd)"), detail, right, () => EditLog(log), t.Memo)));
		}
		return s;
	}

	private View MaintList(List<MaintenanceLog> maints, Func<string, string>? vName)
	{
		var s = new VerticalStackLayout();
		if (maints.Count == 0) s.Add(CarKit.Empty("엔진오일·타이어·검사·보험 등을 [＋ 정비]로 적고 '다음 교체 km/날짜'를 넣으면 때가 되면 알려드려요."));
		foreach (var m in maints)
		{
			var title = m.Item + (vName == null ? "" : $" · {vName(m.VehicleId)}");
			var detail = string.Join(" · ", new[] { m.Shop, m.NextDate.HasValue ? $"다음 {m.NextDate:yyyy.MM.dd}" : "" }.Where(x => !string.IsNullOrWhiteSpace(x)));
			var right = new Label { Text = $"{m.Amount:N0}원", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = DK.Expense, VerticalOptions = LayoutOptions.Center };
			var log = m;
			s.Add(WithCheck(log, LogRow(m.Owner, title, m.Date.ToString("yyyy.MM.dd (ddd)"), detail, right, () => EditLog(log))));
		}
		return s;
	}

	// ═════════════ 여러 개 선택 → 한 번에 삭제 (보이는 탭 기준) ═════════════
	private readonly HashSet<object> _checked = new();                     // 체크한 기록 (화면에서만, 저장 안 됨)
	private readonly Dictionary<object, CheckBox> _boxes = new();          // 지금 보이는 줄의 체크 칸
	private CheckBox _allBox = null!;
	private Border _deleteChecked = null!;
	private Label _deleteCheckedLabel = null!;
	private bool _syncChecks;

	private View BuildSelectBar()
	{
		var all = (HorizontalStackLayout)CarKit.Check("전체 선택", false, v => { if (!_syncChecks) SetAllChecked(v); });
		_allBox = (CheckBox)all.Children[0];
		((Label)all.Children[1]).FontSize = 12;
		_deleteChecked = DK.DangerButton("선택 삭제 (0)", () => _ = DeleteChecked());
		_deleteCheckedLabel = (Label)((HorizontalStackLayout)_deleteChecked.Content!).Children[0];
		_deleteChecked.IsVisible = false;
		var g = DK.Cols("*,Auto", 10, all, _deleteChecked);
		g.Margin = new Thickness(4, 0, 0, 8);
		return g;
	}

	/// <summary>줄 왼쪽에 체크 칸 (체크 칸을 눌러도 수정 창은 안 열림)</summary>
	private View WithCheck(object log, View row)
	{
		var cb = new CheckBox
		{
			IsChecked = _checked.Contains(log), Color = DK.Primary, VerticalOptions = LayoutOptions.Center,
			MinimumHeightRequest = 0, MinimumWidthRequest = 0, HeightRequest = 26, WidthRequest = 26, Margin = new Thickness(2, 0, 4, 0),
		};
		cb.CheckedChanged += (_, a) =>
		{
			if (a.Value) _checked.Add(log); else _checked.Remove(log);
			if (!_syncChecks) UpdateSelectBar();
		};
		_boxes[log] = cb;
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
		g.Add(cb, 0); g.Add(row, 1);
		return g;
	}

	private void SetAllChecked(bool v)
	{
		_syncChecks = true;
		foreach (var cb in _boxes.Values) cb.IsChecked = v;
		_syncChecks = false;
		UpdateSelectBar();
	}

	private void UpdateSelectBar()
	{
		var n = _checked.Count;
		_deleteCheckedLabel.Text = $"선택 삭제 ({n})";
		_deleteChecked.IsVisible = n > 0;
		_syncChecks = true;
		_allBox.IsChecked = _boxes.Count > 0 && _boxes.Keys.All(_checked.Contains);
		_syncChecks = false;
	}

	private async Task DeleteChecked()
	{
		var logs = _checked.ToList();
		if (logs.Count == 0) return;
		if (!await Shell.Current.DisplayAlert("삭제 확인", $"{logs.Count}개를 삭제할까요?\n(연결된 가계부 지출도 함께 삭제됩니다)", "삭제", "취소")) return;
		// 하나 지울 때와 같은 규칙 (연결된 가계부 지출도 같이)
		foreach (var l in logs) CarWriter.Delete(Store, l);
		_checked.Clear();
		AppState.Save($"삭제: {logs.Count}개");
	}
}
