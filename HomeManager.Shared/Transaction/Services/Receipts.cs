using System.Globalization;
using System.Text.RegularExpressions;
using HomeManager.Transaction.Models;

namespace HomeManager.Transaction.Services
{
    /// <summary>글자 인식(OCR)이 돌려준 글자 상자 하나 (화면 좌표, 단위는 상관없음)</summary>
    public record OcrBox(string Text, double X, double Y, double W, double H);

    /// <summary>
    /// 영수증 사진 → 내역 추가 (PC·폰·맥 공통).
    /// 각 기기의 글자 인식(윈도우 OCR · 안드로이드 ML Kit · 맥 Vision)이 글자 상자를 주면,
    /// 같은 높이의 상자를 한 줄로 묶고(왼쪽 '합계' 글자와 오른쪽 금액이 따로 읽혀도 한 줄이 되게)
    /// 금액·날짜·가게 이름·카드·분류를 찾아 내역 칸을 미리 채움. 저장은 사용자가 확인한 뒤에만
    /// </summary>
    public static class ReceiptText
    {
        /// <summary>글자 상자들을 위에서 아래로 줄 단위로 묶어 한 덩어리 글로 (같은 줄은 왼쪽→오른쪽)</summary>
        public static string Rows(IEnumerable<OcrBox> boxes)
        {
            var list = boxes.Where(b => !string.IsNullOrWhiteSpace(b.Text)).OrderBy(b => b.Y + b.H / 2).ToList();
            if (list.Count == 0) return "";
            var medianH = list.Select(b => b.H).OrderBy(h => h).ElementAt(list.Count / 2);
            var rows = new List<List<OcrBox>>();
            foreach (var b in list)
            {
                var cy = b.Y + b.H / 2;
                var row = rows.LastOrDefault();
                if (row != null && Math.Abs(row.Average(x => x.Y + x.H / 2) - cy) < medianH * 0.55) row.Add(b);
                else rows.Add(new List<OcrBox> { b });
            }
            // 가까운 낱말은 한 칸, 멀리 떨어진 칸(왼쪽 이름 ↔ 오른쪽 금액)은 두 칸 띄움
            return string.Join("\n", rows.Select(r =>
            {
                var sorted = r.OrderBy(x => x.X).ToList();
                var sb = new System.Text.StringBuilder(sorted[0].Text.Trim());
                for (int i = 1; i < sorted.Count; i++)
                {
                    var gap = sorted[i].X - (sorted[i - 1].X + sorted[i - 1].W);
                    sb.Append(gap > medianH * 1.2 ? "  " : " ").Append(sorted[i].Text.Trim());
                }
                return sb.ToString();
            }));
        }
    }

    /// <summary>
    /// 기기별 글자 인식 연결점: 각 앱이 시작할 때 사진 파일 경로 → 글자 상자 목록 함수를 넣어 둠
    /// (PC: Windows.Media.Ocr · 폰: ML Kit · 맥: Vision). 없으면 영수증 버튼을 숨김
    /// </summary>
    public static class ReceiptReader
    {
        public static Func<string, Task<IReadOnlyList<OcrBox>>>? Ocr { get; set; }
        public static bool Available => Ocr != null;

        /// <summary>사진 → 글자 인식 → 내역 칸 채우기. 글자를 못 읽으면 Found=false</summary>
        public static async Task<ReceiptResult> ReadAsync(string imagePath, LedgerData d, string defaultOwner)
        {
            if (Ocr == null) throw new InvalidOperationException("이 기기에서는 글자 인식을 쓸 수 없어요");
            var boxes = await Ocr(imagePath);
            var text = ReceiptText.Rows(boxes);
            var r = ReceiptParser.Parse(text, d, defaultOwner);
            r.RawText = text;
            return r;
        }

