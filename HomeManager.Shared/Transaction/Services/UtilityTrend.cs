using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>
    /// 관리비·공과금 추이 (PC·폰·맥 공통) — 관리비·전기·가스·수도·통신을 달마다 모아
    /// 지난달·작년 같은 달·최근 3달 평균과 비교하고, 많이 나온 달을 알려 줌.
    /// 분류(주거/관리비·공과금·통신비) + 내용 낱말(한전·도시가스·수도 등)로 나눔
    /// </summary>
    public static class UtilityTrend
    {
        public const string Management = "관리비";
        public const string Electric = "전기";
        public const string Gas = "가스";
        public const string Water = "수도";
        public const string Telecom = "통신";
        public const string Other = "기타 공과금";
        public static readonly string[] Kinds = { Management, Electric, Gas, Water, Telecom, Other };

        public static string Color(string kind) => kind switch
        {
            Management => "#4F6FA0",
            Electric => "#F0A500",
            Gas => "#E2554F",
            Water => "#2D9CDB",
            Telecom => "#8E7CC3",
            _ => "#8A94A6",
        };

        public static string Icon(string kind) => kind switch
        {
            Management => "🏢", Electric => "💡", Gas => "🔥", Water => "💧", Telecom => "📶", _ => "🧾",
        };

        private static bool Has(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));

        /// <summary>이 내역이 어느 칸인지 (관리비·공과금이 아니면 null)</summary>
        public static string? KindOf(LedgerEntry e)
        {
            if (e.Type != EntryTypes.Expense) return null;
            var t = $"{e.Description} {e.Memo}";
            string? byWord =
                Has(t, "전기", "한전", "한국전력") ? Electric
                : Has(t, "도시가스", "가스요금", "가스비", "난방비", "가스") ? Gas
                : Has(t, "수도") ? Water
                : Has(t, "인터넷", "휴대폰", "핸드폰", "통신", "SKT", "SK텔레콤", "KT", "LG U+", "LGU+", "유플러스", "알뜰폰", "IPTV") ? Telecom
                : Has(t, "관리비") ? Management
                : null;
            return e.Category switch
            {
                "주거/관리비" => byWord is Electric or Gas or Water ? byWord : Management,
                "공과금" => byWord ?? Other,
                "통신비" => Telecom,
                _ => byWord is Electric or Gas or Water && Has(t, "요금", "고지", "한전", "도시가스", "수도") ? byWord : null,
            };
        }

        public sealed class Row
        {
            public string Kind { get; init; } = "";
            public decimal[] ByMonth { get; init; } = Array.Empty<decimal>();
            public decimal This { get; init; }
            public decimal LastMonth { get; init; }
            public decimal LastYear { get; init; }
            public decimal Avg3 { get; init; }
            public decimal YearTotal { get; init; }
            public string Label => $"{Icon(Kind)} {Kind}";
            public string ColorHex => Color(Kind);
            public double Ratio { get; set; }
            public string ThisText => This == 0 ? "-" : $"{This:N0}원";
            public string LastMonthText => LastMonth == 0 ? "-" : $"{LastMonth:N0}원";
            public string LastYearText => LastYear == 0 ? "-" : $"{LastYear:N0}원";
            public string Avg3Text => Avg3 == 0 ? "-" : $"{Avg3:N0}원";
            /// <summary>작년 같은 달(없으면 3달 평균)보다 얼마나</summary>
            public string ChangeText
            {
                get
                {
                    var b = LastYear > 0 ? LastYear : Avg3;
                    if (This == 0 || b == 0) return "";
                    var p = (This - b) / b;
                    if (Math.Abs(p) < 0.01m) return $"비슷해요 ({(LastYear > 0 ? "작년 같은 달" : "3달 평균")})";
                    return $"{(p >= 0 ? "▲" : "▼")} {Math.Abs(p):P0} ({(LastYear > 0 ? "작년 같은 달" : "3달 평균")})";
                }
            }
            public bool Up => Alert(this) != null;
        }

        public sealed class MonthTotal
        {
            public DateTime Month { get; init; }
            public decimal Total { get; init; }
            public Dictionary<string, decimal> ByKind { get; init; } = new();
            public double Ratio { get; set; }
            public bool Selected { get; init; }
            public string Label => Month.Month == 1 ? Month.ToString("yy.M월") : Month.ToString("M월");
            public string Short => Total == 0 ? "" : Total >= 10000 ? $"{Total / 10000m:0.#}만" : $"{Total:N0}";
            public string Tip => $"{Month:yyyy년 M월} 합계 {Total:N0}원" +
                string.Concat(ByKind.Where(k => k.Value > 0).Select(k => $"\n{Icon(k.Key)} {k.Key} {k.Value:N0}원"));
        }

        public sealed class Report
        {
            public DateTime Month { get; init; }
            public List<DateTime> Months { get; init; } = new();
            public List<Row> Rows { get; init; } = new();
            public List<MonthTotal> Totals { get; init; } = new();
            public List<string> Alerts { get; init; } = new();
            public decimal This => Rows.Sum(r => r.This);
            public decimal LastMonth => Rows.Sum(r => r.LastMonth);
            public decimal LastYear => Rows.Sum(r => r.LastYear);
            public decimal YearTotal { get; init; }
            public decimal PrevYearTotal { get; init; }
            /// <summary>최근 12달 한 달 평균</summary>
            public decimal MonthlyAvg { get; init; }
            public bool Empty => Totals.All(t => t.Total == 0);
            public string ThisText => $"{This:N0}원";
            public string CompareText => LastYear > 0
                ? $"작년 {Month:M월} {LastYear:N0}원보다 {(This >= LastYear ? "+" : "-")}{Math.Abs(This - LastYear):N0}원"
                : LastMonth > 0 ? $"지난달 {LastMonth:N0}원보다 {(This >= LastMonth ? "+" : "-")}{Math.Abs(This - LastMonth):N0}원" : "비교할 달이 없어요";
            public string YearText => PrevYearTotal > 0
                ? $"{Month.Year}년 {YearTotal:N0}원 · {Month.Year - 1}년 {PrevYearTotal:N0}원"
                : $"{Month.Year}년 {YearTotal:N0}원";
        }

        /// <summary>많이 나왔으면 알림 문장 (작년 같은 달보다 20%↑ 또는 3달 평균보다 30%↑, 1만 원 넘게 차이)</summary>
        public static string? Alert(Row r)
        {
            if (r.This <= 0) return null;
            if (r.LastYear > 0 && r.This > r.LastYear * 1.2m && r.This - r.LastYear >= 10000)
                return $"{Icon(r.Kind)} {r.Kind}: 작년 같은 달보다 {(r.This - r.LastYear) / r.LastYear:P0} 많아요 ({r.LastYear:N0} → {r.This:N0}원)";
            if (r.Avg3 > 0 && r.This > r.Avg3 * 1.3m && r.This - r.Avg3 >= 10000)
                return $"{Icon(r.Kind)} {r.Kind}: 최근 3달 평균보다 {(r.This - r.Avg3) / r.Avg3:P0} 많아요 ({r.Avg3:N0} → {r.This:N0}원)";
            return null;
        }

        /// <param name="month">보는 달 (1일)</param>
        /// <param name="owner">사람 거르기 (전체/남편/아내/공동)</param>
        public static Report Compute(LedgerStore store, DateTime month, string owner = Owners.All)
        {
            month = new DateTime(month.Year, month.Month, 1);
            var start = month.AddMonths(-11);
            var lyStart = new DateTime(month.Year - 1, 1, 1);
            var from = lyStart < start.AddMonths(-12) ? lyStart : start.AddMonths(-12);
            var to = month.AddMonths(1).AddDays(-1);
            var all = store.Query(from, new DateTime(month.Year, 12, 31), owner)
                .Select(e => (e, k: KindOf(e))).Where(x => x.k != null).ToList();

            decimal Sum(string? kind, DateTime m) => all.Where(x => (kind == null || x.k == kind) && x.e.Date.Year == m.Year && x.e.Date.Month == m.Month).Sum(x => x.e.Amount);

            var months = Enumerable.Range(0, 12).Select(i => start.AddMonths(i)).ToList();
            var rows = new List<Row>();
            foreach (var k in Kinds)
            {
                var by = months.Select(m => Sum(k, m)).ToArray();
                if (by.All(v => v == 0) && Sum(k, month.AddYears(-1)) == 0) continue;
                rows.Add(new Row
                {
                    Kind = k, ByMonth = by,
                    This = by[^1], LastMonth = by[^2],
                    LastYear = Sum(k, month.AddYears(-1)),
                    Avg3 = Math.Round((by[^2] + by[^3] + by[^4]) / 3m, 0),
                    YearTotal = all.Where(x => x.k == k && x.e.Date.Year == month.Year && x.e.Date <= to).Sum(x => x.e.Amount),
                });
            }
            var maxThis = rows.Count == 0 ? 0 : rows.Max(r => Math.Max(r.This, r.LastYear));
            foreach (var r in rows) r.Ratio = maxThis == 0 ? 0 : (double)(r.This / maxThis);

            var totals = months.Select(m => new MonthTotal
            {
                Month = m, Total = Sum(null, m), Selected = m == month,
                ByKind = Kinds.ToDictionary(k => k, k => Sum(k, m)),
            }).ToList();
            var max = totals.Count == 0 ? 0 : totals.Max(t => t.Total);
            foreach (var t in totals) t.Ratio = max == 0 ? 0 : (double)(t.Total / max);

            var alerts = rows.Select(Alert).Where(a => a != null).Select(a => a!).ToList();
            var nonzero = totals.Where(t => t.Total > 0).ToList();
            return new Report
            {
                Month = month, Months = months, Rows = rows, Totals = totals, Alerts = alerts,
                YearTotal = all.Where(x => x.e.Date.Year == month.Year && x.e.Date <= to).Sum(x => x.e.Amount),
                PrevYearTotal = all.Where(x => x.e.Date.Year == month.Year - 1 && x.e.Date.Month <= month.Month).Sum(x => x.e.Amount),
                MonthlyAvg = nonzero.Count == 0 ? 0 : Math.Round(nonzero.Average(t => t.Total), 0),
            };
        }

        /// <summary>이 칸에 들어간 내역 (눌렀을 때 보기)</summary>
        public static List<LedgerEntry> EntriesOf(LedgerStore store, string kind, DateTime month, string owner = Owners.All)
        {
            month = new DateTime(month.Year, month.Month, 1);
            return store.Query(month, month.AddMonths(1).AddDays(-1), owner).Where(e => KindOf(e) == kind)
                .OrderByDescending(e => e.Date).ToList();
        }
    }
}
