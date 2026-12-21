using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Core.Services;
using HomeManager.Core.Sync;

namespace HomeManager.Notes
{
    /// <summary>
    /// 노션 연결 설정 — 이 기기에만 저장(notion_settings.json, 동기화 안 함). 토큰은 동기화 토큰과 같은 방식으로 암호화
    /// (PC: Windows 계정 암호화, 폰·맥: 기기 보안 저장소). 토큰은 사용자가 직접 넣음.
    /// </summary>
    public class NotionSettings
    {
        public string TokenProtected { get; set; } = "";
        public DateTime? LastPull { get; set; }
        public DateTime? LastPush { get; set; }

        private static string FilePath => Path.Combine(DataService.DataDir, "notion_settings.json");
        public bool HasToken => TokenProtected != "";

        public static NotionSettings Load()
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<NotionSettings>(File.ReadAllText(FilePath)) ?? new(); }
            catch (Exception ex) { AppLog.Warn($"노션 설정 읽기 실패: {ex.Message}"); }
            return new();
        }
        public void Save()
        {
            Directory.CreateDirectory(DataService.DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        public void SetToken(string token) => TokenProtected = string.IsNullOrWhiteSpace(token) ? "" : SyncSettings.Protect(token.Trim());
        public string GetToken() { try { return TokenProtected == "" ? "" : SyncSettings.Unprotect(TokenProtected); } catch { return ""; } }
    }

    /// <summary>
    /// 노션 API(공식, 2022-06-28) — 받기(페이지·하위 페이지·데이터베이스)와 보내기(바뀐 블록·제목·행 값).
    /// 노션 API로 못 하는 것: 블록 순서 바꾸기·들여쓰기 바꾸기, 내 PC 그림 올리기, 데이터베이스 속성(열) 만들기·보기(보드·달력) 설정, 댓글·권한.
    /// </summary>
    public class NotionClient
    {
        private const string Api = "https://api.notion.com/v1/";
        private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(40) };
        private readonly HttpClient Http;
        private readonly string _token;
        public List<string> Warnings { get; } = new();
        public Action<string>? Progress { get; set; }
        /// <param name="http">시험용 (가짜 노션 서버). 보통은 비워 둠</param>
        public NotionClient(string token, HttpClient? http = null) { _token = token; Http = http ?? SharedHttp; }

        public record Item(string Id, string Kind, string Title, string Icon, string Url, DateTime Edited, string ParentKind);

        // ═════════ HTTP ═════════
        private async Task<JsonNode> Send(HttpMethod method, string path, JsonNode? body = null, CancellationToken ct = default)
        {
            for (int attempt = 0; ; attempt++)
            {
                using var req = new HttpRequestMessage(method, Api + path);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
                req.Headers.Add("Notion-Version", "2022-06-28");
                if (body != null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                using var res = await Http.SendAsync(req, ct);
                var text = await res.Content.ReadAsStringAsync(ct);
                if ((int)res.StatusCode == 429 && attempt < 5)
                {
                    var wait = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(1 + attempt);
                    await Task.Delay(wait, ct); continue;
                }
                if ((int)res.StatusCode >= 500 && attempt < 2) { await Task.Delay(1000, ct); continue; }
                if (!res.IsSuccessStatusCode)
                {
                    string msg = text;
                    try { msg = JsonNode.Parse(text)?["message"]?.ToString() ?? text; } catch { }
                    throw new NotionException(res.StatusCode, res.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized => "토큰이 맞지 않아요. 노션 통합 토큰을 다시 넣어 주세요.",
                        HttpStatusCode.NotFound => "노션에서 찾을 수 없어요. 그 페이지 ··· → 연결(Connections)에 이 통합을 추가했는지 확인하세요.",
                        HttpStatusCode.Forbidden => "이 통합에 권한이 없어요 (통합 설정의 읽기·수정·추가 권한 확인).",
                        _ => $"노션 오류 {(int)res.StatusCode}: {msg}",
                    });
                }
                return JsonNode.Parse(text) ?? new JsonObject();
            }
        }

        public class NotionException : Exception
        {
            public HttpStatusCode Status { get; }
            public NotionException(HttpStatusCode s, string m) : base(m) => Status = s;
        }

        private async Task<List<JsonNode>> Paged(Func<string?, Task<JsonNode>> page, CancellationToken ct)
        {
            var all = new List<JsonNode>();
            string? cursor = null;
            do
            {
                ct.ThrowIfCancellationRequested();
                var r = await page(cursor);
                if (r["results"] is JsonArray a) all.AddRange(a.Where(x => x != null)!);
                cursor = r["has_more"]?.GetValue<bool>() == true ? r["next_cursor"]?.ToString() : null;
            } while (cursor != null);
            return all;
        }

        /// <summary>토큰 확인 (통합 이름)</summary>
        public async Task<string> Me(CancellationToken ct = default)
        {
            var me = await Send(HttpMethod.Get, "users/me", null, ct);
            return me["name"]?.ToString() ?? me["bot"]?["workspace_name"]?.ToString() ?? "노션";
        }

        /// <summary>통합에 연결된 페이지·데이터베이스 찾기</summary>
        public async Task<List<Item>> Search(string query, CancellationToken ct = default)
        {
            var list = await Paged(c =>
            {
                var b = new JsonObject { ["page_size"] = 100, ["sort"] = new JsonObject { ["direction"] = "descending", ["timestamp"] = "last_edited_time" } };
                if (!string.IsNullOrWhiteSpace(query)) b["query"] = query.Trim();
                if (c != null) b["start_cursor"] = c;
                return Send(HttpMethod.Post, "search", b, ct);
            }, ct);
            return list.Select(ToItem).Where(i => i.Kind != "").ToList();
        }

        private static Item ToItem(JsonNode n)
        {
            var kind = n["object"]?.ToString() ?? "";
            var title = kind == "database" ? Rich(n["title"] as JsonArray, plain: true) : TitleOf(n);
            var parentKind = n["parent"]?["type"]?.ToString() ?? "";
            DateTime.TryParse(n["last_edited_time"]?.ToString(), out var ed);
            return new Item(n["id"]?.ToString() ?? "", kind, title, IconOf(n), n["url"]?.ToString() ?? "", ed, parentKind);
        }

        static string TitleOf(JsonNode page)
        {
            if (page["properties"] is JsonObject props)
                foreach (var (_, v) in props)
                    if (v?["type"]?.ToString() == "title") return Rich(v["title"] as JsonArray, plain: true);
            return "";
        }

        static string IconOf(JsonNode n) => n["icon"]?["type"]?.ToString() == "emoji" ? n["icon"]?["emoji"]?.ToString() ?? "" : "";

        // ═════════ 글 꾸밈 변환 ═════════
        /// <summary>지금 주고받는 노트 데이터 (페이지 언급을 바꿀 때 씀)</summary>
        public static NoteData? CurrentData { get; set; }

        public static string Rich(JsonArray? arr, bool plain = false)
        {
            if (arr == null) return "";
            if (plain) return string.Concat(arr.Select(r => r?["plain_text"]?.ToString() ?? ""));
            var spans = new List<Inline.Span>();
            foreach (var r in arr)
            {
                if (r == null) continue;
                var a = r["annotations"];
                bool B(string k) => a?[k]?.GetValue<bool>() == true;
                var text = r["plain_text"]?.ToString() ?? "";
                if (r["type"]?.ToString() == "equation") text = "$" + text + "$";
                var href = r["href"]?.ToString() ?? "";
                // 노션 페이지 멘션 → 받아 둔 페이지면 이 앱의 페이지 언급으로
                if (r["type"]?.ToString() == "mention" && r["mention"]?["page"]?["id"]?.ToString() is { } mid && CurrentData != null && ByNotion(CurrentData, mid) is { } lp) href = "page:" + lp.Id;
                spans.Add(new Inline.Span(text, B("bold"), B("italic"), B("code"), B("strikethrough"), href, B("underline")));
            }
            return Inline.Build(spans);
        }

        public static JsonArray ToRich(string text)
        {
            var arr = new JsonArray();
            foreach (var s in Inline.Parse(text ?? ""))
            {
                // 노션은 글 조각 하나가 2000자까지
                for (int i = 0; i < s.Text.Length; i += 2000)
                {
                    var part = s.Text.Substring(i, Math.Min(2000, s.Text.Length - i));
                    var ann = new JsonObject { ["bold"] = s.Bold, ["italic"] = s.Italic, ["strikethrough"] = s.Strike, ["underline"] = s.Underline, ["code"] = s.Code, ["color"] = "default" };
                    // 페이지 언급(page:Id): 그 페이지가 노션에 있으면 노션 멘션으로, 없으면 글로만
                    if (s.Link.StartsWith("page:"))
                    {
                        if (CurrentData?.Pages.FirstOrDefault(x => x.Id == s.Link[5..]) is { NotionId.Length: > 0 } mp)
                        {
                            arr.Add(new JsonObject { ["type"] = "mention", ["mention"] = new JsonObject { ["type"] = "page", ["page"] = new JsonObject { ["id"] = mp.NotionId } }, ["annotations"] = ann });
                            break;
                        }
                        arr.Add(new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["content"] = part }, ["annotations"] = ann });
                        continue;
                    }
                    var t = new JsonObject { ["content"] = part };
                    if (s.Link != "" && Uri.TryCreate(s.Link, UriKind.Absolute, out var lu) && lu.Scheme is "http" or "https" or "mailto") t["link"] = new JsonObject { ["url"] = s.Link };
                    arr.Add(new JsonObject { ["type"] = "text", ["text"] = t, ["annotations"] = ann });
                }
            }
            return arr;
        }

        // ═════════ 받기 ═════════
        public class PullResult { public int Pages, Blocks, Rows, Images; public List<NotePage> Top { get; } = new(); }

        /// <summary>노션 페이지(또는 데이터베이스)를 받아서 넣음. 이미 받은 것이면 내용을 노션 것으로 바꿈</summary>
        public async Task<PullResult> Pull(NoteData d, Item item, string parentId, CancellationToken ct = default)
        {
            var res = new PullResult();
            CurrentData = d;
            var p = item.Kind == "database"
                ? await PullDatabase(d, item.Id, parentId, res, 0, ct)
                : await PullPage(d, item.Id, parentId, res, 0, ct);
            res.Top.Add(p);
            LinkRelations(d);
            return res;
        }

        /// <summary>받은 관계형 값("n:노션id")을 이 앱의 행 Id로 바꿈 (저쪽 데이터베이스도 받아 둔 경우)</summary>
        public static void LinkRelations(NoteData d)
        {
            foreach (var db in d.Pages.Where(x => x.IsDatabase))
                foreach (var pr in db.Props.Where(x => x.Type == NoteLogic.PRelation))
                {
                    if (pr.RelationDb.StartsWith("n:") && ByNotion(d, pr.RelationDb[2..]) is { } target) pr.RelationDb = target.Id;
                    foreach (var row in NoteLogic.RowsOf(d, db))
                    {
                        var v = NoteLogic.Value(row, pr.Id);
                        if (!v.Contains("n:")) continue;
                        var ids = NoteLogic.Multi(v).Select(x => x.StartsWith("n:") && ByNotion(d, x[2..]) is { } t ? t.Id : x);
                        row.Values[pr.Id] = string.Join(", ", ids);
                    }
                }
        }

        static string Bare(string id) => id.Replace("-", "");
        static NotePage? ByNotion(NoteData d, string id) => d.Pages.FirstOrDefault(p => p.NotionId != "" && Bare(p.NotionId) == Bare(id));

        private NotePage Upsert(NoteData d, string notionId, string parentId, string title)
        {
            var p = ByNotion(d, notionId);
            if (p == null) { p = NoteLogic.NewPage(d, parentId, title); p.NotionId = notionId; }
            else
            {
                if (p.Trashed) NoteLogic.Restore(d, p);
                if (p.ParentId != parentId && parentId != "" && NoteLogic.Find(d, parentId) != null) NoteLogic.Move(d, p, parentId);
            }
            p.Title = title;
            return p;
        }

        private async Task<NotePage> PullPage(NoteData d, string id, string parentId, PullResult res, int depth, CancellationToken ct)
        {
            var meta = await Send(HttpMethod.Get, $"pages/{id}", null, ct);
            var p = Upsert(d, meta["id"]?.ToString() ?? id, parentId, TitleOf(meta));
            Progress?.Invoke($"받는 중: {NoteLogic.TitleOf(p)}");
            p.Icon = IconOf(meta);
            p.NotionUrl = meta["url"]?.ToString() ?? "";
            if (meta["cover"] is JsonNode cov) p.Cover = cov["external"]?["url"]?.ToString() ?? "";
            var blocks = new List<NoteBlock>();
            await ReadChildren(d, p, id, 0, blocks, res, depth, ct);
            // 하위 페이지 page 블록은 (NewPage가 붙인 것 말고) 본문 위치 그대로
            p.Blocks.Clear();
            p.Blocks.AddRange(blocks);
            p.NotionDeleted.Clear();
            p.UpdatedAt = DateTime.Now;
            p.NotionSynced = p.UpdatedAt;   // 받은 그대로 = 보낼 것 없음
            res.Pages++;
            return p;
        }

        private async Task<NotePage> PullDatabase(NoteData d, string id, string parentId, PullResult res, int depth, CancellationToken ct)
        {
            var meta = await Send(HttpMethod.Get, $"databases/{id}", null, ct);
            var db = Upsert(d, meta["id"]?.ToString() ?? id, parentId, Rich(meta["title"] as JsonArray, plain: true));
            Progress?.Invoke($"받는 중: {NoteLogic.TitleOf(db)} (데이터베이스)");
            db.IsDatabase = true;
            db.Icon = IconOf(meta);
            db.NotionUrl = meta["url"]?.ToString() ?? "";
            db.Blocks.Clear();
            if (Rich(meta["description"] as JsonArray) is { Length: > 0 } desc) db.Blocks.Add(new NoteBlock { Type = NoteLogic.Text, Text = desc });
            // 속성 (제목 속성은 행 페이지의 Title)
            var keep = new List<NoteProp>();
            if (meta["properties"] is JsonObject props)
                foreach (var (name, v) in props)
                {
                    var type = v?["type"]?.ToString() ?? "";
                    if (type == "title") continue;
                    var prop = db.Props.FirstOrDefault(x => x.NotionId == name) ?? new NoteProp { NotionId = name };
                    prop.Name = name;
                    prop.NotionType = type;
                    var mapped = type switch
                    {
                        "number" => NoteLogic.PNumber, "select" or "status" => NoteLogic.PSelect, "multi_select" => NoteLogic.PMulti,
                        "date" => NoteLogic.PDate, "checkbox" => NoteLogic.PCheck, "url" => NoteLogic.PUrl,
                        "email" => NoteLogic.PEmail, "phone_number" => NoteLogic.PPhone,
                        "created_time" => NoteLogic.PCreated, "last_edited_time" => NoteLogic.PEdited,
                        "formula" => NoteLogic.PFormula, "rollup" => NoteLogic.PRollup, "relation" => NoteLogic.PRelation,
                        _ => NoteLogic.PText,
                    };
                    // 여기서 수식·롤업을 직접 만들어 쓰고 있으면 그대로 (노션 값으로 덮지 않음)
                    if (!(prop.Type == NoteLogic.PFormula && prop.Formula != "") && !(prop.Type == NoteLogic.PRollup && prop.RollupRelation != "")) prop.Type = mapped;
                    if (type == "relation" && v?["relation"]?["database_id"]?.ToString() is { Length: > 0 } rdb)
                        prop.RelationDb = ByNotion(d, rdb)?.Id ?? "n:" + rdb;
                    var opts = v?[type]?["options"] as JsonArray;
                    if (opts != null) prop.Options = opts.Select(o => o?["name"]?.ToString() ?? "").Where(s => s != "").ToList();
                    keep.Add(prop);
                }
            db.Props = keep;
            if (db.Views.Count == 0)
            {
                db.Views.Add(new NoteView { Name = "표", Kind = NoteLogic.VTable });
                if (keep.FirstOrDefault(x => x.Type == NoteLogic.PSelect) is { } sel) db.Views.Add(new NoteView { Name = "보드", Kind = NoteLogic.VBoard, GroupBy = sel.Id });
                if (keep.FirstOrDefault(x => x.Type == NoteLogic.PDate) is { } dt) db.Views.Add(new NoteView { Name = "달력", Kind = NoteLogic.VCalendar, DateProp = dt.Id });
            }
            // 행
            var rows = await Paged(c =>
            {
                var b = new JsonObject { ["page_size"] = 100 };
                if (c != null) b["start_cursor"] = c;
                return Send(HttpMethod.Post, $"databases/{id}/query", b, ct);
            }, ct);
            double order = 0;
            foreach (var r in rows)
            {
                var row = Upsert(d, r["id"]!.ToString(), db.Id, TitleOf(r));
                row.Icon = IconOf(r);
                row.NotionUrl = r["url"]?.ToString() ?? "";
                row.Order = order++;
                if (DateTime.TryParse(r["created_time"]?.ToString(), out var made)) row.CreatedAt = made;
                row.Values.Clear();
                if (r["properties"] is JsonObject rp)
                    foreach (var prop in db.Props)
                        if (rp[prop.NotionId] is JsonNode pv) NoteLogic.SetValue(row, prop.Id, PropText(pv));
                // 행 본문 (있을 때만 — 행이 많으면 오래 걸리니 깊이 1까지)
                if (depth < 2)
                {
                    var blocks = new List<NoteBlock>();
                    await ReadChildren(d, row, row.NotionId, 0, blocks, res, depth + 1, ct);
                    row.Blocks.Clear(); row.Blocks.AddRange(blocks);
                }
                row.NotionDeleted.Clear();
                row.NotionSynced = row.UpdatedAt = DateTime.Now;
                res.Rows++;
            }
            db.NotionSynced = db.UpdatedAt = DateTime.Now;
            return db;
        }

        static string PropText(JsonNode v)
        {
            var type = v["type"]?.ToString() ?? "";
            var x = v[type];
            switch (type)
            {
                case "rich_text": case "title": return Rich(x as JsonArray);
                case "number": return x == null ? "" : x.ToString();
                case "select": case "status": return x?["name"]?.ToString() ?? "";
                case "multi_select": return string.Join(", ", (x as JsonArray ?? new()).Select(o => o?["name"]?.ToString()));
                case "date":
                    if (x == null) return "";
                    var s = DateText(x["start"]?.ToString()); var e = DateText(x["end"]?.ToString());
                    return e == "" ? s : $"{s} → {e}";
                case "checkbox": return x?.GetValue<bool>() == true ? "true" : "";
                case "url": case "email": case "phone_number": return x?.ToString() ?? "";
                case "created_time": case "last_edited_time": return DateText(x?.ToString());
                case "people": return string.Join(", ", (x as JsonArray ?? new()).Select(o => o?["name"]?.ToString()));
                case "formula":
                    var ft = x?["type"]?.ToString() ?? "";
                    return ft == "date" ? DateText(x?["date"]?["start"]?.ToString()) : x?[ft]?.ToString() ?? "";
                case "rollup":
                    var rt = x?["type"]?.ToString() ?? "";
                    return rt == "array" ? $"{(x?["array"] as JsonArray)?.Count ?? 0}개" : x?[rt]?.ToString() ?? "";
                case "relation": return string.Join(", ", (x as JsonArray ?? new()).Select(o => "n:" + o?["id"]));
                case "unique_id": return $"{x?["prefix"]}{(x?["prefix"] != null ? "-" : "")}{x?["number"]}";
                default: return "";
            }
        }

        static string DateText(string? iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            if (iso.Length == 10) return iso;
            return DateTimeOffset.TryParse(iso, out var dt) ? dt.LocalDateTime.ToString("yyyy-MM-dd HH:mm") : iso;
        }

        private async Task ReadChildren(NoteData d, NotePage page, string blockId, int level, List<NoteBlock> outp, PullResult res, int depth, CancellationToken ct)
        {
            var kids = await Paged(c => Send(HttpMethod.Get, $"blocks/{blockId}/children?page_size=100" + (c != null ? $"&start_cursor={c}" : ""), null, ct), ct);
            foreach (var k in kids)
            {
                ct.ThrowIfCancellationRequested();
                var type = k["type"]?.ToString() ?? "";
                var data = k[type];
                var id = k["id"]?.ToString() ?? "";
                bool hasKids = k["has_children"]?.GetValue<bool>() == true;
                NoteBlock? b = new NoteBlock { Level = level, NotionId = id };
                var rich = Rich(data?["rich_text"] as JsonArray);
                b.Color = (data?["color"]?.ToString() ?? "default") is var col && col != "default" ? col : "";
                switch (type)
                {
                    case "paragraph": b.Type = NoteLogic.Text; b.Text = rich; break;
                    case "heading_1": b.Type = NoteLogic.H1; b.Text = rich; break;
                    case "heading_2": b.Type = NoteLogic.H2; b.Text = rich; break;
                    case "heading_3": b.Type = NoteLogic.H3; b.Text = rich; break;
                    case "to_do": b.Type = NoteLogic.Todo; b.Text = rich; b.Checked = data?["checked"]?.GetValue<bool>() == true; break;
                    case "bulleted_list_item": b.Type = NoteLogic.Bullet; b.Text = rich; break;
                    case "numbered_list_item": b.Type = NoteLogic.Number; b.Text = rich; break;
                    case "toggle": b.Type = NoteLogic.Toggle; b.Text = rich; b.Collapsed = true; break;
                    case "quote": b.Type = NoteLogic.Quote; b.Text = rich; break;
                    case "callout":
                        b.Type = NoteLogic.Callout; b.Text = rich;
                        b.Emoji = data?["icon"]?["emoji"]?.ToString() ?? "💡"; break;
                    case "divider": b.Type = NoteLogic.Divider; break;
                    case "code": b.Type = NoteLogic.Code; b.Text = Rich(data?["rich_text"] as JsonArray, plain: true); b.Lang = data?["language"]?.ToString() ?? ""; break;
                    case "equation": b.Type = NoteLogic.Code; b.Lang = "latex"; b.Text = data?["expression"]?.ToString() ?? ""; break;
                    case "bookmark": case "embed": case "link_preview": case "video": case "pdf": case "file": case "audio":
                        b.Type = NoteLogic.Bookmark;
                        b.Url = data?["url"]?.ToString() ?? data?["external"]?["url"]?.ToString() ?? data?["file"]?["url"]?.ToString() ?? "";
                        b.Text = Rich(data?["caption"] as JsonArray);
                        if (data?["type"]?.ToString() == "file") Warnings.Add($"'{NoteLogic.TitleOf(page)}'의 노션 첨부 파일은 주소가 1시간 뒤 만료돼요");
                        break;
                    case "image":
                        b.Type = NoteLogic.Image;
                        b.Text = Rich(data?["caption"] as JsonArray);
                        var ext = data?["external"]?["url"]?.ToString();
                        var file = data?["file"]?["url"]?.ToString();
                        if (ext != null) b.Url = ext;
                        else if (file != null)
                        {
                            // 노션 파일 주소는 1시간 뒤 만료 → 받아서 내 폴더에
                            try
                            {
                                var bytes = await Http.GetByteArrayAsync(file, ct);
                                var name = Path.GetFileName(new Uri(file).AbsolutePath);
                                b.Url = NoteImport.SaveFile(page.Id, Uri.UnescapeDataString(name), bytes);
                                res.Images++;
                            }
                            catch (Exception ex) { b.Url = file; Warnings.Add($"그림 받기 실패: {ex.Message}"); }
                        }
                        break;
                    case "table":
                        b.Type = NoteLogic.Table;
                        b.HeaderRow = data?["has_column_header"]?.GetValue<bool>() == true;
                        var rows = await Paged(c => Send(HttpMethod.Get, $"blocks/{id}/children?page_size=100" + (c != null ? $"&start_cursor={c}" : ""), null, ct), ct);
                        foreach (var r in rows)
                        {
                            b.Rows.Add((r["table_row"]?["cells"] as JsonArray ?? new()).Select(cell => Rich(cell as JsonArray)).ToList());
                            b.NotionRowIds.Add(r["id"]?.ToString() ?? "");
                        }
                        NoteLogic.EnsureTable(b, 1, 1);
                        hasKids = false;
                        break;
                    case "child_page":
                        b.Type = NoteLogic.PageLink;
                        var child = await PullPage(d, id, page.Id, res, depth + 1, ct);
                        b.PageId = child.Id;
                        hasKids = false;
                        break;
                    case "child_database":
                        b.Type = NoteLogic.PageLink;
                        try
                        {
                            var cdb = await PullDatabase(d, id, page.Id, res, depth + 1, ct);
                            b.PageId = cdb.Id;
                        }
                        catch (NotionException ex) { Warnings.Add($"데이터베이스 '{data?["title"]}' 못 받음: {ex.Message}"); b = null; }
                        hasKids = false;
                        break;
                    case "link_to_page":
                        var target = data?["page_id"]?.ToString() ?? data?["database_id"]?.ToString() ?? "";
                        if (ByNotion(d, target) is { } lp) { b.Type = NoteLogic.PageLink; b.PageId = lp.Id; b.NotionId = ""; }
                        else { b.Type = NoteLogic.Bookmark; b.Url = $"https://www.notion.so/{Bare(target)}"; b.Text = "노션 페이지 링크"; b.NotionId = ""; }
                        break;
                    case "column_list": case "column": case "synced_block":
                        // 단(열)·동기화 블록은 안의 블록만 차례로 (모양은 한 줄로)
                        b = null;
                        if (hasKids) await ReadChildren(d, page, id, level, outp, res, depth, ct);
                        hasKids = false;
                        break;
                    case "table_of_contents": b.Type = NoteLogic.Toc; break;
                    case "breadcrumb":
                        b = null; break;
                    default:
                        b.Type = NoteLogic.Text; b.Text = rich != "" ? rich : $"(이 앱에서 못 보여 주는 노션 블록: {type})"; b.NotionId = "";
                        Warnings.Add($"'{NoteLogic.TitleOf(page)}': 못 가져온 블록 종류 {type}");
                        break;
                }
                if (b != null)
                {
                    if (type is "heading_1" or "heading_2" or "heading_3" && data?["is_toggleable"]?.GetValue<bool>() == true) b.Collapsed = false;
                    b.NotionHash = Hash(b);
                    outp.Add(b); res.Blocks++;
                }
                if (hasKids && b != null) await ReadChildren(d, page, id, level + 1, outp, res, depth, ct);
            }
        }

        /// <summary>노션과 비교할 내용 (바뀌었는지)</summary>
        public static string Hash(NoteBlock b) => string.Join("\u0001", b.Type, b.Text, b.Checked, b.Lang, b.Url, b.Emoji, b.Color,
            b.Type == NoteLogic.Table ? JsonSerializer.Serialize(b.Rows) : "");

        // ═════════ 보내기 ═════════
        public class PushResult { public int Updated, Added, Deleted, Rows, Pages; public List<string> Skipped { get; } = new(); }

        /// <summary>노션에서 받은 페이지(와 그 아래)의 바뀐 것을 노션으로 보냄</summary>
        public async Task<PushResult> Push(NoteData d, NotePage top, CancellationToken ct = default)
        {
            _data = d;
            var res = new PushResult();
            CurrentData = d;
            foreach (var p in NoteLogic.Descendants(d, top))
            {
                ct.ThrowIfCancellationRequested();
                if (p.Trashed)
                {
                    if (p.NotionId != "" && !p.IsDatabase) { await Send(HttpMethod.Patch, $"pages/{p.NotionId}", new JsonObject { ["archived"] = true }, ct); res.Deleted++; p.NotionId = ""; }
                    continue;
                }
                var parent = NoteLogic.Find(d, p.ParentId);
                if (p.NotionId == "")
                {
                    // 노션 페이지 아래에 여기서 새로 만든 페이지·행 → 노션에도 만들기
                    if (parent?.NotionId is not { Length: > 0 } pid) continue;
                    var body = new JsonObject();
                    if (parent.IsDatabase)
                    {
                        body["parent"] = new JsonObject { ["database_id"] = pid };
                        body["properties"] = RowProps(parent, p, includeTitle: true);
                    }
                    else
                    {
                        body["parent"] = new JsonObject { ["page_id"] = pid };
                        body["properties"] = new JsonObject { ["title"] = new JsonObject { ["title"] = ToRich(p.Title) } };
                    }
                    if (p.Icon != "") body["icon"] = new JsonObject { ["type"] = "emoji", ["emoji"] = p.Icon };
                    if (p.IsDatabase) { res.Skipped.Add($"'{NoteLogic.TitleOf(p)}': 새 데이터베이스는 노션 API로 만들지 않았어요"); continue; }
                    Progress?.Invoke($"보내는 중: {NoteLogic.TitleOf(p)} (새 페이지)");
                    var made = await Send(HttpMethod.Post, "pages", body, ct);
                    p.NotionId = made["id"]?.ToString() ?? "";
                    p.NotionUrl = made["url"]?.ToString() ?? "";
                    if (parent.IsDatabase) res.Rows++; else res.Pages++;
                    // 부모의 page 블록은 노션이 자동으로 child_page로 만듦
                    if (parent.Blocks.FirstOrDefault(b => b.Type == NoteLogic.PageLink && b.PageId == p.Id) is { } link) { link.NotionId = p.NotionId; link.NotionHash = Hash(link); }
                }
                else if (p.NotionSynced is not { } synced || p.UpdatedAt > synced)
                {
                    // 제목·아이콘·행 값은 여기서 바뀐 페이지만 (안 바뀐 것까지 보내면 그새 노션에서 고친 값을 덮어씀)
                    Progress?.Invoke($"보내는 중: {NoteLogic.TitleOf(p)}");
                    if (p.IsDatabase)
                        await Send(HttpMethod.Patch, $"databases/{p.NotionId}", new JsonObject { ["title"] = ToRich(p.Title) }, ct);
                    else
                    {
                        var body = new JsonObject { ["properties"] = parent?.IsDatabase == true && parent.NotionId != "" ? RowProps(parent, p, includeTitle: true) : new JsonObject { ["title"] = new JsonObject { ["title"] = ToRich(p.Title) } } };
                        if (p.Icon != "") body["icon"] = new JsonObject { ["type"] = "emoji", ["emoji"] = p.Icon };
                        await Send(HttpMethod.Patch, $"pages/{p.NotionId}", body, ct);
                        if (parent?.IsDatabase == true) res.Rows++;
                    }
                }
                if (!p.IsDatabase) await PushBlocks(p, res, ct);
                p.NotionSynced = p.UpdatedAt > DateTime.Now ? p.UpdatedAt : DateTime.Now;
            }
            return res;
        }

        private JsonObject RowProps(NotePage db, NotePage row, bool includeTitle)
        {
            var props = new JsonObject();
            if (includeTitle)
            {
                // 제목 속성 이름은 데이터베이스마다 다름 → "title" id로
                props["title"] = new JsonObject { ["title"] = ToRich(row.Title) };
            }
            foreach (var pr in db.Props)
            {
                if (pr.NotionId == "" || !CanSend(pr)) continue;
                var v = NoteLogic.Value(row, pr.Id);
                JsonNode? val = pr.Type switch
                {
                    NoteLogic.PNumber => new JsonObject { ["number"] = decimal.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var n) ? JsonValue.Create(n) : null },
                    NoteLogic.PSelect => new JsonObject { ["select"] = v == "" ? null : new JsonObject { ["name"] = v } },
                    NoteLogic.PMulti => new JsonObject { ["multi_select"] = new JsonArray(NoteLogic.Multi(v).Select(x => (JsonNode)new JsonObject { ["name"] = x }).ToArray()) },
                    NoteLogic.PDate => DateProp(v),
                    NoteLogic.PCheck => new JsonObject { ["checkbox"] = v == "true" },
                    NoteLogic.PUrl => new JsonObject { ["url"] = v == "" ? null : v },
                    NoteLogic.PEmail => new JsonObject { ["email"] = v == "" ? null : v },
                    NoteLogic.PPhone => new JsonObject { ["phone_number"] = v == "" ? null : v },
                    NoteLogic.PRelation => RelationJson(v),
                    _ => new JsonObject { ["rich_text"] = ToRich(v) },
                };
                if (val != null) props[pr.NotionId] = val;
            }
            return props;
        }

        /// <summary>노션으로 보낼 수 있는 속성 (계산되는 것·사람·파일 등은 노션이 정함)</summary>
        static bool CanSend(NoteProp p) =>
            !NoteLogic.IsComputed(p.Type)
            && p.NotionType is "" or "rich_text" or "number" or "select" or "status" or "multi_select" or "date" or "checkbox" or "url" or "email" or "phone_number" or "relation"
            && !(p.Type == NoteLogic.PRelation && p.NotionType != "relation")
            && !(p.NotionType == "relation" && p.Type != NoteLogic.PRelation);

        JsonObject? RelationJson(string v)
        {
            // 저쪽 행이 모두 노션에 있을 때만 (이 앱에서만 만든 행은 노션 id가 없음)
            var ids = NoteLogic.Multi(v).Select(id => _data?.Pages.FirstOrDefault(p => p.Id == id)?.NotionId ?? (id.StartsWith("n:") ? id[2..] : "")).ToList();
            if (ids.Any(x => x == "")) return null;
            return new JsonObject { ["relation"] = new JsonArray(ids.Select(x => (JsonNode)new JsonObject { ["id"] = x }).ToArray()) };
        }
        NoteData? _data;

        static JsonObject? DateProp(string v)
        {
            if (v.Trim() == "") return new JsonObject { ["date"] = null };
            var parts = v.Split('→').Select(s => s.Trim()).ToList();
            string? Iso(string s) => NoteLogic.DateOf(s) is { } d ? (d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd") : new DateTimeOffset(d).ToString("yyyy-MM-ddTHH:mm:sszzz")) : null;
            var start = Iso(parts[0]);
            if (start == null) return null;   // 날짜 모양이 아니면 보내지 않음
            var o = new JsonObject { ["start"] = start };
            if (parts.Count > 1 && Iso(parts[1]) is { } end) o["end"] = end;
            return new JsonObject { ["date"] = o };
        }

        /// <summary>블록 내용 → 노션 블록 JSON (만들 수 없는 종류면 null)</summary>
        public static JsonObject? ToNotion(NoteBlock b, bool forUpdate)
        {
            var color = b.Color == "" ? "default" : b.Color;
            JsonObject Rt() => new() { ["rich_text"] = ToRich(b.Text), ["color"] = color };
            string type; JsonObject data;
            switch (b.Type)
            {
                case NoteLogic.H1: type = "heading_1"; data = Rt(); break;
                case NoteLogic.H2: type = "heading_2"; data = Rt(); break;
                case NoteLogic.H3: type = "heading_3"; data = Rt(); break;
                case NoteLogic.Todo: type = "to_do"; data = Rt(); data["checked"] = b.Checked; break;
                case NoteLogic.Bullet: type = "bulleted_list_item"; data = Rt(); break;
                case NoteLogic.Number: type = "numbered_list_item"; data = Rt(); break;
                case NoteLogic.Toggle: type = "toggle"; data = Rt(); break;
                case NoteLogic.Quote: type = "quote"; data = Rt(); break;
                case NoteLogic.Callout: type = "callout"; data = Rt(); data["icon"] = new JsonObject { ["type"] = "emoji", ["emoji"] = b.Emoji == "" ? "💡" : b.Emoji }; break;
                case NoteLogic.Divider: type = "divider"; data = new JsonObject(); break;
                case NoteLogic.Toc: type = "table_of_contents"; data = new JsonObject(); break;
                case NoteLogic.Code:
                    type = "code";
                    data = new JsonObject { ["rich_text"] = new JsonArray(ToPlain(b.Text).ToArray()), ["language"] = CodeLang(b.Lang) }; break;
                case NoteLogic.Bookmark:
                    if (!Uri.TryCreate(b.Url, UriKind.Absolute, out _)) return null;
                    type = "bookmark"; data = new JsonObject { ["url"] = b.Url, ["caption"] = ToRich(b.Text) }; break;
                case NoteLogic.Image:
                    if (!b.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null;   // 내 PC 그림은 올릴 수 없음
                    type = "image"; data = new JsonObject { ["type"] = "external", ["external"] = new JsonObject { ["url"] = b.Url }, ["caption"] = ToRich(b.Text) }; break;
                case NoteLogic.Table:
                    if (forUpdate) { type = "table"; data = new JsonObject { ["has_column_header"] = b.HeaderRow }; break; }
                    NoteLogic.EnsureTable(b, 1, 1);
                    type = "table";
                    data = new JsonObject
                    {
                        ["table_width"] = b.Rows[0].Count, ["has_column_header"] = b.HeaderRow, ["has_row_header"] = false,
                        ["children"] = new JsonArray(b.Rows.Select(r => (JsonNode)new JsonObject
                        {
                            ["object"] = "block", ["type"] = "table_row",
                            ["table_row"] = new JsonObject { ["cells"] = new JsonArray(r.Select(c => (JsonNode)ToRich(c)).ToArray()) },
                        }).ToArray()),
                    };
                    break;
                case NoteLogic.PageLink: return null;   // 하위 페이지는 페이지로 따로 만듦
                default: type = "paragraph"; data = Rt(); break;
            }
            return forUpdate ? new JsonObject { [type] = data } : new JsonObject { ["object"] = "block", ["type"] = type, [type] = data };
        }

        static IEnumerable<JsonNode> ToPlain(string text)
        {
            for (int i = 0; i < Math.Max(1, text.Length); i += 2000)
                yield return new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["content"] = text.Length == 0 ? "" : text.Substring(i, Math.Min(2000, text.Length - i)) } };
        }

        static readonly HashSet<string> Langs = new()
        {
            "abap","arduino","bash","basic","c","clojure","coffeescript","c++","c#","css","dart","diff","docker","elixir","elm","erlang","flow","fortran","f#","gherkin","glsl","go","graphql","groovy","haskell","html","java","javascript","json","julia","kotlin","latex","less","lisp","livescript","lua","makefile","markdown","markup","matlab","mermaid","nix","objective-c","ocaml","pascal","perl","php","plain text","powershell","prolog","protobuf","python","r","reason","ruby","rust","sass","scala","scheme","scss","shell","sql","swift","typescript","vb.net","verilog","vhdl","visual basic","webassembly","xml","yaml","java/c/c++/c#",
        };
        static string CodeLang(string l)
        {
            l = (l ?? "").Trim().ToLowerInvariant();
            l = l switch { "cs" or "csharp" => "c#", "js" => "javascript", "ts" => "typescript", "py" => "python", "sh" => "shell", "cpp" => "c++", "md" => "markdown", "" => "plain text", _ => l };
            return Langs.Contains(l) ? l : "plain text";
        }

        private async Task PushBlocks(NotePage p, PushResult res, CancellationToken ct)
        {
            // 1) 여기서 지운 블록
            foreach (var id in p.NotionDeleted.ToList())
            {
                try { await Send(HttpMethod.Delete, $"blocks/{id}", null, ct); res.Deleted++; }
                catch (NotionException ex) when (ex.Status == HttpStatusCode.NotFound) { }
                p.NotionDeleted.Remove(id);
            }
            var blocks = p.Blocks;
            for (int i = 0; i < blocks.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var b = blocks[i];
                if (b.Type == NoteLogic.PageLink) continue;
                var hash = Hash(b);
                if (b.NotionId != "" && hash == b.NotionHash) continue;
                if (b.NotionId != "")
                {
                    // 2) 바뀐 블록: 같은 종류면 고치기, 종류가 바뀌었으면 지우고 그 자리에 새로
                    var oldType = b.NotionHash.Split('\u0001')[0];
                    if (oldType == b.Type && b.Type == NoteLogic.Table)
                    {
                        await PushTable(b, res, ct);
                        b.NotionHash = hash; continue;
                    }
                    if (oldType == b.Type && ToNotion(b, forUpdate: true) is { } upd)
                    {
                        try
                        {
                            await Send(HttpMethod.Patch, $"blocks/{b.NotionId}", upd, ct);
                            b.NotionHash = hash; res.Updated++;
                            continue;
                        }
                        catch (NotionException ex) when (ex.Status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
                        {
                            // 노션에서 이미 지워진 블록(예: 버전 되돌리기로 살린 것) → 새로 만들기
                            b.NotionId = "";
                            goto create;
                        }
                    }
                    if (ToNotion(b, false) == null) { res.Skipped.Add($"'{NoteLogic.TitleOf(p)}': {KindName(b.Type)} 블록은 노션으로 못 보냄"); continue; }
                    try { await Send(HttpMethod.Delete, $"blocks/{b.NotionId}", null, ct); } catch (NotionException) { }
                    b.NotionId = "";
                    // 노션은 지운 블록의 안쪽 블록도 같이 지움 → 안쪽 블록도 새로 만들게
                    for (int k = i + 1; k < blocks.Count && blocks[k].Level > b.Level; k++) { blocks[k].NotionId = ""; blocks[k].NotionHash = ""; blocks[k].NotionRowIds.Clear(); }
                }
                // 3) 새 블록: 부모(들여쓰기 위 블록) 아래, 바로 앞 같은 단계 블록 뒤에
                create:
                var json = ToNotion(b, false);
                if (json == null) { res.Skipped.Add($"'{NoteLogic.TitleOf(p)}': {KindName(b.Type)}{(b.Type == NoteLogic.Image ? "(내 PC 그림)" : "")}은 노션으로 못 보냄"); continue; }
                string parentId = p.NotionId; string? after = null; bool parentFound = true;
                for (int k = i - 1; k >= 0; k--)
                {
                    var x = blocks[k];
                    if (x.Level == b.Level && after == null && x.NotionId != "" && x.Type != NoteLogic.PageLink) after = x.NotionId;
                    if (x.Level == b.Level && after == null && x.NotionId == "") continue;
                    if (x.Level < b.Level)
                    {
                        if (x.NotionId == "" || !NoteLogic.CanHaveChildren(x)) parentFound = false; else parentId = x.NotionId;
                        break;
                    }
                }
                if (!parentFound) { res.Skipped.Add($"'{NoteLogic.TitleOf(p)}': 노션에 없거나 안에 블록을 못 넣는 블록(제목 등) 아래 들여쓴 '{Inline.Plain(b.Text)}'"); continue; }
                var body = new JsonObject { ["children"] = new JsonArray(json) };
                if (after != null) body["after"] = after;
                var made = await Send(HttpMethod.Patch, $"blocks/{parentId}/children", body, ct);
                var results = made["results"] as JsonArray;
                // after를 주면 결과에 뒤 블록들도 같이 올 수 있음 → 내가 만든 블록은 after 바로 다음
                JsonNode? mine = null;
                if (results != null)
                {
                    if (after == null) mine = results.LastOrDefault();
                    else
                    {
                        var idx = results.Select((r, n) => (r, n)).FirstOrDefault(t => Bare(t.r?["id"]?.ToString() ?? "") == Bare(after)).n;
                        mine = results.Count == 0 ? null : results.ElementAtOrDefault(results.Any(r => Bare(r?["id"]?.ToString() ?? "") == Bare(after)) ? idx + 1 : 0);
                    }
                }
                b.NotionId = mine?["id"]?.ToString() ?? "";
                if (b.Type == NoteLogic.Table && b.NotionId != "")
                {
                    var rows = await Paged(c => Send(HttpMethod.Get, $"blocks/{b.NotionId}/children?page_size=100" + (c != null ? $"&start_cursor={c}" : ""), null, ct), ct);
                    b.NotionRowIds = rows.Select(r => r["id"]?.ToString() ?? "").ToList();
                }
                b.NotionHash = hash;
                res.Added++;
            }
        }

        private async Task PushTable(NoteBlock b, PushResult res, CancellationToken ct)
        {
            // 표: 줄마다 고치기, 늘어난 줄은 끝에 추가 (열 수는 노션 API로 못 바꿈)
            int width = b.Rows.Count > 0 ? b.Rows[0].Count : 0;
            for (int r = 0; r < b.Rows.Count; r++)
            {
                var cells = new JsonArray(b.Rows[r].Take(width).Select(c => (JsonNode)ToRich(c)).ToArray());
                if (r < b.NotionRowIds.Count && b.NotionRowIds[r] != "")
                    await Send(HttpMethod.Patch, $"blocks/{b.NotionRowIds[r]}", new JsonObject { ["table_row"] = new JsonObject { ["cells"] = cells } }, ct);
                else
                {
                    var made = await Send(HttpMethod.Patch, $"blocks/{b.NotionId}/children", new JsonObject
                    {
                        ["children"] = new JsonArray(new JsonObject { ["object"] = "block", ["type"] = "table_row", ["table_row"] = new JsonObject { ["cells"] = cells } }),
                    }, ct);
                    b.NotionRowIds.Add((made["results"] as JsonArray)?.LastOrDefault()?["id"]?.ToString() ?? "");
                }
            }
            for (int r = b.Rows.Count; r < b.NotionRowIds.Count; r++)
                try { await Send(HttpMethod.Delete, $"blocks/{b.NotionRowIds[r]}", null, ct); } catch (NotionException) { }
            if (b.NotionRowIds.Count > b.Rows.Count) b.NotionRowIds.RemoveRange(b.Rows.Count, b.NotionRowIds.Count - b.Rows.Count);
            res.Updated++;
        }

        static string KindName(string t) => NoteLogic.Kinds.FirstOrDefault(k => k.Type == t)?.Name ?? t;

        /// <summary>노션으로 보낼 게 있는지 (바뀐 블록 수)</summary>
        public static int Pending(NoteData d, NotePage top)
        {
            int n = 0;
            foreach (var p in NoteLogic.Descendants(d, top))
            {
                if (p.NotionId == "" && NoteLogic.Find(d, p.ParentId)?.NotionId is { Length: > 0 } && !p.Trashed) n++;
                if (p.NotionSynced is { } s && p.UpdatedAt > s && p.NotionId != "") n++;
                n += p.NotionDeleted.Count;
                n += p.Blocks.Count(b => b.Type != NoteLogic.PageLink && (b.NotionId == "" ? p.NotionId != "" : Hash(b) != b.NotionHash));
            }
            return n;
        }

        /// <summary>노션 페이지의 맨 위 (이 페이지가 속한, 노션에서 받은 가장 위 페이지)</summary>
        public static NotePage? NotionRoot(NoteData d, NotePage p)
        {
            NotePage? root = null;
            foreach (var x in NoteLogic.PathOf(d, p)) if (x.NotionId != "") { root = x; break; }
            return root;
        }

        /// <summary>노션 사용 안내 (화면에 보여 줄 말)</summary>
        public const string Guide =
            "노션 연결 방법\n" +
            "1. notion.so/profile/integrations 에서 '새 통합(내부)'을 만들고, 기능에서 '콘텐츠 읽기·업데이트·삽입'을 켜요.\n" +
            "2. '내부 통합 시크릿'(ntn_… 또는 secret_…)을 복사해 아래 칸에 직접 붙여 넣어요. 이 기기에만 암호화해서 저장하고 동기화·공유하지 않아요.\n" +
            "3. 노션에서 가져올 페이지를 열고 오른쪽 위 ··· → 연결(Connections) → 만든 통합을 추가해요 (하위 페이지는 자동으로 같이).\n\n" +
            "노션으로 다시 보낼 수 있는 것: 글 고치기, 블록 추가·삭제, 할 일 체크, 블록 종류 바꾸기(지우고 다시 만듦), 페이지 제목·아이콘, 새 하위 페이지, 데이터베이스 행 값·새 행, 표 칸 내용.\n" +
            "노션 API로 못 보내는 것: 블록 순서·들여쓰기 바꾸기(노션에서 직접), 내 PC 그림 올리기, 데이터베이스 열(속성)·보기 만들기, 페이지 옮기기, 댓글.\n" +
            "같은 페이지를 노션과 여기서 동시에 고치면, 보낼 때 여기 내용이 노션을 덮어써요. 받을 때는 노션 내용이 여기를 덮어써요.";
    }
}
