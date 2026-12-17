using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Schedule.ViewModels;
using HomeManager.Shift;
using HomeManager.Transaction.Models;
using static HomeManager.Mobile.Services.UI;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;

namespace HomeManager.Mobile.Pages;

// ═══════════════════════════════ 일정 · 근무표 (폰) ═══════════════════════════════
public record CellEvent(string Text, Color Color);

public class SchedCell
{
	public DateTime Date { get; init; }
	public bool InMonth { get; init; }
	public bool IsSelected { get; init; }
	public string Holiday { get; init; } = "";
	public List<CellEvent> Events { get; init; } = new();
	public string More { get; init; } = "";
	public bool HasMore => More != "";
	// 근무
	public string ShiftCode { get; init; } = "";
	public Color ShiftColor { get; init; } = Colors.Transparent;
	public bool HasShift => ShiftCode != "";
	/// <summary>전날 나이트가 이 날 아침까지: "🌙~07:30"</summary>
	public string Carry { get; init; } = "";
	public Color CarryColor { get; init; } = Colors.Transparent;
	public bool HasCarry => Carry != "";
	public int Day => Date.Day;
	public bool IsToday => Date == DateTime.Today;
	public Color DayColor => Color.FromArgb(Date.DayOfWeek == DayOfWeek.Sunday || Holiday != "" ? "#E5484D" : Date.DayOfWeek == DayOfWeek.Saturday ? "#3D63DD" : "#1F2A44");
	public Color Bg => IsSelected ? Color.FromArgb("#E7EFFE") : Colors.Transparent;
	public Color Ring => IsToday ? Color.FromArgb("#3D63DD") : Colors.Transparent;
	public double Opacity => InMonth ? 1 : 0.4;
	public string HolidayShort => Holiday.StartsWith("음") || Holiday.Length <= 4 ? Holiday : Holiday[..4];
	public bool HasHoliday => Holiday != "";
}

/// <summary>24시간 막대의 한 구간 (AbsoluteLayout 비율 위치)</summary>
public record BarSeg(Rect Bounds, Color Color);

public partial class ScheduleVM : ObservableObject
{
	public readonly LifeStore<ScheduleData> Store = new("schedule.json");
	public readonly LifeStore<ShiftData> Shifts = new(ShiftLogic.FileName);
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private DateTime _selected = DateTime.Today;
	[ObservableProperty] private List<SchedCell> _cells = new();
	[ObservableProperty] private List<RowItem> _dayRows = new();
	[ObservableProperty] private List<RowItem> _upcoming = new();
	public string MonthLabel => Month.ToString("yyyy년 M월") + " ▾";
	public string SelectedLabel => Selected.ToString("M월 d일 dddd") + (KoreanHolidays.Name(Selected) is { } h ? $" · {h}" : "");
	public string LunarLabel => "음력 " + ScheduleLogic.LunarText(Selected, false);
	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
	partial void OnSelectedChanged(DateTime value)
	{
		OnPropertyChanged(nameof(SelectedLabel)); OnPropertyChanged(nameof(LunarLabel));
		if (value.Year != Month.Year || value.Month != Month.Month) Month = new(value.Year, value.Month, 1); else Refresh();
	}
	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void Today() => Selected = DateTime.Today;
	/// <summary>제목 누르면 연도 → 월 → 일 고르기</summary>
	[RelayCommand] private async Task Jump() { if (await DateJumpPicker.PickAsync(Selected) is { } d) { Month = new(d.Year, d.Month, 1); Selected = d; } }
	[RelayCommand]
	private void Pick(SchedCell c)
	{
		if (ShiftMode) { Paint(c.Date); return; }
		Selected = c.Date;
	}
	[RelayCommand] private Task Add() => VmPage.Push(ScheduleEditPage.Create(this, null, Selected));

	// ── 한 줄로 추가 ──
	[ObservableProperty] private string _quickText = "";
	[ObservableProperty] private string _quickPreview = "";
	partial void OnQuickTextChanged(string value)
	{
		var it = ScheduleQuick.Parse(value, DateTime.Today);
		QuickPreview = it == null || string.IsNullOrWhiteSpace(value) ? "" : $"→ {it.Title} · {ScheduleQuick.Preview(it, DateTime.Today)}";
	}
	[RelayCommand]
	private void QuickAdd()
	{
		var it = ScheduleQuick.Parse(QuickText, DateTime.Today);
		if (it == null) return;
		it.Owner = AppState.Me;
		Store.Data.Items.Add(it);
		Store.Save($"일정 추가: {it.Title}");
		QuickText = "";
		Selected = it.StartDate;
		Refresh();
		Toast.Show($"✔ {it.Title} · {ScheduleQuick.Preview(it, DateTime.Today)}", "고치기", () => MainThread.BeginInvokeOnMainThread(() => _ = VmPage.Push(ScheduleEditPage.Create(this, it, it.StartDate))));
	}

	// ── 검색 ──
	[ObservableProperty] private bool _searchOn;
	[ObservableProperty] private string _search = "";
	[ObservableProperty] private List<RowItem> _searchRows = new();
	public bool HasSearch => !string.IsNullOrWhiteSpace(Search);
	partial void OnSearchChanged(string value) { OnPropertyChanged(nameof(HasSearch)); Refresh(); }
	[RelayCommand] private void ToggleSearch() { SearchOn = !SearchOn; if (!SearchOn) Search = ""; }

	// ── D-day 고정 ──
	[ObservableProperty] private List<ScheduleLogic.DDayRow> _dDays = new();
	public bool HasDDays => DDays.Count > 0;
	partial void OnDDaysChanged(List<ScheduleLogic.DDayRow> value) => OnPropertyChanged(nameof(HasDDays));
	[RelayCommand] private void GoDDay(ScheduleLogic.DDayRow r) => Selected = r.Date;

