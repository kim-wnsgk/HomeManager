using HomeManager.Core.Services;
using HomeManager.Diary.ViewModels;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace HomeManager.Shell.Services
{
    /// <summary>
    /// 우리집 게임 안의 📔 일기장 ↔ HomeManager 일기(diary.json).
    /// 게임 화면(WebView2)이 postMessage로 묻고, 여기서 이 PC의 일기 파일을 읽고 써서 답함.
    /// 글은 게임 서버로 가지 않음. 쓰는 사람은 이 기기 설정의 '쓰는 사람'(남편/아내), 날짜는 오늘만.
    /// </summary>
    public static class OurHomeDiaryBridge
    {
        private static readonly JsonSerializerOptions Out = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
        private const int MaxBody = 5000;

        /// <summary>요청 JSON → 답 JSON (모르는 요청이면 "")</summary>
        public static string Handle(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return "";
            var id = r.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var n) ? n : 0;
            var type = Str(r, "type");
            object result = type switch
            {
                "diary.get" => Get(Str(r, "month")),
                "diary.save" => Save(Str(r, "title"), Str(r, "body"), Str(r, "mood"), Str(r, "weather")),
                _ => null!,
            };
            if (result == null) return "";
            // id를 앞에 붙여서 돌려줌
            var node = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(result, Out))!.AsObject();
            node["id"] = id;
            return node.ToJsonString(Out);
        }

        private static string Str(JsonElement r, string name) =>
            r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        private static string Clip(string s, int len)
        {
            s = s.Replace("\r", "");
            return s.Length > len ? s[..len] + "…" : s;
        }

        private static object Get(string month)
        {
            var store = new LifeStore<HomeManager.Diary.ViewModels.DiaryData>("diary.json");
            var items = store.Data.Items;
            var me = DeviceSettings.Me;
            var today = DateTime.Today;
            if (!DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var m))
                m = new DateTime(today.Year, today.Month, 1);
            var mine = items.FirstOrDefault(d => d.Date.Date == today && d.Author == me);
            return new
            {
                ok = true,
                me,
                todayText = $"{today:M월 d일} ({"일월화수목금토"[(int)today.DayOfWeek]})",
                prompt = DiaryInsights.Prompt(today, me),
                streak = DiaryInsights.StreakText(items.Where(d => d.Author == me)),
                today = mine == null ? null : new { title = mine.Title, body = mine.Body, mood = Moods.Normalize(mine.Mood), weather = mine.Weather },
                month = items.Where(d => d.Date.Year == m.Year && d.Date.Month == m.Month)
                             .Select(d => new { day = d.Date.Day, author = d.Author, mood = Moods.Normalize(d.Mood) }).ToList(),
                memories = DiaryInsights.Memories(items, today).Take(3)
                             .Select(d => new { label = DiaryInsights.YearsAgo(d), title = d.Title, body = Clip(d.Body, 300), mood = Moods.Normalize(d.Mood) }).ToList(),
                recent = items.Where(d => d.Date.Date <= today).OrderByDescending(d => d.Date).ThenBy(d => d.Author).Take(14)
                             .Select(d => new { date = $"{d.Date:M.d} ({"일월화수목금토"[(int)d.Date.DayOfWeek]})", author = d.Author, title = d.Title, body = Clip(d.Body, 400), mood = Moods.Normalize(d.Mood), weather = d.Weather }).ToList(),
            };
        }

        private static object Save(string title, string body, string mood, string weather)
        {
            title = title.Trim();
            if (title.Length > 60) title = title[..60];
            if (body.Length > MaxBody) body = body[..MaxBody];
            if (title == "" && body.Trim() == "") return new { ok = false, error = "한 줄이라도 적어 주세요" };
            if (!Moods.List.Any(x => x.Name == mood)) return new { ok = false, error = "기분을 골라 주세요" };
            if (weather != "" && !Moods.Weathers.Contains(weather)) weather = "";

            var store = new LifeStore<HomeManager.Diary.ViewModels.DiaryData>("diary.json");
            if (store.LastError != null) return new { ok = false, error = "일기 파일을 읽지 못해서 저장하지 않았어요" };
            var me = DeviceSettings.Me;
            var today = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Unspecified);   // 일기 화면이 쓰는 형식과 같게 (시간대 없이)
            var item = store.Data.Items.FirstOrDefault(d => d.Date.Date == today && d.Author == me);
            if (item == null)
            {
                item = new DiaryItem { Id = Guid.NewGuid().ToString("N"), Date = today, Author = me, CreatedAt = DateTime.Now };
                store.Data.Items.Add(item);
            }
            item.Title = title; item.Body = body; item.Mood = mood; item.Weather = weather; item.UpdatedAt = DateTime.Now;
            store.Save($"일기 저장(우리집 게임): {me} {today:yyyy.M.d}");
            if (store.LastError != null) return new { ok = false, error = store.LastError };
            return new { ok = true, savedAt = DateTime.Now.ToString("HH:mm") };
        }
    }
}
