namespace HomeManager.Core.Helpers
{
    /// <summary>
    /// 목록 순서 바꾸기 (끌어서 놓기). 화면에 보이는 순서 = 데이터에 저장된 순서라서,
    /// 목록(List)에서 자리만 옮기고 저장하면 PC·폰·맥 모두 같은 순서로 보이고 동기화로도 전해짐.
    /// </summary>
    public static class ListOrder
    {
        /// <summary>item을 target 자리로 옮김 (아래로 끌면 target 뒤, 위로 끌면 target 앞). 옮겼으면 true</summary>
        public static bool Move<T>(IList<T> list, T item, T target)
        {
            if (Equals(item, target)) return false;
            var from = list.IndexOf(item);
            var to = list.IndexOf(target);
            if (from < 0 || to < 0) return false;
            list.RemoveAt(from);
            list.Insert(to, item);   // 지운 뒤라서, 아래로 옮길 땐 자동으로 target 뒤, 위로 옮길 땐 target 앞
            return true;
        }

        /// <summary>순서 바꾼 것을 저장할 때 쓰는 작업 이름 (되돌리기·변경 기록에 보임)</summary>
        public static string Label(string what) => $"{what} 순서 바꾸기";
    }
}