	// ── 근무표 ──
	[ObservableProperty] private bool _shiftMode;
	[ObservableProperty] private string _brush = "";
	[ObservableProperty] private string _shiftNow = "";
	[ObservableProperty] private string _shiftStat = "";
	public bool HasShiftNow => ShiftNow != "";
	partial void OnShiftNowChanged(string value) => OnPropertyChanged(nameof(HasShiftNow));
	public string ShiftOwner => Shifts.Data.Owner;
	public string ShiftButtonText => ShiftMode ? "✔ 근무 입력 끝" : $"🩺 {ShiftOwner} 근무표";
	public List<Chip> BrushChips => ShiftLogic.Ordered(Shifts.Data)
		.Select(t => new Chip($"{ShiftLogic.Icon(t)} {t.Code} {t.Name}", t.Id == Brush, Color.FromArgb(t.Color), t.Id))
		.Append(new Chip("⌫ 지우기", Brush == "-", Color.FromArgb("#6B7280"), "-")).ToList();
	partial void OnBrushChanged(string value) => OnPropertyChanged(nameof(BrushChips));
	partial void OnShiftModeChanged(bool value)
	{
		OnPropertyChanged(nameof(ShiftButtonText));
		if (value && Brush == "") Brush = ShiftLogic.Ordered(Shifts.Data).FirstOrDefault()?.Id ?? "";
		if (!value && _painted > 0) { Shifts.Save($"근무표 입력: {_painted}칸"); _painted = 0; }
	}
	[RelayCommand]
	private void ToggleShift()
	{
		if (ShiftLogic.Ensure(Shifts.Data)) Shifts.Save("근무 종류 기본값");
		ShiftMode = !ShiftMode;
	}
	[RelayCommand] private void SetBrush(string id) => Brush = id;
	[RelayCommand] private Task ShiftSettings() => VmPage.Push(ShiftSettingsPage.Create(this));
	private int _painted;
	/// <summary>고른 근무를 날짜에 칠함 (같은 근무를 다시 누르면 지움). 저장은 모아서 — 입력 끝낼 때 / 20칸마다</summary>
	private void Paint(DateTime day)
	{
		var cur = ShiftLogic.On(Shifts.Data, day);
		var id = Brush == "-" || cur?.Type.Id == Brush ? "" : Brush;
		if (!ShiftLogic.Set(Shifts.Data, day, id)) return;
		_painted++;
		if (_painted >= 20) { Shifts.Save($"근무표 입력: {_painted}칸"); _painted = 0; }
		try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }
		Refresh(false);
	}

	// ── 고른 날 근무 (24시간 막대) ──
	[ObservableProperty] private string _dayShiftTitle = "";
	[ObservableProperty] private string _dayShiftSub = "";
	[ObservableProperty] private Color _dayShiftBg = Colors.Transparent;
	[ObservableProperty] private Color _dayShiftColor = Colors.Transparent;
	[ObservableProperty] private List<BarSeg> _bar = new();
	public bool HasDayShift => DayShiftTitle != "";
	partial void OnDayShiftTitleChanged(string value) => OnPropertyChanged(nameof(HasDayShift));

	[RelayCommand]
	private async Task Open(RowItem r)
	{
		if (r.Tag is not Occurrence o) return;
		var acts = new List<string> { "수정" };
		if (o.Item.Repeat == "없음") acts.Add(o.Item.IsDone ? "완료 취소" : "완료 ✔");
		else acts.Add($"이 날({o.Start:M.d})만 빼기");
		acts.Add(o.Item.Pinned ? "D-day 고정 풀기" : "📌 D-day로 고정");
		var a = await Shell.Current.DisplayActionSheet(o.Title, "닫기", "지우기", acts.ToArray());
		if (a == "수정") await VmPage.Push(ScheduleEditPage.Create(this, o.Item, o.Start));
		else if (a?.StartsWith("완료") == true)
		{
			o.Item.IsDone = !o.Item.IsDone;
			Store.Save($"일정 {(o.Item.IsDone ? "완료" : "완료 취소")}: {o.Item.Title}");
			Refresh();
		}
		else if (a?.Contains("만 빼기") == true)
		{
			ScheduleLogic.Skip(o.Item, o.Start);
			Store.Save($"반복 일정 {o.Start:M.d} 빼기: {o.Item.Title}");
			Refresh();
			Toast.Show($"{o.Start:M.d}만 뺐어요", "되돌리기", () => { o.Item.Skips.Remove(o.Start); Store.Save($"빼기 취소: {o.Item.Title}"); MainThread.BeginInvokeOnMainThread(() => Refresh()); });
		}
		else if (a?.Contains("D-day") == true)
		{
			o.Item.Pinned = !o.Item.Pinned;
			Store.Save($"D-day {(o.Item.Pinned ? "고정" : "풀기")}: {o.Item.Title}");
			Refresh();
		}
		else if (a == "지우기") await DeleteAsync(o.Item);
	}

	/// <summary>그날 일정 선택 모드 (체크해서 한꺼번에 삭제)</summary>
	public LifeSelect Selection { get; }
	public ScheduleVM(DateTime? date = null)
	{
		if (date is { } d) { _selected = d.Date; _month = new(d.Year, d.Month, 1); }
		Selection = new LifeSelect(t => ((Occurrence)t).Item.Id, DeleteMany, list =>
		{
			var items = list.OfType<Occurrence>().Select(o => o.Item).Distinct().ToList();
			return $"{items.Count}개를 삭제할까요?" + (items.Any(i => i.Repeat != "없음") ? "\n(반복 일정은 모든 회차가 지워져요)" : "");
		});
	}

	/// <summary>체크한 일정 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
	private void DeleteMany(List<object> tags)
	{
		var ids = tags.OfType<Occurrence>().Select(o => o.Item.Id).ToHashSet();
		var del = Store.Data.Items.Where(i => ids.Contains(i.Id)).ToList();
		if (del.Count == 0) return;
		foreach (var it in del) Store.Data.Items.Remove(it);
		Store.Save($"일정 삭제: {del.Count}개");
		Refresh();
		Toast.Show($"일정 {del.Count}개를 지웠어요", "되돌리기", () => { Store.Data.Items.AddRange(del); Store.Save($"일정 복구: {del.Count}개"); MainThread.BeginInvokeOnMainThread(() => Refresh()); });
	}

	public async Task DeleteAsync(ScheduleItem it)
	{
		if (!await Shell.Current.DisplayAlert("삭제", $"'{it.Title}' 일정을 지울까요?" + (it.Repeat == "없음" ? "" : "\n(반복 일정 전체가 지워져요. 하루만 빼려면 '이 날만 빼기')"), "지우기", "취소")) return;
		Store.Data.Items.Remove(it);
		Store.Save($"일정 삭제: {it.Title}");
		Refresh();
		Toast.Show("일정을 지웠어요", "되돌리기", () => { Store.Data.Items.Add(it); Store.Save($"일정 복구: {it.Title}"); MainThread.BeginInvokeOnMainThread(() => Refresh()); });
	}

	public void Refresh() => Refresh(true);
	public void Refresh(bool reload)
	{
		if (reload)
		{
			Store.ReloadIfChanged(); Shifts.ReloadIfChanged();
			if (ScheduleLogic.FixUp(Store.Data)) Store.Save("일정 형식 정리");
		}
		var sd = Shifts.Data;
		var start = Month.AddDays(-(int)Month.DayOfWeek);
		var end = start.AddDays(41);
		var occ = ScheduleLogic.Expand(Store.Data.Items, start, end).ToList();
		Cells = Enumerable.Range(0, 42).Select(i =>
		{
			var d = start.AddDays(i);
			var on = occ.Where(o => o.Start <= d && o.End >= d).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).ToList();
			var sh = ShiftLogic.On(sd, d);
			var carry = ShiftLogic.CarryIn(sd, d);
			var lunar = ScheduleLogic.ToLunar(d);
			return new SchedCell
			{
				Date = d, InMonth = d.Month == Month.Month, IsSelected = d == Selected.Date,
				Holiday = KoreanHolidays.Name(d) ?? (lunar is { D: 1 or 15, Leap: false } l ? $"음{l.M}.{l.D}" : ""),
				Events = on.Take(2).Select(o => new CellEvent(o.Title, Color.FromArgb(o.Color))).ToList(),
				More = on.Count > 2 ? $"+{on.Count - 2}" : "",
				ShiftCode = sh == null ? "" : sh.Type.Code, ShiftColor = sh == null ? Colors.Transparent : Color.FromArgb(sh.Type.Color),
				Carry = carry == null ? "" : $"🌙~{carry.Type.End}", CarryColor = carry == null ? Colors.Transparent : Color.FromArgb(carry.Type.Color),
			};
		}).ToList();
		if (!reload) { RefreshShiftDay(); return; }

		var dayRows = ScheduleLogic.Expand(Store.Data.Items, Selected.Date, Selected.Date).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).Select(Row).ToList();
		Selection.SetRows(dayRows);
		DayRows = dayRows;
		Upcoming = ScheduleLogic.Expand(Store.Data.Items, DateTime.Today, DateTime.Today.AddDays(60)).Where(o => !o.IsDone).OrderBy(o => o.Start).ThenBy(o => o.Item.StartTime).Take(15).Select(Row).ToList();
		DDays = ScheduleLogic.DDays(Store.Data, DateTime.Today);
		var q = Search.Trim();
		SearchRows = q == "" ? new() : Store.Data.Items
			.Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Place.Contains(q, StringComparison.OrdinalIgnoreCase)
					 || i.Memo.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Category.Contains(q))
			.Select(i => ScheduleLogic.Expand(new[] { i }, DateTime.Today, DateTime.Today.AddYears(2)).FirstOrDefault()
					  ?? ScheduleLogic.Expand(new[] { i }, i.StartDate.Date, DateTime.Today).LastOrDefault())
			.OfType<Occurrence>().OrderBy(o => o.End < DateTime.Today ? 1 : 0).ThenBy(o => o.End < DateTime.Today ? -o.Start.Ticks : o.Start.Ticks)
			.Take(50).Select(Row).ToList();
		RefreshShiftDay();
		OnPropertyChanged(nameof(ShiftButtonText)); OnPropertyChanged(nameof(BrushChips));
	}

	private void RefreshShiftDay()
	{
		var sd = Shifts.Data;
		ShiftNow = sd.Days.Count == 0 ? "" : ShiftLogic.NowText(sd, DateTime.Now, sd.Owner);
		var st = ShiftLogic.Month(sd, Month);
		ShiftStat = st.Counts.Count == 0 ? "근무를 고르고 달력의 날짜를 누르세요. 같은 근무를 한 번 더 누르면 지워져요."
			: $"{Month:M월}: " + string.Join(" · ", st.Counts.Select(c => $"{c.Code} {c.Count}")) + $" · 근무 {st.Hours:0.#}시간";
		var on = ShiftLogic.On(sd, Selected);
		var carry = ShiftLogic.CarryIn(sd, Selected);
		if (on == null && carry == null) { DayShiftTitle = ""; Bar = new(); return; }
		var main = on ?? carry!;
		DayShiftTitle = on == null ? $"🌙 전날 {carry!.Type.Name} · {carry.Type.End} 퇴근"
			: $"{on.Icon} {on.Type.Name}" + (on.IsWork ? $"  {on.TimeText}" : "");
		DayShiftSub = (carry != null && on != null ? $"아침 {carry.Type.End}까지 전날 {carry.Type.Name} · " : "")
			+ (on is { Overnight: true } ? "밤새 일하고 다음 날 아침에 퇴근해요" : on is { IsWork: false } ? "쉬는 날" : "");
		var c = Color.FromArgb(main.Type.Color);
		DayShiftColor = c; DayShiftBg = c.WithAlpha(0.12f);
		Bar = ShiftLogic.Bars(sd, Selected).Select(b =>
		{
			var w = Math.Max(0.01, b.To - b.From);
			var x = w >= 1 ? 0 : b.From / (1 - w);
			return new BarSeg(new Rect(x, 0, w, 1), Color.FromArgb(b.Color));
		}).ToList();
	}

	private static RowItem Row(Occurrence o) => new()
	{
		Title = (o.Item.Pinned ? "📌 " : "") + o.Title, Sub = $"{o.DateText} · {o.Sub}", Badge = o.Owner, BadgeColor = Color.FromArgb(o.Color),
		Right = o.DDay, RightColor = Color.FromArgb(o.DDay == "오늘" ? "#E5484D" : "#6B7280"), Done = o.IsDone, Tag = o
	};
}

