using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace HomeManager.Core.Services
{
    public static class DataService
    {
        public static readonly string DataDir =
            Environment.GetEnvironmentVariable("HOMEMANAGER_DATA") is { Length: > 0 } env ? env
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HomeManager");

        private static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented          = true,
            Encoder                = JavaScriptEncoder.Create(UnicodeRanges.All),
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        static DataService() => Directory.CreateDirectory(DataDir);

        public static string TransactionFile => Path.Combine(DataDir, "transactions.json");
        public static string MemoFile        => Path.Combine(DataDir, "memos.json");
        public static string DiaryFile       => Path.Combine(DataDir, "diary.json");
        public static string ShoppingFile    => Path.Combine(DataDir, "shopping.json");
        public static string ScheduleFile    => Path.Combine(DataDir, "schedule.json");

        public static void Save<T>(string path, T data)
        {
            try
            {
                if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
                File.WriteAllText(path, JsonSerializer.Serialize(data, Opts));
            }
            catch (Exception ex) { Console.WriteLine($"[Save 실패] {path}: {ex.Message}"); }
        }

        public static T? Load<T>(string path) where T : new()
        {
            try
            {
                if (!File.Exists(path)) return new T();
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Opts) ?? new T();
            }
            catch (Exception ex) { Console.WriteLine($"[Load 실패] {path}: {ex.Message}"); return new T(); }
        }
    }

    // ── DTO 정의 ─────────────────────────────────────────────────────────

    public class TransactionData
    {
        public decimal MonthlyBudget       { get; set; } = 500_000m;
        public List<TransactionDto> Items  { get; set; } = new();
    }

    public class TransactionDto
    {
        public string   Description { get; set; } = "";
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public bool     IsExpense   { get; set; }
        public DateTime Date        { get; set; }
    }

    public class MemoData
    {
        public List<MemoDto> Items { get; set; } = new();
    }

    public class MemoDto
    {
        public string   Title     { get; set; } = "";
        public string   Content   { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class DiaryData
    {
        public List<DiaryDto> Items { get; set; } = new();
    }

    public class DiaryDto
    {
        public string   Title  { get; set; } = "";
        public string   Body   { get; set; } = "";
        public string   Mood   { get; set; } = "😊";
        public string   Author { get; set; } = "남편";   // ★ 작성자
        public DateTime Date   { get; set; }
    }

    public class ShoppingData
    {
        public List<ShoppingDto> Items { get; set; } = new();
    }

    public class ShoppingDto
    {
        public string   Name      { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   Category  { get; set; } = "";
        public bool     IsDone    { get; set; }
        public DateTime AddedDate { get; set; }
    }

    public class ScheduleData
    {
        public List<ScheduleDto> Items { get; set; } = new();
    }

    public class ScheduleDto
    {
        public string   Title      { get; set; } = "";
        public string   Memo       { get; set; } = "";
        public string   Category   { get; set; } = "공통";
        public DateTime StartDate  { get; set; }
        public DateTime EndDate    { get; set; }
        public bool     IsAllDay   { get; set; } = true;
        public bool     IsDone     { get; set; }
    }
}
