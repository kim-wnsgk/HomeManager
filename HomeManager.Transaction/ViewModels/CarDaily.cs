using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>차계부: 날짜별 묶음 보기 + 빠른 입력 (이동거리 / 하이패스 / 주유)</summary>
    public partial class CarViewModel
    {
        // ═════════════ 날짜별 보기 ═════════════
        [ObservableProperty] private List<CarDay> _days = new();

        private void BuildDays(List<FuelLog> fuels, List<TripLog> trips, List<MaintenanceLog> maints, Func<string, string>? vName)
        {
            string V(string id) => vName == null ? "" : " · " + vName(id);
            var items = new List<CarItem>();
            items.AddRange(trips.Select(t => new CarItem
            {
                Date = t.Date, Kind = CarRecordKind.Trip, Log = t, Owner = t.Owner, Glyph = "",
                Title = (string.IsNullOrWhiteSpace(t.From) && string.IsNullOrWhiteSpace(t.To) ? t.Purpose : $"{t.From} → {t.To}") + (t.IsAuto ? " · 자동" : "") + V(t.VehicleId),
                Detail = string.Join(" · ", new[] { t.Purpose,
                    CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) is decimal est && est > 0 ? $"기름값 약 {est:N0}원" : "",
                    t.Toll > 0 ? $"하이패스 {t.Toll:N0}원" : "", t.Parking > 0 ? $"주차 {t.Parking:N0}원" : "", t.Memo }.Where(s => !string.IsNullOrWhiteSpace(s))),
                Main = $"{t.Distance:0.#} km", Cost = t.Toll + t.Parking, Color = "#3D63DD"
            }));
            items.AddRange(fuels.Select(f => new CarItem
            {
                Date = f.Date, Kind = CarRecordKind.Fuel, Log = f, Owner = f.Owner, Glyph = "",
                Title = (string.IsNullOrWhiteSpace(f.Station) ? "주유" : f.Station) + V(f.VehicleId),
                Detail = string.Join(" · ", new[] { f.FuelType,
                    f.Liters > 0 ? $"{f.Liters:0.##}L" : "", f.UnitPrice > 0 ? $"리터당 {f.UnitPrice:N0}원" : "",
                    }.Where(s => s != "")),
                Main = $"{f.Amount:N0}원", Cost = f.Amount, Color = "#E5484D"
            }));
            items.AddRange(maints.Select(m => new CarItem
            {
                Date = m.Date, Kind = CarRecordKind.Maintenance, Log = m, Owner = m.Owner, Glyph = "",
                Title = m.Item + V(m.VehicleId), Detail = string.Join(" · ", new[] { m.Shop }.Where(s => s != "")),
                Main = $"{m.Amount:N0}원", Cost = m.Amount, Color = "#F0A500"
            }));

            Days = items.GroupBy(i => i.Date.Date).OrderByDescending(g => g.Key).Select(g =>
            {
                var t = trips.Where(x => x.Date.Date == g.Key).ToList();
                var f = fuels.Where(x => x.Date.Date == g.Key).ToList();
                return new CarDay
                {
                    Date = g.Key,
                    Distance = t.Sum(x => x.Distance),
                    EstFuel = t.Sum(x => CarCalc.EstimateFuel(Data, x.VehicleId, x.Distance, x.Date) ?? 0),
                    Toll = t.Sum(x => x.Toll),
                    Parking = t.Sum(x => x.Parking),
                    Fuel = f.Sum(x => x.Amount),
                    Liters = f.Sum(x => x.Liters),
                    Cost = g.Sum(x => x.Cost),
                    Items = g.OrderBy(x => x.Kind).ToList()
                };
            }).ToList();
        }

        [RelayCommand]
        private void EditItem(CarItem? i)
        {
            if (i == null) return;
            string vid = i.Log switch { FuelLog f => f.VehicleId, TripLog t => t.VehicleId, MaintenanceLog m => m.VehicleId, _ => "" };
            Dialogs.EditCarRecord(i.Kind, i.Log, vid, i.Owner);
        }

        // ═════════════ 빠른 입력 ═════════════
        [ObservableProperty] private DateTime _qDate = DateTime.Today;
        [ObservableProperty] private string _qOwner = "";
        [ObservableProperty] private string _qVehicleId = "";
        [ObservableProperty] private string _qPurpose = "출퇴근";
        [ObservableProperty] private string _qDistance = "";
        [ObservableProperty] private string _qToll = "";
        [ObservableProperty] private string _qParking = "";
        [ObservableProperty] private string _qFuelAmount = "";
        [ObservableProperty] private string _qUnitPrice = "";
        [ObservableProperty] private string _qLiters = "";
        [ObservableProperty] private bool _qFull = true;
        [ObservableProperty] private string _qPayId = "";
        [ObservableProperty] private string _qMessage = "";
        [ObservableProperty] private bool _qShowFuel = true;

        public List<Option> QVehicleList => Data.Vehicles.Where(v => !v.IsSold).Select(v => Option.Of(v)).ToList();
        public List<string> PurposeList => Data.TripPurposes;
        public List<Option> PayOptions => Data.Cards.Where(c => !c.IsClosed)
            .OrderByDescending(c => c.Owner == QOwner).ThenBy(c => c.Kind)
            .Select(c => Option.Of(c))
            .Concat(new[] { new Option("cash", "현금"), new Option("bank", "계좌이체"), new Option("none", "가계부에 안 넣음") }).ToList();
        public string QEstimateText => CarCalc.EstimateText(Data, QVehicleId, Money.Parse(QDistance) ?? 0, QDate);
        public string QLitersPreview
        {
            get
            {
                var a = Money.Parse(QFuelAmount); var u = Money.Parse(QUnitPrice); var l = Money.Parse(QLiters);
                if (a > 0 && u > 0 && !(l > 0)) return $"≈ {Math.Round(a.Value / u.Value, 2):0.##} L";
                if (a > 0 && l > 0 && !(u > 0)) return $"≈ 리터당 {Math.Round(a.Value / l.Value, 0):N0}원";
                return "";
            }
        }

        public event Action? FocusRequested;
        public void FocusQuickInput() { SubTab = "날짜별"; FocusRequested?.Invoke(); }

        partial void OnQDistanceChanged(string value) => OnPropertyChanged(nameof(QEstimateText));
        partial void OnQDateChanged(DateTime value) => OnPropertyChanged(nameof(QEstimateText));
        partial void OnQVehicleIdChanged(string value) => OnPropertyChanged(nameof(QEstimateText));
        partial void OnQOwnerChanged(string value) => OnPropertyChanged(nameof(PayOptions));
        partial void OnQFuelAmountChanged(string value) => OnPropertyChanged(nameof(QLitersPreview));
        partial void OnQUnitPriceChanged(string value) => OnPropertyChanged(nameof(QLitersPreview));
        partial void OnQLitersChanged(string value) => OnPropertyChanged(nameof(QLitersPreview));

        [RelayCommand] private void QSetDate(string? s) =>
            QDate = s switch { "어제" => DateTime.Today.AddDays(-1), "그제" => DateTime.Today.AddDays(-2), _ => DateTime.Today };

        private void RefreshQuick()
        {
            OnPropertyChanged(nameof(QVehicleList)); OnPropertyChanged(nameof(PurposeList)); OnPropertyChanged(nameof(PayOptions)); OnPropertyChanged(nameof(QEstimateText));
            if (string.IsNullOrEmpty(QOwner) || Owner != Owners.All) QOwner = Root.DefaultOwner;
            if (string.IsNullOrEmpty(QVehicleId) || !Data.Vehicles.Any(v => v.Id == QVehicleId)) QVehicleId = DefaultVehicle;
            if (string.IsNullOrEmpty(QPayId))
            {
                // 마지막 주유 때 쓴 카드
                var lastFuel = Data.FuelLogs.OrderByDescending(f => f.Date).FirstOrDefault();
                var le = lastFuel == null ? null : Data.Entries.FirstOrDefault(e => e.Id == lastFuel.EntryId);
                QPayId = le != null && !string.IsNullOrEmpty(le.CardId) ? le.CardId : PayOptions.FirstOrDefault()?.Id ?? "cash";
            }
            if (string.IsNullOrEmpty(QUnitPrice))
            {
                var lp = Data.FuelLogs.Where(f => f.UnitPrice > 0).OrderByDescending(f => f.Date).FirstOrDefault();
                if (lp != null) _qUnitPrice = lp.UnitPrice.ToString("N0");
                OnPropertyChanged(nameof(QUnitPrice));
            }
        }

        [RelayCommand]
        private void QuickSave()
        {
            if (!EnsureVehicle()) return;
            if (string.IsNullOrEmpty(QVehicleId)) QVehicleId = DefaultVehicle;
            var veh = Data.Vehicles.First(v => v.Id == QVehicleId);
            var dist = Money.Parse(QDistance) ?? 0;
            var toll = Money.Parse(QToll) ?? 0;
            var parking = Money.Parse(QParking) ?? 0;
            var fuel = Money.Parse(QFuelAmount) ?? 0;
            var unit = Money.Parse(QUnitPrice) ?? 0;
            var liters = Money.Parse(QLiters) ?? 0;
            if (dist <= 0 && toll <= 0 && parking <= 0 && fuel <= 0) { QMessage = "이동거리, 하이패스, 주차비, 주유 금액 중 하나는 넣어주세요."; return; }

            var parts = new List<string>();

            if (dist > 0 || toll > 0 || parking > 0)
            {
                var t = new TripLog
                {
                    VehicleId = veh.Id, Date = QDate.Date, Owner = QOwner, Purpose = string.IsNullOrWhiteSpace(QPurpose) ? "기타" : QPurpose.Trim(),
                    Distance = dist, Toll = toll, Parking = parking
                };
                if (!Data.TripPurposes.Contains(t.Purpose)) Data.TripPurposes.Add(t.Purpose);
                Data.Trips.Add(t);
                if (toll + parking > 0)
                    t.EntryId = AddCarEntry(toll + parking, "주차/통행료", $"{veh.Name} {(toll > 0 ? "하이패스" : "주차")}" + (toll > 0 && parking > 0 ? "/주차" : ""));
                if (dist > 0) parts.Add($"{dist:0.#}km" + (CarCalc.EstimateFuel(Data, veh.Id, dist, QDate) is decimal e2 && e2 > 0 ? $"(기름값 약 {e2:N0}원)" : ""));
                if (toll > 0) parts.Add($"하이패스 {toll:N0}원");
                if (parking > 0) parts.Add($"주차 {parking:N0}원");
            }

            if (fuel > 0)
            {
                if (liters <= 0 && unit > 0) liters = Math.Round(fuel / unit, 2);
                if (unit <= 0 && liters > 0) unit = Math.Round(fuel / liters, 0);
                var f = new FuelLog
                {
                    VehicleId = veh.Id, Date = QDate.Date, Owner = QOwner, Amount = fuel, Liters = liters, UnitPrice = unit,
                    IsFull = QFull, FuelType = veh.FuelType
                };
                Data.FuelLogs.Add(f);
                f.EntryId = AddCarEntry(fuel, "주유비", $"{veh.Name} 주유" + (liters > 0 ? $" ({liters:0.#}L)" : ""));
                parts.Add($"주유 {fuel:N0}원");
            }

            EntryEditorViewModel.LastOwner = QOwner;
            Store.Save($"차계부 {QDate:M.d}: {string.Join(", ", parts)}");
            QDistance = ""; QToll = ""; QParking = ""; QFuelAmount = ""; QLiters = "";
            QMessage = $"✔ {QDate:M월 d일} 저장: {string.Join(", ", parts)}";
        }

        /// <summary>비용을 가계부 지출로 등록 (결제수단 선택값 기준)</summary>
        private string AddCarEntry(decimal amount, string category, string desc)
        {
            if (QPayId == "none" || amount <= 0) return "";
            var e = new LedgerEntry { Type = EntryTypes.Expense, Date = QDate.Date, Owner = QOwner, Amount = amount, Category = category, Description = desc };
            var card = Store.FindCard(QPayId);
            if (card != null)
            {
                e.Method = card.Kind; e.CardId = card.Id;
                e.AccountId = card.Kind == PayMethods.Check ? card.LinkedAccountId : "";
            }
            else e.Method = QPayId == "bank" ? PayMethods.Bank : PayMethods.Cash;
            Data.Entries.Add(e);
            return e.Id;
        }
    }

    public class CarDay
    {
        public DateTime Date { get; set; }
        public decimal Distance { get; set; }
        public decimal EstFuel { get; set; }
        public decimal Toll { get; set; }
        public decimal Parking { get; set; }
        public decimal Fuel { get; set; }
        public decimal Liters { get; set; }
        public decimal Cost { get; set; }
        public List<CarItem> Items { get; set; } = new();
        public string DateText => Date.ToString("M월 d일 (ddd)");
        public string DistanceText => Distance > 0 ? $"{Distance:0.#} km" : "";
        public string EstText => EstFuel > 0 ? $"기름값 약 {EstFuel:N0}" : "";
        public string TollText => Toll > 0 ? $"하이패스 {Toll:N0}" : "";
        public string FuelText => Fuel > 0 ? $"주유 {Fuel:N0}" + (Liters > 0 ? $" ({Liters:0.#}L)" : "") : "";
        public string CostText => Cost > 0 ? $"{Cost:N0}원" : "";
    }

    public class CarItem
    {
        public DateTime Date { get; set; }
        public CarRecordKind Kind { get; set; }
        public object Log { get; set; } = null!;
        public string Owner { get; set; } = "";
        public string Glyph { get; set; } = "";
        public string Title { get; set; } = "";
        public string Detail { get; set; } = "";
        public string Main { get; set; } = "";
        public decimal Cost { get; set; }
        public string Color { get; set; } = "#3D63DD";
    }
}