public partial class ScheduleEditVM : ObservableObject
{
	private readonly ScheduleVM _list;
	private readonly ScheduleItem? _item;
	[ObservableProperty] private string _title = "";
	[ObservableProperty] private string _place = "";
	[ObservableProperty] private string _memo = "";
	[ObservableProperty] private string _owner = Owners.Joint;
	[ObservableProperty] private string _category = "일반";
	[ObservableProperty] private DateTime _start = DateTime.Today;
	[ObservableProperty] private DateTime _end = DateTime.Today;
	[ObservableProperty] private bool _allDay = true;
	[ObservableProperty] private TimeSpan _startTime = new(10, 0, 0);
	[ObservableProperty] private TimeSpan _endTime = new(11, 0, 0);
	[ObservableProperty] private string _repeat = "없음";
	[ObservableProperty] private string _remind = "하루 전";
	[ObservableProperty] private string _remindTime = "30분 전";
	[ObservableProperty] private bool _hasUntil;
	[ObservableProperty] private DateTime _until = DateTime.Today.AddMonths(3);
	[ObservableProperty] private bool _lunar;
	[ObservableProperty] private bool _pinned;
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _item != null;
	public bool ShowTime => !AllDay;
	public bool IsRepeat => Repeat != "없음";
	public bool IsYearly => Repeat == ScheduleLogic.RYearly;
	public string LunarHint => Lunar ? $"음력 {ScheduleLogic.LunarText(Start, false)} — 해마다 양력 날짜가 바뀌어도 맞춰 줘요" : $"이 날은 음력 {ScheduleLogic.LunarText(Start, false)}";
	public string RepeatHint => Repeat == "없음" ? "" : ScheduleLogic.RepeatText(new ScheduleItem { Repeat = Repeat, StartDate = Start, Lunar = Lunar });
	public List<Chip> OwnerChips => Owners.List.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	public List<Chip> CategoryChips => ScheduleLogic.Categories.Select(c => new Chip(c, c == Category)).ToList();
	public List<Chip> RepeatChips => ScheduleLogic.Repeats.Select(c => new Chip(c, c == Repeat)).ToList();
	public List<Chip> RemindChips => ScheduleLogic.Reminds.Select(r => new Chip(r.Text, r.Text == Remind)).ToList();
	public List<Chip> RemindTimeChips => ScheduleLogic.RemindTimes.Select(r => new Chip(r.Text, r.Text == RemindTime)).ToList();
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnCategoryChanged(string value)
	{
		OnPropertyChanged(nameof(CategoryChips));
		if (value is "기념일" or "생일" && Repeat == "없음" && !IsEdit) Repeat = ScheduleLogic.RYearly;
	}
	partial void OnRepeatChanged(string value)
	{
		foreach (var p in new[] { nameof(RepeatChips), nameof(IsRepeat), nameof(IsYearly), nameof(RepeatHint) }) OnPropertyChanged(p);
		if (value != ScheduleLogic.RYearly) Lunar = false;
	}
	partial void OnLunarChanged(bool value) { OnPropertyChanged(nameof(LunarHint)); OnPropertyChanged(nameof(RepeatHint)); }
	partial void OnRemindChanged(string value) => OnPropertyChanged(nameof(RemindChips));
	partial void OnRemindTimeChanged(string value) => OnPropertyChanged(nameof(RemindTimeChips));
	partial void OnAllDayChanged(bool value) => OnPropertyChanged(nameof(ShowTime));
	partial void OnStartChanged(DateTime value)
	{
		if (End < value) End = value;
		OnPropertyChanged(nameof(LunarHint)); OnPropertyChanged(nameof(RepeatHint));
	}
	partial void OnStartTimeChanged(TimeSpan value) { if (EndTime <= value) EndTime = value.Add(TimeSpan.FromHours(1)) is var e && e.TotalHours < 24 ? e : value; }

