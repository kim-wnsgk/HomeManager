using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Transaction.Models;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace HomeManager.Transaction.Services
{
    /// <summary>
    /// 주식 시세: 네이버 증권(국내·해외, 한글 종목명) → 실패 시 Yahoo Finance. 환율(원/달러)은 Yahoo.
    /// 보내는 정보는 종목코드뿐입니다.
    /// </summary>
    public static class StockQuoteService
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) HomeManager");
            return h;
        }

        public record SearchItem(string Code, string Name, string ReutersCode, string Nation, string Market)
        {
            public string Display => $"{Name}  ({Code} · {Market})";
        }

        public record Quote(decimal Price, decimal ChangePct, string Currency, string Status, DateTime? Time, string Name);

        /// <summary>종목명/코드로 검색 (국내+해외)</summary>
        public static async Task<List<SearchItem>> SearchAsync(string query)
        {
            var list = new List<SearchItem>();
            if (string.IsNullOrWhiteSpace(query)) return list;
            try
            {
                var url = "https://ac.stock.naver.com/ac?q=" + Uri.EscapeDataString(query.Trim()) + "&target=stock,etf";
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
                if (doc.RootElement.TryGetProperty("items", out var items))
                    foreach (var it in items.EnumerateArray())
                    {
                        string S(string p) => it.TryGetProperty(p, out var v) ? v.GetString() ?? "" : "";
                        list.Add(new SearchItem(S("code"), S("name"), S("reutersCode"), S("nationCode"), S("typeName")));
                    }
            }
            catch (Exception ex) { AppLog.Warn($"주식 검색 실패 ({query}): {ex.Message}"); }
            return list.Take(15).ToList();
        }

        public static async Task<Quote?> GetQuoteAsync(string reutersCode, string nation)
        {
            if (string.IsNullOrWhiteSpace(reutersCode)) return null;
            var q = await NaverAsync(reutersCode, nation);
            if (q != null) return q;
            return await YahooAsync(reutersCode, nation);
        }

        private static decimal Num(string? s) =>
            decimal.TryParse((s ?? "").Replace(",", "").Replace("%", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0;

        private static async Task<Quote?> NaverAsync(string reuters, string nation)
        {
            try
            {
                var url = nation == "KOR"
                    ? $"https://m.stock.naver.com/api/stock/{reuters}/basic"
                    : $"https://api.stock.naver.com/stock/{reuters}/basic";
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
                var r = doc.RootElement;
                string S(string p) => r.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                var price = Num(S("closePrice"));
                if (price <= 0) return null;
                var pct = Num(S("fluctuationsRatio"));
                // 하락이면 부호 붙이기
                if (r.TryGetProperty("compareToPreviousPrice", out var cmp) && cmp.TryGetProperty("name", out var nm)
                    && (nm.GetString() ?? "").Contains("FALL", StringComparison.OrdinalIgnoreCase) && pct > 0) pct = -pct;
                var cur = nation == "KOR" ? "KRW" : "USD";
                if (r.TryGetProperty("currencyType", out var ct) && ct.TryGetProperty("code", out var cc)) cur = cc.GetString() ?? cur;
                DateTime? time = DateTime.TryParse(S("localTradedAt"), out var t) ? t : null;
                var status = S("marketStatus") switch { "OPEN" => "장중", "CLOSE" => "장마감", "" => "", var x => x };
                return new Quote(price, pct, cur, status, time, S("stockName"));
            }
            catch (Exception ex) { AppLog.Warn($"네이버 시세 실패 ({reuters}): {ex.Message}"); return null; }
        }

        private static async Task<Quote?> YahooAsync(string reuters, string nation)
        {
            var symbols = nation == "KOR" ? new[] { reuters + ".KS", reuters + ".KQ" } : new[] { reuters.Split('.')[0] };
            foreach (var sym in symbols)
            {
                try
                {
                    var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(sym)}?range=1d&interval=1d";
                    using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
                    var meta = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta");
                    var price = meta.GetProperty("regularMarketPrice").GetDecimal();
                    var prev = meta.TryGetProperty("chartPreviousClose", out var pc) ? pc.GetDecimal() : 0;
                    var pct = prev > 0 ? Math.Round((price - prev) / prev * 100, 2) : 0;
                    var cur = meta.TryGetProperty("currency", out var c) ? c.GetString() ?? "" : "";
                    var name = meta.TryGetProperty("shortName", out var n) ? n.GetString() ?? "" : "";
                    DateTime? time = meta.TryGetProperty("regularMarketTime", out var rt)
                        ? DateTimeOffset.FromUnixTimeSeconds(rt.GetInt64()).LocalDateTime : null;
                    if (price > 0) return new Quote(price, pct, cur, "", time, name);
                }
                catch { /* 다음 후보 */ }
            }
            AppLog.Warn($"시세를 가져오지 못함: {reuters}");
            return null;
        }

        /// <summary>원/달러 환율</summary>
        public static async Task<decimal?> UsdKrwAsync()
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync("https://query1.finance.yahoo.com/v8/finance/chart/KRW=X?range=1d&interval=1d"));
                var v = doc.RootElement.GetProperty("chart").GetProperty("result")[0].GetProperty("meta").GetProperty("regularMarketPrice").GetDecimal();
                return v > 0 ? v : null;
            }
            catch (Exception ex) { AppLog.Warn($"환율 조회 실패: {ex.Message}"); return null; }
        }

        /// <summary>보유 종목 시세 전부 새로 받기 (값만 갱신, 저장은 하지 않음)</summary>
        public static async Task<int> RefreshAsync(LedgerData data)
        {
            var stocks = data.Stocks.ToList();
            if (stocks.Count == 0) return 0;
            if (stocks.Any(s => s.Currency != "KRW"))
                if (await UsdKrwAsync() is decimal fx) data.UsdKrw = fx;
            int ok = 0;
            var tasks = stocks.Select(async s =>
            {
                var q = await GetQuoteAsync(s.ReutersCode, s.Nation);
                if (q == null) return;
                s.LastPrice = q.Price; s.ChangePct = q.ChangePct; s.PriceTime = q.Time ?? DateTime.Now; s.MarketStatus = q.Status;
                if (!string.IsNullOrEmpty(q.Currency)) s.Currency = q.Currency;
                Interlocked.Increment(ref ok);
            });
            await Task.WhenAll(tasks);
            return ok;
        }

        public static decimal ToKrw(StockHolding s, decimal amount, decimal usdKrw) =>
            s.Currency == "KRW" ? amount : s.Currency == "USD" && usdKrw > 0 ? amount * usdKrw : amount;

        public static decimal ValueKrw(StockHolding s, decimal usdKrw) => ToKrw(s, s.Quantity * s.LastPrice, usdKrw);
        public static decimal CostKrw(StockHolding s, decimal usdKrw) => ToKrw(s, s.Quantity * s.AvgPrice, usdKrw);
    }
}
