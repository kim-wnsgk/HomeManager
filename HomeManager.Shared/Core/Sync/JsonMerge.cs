using System.Text.Json.Nodes;

namespace HomeManager.Core.Sync
{
    /// <summary>
    /// 3방향 병합: 마지막으로 맞춘 상태(base) 기준으로 내 PC(local)와 GitHub(remote)의 변경을 합칩니다.
    /// - Id(없으면 Name)가 있는 목록은 항목 단위로 합침: 추가는 양쪽 다 살리고, 지운 건 지우고,
    ///   같은 항목을 양쪽에서 고쳤으면 필드 단위로 합침 (같은 필드를 둘 다 고쳤으면 내 PC 우선)
    /// - 글자 목록(분류 등)은 추가/삭제를 각각 반영
    /// </summary>
    public static class JsonMerge
    {
        public class Report
        {
            public int RemoteApplied;   // GitHub 쪽 변경을 내 PC에 반영한 수
            public int LocalApplied;    // 내 PC 변경을 GitHub에 올린 수
            public int Conflicts;       // 같은 값을 양쪽에서 다르게 고친 수 (내 PC 우선)
            /// <summary>충돌 자세히: 어느 항목(Item)의 어느 칸(Path)을, 남긴 값(Kept, 이 기기)과 빠진 값(Lost, 다른 기기)</summary>
            public List<ConflictInfo> Details { get; } = new();
        }

        public record ConflictInfo(string Path, JsonObject? Item, string Kept, string Lost, bool Revived = false);

        public static JsonNode? Merge(JsonNode? b, JsonNode? l, JsonNode? r, Report rep) => Merge(b, l, r, rep, "", null);

        private static JsonNode? Merge(JsonNode? b, JsonNode? l, JsonNode? r, Report rep, string path, JsonObject? item)
        {
            if (Eq(l, r)) return Clone(l);
            if (Eq(b, l)) { rep.RemoteApplied++; return Clone(r); }
            if (Eq(b, r)) { rep.LocalApplied++; return Clone(l); }

            if (l is JsonObject lo && r is JsonObject ro)
            {
                var bo = b as JsonObject;
                var result = new JsonObject();
                var keys = ro.Select(p => p.Key).Concat(lo.Select(p => p.Key)).Distinct().ToList();
                foreach (var k in keys)
                {
                    lo.TryGetPropertyValue(k, out var lv);
                    ro.TryGetPropertyValue(k, out var rv);
                    JsonNode? bv = null;
                    bo?.TryGetPropertyValue(k, out bv);
                    bool inL = lo.ContainsKey(k), inR = ro.ContainsKey(k);
                    if (inL && inR) result[k] = Merge(bv, lv, rv, rep, path + "/" + k, item);
                    else if (inL) result[k] = Clone(lv);
                    else result[k] = Clone(rv);
                }
                return result;
            }

            if (l is JsonArray la && r is JsonArray ra)
            {
                var ba = b as JsonArray ?? new JsonArray();
                var key = KeyOf(la, ra, ba);
                if (key != null) return MergeByKey(ba, la, ra, key, rep, path);
                if (AllPrimitive(la) && AllPrimitive(ra) && AllPrimitive(ba)) return MergeSet(ba, la, ra, rep);
            }

            // 같은 값을 양쪽에서 다르게 고침 → 내 PC 우선 (빠진 값은 Details로 알려서 변경 기록에 남김)
            rep.Conflicts++;
            rep.Details.Add(new ConflictInfo(path, item, S(l), S(r)));
            return Clone(l);
        }

        private static JsonArray MergeByKey(JsonArray b, JsonArray l, JsonArray r, string key, Report rep, string path)
        {
            static string? K(JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv
                && jv.TryGetValue<string>(out var s) && !string.IsNullOrEmpty(s) ? s : null;
            Dictionary<string, JsonNode> Map(JsonArray a)
            {
                var d = new Dictionary<string, JsonNode>();
                foreach (var n in a) if (n != null && K(n, key) is { } k && !d.ContainsKey(k)) d[k] = n;
                return d;
            }
            var bm = Map(b); var lm = Map(l); var rm = Map(r);
            var order = r.Select(n => K(n, key)).Concat(l.Select(n => K(n, key))).Where(k => k != null).Select(k => k!).Distinct().ToList();

            var result = new JsonArray();
            foreach (var k in order)
            {
                lm.TryGetValue(k, out var li); rm.TryGetValue(k, out var ri); bm.TryGetValue(k, out var bi);
                if (li != null && ri != null) result.Add(Merge(bi, li, ri, rep, path, li as JsonObject));
                else if (li == null && ri != null)
                {
                    if (bi == null) { rep.RemoteApplied++; result.Add(Clone(ri)); }              // GitHub에서 새로 생김
                    else if (!Eq(bi, ri)) { rep.Conflicts++; result.Add(Clone(ri)); rep.Details.Add(new ConflictInfo(path, ri as JsonObject, "", "", Revived: true)); }   // 내가 지웠는데 상대가 고침 → 살림
                    else rep.LocalApplied++;                                                   // 내가 지움
                }
                else if (li != null && ri == null)
                {
                    if (bi == null) { rep.LocalApplied++; result.Add(Clone(li)); }              // 내가 새로 만듦
                    else if (!Eq(bi, li)) { rep.Conflicts++; result.Add(Clone(li)); rep.Details.Add(new ConflictInfo(path, li as JsonObject, "", "", Revived: true)); }   // 상대가 지웠는데 내가 고침 → 살림
                    else rep.RemoteApplied++;                                                  // 상대가 지움
                }
            }
            return result;
        }

        private static JsonArray MergeSet(JsonArray b, JsonArray l, JsonArray r, Report rep)
        {
            var bs = b.Select(S).ToHashSet(); var ls = l.Select(S).ToList(); var rs = r.Select(S).ToList();
            var result = new List<string>(rs);
            foreach (var x in ls) if (!bs.Contains(x) && !result.Contains(x)) { result.Add(x); rep.LocalApplied++; }   // 내가 추가
            foreach (var x in bs) if (!ls.Contains(x) && result.Remove(x)) rep.LocalApplied++;                         // 내가 삭제
            // 원래 노드를 유지 (숫자/문자열 타입 보존)
            var all = l.Concat(r).Where(n => n != null).GroupBy(S).ToDictionary(g => g.Key, g => g.First());
            var arr = new JsonArray();
            foreach (var x in result) arr.Add(Clone(all[x]));
            return arr;
        }

        private static string? KeyOf(JsonArray l, JsonArray r, JsonArray b)
        {
            var all = l.Concat(r).Concat(b).ToList();
            if (all.Count == 0 || all.Any(n => n is not JsonObject)) return null;
            foreach (var key in new[] { "Id", "Name" })
                if (all.All(n => n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv
                                 && jv.TryGetValue<string>(out var s) && !string.IsNullOrEmpty(s)))
                    return key;
            return null;
        }

        private static bool AllPrimitive(JsonArray a) => a.All(n => n is JsonValue);
        private static string S(JsonNode? n) => n?.ToJsonString() ?? "null";
        private static bool Eq(JsonNode? a, JsonNode? b) => JsonNode.DeepEquals(a, b);
        private static JsonNode? Clone(JsonNode? n) => n?.DeepClone();
    }
}
