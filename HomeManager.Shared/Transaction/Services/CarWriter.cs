using HomeManager.Transaction.Models;
using HomeManager.Transaction.ViewModels;

namespace HomeManager.Transaction.Services
{
    /// <summary>차계부 빠른 입력 값</summary>
    public class CarQuickInput
    {
        public string VehicleId { get; set; } = "";
        public DateTime Date { get; set; } = DateTime.Today;
        public string Owner { get; set; } = Owners.Husband;
        public string Purpose { get; set; } = "출퇴근";
        public decimal Distance { get; set; }
        public decimal Toll { get; set; }
        public decimal Parking { get; set; }
        public decimal FuelAmount { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal Liters { get; set; }
        public bool Full { get; set; } = true;
        /// <summary>카드 Id, 또는 "cash" / "bank" / "none"(가계부에 안 넣음)</summary>
        public string PayId { get; set; } = "cash";
    }

    /// <summary>
    /// 차계부 저장 규칙 (PC·폰 공용): 운행/주유 기록을 만들고, 비용(하이패스·주차·주유)은
    /// 고른 결제수단으로 가계부 지출에 함께 기록하고 서로 연결(EntryId)함.
    /// </summary>
    public static class CarWriter
    {
        /// <summary>빠른 입력 저장. 성공하면 저장 문구(예: "42km, 하이패스 3,400원"), 실패하면 null과 오류</summary>
        public static (string? saved, string? error) QuickSave(LedgerStore store, CarQuickInput q)
        {
            var data = store.Data;
            var veh = data.Vehicles.FirstOrDefault(v => v.Id == q.VehicleId);
            if (veh == null) return (null, "차량을 먼저 등록해 주세요.");
            if (q.Distance <= 0 && q.Toll <= 0 && q.Parking <= 0 && q.FuelAmount <= 0)
                return (null, "이동거리, 하이패스, 주차비, 주유 금액 중 하나는 넣어주세요.");

            var parts = new List<string>();
            if (q.Distance > 0 || q.Toll > 0 || q.Parking > 0)
            {
                var t = new TripLog
                {
                    VehicleId = veh.Id, Date = q.Date.Date, Owner = q.Owner, Purpose = string.IsNullOrWhiteSpace(q.Purpose) ? "기타" : q.Purpose.Trim(),
                    Distance = q.Distance, Toll = q.Toll, Parking = q.Parking
                };
                if (!data.TripPurposes.Contains(t.Purpose)) data.TripPurposes.Add(t.Purpose);
                data.Trips.Add(t);
                if (q.Toll + q.Parking > 0)
                    t.EntryId = AddEntry(store, q, q.Toll + q.Parking, "주차/통행료", $"{veh.Name} {(q.Toll > 0 ? "하이패스" : "주차")}" + (q.Toll > 0 && q.Parking > 0 ? "/주차" : ""));
                if (q.Distance > 0) parts.Add($"{q.Distance:0.#}km" + (CarCalc.EstimateFuel(data, veh.Id, q.Distance, q.Date) is decimal e2 && e2 > 0 ? $"(기름값 약 {e2:N0}원)" : ""));
                if (q.Toll > 0) parts.Add($"하이패스 {q.Toll:N0}원");
                if (q.Parking > 0) parts.Add($"주차 {q.Parking:N0}원");
            }
            if (q.FuelAmount > 0)
            {
                var liters = q.Liters; var unit = q.UnitPrice;
                if (liters <= 0 && unit > 0) liters = Math.Round(q.FuelAmount / unit, 2);
                if (unit <= 0 && liters > 0) unit = Math.Round(q.FuelAmount / liters, 0);
                var f = new FuelLog
                {
                    VehicleId = veh.Id, Date = q.Date.Date, Owner = q.Owner, Amount = q.FuelAmount, Liters = liters, UnitPrice = unit,
                    IsFull = q.Full, FuelType = veh.FuelType
                };
                data.FuelLogs.Add(f);
                f.EntryId = AddEntry(store, q, q.FuelAmount, "주유비", $"{veh.Name} 주유" + (liters > 0 ? $" ({liters:0.#}L)" : ""));
                parts.Add($"주유 {q.FuelAmount:N0}원");
            }
            return (string.Join(", ", parts), null);
        }

