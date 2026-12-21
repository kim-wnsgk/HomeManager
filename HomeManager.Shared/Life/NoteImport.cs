using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using HomeManager.Core.Services;

namespace HomeManager.Notes
{
    /// <summary>
    /// 노션 내보내기(Markdown &amp; CSV) 불러오기 — 토큰 없이 됨.
    /// 노션: 설정 → 내보내기 → "Markdown &amp; CSV", "하위 페이지 포함" → 받은 zip(안에 zip이 또 있어도 됨)이나 풀어 둔 폴더, .md/.csv 파일 하나.
    /// 페이지 = "제목 해시32.md", 하위 페이지는 같은 이름 폴더 안. 데이터베이스 = "이름 해시.csv"(+ "_all.csv"), 행 페이지는 같은 이름 폴더 안 .md
    /// </summary>
    public static class NoteImport
    {
        public class Result
        {
            public List<NotePage> Top { get; } = new();
            public int Pages, Databases, Rows, Images;
            public List<string> Warnings { get; } = new();
            public string Summary => $"페이지 {Pages}개 · 데이터베이스 {Databases}개(행 {Rows}개) · 그림 {Images}개" + (Warnings.Count > 0 ? $" · 확인할 것 {Warnings.Count}개" : "");
        }

        /// <summary>그림 같은 첨부를 넣는 폴더 (pages.json 옆 · pages.json 이 가리키는 파일은 GitHub 동기화로 주고받음)</summary>
        public static string FilesFolder => Path.Combine(LifeStore<NoteData>.Folder, "page_files");

        /// <summary>블록의 그림 주소를 실제 경로/주소로 (page_files/... 는 내 데이터 폴더 기준)</summary>
        public static string Resolve(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            if (url.StartsWith("page_files/")) return Path.Combine(LifeStore<NoteData>.Folder, url.Replace('/', Path.DirectorySeparatorChar));
            return url;
        }

        /// <summary>그림 파일을 page_files로 복사하고 블록 주소를 돌려줌</summary>
        public static string SaveFile(string pageId, string fileName, byte[] bytes)
        {
            var safe = Regex.Replace(Path.GetFileName(fileName), @"[\\/:*?""<>|]", "_");
            if (safe == "") safe = "file";
            var dir = Path.Combine(FilesFolder, pageId);
            Directory.CreateDirectory(dir);
            var name = safe; int n = 1;
            while (File.Exists(Path.Combine(dir, name))) name = $"{Path.GetFileNameWithoutExtension(safe)}_{n++}{Path.GetExtension(safe)}";
            File.WriteAllBytes(Path.Combine(dir, name), bytes);
            return $"page_files/{pageId}/{name}";
        }

        // ═════════ 들어온 파일들 (zip·폴더·파일 하나를 같은 모양으로) ═════════
        private class Files
        {
            public readonly Dictionary<string, Func<byte[]>> Map = new(StringComparer.OrdinalIgnoreCase);
            public byte[]? Get(string path) => Map.TryGetValue(Norm(path), out var f) ? f() : null;
        }

