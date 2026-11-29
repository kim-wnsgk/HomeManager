using System.Text.RegularExpressions;

namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 날짜·시간을 편하게 입력: "20261129", "261129", "1129", "11.29", "29", "오늘", "어제", "+3"
    /// / "1300", "930", "13", "1:5", "오후 3시", "3pm" 처럼 써도 알아서 해석.
    /// </summary>
    public static class SmartInput
    {
        private static readonly Regex Nums = new(@"\d+", RegexOptions.Compiled);

        /// <summary>날짜 해석. 못 알아들으면 null</summary>
        public static DateTime? ParseDate(string? text, DateTime? today = null)
        {
            var t = (text ?? "").Trim();
            var now = (today ?? DateTime.Today).Date;
            if (t == "") return null;
            switch (t)
            {
                case "오늘": return now;
                case "어제": return now.AddDays(-1);
                case "그제": case "그저께": return now.AddDays(-2);
                case "내일": return now.AddDays(1);
                case "모레": return now.AddDays(2);
            }
            // +3 / -2 : 오늘부터 며칠 뒤/앞
            if (Regex.IsMatch(t, @"^[+-]\d{1,3}$")) return now.AddDays(int.Parse(t));

            var parts = Nums.Matches(t).Select(m => m.Value).ToList();
            if (parts.Count == 0) return null;
            int y = now.Year, mo, d;
            if (parts.Count == 1)
            {
                var s = parts[0];
                switch (s.Length)
                {
                    case 8: y = I(s[..4]); mo = I(s[4..6]); d = I(s[6..]); break;          // 20261129
                    case 6: y = 2000 + I(s[..2]); mo = I(s[2..4]); d = I(s[4..]); break;   // 261129
                    case 4: mo = I(s[..2]); d = I(s[2..]); break;                          // 1129
                    case 3: mo = I(s[..1]); d = I(s[1..]); break;                          // 129 → 1월 29일
                    case 1: case 2: mo = now.Month; d = I(s); break;                       // 29 → 이번 달 29일
                    default: return null;
                }
            }
            else if (parts.Count == 2) { mo = I(parts[0]); d = I(parts[1]); }             // 11.29
            else
            {
                y = I(parts[0]); mo = I(parts[1]); d = I(parts[2]);                        // 2026.11.29 / 26-11-29
                if (parts[0].Length <= 2) y += 2000;
            }
            if (y < 1900 || y > 2200 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return null;
            return new DateTime(y, mo, d);
        }

        /// <summary>시간 해석 → "HH:mm". 못 알아들으면 null</summary>
        public static string? ParseTime(string? text)
        {
            var t = (text ?? "").Trim().ToLowerInvariant();
            if (t == "") return null;
            bool pm = t.Contains("오후") || t.Contains("pm") || t.Contains("저녁") || t.Contains("밤");
            bool am = t.Contains("오전") || t.Contains("am") || t.Contains("새벽") || t.Contains("아침");
            if (t.Contains("정오")) return "12:00";
            if (t.Contains("자정")) return "00:00";
            bool half = t.Contains("반");
            var parts = Nums.Matches(t).Select(m => m.Value).ToList();
            if (parts.Count == 0) return null;
            int h, m = 0;
            if (parts.Count == 1)
            {
                var s = parts[0];
                switch (s.Length)
                {
                    case 1: case 2: h = I(s); break;                       // 13 → 13:00
                    case 3: h = I(s[..1]); m = I(s[1..]); break;           // 930 → 09:30
                    case 4: h = I(s[..2]); m = I(s[2..]); break;           // 1300 → 13:00
                    default: return null;
                }
            }
            else { h = I(parts[0]); m = I(parts[1]); }                     // 13:00 / 1.5 / 3시 20분
            if (half && parts.Count == 1) m = 30;                          // 3시 반
            if (pm && h < 12) h += 12;
            if (am && h == 12) h = 0;
            if (h == 24 && m == 0) h = 0;
            if (h < 0 || h > 23 || m < 0 || m > 59) return null;
            return $"{h:00}:{m:00}";
        }

        private static int I(string s) => int.TryParse(s, out var v) ? v : -1;
    }
}