        /// <summary>내역 추가 창 위에 보여 줄 안내</summary>
        public static string Notice(ReceiptResult r, LedgerData d) => r.Found
            ? $"영수증에서 읽었어요: {r.Summary(d)}" + "\n" + "틀린 곳이 있으면 고친 뒤 저장해 주세요."
            : "영수증에서 금액을 찾지 못했어요. 사진이 흐리거나 기울었을 수 있어요 — 직접 채워 주세요.";
    }

    /// <summary>영수증에서 찾은 것 (못 찾은 건 null/빈 글자)</summary>
    public class ReceiptResult
    {
        public decimal? Amount { get; set; }
        public DateTime? Date { get; set; }
        public string Merchant { get; set; } = "";
        public string Category { get; set; } = "";
        public string Method { get; set; } = "";
        public string CardId { get; set; } = "";
        /// <summary>카드를 확실히 찾았는지 (카드번호 끝 4자리가 맞음) — 아니면 '추정'</summary>
        public bool CardSure { get; set; }
        public string CardHint { get; set; } = "";   // 영수증에 적힌 카드 이름 (예: 토스페이, 삼성카드)
        public int Installment { get; set; }
        public string Owner { get; set; } = "";
        public string Memo { get; set; } = "";
        public string RawText { get; set; } = "";

        public bool Found => Amount != null;

        /// <summary>찾은 것 요약 ("32,000원 · 2026.11.22 · ○○식당 · 아내 체크카드 (추정)")</summary>
        public string Summary(LedgerData d)
        {
            var card = d.Cards.FirstOrDefault(c => c.Id == CardId);
            var parts = new List<string>
            {
                Amount is { } a ? $"{a:N0}원" : "금액 못 찾음",
                Date is { } dt ? $"{dt:yyyy.MM.dd}" : "날짜 못 찾음(오늘로)",
            };
            if (Merchant != "") parts.Add(Merchant);
            if (card != null) parts.Add($"{card.Owner} {BankIcons.ShortName(card)}{(CardSure ? "" : " (추정)")}");
            else if (Method != "") parts.Add(Method);
            if (Category != "") parts.Add(Category);
            return string.Join(" · ", parts);
        }

        /// <summary>내역 추가 창에 넣을 새 내역 (저장 안 됨)</summary>
        public LedgerEntry ToEntry(string fallbackOwner)
        {
            return new LedgerEntry
            {
                Type = EntryTypes.Expense,
                Date = Date ?? DateTime.Today,
                Owner = Owner != "" ? Owner : fallbackOwner,
                Amount = Amount ?? 0,
                Description = Merchant,
                Category = Category,
                Method = Method == "" ? PayMethods.Credit : Method,
                CardId = CardId,
                Installment = Installment,
                Memo = Memo,
            };
        }
    }

    public static class ReceiptParser
    {
        private static readonly Regex Money = new(@"(?<![\d.,])(\d{1,3}(?:,\d{3})+|\d{4,8})(?![\d,])", RegexOptions.Compiled);

        /// <summary>금액 줄을 가리키는 말 (앞쪽일수록 믿을 만함). 띄어쓰기 없앤 글자로 비교</summary>
        private static readonly string[] TotalWords =
        {
            "받은금액", "결제금액", "승인금액", "사용금액", "카드결제금액", "청구금액", "총결제", "합계금액", "총합계", "합계", "총액", "총금액", "판매금액", "주유금액", "금액합계",
        };
        private static readonly string[] NotTotalWords = { "부가세", "부가", "공급가", "과세", "면세", "할인", "포인트", "거스름", "잔액", "단가", "봉사료" };

