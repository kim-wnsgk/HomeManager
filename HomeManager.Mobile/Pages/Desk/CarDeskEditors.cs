using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.ViewModels;
using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>공통: 아래 버튼 줄 [삭제] ……… [취소] [저장] (WPF 편집 창과 같음)</summary>
internal static class EditorButtons
{
	public static View Make(bool canDelete, Action delete, Action save)
	{
		var g = new Grid { Margin = new Thickness(0, 18, 0, 0), ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
		if (canDelete) g.Add(DK.DangerButton("삭제", delete), 0);
		g.Add(DK.SecondaryButton("취소", () => _ = HomeManager.Mobile.Services.Nav.Pop()), 2);
		var s = DK.PrimaryButton("저장", save);
		s.Margin = new Thickness(8, 0, 0, 0); s.Padding = new Thickness(22, 9);
		g.Add(s, 3);
		return g;
	}

	public static Label Error() => new() { TextColor = DK.Error, FontSize = 13, Margin = new Thickness(0, 12, 0, 0), LineBreakMode = LineBreakMode.WordWrap, IsVisible = false };
	public static void Show(Label l, string t) { l.Text = t; l.IsVisible = t != ""; }
}

// ═════════════════════════════════════════════════════════════════
//  주유 / 운행 / 정비 기록 (WPF CarRecordEditorView + CarRecordEditorViewModel)
// ═════════════════════════════════════════════════════════════════
public static class CarRecordEditorDesk
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	public static Page Create(CarRecordKind kind, object? original, string vehicleId, string owner)
	{
		bool isEdit = original != null, isFuel = kind == CarRecordKind.Fuel, isTrip = kind == CarRecordKind.Trip, isMaint = kind == CarRecordKind.Maintenance;
		var title = (kind switch { CarRecordKind.Fuel => "주유 기록", CarRecordKind.Trip => "운행 기록", _ => "정비 기록" }) + (isEdit ? " 수정" : " 추가");

		// ── 값 (WPF 생성자와 같은 기본값) ──
		var vId = string.IsNullOrEmpty(vehicleId) ? Data.Vehicles.FirstOrDefault()?.Id ?? "" : vehicleId;
		var date = DateTime.Today;
		var who = owner == Owners.All ? AppState.Me : owner;
		string memo = "", odometer = "", fuelType = Data.Vehicles.FirstOrDefault(v => v.Id == vId)?.FuelType ?? "휘발유";
		string liters = "", unit = "", amount = "", station = "";
		bool isFull = true;
		string purpose = "출퇴근", from = "", to = "", startOdo = "", endOdo = "", distance = "", toll = "", parking = "";
		string item = "엔진오일", shop = "", nextOdo = ""; DateTime? nextDate = null;
		bool link = true; string method = PayMethods.Credit, cardId = "", accountId = "";

		List<Opt> Cards() => Data.Cards.Where(c => !c.IsClosed && c.Kind == method).OrderByDescending(c => c.Owner == who).Select(Opt.Of).ToList();
		List<Opt> Accounts() => new[] { Opt.None }.Concat(Data.Accounts.Where(a => !a.IsClosed).OrderByDescending(a => a.Owner == who).Select(Opt.Of)).ToList();

		var lastFuel = Data.FuelLogs.Where(f => f.VehicleId == vId).OrderByDescending(f => f.Date).FirstOrDefault();
		if (lastFuel != null && isFuel)
		{
			unit = lastFuel.UnitPrice.ToString("N0"); station = lastFuel.Station;
			var le = Data.Entries.FirstOrDefault(e => e.Id == lastFuel.EntryId);
			if (le != null) { method = le.Method; cardId = le.CardId; accountId = le.AccountId; }
		}
		if (string.IsNullOrEmpty(cardId)) cardId = Cards().FirstOrDefault()?.Id ?? "";
		void LoadPayment(string entryId)
		{
			var e = Data.Entries.FirstOrDefault(x => x.Id == entryId);
			link = e != null || string.IsNullOrEmpty(entryId);
			if (e == null) return;
			method = e.Method; cardId = e.CardId; accountId = e.AccountId;
		}
		switch (original)
		{
			case FuelLog f:
				vId = f.VehicleId; date = f.Date; who = f.Owner; memo = f.Memo; odometer = f.Odometer == 0 ? "" : f.Odometer.ToString("N0");
				fuelType = f.FuelType; liters = f.Liters.ToString("0.##"); unit = f.UnitPrice.ToString("N0"); amount = f.Amount.ToString("N0");
				isFull = f.IsFull; station = f.Station; LoadPayment(f.EntryId); break;
			case TripLog t:
				vId = t.VehicleId; date = t.Date; who = t.Owner; memo = t.Memo; purpose = t.Purpose; from = t.From; to = t.To;
				startOdo = t.StartOdometer == 0 ? "" : t.StartOdometer.ToString("N0"); endOdo = t.EndOdometer == 0 ? "" : t.EndOdometer.ToString("N0");
				distance = t.Distance.ToString("0.#"); toll = t.Toll == 0 ? "" : t.Toll.ToString("N0"); parking = t.Parking == 0 ? "" : t.Parking.ToString("N0");
				LoadPayment(t.EntryId); break;
			case MaintenanceLog m:
				vId = m.VehicleId; date = m.Date; who = m.Owner; memo = m.Memo; odometer = m.Odometer == 0 ? "" : m.Odometer.ToString("N0");
				item = m.Item; shop = m.Shop; amount = m.Amount.ToString("N0"); nextOdo = m.NextOdometer == 0 ? "" : m.NextOdometer.ToString("N0"); nextDate = m.NextDate;
				LoadPayment(m.EntryId); break;
		}

		List<string> RecentPlaces() => Data.Trips.SelectMany(t => new[] { t.From, t.To }).Concat(Data.FuelLogs.Select(f => f.Station))
			.Where(s => !string.IsNullOrWhiteSpace(s)).GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(40).ToList();
		List<string> RecentShops() => Data.Maintenances.Select(m => m.Shop).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
		string FuelUnit() => fuelType == "전기" ? "kWh" : "L";
		bool HasCost() => isFuel || isMaint || (MoneyText.Parse(toll) ?? 0) + (MoneyText.Parse(parking) ?? 0) > 0;

		var error = EditorButtons.Error();
		var root = new VerticalStackLayout();
		var head = DK.SectionTitle(title); head.Margin = new Thickness(0, 0, 0, 6);
		root.Add(head);

		// ── 차량 / 날짜 / 누가 ──
		var vehicles = Data.Vehicles.Where(v => !v.IsSold || v.Id == vId).ToList();
		Label estimate = new() { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, Margin = new Thickness(0, 6, 0, 0), LineBreakMode = LineBreakMode.WordWrap };
		void UpdateEstimate()
		{
			var t = isTrip ? CarCalc.EstimateText(Data, vId, MoneyText.Parse(distance) ?? 0, date) : "";
			estimate.Text = t; estimate.IsVisible = t != "";
		}
		var (vehBox, _, _) = CarKit.Pick(vehicles.Select(v => v.Name).ToList(), vehicles.FindIndex(v => v.Id == vId), i => { vId = vehicles[i].Id; UpdateEstimate(); });
		var (dateBox, dp) = CarKit.Date(date, d => { date = d; UpdateEstimate(); });
		var links = new HorizontalStackLayout
		{
			Margin = new Thickness(0, 2, 0, 0),
			Children = { CarKit.Link("오늘", () => dp.Date = DateTime.Today), CarKit.Link("어제", () => dp.Date = DateTime.Today.AddDays(-1)) }
		};
		root.Add(CarKit.Two(CarKit.Field("차량", vehBox), DK.Stack(0, DK.FieldLabel("날짜"), dateBox, links)));
		root.Add(CarKit.Field("누가?", CarKit.OwnerRadios(() => who, o => { who = o; }), new Thickness(0, 4, 0, 4)));

		var payHolder = new ContentView();
		Action redrawPay = () => { };

		// ── 주유 ──
		if (isFuel)
		{
			var (stationBox, _) = CarKit.Combo(station, RecentPlaces, s => station = s, "주유소");
			var unitLabel = DK.FieldLabel(""); var litLabel = DK.FieldLabel("");
			void labels() { unitLabel.Text = $"단가 (원/{FuelUnit()})"; litLabel.Text = $"주유량 ({FuelUnit()})"; }
			labels();
			var fuels = Defaults.FuelTypes.ToList();
			if (!fuels.Contains(fuelType)) fuels.Add(fuelType);
			var (fuelBox, _, _) = CarKit.Pick(fuels, fuels.IndexOf(fuelType), i => { fuelType = fuels[i]; labels(); });

			// 금액/단가/리터 중 두 개를 넣으면 나머지 자동 계산 (WPF Touch)
			var edited = new List<string>(); bool calc = false;
			Entry? aE = null, uE = null, lE = null;
			void touch(string field)
			{
				if (calc) return;
				edited.Remove(field); edited.Add(field);
				var l = MoneyText.Parse(liters); var u = MoneyText.Parse(unit); var a = MoneyText.Parse(amount);
				var target = new[] { "L", "U", "A" }.FirstOrDefault(x => !edited.TakeLast(2).Contains(x));
				calc = true;
				try
				{
					if (target == "L" && u > 0 && a > 0) lE!.Text = Math.Round(a.Value / u.Value, 2).ToString("0.##");
					else if (target == "A" && l > 0 && u > 0) aE!.Text = Math.Round(l.Value * u.Value, 0).ToString("N0");
					else if (target == "U" && l > 0 && a > 0) uE!.Text = Math.Round(a.Value / l.Value, 0).ToString("N0");
				}
				finally { calc = false; }
			}
			var (amountBox, ae) = CarKit.Text(amount, s => { amount = s; touch("A"); }, right: true, bold: true, number: true);
			var (unitBox, ue) = CarKit.Text(unit, s => { unit = s; touch("U"); }, right: true, number: true);
			var (litBox, le2) = CarKit.Text(liters, s => { liters = s; touch("L"); }, right: true, number: true);
			aE = ae; uE = ue; lE = le2;
			var three = new Grid { ColumnDefinitions = { new(GridLength.Star), new(new GridLength(10)), new(GridLength.Star), new(new GridLength(10)), new(GridLength.Star) } };
			three.Add(CarKit.Field("결제 금액 (원)", amountBox), 0);
			three.Add(DK.Stack(0, unitLabel, unitBox), 2);
			three.Add(DK.Stack(0, litLabel, litBox), 4);
			var note = DK.SubText("※ 세 칸 중 두 칸만 넣으면 나머지는 자동 계산돼요."); note.Margin = new Thickness(0, 4, 0, 0);
			root.Add(CarKit.Two(CarKit.Field("주유소 (선택)", stationBox), CarKit.Field("연료", fuelBox)));
			root.Add(three);
			root.Add(note);
		}

		// ── 운행 ──
		if (isTrip)
		{
			var (purposeBox, _) = CarKit.Combo(purpose, () => Data.TripPurposes, s => purpose = s, "이동 목적");
			var (fromBox, _) = CarKit.Combo(from, RecentPlaces, s => from = s, "출발지");
			var (toBox, _) = CarKit.Combo(to, RecentPlaces, s => to = s, "도착지");
			var (distBox, _) = CarKit.Text(distance, s => { distance = s; UpdateEstimate(); }, right: true, bold: true, number: true);
			var (tollBox, _) = CarKit.Text(toll, s => { toll = s; redrawPay(); }, right: true, number: true);
			var (parkBox, _) = CarKit.Text(parking, s => { parking = s; redrawPay(); }, right: true, number: true);
			root.Add(CarKit.Field("이동 목적", purposeBox));
			root.Add(CarKit.Two(CarKit.Field("출발지", fromBox), CarKit.Field("도착지", toBox)));
			root.Add(CarKit.Field("이동 거리 (km)", distBox));
			root.Add(estimate);
			root.Add(CarKit.Two(CarKit.Field("하이패스/통행료 (원)", tollBox), CarKit.Field("주차비 (원)", parkBox)));
		}
		UpdateEstimate();

		// ── 정비 ──
		if (isMaint)
		{
			var nextHolder = new ContentView();
			void drawNext()
			{
				if (nextDate is DateTime nd)
				{
					var (box, _) = CarKit.Date(nd, d => nextDate = d);
					var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
					g.Add(box, 0);
					g.Add(Mid(CarKit.Link("지우기", () => { nextDate = null; drawNext(); })), 1);
					nextHolder.Content = g;
				}
				else
				{
					var none = new HorizontalStackLayout { Children = { Mid(DK.SubText("(없음)")), Mid(CarKit.Link("날짜 넣기", () => { nextDate = date.AddMonths(12); drawNext(); })) } };
					nextHolder.Content = none;
				}
			}
			void suggest()
			{
				var odo = (int)(MoneyText.Parse(odometer) ?? 0);
				(int km, int months) = item switch
				{
					"엔진오일" => (10000, 12), "에어컨필터" => (15000, 12), "에어필터" => (15000, 12),
					"와이퍼" => (0, 12), "타이어" => (50000, 48), "브레이크" => (40000, 0), "배터리" => (0, 48),
					"냉각수/부동액" => (40000, 24), "미션오일" => (50000, 0), "정기검사" => (0, 24),
					"자동차보험" => (0, 12), _ => (0, 0)
				};
				if (km > 0 && odo > 0) nextOdo = (odo + km).ToString("N0");
				if (months > 0) { nextDate = date.AddMonths(months); drawNext(); }
			}
			var (itemBox, _) = CarKit.Combo(item, () => Defaults.MaintenanceItems, s => { item = s; suggest(); }, "항목");
			var (amtBox, _) = CarKit.Text(amount, s => amount = s, right: true, bold: true, number: true);
			var (shopBox, _) = CarKit.Combo(shop, RecentShops, s => shop = s, "정비소");
			root.Add(CarKit.Two(CarKit.Field("항목", itemBox), CarKit.Field("금액 (원)", amtBox)));
			root.Add(CarKit.Field("정비소 (선택)", shopBox));
			drawNext();
			var hdr = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			hdr.Add(DK.FieldLabel("다음 교체/점검 알림 (선택)"), 0);
			var sug = CarKit.Link("권장 주기로 채우기", suggest); sug.VerticalOptions = LayoutOptions.End;
			hdr.Add(sug, 1);
			root.Add(new Border
			{
				BackgroundColor = DK.PrimaryLight, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
				Padding = new Thickness(12, 2, 12, 10), Margin = new Thickness(0, 12, 0, 0),
				Content = DK.Stack(0, hdr, DK.FieldLabel("다음 날짜"), nextHolder),
			});
		}

		// ── 결제 → 가계부 ──
		redrawPay = () =>
		{
			if (!HasCost()) { payHolder.Content = null; payHolder.IsVisible = false; return; }
			payHolder.IsVisible = true;
			var inner = new VerticalStackLayout { IsVisible = link };
			void drawInner()
			{
				inner.Children.Clear();
				var methods = new[] { PayMethods.Credit, PayMethods.Check, PayMethods.Cash, PayMethods.Bank, PayMethods.EasyPay };
				var (seg, _) = DK.Seg(methods, method, m =>
				{
					method = m;
					if (PayMethods.IsCard(method) && !Cards().Any(c => c.Id == cardId)) cardId = Cards().FirstOrDefault()?.Id ?? "";
					MainThread.BeginInvokeOnMainThread(drawInner);
				});
				seg.Margin = new Thickness(0, 8, 0, 0);
				inner.Add(seg);
				if (PayMethods.IsCard(method))
				{
					var cards = Cards();
					var (cb, _, _) = CarKit.Pick(cards.Select(c => c.Display).ToList(), cards.FindIndex(c => c.Id == cardId), i => cardId = cards[i].Id);
					inner.Add(cb);
				}
				else
				{
					var accs = Accounts();
					var (ab, _, _) = CarKit.Pick(accs.Select(a => a.Display).ToList(), Math.Max(0, accs.FindIndex(a => a.Id == accountId)), i => accountId = accs[i].Id);
					inner.Add(ab);
				}
			}
			drawInner();
			var line = new BoxView { HeightRequest = 1, Color = DK.Line, Margin = new Thickness(0, 0, 0, 10) };
			payHolder.Content = new VerticalStackLayout
			{
				Margin = new Thickness(0, 14, 0, 0),
				Children = { line, CarKit.Check("가계부 지출에도 자동 기록", link, v => { link = v; inner.IsVisible = v; }, bold: true), inner }
			};
		};
		redrawPay();
		root.Add(payHolder);

		var (memoBox, _) = CarKit.Text(memo, s => memo = s);
		root.Add(CarKit.Field("메모", memoBox));
		root.Add(error);

		async void Delete()
		{
			if (original == null) return;
			if (!await Shell.Current.DisplayAlert("삭제 확인", "이 기록을 삭제할까요?\n(연결된 가계부 지출도 함께 삭제됩니다)", "삭제", "취소")) return;
			CarWriter.Delete(Store, original);
			AppState.Save("자동차 기록 삭제");
			await HomeManager.Mobile.Services.Nav.Pop();
		}

		void Save()
		{
			if (string.IsNullOrEmpty(vId)) { EditorButtons.Show(error, "차량을 선택해 주세요."); return; }
			var odo = (int)(MoneyText.Parse(odometer) ?? 0);
			var vName = Data.Vehicles.FirstOrDefault(v => v.Id == vId)?.Name ?? "차량";
			bool isCard = PayMethods.IsCard(method);
			string Sync(string entryId, decimal cost, string cat, string desc) =>
				CarWriter.SyncEntry(Store, entryId, link, cost, cat, desc, date, who, method, isCard ? cardId : "", accountId, memo);

			if (isFuel)
			{
				var a = MoneyText.Parse(amount) ?? 0; var l = MoneyText.Parse(liters) ?? 0; var u = MoneyText.Parse(unit) ?? 0;
				if (a <= 0) { EditorButtons.Show(error, "결제 금액을 입력해 주세요."); return; }
				var f = original as FuelLog ?? new FuelLog();
				f.VehicleId = vId; f.Date = date.Date; f.Owner = who; f.Odometer = odo; f.Liters = l;
				f.UnitPrice = u > 0 ? u : (l > 0 ? Math.Round(a / l, 0) : 0);
				f.Amount = a; f.IsFull = isFull; f.FuelType = fuelType; f.Station = station.Trim(); f.Memo = memo.Trim();
				if (original == null) Data.FuelLogs.Add(f);
				f.EntryId = Sync(f.EntryId, a, "주유비", $"{vName} 주유" + (f.Station != "" ? $" · {f.Station}" : "") + (l > 0 ? $" ({l:0.#}{FuelUnit()})" : ""));
			}
			else if (isTrip)
			{
				var dist = MoneyText.Parse(distance) ?? 0;
				if (dist <= 0) { EditorButtons.Show(error, "이동 거리(km)를 입력해 주세요."); return; }
				var t = original as TripLog ?? new TripLog();
				t.VehicleId = vId; t.Date = date.Date; t.Owner = who; t.Purpose = string.IsNullOrWhiteSpace(purpose) ? "기타" : purpose.Trim();
				t.From = from.Trim(); t.To = to.Trim();
				t.StartOdometer = (int)(MoneyText.Parse(startOdo) ?? 0); t.EndOdometer = (int)(MoneyText.Parse(endOdo) ?? 0);
				if (t.EndOdometer == 0 && t.StartOdometer > 0) t.EndOdometer = t.StartOdometer + (int)Math.Round(dist);
				t.Distance = dist; t.Toll = MoneyText.Parse(toll) ?? 0; t.Parking = MoneyText.Parse(parking) ?? 0; t.Memo = memo.Trim();
				if (!Data.TripPurposes.Contains(t.Purpose)) Data.TripPurposes.Add(t.Purpose);
				if (original == null) Data.Trips.Add(t);
				t.EntryId = Sync(t.EntryId, t.Toll + t.Parking, "주차/통행료", $"{vName} {t.Purpose}" + (t.To != "" ? $" ({t.To})" : "") + " 하이패스/주차");
			}
			else
			{
				var a = MoneyText.Parse(amount) ?? 0;
				if (string.IsNullOrWhiteSpace(item)) { EditorButtons.Show(error, "정비 항목을 입력해 주세요."); return; }
				var m = original as MaintenanceLog ?? new MaintenanceLog();
				m.VehicleId = vId; m.Date = date.Date; m.Owner = who; m.Odometer = odo; m.Item = item.Trim();
				m.Shop = shop.Trim(); m.Amount = a; m.NextOdometer = (int)(MoneyText.Parse(nextOdo) ?? 0); m.NextDate = nextDate; m.Memo = memo.Trim();
				if (original == null) Data.Maintenances.Add(m);
				m.EntryId = Sync(m.EntryId, a, m.Item is "자동차보험" or "자동차세" ? "자동차보험/세금" : "차량정비", $"{vName} {m.Item}" + (m.Shop != "" ? $" · {m.Shop}" : ""));
			}
			var name = kind switch { CarRecordKind.Fuel => "주유 기록", CarRecordKind.Trip => "운행 기록", _ => "정비 기록" };
			AppState.Save($"{name} {(isEdit ? "수정" : "추가")}");
			_ = HomeManager.Mobile.Services.Nav.Pop();
		}

		root.Add(EditorButtons.Make(isEdit, Delete, Save));
		return CarKit.DialogPage(title, root, 540);
	}

