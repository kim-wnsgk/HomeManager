using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using HomeManager.Transaction.Views;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>자동차 탭: 주유 / 운행 / 정비 기록과 연비·비용 통계</summary>
    public partial class CarViewModel : PeriodPageBase
    {
        public CarViewModel(LedgerViewModel root) : base(root)
        { }

        public string[] SubTabs { get; } = { "날짜별", "주유", "운행", "정비" };
        public List<Option> VehicleList => new[] { new Option("", "모든 차량") }
            .Concat(Data.Vehicles.Where(v => !v.IsSold).Select(v => Option.Of(v))).ToList();

        [ObservableProperty] private string _vehicleId = "";
        [ObservableProperty] private string _subTab = "날짜별";

        [ObservableProperty] private List<FuelRow> _fuelRows = new();
        [ObservableProperty] private List<TripRow> _tripRows = new();
        [ObservableProperty] private List<MaintRow> _maintRows = new();
        [ObservableProperty] private List<VehicleRow> _vehicles = new();
        [ObservableProperty] private List<string> _reminders = new();
        [ObservableProperty] private List<BarItem> _purposeBars = new();
        [ObservableProperty] private List<BarItem> _costBars = new();
        [ObservableProperty] private List<MonthBar> _monthlyFuel = new();

        [ObservableProperty] private decimal _fuelCost;
        [ObservableProperty] private decimal _liters;
        [ObservableProperty] private decimal _avgUnitPrice;
        [ObservableProperty] private string _efficiencyText = "-";
        [ObservableProperty] private decimal _distance;
        [ObservableProperty] private decimal _tripDistance;
        [ObservableProperty] private decimal _maintCost;
        [ObservableProperty] private decimal _tollParking;
        [ObservableProperty] private string _costPerKmText = "-";
        [ObservableProperty] private string _lastPriceText = "";

        public bool HasVehicle => Data.Vehicles.Count > 0;
        public decimal TotalCarCost => FuelCost + MaintCost + TollParking;

        partial void OnVehicleIdChanged(string value) => Refresh();

        private string DefaultVehicle => !string.IsNullOrEmpty(VehicleId) ? VehicleId
            : Data.Vehicles.Where(v => !v.IsSold).OrderByDescending(v => v.Owner == Root.DefaultOwner).FirstOrDefault()?.Id ?? "";

        [RelayCommand] private void AddVehicle() => Dialogs.EditVehicle(null, Root.DefaultOwner);
        [RelayCommand] private void EditVehicle(VehicleRow? r) { if (r != null) Dialogs.EditVehicle(r.Vehicle, r.Vehicle.Owner); }

        [RelayCommand] private void AddFuel()  { if (EnsureVehicle()) Dialogs.EditCarRecord(CarRecordKind.Fuel, null, DefaultVehicle, Root.DefaultOwner); }
        [RelayCommand] private void AddTrip()  { if (EnsureVehicle()) Dialogs.EditCarRecord(CarRecordKind.Trip, null, DefaultVehicle, Root.DefaultOwner); }
        [RelayCommand] private void AddMaint() { if (EnsureVehicle()) Dialogs.EditCarRecord(CarRecordKind.Maintenance, null, DefaultVehicle, Root.DefaultOwner); }
        [RelayCommand] private void EditFuel(FuelRow? r)   { if (r != null) Dialogs.EditCarRecord(CarRecordKind.Fuel, r.Log, r.Log.VehicleId, r.Log.Owner); }
        [RelayCommand] private void EditTrip(TripRow? r)   { if (r != null) Dialogs.EditCarRecord(CarRecordKind.Trip, r.Log, r.Log.VehicleId, r.Log.Owner); }
        [RelayCommand] private void EditMaint(MaintRow? r) { if (r != null) Dialogs.EditCarRecord(CarRecordKind.Maintenance, r.Log, r.Log.VehicleId, r.Log.Owner); }

        private bool EnsureVehicle()
        {
            if (Data.Vehicles.Any(v => !v.IsSold)) return true;
            MessageBox.Show("먼저 차량을 등록해 주세요. ('＋ 차량 등록' 버튼)", "자동차");
            Dialogs.EditVehicle(null, Root.DefaultOwner);
            return Data.Vehicles.Any(v => !v.IsSold);
        }

        public static int CurrentOdometer(LedgerData d, string vehicleId)
        {
            var v = d.Vehicles.FirstOrDefault(x => x.Id == vehicleId);
            var odos = d.FuelLogs.Where(f => f.VehicleId == vehicleId).Select(f => f.Odometer)
                .Concat(d.Trips.Where(t => t.VehicleId == vehicleId).Select(t => t.EndOdometer))
                .Concat(d.Maintenances.Where(m => m.VehicleId == vehicleId).Select(m => m.Odometer));
            return Math.Max(v?.InitialOdometer ?? 0, odos.DefaultIfEmpty(0).Max());
        }

        /// <summary>가득 주유 ~ 가득 주유 사이로 계산한 연비 (km/L)</summary>
        public static decimal? Efficiency(IEnumerable<FuelLog> logs)
        {
            var list = logs.Where(f => f.Odometer > 0).OrderBy(f => f.Odometer).ToList();
            decimal km = 0, liters = 0;
            FuelLog? lastFull = null; decimal pending = 0;
            foreach (var f in list)
            {
                if (lastFull == null) { if (f.IsFull) lastFull = f; continue; }
                pending += f.Liters;
                if (f.IsFull)
                {
                    km += f.Odometer - lastFull.Odometer; liters += pending;
                    lastFull = f; pending = 0;
                }
            }
            return liters > 0 && km > 0 ? Math.Round(km / liters, 1) : null;
        }

        public override void Refresh()
        {
            OnPropertyChanged(nameof(VehicleList));
            OnPropertyChanged(nameof(HasVehicle));
            bool VMatch(string id) => string.IsNullOrEmpty(VehicleId) || id == VehicleId;
            bool OMatch(string o) => LedgerStore.OwnerMatch(o, Owner);
            bool InRange(DateTime d) => d.Date >= From.Date && d.Date <= To.Date;
            string VName(string id) => Data.Vehicles.FirstOrDefault(v => v.Id == id)?.Name ?? "";
            bool multi = Data.Vehicles.Count > 1 && string.IsNullOrEmpty(VehicleId);

            var fuels = Data.FuelLogs.Where(f => VMatch(f.VehicleId) && OMatch(f.Owner) && InRange(f.Date)).OrderByDescending(f => f.Date).ThenByDescending(f => f.Odometer).ToList();
            var trips = Data.Trips.Where(t => VMatch(t.VehicleId) && OMatch(t.Owner) && InRange(t.Date)).OrderByDescending(t => t.Date).ThenByDescending(t => t.EndOdometer).ToList();
            var maints = Data.Maintenances.Where(m => VMatch(m.VehicleId) && OMatch(m.Owner) && InRange(m.Date)).OrderByDescending(m => m.Date).ToList();

            FuelRows = fuels.Select(f => new FuelRow(f, multi ? VName(f.VehicleId) : "", null)).ToList();
            TripRows = trips.Select(t => new TripRow(t, multi ? VName(t.VehicleId) : "", CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) ?? 0)).ToList();
            MaintRows = maints.Select(m => new MaintRow(m, multi ? VName(m.VehicleId) : "")).ToList();

            FuelCost = fuels.Sum(f => f.Amount);
            Liters = fuels.Sum(f => f.Liters);
            AvgUnitPrice = Liters > 0 ? Math.Round(FuelCost / Liters, 0) : 0;
            MaintCost = maints.Sum(m => m.Amount);
            TollParking = trips.Sum(t => t.Toll + t.Parking);
            TripDistance = trips.Sum(t => t.Distance);
            Distance = TripDistance;

            // 내 차 연비 × 그 당시 최근 기름값으로 계산한 예상 기름값
            EstimatedFuel = trips.Sum(t => CarCalc.EstimateFuel(Data, t.VehicleId, t.Distance, t.Date) ?? 0);
            var veh = Data.Vehicles.FirstOrDefault(v => v.Id == VehicleId)
                   ?? Data.Vehicles.Where(v => !v.IsSold).OrderByDescending(v => trips.Count(t => t.VehicleId == v.Id)).FirstOrDefault();
            var price = veh == null ? null : CarCalc.PriceAt(Data, veh.Id, DateTime.Today);
            EfficiencyText = veh != null && veh.OfficialEfficiency > 0 ? $"{veh.OfficialEfficiency:0.#} km/L" : "-";
            EfficiencySub = veh == null ? "" : veh.OfficialEfficiency <= 0 ? "차량 정보에서 연비를 넣어주세요"
                          : price is { } p ? $"1km당 기름값 약 {p.price / veh.OfficialEfficiency:N0}원" : "기름값 기록이 없어요";
            CostPerKmText = Distance > 0 ? $"{(EstimatedFuel + MaintCost + TollParking) / Distance:N0}원/km" : "-";
            OnPropertyChanged(nameof(TotalCarCost));

            LastPriceText = price is { } lp ? $"기준 기름값 {lp.price:N0}원/L ({lp.source})" : "";

            PurposeBars = BarItem.From(trips.GroupBy(t => t.Purpose).Select(g => (g.Key, g.Sum(t => t.Distance), $"{g.Count()}회")), TripDistance, "#8E7CC3");
            foreach (var b in PurposeBars) b.Unit = "km";
            CostBars = BarItem.From(new[]
            {
                ("예상 기름값", EstimatedFuel, "운행 기준"),
                ("실제 주유", FuelCost, $"{fuels.Count}회"),
                ("정비/수리", MaintCost, $"{maints.Count}건"),
                ("하이패스/주차", TollParking, "")
            }, null, "#F0A500");

            // 최근 12개월 차량비
            var end = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var months = Enumerable.Range(0, 12).Select(i => end.AddMonths(i - 11)).ToList();
            var mb = months.Select(m => new MonthBar
            {
                Month = m,
                Expense = Data.FuelLogs.Where(f => VMatch(f.VehicleId) && OMatch(f.Owner) && f.Date.Year == m.Year && f.Date.Month == m.Month).Sum(f => f.Amount)
                        + Data.Maintenances.Where(x => VMatch(x.VehicleId) && OMatch(x.Owner) && x.Date.Year == m.Year && x.Date.Month == m.Month).Sum(x => x.Amount)
                        + Data.Trips.Where(x => VMatch(x.VehicleId) && OMatch(x.Owner) && x.Date.Year == m.Year && x.Date.Month == m.Month).Sum(x => x.Toll + x.Parking)
            }).ToList();
            var max = mb.Max(b => b.Expense);
            foreach (var b in mb) b.ExpenseRatio = max == 0 ? 0 : (double)(b.Expense / max);
            MonthlyFuel = mb;

            // 차량 카드 + 정비 알림 (날짜 기준)
            var rem = new List<string>();
            Vehicles = Data.Vehicles.Select(v =>
            {
                foreach (var m in Data.Maintenances.Where(m => m.VehicleId == v.Id).GroupBy(m => m.Item)
                                                   .Select(g => g.OrderByDescending(x => x.Date).First()))
                {
                    if (m.NextDate.HasValue && (m.NextDate.Value - DateTime.Today).TotalDays <= 30)
                        rem.Add($"{v.Name} · {m.Item}: {(m.NextDate < DateTime.Today ? "예정일 지남" : $"D-{(m.NextDate.Value - DateTime.Today).Days}")} ({m.NextDate:yyyy.MM.dd})");
                }
                return new VehicleRow(v, CarCalc.PriceAt(Data, v.Id, DateTime.Today)?.price);
            }).ToList();
            Reminders = rem;
            BuildDays(fuels, trips, maints, multi ? (Func<string, string>)VName : null);
            RefreshQuick();
        }

        [ObservableProperty] private decimal _estimatedFuel;
        [ObservableProperty] private string _efficiencySub = "";
    }

    /// <summary>예상 기름값 계산: 이동거리 ÷ 내 차 연비 × 그 날짜 기준 최근 리터당 가격</summary>
    public static class CarCalc
    {
        /// <summary>해당 날짜까지 마지막으로 넣은 리터당 가격 (같은 차 우선 → 다른 차 → 차량 기준 기름값)</summary>
        public static (decimal price, string source)? PriceAt(LedgerData d, string vehicleId, DateTime date)
        {
            var logs = d.FuelLogs.Where(f => f.UnitPrice > 0).ToList();
            var f = logs.Where(x => x.VehicleId == vehicleId && x.Date.Date <= date.Date).OrderByDescending(x => x.Date).FirstOrDefault()
                 ?? logs.Where(x => x.Date.Date <= date.Date).OrderByDescending(x => x.Date).FirstOrDefault();
            if (f != null) return (f.UnitPrice, $"{f.Date:M.d} 주유");
            var v = d.Vehicles.FirstOrDefault(x => x.Id == vehicleId);
            if (v != null && v.DefaultFuelPrice > 0) return (v.DefaultFuelPrice, "차량 기준 기름값");
            // 그 날짜 이전 기록이 없으면 가장 가까운 이후 기록
            var after = logs.Where(x => x.VehicleId == vehicleId).OrderBy(x => x.Date).FirstOrDefault() ?? logs.OrderBy(x => x.Date).FirstOrDefault();
            return after == null ? null : (after.UnitPrice, $"{after.Date:M.d} 주유");
        }

        public static decimal? EstimateFuel(LedgerData d, string vehicleId, decimal km, DateTime date)
        {
            var v = d.Vehicles.FirstOrDefault(x => x.Id == vehicleId);
            if (v == null || v.OfficialEfficiency <= 0 || km <= 0) return null;
            var p = PriceAt(d, vehicleId, date);
            if (p == null) return null;
            return Math.Round(km / v.OfficialEfficiency * p.Value.price / 10m, 0) * 10m;   // 10원 단위
        }

        public static string EstimateText(LedgerData d, string vehicleId, decimal km, DateTime date)
        {
            var v = d.Vehicles.FirstOrDefault(x => x.Id == vehicleId);
            if (v == null || km <= 0) return "";
            if (v.OfficialEfficiency <= 0) return "차량 정보에 연비를 넣으면 기름값을 계산해 드려요";
            var p = PriceAt(d, vehicleId, date);
            if (p == null) return "주유를 한 번 기록하거나 차량 정보에 기준 기름값을 넣어주세요";
            var est = Math.Round(km / v.OfficialEfficiency * p.Value.price / 10m, 0) * 10m;
            return $"기름값 약 {est:N0}원  ({km:0.#}km ÷ {v.OfficialEfficiency:0.#}km/L × {p.Value.price:N0}원)";
        }
    }

    public enum CarRecordKind { Fuel, Trip, Maintenance }

    public class VehicleRow
    {
        public VehicleInfo Vehicle { get; }
        public decimal? Price { get; }
        public VehicleRow(VehicleInfo v, decimal? price) { Vehicle = v; Price = price; }
        public string Title => Vehicle.Name + (Vehicle.IsSold ? " (처분)" : "");
        public string Sub => string.Join(" · ", new[] { Vehicle.Plate, Vehicle.FuelType, Vehicle.Owner }.Where(s => !string.IsNullOrWhiteSpace(s)));
        public string OdoText => Vehicle.OfficialEfficiency > 0 ? $"{Vehicle.OfficialEfficiency:0.#} km/L" : "연비 미입력";
        public string EffText => Vehicle.OfficialEfficiency <= 0 ? "눌러서 내 차 연비를 넣어주세요 (기름값 계산에 사용)"
            : Price is { } p ? $"기준 기름값 {p:N0}원/L · 1km당 약 {p / Vehicle.OfficialEfficiency:N0}원" : "기름값 기록 없음";
    }

    public class FuelRow
    {
        public FuelLog Log { get; }
        public string VehicleName { get; }
        public decimal? Efficiency { get; }
        public FuelRow(FuelLog f, string vName, decimal? eff) { Log = f; VehicleName = vName; Efficiency = eff; }
        public string DateText => Log.Date.ToString("yyyy.MM.dd (ddd)");
        public string Title => (string.IsNullOrWhiteSpace(Log.Station) ? "주유" : Log.Station) + (VehicleName == "" ? "" : $" · {VehicleName}");
        public string Detail => $"{Log.FuelType} {Log.Liters:0.##}L × {Log.UnitPrice:N0}원";
        public string AmountText => $"{Log.Amount:N0}원";
        public string EffText => Efficiency.HasValue ? $"{Efficiency:0.0} km/L" : "";
        public string Owner => Log.Owner;
    }

    public class TripRow
    {
        public TripLog Log { get; }
        public string VehicleName { get; }
        public decimal EstFuel { get; }
        public TripRow(TripLog t, string vName, decimal est = 0) { Log = t; VehicleName = vName; EstFuel = est; }
        public string DateText => Log.Date.ToString("yyyy.MM.dd (ddd)");
        public string Route => string.IsNullOrWhiteSpace(Log.From) && string.IsNullOrWhiteSpace(Log.To) ? Log.Purpose : $"{Log.From} → {Log.To}";
        public string Detail => string.Join(" · ", new[]
        {
            Log.Purpose,
            EstFuel > 0 ? $"기름값 약 {EstFuel:N0}원" : "",
            Log.Toll > 0 ? $"하이패스 {Log.Toll:N0}원" : "",
            Log.Parking > 0 ? $"주차 {Log.Parking:N0}원" : "",
            VehicleName
        }.Where(s => s != ""));
        public string DistanceText => $"{Log.Distance:N1} km";
        public string Owner => Log.Owner;
        public string Memo => Log.Memo;
    }

    public class MaintRow
    {
        public MaintenanceLog Log { get; }
        public string VehicleName { get; }
        public MaintRow(MaintenanceLog m, string vName) { Log = m; VehicleName = vName; }
        public string DateText => Log.Date.ToString("yyyy.MM.dd (ddd)");
        public string Title => Log.Item + (VehicleName == "" ? "" : $" · {VehicleName}");
        public string Detail => string.Join(" · ", new[]
        {
            Log.Shop,
            Log.NextDate.HasValue ? $"다음 {Log.NextDate:yyyy.MM.dd}" : ""
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        public string AmountText => $"{Log.Amount:N0}원";
        public string Owner => Log.Owner;
    }
}