        /// <summary>카드사·간편결제 이름 → 카드 찾을 때 쓸 낱말</summary>
        private static readonly (string Word, string[] Match)[] Issuers =
        {
            ("토스페이", new[] { "토스" }), ("토스", new[] { "토스" }),
            ("카카오페이", new[] { "카카오" }), ("카카오", new[] { "카카오" }),
            ("네이버페이", new[] { "네이버", "npay" }), ("npay", new[] { "네이버", "npay" }),
            ("페이코", new[] { "페이코", "payco" }), ("삼성페이", new[] { "삼성" }),
            ("삼성", new[] { "삼성" }), ("현대", new[] { "현대" }), ("롯데", new[] { "롯데" }), ("신한", new[] { "신한" }),
            ("국민", new[] { "국민", "kb" }), ("kb", new[] { "국민", "kb" }), ("하나", new[] { "하나" }), ("외환", new[] { "하나" }),
            ("우리", new[] { "우리" }), ("농협", new[] { "농협", "nh" }), ("nh", new[] { "농협", "nh" }),
            ("비씨", new[] { "비씨", "bc" }), ("bc", new[] { "비씨", "bc" }), ("씨티", new[] { "씨티" }),
            ("케이뱅크", new[] { "케이뱅크" }), ("수협", new[] { "수협" }), ("광주", new[] { "광주" }), ("전북", new[] { "전북" }),
        };
        private static readonly string[] EasyPays = { "토스페이", "카카오페이", "네이버페이", "npay", "페이코", "payco", "삼성페이", "애플페이", "제로페이" };

        /// <summary>분류 추측 (가게 이름·영수증 글에 이 낱말이 있으면)</summary>
        private static readonly (string Category, string[] Words)[] CategoryWords =
        {
            ("주유비", new[] { "주유", "셀프", "휘발유", "경유", "칼텍스", "sk에너지", "s-oil", "에쓰오일", "오일뱅크", "알뜰주유", "lpg", "충전소" }),
            ("주차/통행료", new[] { "주차", "통행료", "하이패스", "톨게이트" }),
            ("카페/간식", new[] { "카페", "커피", "스타벅스", "이디야", "투썸", "메가", "빽다방", "컴포즈", "베이커리", "파리바게뜨", "뚜레쥬르", "제과", "아이스크림", "배스킨" }),
            ("외식/배달", new[] { "레스토랑", "식당", "테이블", "주점", "치킨", "피자", "고기", "갈비", "국밥", "횟집", "분식", "포차", "배달의민족", "요기요", "쿠팡이츠", "맥도날드", "버거" }),
            ("식비", new[] { "마트", "이마트", "홈플러스", "롯데마트", "슈퍼", "하나로", "gs25", "cu", "세븐일레븐", "이마트24", "편의점", "정육", "청과", "코스트코", "트레이더스" }),
            ("의료/건강", new[] { "병원", "의원", "약국", "치과", "한의원", "내과", "외과", "안과", "피부과" }),
            ("생활용품", new[] { "다이소", "올리브영", "생활용품" }),
            ("미용", new[] { "미용실", "헤어", "네일", "뷰티" }),
            ("차량정비", new[] { "정비", "카센터", "타이어", "세차" }),
            ("교통", new[] { "택시", "버스", "철도", "코레일", "ktx", "srt" }),
            ("문화/여가", new[] { "영화", "cgv", "메가박스", "롯데시네마", "서점", "교보" }),
        };

        private static string Norm(string s) => Regex.Replace(s, @"\s+", "").ToLowerInvariant();

        /// <summary>인식 글자 흔한 실수 바로잡기 (숫자 사이 '.'→',' 같은 것)</summary>
        public static string Clean(string text)
        {
            var t = text.Replace('，', ',').Replace('．', '.').Replace('：', ':');
            t = Regex.Replace(t, @"(\d)\s*[.,]\s+(\d{3})(?!\d)", "$1,$2");     // "32. 000" → "32,000"
            t = Regex.Replace(t, @"(\d)\.(\d{3})(?![\d.])(?!\s*(?:l|ℓ|L|리터))", "$1,$2");   // "32.000" → "32,000" (리터는 그대로)
            return t;
        }

