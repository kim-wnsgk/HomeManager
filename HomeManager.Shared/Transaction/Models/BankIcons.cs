namespace HomeManager.Transaction.Models
{
    /// <summary>
    /// 은행·카드사 동그란 아이콘 (실제 로고 대신 대표 색 + 짧은 이름, PC·폰·맥 공용).
    /// 로고 그림은 저작권이 있어 넣지 않음.
    /// </summary>
    public static class BankIcons
    {
        public record Icon(string Text, string Bg, string Fg);

        // 앞에서부터 이름에 들어 있는지 봄 (긴 이름·구체적인 것 먼저)
        private static readonly (string[] Keys, Icon Icon)[] Map =
        {
            (new[] { "카카오페이" },            new("pay", "#FFE300", "#3C1E1E")),
            (new[] { "카카오" },                new("카카오", "#FFE300", "#3C1E1E")),
            (new[] { "토스" },                  new("toss", "#0064FF", "#FFFFFF")),
            (new[] { "케이뱅크", "K뱅크" },     new("K", "#2A2D7C", "#FFFFFF")),
            (new[] { "네이버" },                new("N", "#03C75A", "#FFFFFF")),
            (new[] { "KB", "국민" },            new("KB", "#FFBC00", "#4E4135")),
            (new[] { "신한" },                  new("신한", "#0046FF", "#FFFFFF")),
            (new[] { "우리" },                  new("우리", "#0067AC", "#FFFFFF")),
            (new[] { "하나" },                  new("하나", "#008485", "#FFFFFF")),
            (new[] { "NH", "농협" },            new("NH", "#00A651", "#FFFFFF")),
            (new[] { "IBK", "기업" },           new("IBK", "#0B4EA2", "#FFFFFF")),
            (new[] { "SC", "제일" },            new("SC", "#0473EA", "#FFFFFF")),
            (new[] { "씨티", "citi" },          new("citi", "#056DAE", "#FFFFFF")),
            (new[] { "새마을" },                new("MG", "#1A5DAB", "#FFFFFF")),
            (new[] { "신협" },                  new("신협", "#0072BC", "#FFFFFF")),
            (new[] { "우체국" },                new("우체", "#E4002B", "#FFFFFF")),
            (new[] { "수협" },                  new("수협", "#0071BC", "#FFFFFF")),
            (new[] { "부산", "BNK" },           new("BNK", "#D6001C", "#FFFFFF")),
            (new[] { "경남" },                  new("경남", "#D6001C", "#FFFFFF")),
            (new[] { "대구", "iM" },            new("iM", "#00A7E1", "#FFFFFF")),
            (new[] { "광주" },                  new("광주", "#004E9E", "#FFFFFF")),
            (new[] { "전북" },                  new("전북", "#004E9E", "#FFFFFF")),
            (new[] { "제주" },                  new("제주", "#0067AC", "#FFFFFF")),
            (new[] { "미래에셋" },              new("미래", "#F58220", "#FFFFFF")),
            (new[] { "삼성증권" },              new("삼성", "#1428A0", "#FFFFFF")),
            (new[] { "삼성" },                  new("삼성", "#1428A0", "#FFFFFF")),
            (new[] { "키움" },                  new("키움", "#E4007F", "#FFFFFF")),
            (new[] { "한국투자", "한투" },      new("한투", "#8C6239", "#FFFFFF")),
            (new[] { "현대" },                  new("현대", "#1C1C1C", "#FFFFFF")),
            (new[] { "롯데" },                  new("롯데", "#ED1C24", "#FFFFFF")),
            (new[] { "BC", "비씨" },            new("BC", "#F04E45", "#FFFFFF")),
            (new[] { "페이코" },                new("P", "#FA2828", "#FFFFFF")),
            (new[] { "애플" },                  new("Pay", "#000000", "#FFFFFF")),
            (new[] { "SSG", "신세계" },         new("SSG", "#FF5452", "#FFFFFF")),
            (new[] { "스마일" },                new("S", "#00B2E3", "#FFFFFF")),
            (new[] { "현금", "지갑" },          new("₩", "#1E9E6A", "#FFFFFF")),
        };

        /// <summary>이름(은행·카드사·간편결제)으로 아이콘. 모르는 이름은 첫 글자 + 회색</summary>
        public static Icon For(string? name)
        {
            var n = (name ?? "").Trim();
            if (n == "") return new("₩", "#8A94A6", "#FFFFFF");
            foreach (var (keys, icon) in Map)
                if (keys.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase))) return icon;
            return new(n[..Math.Min(2, n.Length)], "#8A94A6", "#FFFFFF");
        }

        public static Icon ForAccount(AccountInfo a) =>
            string.IsNullOrWhiteSpace(a.Bank) && a.Kind == "현금" ? For("현금") : For(string.IsNullOrWhiteSpace(a.Bank) ? a.Name : a.Bank);
        public static Icon ForCard(CardInfo c) => For(string.IsNullOrWhiteSpace(c.Issuer) ? c.Name : c.Issuer);

        /// <summary>아는 은행·카드사라 아이콘에 이름이 보이는지 (모르면 회색 앞 두 글자)</summary>
        public static bool IsKnown(string? name) => !string.IsNullOrWhiteSpace(name) && For(name).Bg != "#8A94A6";

        /// <summary>
        /// 아이콘 옆에 쓸 계좌 이름: 아이콘에 은행이 보이면 은행은 빼고 이름만 ("우리" 아이콘 + "우월한 월급 통장").
        /// 이름이 없거나 모르는 은행이면 예전처럼 은행까지
        /// </summary>
        public static string ShortName(AccountInfo a) =>
            string.IsNullOrWhiteSpace(a.Name) ? a.Display.Trim()
            : IsKnown(a.Bank) ? a.Name.Trim()
            : string.IsNullOrWhiteSpace(a.Bank) ? a.Name.Trim() : $"{a.Bank} · {a.Name}".Trim();

        /// <summary>아이콘 옆에 쓸 카드 이름: 아이콘에 카드사가 보이면 카드사는 빼고 이름만</summary>
        public static string ShortName(CardInfo c) =>
            string.IsNullOrWhiteSpace(c.Name) || !IsKnown(c.Issuer) ? c.Display : c.Name.Trim();
    }
}