	public ScheduleEditVM(ScheduleVM list, ScheduleItem? item, DateTime date)
	{
		_list = list; _item = item;
		_start = _end = date.Date;
		_owner = AppState.Me;
		if (item == null) return;
		_title = item.Title; _place = item.Place; _memo = item.Memo; _owner = string.IsNullOrEmpty(item.Owner) ? Owners.Joint : item.Owner;
		_category = item.Category; _start = item.StartDate; _end = item.EndDate; _allDay = item.IsAllDay;
		if (TimeSpan.TryParse(item.StartTime, out var st)) _startTime = st;
		if (TimeSpan.TryParse(item.EndTime, out var et)) _endTime = et;
		_repeat = item.Repeat; _remind = ScheduleLogic.Reminds.FirstOrDefault(r => r.Days == item.RemindDays).Text ?? "하루 전";
		_remindTime = ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Minutes == item.RemindMinutes).Text ?? "안 함";
		_hasUntil = item.RepeatUntil != null; if (item.RepeatUntil is { } u) _until = u;
		_lunar = item.Lunar; _pinned = item.Pinned;
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetCategory(string c) => Category = c;
	[RelayCommand] private void SetRepeat(string r) => Repeat = r;
	[RelayCommand] private void SetRemind(string r) => Remind = r;
	[RelayCommand] private void SetRemindTime(string r) => RemindTime = r;

	[RelayCommand]
	private async Task Save()
	{
		if (string.IsNullOrWhiteSpace(Title)) { Error = "일정 이름을 적어주세요."; return; }
		var store = _list.Store;
		var it = _item ?? new ScheduleItem { Id = Guid.NewGuid().ToString("N") };
		it.Title = Title.Trim(); it.Place = Place.Trim(); it.Memo = Memo.Trim(); it.Owner = Owner; it.Category = Category;
		it.StartDate = Start.Date; it.EndDate = End < Start ? Start.Date : End.Date; it.IsAllDay = AllDay;
		it.StartTime = AllDay ? "" : $"{StartTime.Hours:00}:{StartTime.Minutes:00}";
		it.EndTime = AllDay ? "" : $"{EndTime.Hours:00}:{EndTime.Minutes:00}";
		it.Repeat = Repeat; it.RemindDays = ScheduleLogic.Reminds.FirstOrDefault(r => r.Text == Remind).Days;
		it.RemindMinutes = AllDay ? -1 : ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Text == RemindTime).Minutes;
		it.RepeatUntil = Repeat != "없음" && HasUntil ? Until.Date : null;
		it.Lunar = Repeat == ScheduleLogic.RYearly && Lunar;
		it.Pinned = Pinned;
		if (_item == null) store.Data.Items.Add(it);
		store.Save($"일정 {(_item == null ? "추가" : "수정")}: {it.Title}");
		Toast.Show($"✔ 일정 저장: {it.Title}");
		_list.Refresh();
		if (it.RemindDays >= 0 || it.RemindMinutes >= 0) await Notify.AskPermissionAsync();
		await VmPage.Pop();
	}
	[RelayCommand]
	private async Task Delete()
	{
		if (_item == null) return;
		await _list.DeleteAsync(_item);
		await VmPage.Pop();
	}
}