        public static ReceiptResult Parse(string text, LedgerData d, string defaultOwner, DateTime? today = null)
        {
            var now = today ?? DateTime.Today;
            var clean = Clean(text);
            var lines = clean.Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();
            var all = Norm(clean);
            var r = new ReceiptResult { RawText = text };

            r.Amount = FindAmount(lines);
            r.Date = FindDate(lines, now);
            r.Merchant = FindMerchant(lines);
            r.Installment = FindInstallment(all);

            // 결제수단·카드
            var (cardId, sure, hint) = FindCard(lines, all, d, defaultOwner);
            r.CardHint = hint;
            if (cardId != "")
            {
                var c = d.Cards.First(x => x.Id == cardId);
                r.CardId = cardId; r.CardSure = sure; r.Method = c.Kind; r.Owner = c.Owner;
            }
            else if (all.Contains("현금") && !all.Contains("카드") && !EasyPays.Any(all.Contains)) r.Method = PayMethods.Cash;
            else if (all.Contains("체크")) r.Method = PayMethods.Check;
            else if (all.Contains("계좌이체")) r.Method = PayMethods.Bank;
            else if (EasyPays.Any(all.Contains)) r.Method = PayMethods.EasyPay;
            else if (all.Contains("카드") || all.Contains("승인")) r.Method = PayMethods.Credit;

            // 분류: 같은 가게로 쓴 예전 내역 → 없으면 낱말로 추측
            r.Category = CategoryFromHistory(d, r.Merchant) ?? CategoryFromWords(d, Norm(r.Merchant), all);

            // 주유: 리터·단가는 메모에
            var memo = new List<string>();
            var liter = Regex.Match(text, @"(\d{1,3}[.,]\d{1,3})\s*(?:L|ℓ|l|리터)(?![a-zA-Z가-힣])");
            if (liter.Success && r.Category == "주유비")
            {
                var unit = Regex.Match(clean, @"(?:단가|단\s*가)\D{0,6}(\d{1,2},\d{3}|\d{3,4})");
                memo.Add($"주유 {liter.Groups[1].Value.Replace(',', '.')}L" + (unit.Success ? $" × {unit.Groups[1].Value}원" : ""));
            }
            if (r.CardHint != "" && r.CardId == "") memo.Add($"영수증 결제: {r.CardHint}");
            r.Memo = string.Join(" · ", memo);
            if (r.Owner == "") r.Owner = defaultOwner;
            return r;
        }

        private static decimal? ToMoney(string s) =>
            decimal.TryParse(s.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v >= 100 && v < 100_000_000 ? v : null;

        private static decimal? FindAmount(List<string> lines)
        {
            // 1) '받은금액·합계' 같은 말이 있는 줄(또는 바로 다음 줄)의 금액 — 더 믿을 만한 말 순서로
            var scored = new List<(decimal V, int Rank)>();
            for (int i = 0; i < lines.Count; i++)
            {
                var n = Norm(lines[i]);
                if (NotTotalWords.Any(n.Contains)) continue;
                var rank = Array.FindIndex(TotalWords, w => n.Contains(w));
                if (rank < 0) continue;
                var ms = Money.Matches(lines[i]).Select(m => ToMoney(m.Value)).Where(v => v != null).ToList();
                if (ms.Count == 0 && i + 1 < lines.Count && !TotalWords.Any(Norm(lines[i + 1]).Contains))
                    ms = Money.Matches(lines[i + 1]).Select(m => ToMoney(m.Value)).Where(v => v != null).ToList();
                foreach (var v in ms) scored.Add((v!.Value, rank));
            }
            // 쉼표 있는 금액 전체에서 많이 나온 값 (영수증엔 결제 금액이 여러 번 찍힘)
            var commas = lines.SelectMany(l => Money.Matches(l).Where(m => m.Value.Contains(',')).Select(m => ToMoney(m.Value)))
                .Where(v => v != null).Select(v => v!.Value).ToList();
            var freq = commas.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());

            if (scored.Count > 0)
            {
                // 여러 번 찍힌 값 먼저 (한 곳이 잘못 읽혀도 다른 곳이 맞으면), 그다음 믿을 만한 말 순서 → 큰 값
                return scored.OrderByDescending(x => freq.GetValueOrDefault(x.V)).ThenBy(x => x.Rank).ThenByDescending(x => x.V).First().V;
            }
            if (freq.Count == 0) return null;
            // 2) 말이 없으면: 두 번 이상 나온 값 중 가장 큰 것 → 없으면 가장 큰 값
            var rep = freq.Where(kv => kv.Value >= 2).Select(kv => kv.Key).DefaultIfEmpty().Max();
            return rep > 0 ? rep : freq.Keys.Max();
        }

