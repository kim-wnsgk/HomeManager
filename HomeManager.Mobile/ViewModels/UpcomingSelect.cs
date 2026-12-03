using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Pages;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using System.ComponentModel;

namespace HomeManager.Mobile.ViewModels;

/// <summary>고정·예정 탭: 선택 모드로 여러 개 지우기 (예정 = 그 회차 건너뛰기, 고정 = 항목 삭제)</summary>
public partial class UpcomingVM
{
	// 다시 그려도 남길 체크 (예정은 고정 항목+날짜, 고정은 항목)
	private readonly HashSet<(RecurringItem, DateTime)> _upKeep = new();
	private readonly HashSet<RecurringItem> _recKeep = new();

	private IEnumerable<UpCheckItem> UpRows => Items.OfType<UpCheckItem>().Where(u => u.CanSkip);
	private IEnumerable<RecurringCheckLine> RecRows => Recurrings.OfType<RecurringCheckLine>();

	partial void OnItemsChanged(List<UpItem> value)
	{
		foreach (var u in UpRows)
		{
			u.ShowCheck = UpSelectMode;
			u.IsChecked = UpSelectMode && _upKeep.Contains((u.U.Recurring!, u.U.Date.Date));
		}
		UpdateUpChecked();
	}
	partial void OnRecurringsChanged(List<RecurringLine> value)
	{
		foreach (var r in RecRows)
		{
			r.ShowCheck = RecSelectMode;
			r.IsChecked = RecSelectMode && _recKeep.Contains(r.R);
		}
		UpdateRecChecked();
	}

	// ── 예정 ──
	[ObservableProperty] private bool _upSelectMode;
	[ObservableProperty] private int _upCheckedCount;
	public bool UpHasChecked => UpCheckedCount > 0;
	public string UpDeleteText => $"선택 삭제 ({UpCheckedCount})";
	public bool UpAllChecked => UpRows.Any() && UpRows.All(u => u.IsChecked);
	public string UpAllText => UpAllChecked ? "전체 해제" : "전체 선택";
	public string UpSelectText => UpSelectMode ? "취소" : "선택";

	partial void OnUpSelectModeChanged(bool value)
	{
		foreach (var u in UpRows) { u.ShowCheck = value; if (!value) u.IsChecked = false; }
		UpdateUpChecked();
		OnPropertyChanged(nameof(UpSelectText));
	}
	private void UpdateUpChecked()
	{
		_upKeep.Clear();
		foreach (var u in UpRows.Where(u => u.IsChecked)) _upKeep.Add((u.U.Recurring!, u.U.Date.Date));
		UpCheckedCount = _upKeep.Count;
		OnPropertyChanged(nameof(UpHasChecked)); OnPropertyChanged(nameof(UpDeleteText));
		OnPropertyChanged(nameof(UpAllChecked)); OnPropertyChanged(nameof(UpAllText));
	}
	[RelayCommand] private void ToggleUpSelect() => UpSelectMode = !UpSelectMode;
	[RelayCommand] private void ToggleUpAll()
	{
		var on = !UpAllChecked;
		foreach (var u in UpRows) u.IsChecked = on;
		UpdateUpChecked();
	}
	/// <summary>예정 줄 누르기: 선택 모드면 체크 (건너뛸 수 있는 줄만), 아니면 그대로</summary>
	[RelayCommand] private void TapUp(UpItem? u)
	{
		if (!UpSelectMode || u is not UpCheckItem c || !c.CanSkip) return;
		c.IsChecked = !c.IsChecked;
		UpdateUpChecked();
	}
	[RelayCommand] private async Task DeleteUpChecked()
	{
		var list = UpRows.Where(u => u.IsChecked).Select(u => u.U).ToList();
		if (await RecurringBulk.SkipUpcomingAsync(list)) { _upKeep.Clear(); foreach (var u in UpRows) u.IsChecked = false; UpdateUpChecked(); }
	}

	// ── 고정 ──
	[ObservableProperty] private bool _recSelectMode;
	[ObservableProperty] private int _recCheckedCount;
	public bool RecHasChecked => RecCheckedCount > 0;
	public string RecDeleteText => $"선택 삭제 ({RecCheckedCount})";
	public bool RecAllChecked => RecRows.Any() && RecRows.All(r => r.IsChecked);
	public string RecAllText => RecAllChecked ? "전체 해제" : "전체 선택";
	public string RecSelectText => RecSelectMode ? "취소" : "선택";