public static class SchedulePage
{
	public static Page Create(DateTime? date = null)
	{
		var vm = new ScheduleVM(date);
		var page = new VmPage("일정", vm, vm.Refresh);
		var grid = new MonthGrid();
		grid.SetBinding(MonthGrid.ItemsProperty, nameof(ScheduleVM.Cells));
		grid.Template = new DataTemplate(() => CellView(vm));
		var week = new Grid();
		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		for (int i = 0; i < 7; i++)
		{
			week.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			week.Add(new Label { Text = names[i], FontSize = 12, HorizontalOptions = LayoutOptions.Center, TextColor = Color.FromArgb(i == 0 ? "#E5484D" : i == 6 ? "#3D63DD" : "#6B7280") }, i);
		}

		// 위 버튼 줄: 오늘 · 검색 · 근무표
		var shiftBtn = new Button { Style = Sty("Small"), Command = vm.ToggleShiftCommand };
		shiftBtn.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, nameof(ScheduleVM.ShiftButtonText));
		var tools = new HorizontalStackLayout
		{
			Spacing = 6, HorizontalOptions = LayoutOptions.End, Margin = new Thickness(16, 0, 16, 4),
			Children = { shiftBtn, new Button { Text = "🔍", Style = Sty("Small"), Command = vm.ToggleSearchCommand }, new Button { Text = "오늘", Style = Sty("Small"), Command = vm.TodayCommand } }
		};

