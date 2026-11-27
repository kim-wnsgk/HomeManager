namespace HomeManager.Memo.ViewModels
{
    // ── 저장 형식 (예전 memos.json 그대로 읽힘) ──
    public class MemoData { public List<MemoItem> Items { get; set; } = new(); }

    public class MemoItem
    {
        public string   Id        { get; set; } = "";
        public string   Title     { get; set; } = "";
        public string   Content   { get; set; } = "";
        public string   Author    { get; set; } = "공동";
        public string   Color     { get; set; } = "노랑";
        public bool     Pinned    { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }
}