        private static string AddEntry(LedgerStore store, CarQuickInput q, decimal amount, string category, string desc)
        {
            if (q.PayId == "none" || amount <= 0) return "";
            var e = new LedgerEntry { Type = EntryTypes.Expense, Date = q.Date.Date, Owner = q.Owner, Amount = amount, Category = category, Description = desc };
            var card = store.FindCard(q.PayId);
            if (card != null)
            {
                e.Method = card.Kind; e.CardId = card.Id;
                e.AccountId = card.Kind == PayMethods.Check ? card.LinkedAccountId : "";
            }
            else e.Method = q.PayId == "bank" ? PayMethods.Bank : PayMethods.Cash;
            store.Data.Entries.Add(e);
            return e.Id;
        }

        /// <summary>마지막 주유 때 쓴 결제수단 (빠른 입력 기본값)</summary>
        public static string LastPayId(LedgerData d)
        {
            var lastFuel = d.FuelLogs.OrderByDescending(f => f.Date).FirstOrDefault();
            var le = lastFuel == null ? null : d.Entries.FirstOrDefault(e => e.Id == lastFuel.EntryId);
            return le != null && !string.IsNullOrEmpty(le.CardId) ? le.CardId : le?.Method == PayMethods.Bank ? "bank" : "";
        }

        /// <summary>마지막으로 넣은 리터당 가격</summary>
        public static decimal LastUnitPrice(LedgerData d) =>
            d.FuelLogs.Where(f => f.UnitPrice > 0).OrderByDescending(f => f.Date).FirstOrDefault()?.UnitPrice ?? 0;

        /// <summary>기록 삭제 (연결된 가계부 지출도 같이). 저장은 하지 않음</summary>
        public static void Delete(LedgerStore store, object log)
        {
            var d = store.Data; string entryId = "";
            switch (log)
            {
                case FuelLog f: entryId = f.EntryId; d.FuelLogs.Remove(f); break;
                case TripLog t: entryId = t.EntryId; d.Trips.Remove(t); break;
                case MaintenanceLog m: entryId = m.EntryId; d.Maintenances.Remove(m); break;
            }
            d.Entries.RemoveAll(e => e.Id == entryId && entryId != "");
        }

        /// <summary>기록의 비용을 가계부 지출로 등록/갱신/삭제하고 연결 ID 반환 (수정 화면용)</summary>
        public static string SyncEntry(LedgerStore store, string entryId, bool link, decimal cost, string category, string desc,
                                       DateTime date, string owner, string method, string cardId, string accountId, string memo)
        {
            var d = store.Data;
            var e = d.Entries.FirstOrDefault(x => x.Id == entryId);
            if (!link || cost <= 0)
            {
                if (e != null) d.Entries.Remove(e);
                return "";
            }
            if (e == null) { e = new LedgerEntry(); d.Entries.Add(e); }
            bool isCard = PayMethods.IsCard(method);
            e.Type = EntryTypes.Expense; e.Date = date.Date; e.Owner = owner; e.Amount = cost; e.Category = category;
            e.Description = desc; e.Method = method; e.Memo = memo.Trim();
            e.CardId = isCard ? cardId : "";
            e.AccountId = isCard ? (method == PayMethods.Check ? store.FindCard(cardId)?.LinkedAccountId ?? "" : "") : accountId;
            return e.Id;
        }
    }

    /// <summary>고정 항목 저장 규칙 (PC·폰 공용)</summary>
    public static class RecurringRules
    {
        /// <summary>
        /// 저장 직전 처리 상태 맞추기: 새 항목은 지난 회차를 기록하지 않음(backfill이면 기록),
        /// 날짜/주기를 바꿨으면 어제까지 처리된 것으로 봄.
        /// </summary>
        public static void BeforeSave(RecurringItem r, bool isNew, bool scheduleChanged, bool backfill)
        {
            if (isNew)
            {
                if (!backfill && r.StartDate < DateTime.Today) r.LastRecorded = DateTime.Today.AddDays(-1);
            }
            else if (scheduleChanged && (r.LastRecorded == null || r.LastRecorded < DateTime.Today.AddDays(-1)))
            {
                r.LastRecorded = DateTime.Today.AddDays(-1);
            }
        }
    }
}