		// 한 줄로 추가
		var quick = Entry(nameof(ScheduleVM.QuickText), "한 줄로 추가: 내일 저녁 7시 엄마랑 저녁");
		quick.ReturnType = ReturnType.Done;
		quick.ReturnCommand = vm.QuickAddCommand;
		var quickBtn = new Button { Text = "추가", Style = Sty("Small"), BackgroundColor = Col("Brand"), TextColor = Colors.White, Command = vm.QuickAddCommand, VerticalOptions = LayoutOptions.Center };
		quickBtn.Visible(nameof(ScheduleVM.QuickPreview));
		var quickRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 6 };
		quickRow.Add(Box(quick)); quickRow.Add(quickBtn, 1);
		var quickCard = new VerticalStackLayout { Margin = new Thickness(16, 0, 16, 6), Spacing = 3, Children = { quickRow, Bound(nameof(ScheduleVM.QuickPreview), 12.5, color: "Brand").Visible(nameof(ScheduleVM.QuickPreview)) } };

		// 검색
		var search = Entry(nameof(ScheduleVM.Search), "🔍 일정 찾기 (이름·장소·메모)");
		var searchCard = Card(Box(search), Hint("찾은 일정이 없어요").Visible($"{nameof(ScheduleVM.SearchRows)}.Count", invert: true).Visible(nameof(ScheduleVM.HasSearch)),
			Rows(nameof(ScheduleVM.SearchRows), vm.OpenCommand)).Visible(nameof(ScheduleVM.SearchOn));

		// D-day
		var ddays = new HorizontalStackLayout { Spacing = 6 };
		ddays.SetBinding(BindableLayout.ItemsSourceProperty, nameof(ScheduleVM.DDays));
		BindableLayout.SetItemTemplate(ddays, new DataTemplate(() =>
		{
			var t = Bound("Title", 12.5); t.LineBreakMode = LineBreakMode.TailTruncation; t.MaximumWidthRequest = 130;
			var d = Bound("Text", 13, true); d.SetBinding(Label.TextColorProperty, new Binding("Color", converter: new HexColor()));
			var b = new Border
			{
				BackgroundColor = Colors.White, Stroke = Col("Line"), StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 }, Padding = new Thickness(10, 5),
				Content = new HorizontalStackLayout { Spacing = 6, Children = { new Label { Text = "📌", FontSize = 12 }, t, d } }
			};
			var tap = new TapGestureRecognizer { Command = vm.GoDDayCommand }; tap.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
			b.GestureRecognizers.Add(tap);
			return b;
		}));
		var ddayRow = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = ddays, Margin = new Thickness(16, 0, 16, 6), HorizontalScrollBarVisibility = ScrollBarVisibility.Never }
			.Visible(nameof(ScheduleVM.HasDDays));

		// 근무 지금
		var shiftNow = new Border
		{
			BackgroundColor = Color.FromArgb("#EEF0FB"), StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(12, 8), Margin = new Thickness(16, 0, 16, 6),
			Content = Bound(nameof(ScheduleVM.ShiftNow), 13.5, true)
		}.Visible(nameof(ScheduleVM.HasShiftNow));

		// 근무 입력 도구
		var gear = new Button { Text = "⚙ 근무 시간", Style = Sty("Small"), Command = vm.ShiftSettingsCommand, HorizontalOptions = LayoutOptions.End };
		var shiftHead = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		shiftHead.Add(CardTitle("근무표 입력")); shiftHead.Add(gear, 1);
		var shiftTools = Card(shiftHead,
			Chips(vm, nameof(ScheduleVM.BrushChips), nameof(ScheduleVM.SetBrushCommand)),
			Bound(nameof(ScheduleVM.ShiftStat), 12.5, color: "Sub")).Visible(nameof(ScheduleVM.ShiftMode));

		// 고른 날 근무: 24시간 막대
		var bar = new AbsoluteLayout { HeightRequest = 12 };
		bar.Children.Add(new BoxView { Color = Color.FromArgb("#EEF1F5"), CornerRadius = 6 });
		AbsoluteLayout.SetLayoutBounds((BindableObject)bar.Children[0], new Rect(0, 0, 1, 1));
		AbsoluteLayout.SetLayoutFlags((BindableObject)bar.Children[0], Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
		var segs = new AbsoluteLayout { HeightRequest = 12 };
		segs.SetBinding(BindableLayout.ItemsSourceProperty, nameof(ScheduleVM.Bar));
		BindableLayout.SetItemTemplate(segs, new DataTemplate(() =>
		{
			var bx = new BoxView { CornerRadius = 6 };
			bx.SetBinding(BoxView.ColorProperty, nameof(BarSeg.Color));
			bx.SetBinding(AbsoluteLayout.LayoutBoundsProperty, nameof(BarSeg.Bounds));
			AbsoluteLayout.SetLayoutFlags(bx, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
			return bx;
		}));
		var ticks = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto) } };
		var tickTexts = new[] { "0시", "6시", "12시", "18시", "24시" };
		for (int i = 0; i < 5; i++) ticks.Add(new Label { Text = tickTexts[i], FontSize = 9.5, TextColor = Color.FromArgb("#9CA3AF") }, i);
		var dayShiftTitle = Bound(nameof(ScheduleVM.DayShiftTitle), 14, true);
		dayShiftTitle.SetBinding(Label.TextColorProperty, nameof(ScheduleVM.DayShiftColor));
		var dayShift = new Border
		{
			StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }, Padding = new Thickness(12, 8), Margin = new Thickness(0, 4, 0, 4),
			Content = new VerticalStackLayout
			{
				Spacing = 4,
				Children = { dayShiftTitle, BoundHint(nameof(ScheduleVM.DayShiftSub)), new Grid { Children = { bar, segs } }, ticks }
			}
		}.Visible(nameof(ScheduleVM.HasDayShift));
		dayShift.SetBinding(VisualElement.BackgroundColorProperty, nameof(ScheduleVM.DayShiftBg));

		var dayHead = new HorizontalStackLayout { Spacing = 8, Children = { Bound(nameof(ScheduleVM.SelectedLabel), 15, true), Bound(nameof(ScheduleVM.LunarLabel), 11.5, color: "Sub") } };
		((View)dayHead.Children[1]).VerticalOptions = LayoutOptions.Center;

		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(
					Nav(nameof(ScheduleVM.MonthLabel), vm.PrevMonthCommand, vm.NextMonthCommand, vm.JumpCommand),
					tools, quickCard, searchCard, ddayRow, shiftNow, shiftTools,
					new Border { Style = Sty("Card"), Padding = new Thickness(4, 8), Content = new VerticalStackLayout { Children = { week, grid } } },
					Card(dayHead, dayShift, Hint("일정이 없어요. + 로 추가하세요.").Visible($"{nameof(ScheduleVM.DayRows)}.Count", invert: true),
						LifeSelectUI.Header(vm.Selection), LifeSelectUI.Rows(nameof(ScheduleVM.DayRows), vm.OpenCommand, vm.Selection)),
					Card(CardTitle("다가오는 일정 (60일)"), Rows(nameof(ScheduleVM.Upcoming), vm.OpenCommand))) },
				Fab(vm.AddCommand)
			}
		};
		page.Appearing += async (_, _) => await Notify.AskPermissionAsync(onlyOnce: true);
		return page;
	}

	/// <summary>달력 한 칸: 날짜 · 근무(색 동그라미 글자) · 전날 나이트 퇴근 · 일정 제목 2개</summary>
	private static View CellView(ScheduleVM vm)
	{
		var day = Bound(nameof(SchedCell.Day), 12.5, true);
		day.SetBinding(Label.TextColorProperty, nameof(SchedCell.DayColor));
		var code = new Label { FontSize = 9, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		code.SetBinding(Label.TextProperty, nameof(SchedCell.ShiftCode));
		var pill = new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 }, Padding = new Thickness(4, 0), HeightRequest = 14, MinimumWidthRequest = 16, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Content = code };
		pill.SetBinding(VisualElement.BackgroundColorProperty, nameof(SchedCell.ShiftColor));
		pill.Visible(nameof(SchedCell.HasShift));
		var top = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, Padding = new Thickness(3, 0) };
		top.Add(day); top.Add(pill, 1);
		var carry = Bound(nameof(SchedCell.Carry), 8.5);
		carry.SetBinding(Label.TextColorProperty, nameof(SchedCell.CarryColor));
		carry.Visible(nameof(SchedCell.HasCarry));
		carry.Margin = new Thickness(3, 0, 0, 0);
		var evs = new VerticalStackLayout { Spacing = 1 };
		evs.SetBinding(BindableLayout.ItemsSourceProperty, nameof(SchedCell.Events));
		BindableLayout.SetItemTemplate(evs, new DataTemplate(() =>
		{
			var l = new Label { FontSize = 8.5, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1, TextColor = Colors.White, Padding = new Thickness(2, 0) };
			l.SetBinding(Label.TextProperty, nameof(CellEvent.Text));
			l.SetBinding(VisualElement.BackgroundColorProperty, nameof(CellEvent.Color));
			return l;
		}));
		var more = Bound(nameof(SchedCell.More), 8, color: "Sub").Visible(nameof(SchedCell.HasMore));
		more.Margin = new Thickness(3, 0, 0, 0);
		var hol = Bound(nameof(SchedCell.HolidayShort), 8, color: "Up").Visible(nameof(SchedCell.HasHoliday));
		hol.Margin = new Thickness(3, 0, 0, 0);
		var cell = new Border
		{
			HeightRequest = 66, StrokeThickness = 1.5, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(1, 2), Margin = new Thickness(1),
			Content = new VerticalStackLayout { Spacing = 1, Children = { top, carry, evs, more, hol } }
		};
		cell.SetBinding(Border.StrokeProperty, nameof(SchedCell.Ring));
		cell.SetBinding(VisualElement.BackgroundColorProperty, nameof(SchedCell.Bg));
		cell.SetBinding(VisualElement.OpacityProperty, nameof(SchedCell.Opacity));
		var t = new TapGestureRecognizer { Command = vm.PickCommand };
		t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
		cell.GestureRecognizers.Add(t);
		return cell;
	}
}

