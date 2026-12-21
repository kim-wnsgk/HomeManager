using System.Globalization;
using System.Text;

namespace HomeManager.Notes
{
    /// <summary>
    /// 노션 비슷한 수식 계산기. 예: prop("가격") * prop("개수"), if(prop("완료"), "✅", "⏳"),
    /// dateBetween(prop("마감"), now(), "days"), concat(prop("이름"), " 님").
    /// 연산: + - * / % ^, == != &gt; &lt; &gt;= &lt;=, and or not (&amp;&amp; || !), a ? b : c
    /// </summary>
    public static class NoteFormula
    {
        public static readonly (string Name, string Hint)[] Help =
        {
            ("prop(\"이름\")", "속성 값"), ("if(조건, 참, 거짓)", "조건에 따라"), ("concat(a, b, …)", "글 잇기"),
            ("length(글)", "글자 수"), ("contains(글, 찾기)", "들어 있나"), ("replace(글, 찾기, 바꿀 것)", "바꾸기"),
            ("upper · lower", "대·소문자"), ("round(수, 자리)", "반올림"), ("floor · ceil · abs", "내림·올림·절댓값"),
            ("min · max · sum(…)", "최소·최대·합"), ("now() · today()", "지금·오늘"), ("dateAdd(날짜, 수, \"days\")", "날짜 더하기"),
            ("dateBetween(a, b, \"days\")", "날짜 차이 (years·months·weeks·days·hours)"), ("formatDate(날짜, \"yyyy.MM.dd\")", "날짜 모양"),
            ("year · month · day · weekday", "날짜 부분"), ("empty(값)", "비어 있나"), ("toNumber · format", "숫자로·글로"),
        };

        /// <summary>계산해서 글로 (틀리면 "⚠ 설명")</summary>
        public static string Run(string expr, NoteData d, NotePage db, NotePage row)
        {
            try { return Show(Eval(expr, name => PropValue(d, db, row, name))); }
            catch (Exception ex) { return "⚠ " + ex.Message; }
        }

        public static object? Eval(string expr, Func<string, object?> prop) => new Parser(expr, prop).ParseAll();

        static object? PropValue(NoteData d, NotePage db, NotePage row, string name)
        {
            if (name is "이름" or "Name" or "title" && db.Props.All(p => p.Name != name)) return row.Title;
            var p = db.Props.FirstOrDefault(x => x.Name == name) ?? db.Props.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new Exception($"'{name}' 속성이 없어요");
            var v = NoteLogic.Value(row, p.Id);
            return p.Type switch
            {
                NoteLogic.PNumber => NoteLogic.Num(v),
                NoteLogic.PCheck => v == "true",
                NoteLogic.PDate or NoteLogic.PCreated or NoteLogic.PEdited => NoteLogic.DateOf(v),
                NoteLogic.PRelation => NoteLogic.Display(p, v),
                NoteLogic.PFormula or NoteLogic.PRollup => NoteLogic.Num(v) is { } n ? n : v,
                _ => v,
            };
        }

        public static string Show(object? v) => v switch
        {
            null => "",
            bool b => b ? "true" : "false",
            decimal n => n.ToString("0.##########", CultureInfo.InvariantCulture),
            DateTime t => NoteLogic.FormatDate(t),
            _ => v.ToString() ?? "",
        };

        // ── 계산 ──
        sealed class Parser
        {
            readonly string s; int i; readonly Func<string, object?> prop;
            public Parser(string s, Func<string, object?> prop) { this.s = s; this.prop = prop; }

            public object? ParseAll()
            {
                var v = Ternary();
                Skip();
                if (i < s.Length) throw new Exception($"'{s[i]}' 근처가 이상해요");
                return v;
            }

            void Skip() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
            bool Eat(string t)
            {
                Skip();
                if (string.CompareOrdinal(s, i, t, 0, t.Length) != 0) return false;
                // 글자 연산자(and·or·not)는 낱말이 끝나야
                if (char.IsLetter(t[0]) && i + t.Length < s.Length && (char.IsLetterOrDigit(s[i + t.Length]) || s[i + t.Length] == '_')) return false;
                i += t.Length; return true;
            }

