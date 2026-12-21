using System.Text.Json;
using HomeManager.Core.Services;

namespace HomeManager.Notes
{
    /// <summary>페이지 한 번의 모습 (버전 기록)</summary>
    public class NoteVersion
    {
        public DateTime Time { get; set; }
        public string Title { get; set; } = "";
        public string Icon { get; set; } = "";
        public List<NoteBlock> Blocks { get; set; } = new();
    }

    /// <summary>
    /// 페이지 버전 기록: 저장할 때 페이지 모습을 이 기기의 page_history 폴더에 남김 (동기화 안 함 · 기기마다 따로).
    /// 10분 안에 이어서 고친 것은 한 버전으로 묶고, 페이지마다 최근 60개까지.
    /// </summary>
    public static class NoteHistory
    {
        public const int Max = 60;
        public static readonly TimeSpan Merge = TimeSpan.FromMinutes(10);
        static readonly JsonSerializerOptions Opt = new() { WriteIndented = false };

        public static string Dir => Path.Combine(LifeStore<NoteData>.Folder, "page_history");
        static string FileOf(string pageId) => Path.Combine(Dir, pageId + ".json");

        public static List<NoteVersion> Load(string pageId)
        {
            try
            {
                var f = FileOf(pageId);
                if (File.Exists(f)) return JsonSerializer.Deserialize<List<NoteVersion>>(File.ReadAllText(f)) ?? new();
            }
            catch { }
            return new();
        }

        static void Write(string pageId, List<NoteVersion> list)
        {
            Directory.CreateDirectory(Dir);
            var f = FileOf(pageId);
            File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(list, Opt));
            File.Move(f + ".tmp", f, true);
        }

        static string Key(string title, string icon, List<NoteBlock> blocks) =>
            title + "\u0001" + icon + "\u0001" + JsonSerializer.Serialize(blocks.Select(b => new { b.Type, b.Text, b.Level, b.Checked, b.Url, b.PageId, b.Rows, b.Lang, b.Emoji, b.Color }));

        /// <summary>지금 모습을 남김. 마지막 버전과 같으면 그대로, 10분 안이면 마지막 버전을 바꿈 (newVersion이면 늘 새로)</summary>
        public static void Snapshot(NotePage p, bool newVersion = false, DateTime? now = null)
        {
            if (p.IsDatabase) return;   // 데이터베이스는 행 페이지마다 따로
            try
            {
                var t = now ?? DateTime.Now;
                var list = Load(p.Id);
                var last = list.LastOrDefault();
                var key = Key(p.Title, p.Icon, p.Blocks);
                if (last != null && Key(last.Title, last.Icon, last.Blocks) == key) return;
                var v = new NoteVersion { Time = t, Title = p.Title, Icon = p.Icon, Blocks = NoteLogic.Clone(p.Blocks) };
                if (!newVersion && last != null && t - last.Time < Merge && list.Count > 1) list[^1] = v;
                else list.Add(v);
                if (list.Count > Max) list.RemoveRange(0, list.Count - Max);
                Write(p.Id, list);
            }
            catch { }
        }

        /// <summary>이 버전으로 되돌리기 (지금 모습은 먼저 버전으로 남김)</summary>
        public static void Restore(NotePage p, NoteVersion v)
        {
            Snapshot(p, newVersion: true);
            // 노션에서 받은 블록이면 지워진 것을 노션에도 지우게 기록
            var keep = v.Blocks.Select(b => b.NotionId).Where(id => id != "").ToHashSet();
            foreach (var b in p.Blocks) if (b.NotionId != "" && !keep.Contains(b.NotionId) && !p.NotionDeleted.Contains(b.NotionId)) p.NotionDeleted.Add(b.NotionId);
            p.NotionDeleted.RemoveAll(keep.Contains);   // 되살린 블록은 노션에서 지우지 않음
            p.Blocks = NoteLogic.Clone(v.Blocks);
            // 노션 블록은 내용을 다시 보내게 (종류는 그대로 두어야 지우고 새로 만들지 않고 고치기만 함)
            foreach (var b in p.Blocks) if (b.NotionId != "") b.NotionHash = b.Type + "\u0001restored";
            p.Title = v.Title;
            p.Icon = v.Icon;
            NoteLogic.Touch(p);
            Snapshot(p, newVersion: true);
        }

        /// <summary>페이지를 영구히 지울 때 기록도 지움</summary>
        public static void Delete(string pageId) { try { File.Delete(FileOf(pageId)); } catch { } }
    }
}