/// <summary>"#RRGGBB" 글자 → 색</summary>
public class HexColor : IValueConverter
{
	public object Convert(object? v, Type t, object? p, System.Globalization.CultureInfo c) => v is string s && s.StartsWith('#') ? Color.FromArgb(s) : Colors.Gray;
	public object ConvertBack(object? v, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}

public static class ScheduleEditPage
{
	public static Page Create(ScheduleVM list, ScheduleItem? item, DateTime date)
	{
		var vm = new ScheduleEditVM(list, item, date);
		var page = new VmPage(item == null ? "새 일정" : "일정 수정", vm, null);
		var st = new TimePicker { FontSize = 15 }; st.SetBinding(TimePicker.TimeProperty, nameof(ScheduleEditVM.StartTime));
		var et = new TimePicker { FontSize = 15 }; et.SetBinding(TimePicker.TimeProperty, nameof(ScheduleEditVM.EndTime));
		var times = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
		times.Add(Field("시작 시간", st)); times.Add(Field("끝 시간", et), 1);
		var timeBox = new VerticalStackLayout
		{
			Children = { times, new Label { Text = "시간 알림 (폰 알림)", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.RemindTimeChips), nameof(ScheduleEditVM.SetRemindTimeCommand)) }
		}.Visible(nameof(ScheduleEditVM.ShowTime));
		var dates = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
		dates.Add(Field("시작", Date(nameof(ScheduleEditVM.Start)))); dates.Add(Field("끝", Date(nameof(ScheduleEditVM.End))), 1);
		var until = Field("반복 끝나는 날", Date(nameof(ScheduleEditVM.Until))).Visible(nameof(ScheduleEditVM.HasUntil));
		var repeatBox = new VerticalStackLayout
		{
			Children =
			{
				BoundHint(nameof(ScheduleEditVM.RepeatHint)),
				new VerticalStackLayout { Children = { SwitchRow("음력으로 해마다", nameof(ScheduleEditVM.Lunar), "부모님 생신·제사처럼 음력 날짜") } }.Visible(nameof(ScheduleEditVM.IsYearly)),
				SwitchRow("반복 끝 날짜 정하기", nameof(ScheduleEditVM.HasUntil)), until,
			}
		}.Visible(nameof(ScheduleEditVM.IsRepeat));
		var err = Bound(nameof(ScheduleEditVM.Error), 13, color: "Up").Visible(nameof(ScheduleEditVM.Error));
		var del = new Button { Text = "이 일정 지우기", Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 12, 0, 0), Command = vm.DeleteCommand };
		del.SetBinding(VisualElement.IsVisibleProperty, nameof(ScheduleEditVM.IsEdit));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20),
			Children =
			{
				Field("일정", Entry(nameof(ScheduleEditVM.Title), "예: 엄마 생신, 치과")),
				new Label { Text = "분류", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.CategoryChips), nameof(ScheduleEditVM.SetCategoryCommand)),
				new Label { Text = "누구", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.OwnerChips), nameof(ScheduleEditVM.SetOwnerCommand)),
				dates,
				BoundHint(nameof(ScheduleEditVM.LunarHint)),
				SwitchRow("하루 종일", nameof(ScheduleEditVM.AllDay)),
				timeBox,
				new Label { Text = "반복", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.RepeatChips), nameof(ScheduleEditVM.SetRepeatCommand)),
				repeatBox,
				new Label { Text = "날짜 알림 (아침 9시에 폰 알림)", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.RemindChips), nameof(ScheduleEditVM.SetRemindCommand)),
				SwitchRow("📌 D-day로 고정", nameof(ScheduleEditVM.Pinned), "일정 화면·위젯 위에 늘 남은 날을 보여줘요"),
				Field("장소 (선택)", Entry(nameof(ScheduleEditVM.Place))),
				Field("메모 (선택)", Editor(nameof(ScheduleEditVM.Memo), "", 60)),
				err, del
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════ 근무 시간 설정 (데이·이브닝·나이트·오프) ═══════════════════════
public partial class ShiftTypeEdit : ObservableObject
{
	public ShiftType T { get; }
	public ShiftTypeEdit(ShiftType t)
	{
		T = t; _name = t.Name; _code = t.Code; _color = t.Color;
		_isWork = ShiftLogic.IsWork(t);
		_start = TimeSpan.TryParse(t.Start, out var s) ? s : new(9, 0, 0);
		_end = TimeSpan.TryParse(t.End, out var e) ? e : new(18, 0, 0);
		_remind = ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Minutes == t.RemindMinutes).Text ?? "안 함";
	}
	[ObservableProperty] private string _name;
	[ObservableProperty] private string _code;
	[ObservableProperty] private string _color;
	[ObservableProperty] private bool _isWork;
	[ObservableProperty] private TimeSpan _start;
	[ObservableProperty] private TimeSpan _end;
	[ObservableProperty] private string _remind;
	public Color Accent => Microsoft.Maui.Graphics.Color.FromArgb(Color);
	public string Preview => !IsWork ? "💤 쉬는 날" : $"{ShiftLogic.Icon(Make())} {ShiftLogic.TimeText(Make())} · {ShiftLogic.Hours(Make()):0.#}시간";
	partial void OnStartChanged(TimeSpan value) => OnPropertyChanged(nameof(Preview));
	partial void OnEndChanged(TimeSpan value) => OnPropertyChanged(nameof(Preview));
	partial void OnIsWorkChanged(bool value) => OnPropertyChanged(nameof(Preview));
	partial void OnColorChanged(string value) => OnPropertyChanged(nameof(Accent));
	public List<string> RemindList => ScheduleLogic.RemindTimes.Select(r => r.Text).ToList();
	private ShiftType Make() => new() { Start = IsWork ? $"{Start.Hours:00}:{Start.Minutes:00}" : "", End = IsWork ? $"{End.Hours:00}:{End.Minutes:00}" : "" };
	public static readonly string[] Palette = { "#F2A900", "#E8590C", "#3B3F8F", "#12A26B", "#DB5C8A", "#1098AD", "#7048E8", "#6B7280" };
	[RelayCommand] private void NextColor() => Color = Palette[(Array.IndexOf(Palette, Color) + 1) % Palette.Length];
	public void Apply()
	{
		T.Name = Name.Trim(); T.Code = Code.Trim().ToUpperInvariant(); T.Color = Color;
		T.Start = IsWork ? $"{Start.Hours:00}:{Start.Minutes:00}" : ""; T.End = IsWork ? $"{End.Hours:00}:{End.Minutes:00}" : "";
		T.RemindMinutes = IsWork ? ScheduleLogic.RemindTimes.FirstOrDefault(r => r.Text == Remind).Minutes : -1;
	}
}