	private static View Mid(View v) { v.VerticalOptions = LayoutOptions.Center; return v; }
}

// ═════════════════════════════════════════════════════════════════
//  차량 등록/수정 (WPF VehicleEditorView + VehicleEditorViewModel)
// ═════════════════════════════════════════════════════════════════
public static class VehicleEditorDesk
{
	private static LedgerStore Store => AppState.Store;
	private static LedgerData Data => Store.Data;

	public static Page Create(VehicleInfo? original, string owner)
	{
		bool isEdit = original != null;
		var title = isEdit ? "차량 수정" : "차량 등록";
		string name = "", plate = "", fuelType = "휘발유", odometer = "", official = "", defaultPrice = "", commuteKm = "", memo = "";
		var who = owner == Owners.All ? Owners.Joint : owner;
		string commuteOwner = ""; bool commute = false, isSold = false; var commuteStart = DateTime.Today;
		if (original is { } v)
		{
			name = v.Name; who = v.Owner; plate = v.Plate; fuelType = v.FuelType;
			odometer = v.InitialOdometer == 0 ? "" : v.InitialOdometer.ToString("N0");
			official = v.OfficialEfficiency == 0 ? "" : v.OfficialEfficiency.ToString("0.#");
			defaultPrice = v.DefaultFuelPrice == 0 ? "" : v.DefaultFuelPrice.ToString("N0");
			commute = v.CommuteEnabled; commuteKm = v.CommuteOneWayKm == 0 ? "" : v.CommuteOneWayKm.ToString("0.#");
			commuteOwner = string.IsNullOrEmpty(v.CommuteOwner) ? v.Owner : v.CommuteOwner;
			commuteStart = v.CommuteLastDate?.AddDays(1) ?? DateTime.Today;
			if (commuteStart > DateTime.Today) commuteStart = DateTime.Today;
			memo = v.Memo; isSold = v.IsSold;
		}

		var preview = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = DK.Primary, LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(0, 10, 0, 0) };
		void UpdatePreview()
		{
			var km = MoneyText.Parse(commuteKm) ?? 0;
			if (!commute || km <= 0) { preview.Text = ""; preview.IsVisible = false; return; }
			var eff = MoneyText.Parse(official) ?? 0;
			var p = original == null ? null : CarCalc.PriceAt(Data, original.Id, DateTime.Today);
			var price = p?.price ?? (MoneyText.Parse(defaultPrice) ?? 0);
			var s = $"평일마다 왕복 {km * 2:0.#}km 자동 기록 (주말·공휴일 제외)";
			if (eff > 0 && price > 0) s += $" · 하루 기름값 약 {Math.Round(km * 2 / eff * price / 10m) * 10m:N0}원";
			preview.Text = s; preview.IsVisible = true;
		}