        private static DateTime? FindDate(List<string> lines, DateTime now)
        {
            var pats = new[]
            {
                @"(20\d{2})\s*[.\-/년]\s*(\d{1,2})\s*[.\-/월]\s*(\d{1,2})",       // 2026-11-22, 2026.11.22, 2026년 11월 22일
                @"(?<!\d)(20\d{2})(\d{2})(\d{2})(?!\d)",                           // 20261122
                @"(?<!\d)(20\d{2})(\d{2})(\d{2})(?=\d{1,2}\s*:\s*\d{2})",          // 2026112212:22:49 (시간과 붙어 읽힘)
                @"(?<![\d.])(\d{2})\s*[.\-/]\s*(\d{1,2})\s*[.\-/]\s*(\d{1,2})(?![\d.])", // 26.11.22
            };
            // '판매·거래·승인 일시' 줄을 먼저
            var order = lines.OrderByDescending(l => Regex.IsMatch(Norm(l), "일시|일자|거래|판매|승인|매출|결제")).ToList();
            foreach (var p in pats)
                foreach (var l in order)
                    foreach (Match m in Regex.Matches(l, p))
                    {
                        var y = int.Parse(m.Groups[1].Value); if (y < 100) y += 2000;
                        var mo = int.Parse(m.Groups[2].Value); var da = int.Parse(m.Groups[3].Value);
                        if (mo is < 1 or > 12 || da < 1 || da > DateTime.DaysInMonth(Math.Clamp(y, 2000, 2099), mo)) continue;
                        var dt = new DateTime(y, mo, da);
                        if (dt > now.AddDays(1) || dt < now.AddYears(-2)) continue;
                        return dt;
                    }
            return null;
        }

        private static string FindMerchant(List<string> lines)
        {
            // '상호·가맹점' 이라고 적힌 줄
            foreach (var l in lines)
            {
                var m = Regex.Match(l, @"(?:상\s*호|가\s*맹\s*점\s*명?|매\s*장\s*명|업\s*체\s*명)\s*[:：]?\s*(.+)");
                if (m.Success)
                {
                    var v = Regex.Replace(m.Groups[1].Value, @"\s{2,}.*$", "").Trim(' ', ':', '·');
                    if (v.Length >= 2 && !Regex.IsMatch(v, @"^\d")) return v;
                }
            }
            // 위쪽 몇 줄 중 영수증 제목·번호·주소·전화가 아닌 첫 줄
            foreach (var l in lines.Take(8))
            {
                var n = Norm(l);
                if (n.Length < 2) continue;
                if (Regex.IsMatch(n, "영수증|receipt|사업자|대표|tel|전화|주소|번호|매출전표|고객용|가맹점용|카드|^\\[|^\\(|^\\*|^=|^-")) continue;
                if (Regex.IsMatch(l, @"\d{2,}[-)]\d{3,}")) continue;                 // 전화·사업자번호
                if (Regex.IsMatch(n, "(시|군|구|읍|면|동|로|길)\\d") ) continue;      // 주소
                if (Regex.Matches(n, @"\d").Count > n.Length / 2) continue;
                var v = Regex.Replace(l, @"\s{2,}.*$", "").Trim();
                if (v.Length >= 2) return v;
            }
            return "";
        }

