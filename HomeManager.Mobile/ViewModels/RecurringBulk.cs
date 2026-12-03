using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.ViewModels;

/// <summary>고정·예정 여러 개 한 번에 삭제 (폰·맥 공통, 저장은 한 번)</summary>
public static class RecurringBulk
{
	/// <summary>"N개를 삭제할까요?" 확인</summary>
	public static Task<bool> ConfirmAsync(int n, string note) =>
		Shell.Current.DisplayAlert("삭제 확인", $"{n}개를 삭제할까요?\n({note})", "삭제", "취소");

	/// <summary>고정 항목 삭제: 수정 화면의 [삭제]와 같은 규칙 (이미 기록된 내역은 남김)</summary>
	public static async Task<bool> DeleteRecurringsAsync(IReadOnlyCollection<RecurringItem> list)
	{
		if (list.Count == 0 || !await ConfirmAsync(list.Count, "이미 기록된 내역은 그대로 남아요")) return false;
		foreach (var r in list) AppState.Store.Data.Recurrings.Remove(r);
		AppState.Save($"삭제: {list.Count}개");
		return true;
	}

	/// <summary>예정 삭제 = 그 회차 건너뛰기 ([건너뛰기]와 같은 규칙, 고정 항목 회차만)</summary>
	public static async Task<bool> SkipUpcomingAsync(IReadOnlyCollection<UpcomingItem> list)
	{
		var items = list.Where(u => u.Recurring != null).ToList();
		if (items.Count == 0 || !await ConfirmAsync(items.Count, "고정 항목은 남고, 고른 회차만 건너뛰어요")) return false;
		foreach (var u in items)
		{
			var r = u.Recurring!;
			if (!r.SkippedDates.Contains(u.Date.Date)) r.SkippedDates.Add(u.Date.Date);
		}
		foreach (var r in items.Select(u => u.Recurring!).Distinct()) AppState.Store.Compact(r);
		AppState.Save($"삭제: {items.Count}개");
		return true;
	}
}
