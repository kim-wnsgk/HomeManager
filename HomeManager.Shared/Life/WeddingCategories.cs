namespace HomeManager.Wedding
{
    /// <summary>
    /// 결혼 준비 분류를 사용자가 편집 (PC·폰·맥 공통). 편집하기 전에는 장부별 기본 분류(WeddingBooks.Categories)를 씀.
    /// 바꾼 목록은 WeddingData.Categories / IncomeCategories에 저장되어 동기화됨.
    /// 이름 바꾸기·지우기는 그 분류를 쓰던 항목도 함께 고침. 저장은 부르는 쪽에서 한 번.
    /// </summary>
    public static class WeddingCategories
    {
        /// <summary>장부의 지금 분류 목록 (편집했으면 그것, 아니면 기본)</summary>
        public static string[] List(WeddingData d, string book) =>
            d.Categories.TryGetValue(book, out var l) && l.Count > 0 ? l.ToArray() : WeddingBooks.Categories(book);

        /// <summary>기본 분류에서 바꿨는지</summary>
        public static bool IsCustom(WeddingData d, string book) => d.Categories.TryGetValue(book, out var l) && l.Count > 0;

        /// <summary>수입 분류 목록 (결혼 장부)</summary>
        public static string[] IncomeList(WeddingData d) => (d.IncomeCategories ?? WeddingBooks.DefaultIncomeCategories.ToList()).ToArray();

        /// <summary>이 분류가 수입인지 (결혼 장부만 수입이 있음)</summary>
        public static bool IsIncome(WeddingData d, string book, string cat) =>
            book == WeddingBooks.Wedding && IncomeList(d).Contains(cat);

        /// <summary>그 분류를 쓰는 항목 수</summary>
        public static int UseCount(WeddingData d, string book, string cat) => d.Items.Count(i => i.Book == book && i.Category == cat);

        private static List<string> Editable(WeddingData d, string book)
        {
            if (!IsCustom(d, book)) d.Categories[book] = WeddingBooks.Categories(book).ToList();
            return d.Categories[book];
        }

        private static List<string> EditableIncome(WeddingData d) => d.IncomeCategories ??= WeddingBooks.DefaultIncomeCategories.ToList();

        /// <summary>이름 확인: 잘못됐으면 안내 글, 괜찮으면 null</summary>
        public static string? Check(WeddingData d, string book, string name, string? except = null)
        {
            name = (name ?? "").Trim();
            if (name == "") return "분류 이름을 적어 주세요";
            if (name.Length > 20) return "분류 이름은 20자까지예요";
            if (name != except && List(d, book).Contains(name)) return $"'{name}' 분류가 이미 있어요";
            return null;
        }

        /// <summary>새 분류 추가 (맨 끝, '기타'가 끝에 있으면 그 앞)</summary>
        public static string? Add(WeddingData d, string book, string name, bool income = false)
        {
            if (Check(d, book, name) is { } err) return err;
            name = name.Trim();
            var l = Editable(d, book);
            var at = l.Count > 0 && l[^1] == "기타" ? l.Count - 1 : l.Count;
            l.Insert(at, name);
            if (income && book == WeddingBooks.Wedding) SetIncome(d, book, name, true);
            return null;
        }

        /// <summary>이름 바꾸기 — 그 분류를 쓰던 항목도 새 이름으로</summary>
        public static string? Rename(WeddingData d, string book, string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            if (newName == oldName) return null;
            if (Check(d, book, newName, oldName) is { } err) return err;
            var l = Editable(d, book);
            var k = l.IndexOf(oldName);
            if (k < 0) return "분류를 찾을 수 없어요";
            l[k] = newName;
            foreach (var i in d.Items.Where(i => i.Book == book && i.Category == oldName)) i.Category = newName;
            if (book == WeddingBooks.Wedding && IncomeList(d).Contains(oldName))
            {
                var inc = EditableIncome(d);
                inc.Remove(oldName); inc.Add(newName);
            }
            return null;
        }

        /// <summary>지울 때 그 분류의 항목이 옮겨 갈 분류 ('기타', 없으면 남은 첫 분류)</summary>
        public static string? MoveTarget(WeddingData d, string book, string cat)
        {
            var rest = List(d, book).Where(c => c != cat).ToList();
            return rest.Contains("기타") ? "기타" : rest.FirstOrDefault();
        }

        /// <summary>분류 지우기 — 쓰던 항목은 MoveTarget으로 옮김. 마지막 하나는 못 지움</summary>
        public static string? Remove(WeddingData d, string book, string cat)
        {
            var target = MoveTarget(d, book, cat);
            if (target == null) return "분류는 하나 이상 있어야 해요";
            var l = Editable(d, book);
            l.Remove(cat);
            foreach (var i in d.Items.Where(i => i.Book == book && i.Category == cat))
            {
                i.Category = target;
                WeddingLogic.FixUp(i, d);
            }
            if (book == WeddingBooks.Wedding && IncomeList(d).Contains(cat)) EditableIncome(d).Remove(cat);
            return null;
        }

        /// <summary>순서 바꾸기 (dir: -1 위로, +1 아래로)</summary>
        public static void Move(WeddingData d, string book, string cat, int dir)
        {
            var l = Editable(d, book);
            var k = l.IndexOf(cat);
            var j = k + dir;
            if (k < 0 || j < 0 || j >= l.Count) return;
            (l[k], l[j]) = (l[j], l[k]);
        }

        /// <summary>수입 분류로 정하기/풀기 (결혼 장부) — 그 분류 항목의 수입/지출도 다시 맞춤</summary>
        public static void SetIncome(WeddingData d, string book, string cat, bool income)
        {
            if (book != WeddingBooks.Wedding) return;
            var inc = EditableIncome(d);
            if (income && !inc.Contains(cat)) inc.Add(cat);
            if (!income) inc.Remove(cat);
            foreach (var i in d.Items.Where(i => i.Book == book && i.Category == cat)) WeddingLogic.FixUp(i, d);
        }

        /// <summary>기본 분류로 되돌리기 (기본에 없는 분류를 쓰던 항목은 그대로 두고, 목록에는 따로 보임)</summary>
        public static void Reset(WeddingData d, string book)
        {
            d.Categories.Remove(book);
            if (book == WeddingBooks.Wedding) d.IncomeCategories = null;
            foreach (var i in d.Items.Where(i => i.Book == book)) WeddingLogic.FixUp(i, d);
        }
    }
}
