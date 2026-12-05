namespace HomeManager.Shopping.ViewModels
{
    // ── 저장 형식 (예전 shopping.json 그대로 읽힘) ──
    public class ShoppingData
    {
        public List<ShopItem> Items { get; set; } = new();
        public List<ShopHistory> History { get; set; } = new();   // 자주 사는 물건
    }

    public class ShopItem
    {
        public string   Id        { get; set; } = "";
        public string   Name      { get; set; } = "";
        public string   Qty       { get; set; } = "";       // "2", "1팩" 등 자유 입력
        public string   Category  { get; set; } = "식품";
        public decimal  Price     { get; set; }              // 예상 금액 (합계)
        public string   Memo      { get; set; } = "";
        public string   AddedBy   { get; set; } = "공동";
        public bool     Urgent    { get; set; }
        public bool     IsDone    { get; set; }
        public DateTime? DoneAt   { get; set; }
        public DateTime AddedDate { get; set; } = DateTime.Now;
        public string   LedgerEntryId { get; set; } = "";   // 가계부에 기록했으면 그 내역
        public string   Link      { get; set; } = "";      // 살 물건 링크 (쇼핑몰 상품 주소)
    }

    public class ShopHistory
    {
        public string  Name     { get; set; } = "";
        public string  Category { get; set; } = "식품";
        public decimal Price    { get; set; }
        public int     Count    { get; set; }
        public DateTime Last    { get; set; }
    }
    /// <summary>
    /// 살 물건 링크 — 붙여넣은 공유 글에서 주소 꺼내기, 쇼핑몰 이름, 검색 주소 (PC·폰·맥 공통)
    /// </summary>
    public static class ShopLinks
    {
        private static readonly System.Text.RegularExpressions.Regex UrlRx =
            new(@"(https?://[^\s<>""']+|(?:www\.)[^\s<>""']+|(?:[a-z0-9-]+\.)+(?:com|co\.kr|kr|net|me|io|shop|link|page\.link)/[^\s<>""']*)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>글 안에 링크가 있는지</summary>
        public static bool HasUrl(string? text) => !string.IsNullOrWhiteSpace(text) && UrlRx.IsMatch(text);

        /// <summary>
        /// 링크가 든 글을 붙여넣었는지 (한 번에 여러 글자가 들어옴).
        /// 한 글자씩 치는 중에는 "https://w"에서 잘리지 않게 붙여넣을 때만 나눔
        /// </summary>
        public static bool Pasted(string? before, string? after) =>
            (after?.Length ?? 0) - (before?.Length ?? 0) >= 6 && HasUrl(after);

        /// <summary>
        /// 붙여넣은 글("[쿠팡] 상품 이름 https://…")을 링크와 나머지 글로 나눔.
        /// 링크가 없으면 (글 그대로, "")
        /// </summary>
        public static (string Text, string Url) Split(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return ("", "");
            var m = UrlRx.Match(text);
            if (!m.Success) return (text.Trim(), "");
            var url = Normalize(m.Value);
            var rest = (text[..m.Index] + " " + text[(m.Index + m.Length)..]).Trim();
            // 공유 글에 흔한 꾸밈 지우기: [쿠팡], 【11번가】, "지금 확인해보세요" 등
            rest = System.Text.RegularExpressions.Regex.Replace(rest, @"^\s*[\[【(][^\]】)]{1,15}[\]】)]\s*", "");
            rest = System.Text.RegularExpressions.Regex.Replace(rest, @"(지금\s*)?(확인|구경)해\s*보세요!?|공유합니다|링크\s*:?$", "").Trim(' ', '-', ':', '|', '\n', '\r', '\t');
            if (rest.Length > 60) rest = rest[..60].TrimEnd() + "…";
            return (rest, url);
        }

        /// <summary>주소 앞에 https:// 붙이고 끝의 문장부호 정리 (주소가 아니면 "")</summary>
        public static string Normalize(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "";
            var u = url.Trim().TrimEnd('.', ',', ')', ']', '】', '!', '?');
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u;
            return Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Contains('.') ? uri.ToString() : "";
        }

        private static readonly (string Key, string Name)[] Shops =
        {
            ("coupang", "쿠팡"), ("naver", "네이버"), ("11st", "11번가"), ("gmarket", "G마켓"), ("auction", "옥션"), ("ssg", "SSG"),
            ("emart", "이마트"), ("lotteon", "롯데ON"), ("kurly", "컬리"), ("musinsa", "무신사"), ("29cm", "29CM"), ("ohou", "오늘의집"),
            ("oliveyoung", "올리브영"), ("daiso", "다이소"), ("ikea", "이케아"), ("tmon", "티몬"), ("wemakeprice", "위메프"),
            ("aliexpress", "알리"), ("temu", "테무"), ("amazon", "아마존"), ("kakao", "카카오"), ("homeplus", "홈플러스"),
            ("costco", "코스트코"), ("zigzag", "지그재그"), ("ably", "에이블리"), ("hmall", "현대H몰"), ("gsshop", "GS샵"),
        };

        /// <summary>링크의 쇼핑몰 이름 (모르면 주소의 이름, 없으면 "")</summary>
        public static string ShopName(string? url)
        {
            var u = Normalize(url);
            if (u == "" || !Uri.TryCreate(u, UriKind.Absolute, out var uri)) return "";
            var host = uri.Host.ToLowerInvariant();
            foreach (var (k, n) in Shops) if (host.Contains(k)) return n;
            var parts = host.Split('.').Where(p => p is not ("www" or "m" or "com" or "co" or "kr" or "net" or "shop" or "store")).ToList();
            return parts.Count > 0 ? parts[^1] : host;
        }

        /// <summary>링크가 없을 때 쇼핑 검색 (네이버 쇼핑)</summary>
        public static string SearchUrl(string name) => "https://search.shopping.naver.com/search/all?query=" + Uri.EscapeDataString(name.Trim());
    }
}