	partial void OnRecSelectModeChanged(bool value)
	{
		foreach (var r in RecRows) { r.ShowCheck = value; if (!value) r.IsChecked = false; }
		UpdateRecChecked();
		OnPropertyChanged(nameof(RecSelectText));
	}
	private void UpdateRecChecked()
	{
		_recKeep.Clear();
		foreach (var r in RecRows.Where(r => r.IsChecked)) _recKeep.Add(r.R);
		RecCheckedCount = _recKeep.Count;
		OnPropertyChanged(nameof(RecHasChecked)); OnPropertyChanged(nameof(RecDeleteText));
		OnPropertyChanged(nameof(RecAllChecked)); OnPropertyChanged(nameof(RecAllText));
	}
	[RelayCommand] private void ToggleRecSelect() => RecSelectMode = !RecSelectMode;
	[RelayCommand] private void ToggleRecAll()
	{
		var on = !RecAllChecked;
		foreach (var r in RecRows) r.IsChecked = on;
		UpdateRecChecked();
	}
	/// <summary>고정 줄 누르기: 선택 모드면 체크, 아니면 수정</summary>
	[RelayCommand] private Task TapRecurring(RecurringLine? r)
	{
		if (r == null) return Task.CompletedTask;
		if (!RecSelectMode) return HomeManager.Mobile.Services.Nav.Push(RecurringEditPage.Create(r.R));
		if (r is RecurringCheckLine c) { c.IsChecked = !c.IsChecked; UpdateRecChecked(); }
		return Task.CompletedTask;
	}
	[RelayCommand] private async Task DeleteRecChecked()
	{
		var list = RecRows.Where(r => r.IsChecked).Select(r => r.R).ToList();
		if (await RecurringBulk.DeleteRecurringsAsync(list)) { _recKeep.Clear(); foreach (var r in RecRows) r.IsChecked = false; UpdateRecChecked(); }
	}
}

/// <summary>예정 한 줄 + 체크 (화면에만, 저장 안 됨)</summary>
public class UpCheckItem : UpItem, INotifyPropertyChanged
{
	public UpCheckItem(UpcomingItem u) : base(u) { }
	public event PropertyChangedEventHandler? PropertyChanged;
	private bool _isChecked, _showCheck;
	public bool IsChecked
	{
		get => _isChecked;
		set { if (_isChecked == value) return; _isChecked = value; PropertyChanged?.Invoke(this, new(nameof(IsChecked))); PropertyChanged?.Invoke(this, new(nameof(CheckBg))); }
	}
	/// <summary>선택 모드이고 건너뛸 수 있는 줄일 때만 체크 칸 보임</summary>
	public bool ShowCheck
	{
		get => _showCheck;
		set { if (_showCheck == value) return; _showCheck = value; PropertyChanged?.Invoke(this, new(nameof(ShowCheck))); }
	}
	public Color CheckBg => IsChecked ? Color.FromArgb("#EEF2FD") : Colors.Transparent;
}

/// <summary>고정 항목 한 줄 + 체크 (화면에만, 저장 안 됨)</summary>
public class RecurringCheckLine : RecurringLine, INotifyPropertyChanged
{
	public RecurringCheckLine(RecurringItem r) : base(r) { }
	public event PropertyChangedEventHandler? PropertyChanged;
	private bool _isChecked, _showCheck;
	public bool IsChecked
	{
		get => _isChecked;
		set { if (_isChecked == value) return; _isChecked = value; PropertyChanged?.Invoke(this, new(nameof(IsChecked))); PropertyChanged?.Invoke(this, new(nameof(CheckBg))); }
	}
	public bool ShowCheck
	{
		get => _showCheck;
		set { if (_showCheck == value) return; _showCheck = value; PropertyChanged?.Invoke(this, new(nameof(ShowCheck))); }
	}
	public Color CheckBg => IsChecked ? Color.FromArgb("#EEF2FD") : Colors.Transparent;
}
