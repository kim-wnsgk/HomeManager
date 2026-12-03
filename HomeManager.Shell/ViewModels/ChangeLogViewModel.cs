using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Sync;
using HomeManager.Transaction.Models;
using System.Windows;
using System.Windows.Media;

namespace HomeManager.Shell.ViewModels
{
    /// <summary>변경 기록 한 줄 (화면용)</summary>
    public class ChangeRow
    {
        public ChangeRow(ChangeRecord r, bool isNew) { R = r; IsNew = isNew; }
        public ChangeRecord R { get; }
        public bool IsNew { get; }
        public DateTime Time => R.Time;
        public string TimeText => $"{R.Time.Month}/{R.Time.Day} ({R.Time:ddd}) {R.Time:HH:mm}";
        public string Who => R.Who;
        public bool HasWho => R.Who != "";
        public string Device => R.Device;
        public string Area => R.Area;
        public string Action => R.Action;
        public string Summary => R.Summary;
        public string Detail => R.Detail;
        public bool HasDetail => R.Detail != "";
        public string Tip => R.Detail == "" ? R.Summary : $"{R.Summary}\n{R.Detail}";

        // 작업 색: 추가 초록 · 수정 파랑 · 삭제 빨강 · 동기화 회색 · 충돌/변경 주황 (맥 ChangeLogDesk와 같음)
        public Brush ActionBrush => (Application.Current.TryFindResource(R.Action switch
        {
            "추가" => "IncomeBrush", "삭제" => "ExpenseBrush", "수정" => "PrimaryBrush", "동기화" => "SubTextBrush", _ => "WarningBrush",
        }) as Brush) ?? Brushes.Gray;
        public Brush ActionBack => ActionBrush is SolidColorBrush b
            ? new SolidColorBrush(Color.FromArgb(0x1F, b.Color.R, b.Color.G, b.Color.B)) : Brushes.Transparent;
    }

    /// <summary>
    /// PC: 변경 기록 화면 — 누가·언제·어느 기기에서·무엇을 추가/수정/삭제했는지 (changes.json, 동기화로 PC·폰·맥이 공유).
    /// 맥 Pages/Desk/ChangeLogDesk.cs, 폰 Pages/ChangeLogPage.cs와 같은 내용
    /// </summary>
    public partial class ChangeLogViewModel : ObservableObject
    {
        public const int MaxShown = 300;

        public string[] Periods { get; } = { "오늘", "7일", "30일", "전체" };
        public string[] WhoList { get; } = { Owners.All, Owners.Husband, Owners.Wife };
        public string[] ViewList { get; } = { "모두", "새로 받은 것" };

        [ObservableProperty] private string _period = "7일";
        [ObservableProperty] private string _who = Owners.All;
        [ObservableProperty] private string _area = "전체";
        [ObservableProperty] private string _search = "";
        [ObservableProperty] private string _view = "모두";

        [ObservableProperty] private List<string> _areas = new() { "전체" };
        [ObservableProperty] private List<ChangeRow> _rows = new();
        [ObservableProperty] private string _summaryText = "";
        [ObservableProperty] private int _unseenCount;

        partial void OnPeriodChanged(string value) => Refresh();
        partial void OnWhoChanged(string value) => Refresh();
        partial void OnAreaChanged(string value) { if (value != null) Refresh(); }
        partial void OnSearchChanged(string value) => Refresh();
        partial void OnViewChanged(string value) => Refresh();

        public ChangeLogViewModel()
        {
            // 동기화 등으로 기록이 바뀌면 (다른 스레드일 수 있음) 화면에서 다시 그림
            ChangeLog.Changed += () => Application.Current?.Dispatcher.BeginInvoke(Refresh);
            Refresh();
        }

        public void Refresh()
        {
            var all = ChangeLog.Load();
            var unseen = ChangeLog.UnseenIds(all);
            UnseenCount = unseen.Count;

            var areas = new[] { "전체" }.Concat(all.Select(r => r.Area).Where(a => a != "").Distinct().OrderBy(a => a)).ToList();
            if (!areas.SequenceEqual(Areas))
            {
                var keep = Area;
                Areas = areas;
                Area = areas.Contains(keep) ? keep : "전체";
            }

            var from = Period switch { "오늘" => DateTime.Today, "7일" => DateTime.Today.AddDays(-6), "30일" => DateTime.Today.AddDays(-29), _ => DateTime.MinValue };
            var s = Search?.Trim() ?? "";
            var rows = all.Where(r => r.Time >= from)
                .Where(r => Who == Owners.All || r.Who == Who)
                .Where(r => Area == "전체" || r.Area == Area)
                .Where(r => View == "모두" || unseen.Contains(r.Id))
                .Where(r => s == "" || $"{r.Summary} {r.Detail} {r.Device} {r.Label}".Contains(s, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Time)
                .ToList();
            Rows = rows.Take(MaxShown).Select(r => new ChangeRow(r, unseen.Contains(r.Id))).ToList();
            SummaryText = $"{rows.Count:N0}건"
                + (unseen.Count > 0 ? $"   ·   새로 받은 것 {unseen.Count}건" : "")
                + (rows.Count > MaxShown ? $"   (최근 {MaxShown}건만 표시 — 기간·검색으로 좁혀 보세요)" : "");
        }

        [RelayCommand]
        private void MarkAllSeen()
        {
            ChangeLog.MarkAllSeen();
            Refresh();
        }

        [RelayCommand]
        private void ClearFilters()
        {
            Period = "7일"; Who = Owners.All; Area = "전체"; Search = ""; View = "모두";
        }
    }
}