        static string Norm(string p)
        {
            var parts = new List<string>();
            foreach (var s in p.Replace('\\', '/').Split('/'))
            {
                if (s == "" || s == ".") continue;
                if (s == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                parts.Add(s);
            }
            return string.Join("/", parts);
        }

        static void AddZip(Files f, Stream s, string prefix, int depth = 0)
        {
            var zip = new ZipArchive(s, ZipArchiveMode.Read);
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith("/")) continue;
                var name = prefix + Norm(e.FullName);
                if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && depth < 3)
                {
                    // 노션은 zip 안에 zip(Part-1.zip)을 넣어 보내기도 함
                    var ms = new MemoryStream();
                    using (var es = e.Open()) es.CopyTo(ms);
                    ms.Position = 0;
                    AddZip(f, ms, "", depth + 1);
                    continue;
                }
                var entry = e;
                f.Map[name] = () => { using var es = entry.Open(); using var ms = new MemoryStream(); es.CopyTo(ms); return ms.ToArray(); };
            }
        }

        static Files Open(string path)
        {
            var f = new Files();
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    var rel = Norm(Path.GetRelativePath(path, file));
                    if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { AddZip(f, File.OpenRead(file), ""); continue; }
                    var p = file; f.Map[rel] = () => File.ReadAllBytes(p);
                }
            }
            else if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) AddZip(f, File.OpenRead(path), "");
            else
            {
                // 파일 하나: 같은 폴더의 그림·하위 폴더도 찾을 수 있게 폴더째 읽되, 이 파일만 맨 위로
                var dir = Path.GetDirectoryName(path)!;
                var stem = Path.GetFileNameWithoutExtension(path);
                var p0 = path; f.Map[Path.GetFileName(path)] = () => File.ReadAllBytes(p0);
                var sub = Path.Combine(dir, stem);
                if (Directory.Exists(sub))
                    foreach (var file in Directory.EnumerateFiles(sub, "*", SearchOption.AllDirectories))
                    { var p = file; f.Map[Norm(Path.GetRelativePath(dir, file))] = () => File.ReadAllBytes(p); }
            }
            return f;
        }

        // ═════════ 이름 ═════════
        static readonly Regex HashTail = new(@"\s+[0-9a-f]{32}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex HashOnly = new(@"[0-9a-f]{32}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        public static string CleanName(string stem) => HashTail.Replace(stem, "").Trim();

        static string Stem(string path)
        {
            var s = path;
            if (s.EndsWith("_all.csv", StringComparison.OrdinalIgnoreCase)) s = s[..^8];
            else s = s[..^Path.GetExtension(s).Length];
            return s;
        }
        static string Dir(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : "";

        // ═════════ 불러오기 ═════════
        public static Result Import(NoteData d, string path, string parentId = "")
        {
            var f = Open(path);
            var res = new Result();
            // 페이지가 될 파일: .md, .csv (같은 이름의 _all.csv가 있으면 그것만)
            var nodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // stem → 파일
            foreach (var k in f.Map.Keys.OrderBy(k => k.Length))
            {
                var ext = Path.GetExtension(k).ToLowerInvariant();
                if (ext is not (".md" or ".csv" or ".markdown" or ".txt")) continue;
                if (ext == ".txt" && f.Map.Count > 1) continue;
                var stem = Stem(k);
                if (nodes.TryGetValue(stem, out var had))
                {
                    // 같은 이름이면 .md(페이지 내용) < .csv(데이터베이스) < _all.csv(모든 행)
                    int Rank(string x) => x.EndsWith("_all.csv", StringComparison.OrdinalIgnoreCase) ? 3 : x.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                    if (Rank(k) <= Rank(had)) continue;
                }
                nodes[stem] = k;
            }
            if (nodes.Count == 0) { res.Warnings.Add("불러올 .md / .csv 파일이 없어요"); return res; }

            var pageOf = new Dictionary<string, NotePage>(StringComparer.OrdinalIgnoreCase);   // stem → 페이지
            var pendingLinks = new List<(NoteBlock Block, string Target)>();

            NotePage? ParentFor(string stem)
            {
                for (var dir = Dir(stem); dir != ""; dir = Dir(dir))
                {
                    if (pageOf.TryGetValue(dir, out var p)) return p;
                    if (!nodes.ContainsKey(dir))
                    {
                        // .md 없는 폴더 → 폴더 이름으로 빈 페이지 (예: 맨 위 "Export-..." 폴더는 건너뜀)
                        if (Dir(dir) == "" && Regex.IsMatch(dir, @"^Export-|^export", RegexOptions.IgnoreCase)) return null;
                        var parent = ParentFor(dir);
                        var np = NoteLogic.NewPage(d, parent?.Id ?? parentId, CleanName(dir.Split('/').Last()));
                        pageOf[dir] = np; res.Pages++;
                        if (parent == null) res.Top.Add(np);
                        return np;
                    }
                }
                return null;
            }

            // 얕은 것부터 (부모가 먼저 생기게)
            foreach (var (stem, file) in nodes.OrderBy(n => n.Key.Count(c => c == '/')).ThenBy(n => n.Key))
            {
                if (pageOf.ContainsKey(stem)) continue;
                var parent = ParentFor(stem);
                // 데이터베이스 행 .md 는 그 데이터베이스를 만들 때 같이 처리함
                if (parent is { IsDatabase: true } && file.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                {
                    var title = CleanName(stem.Split('/').Last());
                    var row = NoteLogic.RowsOf(d, parent).FirstOrDefault(r => r.Title == title && r.Blocks.Count == 0 && !pageOf.ContainsValue(r));
                    if (row == null) { row = NoteLogic.AddRow(d, parent, null, title); res.Rows++; }
                    pageOf[stem] = row;
                    FillFromMarkdown(d, f, row, file, res, pendingLinks, parent);
                    continue;
                }
                var page = NoteLogic.NewPage(d, parent?.Id ?? parentId, CleanName(stem.Split('/').Last()));
                pageOf[stem] = page;
                if (parent == null) res.Top.Add(page);
                if (file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    page.IsDatabase = true;
                    // 부모 페이지의 page 블록은 그대로 두고 데이터베이스로 표시
                    FillDatabase(d, f, page, file, res);
                    // 같은 이름 .md(데이터베이스 설명)가 따로 있으면 무시
                    res.Databases++;
                }
                else { FillFromMarkdown(d, f, page, file, res, pendingLinks, null); res.Pages++; }
            }

            // 페이지 안의 다른 페이지 링크 → page 블록 연결 (중복 page 블록 정리)
            foreach (var (b, target) in pendingLinks)
            {
                var stem = Stem(target);
                if (pageOf.TryGetValue(stem, out var p)) { b.Type = NoteLogic.PageLink; b.PageId = p.Id; b.Text = ""; b.Url = ""; }
                else { b.Type = NoteLogic.Text; b.Text = $"[{(b.Text == "" ? CleanName(Path.GetFileNameWithoutExtension(target)) : b.Text)}]({b.Url})"; b.Url = ""; }
            }
            foreach (var p in pageOf.Values.Distinct())
            {
                // NewPage가 끝에 붙인 page 블록과 본문 링크가 겹치면 본문 쪽만 남김
                var links = p.Blocks.Where(b => b.Type == NoteLogic.PageLink).GroupBy(b => b.PageId).Where(g => g.Count() > 1);
                foreach (var g in links.ToList()) foreach (var extra in g.Skip(1).ToList()) p.Blocks.Remove(extra);
                // 데이터베이스 행이 부모 본문에 page 블록으로 들어가면 안 됨
                if (p.IsDatabase) p.Blocks.RemoveAll(b => b.Type == NoteLogic.PageLink);
            }
            return res;
        }

        static string ReadText(byte[] b)
        {
            var s = Encoding.UTF8.GetString(b);
            return s.Length > 0 && s[0] == '﻿' ? s[1..] : s;
        }

        static void FillFromMarkdown(NoteData d, Files f, NotePage page, string file, Result res, List<(NoteBlock, string)> links, NotePage? db)
        {
            var bytes = f.Get(file);
            if (bytes == null) return;
            var md = ReadText(bytes);
            var lines = md.Replace("\r\n", "\n").Split('\n').ToList();
            // 첫 줄 "# 제목"은 페이지 제목
            int start = 0;
            while (start < lines.Count && lines[start].Trim() == "") start++;
            if (start < lines.Count && lines[start].StartsWith("# "))
            {
                var t = lines[start][2..].Trim();
                if (page.Title == "" || CleanName(page.Title) == "" || t.Length > 0) page.Title = t;
                start++;
            }
            // 데이터베이스 행: 제목 다음의 "속성: 값" 줄은 빼기 (값은 CSV에서 옴)
            if (db != null)
            {
                while (start < lines.Count && lines[start].Trim() == "") start++;
                var names = db.Props.Select(p => p.Name).ToHashSet();
                while (start < lines.Count && lines[start].Contains(": ") && names.Contains(lines[start][..lines[start].IndexOf(": ")]))
                    start++;
            }
            var blocks = ParseMarkdown(string.Join("\n", lines.Skip(start)));
            var dir = Dir(file);
            foreach (var b in blocks)
            {
                if (b.Type == NoteLogic.Image && b.Url != "" && !b.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    var rel = Norm((dir == "" ? "" : dir + "/") + Uri.UnescapeDataString(b.Url));
                    if (f.Get(rel) is { } img) { b.Url = SaveFile(page.Id, rel.Split('/').Last(), img); res.Images++; }
                    else res.Warnings.Add($"그림을 못 찾음: {rel}");
                }
                else if (b.Type == NoteLogic.PageLink && b.Url != "")
                {
                    links.Add((b, Norm((dir == "" ? "" : dir + "/") + Uri.UnescapeDataString(b.Url))));
                }
            }
            page.Blocks.AddRange(blocks);
        }

        // ═════════ 마크다운 → 블록 ═════════
        static readonly Regex ImgLine = new(@"^!\[(?<alt>[^\]]*)\]\((?<u>[^)]+)\)\s*$", RegexOptions.Compiled);
        static readonly Regex LinkLine = new(@"^\[(?<t>[^\]]*)\]\((?<u>[^)]+)\)\s*$", RegexOptions.Compiled);
        static readonly Regex NumLine = new(@"^\d+[.)]\s+", RegexOptions.Compiled);

        static int IndentOf(string line, out string rest)
        {
            int sp = 0, i = 0;
            for (; i < line.Length; i++) { if (line[i] == ' ') sp++; else if (line[i] == '\t') sp += 4; else break; }
            rest = line[i..];
            return (sp + 1) / 4 + (sp % 4 == 2 && sp < 4 ? 1 : 0);
        }

        public static List<NoteBlock> ParseMarkdown(string md)
        {
            var res = new List<NoteBlock>();
            var lines = (md ?? "").Replace("\r\n", "\n").Split('\n');
            NoteBlock? para = null;   // 이어지는 글 줄
            for (int i = 0; i < lines.Length; i++)
            {
                var raw = lines[i];
                var level = IndentOf(raw, out var line);
                var t = line.TrimEnd();
                if (t == "") { para = null; continue; }

                // 코드 ```
                if (t.StartsWith("```"))
                {
                    var b = new NoteBlock { Type = NoteLogic.Code, Lang = t[3..].Trim(), Level = level };
                    var sb = new List<string>();
                    for (i++; i < lines.Length && !lines[i].Trim().StartsWith("```"); i++)
                        sb.Add(lines[i].Length >= level * 4 && lines[i][..Math.Min(level * 4, lines[i].Length)].Trim() == "" ? lines[i][Math.Min(level * 4, lines[i].Length)..] : lines[i]);
                    b.Text = string.Join("\n", sb);
                    res.Add(b); para = null; continue;
                }
                // 콜아웃 (노션은 <aside>로 내보냄)
                if (t.StartsWith("<aside>"))
                {
                    var inner = new List<string>();
                    var first = t[7..];
                    if (first.Contains("</aside>")) inner.Add(first[..first.IndexOf("</aside>")]);
                    else
                    {
                        if (first.Trim() != "") inner.Add(first);
                        for (i++; i < lines.Length && !lines[i].Contains("</aside>"); i++) inner.Add(lines[i].Trim());
                        if (i < lines.Length) { var last = lines[i][..lines[i].IndexOf("</aside>")]; if (last.Trim() != "") inner.Add(last.Trim()); }
                    }
                    var text = string.Join("\n", inner).Trim();
                    var cb = new NoteBlock { Type = NoteLogic.Callout, Level = level, Emoji = "💡" };
                    // 맨 앞 이모지
                    var m = Regex.Match(text, @"^(<img[^>]*>|\p{So}️?|[\uD800-\uDBFF][\uDC00-\uDFFF]️?)\s*");
                    if (m.Success) { cb.Emoji = m.Value.StartsWith("<img") ? "💡" : m.Value.Trim(); text = text[m.Length..]; }
                    cb.Text = Regex.Replace(text, @"\n{2,}", "\n").Trim();
                    res.Add(cb); para = null; continue;
                }
                // 토글 (HTML 내보내기 모양)
                if (t.StartsWith("<details>"))
                {
                    var m = Regex.Match(t, "<summary>(.*?)</summary>");
                    res.Add(new NoteBlock { Type = NoteLogic.Toggle, Level = level, Text = m.Success ? m.Groups[1].Value : "" });
                    para = null; continue;
                }
                if (t is "</details>" or "<details>" or "</summary>") continue;
                // 표
                if (t.StartsWith("|") && i + 1 < lines.Length && Regex.IsMatch(lines[i + 1].Trim(), @"^\|?\s*:?-{2,}"))
                {
                    var b = new NoteBlock { Type = NoteLogic.Table, Level = level };
                    b.Rows.Add(Cells(t));
                    for (i += 2; i < lines.Length && lines[i].Trim().StartsWith("|"); i++) b.Rows.Add(Cells(lines[i].Trim()));
                    i--;
                    NoteLogic.EnsureTable(b);
                    res.Add(b); para = null; continue;
                }
                if (t is "---" or "***" or "___") { res.Add(new NoteBlock { Type = NoteLogic.Divider, Level = level }); para = null; continue; }
                if (t.StartsWith("#### ")) { res.Add(new NoteBlock { Type = NoteLogic.H3, Level = level, Text = t[5..].Trim() }); para = null; continue; }
                if (t.StartsWith("### ")) { res.Add(new NoteBlock { Type = NoteLogic.H3, Level = level, Text = t[4..].Trim() }); para = null; continue; }
                if (t.StartsWith("## ")) { res.Add(new NoteBlock { Type = NoteLogic.H2, Level = level, Text = t[3..].Trim() }); para = null; continue; }
                if (t.StartsWith("# ")) { res.Add(new NoteBlock { Type = NoteLogic.H1, Level = level, Text = t[2..].Trim() }); para = null; continue; }
                var todo = Regex.Match(t, @"^[-*+]\s+\[( |x|X)\]\s?(.*)$");
                if (todo.Success) { res.Add(new NoteBlock { Type = NoteLogic.Todo, Level = level, Checked = todo.Groups[1].Value != " ", Text = todo.Groups[2].Value }); para = null; continue; }
                if (Regex.IsMatch(t, @"^[-*+]\s+"))
                {
                    var text = Regex.Replace(t, @"^[-*+]\s+", "");
                    // 노션 마크다운의 토글은 글머리 + 아래 들여쓴 줄
                    var b = new NoteBlock { Type = NoteLogic.Bullet, Level = level, Text = text };
                    res.Add(b); para = b; continue;
                }
                if (NumLine.IsMatch(t)) { var b = new NoteBlock { Type = NoteLogic.Number, Level = level, Text = NumLine.Replace(t, "") }; res.Add(b); para = b; continue; }
                if (t.StartsWith(">"))
                {
                    var q = new List<string> { t.TrimStart('>').TrimStart() };
                    while (i + 1 < lines.Length && lines[i + 1].TrimStart().StartsWith(">")) { i++; q.Add(lines[i].TrimStart().TrimStart('>').TrimStart()); }
                    res.Add(new NoteBlock { Type = NoteLogic.Quote, Level = level, Text = string.Join("\n", q).Trim() });
                    para = null; continue;
                }
                var img = ImgLine.Match(t);
                if (img.Success) { res.Add(new NoteBlock { Type = NoteLogic.Image, Level = level, Text = img.Groups["alt"].Value, Url = img.Groups["u"].Value.Trim('<', '>') }); para = null; continue; }
                var link = LinkLine.Match(t);
                if (link.Success)
                {
                    var u = link.Groups["u"].Value;
                    var dec = Uri.UnescapeDataString(u);
                    if (!u.Contains("://") && (dec.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || dec.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)))
                    { res.Add(new NoteBlock { Type = NoteLogic.PageLink, Level = level, Text = link.Groups["t"].Value, Url = u }); para = null; continue; }
                    if (u.Contains("://") && (link.Groups["t"].Value == u || link.Groups["t"].Value == ""))
                    { res.Add(new NoteBlock { Type = NoteLogic.Bookmark, Level = level, Url = u }); para = null; continue; }
                }
                // 글 (바로 앞 줄과 이어지면 줄바꿈으로 붙임)
                if (para != null && para.Type == NoteLogic.Text && para.Level == level) { para.Text += "\n" + t.Trim(); continue; }
                var pb = new NoteBlock { Type = NoteLogic.Text, Level = level, Text = t.Trim() };
                res.Add(pb); para = pb;
            }
            // 글머리 아래 들여쓴 하위 블록이 있으면 노션 토글이었을 가능성 → 글머리 그대로 둠 (모양 같음)
            return res;
        }

        static List<string> Cells(string row)
        {
            var t = row.Trim();
            if (t.StartsWith("|")) t = t[1..];
            if (t.EndsWith("|") && !t.EndsWith("\\|")) t = t[..^1];
            var cells = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\\' && i + 1 < t.Length && t[i + 1] == '|') { sb.Append('|'); i++; }
                else if (t[i] == '|') { cells.Add(sb.ToString().Trim()); sb.Clear(); }
                else sb.Append(t[i]);
            }
            cells.Add(sb.ToString().Trim());
            return cells.Select(c => c.Replace("<br>", "\n")).ToList();
        }

        // ═════════ CSV → 데이터베이스 ═════════
        public static List<List<string>> ParseCsv(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (q)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') q = false;
                    else sb.Append(c);
                }
                else if (c == '"') q = true;
                else if (c == ',') { row.Add(sb.ToString()); sb.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(sb.ToString()); sb.Clear();
                    if (row.Count > 1 || row[0] != "") rows.Add(row);
                    row = new();
                }
                else sb.Append(c);
            }
            if (sb.Length > 0 || row.Count > 0) { row.Add(sb.ToString()); if (row.Count > 1 || row[0] != "") rows.Add(row); }
            return rows;
        }

        static readonly string[] DateFormats =
        {
            "MMMM d, yyyy", "MMMM d, yyyy h:mm tt", "MMMM d, yyyy H:mm", "yyyy/MM/dd", "yyyy/MM/dd H:mm", "yyyy-MM-dd", "yyyy-MM-dd HH:mm",
            "yyyy년 M월 d일", "yyyy년 M월 d일 tt h:mm", "yyyy년 M월 d일 H:mm", "M/d/yyyy", "M/d/yyyy h:mm tt", "yyyy.MM.dd", "yyyy. M. d.",
        };

        public static string? NormDate(string v)
        {
            var parts = v.Split('→').Select(s => s.Trim()).ToList();
            var outp = new List<string>();
            foreach (var s in parts)
            {
                var s2 = Regex.Replace(s, @"\s*\(.*\)$", "");   // "(GMT+9)" 같은 꼬리
                if (DateTime.TryParseExact(s2, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d)
                    || DateTime.TryParseExact(s2, DateFormats, new CultureInfo("ko-KR"), DateTimeStyles.AllowWhiteSpaces, out d))
                    outp.Add(d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd") : d.ToString("yyyy-MM-dd HH:mm"));
                else return null;
            }
            return outp.Count == 0 ? null : string.Join(" → ", outp);
        }

        static void FillDatabase(NoteData d, Files f, NotePage db, string file, Result res)
        {
            var bytes = f.Get(file);
            if (bytes == null) return;
            var rows = ParseCsv(ReadText(bytes));
            if (rows.Count == 0) return;
            var head = rows[0];
            var data = rows.Skip(1).ToList();
            db.Props.Clear();
            var props = new List<NoteProp?> { null };   // 첫 칸 = 이름(제목)
            for (int c = 1; c < head.Count; c++)
            {
                var vals = data.Select(r => c < r.Count ? r[c].Trim() : "").Where(v => v != "").ToList();
                var p = new NoteProp { Name = head[c].Trim(), Type = GuessType(vals, head[c]) };
                if (p.Type is NoteLogic.PSelect or NoteLogic.PMulti)
                    p.Options = vals.SelectMany(v => p.Type == NoteLogic.PMulti ? NoteLogic.Multi(v) : new List<string> { v }).Distinct().ToList();
                db.Props.Add(p); props.Add(p);
            }
            foreach (var r in data)
            {
                var title = r.Count > 0 ? r[0].Trim() : "";
                var row = NoteLogic.AddRow(d, db, null, title);
                for (int c = 1; c < head.Count && c < r.Count; c++)
                {
                    var p = props[c]!;
                    var v = r[c].Trim();
                    if (p.Type == NoteLogic.PCheck) v = v is "Yes" or "yes" or "true" or "예" or "✓" ? "true" : "";
                    else if (p.Type == NoteLogic.PDate) v = NormDate(v) ?? v;
                    else if (p.Type == NoteLogic.PNumber) v = v.Replace(",", "").Replace("₩", "").Replace("$", "").Replace("%", "").Trim();
                    NoteLogic.SetValue(row, p.Id, v);
                }
                res.Rows++;
            }
            db.Views.Add(new NoteView { Name = "표", Kind = NoteLogic.VTable });
            if (db.Props.FirstOrDefault(p => p.Type is NoteLogic.PSelect) is { } sel) db.Views.Add(new NoteView { Name = "보드", Kind = NoteLogic.VBoard, GroupBy = sel.Id });
            if (db.Props.FirstOrDefault(p => p.Type == NoteLogic.PDate) is { } dt) db.Views.Add(new NoteView { Name = "달력", Kind = NoteLogic.VCalendar, DateProp = dt.Id });
        }

        static string GuessType(List<string> vals, string name)
        {
            if (vals.Count == 0) return NoteLogic.PText;
            if (vals.All(v => v is "Yes" or "No" or "yes" or "no" or "예" or "아니요")) return NoteLogic.PCheck;
            if (vals.All(v => decimal.TryParse(v.Replace(",", "").Replace("₩", "").Replace("$", "").Replace("%", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out _))) return NoteLogic.PNumber;
            if (vals.All(v => NormDate(v) != null)) return NoteLogic.PDate;
            if (vals.All(v => Uri.TryCreate(v, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http"))) return NoteLogic.PUrl;
            var lname = name.ToLowerInvariant();
            if (lname.Contains("created") || lname.Contains("edited") || lname.Contains("생성") || lname.Contains("편집")) return NoteLogic.PText;
            if (vals.Any(v => v.Length > 40)) return NoteLogic.PText;
            if (vals.Any(v => v.Contains(", ")))
            {
                var items = vals.SelectMany(NoteLogic.Multi).ToList();
                if (items.Distinct().Count() <= Math.Max(12, items.Count / 2)) return NoteLogic.PMulti;
                return NoteLogic.PText;
            }
            var distinct = vals.Distinct().Count();
            bool selectName = Regex.IsMatch(lname, "상태|분류|종류|단계|우선|중요|카테고리|status|category|type|priority|stage|tag|label|kind");
            if (distinct <= 15 && vals.All(v => v.Length <= 20) && (distinct < vals.Count || selectName)) return NoteLogic.PSelect;
            return NoteLogic.PText;
        }
    }
}