		var error = EditorButtons.Error();
		var root = new VerticalStackLayout();
		var head = DK.SectionTitle(title); head.Margin = new Thickness(0, 0, 0, 10);
		root.Add(head);

		var top = new Thickness(0, 0, 0, 4);
		var (nameBox, _) = CarKit.Text(name, s => name = s);
		var (plateBox, _) = CarKit.Text(plate, s => plate = s);
		root.Add(CarKit.Two(CarKit.Field("차 이름 (예: 아반떼)", nameBox, top), CarKit.Field("차량번호 (선택)", plateBox, top)));
		root.Add(CarKit.Field("주로 타는 사람", CarKit.OwnerRadios(() => who, o => who = o)));
		var fuels = Defaults.FuelTypes.ToList();
		if (!fuels.Contains(fuelType)) fuels.Add(fuelType);
		var (fuelBox, _, _) = CarKit.Pick(fuels, fuels.IndexOf(fuelType), i => fuelType = fuels[i]);
		root.Add(CarKit.Field("연료", fuelBox));
		var (effBox, _) = CarKit.Text(official, s => { official = s; UpdatePreview(); }, right: true, number: true);
		var (priceBox, _) = CarKit.Text(defaultPrice, s => { defaultPrice = s; UpdatePreview(); }, right: true, number: true);
		root.Add(CarKit.Two(CarKit.Field("내 차 연비 (km/L)", effBox), CarKit.Field("기준 기름값 (원/L, 선택)", priceBox)));
		var hint = DK.SubText("운행거리 ÷ 내 차 연비 × 그때 마지막으로 넣은 리터당 기름값으로 기름값을 계산해요. 주유 기록이 없을 때만 기준 기름값을 씁니다.");
		hint.FontSize = 11; hint.Margin = new Thickness(0, 4, 0, 0);
		root.Add(hint);

