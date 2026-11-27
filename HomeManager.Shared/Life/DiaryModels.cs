namespace HomeManager.Diary.ViewModels
{
    // ── 저장 형식 (예전 diary.json 그대로 읽힘) ──
    public class DiaryData { public List<DiaryItem> Items { get; set; } = new(); }

    public class DiaryItem
    {
        public string   Id        { get; set; } = "";
        public DateTime Date      { get; set; } = DateTime.Today;
        public string   Author    { get; set; } = "남편";
        public string   Title     { get; set; } = "";
        public string   Body      { get; set; } = "";
        public string   Mood      { get; set; } = "보통";
        public string   Weather   { get; set; } = "";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    public static class Moods
    {
        public static readonly (string Name, string Color, string Glyph)[] List =
        {
            ("최고", "#E5484D", ""), ("좋음", "#F0A500", ""), ("보통", "#12A26B", ""),
            ("별로", "#3D63DD", ""), ("힘듦", "#6B7280", ""),
        };
        public static string ColorOf(string m) => List.FirstOrDefault(x => x.Name == m).Color ?? "#12A26B";
        public static string Normalize(string? m)
        {
            if (string.IsNullOrEmpty(m)) return "보통";
            if (List.Any(x => x.Name == m)) return m;
            return m switch   // 예전 이모지 값
            {
                "🥰" or "😍" or "🤩" => "최고",
                "😊" or "😄" or "😁" or "🙂" => "좋음",
                "😢" or "😴" or "😞" => "별로",
                "😡" or "😭" or "😫" => "힘듦",
                _ => "보통"
            };
        }
        public static readonly string[] Weathers = { "맑음", "흐림", "비", "눈", "바람" };
    }
}
