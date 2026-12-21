using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HomeManager.Notes
{
    /// <summary>노트(노션 같은 페이지) 공통 계산 — PC·폰·맥이 같이 씀</summary>
    public static class NoteLogic
    {
        public const string FileName = "pages.json";
        public static string NewId() => Guid.NewGuid().ToString("N");

        // ── 블록 종류 ──
        public const string Text = "text", H1 = "h1", H2 = "h2", H3 = "h3", Todo = "todo", Bullet = "bullet", Number = "number",
            Toggle = "toggle", Quote = "quote", Callout = "callout", Divider = "divider", Code = "code", Image = "image",
            Table = "table", PageLink = "page", Bookmark = "bookmark", Toc = "toc";

        // ── 속성 종류 ──
        public const string PText = "text", PNumber = "number", PSelect = "select", PMulti = "multi", PDate = "date", PCheck = "check", PUrl = "url",
            PEmail = "email", PPhone = "phone", PCreated = "created", PEdited = "edited", PFormula = "formula", PRelation = "relation", PRollup = "rollup";
        // ── 보기 종류 ──
        public const string VTable = "table", VBoard = "board", VCalendar = "calendar", VList = "list", VGallery = "gallery", VTimeline = "timeline";

        public record BlockKind(string Type, string Icon, string Name, string Hint, string Keys);
        /// <summary>/ 명령 메뉴 (Keys: 검색어)</summary>
        public static readonly BlockKind[] Kinds =
        {
            new(Text,     "Aa", "글",          "그냥 글 쓰기",              "text 글 텍스트 본문 p"),
            new(H1,       "H1", "제목 1",      "큰 제목",                   "h1 제목1 heading 큰"),
            new(H2,       "H2", "제목 2",      "중간 제목",                 "h2 제목2 heading 중간"),
            new(H3,       "H3", "제목 3",      "작은 제목",                 "h3 제목3 heading 작은"),
            new(Todo,     "☑", "할 일",        "체크할 수 있는 목록",       "todo 할일 체크 check 투두"),
            new(Bullet,   "•",  "글머리표 목록", "점으로 된 목록",           "bullet 글머리 목록 list ul"),
            new(Number,   "1.", "번호 목록",    "번호가 붙는 목록",          "number 번호 목록 ol numbered"),
            new(Toggle,   "▸", "토글",         "접었다 펼 수 있는 목록",    "toggle 토글 접기"),
            new(Quote,    "❝", "인용",         "인용문",                    "quote 인용"),
            new(Callout,  "💡", "콜아웃",       "눈에 띄는 상자",            "callout 콜아웃 강조 상자"),
            new(Divider,  "—",  "구분선",       "가로줄",                    "divider 구분선 줄 hr"),
            new(Toc,      "☰",  "목차",         "이 페이지 제목들로 목차",    "toc 목차 차례 contents"),
            new(Code,     "</>", "코드",        "코드 조각",                 "code 코드"),
            new(Image,    "🖼", "그림",         "그림 파일이나 주소",        "image 그림 이미지 사진"),
            new(Table,    "▦", "표",           "간단한 표",                 "table 표 테이블"),
            new(Bookmark, "🔗", "북마크",       "웹 주소",                   "bookmark 북마크 링크 url"),
            new(PageLink, "📄", "페이지",       "이 안에 새 페이지",         "page 페이지 하위"),
            new("database", "🗃", "데이터베이스", "표·보드·달력으로 보는 목록", "database 데이터베이스 db 표 보드 달력"),
        };

        // ── 빈 페이지 템플릿 ──
        public record Template(string Icon, string Name, string Hint, Func<List<NoteBlock>> Make);
        static NoteBlock B(string type, string text = "", int level = 0) => new() { Type = type, Text = text, Level = level };
        public static readonly Template[] Templates =
        {
            new("✅", "할 일 목록", "오늘·이번 주 할 일", () => new()
            {
                B(H2, "오늘"), B(Todo), B(Todo), B(Todo),
                B(H2, "이번 주"), B(Todo), B(Todo),
                B(H2, "언젠가"), B(Todo),
            }),
            new("🗒", "회의·대화 메모", "날짜·이야기한 것·정한 것·할 일", () => new()
            {
                new NoteBlock { Type = Callout, Emoji = "📅", Text = DateTime.Today.ToString("yyyy년 M월 d일 (ddd)", CultureInfo.GetCultureInfo("ko-KR")) + " · 함께한 사람: " },
                B(H2, "이야기한 것"), B(Bullet),
                B(H2, "정한 것"), B(Bullet),
                B(H2, "할 일"), B(Todo),
            }),
            new("✈️", "여행 계획", "개요·날짜별 일정·준비물·예산", () =>
            {
                var t = new NoteBlock { Type = Table, Rows = { new() { "항목", "예상", "실제" }, new() { "숙소", "", "" }, new() { "교통", "", "" }, new() { "식비", "", "" } } };
                return new()
                {
                    new NoteBlock { Type = Callout, Emoji = "🧭", Text = "어디로 · 언제부터 언제까지 · 누구와" },
                    B(H2, "일정"), B(Toggle, "1일째"), B(Bullet, "", 1), B(Toggle, "2일째"), B(Bullet, "", 1),
                    B(H2, "준비물"), B(Todo, "여권·신분증"), B(Todo, "충전기"), B(Todo),
                    B(H2, "예산"), t,
                };
            }),
            new("🍳", "레시피", "재료·만드는 법·팁", () => new()
            {
                new NoteBlock { Type = Callout, Emoji = "⏱", Text = "몇 인분 · 걸리는 시간" },
                B(H2, "재료"), B(Bullet), B(Bullet),
                B(H2, "만드는 법"), B(Number), B(Number), B(Number),
                B(H2, "팁"), B(Text),
            }),
            new("📖", "독서 기록", "한 줄 느낌·좋았던 문장·생각", () => new()
            {
                new NoteBlock { Type = Callout, Emoji = "📚", Text = "지은이 · 읽은 날 · ★★★★☆" },
                B(H2, "한 줄 느낌"), B(Text),
                B(H2, "좋았던 문장"), B(Quote),
                B(H2, "생각"), B(Text),
            }),
            new("🗓", "주간 계획", "요일마다 할 일", () =>
            {
                var l = new List<NoteBlock> { B(Toc) };
                foreach (var d in new[] { "월", "화", "수", "목", "금", "토", "일" }) { l.Add(B(H3, d + "요일")); l.Add(B(Todo)); }
                return l;
            }),
        };

        public static IEnumerable<BlockKind> Filter(string q)
        {
            q = (q ?? "").Trim().ToLowerInvariant();
            return q == "" ? Kinds : Kinds.Where(k => k.Name.Replace(" ", "").Contains(q.Replace(" ", "")) || k.Keys.Contains(q));
        }

        public static bool IsTextual(string t) => t is not (Divider or Image or Table or PageLink or Toc);

        /// <summary>목차: 페이지의 제목 블록들 (단계 0·1·2)</summary>
        public static List<(NoteBlock Block, int Depth)> Headings(NotePage p)
        {
            var hs = p.Blocks.Where(b => b.Type is H1 or H2 or H3 && Inline.Plain(b.Text).Trim() != "")
                .Select(b => (b, b.Type == H1 ? 0 : b.Type == H2 ? 1 : 2)).ToList();
            var min = hs.Count == 0 ? 0 : hs.Min(h => h.Item2);   // 제일 큰 제목을 맨 앞으로
            return hs.Select(h => (h.b, h.Item2 - min)).ToList();
        }
        public static bool IsList(string t) => t is Todo or Bullet or Number or Toggle;

        // ═════════ 페이지 트리 ═════════
        public static IEnumerable<NotePage> Children(NoteData d, string parentId) =>
            d.Pages.Where(p => p.ParentId == parentId && !p.Trashed).OrderBy(p => p.Order).ThenBy(p => p.CreatedAt);

        public static NotePage? Find(NoteData d, string id) => id == "" ? null : d.Pages.FirstOrDefault(p => p.Id == id);

        public static bool IsRow(NoteData d, NotePage p) => Find(d, p.ParentId)?.IsDatabase == true;

        /// <summary>트리에 보이는 하위 페이지 (데이터베이스 행은 빼고)</summary>
        public static IEnumerable<NotePage> TreeChildren(NoteData d, string parentId)
        {
            var parent = Find(d, parentId);
            return parent?.IsDatabase == true ? Enumerable.Empty<NotePage>() : Children(d, parentId);
        }

        /// <summary>맨 위부터 이 페이지까지 (빵 부스러기)</summary>
        public static List<NotePage> PathOf(NoteData d, NotePage p)
        {
            var list = new List<NotePage>();
            var seen = new HashSet<string>();
            for (var cur = p; cur != null && seen.Add(cur.Id); cur = Find(d, cur.ParentId)) list.Insert(0, cur);
            return list;
        }

        public static string TitleOf(NotePage p) => p.Title.Trim() == "" ? "제목 없음" : p.Title;
        public static string IconOf(NotePage p) => p.Icon != "" ? p.Icon : p.IsDatabase ? "🗃" : p.Blocks.Count > 0 ? "📄" : "📃";

        public static NotePage NewPage(NoteData d, string parentId, string title = "")
        {
            var siblings = d.Pages.Where(x => x.ParentId == parentId).ToList();
            var p = new NotePage { ParentId = parentId, Title = title, Order = siblings.Count == 0 ? 0 : siblings.Max(x => x.Order) + 1 };
            var parent = Find(d, parentId);
            if (parent is { IsDatabase: false })
                parent.Blocks.Add(new NoteBlock { Type = PageLink, PageId = p.Id });
            d.Pages.Add(p);
            return p;
        }

        public static NotePage NewDatabase(NoteData d, string parentId, string title = "")
        {
            var p = NewPage(d, parentId, title);
            p.IsDatabase = true;
            p.Icon = "";
            var status = new NoteProp { Name = "상태", Type = PSelect, Options = { "할 일", "하는 중", "다 함" } };
            var date = new NoteProp { Name = "날짜", Type = PDate };
            var tags = new NoteProp { Name = "태그", Type = PMulti };
            p.Props.AddRange(new[] { status, date, tags });
            p.Views.Add(new NoteView { Name = "표", Kind = VTable });
            p.Views.Add(new NoteView { Name = "보드", Kind = VBoard, GroupBy = status.Id });
            p.Views.Add(new NoteView { Name = "달력", Kind = VCalendar, DateProp = date.Id });
            return p;
        }

        /// <summary>이 페이지와 그 아래 모든 페이지</summary>
        public static List<NotePage> Descendants(NoteData d, NotePage p)
        {
            var all = new List<NotePage>();
            var stack = new Stack<NotePage>(); stack.Push(p);
            var seen = new HashSet<string>();
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (!seen.Add(cur.Id)) continue;
                all.Add(cur);
                foreach (var c in d.Pages.Where(x => x.ParentId == cur.Id)) stack.Push(c);
            }
            return all;
        }

        /// <summary>휴지통으로 (하위 페이지도). 되살리기용으로 넣은 페이지들 돌려줌</summary>
        public static List<NotePage> Trash(NoteData d, NotePage p)
        {
            var list = Descendants(d, p).Where(x => !x.Trashed).ToList();
            foreach (var x in list) { x.Trashed = true; x.UpdatedAt = DateTime.Now; }
            return list;
        }

        public static void Restore(NoteData d, NotePage p)
        {
            foreach (var x in Descendants(d, p)) x.Trashed = false;
            // 부모가 없어졌거나 휴지통이면 맨 위로
            for (var cur = Find(d, p.ParentId); cur != null; cur = Find(d, cur.ParentId))
                if (cur.Trashed) { p.ParentId = ""; break; }
            if (p.ParentId != "" && Find(d, p.ParentId) == null) p.ParentId = "";
        }

        /// <summary>완전히 지우기 (휴지통에서)</summary>
        public static void Purge(NoteData d, NotePage p)
        {
            var ids = Descendants(d, p).Select(x => x.Id).ToHashSet();
            d.Pages.RemoveAll(x => ids.Contains(x.Id));
            foreach (var id in ids) NoteHistory.Delete(id);
            foreach (var x in d.Pages) x.Blocks.RemoveAll(b => b.Type == PageLink && ids.Contains(b.PageId));
        }

        /// <summary>다른 페이지 아래로 옮기기 (자기 아래로는 못 옮김)</summary>
        public static bool Move(NoteData d, NotePage p, string newParentId)
        {
            if (newParentId == p.ParentId) return false;
            if (newParentId != "" && Descendants(d, p).Any(x => x.Id == newParentId)) return false;
            if (Find(d, p.ParentId) is { } oldParent) oldParent.Blocks.RemoveAll(b => b.Type == PageLink && b.PageId == p.Id);
            p.ParentId = newParentId;
            var siblings = d.Pages.Where(x => x.ParentId == newParentId && x.Id != p.Id).ToList();
            p.Order = siblings.Count == 0 ? 0 : siblings.Max(x => x.Order) + 1;
            if (Find(d, newParentId) is { IsDatabase: false } np && !np.Blocks.Any(b => b.PageId == p.Id))
                np.Blocks.Add(new NoteBlock { Type = PageLink, PageId = p.Id });
            return true;
        }

        /// <summary>같은 부모 안에서 target 앞(또는 뒤)으로</summary>
        public static void Reorder(NoteData d, NotePage p, NotePage target, bool after)
        {
            if (p.ParentId != target.ParentId) Move(d, p, target.ParentId);
            var list = Children(d, target.ParentId).Where(x => x.Id != p.Id).ToList();
            var i = list.IndexOf(target);
            list.Insert(Math.Clamp(after ? i + 1 : i, 0, list.Count), p);
            for (int k = 0; k < list.Count; k++) list[k].Order = k;
        }

        /// <summary>페이지 복제 (하위 페이지 포함, 노션 연결은 끊음)</summary>
        public static NotePage Duplicate(NoteData d, NotePage p)
        {
            var map = new Dictionary<string, string>();
            var src = Descendants(d, p);
            foreach (var x in src) map[x.Id] = NewId();
            NotePage? top = null;
            foreach (var x in src)
            {
                var c = Clone(x);
                c.Id = map[x.Id];
                c.ParentId = map.TryGetValue(x.ParentId, out var np) ? np : x.ParentId;
                c.NotionId = ""; c.NotionUrl = ""; c.NotionSynced = null; c.NotionDeleted.Clear();
                c.CreatedAt = c.UpdatedAt = DateTime.Now;
                foreach (var b in c.Blocks)
                {
                    b.Id = NewId(); b.NotionId = ""; b.NotionHash = "";
                    if (b.Type == PageLink && map.TryGetValue(b.PageId, out var nb)) b.PageId = nb;
                }
                if (x == p) { c.Title = TitleOf(p) + " (사본)"; c.Order = p.Order + 0.5; top = c; }
                d.Pages.Add(c);
            }
            if (Find(d, p.ParentId) is { IsDatabase: false } parent)
            {
                var i = parent.Blocks.FindIndex(b => b.PageId == p.Id);
                parent.Blocks.Insert(i < 0 ? parent.Blocks.Count : i + 1, new NoteBlock { Type = PageLink, PageId = top!.Id });
            }
            return top!;
        }

        public static T Clone<T>(T x) => System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(x))!;

        /// <summary>제목·본문 검색 (휴지통 빼고)</summary>
        public static List<(NotePage Page, string Snippet)> Search(NoteData d, string q, int max = 50)
        {
            q = (q ?? "").Trim();
            var res = new List<(NotePage, string)>();
            if (q == "") return res;
            foreach (var p in d.Pages.Where(x => !x.Trashed).OrderByDescending(x => x.UpdatedAt))
            {
                if (p.Title.Contains(q, StringComparison.OrdinalIgnoreCase)) { res.Add((p, "")); }
                else
                {
                    var hit = p.Blocks.Select(b => b.Text).Concat(p.Values.Values).FirstOrDefault(t => t.Contains(q, StringComparison.OrdinalIgnoreCase));
                    if (hit == null) continue;
                    var i = hit.IndexOf(q, StringComparison.OrdinalIgnoreCase);
                    var s = Math.Max(0, i - 20);
                    res.Add((p, (s > 0 ? "…" : "") + Inline.Plain(hit.Substring(s, Math.Min(hit.Length - s, 60))).Replace("\n", " ")));
                }
                if (res.Count >= max) break;
            }
            return res;
        }

        // ═════════ 블록 ═════════
        /// <summary>번호 목록 번호 (같은 들여쓰기에서 이어지는 번호 블록끼리 1부터)</summary>
        public static int NumberOf(IList<NoteBlock> blocks, int index)
        {
            var b = blocks[index];
            int n = 1;
            for (int i = index - 1; i >= 0; i--)
            {
                var x = blocks[i];
                if (x.Level > b.Level) continue;
                if (x.Level < b.Level || x.Type != Number) break;
                n++;
            }
            return n;
        }

        /// <summary>접힌 토글 아래라서 안 보이는 블록인지</summary>
        public static bool[] Hidden(IList<NoteBlock> blocks)
        {
            var hide = new bool[blocks.Count];
            int hideBelow = int.MaxValue;   // 이 Level보다 깊으면 숨김
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.Level <= hideBelow) hideBelow = int.MaxValue;
                if (b.Level > hideBelow) { hide[i] = true; continue; }
                if (b.Type == Toggle && b.Collapsed) hideBelow = b.Level;
            }
            return hide;
        }

        /// <summary>블록과 그 하위 블록(더 깊은 Level이 이어지는 것)의 개수</summary>
        public static int SubtreeCount(IList<NoteBlock> blocks, int index)
        {
            int n = 1;
            for (int i = index + 1; i < blocks.Count && blocks[i].Level > blocks[index].Level; i++) n++;
            return n;
        }

        /// <summary>블록 묶음(하위 포함)을 to 자리로 옮김. to는 옮기기 전 목록 기준 '이 앞에' 위치</summary>
        public static void MoveBlock(List<NoteBlock> blocks, int from, int to)
        {
            int n = SubtreeCount(blocks, from);
            if (to >= from && to <= from + n) return;
            var chunk = blocks.GetRange(from, n);
            blocks.RemoveRange(from, n);
            if (to > from) to -= n;
            to = Math.Clamp(to, 0, blocks.Count);
            // 새 자리 앞 블록에 맞춰 들여쓰기 (앞 블록보다 한 단계 넘게 깊어지지 않게)
            int maxLevel = to == 0 ? 0 : blocks[to - 1].Level + (CanHaveChildren(blocks[to - 1]) ? 1 : 0);
            int shift = Math.Min(chunk[0].Level, maxLevel) - chunk[0].Level;
            foreach (var c in chunk) c.Level = Math.Max(0, c.Level + shift);
            blocks.InsertRange(to, chunk);
        }

        public static bool CanHaveChildren(NoteBlock b) => b.Type is Toggle or Bullet or Number or Todo or Quote or Callout or Text;

        /// <summary>Tab: 앞 블록 아래로 들여쓰기 (하위 블록도 같이)</summary>
        public static bool Indent(List<NoteBlock> blocks, int i, int delta)
        {
            if (delta > 0 && (i == 0 || blocks[i].Level > blocks[i - 1].Level)) return false;
            if (delta < 0 && blocks[i].Level == 0) return false;
            int n = SubtreeCount(blocks, i);
            for (int k = i; k < i + n; k++) blocks[k].Level = Math.Max(0, blocks[k].Level + delta);
            return true;
        }

        /// <summary>블록 지우기 (하위 블록은 한 단계 올림). 노션 블록이면 보낼 때 지우게 기억</summary>
        public static void RemoveBlock(NotePage p, int i)
        {
            var b = p.Blocks[i];
            for (int k = i + 1; k < p.Blocks.Count && p.Blocks[k].Level > b.Level; k++) p.Blocks[k].Level--;
            p.Blocks.RemoveAt(i);
            if (b.NotionId != "" && !p.NotionDeleted.Contains(b.NotionId)) p.NotionDeleted.Add(b.NotionId);
        }

        /// <summary>
        /// 글 맨 앞에 마크다운 줄임말을 쓰면 블록 종류를 바꿈 ("# " → 제목1, "- " → 글머리, "[] " → 할 일, "1. " → 번호, "> " → 인용, "``` " → 코드, "---" → 구분선).
        /// 바꿨으면 남은 글을 돌려줌
        /// </summary>
        public static string? Shortcut(NoteBlock b, string text)
        {
            if (b.Type is Code) return null;
            (string prefix, string type)[] map =
            {
                ("### ", H3), ("## ", H2), ("# ", H1), ("[] ", Todo), ("[ ] ", Todo), ("[x] ", Todo), ("- ", Bullet), ("* ", Bullet), ("+ ", Bullet),
                ("1. ", Number), ("> ", Toggle), ("\" ", Quote), ("| ", Quote), ("``` ", Code), ("```", Code), ("! ", Callout),
            };
            if (text == "---" || text == "***") { b.Type = Divider; return ""; }
            foreach (var (prefix, type) in map)
            {
                if (!text.StartsWith(prefix)) continue;
                if (prefix == "```" && text != "```") continue;
                if (b.Type == type) return null;
                b.Type = type;
                if (prefix == "[x] ") b.Checked = true;
                if (type == Callout && b.Emoji == "") b.Emoji = "💡";
                return text[prefix.Length..];
            }
            return null;
        }

        /// <summary>Enter로 새 블록을 만들 때의 종류 (목록은 이어서, 제목·인용 등은 글로)</summary>
        public static string NextType(string t) => t is Todo or Bullet or Number ? t : Text;

        public static string Placeholder(NoteBlock b) => b.Type switch
        {
            H1 => "제목 1", H2 => "제목 2", H3 => "제목 3", Todo => "할 일", Bullet or Number => "목록", Toggle => "토글",
            Quote => "인용", Callout => "콜아웃 내용", Code => "코드", Bookmark => "웹 주소를 붙여 넣으세요",
            _ => "글을 쓰거나 '/'로 블록 넣기",
        };

        /// <summary>노션 색 이름 → (글자색, 배경색)</summary>
        public static (string Fg, string Bg) ColorOf(string name) => (name ?? "").Replace("_background", "") switch
        {
            "gray"   => ("#787774", "#F1F1EF"),
            "brown"  => ("#9F6B53", "#F4EEEE"),
            "orange" => ("#D9730D", "#FBECDD"),
            "yellow" => ("#CB912F", "#FBF3DB"),
            "green"  => ("#448361", "#EDF3EC"),
            "blue"   => ("#337EA9", "#E7F3F8"),
            "purple" => ("#9065B0", "#F6F3F9"),
            "pink"   => ("#C14C8A", "#FAF1F5"),
            "red"    => ("#D44C47", "#FDEBEC"),
            _        => ("#37352F", "#F1F1EF"),
        };
        public static readonly string[] ColorNames = { "", "gray", "brown", "orange", "yellow", "green", "blue", "purple", "pink", "red" };
        public static string ColorLabel(string c) => c switch
        {
            "gray" => "회색", "brown" => "갈색", "orange" => "주황", "yellow" => "노랑", "green" => "초록", "blue" => "파랑",
            "purple" => "보라", "pink" => "분홍", "red" => "빨강", _ => "기본",
        };
        /// <summary>선택 항목 색 (이름으로 늘 같은 색)</summary>
        public static string OptionColor(string option) =>
            string.IsNullOrEmpty(option) ? "#F1F1EF" : ColorOf(NameColor(option)).Bg;

        /// <summary>글마다 늘 같은 노션 색 이름</summary>
        public static string NameColor(string text)
        {
            int h = 0; foreach (var c in text ?? "") h = unchecked(h * 31 + c);
            return ColorNames[1 + Math.Abs(h % (ColorNames.Length - 1))];
        }

        public static void Touch(NotePage p) => p.UpdatedAt = DateTime.Now;

        /// <summary>이 페이지를 언급(@)한 다른 페이지들 (백링크)</summary>
        public static List<NotePage> Backlinks(NoteData d, NotePage p)
        {
            var key = "(page:" + p.Id + ")";
            return d.Pages.Where(x => !x.Trashed && x.Id != p.Id && x.Blocks.Any(b => b.Text.Contains(key) || b.Rows.Any(r => r.Any(c => c.Contains(key))))).ToList();
        }

        /// <summary>댓글 달기 (작성자: 설정의 '나')</summary>
        public static NoteComment AddComment(NotePage p, string text)
        {
            string who;
            try { who = HomeManager.Core.Sync.ChangeLog.Who() ?? ""; } catch { who = ""; }
            var c = new NoteComment { Who = who == "" ? "나" : who, Text = text.Trim() };
            p.Comments.Add(c);
            Touch(p);
            return c;
        }

        /// <summary>"방금 · 5분 전 · 오늘 14:30 · 어제 · 12월 3일"</summary>
        public static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "방금";
            if (d.TotalHours < 1) return $"{(int)d.TotalMinutes}분 전";
            if (t.Date == DateTime.Today) return t.ToString("오늘 HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return t.ToString("어제 HH:mm");
            return t.Year == DateTime.Today.Year ? t.ToString("M월 d일 HH:mm") : t.ToString("yyyy년 M월 d일");
        }

        /// <summary>표 블록의 칸 수 맞추기</summary>
        public static void EnsureTable(NoteBlock b, int rows = 3, int cols = 3)
        {
            if (b.Rows.Count == 0) for (int r = 0; r < rows; r++) b.Rows.Add(Enumerable.Repeat("", cols).ToList());
            int w = b.Rows.Max(r => r.Count);
            foreach (var r in b.Rows) while (r.Count < w) r.Add("");
        }

        // ═════════ 데이터베이스 ═════════
        public static IEnumerable<NotePage> RowsOf(NoteData d, NotePage db) => Children(d, db.Id);

        public static string Value(NotePage row, string propId) =>
            propId == "title" ? row.Title
            : _calc.TryGetValue(row, out var c) && c.TryGetValue(propId, out var cv) ? cv
            : row.Values.TryGetValue(propId, out var v) ? v : "";

        /// <summary>계산되는 속성 (직접 못 고침)</summary>
        public static bool IsComputed(string t) => t is PCreated or PEdited or PFormula or PRollup;

        // 계산한 값 (저장 안 함): 행 → 속성 Id → 값
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NotePage, Dictionary<string, string>> _calc = new();
        static NoteData? _data;   // 관계형 이름 보여 줄 때 씀 (마지막으로 계산한 데이터)

        /// <summary>데이터베이스의 만든 때·고친 때·수식·롤업 값을 계산해 둠 (보여 주기·거르기·정렬 전에)</summary>
        public static void Compute(NoteData d, NotePage db) => Compute(d, db, new HashSet<string>());

        static void Compute(NoteData d, NotePage db, HashSet<string> busy)
        {
            _data = d;
            if (!busy.Add(db.Id)) return;   // 서로 잇는 데이터베이스 → 한 번만
            if (!db.Props.Any(p => IsComputed(p.Type))) return;
            // 롤업이 잇는 저쪽 데이터베이스 먼저
            foreach (var p in db.Props.Where(p => p.Type == PRollup))
                if (db.Props.FirstOrDefault(r => r.Id == p.RollupRelation) is { } rel && Find(d, rel.RelationDb) is { IsDatabase: true } other) Compute(d, other, busy);
            foreach (var row in RowsOf(d, db))
            {
                var c = _calc.GetValue(row, _ => new());
                c.Clear();
                foreach (var p in db.Props)
                {
                    switch (p.Type)
                    {
                        case PCreated: c[p.Id] = FormatDate(TrimSec(row.CreatedAt)); break;
                        case PEdited: c[p.Id] = FormatDate(TrimSec(row.UpdatedAt)); break;
                        case PRollup:
                            if (db.Props.FirstOrDefault(r => r.Id == p.RollupRelation) is { Type: PRelation } rel && Find(d, rel.RelationDb) is { } odb)
                            {
                                var target = Multi(Value(row, rel.Id)).Select(id => Find(d, id)).Where(x => x != null && !x.Trashed).Cast<NotePage>().ToList();
                                var tp = p.RollupProp == "title" ? null : odb.Props.FirstOrDefault(x => x.Id == p.RollupProp);
                                c[p.Id] = Calc(tp, target.Select(t => Value(t, p.RollupProp == "" ? "title" : p.RollupProp)).ToList(), p.RollupFn, d);
                            }
                            break;
                        case PFormula:
                            if (p.Formula.Trim() != "") c[p.Id] = NoteFormula.Run(p.Formula, d, db, row);
                            break;
                    }
                }
            }
        }
        static DateTime TrimSec(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);

        /// <summary>표 아래 계산·롤업 계산 이름</summary>
        public static readonly string[] CalcFns = { "없음", "개수", "값 있음", "비어 있음", "값 있음 %", "다른 값 개수", "합계", "평균", "중앙값", "최소", "최대", "범위", "체크 %", "가장 이른 날", "가장 늦은 날", "목록" };

        /// <summary>값들을 계산 (표 아래 줄·롤업)</summary>
        public static string Calc(NoteProp? p, List<string> vals, string fn, NoteData? d = null)
        {
            bool Filled(string v) => p?.Type == PCheck ? v == "true" : !string.IsNullOrWhiteSpace(v);
            var nums = vals.Select(Num).Where(n => n != null).Select(n => n!.Value).ToList();
            var dates = vals.Select(DateOf).Where(x => x != null).Select(x => x!.Value).ToList();
            string N(decimal n) => n.ToString("#,0.##", CultureInfo.InvariantCulture);
            switch (fn)
            {
                case "개수": return vals.Count.ToString();
                case "값 있음": return vals.Count(Filled).ToString();
                case "비어 있음": return vals.Count(v => !Filled(v)).ToString();
                case "값 있음 %": return vals.Count == 0 ? "0%" : $"{Math.Round(100.0 * vals.Count(Filled) / vals.Count)}%";
                case "체크 %": return vals.Count == 0 ? "0%" : $"{Math.Round(100.0 * vals.Count(v => v == "true") / vals.Count)}%";
                case "다른 값 개수": return vals.SelectMany(v => p?.Type == PMulti ? Multi(v) : new() { v.Trim() }).Where(v => v != "").Distinct().Count().ToString();
                case "합계": return nums.Count == 0 ? "" : N(nums.Sum());
                case "평균": return nums.Count == 0 ? "" : N(Math.Round(nums.Average(), 2));
                case "중앙값":
                    if (nums.Count == 0) return "";
                    var o = nums.OrderBy(x => x).ToList();
                    return N(o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2);
                case "최소": return nums.Count == 0 ? "" : N(nums.Min());
                case "최대": return nums.Count == 0 ? "" : N(nums.Max());
                case "범위": return nums.Count == 0 ? "" : N(nums.Max() - nums.Min());
                case "가장 이른 날": return dates.Count == 0 ? "" : FormatDate(dates.Min());
                case "가장 늦은 날": return dates.Count == 0 ? "" : FormatDate(dates.Max());
                case "목록": return string.Join(", ", vals.Where(v => v != "").Select(v => p == null ? v : Display(p, v)));
                default: return "";
            }
        }

        /// <summary>계산 이름이 이 속성 종류에 맞는지</summary>
        public static bool CalcFits(string fn, string? type) => fn switch
        {
            "합계" or "평균" or "중앙값" or "최소" or "최대" or "범위" => type is PNumber or PFormula or PRollup,
            "체크 %" => type == PCheck,
            "가장 이른 날" or "가장 늦은 날" => type is PDate or PCreated or PEdited,
            _ => true,
        };

        /// <summary>관계형 값(행 Id들) → 이름들</summary>
        public static List<NotePage> RelatedRows(NoteData d, string v) =>
            Multi(v).Select(id => Find(d, id)).Where(x => x != null && !x.Trashed).Cast<NotePage>().ToList();

        public static void SetValue(NotePage row, string propId, string value)
        {
            if (propId == "title") row.Title = value;
            else if (string.IsNullOrEmpty(value)) row.Values.Remove(propId);
            else row.Values[propId] = value;
            row.UpdatedAt = DateTime.Now;
        }

        public static List<string> Multi(string v) =>
            (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        public static string PropTypeName(string t) => t switch
        {
            PNumber => "숫자", PSelect => "선택", PMulti => "다중 선택", PDate => "날짜", PCheck => "체크", PUrl => "주소",
            PEmail => "이메일", PPhone => "전화", PCreated => "만든 때", PEdited => "고친 때", PFormula => "수식", PRelation => "관계형", PRollup => "롤업", _ => "글",
        };
        public static string PropTypeIcon(string t) => t switch
        {
            PNumber => "#", PSelect => "▾", PMulti => "☰", PDate => "📅", PCheck => "☑", PUrl => "🔗",
            PEmail => "@", PPhone => "☎", PCreated => "🕓", PEdited => "🕓", PFormula => "Σ", PRelation => "↗", PRollup => "🔍", _ => "≡",
        };
        public static readonly string[] PropTypes = { PText, PNumber, PSelect, PMulti, PDate, PCheck, PUrl, PEmail, PPhone, PFormula, PRelation, PRollup, PCreated, PEdited };
        public static readonly string[] FilterOps = { "포함", "같음", "다름", "비어 있음", "안 비어 있음", "이상", "이하" };

        public static DateTime? DateOf(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var s = v.Split('→')[0].Trim();
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
                 : DateTime.TryParse(s, out d) ? d : null;
        }

        /// <summary>날짜 값의 끝 ("시작 → 끝"이면 끝, 아니면 시작)</summary>
        public static DateTime? EndOf(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            var parts = v.Split('→');
            return parts.Length > 1 && DateOf(parts[1]) is { } e ? e : DateOf(parts[0]);
        }

        /// <summary>날짜 값을 며칠 옮기기 (시작·끝 같이, 시간은 그대로)</summary>
        public static string ShiftDate(string v, int days) => string.Join(" → ", v.Split('→').Select(s =>
            DateOf(s) is { } d ? FormatDate(d.AddDays(days)) : s.Trim()));

        /// <summary>날짜 값 만들기 (끝이 시작과 같으면 하나만)</summary>
        public static string RangeText(DateTime start, DateTime end) =>
            end.Date <= start.Date ? FormatDate(start) : $"{FormatDate(start)} → {FormatDate(end)}";

        public static string FormatDate(DateTime d) => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd") : d.ToString("yyyy-MM-dd HH:mm");

        public static decimal? Num(string v) => decimal.TryParse((v ?? "").Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : null;

        public static bool Match(NotePage row, NoteView v, NotePage db)
        {
            if (v.FilterProp == "") return true;
            var val = Value(row, v.FilterProp);
            var want = v.FilterValue ?? "";
            var type = db.Props.FirstOrDefault(p => p.Id == v.FilterProp)?.Type ?? PText;
            if (type == PRelation) val = RelTitles(val);
            switch (v.FilterOp)
            {
                case "비어 있음": return string.IsNullOrWhiteSpace(val) || (type == PCheck && val != "true");
                case "안 비어 있음": return !string.IsNullOrWhiteSpace(val) && !(type == PCheck && val != "true");
                case "같음": return type == PMulti ? Multi(val).Contains(want, StringComparer.OrdinalIgnoreCase) : string.Equals(val.Trim(), want.Trim(), StringComparison.OrdinalIgnoreCase);
                case "다름": return type == PMulti ? !Multi(val).Contains(want, StringComparer.OrdinalIgnoreCase) : !string.Equals(val.Trim(), want.Trim(), StringComparison.OrdinalIgnoreCase);
                case "이상":
                case "이하":
                    int c;
                    if (type is PDate or PCreated or PEdited && DateOf(val) is { } a && DateOf(want) is { } b) c = a.CompareTo(b);
                    else if (Num(val) is { } x && Num(want) is { } y) c = x.CompareTo(y);
                    else return false;
                    return v.FilterOp == "이상" ? c >= 0 : c <= 0;
                default: return want == "" || val.Contains(want, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static List<NotePage> Query(NoteData d, NotePage db, NoteView v)
        {
            Compute(d, db);
            var rows = RowsOf(d, db).Where(r => Match(r, v, db)).ToList();
            if (v.SortProp != "")
            {
                var type = v.SortProp == "title" ? PText : db.Props.FirstOrDefault(p => p.Id == v.SortProp)?.Type ?? PText;
                Comparison<NotePage> cmp = (a, b) =>
                {
                    var x = Value(a, v.SortProp); var y = Value(b, v.SortProp);
                    if (x == "" && y != "") return 1;   // 빈 값은 늘 뒤로
                    if (y == "" && x != "") return -1;
                    int c = type switch
                    {
                        PNumber or PRollup or PFormula when Num(x) is { } nx && Num(y) is { } ny => nx.CompareTo(ny),
                        PDate or PCreated or PEdited => Nullable.Compare(DateOf(x), DateOf(y)),
                        PRelation => string.Compare(RelTitles(x), RelTitles(y), StringComparison.CurrentCulture),
                        PSelect => IndexOfOption(db, v.SortProp, x).CompareTo(IndexOfOption(db, v.SortProp, y)),
                        _ => string.Compare(x, y, StringComparison.CurrentCulture),
                    };
                    return v.SortDesc ? -c : c;
                };
                rows.Sort(cmp);
            }
            return rows;
        }

        static int IndexOfOption(NotePage db, string propId, string v) =>
            db.Props.FirstOrDefault(p => p.Id == propId)?.Options.IndexOf(v) is int i and >= 0 ? i : int.MaxValue;

        /// <summary>보드: 묶음 이름 순서 (선택 항목 순서 + 값 없음)</summary>
        public static List<(string Group, List<NotePage> Rows)> Board(NoteData d, NotePage db, NoteView v)
        {
            var prop = db.Props.FirstOrDefault(p => p.Id == v.GroupBy) ?? db.Props.FirstOrDefault(p => p.Type is PSelect or PMulti or PCheck);
            var rows = Query(d, db, v);
            if (prop == null) return new() { ("전체", rows) };
            if (prop.Type == PCheck)
                return new() { ("☐ 안 함", rows.Where(r => Value(r, prop.Id) != "true").ToList()), ("☑ 함", rows.Where(r => Value(r, prop.Id) == "true").ToList()) };
            var groups = new List<(string, List<NotePage>)>();
            var opts = prop.Options.ToList();
            foreach (var r in rows)
                foreach (var o in prop.Type == PMulti ? Multi(Value(r, prop.Id)) : new() { Value(r, prop.Id) })
                    if (o != "" && !opts.Contains(o)) opts.Add(o);
            groups.Add(($"{prop.Name} 없음", rows.Where(r => Value(r, prop.Id).Trim() == "").ToList()));
            foreach (var o in opts)
                groups.Add((o, rows.Where(r => prop.Type == PMulti ? Multi(Value(r, prop.Id)).Contains(o) : Value(r, prop.Id) == o).ToList()));
            return groups;
        }

        public static NoteProp? GroupProp(NotePage db, NoteView v) =>
            db.Props.FirstOrDefault(p => p.Id == v.GroupBy) ?? db.Props.FirstOrDefault(p => p.Type is PSelect or PMulti or PCheck);
        public static NoteProp? DateProp(NotePage db, NoteView v) =>
            db.Props.FirstOrDefault(p => p.Id == v.DateProp) ?? db.Props.FirstOrDefault(p => p.Type == PDate);

        /// <summary>행을 보드의 다른 묶음으로 옮김</summary>
        public static void SetGroup(NotePage db, NoteView v, NotePage row, string group)
        {
            var prop = GroupProp(db, v);
            if (prop == null) return;
            if (prop.Type == PCheck) { SetValue(row, prop.Id, group.Contains("☑") ? "true" : ""); return; }
            SetValue(row, prop.Id, group == $"{prop.Name} 없음" ? "" : group);
        }

        public static NotePage AddRow(NoteData d, NotePage db, NoteView? v = null, string title = "")
        {
            var row = NewPage(d, db.Id, title);
            // 거르기가 '같음'이면 새 행에 그 값을 넣어 줌 (방금 만든 행이 안 보이면 헷갈림)
            if (v is { FilterOp: "같음" } && v.FilterProp is { Length: > 0 } fp && fp != "title") SetValue(row, fp, v.FilterValue);
            return row;
        }

        /// <summary>갤러리 카드 그림: 행의 표지, 없으면 본문 첫 그림</summary>
        public static string CardImage(NotePage row) =>
            row.Cover != "" && !row.Cover.StartsWith("#") ? row.Cover : row.Blocks.FirstOrDefault(b => b.Type == Image && b.Url != "")?.Url ?? "";

        static string RelTitles(string v) => _data == null ? v : string.Join(", ", RelatedRows(_data, v).Select(TitleOf));

        /// <summary>값 표시 글 (숫자 쉼표, 체크 표시, 날짜, 관계형 이름)</summary>
        public static string Display(NoteProp p, string v)
        {
            if (v == "") return "";
            return p.Type switch
            {
                PCheck => v == "true" ? "☑" : "☐",
                PNumber => Num(v) is { } n ? n.ToString("#,0.##", CultureInfo.InvariantCulture) : v,
                PFormula or PRollup when Num(v) is { } fn => fn.ToString("#,0.##", CultureInfo.InvariantCulture),
                PRelation => RelTitles(v),
                PDate or PCreated or PEdited => string.Join(" → ", v.Split('→').Select(s => DateOf(s) is { } dd ? (dd.TimeOfDay == TimeSpan.Zero ? dd.ToString("yyyy년 M월 d일") : dd.ToString("yyyy년 M월 d일 HH:mm")) : s.Trim())),
                _ => v,
            };
        }

        // ═════════ 마크다운으로 내보내기 (복사·공유용) ═════════
        public static string ToMarkdown(NoteData d, NotePage p)
        {
            var sb = new StringBuilder();
            sb.Append("# ").Append(p.Icon == "" ? "" : p.Icon + " ").AppendLine(TitleOf(p)).AppendLine();
            for (int i = 0; i < p.Blocks.Count; i++)
            {
                var b = p.Blocks[i];
                var ind = new string(' ', b.Level * 4);
                switch (b.Type)
                {
                    case H1: sb.AppendLine($"{ind}# {b.Text}"); break;   // 노션 내보내기와 같게 (다시 가져와도 단계 그대로)
                    case H2: sb.AppendLine($"{ind}## {b.Text}"); break;
                    case H3: sb.AppendLine($"{ind}### {b.Text}"); break;
                    case Todo: sb.AppendLine($"{ind}- [{(b.Checked ? "x" : " ")}] {b.Text}"); break;
                    case Bullet: case Toggle: sb.AppendLine($"{ind}- {b.Text}"); break;
                    case Number: sb.AppendLine($"{ind}{NumberOf(p.Blocks, i)}. {b.Text}"); break;
                    case Quote: sb.AppendLine($"{ind}> {b.Text.Replace("\n", "\n" + ind + "> ")}"); break;
                    case Callout: sb.AppendLine($"{ind}> {b.Emoji} {b.Text.Replace("\n", "\n" + ind + "> ")}"); break;
                    case Divider: sb.AppendLine($"{ind}---"); break;
                    case Toc:
                        foreach (var (h, dep) in Headings(p)) sb.AppendLine($"{ind}{new string(' ', dep * 2)}- {Inline.Plain(h.Text)}");
                        break;
                    case Code: sb.AppendLine($"{ind}```{b.Lang}").AppendLine(b.Text).AppendLine($"{ind}```"); break;
                    case Image: sb.AppendLine($"{ind}![{b.Text}]({b.Url})"); break;
                    case Bookmark: sb.AppendLine($"{ind}[{(b.Text == "" ? b.Url : b.Text)}]({b.Url})"); break;
                    case PageLink: sb.AppendLine($"{ind}📄 {(Find(d, b.PageId) is { } c ? TitleOf(c) : "(없는 페이지)")}"); break;
                    case Table:
                        for (int r = 0; r < b.Rows.Count; r++)
                        {
                            sb.AppendLine(ind + "| " + string.Join(" | ", b.Rows[r].Select(c => c.Replace("|", "\\|").Replace("\n", " "))) + " |");
                            if (r == 0) sb.AppendLine(ind + "|" + string.Concat(b.Rows[r].Select(_ => " --- |")));
                        }
                        break;
                    default: sb.AppendLine(ind + b.Text); break;
                }
                if (b.Type is H1 or H2 or H3 or Text or Divider or Code or Image or Table or Quote or Callout) sb.AppendLine();
            }
            if (p.IsDatabase)
            {
                var props = p.Props;
                sb.AppendLine("| 이름 | " + string.Join(" | ", props.Select(x => x.Name)) + " |");
                sb.AppendLine("| --- |" + string.Concat(props.Select(_ => " --- |")));
                foreach (var r in RowsOf(d, p))
                    sb.AppendLine("| " + TitleOf(r) + " | " + string.Join(" | ", props.Select(x => Display(x, Value(r, x.Id)).Replace("|", "\\|"))) + " |");
            }
            return sb.ToString();
        }

        /// <summary>처음 열었을 때 보여 줄 안내 페이지</summary>
        public static void EnsureWelcome(NoteData d)
        {
            if (d.Pages.Count > 0) return;
            var p = NewPage(d, "", "노트 시작하기");
            p.Icon = "👋";
            p.Blocks.AddRange(new[]
            {
                new NoteBlock { Type = Callout, Emoji = "💡", Text = "노션처럼 쓰는 우리 노트예요. 글을 쓰다가 **/** 를 누르면 블록을 넣을 수 있어요." },
                new NoteBlock { Type = H2, Text = "이렇게 써요" },
                new NoteBlock { Type = Todo, Text = "줄 맨 앞에 `# ` 를 쓰면 제목, `- ` 는 글머리표, `[] ` 는 할 일" },
                new NoteBlock { Type = Todo, Text = "왼쪽 ⋮⋮ 손잡이를 끌어 순서 바꾸기" },
                new NoteBlock { Type = Todo, Text = "Tab 으로 들여쓰기, Shift+Tab 으로 내어쓰기" },
                new NoteBlock { Type = Toggle, Text = "노션에서 가져오기" },
                new NoteBlock { Type = Bullet, Level = 1, Text = "노션 → 설정 → 내보내기(Markdown & CSV) 로 받은 zip 파일을 '가져오기'에서 열면 그대로 들어와요" },
                new NoteBlock { Type = Bullet, Level = 1, Text = "노션 통합 토큰을 넣으면 페이지를 바로 받아 오고, 고친 내용을 노션으로 다시 보낼 수 있어요" },
                new NoteBlock { Type = Divider },
                new NoteBlock { Type = Text, Text = "*이 페이지는 지워도 돼요.*" },
            });
        }
    }

    /// <summary>글 안의 꾸밈 (굵게·기울임·코드·취소선·링크) — 마크다운 비슷한 표시로 저장</summary>
    public static class Inline
    {
        public record Span(string Text, bool Bold = false, bool Italic = false, bool Code = false, bool Strike = false, string Link = "", bool Underline = false, string Color = "");

        static readonly Regex Tok = new(@"(\*\*(?<b>.+?)\*\*)|(~~(?<s>.+?)~~)|(`(?<c>[^`]+)`)|(\[(?<lt>[^\]]+)\]\((?<lu>[^)\s]+)\))|(<u>(?<u>.+?)</u>)|((?<![\*\w])\*(?<i>[^*\s][^*]*?)\*(?!\*))|((?<![\w])_(?<i2>[^_\s][^_]*?)_(?![\w]))", RegexOptions.Compiled | RegexOptions.Singleline);

        /// <summary>글 → 꾸밈 조각들 (안쪽 꾸밈도 한 단계 겹쳐서)</summary>
        public static List<Span> Parse(string text, Span? outer = null)
        {
            var res = new List<Span>();
            if (string.IsNullOrEmpty(text)) return res;
            var o = outer ?? new Span("");
            int pos = 0;
            foreach (Match m in Tok.Matches(text))
            {
                if (m.Index > pos) res.Add(o with { Text = text[pos..m.Index] });
                if (m.Groups["c"].Success) res.Add(o with { Text = m.Groups["c"].Value, Code = true });
                else if (m.Groups["lt"].Success) res.AddRange(Parse(m.Groups["lt"].Value, o with { Link = m.Groups["lu"].Value }));
                else if (m.Groups["b"].Success) res.AddRange(Parse(m.Groups["b"].Value, o with { Bold = true }));
                else if (m.Groups["s"].Success) res.AddRange(Parse(m.Groups["s"].Value, o with { Strike = true }));
                else if (m.Groups["u"].Success) res.AddRange(Parse(m.Groups["u"].Value, o with { Underline = true }));
                else if (m.Groups["i"].Success) res.AddRange(Parse(m.Groups["i"].Value, o with { Italic = true }));
                else if (m.Groups["i2"].Success) res.AddRange(Parse(m.Groups["i2"].Value, o with { Italic = true }));
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) res.Add(o with { Text = text[pos..] });
            return res;
        }

        public static string Plain(string text) => string.Concat(Parse(text).Select(s => s.Text));

        /// <summary>꾸밈 조각 → 저장 글</summary>
        public static string Build(IEnumerable<Span> spans)
        {
            var sb = new StringBuilder();
            foreach (var s in spans)
            {
                var t = s.Text;
                if (t == "") continue;
                // 앞뒤 공백은 꾸밈 밖으로 (마크다운이 깨지지 않게)
                var lead = t.Length - t.TrimStart().Length; var trail = t.Length - t.TrimEnd().Length;
                var core = t.Trim();
                if (core == "") { sb.Append(t); continue; }
                if (s.Code) core = "`" + core.Replace("`", "'") + "`";
                if (s.Bold) core = "**" + core + "**";
                if (s.Italic) core = "*" + core + "*";
                if (s.Strike) core = "~~" + core + "~~";
                if (s.Underline) core = "<u>" + core + "</u>";
                if (s.Link != "") core = "[" + core + "](" + s.Link.Replace(" ", "%20") + ")";
                sb.Append(t[..lead]).Append(core).Append(t[(t.Length - trail)..]);
            }
            return sb.ToString();
        }
    }
}
