namespace HomeManager.Transaction.Models
{
    /// <summary>
    /// 내역 목록 왼쪽의 분류 동그라미: 분류 첫 글자 + 분류마다 정해진 색 (PC·맥·폰 공용).
    /// 자주 쓰는 분류는 색을 정해 두고, 나머지는 이름으로 늘 같은 색이 나오게 고름.
    /// </summary>
    public static class CategoryLook
    {
        public record Look(string Text, string Fg, string Bg);

        private static readonly Dictionary<string, (string fg, string bg)> Fixed = new()
        {
            ["식비"] = ("#E8590C", "#FFF0E6"), ["외식/배달"] = ("#E8590C", "#FFF0E6"), ["카페/간식"] = ("#A0612B", "#F7EDE3"),
            ["생활용품"] = ("#2F9E44", "#E9F7EC"), ["주거/관리비"] = ("#5C6BC0", "#ECEEFA"), ["공과금"] = ("#5C6BC0", "#ECEEFA"),
            ["통신비"] = ("#1C7ED6", "#E7F1FC"), ["구독"] = ("#1C7ED6", "#E7F1FC"),
            ["교통"] = ("#0B7285", "#E3F4F6"), ["주유비"] = ("#0B7285", "#E3F4F6"), ["차량정비"] = ("#0B7285", "#E3F4F6"),
            ["주차/통행료"] = ("#0B7285", "#E3F4F6"), ["자동차보험/세금"] = ("#0B7285", "#E3F4F6"),
            ["쇼핑/의류"] = ("#D6336C", "#FCE9F0"), ["미용"] = ("#D6336C", "#FCE9F0"),
            ["의료/건강"] = ("#E03131", "#FDECEC"), ["보험"] = ("#7048E8", "#F1EDFD"), ["교육"] = ("#3B5BDB", "#EDF1FD"),
            ["문화/여가"] = ("#AE3EC9", "#F7EBFA"), ["여행"] = ("#1098AD", "#E4F6F8"), ["경조사/선물"] = ("#C2255C", "#FBE8EF"),
            ["용돈"] = ("#5F3DC4", "#EFEBFB"), ["반려동물"] = ("#A0612B", "#F7EDE3"), ["대출이자"] = ("#495057", "#EEF0F2"),
            ["세금"] = ("#495057", "#EEF0F2"),
            ["급여"] = ("#12A26B", "#E6F6EF"), ["상여"] = ("#12A26B", "#E6F6EF"), ["부수입"] = ("#12A26B", "#E6F6EF"),
            ["이자/배당"] = ("#12A26B", "#E6F6EF"), ["환급"] = ("#12A26B", "#E6F6EF"), ["중고판매"] = ("#12A26B", "#E6F6EF"),
        };

        private static readonly (string fg, string bg)[] Palette =
        {
            ("#3D63DD", "#EDF2FE"), ("#E8590C", "#FFF0E6"), ("#2F9E44", "#E9F7EC"), ("#AE3EC9", "#F7EBFA"),
            ("#0B7285", "#E3F4F6"), ("#D6336C", "#FCE9F0"), ("#5F3DC4", "#EFEBFB"), ("#A0612B", "#F7EDE3"),
        };

        public static Look For(LedgerEntry e)
        {
            if (e.Type == EntryTypes.Transfer) return new("⇄", "#6B7280", "#EEF0F3");
            if (e.Type == EntryTypes.CardPayment) return new("카", "#7C5CD6", "#F1ECFC");
            return For(e.Category, e.Type == EntryTypes.Income);
        }

        public static Look For(string? category, bool income = false)
        {
            var c = (category ?? "").Trim();
            var text = c.Length == 0 ? "·" : c[..1];
            if (Fixed.TryGetValue(c, out var f)) return new(text, f.fg, f.bg);
            if (income) return new(text, "#12A26B", "#E6F6EF");
            int h = 0; foreach (var ch in c) h = unchecked(h * 31 + ch);
            var p = Palette[Math.Abs(h % Palette.Length)];
            return new(text, p.fg, p.bg);
        }
    }
}
