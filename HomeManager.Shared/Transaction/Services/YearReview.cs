using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>
    /// 올해 우리집 결산 (PC·폰·맥 공통) — 한 해 수입·지출·저축률, 달별 지출, 많이 쓴 분류·가게, 자주 간 곳,
    /// 무지출 날, 가장 큰 지출, 사람별·카드별, 순자산 변화, 일정 수, 한 줄 요약.
    /// 올해(아직 안 끝난 해)는 오늘까지로 계산하고 작년도 같은 날까지로 맞춰 비교
    /// </summary>
    public static class YearReview
    {
        public sealed class Item
        {
            public string Name { get; init; } = "";
            public string Label => Name;
            public decimal Amount { get; init; }
            public int Count { get; init; }
            public decimal Prev { get; init; }
            public double Ratio { get; set; }
            public string Color { get; set; } = "#4F6FA0";
            public string AmountText => $"{Amount:N0}원";
            /// <summary>작년(같은 기간)보다 얼마나</summary>
            public string ChangeText => Prev <= 0 ? (Amount > 0 ? "새로 생김" : "")
                : Math.Abs((Amount - Prev) / Prev) < 0.01m ? "작년과 비슷"
                : $"작년보다 {(Amount >= Prev ? "▲" : "▼")} {Math.Abs((Amount - Prev) / Prev):P0}";
            public string CountText => $"{Count}번";
            public string Sub => Count > 0 ? $"{Count}번 · {ChangeText}".TrimEnd(' ', '·') : ChangeText;
        }

        public sealed class MonthItem
        {
            public DateTime Month { get; init; }
            public decimal Expense { get; init; }
            public decimal Income { get; init; }
            public double Ratio { get; set; }
            public bool Max { get; set; }
            public bool Future { get; init; }
            public string Label => Month.ToString("M월");
            public string Short => Expense == 0 ? "" : Expense >= 10000 ? $"{Expense / 10000m:0}만" : $"{Expense:N0}";
            public string Tip => $"{Month:yyyy년 M월}\n지출 {Expense:N0}원\n수입 {Income:N0}원";
        }

        public sealed class Result
        {
            public int Year { get; init; }
            public DateTime From { get; init; }
            public DateTime To { get; init; }
            public bool Partial { get; init; }
            public decimal Income { get; init; }
            public decimal Expense { get; init; }
            public decimal PrevIncome { get; init; }
            public decimal PrevExpense { get; init; }
            public decimal Net => Income - Expense;
            public string SavingRateText => Income > 0 ? $"{Net / Income:P0}" : "-";
            public List<MonthItem> Months { get; init; } = new();
            public List<Item> Categories { get; init; } = new();
            public List<Item> Places { get; init; } = new();
            public List<Item> Frequent { get; init; } = new();
            public List<Item> People { get; init; } = new();
            public List<Item> Cards { get; init; } = new();
            public int NoSpendDays { get; init; }
            public int Days { get; init; }
            public int EntryCount { get; init; }
            public LedgerEntry? Biggest { get; init; }
            public decimal? NetWorthStart { get; init; }
            public decimal? NetWorthEnd { get; init; }
            public int Schedules { get; init; }
            public int Trips { get; init; }
            public List<string> Highlights { get; init; } = new();

            public string Title => Partial ? $"{Year}년 우리집 결산 (1월 1일 ~ {To:M월 d일})" : $"{Year}년 우리집 결산";
            public string ExpenseCompare => Compare(Expense, PrevExpense, "지출");
            public string IncomeCompare => Compare(Income, PrevIncome, "수입");
            public string NoSpendText => $"{NoSpendDays}일 / {Days}일";
            public string DailyText => Days > 0 ? $"하루 평균 {Expense / Days:N0}원" : "";
            public string NetWorthText => NetWorthStart is { } s && NetWorthEnd is { } e
                ? $"{s:N0}원 → {e:N0}원 ({(e >= s ? "+" : "-")}{Math.Abs(e - s):N0}원)" : "-";
            public string BiggestText => Biggest == null ? "-" : $"{Biggest.Amount:N0}원 · {Biggest.Description} ({Biggest.Date:M.d})";
            public bool Empty => EntryCount == 0;
            private string Compare(decimal now, decimal prev, string what) => prev <= 0 ? $"작년 {what} 기록 없음"
                : Math.Abs((now - prev) / prev) < 0.005m ? $"작년{(Partial ? " 같은 기간" : "")}과 비슷해요"
                : $"작년{(Partial ? " 같은 기간" : "")}보다 {(now >= prev ? "+" : "-")}{Math.Abs(now - prev):N0}원 ({(now >= prev ? "▲" : "▼")} {Math.Abs((now - prev) / prev):P0})";
        }

        /// <summary>내용을 가게 이름처럼 묶기 (앞뒤 공백·괄호 뒤 설명 정리)</summary>
        public static string PlaceOf(LedgerEntry e)
        {
            var s = (e.Description ?? "").Trim();
            var i = s.IndexOfAny(new[] { '(', '[', '/' });
            if (i > 0) s = s[..i].Trim();
            return s;
        }

        private static readonly string[] Palette = { "#E2554F", "#F0A500", "#3D63DD", "#12A26B", "#8E7CC3", "#2D9CDB", "#DB5C8A", "#8A94A6" };

        public static Result Compute(LedgerStore store, int year, string owner = Owners.All, DateTime? today = null)
        {
            var now = (today ?? DateTime.Today).Date;
            var from = new DateTime(year, 1, 1);
            var partial = year >= now.Year;
            var to = partial ? (now.Year == year ? now : from.AddDays(-1)) : new DateTime(year, 12, 31);
            // 작년 같은 기간 (2월 29일 처리)
            var pFrom = from.AddYears(-1);
            var pTo = partial ? (to < from ? pFrom.AddDays(-1) : to.AddYears(-1)) : new DateTime(year - 1, 12, 31);

            var cur = store.Query(from, to, owner).ToList();
            var prev = store.Query(pFrom, pTo, owner).ToList();
            var exp = cur.Where(e => e.Type == EntryTypes.Expense).ToList();
            var pexp = prev.Where(e => e.Type == EntryTypes.Expense).ToList();
            var income = cur.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount);
            var expense = exp.Sum(e => e.Amount);

            // 달별
            var months = Enumerable.Range(1, 12).Select(m => new DateTime(year, m, 1)).Select(m => new MonthItem
            {
                Month = m, Future = m > to,
                Expense = exp.Where(e => e.Date.Month == m.Month).Sum(e => e.Amount),
                Income = cur.Where(e => e.Type == EntryTypes.Income && e.Date.Month == m.Month).Sum(e => e.Amount),
            }).ToList();
            var mmax = months.Count == 0 ? 0 : months.Max(m => m.Expense);
            foreach (var m in months) { m.Ratio = mmax == 0 ? 0 : (double)(m.Expense / mmax); m.Max = mmax > 0 && m.Expense == mmax; }

            List<Item> Top(IEnumerable<IGrouping<string, LedgerEntry>> groups, Func<string, decimal> prevOf, int n, bool byCount = false)
            {
                var list = groups.Where(g => g.Key != "")
                    .Select(g => new Item { Name = g.Key, Amount = g.Sum(e => e.Amount), Count = g.Count(), Prev = prevOf(g.Key) })
                    .OrderByDescending(i => byCount ? i.Count : 0).ThenByDescending(i => i.Amount).Take(n).ToList();
                var max = list.Count == 0 ? 0 : byCount ? list.Max(i => (decimal)i.Count) : list.Max(i => i.Amount);
                for (int k = 0; k < list.Count; k++)
                {
                    list[k].Ratio = max == 0 ? 0 : (double)((byCount ? list[k].Count : list[k].Amount) / max);
                    list[k].Color = Palette[k % Palette.Length];
                }
                return list;
            }
            var pCat = pexp.GroupBy(e => e.Category).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
            var pPlace = pexp.GroupBy(PlaceOf).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
            var categories = Top(exp.GroupBy(e => e.Category), k => pCat.GetValueOrDefault(k), 8);
            var places = Top(exp.GroupBy(PlaceOf), k => pPlace.GetValueOrDefault(k), 5);
            var frequent = Top(exp.GroupBy(PlaceOf), k => pPlace.GetValueOrDefault(k), 5, byCount: true);
            var people = Top(exp.GroupBy(e => e.Owner), k => pexp.Where(e => e.Owner == k).Sum(e => e.Amount), 3);
            foreach (var p in people) p.Color = p.Name switch { Owners.Husband => "#3D63DD", Owners.Wife => "#DB5C8A", _ => "#8B6BD9" };
            var cards = Top(exp.Where(e => !string.IsNullOrEmpty(e.CardId)).GroupBy(e => store.CardName(e.CardId) is { Length: > 0 } n ? n : "(삭제된 카드)"),
                k => 0, 5);

            // 무지출 날
            var days = Math.Max(0, (to - from).Days + 1);
            var spentDays = exp.Select(e => e.Date.Date).Distinct().Count();
            var noSpend = Math.Max(0, days - spentDays);

            // 순자산: 연초에 이미 있던 통장·대출만 비교 (올해 새로 등록한 통장 잔액이 '늘었다'로 잡히지 않게, 주식은 과거 시세를 몰라서 뺌)
            decimal? nwStart = null, nwEnd = null;
            try
            {
                var start = from.AddDays(-1);
                var accs = store.Data.Accounts.Where(a => !a.IsClosed && !a.ExcludeFromTotal && LedgerStore.OwnerMatch(a.Owner, owner) && a.OpeningDate.Date <= start).ToList();
                if (accs.Count > 0)
                {
                    decimal Worth(DateTime d) => accs.Sum(a => LedgerStore.IsLoan(a) ? -store.LoanRemaining(a, d) : store.AccountBalance(a, d));
                    nwStart = Worth(start); nwEnd = Worth(to);
                }
            }
            catch { }

            // 일정 (같은 저장 폴더의 schedule.json)
            int schedules = 0, trips = 0;
            try
            {
                var sd = new HomeManager.Core.Services.LifeStore<HomeManager.Schedule.ViewModels.ScheduleData>("schedule.json").Data;
                var occ = HomeManager.Schedule.ViewModels.ScheduleLogic.Expand(sd.Items, from, to)
                    .Where(o => o.Item.Repeat is "없음" or "매년").ToList();
                schedules = occ.Count;
                trips = occ.Count(o => o.Item.Category == "여행");
            }
            catch { }

            var r = new Result
            {
                Year = year, From = from, To = to, Partial = partial && now.Year == year,
                Income = income, Expense = expense,
                PrevIncome = prev.Where(e => e.Type == EntryTypes.Income).Sum(e => e.Amount), PrevExpense = pexp.Sum(e => e.Amount),
                Months = months, Categories = categories, Places = places, Frequent = frequent, People = people, Cards = cards,
                NoSpendDays = noSpend, Days = days, EntryCount = cur.Count,
                Biggest = exp.OrderByDescending(e => e.Amount).FirstOrDefault(),
                NetWorthStart = nwStart, NetWorthEnd = nwEnd, Schedules = schedules, Trips = trips,
            };
            r.Highlights.AddRange(Highlights(r));
            return r;
        }

        /// <summary>한 줄 요약들</summary>
        private static IEnumerable<string> Highlights(Result r)
        {
            if (r.Empty) { yield return $"{r.Year}년 가계부 기록이 없어요."; yield break; }
            yield return $"{(r.Partial ? "지금까지" : "한 해 동안")} {r.EntryCount:N0}건을 기록했고, 지출은 {r.Expense:N0}원이에요 ({r.DailyText}).";
            if (r.PrevExpense > 0)
            {
                var p = (r.Expense - r.PrevExpense) / r.PrevExpense;
                yield return Math.Abs(p) < 0.01m ? "작년과 거의 똑같이 썼어요."
                    : p < 0 ? $"작년{(r.Partial ? " 같은 기간" : "")}보다 {r.PrevExpense - r.Expense:N0}원({-p:P0}) 덜 썼어요. 👏"
                    : $"작년{(r.Partial ? " 같은 기간" : "")}보다 {r.Expense - r.PrevExpense:N0}원({p:P0}) 더 썼어요.";
            }
            if (r.Income > 0) yield return $"수입의 {r.SavingRateText}를 남겼어요 (남은 돈 {r.Net:N0}원).";
            var max = r.Months.FirstOrDefault(m => m.Max);
            if (max != null) yield return $"가장 많이 쓴 달은 {max.Month:M월}({max.Expense:N0}원)이에요.";
            if (r.Categories.Count > 0)
            {
                var c = r.Categories[0];
                yield return $"가장 많이 쓴 분류는 {c.Name} {c.Amount:N0}원 (전체의 {(r.Expense == 0 ? 0 : c.Amount / r.Expense):P0}).";
                var up = r.Categories.Where(x => x.Prev > 0 && x.Amount - x.Prev >= 100000).OrderByDescending(x => x.Amount - x.Prev).FirstOrDefault();
                if (up != null) yield return $"작년보다 가장 많이 는 건 {up.Name} (+{up.Amount - up.Prev:N0}원).";
            }
            if (r.Frequent.Count > 0) yield return $"가장 자주 간 곳은 {r.Frequent[0].Name} — {r.Frequent[0].Count}번, {r.Frequent[0].Amount:N0}원.";
            yield return $"돈을 한 푼도 안 쓴 날이 {r.NoSpendDays}일 있었어요.";
            if (r.Biggest != null) yield return $"가장 큰 지출은 {r.Biggest.Date:M월 d일} {r.Biggest.Description} {r.Biggest.Amount:N0}원.";
            if (r.NetWorthStart is { } s && r.NetWorthEnd is { } e && e != s)
                yield return e > s ? $"연초부터 있던 통장·대출 기준 순자산이 {e - s:N0}원 늘었어요. 🎉" : $"연초부터 있던 통장·대출 기준 순자산이 {s - e:N0}원 줄었어요.";
            if (r.Schedules > 0) yield return $"함께한 일정 {r.Schedules}개" + (r.Trips > 0 ? $", 여행 {r.Trips}번" : "") + ".";
        }
    }
}
