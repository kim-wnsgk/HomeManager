using HomeManager.ViewModels;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace HomeManager.Services
{
    /// <summary>
    /// JSON 영구 저장 서비스
    /// ★ 장비 SW의 레시피/파라미터 파일 저장 구조와 동일한 개념
    ///    - 단일 진입점으로 모든 데이터 파일 관리
    ///    - .bak 백업 후 저장 (안전 저장 패턴)
    ///    - 저장/로드 실패해도 앱이 죽지 않도록 try/catch
    /// </summary>
    public class DataService
    {
        // %AppData%\HomeManager\ 에 저장
        public static readonly string DataDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "HomeManager");

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented          = true,
            Encoder                = JavaScriptEncoder.Create(UnicodeRanges.All), // 한글 깨짐 방지
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        static DataService()
        {
            Directory.CreateDirectory(DataDir);
        }

        // ── 파일 경로 ────────────────────────────────────────────────────
        public static string TransactionFile => Path.Combine(DataDir, "transactions.json");
        public static string MemoFile        => Path.Combine(DataDir, "memos.json");
        public static string DiaryFile       => Path.Combine(DataDir, "diary.json");
        public static string ShoppingFile    => Path.Combine(DataDir, "shopping.json");

        // ── 저장 ─────────────────────────────────────────────────────────
        public static void SaveTransactions(IEnumerable<TransactionItem> items, decimal budget)
            => Save(TransactionFile, new TransactionData
            {
                MonthlyBudget = budget,
                Items = items.Select(t => new TransactionDto
                {
                    Description = t.Description,
                    Amount      = t.Amount,
                    Category    = t.Category,
                    IsExpense   = t.IsExpense,
                    Date        = t.Date
                }).ToList()
            });

        public static void SaveMemos(IEnumerable<MemoItem> items)
            => Save(MemoFile, items.Select(m => new MemoDto
            {
                Title     = m.Title,
                Content   = m.Content,
                CreatedAt = m.CreatedAt,
                UpdatedAt = m.UpdatedAt
            }).ToList());

        public static void SaveDiary(IEnumerable<DiaryItem> items)
            => Save(DiaryFile, items.Select(d => new DiaryDto
            {
                Title = d.Title,
                Body  = d.Body,
                Mood  = d.Mood,
                Date  = d.Date
            }).ToList());

        public static void SaveShopping(IEnumerable<ShoppingItem> items)
            => Save(ShoppingFile, items.Select(s => new ShoppingDto
            {
                Name      = s.Name,
                Memo      = s.Memo,
                Category  = s.Category,
                IsDone    = s.IsDone,
                AddedDate = s.AddedDate
            }).ToList());

        // ── 불러오기 ──────────────────────────────────────────────────────
        public static TransactionData  LoadTransactions() => Load<TransactionData>(TransactionFile) ?? new();
        public static List<MemoDto>    LoadMemos()        => Load<List<MemoDto>>(MemoFile)          ?? new();
        public static List<DiaryDto>   LoadDiary()        => Load<List<DiaryDto>>(DiaryFile)        ?? new();
        public static List<ShoppingDto> LoadShopping()    => Load<List<ShoppingDto>>(ShoppingFile)  ?? new();

        // ── 공통 내부 메서드 ──────────────────────────────────────────────
        private static void Save<T>(string path, T data)
        {
            try
            {
                // 기존 파일 백업 후 저장 (장비 SW 안전 저장 패턴)
                if (File.Exists(path))
                    File.Copy(path, path + ".bak", overwrite: true);

                File.WriteAllText(path, JsonSerializer.Serialize(data, JsonOpts));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DataService] 저장 실패 {path}: {ex.Message}");
            }
        }

        private static T? Load<T>(string path)
        {
            try
            {
                if (!File.Exists(path)) return default;
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOpts);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DataService] 불러오기 실패 {path}: {ex.Message}");
                return default;
            }
        }
    }

    // ── DTO (JSON 저장용 순수 데이터 클래스) ────────────────────────────────
    // ViewModel에 있는 Brush, Command 등 직렬화 불가 속성 제외
    public class TransactionData
    {
        public decimal MonthlyBudget { get; set; } = 500_000m;
        public List<TransactionDto> Items { get; set; } = new();
    }

    public class TransactionDto
    {
        public string   Description { get; set; } = "";
        public decimal  Amount      { get; set; }
        public string   Category    { get; set; } = "";
        public bool     IsExpense   { get; set; }
        public DateTime Date        { get; set; }
    }

    public class MemoDto
    {
        public string   Title     { get; set; } = "";
        public string   Content   { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class DiaryDto
    {
        public string   Title { get; set; } = "";
        public string   Body  { get; set; } = "";
        public string   Mood  { get; set; } = "😊";
        public DateTime Date  { get; set; }
    }

    public class ShoppingDto
    {
        public string   Name      { get; set; } = "";
        public string   Memo      { get; set; } = "";
        public string   Category  { get; set; } = "";
        public bool     IsDone    { get; set; }
        public DateTime AddedDate { get; set; }
    }
}
