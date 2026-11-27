using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.ViewModels
{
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
}