        private static int FindInstallment(string all)
        {
            var m = Regex.Match(all, @"할부\D{0,4}(\d{1,2})\s*개?월");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) && n >= 2 ? n : 0;
        }

        /// <summary>카드 찾기: 카드번호 끝 4자리(확실) → 카드사·간편결제 이름(추정). 같은 점수면 기본 사용자 카드</summary>
        private static (string Id, bool Sure, string Hint) FindCard(List<string> lines, string all, LedgerData d, string owner)
        {
            var cards = d.Cards.Where(c => !c.IsClosed).ToList();
            if (cards.Count == 0) return ("", false, "");
            // 카드번호: 숫자·별표·-로 된 12자리 이상 덩어리의 맨 끝 숫자 4개
            var last4 = new HashSet<string>();
            foreach (var l in lines)
                foreach (Match m in Regex.Matches(l, @"[\d*xX]{4}[-\s]?[\d*xX]{2,4}[-\s]?[\d*xX]{2,4}[-\s]?[\d*xX]{2,4}"))
                {
                    var tail = Regex.Match(m.Value, @"(\d{4})$");
                    if (tail.Success) last4.Add(tail.Groups[1].Value);
                }
            var issuer = Issuers.FirstOrDefault(x => all.Contains(x.Word));
            // 영수증에 적힌 카드 이름 낱말 (예: "토스페이", "삼성카드")
            var hint = issuer.Word == null ? "" : lines.SelectMany(l => Regex.Matches(l, @"[^\s\[\]():=]+").Select(m => m.Value))
                .Where(w => w.ToLowerInvariant().Contains(issuer.Word)).OrderBy(w => w.Length).FirstOrDefault() ?? issuer.Word;
            var wantEasy = EasyPays.Any(all.Contains);
            var wantCheck = all.Contains("체크");
            var wantCredit = all.Contains("신용") || Regex.IsMatch(all, "일시불|할부");

            int Score(CardInfo c)
            {
                var s = 0;
                if (c.Last4 != "" && last4.Contains(c.Last4)) s += 10;
                var name = Norm($"{c.Issuer} {c.Name}");
                if (issuer.Match != null && issuer.Match.Any(name.Contains)) s += 3;
                if (wantEasy && c.Kind == PayMethods.EasyPay) s += 1;
                if (wantCheck && c.Kind == PayMethods.Check) s += 1;
                if (wantCredit && c.Kind == PayMethods.Credit) s += 1;
                return s;
            }
            var best = cards.Select(c => (C: c, S: Score(c))).Where(x => x.S >= 3)
                .OrderByDescending(x => x.S).ThenByDescending(x => x.C.Owner == owner).FirstOrDefault();
            if (best.C == null) return ("", false, hint);
            return (best.C.Id, best.S >= 10, hint);
        }

        private static string? CategoryFromHistory(LedgerData d, string merchant)
        {
            if (merchant.Length < 2) return null;
            var n = Norm(merchant);
            return d.Entries.Where(e => e.Type == EntryTypes.Expense && e.Description != "" && Norm(e.Description) == n)
                .OrderByDescending(e => e.Date).Select(e => e.Category).FirstOrDefault(c => !string.IsNullOrEmpty(c));
        }

        private static string CategoryFromWords(LedgerData d, string merchant, string all)
        {
            foreach (var (cat, words) in CategoryWords)
                if (d.ExpenseCategories.Contains(cat) && words.Any(merchant.Contains)) return cat;
            foreach (var (cat, words) in CategoryWords)
                if (d.ExpenseCategories.Contains(cat) && words.Any(w => (w.Any(ch => ch > 127) ? w.Length >= 2 : w.Length >= 4) && all.Contains(w))) return cat;
            return "";
        }
    }
}