            object? Ternary()
            {
                var c = Or();
                if (Eat("?")) { var a = Ternary(); if (!Eat(":")) throw new Exception("':'가 필요해요"); var b = Ternary(); return Truthy(c) ? a : b; }
                return c;
            }
            object? Or() { var a = And(); while (Eat("||") || Eat("or")) { var b = And(); a = Truthy(a) || Truthy(b); } return a; }
            object? And() { var a = Cmp(); while (Eat("&&") || Eat("and")) { var b = Cmp(); a = Truthy(a) && Truthy(b); } return a; }
            object? Cmp()
            {
                var a = Add();
                while (true)
                {
                    if (Eat("==")) a = Same(a, Add());
                    else if (Eat("!=")) a = !Same(a, Add());
                    else if (Eat(">=")) a = Compare(a, Add()) >= 0;
                    else if (Eat("<=")) a = Compare(a, Add()) <= 0;
                    else if (Eat(">")) a = Compare(a, Add()) > 0;
                    else if (Eat("<")) a = Compare(a, Add()) < 0;
                    else return a;
                }
            }
            object? Add()
            {
                var a = Mul();
                while (true)
                {
                    if (Eat("+")) { var b = Mul(); a = a is string || b is string ? Show(a) + Show(b) : a is DateTime t && b is decimal n ? t.AddDays((double)n) : (object)(N(a) + N(b)); }
                    else if (Eat("-")) { var b = Mul(); a = a is DateTime t1 && b is DateTime t2 ? (decimal)(t1 - t2).TotalDays : a is DateTime t && b is decimal n ? t.AddDays(-(double)n) : (object)(N(a) - N(b)); }
                    else return a;
                }
            }
            object? Mul()
            {
                var a = Pow();
                while (true)
                {
                    if (Eat("*")) a = N(a) * N(Pow());
                    else if (Eat("/")) { var b = N(Pow()); if (b == 0) throw new Exception("0으로 나눌 수 없어요"); a = N(a) / b; }
                    else if (Eat("%")) { var b = N(Pow()); if (b == 0) throw new Exception("0으로 나눌 수 없어요"); a = N(a) % b; }
                    else return a;
                }
            }
            object? Pow() { var a = Unary(); if (Eat("^")) { var b = Pow(); return (decimal)Math.Pow((double)N(a), (double)N(b)); } return a; }
            object? Unary()
            {
                if (Eat("-")) return -N(Unary());
                if (Eat("+")) return N(Unary());
                if (Eat("!") || Eat("not")) return !Truthy(Unary());
                return Atom();
            }
            object? Atom()
            {
                Skip();
                if (i >= s.Length) throw new Exception("수식이 끝나지 않았어요");
                var ch = s[i];
                if (ch == '(') { i++; var v = Ternary(); if (!Eat(")")) throw new Exception("')'가 필요해요"); return v; }
                if (ch is '"' or '\'' or '“' or '”')
                {
                    var close = ch is '“' ? '”' : ch;
                    i++;
                    var sb = new StringBuilder();
                    while (i < s.Length && s[i] != close && !(close == '"' && s[i] == '”'))
                    {
                        if (s[i] == '\\' && i + 1 < s.Length) { i++; sb.Append(s[i] == 'n' ? '\n' : s[i]); }
                        else sb.Append(s[i]);
                        i++;
                    }
                    if (i >= s.Length) throw new Exception("따옴표가 닫히지 않았어요");
                    i++;
                    return sb.ToString();
                }
                if (char.IsDigit(ch) || ch == '.')
                {
                    int st = i;
                    while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                    return decimal.Parse(s[st..i], CultureInfo.InvariantCulture);
                }
                if (char.IsLetter(ch) || ch == '_')
                {
                    int st = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    var name = s[st..i];
                    if (name == "true") return true;
                    if (name == "false") return false;
                    if (!Eat("(")) throw new Exception($"'{name}'를 모르겠어요 (속성은 prop(\"{name}\"))");
                    var raw = new List<object?>();
                    if (!Eat(")"))
                    {
                        do raw.Add(Ternary()); while (Eat(","));
                        if (!Eat(")")) throw new Exception($"{name}(…)의 ')'가 필요해요");
                    }
                    return Call(name, raw);
                }
                throw new Exception($"'{ch}' 근처가 이상해요");
            }

