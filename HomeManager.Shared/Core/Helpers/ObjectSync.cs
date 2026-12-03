using System.Collections;
using System.Reflection;

namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 새로 읽은(합친) 데이터의 값을 지금 쓰고 있는 객체에 덮어씀 — 객체는 그대로 두고 값만 바꿈.
    /// 화면이 붙들고 있는 항목(예: 열려 있는 메모)이 그대로 살아 있어서, 그 뒤의 수정도 사라지지 않음.
    /// Id가 있는 목록은 같은 Id 항목의 객체를 재사용하고, 새 항목은 추가, 없어진 항목은 빠짐.
    /// </summary>
    public static class ObjectSync
    {
        public static void CopyInto(object target, object source)
        {
            if (target.GetType() != source.GetType()) return;
            foreach (var p in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
                var src = p.GetValue(source);
                var dst = p.GetValue(target);
                if (src is IList srcList && dst is IList dstList && !(src is Array) && HasIds(srcList, dstList))
                {
                    var old = new Dictionary<string, object>();
                    foreach (var o in dstList) if (o != null && Id(o) is { } id && !old.ContainsKey(id)) old[id] = o;
                    var items = new List<object?>();
                    foreach (var o in srcList)
                    {
                        if (o != null && Id(o) is { } id && old.TryGetValue(id, out var keep)) { CopyShallow(keep, o); items.Add(keep); }
                        else items.Add(o);
                    }
                    dstList.Clear();
                    foreach (var o in items) dstList.Add(o);
                }
                else p.SetValue(target, src);
            }
        }

        private static bool HasIds(IList a, IList b)
        {
            foreach (var o in a) return o != null && Id(o) != null;
            foreach (var o in b) return o != null && Id(o) != null;
            return false;
        }

        private static string? Id(object o) =>
            o.GetType().GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)?.GetValue(o) as string is { Length: > 0 } s ? s : null;

        private static void CopyShallow(object target, object source)
        {
            foreach (var p in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0) p.SetValue(target, p.GetValue(source));
        }
    }
}
