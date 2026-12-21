namespace HomeManager.Notes
{
    // ═══════════════ 노트(노션 같은 페이지) — pages.json ═══════════════
    // 페이지 안에 페이지(ParentId), 페이지 안은 블록 목록(평평한 목록 + Level 들여쓰기 → 토글·목록의 하위 블록).
    // 데이터베이스는 페이지(IsDatabase)이고, 그 행(row)도 페이지(ParentId = 데이터베이스, Values에 속성 값).
    // 모든 목록은 Id가 있어서 두 기기에서 다른 블록을 고쳐도 동기화로 합쳐짐.

    public class NoteData
    {
        public List<NotePage> Pages { get; set; } = new();
    }

    public class NotePage
    {
        public string Id       { get; set; } = NoteLogic.NewId();
        public string ParentId { get; set; } = "";          // "" = 맨 위
        public string Title    { get; set; } = "";
        public string Icon     { get; set; } = "";          // 이모지
        public string Cover    { get; set; } = "";          // 표지 색(#RRGGBB) 또는 그림 경로
        public double Order    { get; set; }
        public bool   Favorite { get; set; }
        public bool   Trashed  { get; set; }                // 휴지통 (되살리기 가능)
        public bool   FullWidth { get; set; }
        public string Font     { get; set; } = "";          // "" 기본, "serif" 명조, "mono" 고정폭
        public bool   SmallText { get; set; }               // 작은 글씨
        public bool   Locked   { get; set; }                // 잠금 (고치지 못하게)
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
        public List<NoteBlock> Blocks { get; set; } = new();
        public List<NoteComment> Comments { get; set; } = new();   // 페이지 댓글 (이 앱에서만, 노션으로는 안 감)

        // ── 데이터베이스 ──
        public bool IsDatabase { get; set; }
        public double TitleWidth { get; set; } = 260;         // 데이터베이스 표의 이름 칸 너비
        public List<NoteProp> Props { get; set; } = new();     // 제목 속성은 따로 없고 행 페이지의 Title
        public List<NoteView> Views { get; set; } = new();
        /// <summary>데이터베이스 행일 때 속성 값 (속성 Id → 값. 여러 선택은 ", "로, 날짜는 yyyy-MM-dd, 체크는 "true")</summary>
        public Dictionary<string, string> Values { get; set; } = new();

        // ── 노션 연결 ──
        public string NotionId  { get; set; } = "";          // 노션 페이지/데이터베이스 id (불러온 것)
        public string NotionUrl { get; set; } = "";
        public DateTime? NotionSynced { get; set; }           // 마지막으로 받거나 보낸 때
        public List<string> NotionDeleted { get; set; } = new();   // 여기서 지운 노션 블록 id (보낼 때 노션에서도 지움)
    }

    public class NoteBlock
    {
        public string Id      { get; set; } = NoteLogic.NewId();
        public string Type    { get; set; } = NoteLogic.Text;   // text, h1, h2, h3, todo, bullet, number, toggle, quote, callout, divider, code, image, table, page, bookmark
        public string Text    { get; set; } = "";               // 글 (굵게 **, 기울임 *, 코드 `, 취소 ~~, 링크 [글](주소))
        public int    Level   { get; set; }                     // 들여쓰기 (토글·목록 안)
        public bool   Checked { get; set; }                     // 할 일
        public bool   Collapsed { get; set; }                   // 토글 접힘
        public string Lang    { get; set; } = "";               // 코드 언어
        public string Url     { get; set; } = "";               // 그림·북마크 주소 (그림은 내 폴더의 page_files/... 도 됨)
        public string Emoji   { get; set; } = "";               // 콜아웃 아이콘
        public string Color   { get; set; } = "";               // 배경/글 색 이름 (노션 색: gray, brown, orange, yellow, green, blue, purple, pink, red)
        public string PageId  { get; set; } = "";               // page 블록: 하위 페이지
        public List<List<string>> Rows { get; set; } = new();   // 표 (첫 줄 = 머리글)
        public bool   HeaderRow { get; set; } = true;

        public string NotionId   { get; set; } = "";             // 노션 블록 id
        public string NotionHash { get; set; } = "";             // 노션과 마지막으로 맞춘 내용 (바뀐 것만 보내려고)
        public List<string> NotionRowIds { get; set; } = new();  // 표 블록: 노션 표의 줄(table_row) id
    }

    public class NoteComment
    {
        public string Id   { get; set; } = NoteLogic.NewId();
        public string Who  { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTime Time { get; set; } = DateTime.Now;
    }

    public class NoteProp
    {
        public string Id   { get; set; } = NoteLogic.NewId();
        public string Name { get; set; } = "";
        public string Type { get; set; } = NoteLogic.PText;     // text, number, select, multi, date, check, url
        public List<string> Options { get; set; } = new();       // 선택 항목
        public double Width { get; set; } = 160;
        public string NotionId { get; set; } = "";               // 노션 속성 이름(또는 id)
        public string NotionType { get; set; } = "";             // 노션에서 받은 원래 종류 (읽기 전용 종류는 보내지 않음)
        public string Formula { get; set; } = "";                // 수식 (예: prop("가격") * prop("개수")). 비면 노션에서 받은 값 그대로
        public string RelationDb { get; set; } = "";             // 관계형: 이어 줄 데이터베이스 Id
        public string RollupRelation { get; set; } = "";         // 롤업: 이 데이터베이스의 관계형 속성 Id
        public string RollupProp { get; set; } = "";             // 롤업: 저쪽 데이터베이스 속성 Id ("title" = 이름)
        public string RollupFn { get; set; } = "개수";           // 롤업 계산 (NoteLogic.CalcFns)
    }

    public class NoteView
    {
        public string Id   { get; set; } = NoteLogic.NewId();
        public string Name { get; set; } = "표";
        public string Kind { get; set; } = NoteLogic.VTable;    // table, board, calendar, list
        public string GroupBy  { get; set; } = "";               // 보드: 선택 속성 Id
        public string DateProp { get; set; } = "";               // 달력: 날짜 속성 Id
        public string SortProp { get; set; } = "";               // "" = 순서대로, "title" = 이름
        public bool   SortDesc { get; set; }
        public string FilterProp  { get; set; } = "";            // "title" 또는 속성 Id
        public string FilterOp    { get; set; } = "포함";        // 포함, 같음, 다름, 비어 있음, 안 비어 있음, 이상, 이하
        public string FilterValue { get; set; } = "";
        public List<string> Hidden { get; set; } = new();        // 숨긴 속성 Id
        public Dictionary<string, string> Calcs { get; set; } = new();   // 표 아래 계산 (속성 Id 또는 "title" → 계산 이름)
    }
}
