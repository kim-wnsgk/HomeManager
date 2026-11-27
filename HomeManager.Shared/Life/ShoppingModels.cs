namespace HomeManager.Shopping.ViewModels
{
    // ── 저장 형식 (예전 shopping.json 그대로 읽힘) ──
    public class ShoppingData
    {
        public List<ShopItem> Items { get; set; } = new();
        public List<ShopHistory> History { get; set; } = new();   // 자주 사는 물건
    }

    public class ShopItem
    {
        public string   Id        { get; set; } = "";
        public string   Name      { get; set; } = "";
        public string   Qty       { get; set; } = "";       // "2", "1팩" 등 자유 입력
        public string   Category  { get; set; } = "식품";
        public decimal  Price     { get; set; }              // 예상 금액 (합계)
        public string   Memo      { get; set; } = "";
        public string   AddedBy   { get; set; } = "공동";
        public bool     Urgent    { get; set; }
        public bool     IsDone    { get; set; }
        public DateTime? DoneAt   { get; set; }
        public DateTime AddedDate { get; set; } = DateTime.Now;
        public string   LedgerEntryId { get; set; } = "";   // 가계부에 기록했으면 그 내역
    }

    public class ShopHistory
    {
        public string  Name     { get; set; } = "";
        public string  Category { get; set; } = "식품";
        public decimal Price    { get; set; }
        public int     Count    { get; set; }
        public DateTime Last    { get; set; }
    }
}