		// 출퇴근 자동 기록
		var (kmBox, _) = CarKit.Text(commuteKm, s => { commuteKm = s; UpdatePreview(); }, right: true, number: true);
		var (startBox, _) = CarKit.Date(commuteStart, d => commuteStart = d);
		var note = DK.SubText("토·일·공휴일은 건너뛰어요. 연차·재택 등으로 안 간 날은 차계부에서 그날 출퇴근 기록을 지우면 다시 생기지 않아요.");
		note.FontSize = 11; note.Margin = new Thickness(0, 4, 0, 0);
		var commuteBody = DK.Stack(0,
			CarKit.Two(CarKit.Field("회사까지 거리 (편도 km)", kmBox), CarKit.Field("자동 기록 시작일", startBox)),
			CarKit.Field("출퇴근하는 사람", CarKit.OwnerRadios(() => commuteOwner, o => commuteOwner = o)),
			preview, note);
		commuteBody.IsVisible = commute;
		root.Add(new Border
		{
			BackgroundColor = DK.PrimaryLight, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 },
			Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 14, 0, 0),
			Content = DK.Stack(0, CarKit.Check("평일 출퇴근 자동 기록", commute, c => { commute = c; commuteBody.IsVisible = c; UpdatePreview(); }, bold: true), commuteBody),
		});
		UpdatePreview();

		var (memoBox, _) = CarKit.Text(memo, s => memo = s);
		root.Add(CarKit.Field("메모 (보험사, 구입일 등)", memoBox));
		var sold = CarKit.Check("처분함 (팔았거나 폐차)", isSold, c => isSold = c);
		sold.Margin = new Thickness(0, 12, 0, 0);
		root.Add(sold);
		root.Add(error);

		void Save()
		{
			if (string.IsNullOrWhiteSpace(name)) { EditorButtons.Show(error, "차 이름을 입력해 주세요 (예: 아반떼)."); return; }
			var km = MoneyText.Parse(commuteKm) ?? 0;
			if (commute && km <= 0) { EditorButtons.Show(error, "회사까지 거리(편도 km)를 넣어주세요."); return; }
			var v = original ?? new VehicleInfo();
			v.Name = name.Trim(); v.Owner = who; v.Plate = plate.Trim(); v.FuelType = fuelType;
			v.InitialOdometer = (int)(MoneyText.Parse(odometer) ?? 0);
			v.OfficialEfficiency = MoneyText.Parse(official) ?? 0;
			v.DefaultFuelPrice = MoneyText.Parse(defaultPrice) ?? 0;
			bool turningOn = commute && !v.CommuteEnabled;
			v.CommuteEnabled = commute; v.CommuteOneWayKm = km;
			v.CommuteOwner = string.IsNullOrEmpty(commuteOwner) ? who : commuteOwner;
			// 새로 켰거나 시작일을 앞당기면 그 날부터 생성 (이미 있는 날은 건너뜀)
			if (turningOn || (commute && (v.CommuteLastDate == null || commuteStart.Date <= v.CommuteLastDate.Value.Date)))
				v.CommuteLastDate = commuteStart.Date.AddDays(-1);
			v.Memo = memo.Trim(); v.IsSold = isSold;
			if (original == null) Data.Vehicles.Add(v);
			AppState.Save($"차량 {(isEdit ? "수정" : "등록")}: {v.Name}");
			if (Store.ProcessCommutes() > 0) AppState.RaiseChanged();
			_ = HomeManager.Mobile.Services.Nav.Pop();
		}

		async void Delete()
		{
			if (original == null) return;
			int n = Data.FuelLogs.Count(f => f.VehicleId == original.Id) + Data.Trips.Count(t => t.VehicleId == original.Id)
				  + Data.Maintenances.Count(m => m.VehicleId == original.Id);
			var msg = n > 0 ? $"이 차량의 기록이 {n}건 있습니다. 차량과 기록을 모두 삭제할까요?\n(가계부 지출 내역은 남습니다)\n\n팔았다면 '처분함' 체크를 추천해요."
							: "이 차량을 삭제할까요?";
			if (!await Shell.Current.DisplayAlert("삭제 확인", msg, "삭제", "취소")) return;
			Data.FuelLogs.RemoveAll(f => f.VehicleId == original.Id);
			Data.Trips.RemoveAll(t => t.VehicleId == original.Id);
			Data.Maintenances.RemoveAll(m => m.VehicleId == original.Id);
			Data.Vehicles.Remove(original);
			AppState.Save($"차량 삭제: {original.Name}");
			await HomeManager.Mobile.Services.Nav.Pop();
		}

		root.Add(EditorButtons.Make(isEdit, Delete, Save));
		return CarKit.DialogPage(title, root, 460);
	}
}
