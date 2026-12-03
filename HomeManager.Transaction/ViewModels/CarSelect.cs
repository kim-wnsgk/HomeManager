using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Services;

namespace HomeManager.Transaction.ViewModels
{
    /// <summary>차계부: 체크박스 여러 개 선택 → 한 번에 삭제</summary>
    public partial class CarViewModel
    {
        [ObservableProperty] private int _checkedCount;

        /// <summary>지금 보이는 탭의 줄들</summary>
        private IEnumerable<CarCheckRow> ShownRows => SubTab switch
        {
            "주유" => FuelRows,
            "운행" => TripRows,
            "정비" => MaintRows,
            _ => Days.SelectMany(d => d.Items),
        };
        private IEnumerable<CarCheckRow> AllRows =>
            FuelRows.Cast<CarCheckRow>().Concat(TripRows).Concat(MaintRows).Concat(Days.SelectMany(d => d.Items));

        public bool HasChecked => CheckedCount > 0;
        public string DeleteCheckedText => $"선택 삭제 ({CheckedCount})";

        /// <summary>헤더의 "전체 선택" (보이는 줄만)</summary>
        public bool AllChecked
        {
            get { var rows = ShownRows.ToList(); return rows.Count > 0 && rows.All(r => r.IsChecked); }
            set { foreach (var r in ShownRows.ToList()) r.IsChecked = value; }
        }

        partial void OnSubTabChanged(string value)
        {
            foreach (var r in AllRows.ToList()) r.IsChecked = false;
            UpdateChecked();
        }

        partial void OnCheckedCountChanged(int value)
        {
            OnPropertyChanged(nameof(HasChecked));
            OnPropertyChanged(nameof(DeleteCheckedText));
        }

        /// <summary>새로 만든 줄들의 체크 변화를 지켜봄 (Refresh 끝에서 호출)</summary>
        private void HookChecks()
        {
            foreach (var r in AllRows) r.PropertyChanged += OnRowChecked;
            UpdateChecked();
        }

        private void OnRowChecked(object? s, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CarCheckRow.IsChecked)) UpdateChecked();
        }

        private void UpdateChecked()
        {
            CheckedCount = ShownRows.Count(r => r.IsChecked);
            OnPropertyChanged(nameof(AllChecked));
        }

        [RelayCommand]
        private void DeleteChecked()
        {
            var logs = ShownRows.Where(r => r.IsChecked).Select(r => r.Record).Distinct().ToList();
            if (logs.Count == 0) return;
            if (MessageBox.Show($"{logs.Count}개를 삭제할까요?\n(연결된 가계부 지출도 함께 삭제됩니다)", "삭제 확인",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            // 하나 지울 때와 같은 규칙 (연결된 가계부 지출도 같이)
            foreach (var l in logs) CarWriter.Delete(Store, l);
            Store.Save($"삭제: {logs.Count}개");
            foreach (var r in AllRows.ToList()) r.IsChecked = false;
        }
    }

    /// <summary>체크할 수 있는 차계부 줄 (체크 상태는 화면에서만, 저장 안 됨)</summary>
    public abstract partial class CarCheckRow : ObservableObject
    {
        [ObservableProperty] private bool _isChecked;
        /// <summary>FuelLog / TripLog / MaintenanceLog</summary>
        public abstract object Record { get; }
    }
}