            object? Call(string f, List<object?> a)
            {
                object? A(int k) => k < a.Count ? a[k] : throw new Exception($"{f}에 값이 모자라요");
                switch (f.ToLowerInvariant())
                {
                    case "prop": return prop(Show(A(0)));
                    case "if": return Truthy(A(0)) ? A(1) : a.Count > 2 ? a[2] : null;
                    case "ifs": for (int k = 0; k + 1 < a.Count; k += 2) if (Truthy(a[k])) return a[k + 1]; return a.Count % 2 == 1 ? a[^1] : null;
                    case "concat": return string.Concat(a.Select(Show));
                    case "join": return string.Join(Show(A(0)), a.Skip(1).Select(Show));
                    case "length": return (decimal)Show(A(0)).Length;
                    case "contains": return Show(A(0)).Contains(Show(A(1)), StringComparison.OrdinalIgnoreCase);
                    case "replace": case "replaceall": return Show(A(0)).Replace(Show(A(1)), Show(A(2)));
                    case "upper": return Show(A(0)).ToUpperInvariant();
                    case "lower": return Show(A(0)).ToLowerInvariant();
                    case "trim": return Show(A(0)).Trim();
                    case "slice": case "substring": { var t = Show(A(0)); int st = Math.Clamp((int)N(A(1)), 0, t.Length); int en = a.Count > 2 ? Math.Clamp((int)N(a[2]), st, t.Length) : t.Length; return t[st..en]; }
                    case "round": return Math.Round(N(A(0)), a.Count > 1 ? (int)N(a[1]) : 0, MidpointRounding.AwayFromZero);
                    case "floor": return Math.Floor(N(A(0)));
                    case "ceil": return Math.Ceiling(N(A(0)));
                    case "abs": return Math.Abs(N(A(0)));
                    case "sqrt": return (decimal)Math.Sqrt((double)N(A(0)));
                    case "min": return a.Count == 0 ? null : a.Select(N).Min();
                    case "max": return a.Count == 0 ? null : a.Select(N).Max();
                    case "sum": case "add": return a.Select(N).Sum();
                    case "now": return DateTime.Now;
                    case "today": return DateTime.Today;
                    case "empty": return A(0) is null || Show(A(0)).Trim() == "" || A(0) is false || (A(0) is decimal z && z == 0);
                    case "tonumber": return NoteLogic.Num(Show(A(0))) ?? (A(0) is bool bb ? (bb ? 1 : 0) : 0);
                    case "format": return A(0) is decimal fd ? fd.ToString("#,0.##", CultureInfo.InvariantCulture) : Show(A(0));
                    case "year": return (decimal)D(A(0)).Year;
                    case "month": return (decimal)D(A(0)).Month;
                    case "day": case "date": return (decimal)D(A(0)).Day;
                    case "hour": return (decimal)D(A(0)).Hour;
                    case "minute": return (decimal)D(A(0)).Minute;
                    case "weekday": return "일월화수목금토"[(int)D(A(0)).DayOfWeek].ToString();
                    case "dateadd": return AddUnit(D(A(0)), N(A(1)), a.Count > 2 ? Show(a[2]) : "days");
                    case "datesubtract": return AddUnit(D(A(0)), -N(A(1)), a.Count > 2 ? Show(a[2]) : "days");
                    case "datebetween":
                    {
                        var x = D(A(0)); var y = D(A(1)); var u = a.Count > 2 ? Show(a[2]).ToLowerInvariant() : "days";
                        return u switch
                        {
                            "years" or "year" or "년" => (decimal)(x.Year - y.Year - (x.DayOfYear < y.DayOfYear ? 1 : 0)),
                            "months" or "month" or "달" or "개월" => (decimal)((x.Year - y.Year) * 12 + x.Month - y.Month - (x.Day < y.Day ? 1 : 0)),
                            "weeks" or "week" or "주" => (decimal)Math.Truncate((x - y).TotalDays / 7),
                            "hours" or "hour" or "시간" => (decimal)Math.Truncate((x - y).TotalHours),
                            "minutes" or "minute" or "분" => (decimal)Math.Truncate((x - y).TotalMinutes),
                            _ => (decimal)Math.Truncate((x.Date - y.Date).TotalDays),
                        };
                    }
                    case "formatdate": return D(A(0)).ToString(a.Count > 1 ? Show(a[1]) : "yyyy-MM-dd", CultureInfo.GetCultureInfo("ko-KR"));
                    case "parsedate": return D(A(0));
                    default: throw new Exception($"'{f}' 함수는 없어요");
                }
            }

            static DateTime AddUnit(DateTime t, decimal n, string unit) => unit.ToLowerInvariant() switch
            {
                "years" or "year" or "년" => t.AddYears((int)n),
                "months" or "month" or "달" or "개월" => t.AddMonths((int)n),
                "weeks" or "week" or "주" => t.AddDays((double)n * 7),
                "hours" or "hour" or "시간" => t.AddHours((double)n),
                "minutes" or "minute" or "분" => t.AddMinutes((double)n),
                _ => t.AddDays((double)n),
            };

            static DateTime D(object? v) => v switch
            {
                DateTime t => t,
                string st when NoteLogic.DateOf(st) is { } t2 => t2,
                _ => throw new Exception("날짜가 필요해요"),
            };
        }

        static decimal N(object? v) => v switch
        {
            null => 0,
            decimal d => d,
            bool b => b ? 1 : 0,
            string s when s.Trim() == "" => 0,
            string s when NoteLogic.Num(s) is { } n => n,
            _ => throw new Exception($"'{Show(v)}'는 숫자가 아니에요"),
        };

        static bool Truthy(object? v) => v switch
        {
            null => false,
            bool b => b,
            decimal d => d != 0,
            string s => s != "" && s != "false",
            _ => true,
        };

        static bool Same(object? a, object? b) =>
            a is decimal || b is decimal ? (a is null && b is null) || (TryN(a) is { } x && TryN(b) is { } y && x == y)
            : a is DateTime ta && b is DateTime tb ? ta == tb
            : a is bool || b is bool ? Truthy(a) == Truthy(b)
            : Show(a) == Show(b);

        static decimal? TryN(object? v) { try { return N(v); } catch { return null; } }

        static int Compare(object? a, object? b) =>
            a is DateTime ta && b is DateTime tb ? ta.CompareTo(tb)
            : TryN(a) is { } x && TryN(b) is { } y && !(a is string sa && NoteLogic.Num(sa) == null) ? x.CompareTo(y)
            : string.Compare(Show(a), Show(b), StringComparison.CurrentCulture);
    }
}
