namespace HomeManager.Shopping.ViewModels
{
    // ── 저장 형식 (예전 shopping.json 그대로 읽힘) ──
    public class ShoppingData
    {
        public List<ShopItem> Items { get; set; } = new();
        public List<ShopHistory> History { get; set; } = new();   // 자주 사는 물건
        public List<string> Categories { get; set; } = new();     // 분류 목록 (비었으면 기본 목록)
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
    /// 쇼핑 분류 목록 — 추가·이름 바꾸기·지우기·순서 (PC·폰·맥 공통).
    /// 한 번도 안 바꿨으면 기본 목록을 씀 (저장 안 함)
    /// </summary>
    public static class ShopCategories
    {
        public static readonly string[] Defaults = { "식품", "간식/음료", "생활용품", "주방", "욕실/세제", "의류", "아이/육아", "반려동물", "약/건강", "기타" };
        public const string Etc = "기타";

        /// <summary>쓸 분류 목록 (저장된 순서) + 물건에 쓰였는데 목록에 없는 분류(다른 기기에서 온 것 등)</summary>
        public static List<string> Of(ShoppingData d)
        {
            var list = (d.Categories is { Count: > 0 } c ? c : Defaults.ToList()).ToList();
            foreach (var x in d.Items.Select(i => i.Category).Where(x => !string.IsNullOrWhiteSpace(x) && !list.Contains(x)).Distinct()) list.Add(x);
            return list;
        }

        /// <summary>목록 정렬 순서 (없으면 맨 뒤)</summary>
        public static int Order(ShoppingData d, string c) => Of(d).IndexOf(c) is var i && i < 0 ? 99 : i;

        /// <summary>새 기본 분류 (입력칸 처음 값)</summary>
        public static string First(ShoppingData d) => Of(d).FirstOrDefault() ?? Etc;

        /// <summary>그 분류의 살 것 개수 (산 것 포함)</summary>
        public static int CountOf(ShoppingData d, string c) => d.Items.Count(i => i.Category == c);

        private static List<string> Editable(ShoppingData d)
        {
            d.Categories = Of(d);   // 처음 고칠 때 기본 목록을 저장 목록으로
            return d.Categories;
        }

        private static string Clean(string? s) => (s ?? "").Trim();

        /// <summary>추가 (문제 있으면 이유를 돌려줌)</summary>
        public static string? Add(ShoppingData d, string? name)
        {
            var n = Clean(name);
            if (n == "") return "분류 이름을 적어주세요";
            if (n.Length > 12) return "분류 이름은 12자까지예요";
            var list = Editable(d);
            if (list.Contains(n)) return $"'{n}'은 이미 있어요";
            var etc = list.IndexOf(Etc);
            if (etc >= 0) list.Insert(etc, n); else list.Add(n);   // '기타'는 맨 뒤에 두기
            return null;
        }

        /// <summary>이름 바꾸기 — 그 분류의 물건·자주 사는 물건도 같이. 이미 있는 이름이면 합침</summary>
        public static string? Rename(ShoppingData d, string old, string? name)
        {
            var n = Clean(name);
            if (n == "") return "분류 이름을 적어주세요";
            if (n.Length > 12) return "분류 이름은 12자까지예요";
            if (n == old) return null;
            var list = Editable(d);
            var i = list.IndexOf(old);
            if (list.Contains(n)) list.Remove(old);   // 합치기
            else if (i >= 0) list[i] = n; else list.Add(n);
            foreach (var it in d.Items.Where(x => x.Category == old)) it.Category = n;
            foreach (var h in d.History.Where(x => x.Category == old)) h.Category = n;
            return null;
        }

        /// <summary>지우기 — 그 분류의 물건은 '기타'로 (기타를 지우면 첫 분류로). 마지막 하나는 못 지움</summary>
        public static string? Delete(ShoppingData d, string name)
        {
            var list = Editable(d);
            if (list.Count <= 1) return "분류가 하나는 있어야 해요";
            list.Remove(name);
            var to = list.Contains(Etc) ? Etc : list[0];
            foreach (var it in d.Items.Where(x => x.Category == name)) it.Category = to;
            foreach (var h in d.History.Where(x => x.Category == name)) h.Category = to;
            return null;
        }

        /// <summary>물건이 옮겨갈 분류 (지울 때 안내용)</summary>
        public static string MoveTarget(ShoppingData d, string deleting) =>
            Of(d).Where(c => c != deleting).Contains(Etc) ? Etc : Of(d).FirstOrDefault(c => c != deleting) ?? Etc;

        /// <summary>순서 옮기기 (delta -1 위로, +1 아래로)</summary>
        public static bool Move(ShoppingData d, string name, int delta)
        {
            var list = Editable(d);
            var i = list.IndexOf(name);
            var j = i + delta;
            if (i < 0 || j < 0 || j >= list.Count) return false;
            (list[i], list[j]) = (list[j], list[i]);
            return true;
        }

        /// <summary>기본 목록으로 되돌리기 (쓰던 분류는 뒤에 남음)</summary>
        public static void Reset(ShoppingData d) => d.Categories = new();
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
