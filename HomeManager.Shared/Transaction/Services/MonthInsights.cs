using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>'한눈에' 화면의 한 줄 요약들 (PC·폰·맥 공용)</summary>
    public static class MonthInsights
    {
        private static bool IsThisMonth(DateTime m) => m.Year == DateTime.Today.Year && m.Month == DateTime.Today.Month;

        /// <summary>하루 평균, 이번 달이면 "이대로면 월말 약 …원"</summary>
        public static string Pace(LedgerStore store, DateTime month, string owner)
        {
            var from = new DateTime(month.Year, month.Month, 1);
            var daysIn = DateTime.DaysInMonth(from.Year, from.Month);
            var exp = store.Query(from, from.AddMonths(1).AddDays(-1), owner).Where(e => e.Type == EntryTypes.Expense).ToList();
            var total = exp.Sum(e => e.Amount);
            if (total <= 0) return "";
            if (IsThisMonth(from) && DateTime.Today.Day < daysIn)
            {
                var perDay = exp.Where(e => e.Date.Date <= DateTime.Today).Sum(e => e.Amount) / DateTime.Today.Day;
                return $"하루 평균 {perDay:N0}원 · 이대로면 월말 약 {Math.Round(perDay * daysIn / 1000m) * 1000m:N0}원";
            }
            return $"하루 평균 {total / daysIn:N0}원";
        }

        /// <summary>
        /// 지난달 같은 기간보다 가장 많이 늘어난(없으면 가장 많이 줄어든) 분류 한 줄.
        /// 1만 원 미만 차이는 말하지 않음.
        /// </summary>
        public static string TopCategoryChange(LedgerStore store, DateTime month, string owner)
        {
            var from = new DateTime(month.Year, month.Month, 1);
            var dayCut = IsThisMonth(from) ? DateTime.Today.Day : DateTime.DaysInMonth(from.Year, from.Month);
            var to = from.AddDays(dayCut - 1);
            var pFrom = from.AddMonths(-1);
            var pTo = pFrom.AddDays(Math.Min(dayCut, DateTime.DaysInMonth(pFrom.Year, pFrom.Month)) - 1);
            Dictionary<string, decimal> Sum(DateTime a, DateTime b) => store.Query(a, b, owner)
                .Where(e => e.Type == EntryTypes.Expense && !string.IsNullOrEmpty(e.Category))
                .GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
            var cur = Sum(from, to); var prev = Sum(pFrom, pTo);
            if (prev.Count == 0) return "";
            var diffs = cur.Keys.Union(prev.Keys)
                .Select(c => (c, d: cur.GetValueOrDefault(c) - prev.GetValueOrDefault(c))).ToList();
            var up = diffs.OrderByDescending(x => x.d).FirstOrDefault();
            if (up.d >= 10000) return $"{up.c}에 지난달보다 {up.d:N0}원 더 썼어요";
            var down = diffs.OrderBy(x => x.d).FirstOrDefault();
            if (down.d <= -10000) return $"{down.c}에 지난달보다 {-down.d:N0}원 덜 썼어요 👍";
            return "";
        }

        // ── 달력 ──

        /// <summary>지출 없는 날 수 (이번 달은 오늘까지, 미래 달은 0)</summary>
        public static int NoSpendDays(LedgerStore store, DateTime month, string owner)
        {
            var from = new DateTime(month.Year, month.Month, 1);
            if (from > DateTime.Today) return 0;
            var last = IsThisMonth(from) ? DateTime.Today : from.AddMonths(1).AddDays(-1);
            var spent = store.Query(from, last, owner).Where(e => e.Type == EntryTypes.Expense && e.Amount > 0)
                .Select(e => e.Date.Date).ToHashSet();
            return (last - from).Days + 1 - spent.Count;
        }

        /// <summary>그날 지출 진하기 0~4 (이 달 가장 많이 쓴 날 기준)</summary>
        public static int HeatLevel(decimal expense, decimal max)
        {
            if (expense <= 0 || max <= 0) return 0;
            var r = (double)(expense / max);
            return r >= 0.75 ? 4 : r >= 0.45 ? 3 : r >= 0.2 ? 2 : 1;
        }
        /// <summary>진하기별 칸 배경 (0은 투명)</summary>
        public static readonly string[] HeatColors = { "#00000000", "#FFF4F3", "#FFE4E1", "#FFCFC9", "#FFB3AB" };

        // ── 자산 ──

        /// <summary>순자산이 이번 달 들어 얼마나 바뀌었나 (지난달 말 대비, 계좌 기준 · PC·폰·맥 공용)</summary>
        public static (string Text, bool Up) NetWorthChange(LedgerStore store, string owner)
        {
            var mStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var (pa, pd) = store.NetWorth(owner, mStart.AddDays(-1), includeStocks: false);
            var (na, nd) = store.NetWorth(owner, DateTime.Today, includeStocks: false);
            var diff = (na - nd) - (pa - pd);
            return (pa == 0 && pd == 0 ? "" : $"이번 달 {(diff >= 0 ? "+" : "-")}{Math.Abs(diff):N0}원 (계좌 기준)", diff >= 0);
        }

        /// <summary>이 계좌에 이번 달 들어온 돈·나간 돈 ("이번 달 +300만 · −80만"), 없으면 ""</summary>
        public static string AccountMonthFlow(LedgerStore store, AccountInfo a)
        {
            var from = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var lines = store.AccountStatement(a).Where(l => l.Entry.Date.Date >= from).ToList();
            var inc = lines.Where(l => l.Delta > 0).Sum(l => l.Delta);
            var outg = -lines.Where(l => l.Delta < 0).Sum(l => l.Delta);
            if (inc == 0 && outg == 0) return "";
            var parts = new List<string>();
            if (inc > 0) parts.Add("+" + Short(inc));
            if (outg > 0) parts.Add("−" + Short(outg));
            return "이번 달 " + string.Join(" · ", parts);
        }

        /// <summary>짧은 금액 (1.5만, 300만, 4,500)</summary>
        public static string Short(decimal v) => v >= 10000 ? $"{v / 10000m:0.#}만" : $"{v:N0}";

        /// <summary>예산 남은 돈을 남은 날로 나눈 "하루 …원씩" (이번 달만)</summary>
        public static string DailyAllowance(DateTime month, decimal budget, decimal spent)
        {
            if (!IsThisMonth(month) || budget <= spent) return "";
            var left = DateTime.DaysInMonth(month.Year, month.Month) - DateTime.Today.Day + 1;
            return left > 0 ? $"남은 {left}일 동안 하루 {(budget - spent) / left:N0}원씩" : "";
        }
    }
}