public partial class ShiftSettingsVM : ObservableObject
{
	private readonly ScheduleVM _cal;
	public System.Collections.ObjectModel.ObservableCollection<ShiftTypeEdit> Types { get; } = new();
	[ObservableProperty] private string _owner;
	public List<Chip> OwnerChips => new[] { Owners.Wife, Owners.Husband }.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	public ShiftSettingsVM(ScheduleVM cal)
	{
		_cal = cal;
		ShiftLogic.Ensure(cal.Shifts.Data);
		_owner = cal.Shifts.Data.Owner;
		foreach (var t in ShiftLogic.Ordered(cal.Shifts.Data)) Types.Add(new ShiftTypeEdit(t));
	}
	[RelayCommand]
	private void AddType()
	{
		var t = new ShiftType { Code = "S", Name = "새 근무", Start = "09:00", End = "18:00", Color = "#1098AD", Order = Types.Count };
		Types.Add(new ShiftTypeEdit(t));
	}
	[RelayCommand]
	private async Task Remove(ShiftTypeEdit e)
	{
		var used = _cal.Shifts.Data.Days.Count(d => d.TypeId == e.T.Id);
		if (!await Shell.Current.DisplayAlert("근무 종류 지우기", $"'{e.Name}'을(를) 지울까요?" + (used > 0 ? $"\n달력에 적힌 {used}칸도 함께 지워져요." : ""), "지우기", "취소")) return;
		Types.Remove(e);
	}
	[RelayCommand]
	private async Task Save()
	{
		if (Types.Any(t => string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Code))) { await Shell.Current.DisplayAlert("확인", "이름과 짧은 글자(D·E·N 같은)를 모두 적어주세요.", "확인"); return; }
		var d = _cal.Shifts.Data;
		var keep = Types.Select(t => t.T).ToHashSet();
		d.Days.RemoveAll(x => d.Types.Any(t => t.Id == x.TypeId && !keep.Contains(t)));
		for (int i = 0; i < Types.Count; i++) { Types[i].Apply(); Types[i].T.Order = i; }
		d.Types = Types.Select(t => t.T).ToList();
		d.Owner = Owner;
		_cal.Shifts.Save("근무 시간 설정");
		_cal.Refresh();
		if (d.Types.Any(t => t.RemindMinutes >= 0)) await Notify.AskPermissionAsync();
		Toast.Show("✔ 근무 시간을 저장했어요");
		await VmPage.Pop();
	}
}

public static class ShiftSettingsPage
{
	public static Page Create(ScheduleVM cal)
	{
		var vm = new ShiftSettingsVM(cal);
		var page = new VmPage("근무 시간 설정", vm, null);
		var list = new VerticalStackLayout { Spacing = 10 };
		BindableLayout.SetItemsSource(list, vm.Types);
		BindableLayout.SetItemTemplate(list, new DataTemplate(() =>
		{
			var color = new Button { WidthRequest = 34, HeightRequest = 34, CornerRadius = 17, Padding = 0, Text = "" };
			color.SetBinding(VisualElement.BackgroundColorProperty, nameof(ShiftTypeEdit.Accent));
			color.SetBinding(Microsoft.Maui.Controls.Button.CommandProperty, nameof(ShiftTypeEdit.NextColorCommand));
			var code = Entry(nameof(ShiftTypeEdit.Code), "D"); code.WidthRequest = 56; code.MaxLength = 3;
			var name = Entry(nameof(ShiftTypeEdit.Name), "데이");
			var head = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
			var rm = new Button { Text = "✕", Style = Sty("Small"), BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#9CA3AF") };
			rm.SetBinding(Microsoft.Maui.Controls.Button.CommandProperty, new Binding(nameof(ShiftSettingsVM.RemoveCommand), source: vm));
			rm.SetBinding(Microsoft.Maui.Controls.Button.CommandParameterProperty, ".");
			head.Add(color); head.Add(Box(code), 1); head.Add(Box(name), 2); head.Add(rm, 3);
			var st = new TimePicker { FontSize = 15 }; st.SetBinding(TimePicker.TimeProperty, nameof(ShiftTypeEdit.Start));
			var et = new TimePicker { FontSize = 15 }; et.SetBinding(TimePicker.TimeProperty, nameof(ShiftTypeEdit.End));
			var times = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
			times.Add(Field("출근", st)); times.Add(Field("퇴근 (이르면 다음 날)", et), 1);
			var remind = new Picker { Title = "출근 알림", FontSize = 15 };
			remind.SetBinding(Microsoft.Maui.Controls.Picker.ItemsSourceProperty, nameof(ShiftTypeEdit.RemindList));
			remind.SetBinding(Microsoft.Maui.Controls.Picker.SelectedItemProperty, nameof(ShiftTypeEdit.Remind));
			var work = new VerticalStackLayout { Children = { times, Field("출근 알림", remind) } }.Visible(nameof(ShiftTypeEdit.IsWork));
			var preview = Bound(nameof(ShiftTypeEdit.Preview), 13, true);
			preview.SetBinding(Label.TextColorProperty, nameof(ShiftTypeEdit.Accent));
			return new Border { Style = Sty("Card"), Margin = 0, Content = new VerticalStackLayout { Spacing = 4, Children = { head, SwitchRow("일하는 근무", nameof(ShiftTypeEdit.IsWork)), work, preview } } };
		}));
		page.Content = WithBottomBar(new VerticalStackLayout
		{
			Padding = new Thickness(16, 8, 16, 20), Spacing = 8,
			Children =
			{
				new Label { Text = "누구 근무표", Style = Sty("Field") }, Chips(vm, nameof(ShiftSettingsVM.OwnerChips), nameof(ShiftSettingsVM.SetOwnerCommand)),
				Hint("병원 근무 시간에 맞게 고치세요. 퇴근이 출근보다 이르면(나이트) 다음 날 아침 퇴근으로 봐요. 동그라미를 누르면 색이 바뀌어요."),
				list,
				new Button { Text = "+ 근무 종류 추가 (상근·휴가 등)", Style = Sty("Small"), Command = vm.AddTypeCommand, HorizontalOptions = LayoutOptions.Start },
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}
