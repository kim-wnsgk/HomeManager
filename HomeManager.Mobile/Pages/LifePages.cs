using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Core.Helpers;
using HomeManager.Core.Services;
using HomeManager.Core.Sync;
using HomeManager.Diary.ViewModels;
using HomeManager.Memo.ViewModels;
using HomeManager.Mobile.Services;
using HomeManager.Mobile.ViewModels;
using HomeManager.Schedule.ViewModels;
using HomeManager.Shopping.ViewModels;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;
using static HomeManager.Mobile.Services.UI;
using MemoData = HomeManager.Memo.ViewModels.MemoData;
using DiaryData = HomeManager.Diary.ViewModels.DiaryData;
using ShoppingData = HomeManager.Shopping.ViewModels.ShoppingData;
using ScheduleData = HomeManager.Schedule.ViewModels.ScheduleData;

namespace HomeManager.Mobile.Pages;

// ═══════════════════════════════ 메모 ═══════════════════════════════
public partial class MemoListVM : ObservableObject
{
	public static readonly (string Name, string Bg, string Accent)[] Palette =
	{
		("노랑", "#FFF8DB", "#F0B429"), ("파랑", "#E7EFFE", "#3D63DD"), ("초록", "#E3F6EC", "#12A26B"),
		("분홍", "#FCE8EF", "#DB5C8A"), ("보라", "#EFE9FB", "#7C5CD6"), ("회색", "#F1F3F6", "#6B7280"),
	};
	public static string Bg(string c) => Palette.FirstOrDefault(p => p.Name == c).Bg ?? "#FFF8DB";

	public readonly LifeStore<MemoData> Store = new("memos.json");
	[ObservableProperty] private string _search = "";
	[ObservableProperty] private string _author = "전체";
	[ObservableProperty] private List<RowItem> _rows = new();
	[ObservableProperty] private List<Chip> _authorChips = new();
	partial void OnSearchChanged(string value) => Refresh();
	partial void OnAuthorChanged(string value) => Refresh();
	/// <summary>선택 모드 (체크해서 한꺼번에 삭제)</summary>
	public LifeSelect Selection { get; }
	public MemoListVM() => Selection = new LifeSelect(t => ((MemoItem)t).Id, DeleteMany);

	public void Refresh()
	{
		Store.ReloadIfChanged();
		AuthorChips = new[] { "전체", Owners.Husband, Owners.Wife, Owners.Joint }.Select(o => new Chip(o, o == Author, AppState.OwnerColor(o))).ToList();
		var q = Search.Trim();
		var rows = Store.Data.Items
			.Where(m => Author == "전체" || m.Author == Author)
			.Where(m => q == "" || m.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || m.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
			.OrderByDescending(m => m.Pinned)   // 고정 먼저, 그다음은 저장된 순서 (끌어서 바꾼 순서)
			.Select(m => new RowItem
			{
				Icon = m.Pinned ? "📌" : "",
				Title = string.IsNullOrWhiteSpace(m.Title) ? FirstLine(m.Content) : m.Title,
				Sub = string.IsNullOrWhiteSpace(m.Title) ? Preview(m.Content, skipFirst: true) : Preview(m.Content),
				Badge = m.Author, BadgeColor = AppState.OwnerColor(m.Author),
				RightSub = m.UpdatedAt.Date == DateTime.Today ? m.UpdatedAt.ToString("HH:mm") : m.UpdatedAt.ToString("M.d"),
				Bg = Color.FromArgb(Bg(m.Color)), Tag = m
			}).ToList();
		Selection.SetRows(rows);
		Rows = rows;
	}

	/// <summary>체크한 메모 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
	private void DeleteMany(List<object> tags)
	{
		var ids = tags.OfType<MemoItem>().Select(m => m.Id).ToHashSet();
		var removed = Store.Data.Items.Select((m, i) => (Idx: i, Item: m)).Where(x => ids.Contains(x.Item.Id)).ToList();
		if (removed.Count == 0) return;
		foreach (var (_, m) in removed) Store.Data.Items.Remove(m);
		Store.Save($"메모 삭제: {removed.Count}개");
		Refresh();
		Toast.Show($"메모 {removed.Count}개를 지웠어요", "되돌리기", () =>
		{
			foreach (var (idx, m) in removed) Store.Data.Items.Insert(Math.Min(idx, Store.Data.Items.Count), m);
			Store.Save($"메모 복구: {removed.Count}개");
			AppState.RaiseChanged();
		});
	}
	private static string FirstLine(string s) => (s.Split('\n').FirstOrDefault() ?? "").Trim() is { Length: > 0 } l ? (l.Length > 30 ? l[..30] + "…" : l) : "(빈 메모)";
	private static string Preview(string s, bool skipFirst = false)
	{
		var lines = s.Split('\n').Select(x => x.Trim()).Where(x => x != "").Skip(skipFirst ? 1 : 0);
		var t = string.Join(" ", lines);
		return t.Length > 60 ? t[..60] + "…" : t;
	}

	[RelayCommand] private void SetAuthor(string a) => Author = a;
	/// <summary>길게 눌러 끌어서 순서 바꾸기</summary>
	public void Move(RowItem a, RowItem b)
	{
		if (a.Tag is not MemoItem x || b.Tag is not MemoItem y || !ListOrder.Move(Store.Data.Items, x, y)) return;
		Store.Save(ListOrder.Label("메모"));
		AppState.RaiseChanged();
	}
	[RelayCommand] private Task Add() => VmPage.Push(MemoEditPage.Create(this, null));
	[RelayCommand] private Task Open(RowItem r) => VmPage.Push(MemoEditPage.Create(this, (MemoItem)r.Tag!));
}

public partial class MemoEditVM : ObservableObject
{
	private readonly MemoListVM _list;
	private MemoItem? _item;
	[ObservableProperty] private string _title = "";
	[ObservableProperty] private string _content = "";
	[ObservableProperty] private string _author = AppState.Me;
	[ObservableProperty] private string _color = "노랑";
	[ObservableProperty] private bool _pinned;
	public bool IsEdit => _item != null;
	public List<Chip> AuthorChips => new[] { Owners.Husband, Owners.Wife, Owners.Joint }.Select(o => new Chip(o, o == Author, AppState.OwnerColor(o))).ToList();
	public List<Chip> ColorChips => MemoListVM.Palette.Select(p => new Chip(p.Name, p.Name == Color, Microsoft.Maui.Graphics.Color.FromArgb(p.Accent))).ToList();
	public Color PageBg => Microsoft.Maui.Graphics.Color.FromArgb(MemoListVM.Bg(Color));
	partial void OnAuthorChanged(string value) => OnPropertyChanged(nameof(AuthorChips));
	partial void OnColorChanged(string value) { OnPropertyChanged(nameof(ColorChips)); OnPropertyChanged(nameof(PageBg)); }

	public MemoEditVM(MemoListVM list, MemoItem? item)
	{
		_list = list; _item = item;
		if (item != null) { _title = item.Title; _content = item.Content; _author = item.Author; _color = item.Color; _pinned = item.Pinned; }
	}
	[RelayCommand] private void SetAuthor(string a) => Author = a;
	[RelayCommand] private void SetColor(string c) => Color = c;

	/// <summary>화면을 나갈 때 자동 저장 (내용이 비었으면 새 메모는 만들지 않음)</summary>
	public void SaveIfChanged()
	{
		var store = _list.Store;
		if (_item == null)
		{
			if (string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Content)) return;
			_item = new MemoItem { Id = Guid.NewGuid().ToString("N"), CreatedAt = DateTime.Now };
			store.Data.Items.Insert(0, _item);   // 새 메모는 맨 위 (PC·맥과 같음)
		}
		else if (_item.Title == Title && _item.Content == Content && _item.Author == Author && _item.Color == Color && _item.Pinned == Pinned) return;
		bool isNew = _item.UpdatedAt == default || _item.CreatedAt == _item.UpdatedAt && _item.Title == "" && _item.Content == "";
		_item.Title = Title; _item.Content = Content; _item.Author = Author; _item.Color = Color; _item.Pinned = Pinned; _item.UpdatedAt = DateTime.Now;
		store.Save($"메모 {(isNew ? "추가" : "수정")}: {(Title == "" ? Content.Split('\n')[0] : Title)}");
		Toast.Show("✔ 메모를 저장했어요");
	}

	[RelayCommand]
	private async Task Delete()
	{
		if (_item == null) { _title = ""; _content = ""; await VmPage.Pop(); return; }
		if (!await Shell.Current.DisplayAlert("삭제", "이 메모를 지울까요?", "지우기", "취소")) return;
		var store = _list.Store; var it = _item; var idx = store.Data.Items.IndexOf(it);
		store.Data.Items.Remove(it);
		store.Save($"메모 삭제: {it.Title}");
		_item = null; Title = ""; Content = "";
		Toast.Show("메모를 지웠어요", "되돌리기", () => { store.Data.Items.Insert(Math.Min(idx, store.Data.Items.Count), it); store.Save("메모 복구"); AppState.RaiseChanged(); });
		await VmPage.Pop();
	}
}

public static class MemoListPage
{
	public static Page Create()
	{
		var vm = new MemoListVM();
		var page = new VmPage("메모", vm, vm.Refresh);
		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(
					Pad(Box(Entry(nameof(MemoListVM.Search), "메모 검색")), 12, 4, 4),
					Pad(Chips(vm, nameof(MemoListVM.AuthorChips), nameof(MemoListVM.SetAuthorCommand)), 12, 2, 2),
					Pad(Hint("메모가 없어요. + 를 눌러 새로 써보세요.").Visible($"{nameof(MemoListVM.Rows)}.Count", invert: true), 16),
					Pad(Hint("길게 눌러 끌면 순서를 바꿀 수 있어요.").Visible($"{nameof(MemoListVM.Rows)}.Count"), 16),
					Pad(LifeSelectUI.Header(vm.Selection), 12, 2, 0),
					Card(LifeSelectUI.Rows(nameof(MemoListVM.Rows), vm.OpenCommand, vm.Selection, vm.Move)).Visible($"{nameof(MemoListVM.Rows)}.Count")) },
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
}

/// <summary>메모·쇼핑: 한 화면에 탭 두 개 (PC·맥과 같음). 마지막에 본 탭으로 열림</summary>
public static class MemoShopPage
{
	private static int _last;
	public static Page Create(int? tab = null) =>
		new TabHostPage("메모·쇼핑", new (string, Func<Page>)[] { ("📝 메모", MemoListPage.Create), ("🛒 쇼핑 리스트", ShoppingPage.Create) },
			tab ?? _last, i => _last = i);
}

public static class MemoEditPage
{
	public static Page Create(MemoListVM list, MemoItem? item)
	{
		var vm = new MemoEditVM(list, item);
		var page = new MemoEditHost(vm) { Title = item == null ? "새 메모" : "메모" };
		var title = Entry(nameof(MemoEditVM.Title), "제목 (선택)");
		title.FontSize = 18; title.FontAttributes = FontAttributes.Bold;
		var body = Editor(nameof(MemoEditVM.Content), "내용을 적어주세요", 260);
		page.Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(16, 8, 16, 40), Spacing = 6,
				Children =
				{
					Box(title), Box(body),
					SwitchRow("맨 위에 고정 📌", nameof(MemoEditVM.Pinned)),
					new Label { Text = "누구 메모", Style = Sty("Field") },
					Chips(vm, nameof(MemoEditVM.AuthorChips), nameof(MemoEditVM.SetAuthorCommand)),
					new Label { Text = "색", Style = Sty("Field") },
					Chips(vm, nameof(MemoEditVM.ColorChips), nameof(MemoEditVM.SetColorCommand)),
					Hint("뒤로 가면 자동으로 저장돼요."),
					new Button { Text = "이 메모 지우기", Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(0, 16, 0, 0), Command = vm.DeleteCommand }
				}
			}
		};
		page.SetBinding(VisualElement.BackgroundColorProperty, nameof(MemoEditVM.PageBg));
		return page;
	}
}

public class MemoEditHost : ContentPage
{
	private readonly MemoEditVM _vm;
	public MemoEditHost(MemoEditVM vm) { _vm = vm; BindingContext = vm; Shell.SetTabBarIsVisible(this, false); }
	protected override void OnAppearing() { base.OnAppearing(); SyncCenter.BeforeSync += Flush; }
	protected override void OnDisappearing() { SyncCenter.BeforeSync -= Flush; _vm.SaveIfChanged(); base.OnDisappearing(); }
	private void Flush() => MainThread.BeginInvokeOnMainThread(_vm.SaveIfChanged);
}

// ═══════════════════════════════ 일기 ═══════════════════════════════
public partial class DiaryVM : ObservableObject
{
	public readonly LifeStore<DiaryData> Store = new("diary.json");
	private DiaryItem? _item;
	private bool _loading;
	[ObservableProperty] private DateTime _date = DateTime.Today;
	[ObservableProperty] private string _author = AppState.Me;
	[ObservableProperty] private string _title = "";
	[ObservableProperty] private string _body = "";
	[ObservableProperty] private string _mood = "좋음";
	[ObservableProperty] private string _weather = "";
	[ObservableProperty] private string _savedText = "";
	[ObservableProperty] private List<RowItem> _recent = new();
	[ObservableProperty] private string _other = "";
	[ObservableProperty] private string _streakText = "";
	[ObservableProperty] private string _monthText = "";
	[ObservableProperty] private List<RowItem> _memories = new();
	[ObservableProperty] private string _search = "";
	public bool HasMemories => Memories.Count > 0;
	public string MemoriesTitle => $"{Date:M월 d일}의 지난 일기";
	public bool IsSearching => !string.IsNullOrWhiteSpace(Search);
	public string RecentTitle => IsSearching ? "검색 결과" : "지난 일기";
	/// <summary>날짜마다 바뀌는 오늘의 질문 (빈 일기에 흐리게)</summary>
	public string Prompt => DiaryInsights.Prompt(Date, Author);
	partial void OnMemoriesChanged(List<RowItem> value) { OnPropertyChanged(nameof(HasMemories)); OnPropertyChanged(nameof(MemoriesTitle)); }
	partial void OnSearchChanged(string value) { OnPropertyChanged(nameof(IsSearching)); OnPropertyChanged(nameof(RecentTitle)); LoadRecent(); }

	public string DateLabel => Date.ToString("yyyy년 M월 d일 dddd") + (KoreanHolidays.Name(Date) is { } h ? $" · {h}" : "") + " ▾";
	public List<Chip> AuthorChips => new[] { Owners.Husband, Owners.Wife }.Select(o => new Chip($"{o}의 일기", o == Author, AppState.OwnerColor(o), o)).ToList();
	public List<Chip> MoodChips => Moods.List.Select(m => new Chip(m.Name, m.Name == Mood, Color.FromArgb(m.Color))).ToList();
	public List<Chip> WeatherChips => Moods.Weathers.Select(w => new Chip(w, w == Weather)).ToList();

	partial void OnDateChanged(DateTime value) { SaveIfChanged(); OnPropertyChanged(nameof(DateLabel)); Load(); }
	partial void OnAuthorChanged(string value) { OnPropertyChanged(nameof(AuthorChips)); OnPropertyChanged(nameof(Prompt)); Load(); }
	partial void OnMoodChanged(string value) => OnPropertyChanged(nameof(MoodChips));
	partial void OnWeatherChanged(string value) => OnPropertyChanged(nameof(WeatherChips));

	[RelayCommand] private void Prev() => Date = Date.AddDays(-1);
	[RelayCommand] private void Next() => Date = Date.AddDays(1);
	[RelayCommand] private void Today() => Date = DateTime.Today;
	/// <summary>날짜 누르면 연도 → 월 → 일 고르기</summary>
	[RelayCommand] private async Task Jump() { if (await DateJumpPicker.PickAsync(Date) is { } d) Date = d; }
	[RelayCommand] private void SetAuthor(string a) { SaveIfChanged(); Author = a; }
	[RelayCommand] private void SetMood(string m) => Mood = m;
	[RelayCommand] private void SetWeather(string w) => Weather = Weather == w ? "" : w;
	[RelayCommand] private void Save() { SaveIfChanged(); Toast.Show("✔ 일기를 저장했어요"); }
	[RelayCommand] private void Open(RowItem r) { if (r.Tag is DiaryItem d) { SaveIfChanged(); _author = d.Author; OnPropertyChanged(nameof(Author)); OnPropertyChanged(nameof(AuthorChips)); if (Search != "") Search = ""; Date = d.Date.Date; } }
	[RelayCommand] private void ClearSearch() => Search = "";

	public void Refresh() { if (Store.ReloadIfChanged()) Load(); else { Load(); } }

	public void Load()
	{
		_loading = true;
		foreach (var d in Store.Data.Items) d.Mood = Moods.Normalize(d.Mood);
		_item = Store.Data.Items.FirstOrDefault(d => d.Date.Date == Date.Date && d.Author == Author);
		Title = _item?.Title ?? ""; Body = _item?.Body ?? ""; Mood = _item?.Mood ?? "좋음"; Weather = _item?.Weather ?? "";
		SavedText = _item == null ? "아직 안 쓴 날이에요" : $"{_item.UpdatedAt:M.d HH:mm} 저장됨";
		var other = Store.Data.Items.FirstOrDefault(d => d.Date.Date == Date.Date && d.Author != Author);
		Other = other == null ? "" : $"{other.Author}의 일기도 있어요 · {other.Mood}" + (string.IsNullOrWhiteSpace(other.Title) ? "" : $" · {other.Title}");
		var items = Store.Data.Items;
		var month = Date;
		var moods = string.Join(" · ", DiaryInsights.MoodCounts(items, month).Where(m => m.Count > 0).Select(m => $"{m.Name} {m.Count}"));
		MonthText = $"{month:M월} " + DiaryInsights.MonthSummary(items, month).Replace("이번 달 ", "") + (moods == "" ? "" : $"  ({moods})");
		StreakText = DiaryInsights.StreakText(items);
		Memories = DiaryInsights.Memories(items, Date).Select(d => ToRow(d, DiaryInsights.YearsAgo(d) + $" · {d.Mood}", DiaryInsights.Snippet(d, "", 60))).ToList();
		OnPropertyChanged(nameof(Prompt));
		LoadRecent();
		_loading = false;
	}

	/// <summary>지난 일기 40개, 검색 중이면 찾은 일기 (찾은 말 앞뒤 한 줄)</summary>
	private void LoadRecent()
	{
		var q = Search.Trim();
		var list = q == "" ? Store.Data.Items.OrderByDescending(d => d.Date).Take(40) : DiaryInsights.Search(Store.Data.Items, q);
		var recent = list.Select(d => ToRow(d, $"{d.Date:yyyy.M.d (ddd)} · {d.Mood}" + (d.Weather == "" ? "" : $" · {d.Weather}"), q == "" ? "" : DiaryInsights.Snippet(d, q, 60))).ToList();
		Selection.SetRows(recent);
		Recent = recent;
	}

	private static RowItem ToRow(DiaryItem d, string sub, string snippet) => new()
	{
		Title = string.IsNullOrWhiteSpace(d.Title) ? (d.Body.Length > 24 ? d.Body[..24] + "…" : d.Body).Replace("\n", " ") : d.Title,
		Sub = snippet == "" ? sub : sub + "\n" + snippet,
		Badge = d.Author, BadgeColor = AppState.OwnerColor(d.Author),
		Icon = "●", Tag = d
	};

	/// <summary>지난 일기 선택 모드 (체크해서 한꺼번에 삭제)</summary>
	public LifeSelect Selection { get; }
	public DiaryVM() => Selection = new LifeSelect(t => ((DiaryItem)t).Id, DeleteMany);

	/// <summary>체크한 일기 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
	private void DeleteMany(List<object> tags)
	{
		SaveIfChanged();   // 쓰던 일기 먼저 저장
		var ids = tags.OfType<DiaryItem>().Select(d => d.Id).ToHashSet();
		var del = Store.Data.Items.Where(d => ids.Contains(d.Id)).ToList();
		if (del.Count == 0) return;
		foreach (var d in del) Store.Data.Items.Remove(d);
		Store.Save($"일기 삭제: {del.Count}개");
		Load();
		Toast.Show($"일기 {del.Count}개를 지웠어요", "되돌리기", () => { Store.Data.Items.AddRange(del); Store.Save($"일기 복구: {del.Count}개"); Load(); });
	}

	public void SaveIfChanged()
	{
		if (_loading) return;
		if (_item == null)
		{
			if (string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Body)) return;
			_item = new DiaryItem { Id = Guid.NewGuid().ToString("N"), Date = Date.Date, Author = Author, CreatedAt = DateTime.Now };
			Store.Data.Items.Add(_item);
		}
		else if (_item.Title == Title && _item.Body == Body && _item.Mood == Mood && _item.Weather == Weather) return;
		_item.Title = Title; _item.Body = Body; _item.Mood = Mood; _item.Weather = Weather; _item.UpdatedAt = DateTime.Now;
		Store.Save($"일기 저장: {Author} {_item.Date:yyyy.M.d}");
		SavedText = $"{_item.UpdatedAt:HH:mm} 저장됨";
	}

	[RelayCommand]
	private async Task Delete()
	{
		if (_item == null) return;
		if (!await Shell.Current.DisplayAlert("삭제", $"{Author}의 {Date:M월 d일} 일기를 지울까요?", "지우기", "취소")) return;
		var it = _item;
		Store.Data.Items.Remove(it);
		Store.Save($"일기 삭제: {it.Author} {it.Date:yyyy.M.d}");
		Load();
		Toast.Show("일기를 지웠어요", "되돌리기", () => { Store.Data.Items.Add(it); Store.Save("일기 복구"); Load(); });
	}
}

public static class DiaryPageBuilder
{
	public static Page Create()
	{
		var vm = new DiaryVM();
		var page = new DiaryHost(vm) { Title = "일기" };
		var title = Entry(nameof(DiaryVM.Title), "오늘의 제목");
		title.FontSize = 17; title.FontAttributes = FontAttributes.Bold;
		var body = Editor(nameof(DiaryVM.Body), "", 220);
		body.SetBinding(Microsoft.Maui.Controls.Editor.PlaceholderProperty, nameof(DiaryVM.Prompt));   // 날마다 바뀌는 오늘의 질문
		var memTitle = CardTitle(""); memTitle.SetBinding(Label.TextProperty, nameof(DiaryVM.MemoriesTitle)); memTitle.TextColor = Color.FromArgb("#DB5C8A");
		var memories = Card(memTitle, Rows(nameof(DiaryVM.Memories), vm.OpenCommand)).Visible(nameof(DiaryVM.HasMemories));
		var recentTitle = CardTitle(""); recentTitle.SetBinding(Label.TextProperty, nameof(DiaryVM.RecentTitle));
		var search = new Entry { Placeholder = "일기 검색 (제목·내용)", FontSize = 14.5, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
		search.SetBinding(Microsoft.Maui.Controls.Entry.TextProperty, nameof(DiaryVM.Search));
		page.Content = WithBottomBar(Stack(
			Nav(nameof(DiaryVM.DateLabel), vm.PrevCommand, vm.NextCommand, vm.JumpCommand),
			Pad(new VerticalStackLayout { Children = { Bound(nameof(DiaryVM.StreakText), 13, true, "Brand"), BoundHint(nameof(DiaryVM.MonthText)) } }, 16, 0, 8),
			Pad(Chips(vm, nameof(DiaryVM.AuthorChips), nameof(DiaryVM.SetAuthorCommand)), 12, 0, 0),
			Card(
				new Label { Text = "기분", Style = Sty("Field") },
				Chips(vm, nameof(DiaryVM.MoodChips), nameof(DiaryVM.SetMoodCommand)),
				new Label { Text = "날씨", Style = Sty("Field") },
				Chips(vm, nameof(DiaryVM.WeatherChips), nameof(DiaryVM.SetWeatherCommand)),
				Box(title),
				Box(body),
				BoundHint(nameof(DiaryVM.SavedText)),
				BoundHint(nameof(DiaryVM.Other))),
			memories,
			Card(recentTitle, Box(search), LifeSelectUI.Header(vm.Selection), LifeSelectUI.Rows(nameof(DiaryVM.Recent), vm.OpenCommand, vm.Selection)),
			Pad(new Button { Text = "이 날 일기 지우기", Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), HorizontalOptions = LayoutOptions.Start, Command = vm.DeleteCommand })),
			Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

public class DiaryHost : ContentPage
{
	private readonly DiaryVM _vm;
	public DiaryHost(DiaryVM vm) { _vm = vm; BindingContext = vm; Shell.SetTabBarIsVisible(this, false); }
	protected override void OnAppearing() { base.OnAppearing(); SyncCenter.BeforeSync += Flush; AppState.Changed += _vm.Refresh; _vm.Load(); }
	protected override void OnDisappearing() { SyncCenter.BeforeSync -= Flush; AppState.Changed -= _vm.Refresh; _vm.SaveIfChanged(); base.OnDisappearing(); }
	private void Flush() => MainThread.BeginInvokeOnMainThread(_vm.SaveIfChanged);
}

// ═══════════════════════════════ 쇼핑 ═══════════════════════════════
public partial class ShoppingVM : ObservableObject
{
	private readonly LifeStore<ShoppingData> _store = new("shopping.json");
	private const string EditChip = "\u0001edit";
	[ObservableProperty] private string _inName = "";
	[ObservableProperty] private string _inQty = "";
	[ObservableProperty] private string _inPrice = "";
	[ObservableProperty] private string _inCategory = "식품";
	[ObservableProperty] private bool _inUrgent;
	[ObservableProperty] private string _inLink = "";
	[ObservableProperty] private bool _showMore;
	[ObservableProperty] private List<Section> _groups = new();
	[ObservableProperty] private List<RowItem> _done = new();
	[ObservableProperty] private List<Chip> _frequent = new();
	[ObservableProperty] private string _summary = "";
	[ObservableProperty] private string _unrecordedText = "";
	/// <summary>분류 칩 (사용자가 고친 목록) + 맨 끝 "✎ 분류 편집"</summary>
	public List<Chip> CategoryChips => ShopCategories.Of(_store.Data).Select(c => new Chip(c, c == InCategory))
		.Append(new Chip("✎ 분류 편집", false, null, EditChip)).ToList();
	partial void OnInCategoryChanged(string value) => OnPropertyChanged(nameof(CategoryChips));
	/// <summary>링크 칸 아래 쇼핑몰 이름</summary>
	public string InShopName => ShopLinks.ShopName(InLink) is { Length: > 0 } s ? $"🔗 {s} 링크" : "";
	partial void OnInLinkChanged(string? oldValue, string newValue)
	{
		var value = newValue;
		// 쇼핑앱 '공유' 글을 통째로 붙여넣으면 주소만 남기고, 이름이 비었으면 글로 채움 (PC와 같음)
		if (ShopLinks.Pasted(oldValue, value) && !value.TrimStart().StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			var (text, url) = ShopLinks.Split(value);
			if (string.IsNullOrWhiteSpace(InName) && text != "") InName = text;
			InLink = url;
			return;
		}
		OnPropertyChanged(nameof(InShopName));
	}
	partial void OnInNameChanged(string? oldValue, string newValue)
	{
		var value = newValue;
		// 이름 칸에 링크(공유 글)를 붙여넣으면 링크는 링크 칸으로
		if (ShopLinks.Pasted(oldValue, value))
		{
			var (text, url) = ShopLinks.Split(value);
			if (url != "") { InLink = url; InName = text; ShowMore = true; return; }
		}
		// 예전에 산 적 있으면 분류·가격 채우기 (PC와 같음)
		var h = _store.Data.History.FirstOrDefault(x => x.Name == value.Trim());
		if (h != null) { InCategory = h.Category; if (string.IsNullOrEmpty(InPrice) && h.Price > 0) InPrice = h.Price.ToString("N0"); }
	}

	/// <summary>살 것 선택 모드 (체크해서 한꺼번에 삭제)</summary>
	public LifeSelect Selection { get; }
	public ShoppingVM() => Selection = new LifeSelect(t => ((ShopItem)t).Id, DeleteMany);

	public void Refresh()
	{
		_store.ReloadIfChanged();
		_store.Data.History ??= new();
		var todo = _store.Data.Items.Where(i => !i.IsDone).ToList();
		var groups = todo.GroupBy(i => i.Category)
			.OrderBy(g => ShopCategories.Order(_store.Data, g.Key))
			.Select(g => new Section(g.Key, g.Select(Row), $"{g.Count()}개")).ToList();
		if (!ShopCategories.Of(_store.Data).Contains(InCategory)) InCategory = ShopCategories.First(_store.Data);
		OnPropertyChanged(nameof(CategoryChips));
		Selection.SetRows(groups.SelectMany(s => s.Rows));
		Groups = groups;
		Done = _store.Data.Items.Where(i => i.IsDone).OrderByDescending(i => i.DoneAt).Select(Row).ToList();
		Summary = todo.Count == 0 ? "살 것이 없어요 🎉" : $"살 것 {todo.Count}개" + (todo.Count(i => i.Urgent) is var u && u > 0 ? $" (급한 것 {u}개)" : "") + (todo.Sum(i => i.Price) is var t && t > 0 ? $" · 예상 {t:N0}원" : "");
		var unrec = _store.Data.Items.Where(i => i.IsDone && string.IsNullOrEmpty(i.LedgerEntryId)).ToList();
		UnrecordedText = unrec.Count == 0 ? "" : $"가계부에 안 적은 산 것 {unrec.Count}개 · {unrec.Sum(i => i.Price):N0}원";
		var inList = todo.Select(i => i.Name).ToHashSet();
		Frequent = _store.Data.History.Where(h => !inList.Contains(h.Name)).OrderByDescending(h => h.Count).ThenByDescending(h => h.Last).Take(12)
			.Select(h => new Chip("+ " + h.Name, false, null, h.Name)).ToList();
	}

	private RowItem Row(ShopItem i) => new()
	{
		// 링크 있으면 "🔗 쿠팡"(누르면 열기), 없으면 "⋯"(더 보기: 링크 넣기·찾기·가격·급함·지우기)
		Pill = i.IsDone ? "" : !string.IsNullOrWhiteSpace(i.Link) ? $"🔗 {ShopLinks.ShopName(i.Link)}" : "⋯",
		PillStrong = !string.IsNullOrWhiteSpace(i.Link),
		PillTap = () => MainThread.BeginInvokeOnMainThread(async () =>
		{
			if (!string.IsNullOrWhiteSpace(i.Link)) await OpenUrl(i.Link);
			else await More(i);
		}),
		Icon = i.IsDone ? "☑" : "☐",
		Title = i.Name + (string.IsNullOrWhiteSpace(i.Qty) ? "" : $"  ×{i.Qty}") + (i.Urgent && !i.IsDone ? "  🔥" : ""),
		Sub = string.Join(" · ", new[] { i.Memo, i.IsDone && i.DoneAt is { } d ? (d.Date == DateTime.Today ? d.ToString("오늘 HH:mm") : d.ToString("M월 d일")) : "",
			i.IsDone && !string.IsNullOrEmpty(i.LedgerEntryId) ? "가계부 기록됨" : "" }.Where(s => !string.IsNullOrWhiteSpace(s))),
		Right = i.Price > 0 ? $"{i.Price:N0}원" : "",
		Badge = i.AddedBy, BadgeColor = AppState.OwnerColor(i.AddedBy),
		Done = i.IsDone, Tag = i
	};

	private void Remember(ShopItem it)
	{
		var h = _store.Data.History.FirstOrDefault(x => x.Name == it.Name);
		if (h == null) { h = new ShopHistory { Name = it.Name }; _store.Data.History.Add(h); }
		h.Category = it.Category; if (it.Price > 0) h.Price = it.Price; h.Count++; h.Last = DateTime.Now;
	}

	[RelayCommand]
	private async Task SetCategory(string c)
	{
		if (c == EditChip) { await EditCategories(); return; }
		InCategory = c;
	}

	/// <summary>분류 편집 창 (추가·이름 바꾸기·순서·지우기, PC·맥과 같음)</summary>
	[RelayCommand]
	private async Task EditCategories()
	{
		await ShopCategoryPage.ShowAsync(_store, () => MainThread.BeginInvokeOnMainThread(Refresh));
		Refresh();
	}

	/// <summary>살 것 길게 눌러 끌어서 순서 바꾸기. 다른 분류의 물건 위에 놓으면 그 분류로 옮김</summary>
	public void Move(RowItem a, RowItem b)
	{
		if (a.Tag is not ShopItem x || b.Tag is not ShopItem y || x.IsDone || y.IsDone) return;
		var moved = ListOrder.Move(_store.Data.Items, x, y);
		var recat = x.Category != y.Category;
		if (recat) x.Category = y.Category;
		if (!moved && !recat) return;
		_store.Save(recat ? $"쇼핑 분류 옮김: {x.Name} → {y.Category}" : ListOrder.Label("쇼핑"));
		Refresh();
		AppState.RaiseChanged();
	}
	[RelayCommand] private void ToggleMore() => ShowMore = !ShowMore;

	[RelayCommand]
	private void Add()
	{
		var name = InName.Trim();
		if (name == "") { Toast.Show("살 물건 이름을 적어주세요"); return; }
		var it = new ShopItem
		{
			Id = Guid.NewGuid().ToString("N"), AddedDate = DateTime.Now, Name = name, Qty = InQty.Trim(), Category = InCategory,
			Price = MoneyText.Parse(InPrice) ?? 0, AddedBy = AppState.Me, Urgent = InUrgent, Link = ShopLinks.Normalize(InLink)
		};
		_store.Data.Items.Add(it); Remember(it);
		_store.Save($"쇼핑 추가: {name}");
		InName = ""; InQty = ""; InPrice = ""; InUrgent = false; InLink = "";
		Refresh();
	}

	[RelayCommand]
	private void QuickAdd(string name)
	{
		var h = _store.Data.History.FirstOrDefault(x => x.Name == name);
		if (h == null) return;
		var it = new ShopItem { Id = Guid.NewGuid().ToString("N"), Name = h.Name, Category = h.Category, Price = h.Price, AddedBy = AppState.Me };
		_store.Data.Items.Add(it); Remember(it);
		_store.Save($"쇼핑 추가: {h.Name}");
		Refresh();
	}

	[RelayCommand]
	private async Task Tap(RowItem r)
	{
		if (r.Tag is not ShopItem it) return;
		if (!it.IsDone)
		{
			it.IsDone = true; it.DoneAt = DateTime.Now;
			_store.Save($"쇼핑 샀음: {it.Name}");
			Refresh();
			Toast.Show($"'{it.Name}' 샀어요 ✔", "되돌리기", () => { it.IsDone = false; it.DoneAt = null; _store.Save($"쇼핑 되돌림: {it.Name}"); MainThread.BeginInvokeOnMainThread(Refresh); });
			return;
		}
		var a = await Shell.Current.DisplayActionSheet(it.Name, "닫기", "지우기", "다시 살 것으로");
		if (a == "다시 살 것으로") { it.IsDone = false; it.DoneAt = null; _store.Save($"쇼핑 다시 살 것: {it.Name}"); Refresh(); }
		else if (a == "지우기") Delete(it);
	}

	private static async Task OpenUrl(string url)
	{
		var u = ShopLinks.Normalize(url);
		if (u == "") { Toast.Show("링크 주소가 올바르지 않아요"); return; }
		try { await Launcher.Default.OpenAsync(new Uri(u)); }
		catch { Toast.Show("링크를 열지 못했어요"); }
	}

	[RelayCommand]
	private async Task More(RowItem r) { if (r.Tag is ShopItem it) await More(it); }

	/// <summary>살 것 하나 더 보기: 링크 열기·넣기, 쇼핑에서 찾기, 급함, 가격, 지우기</summary>
	private async Task More(ShopItem it)
	{
		var hasLink = !string.IsNullOrWhiteSpace(it.Link);
		var acts = new List<string>();
		if (hasLink) acts.Add("링크 열기");
		acts.Add(hasLink ? "링크 바꾸기" : "링크 넣기 🔗");
		if (!hasLink) acts.Add("쇼핑에서 찾아보기 🔍");
		acts.Add(it.Urgent ? "급함 해제" : "급함 표시 🔥");
		acts.Add("가격 입력");
		acts.Add($"분류 바꾸기 ({it.Category})");
		var a = await Shell.Current.DisplayActionSheet(it.Name, "닫기", "지우기", acts.ToArray());
		// 안드로이드: 앞 창이 닫히는 중엔 다음 창(분류 고르기·입력)이 안 떠서 잠깐 기다림
		if (a != null && a != "닫기") await Task.Delay(300);
		if (a == "링크 열기") await OpenUrl(it.Link);
		else if (a == "쇼핑에서 찾아보기 🔍") await OpenUrl(ShopLinks.SearchUrl(it.Name));
		else if (a?.StartsWith("링크") == true)
		{
			var s = await Shell.Current.DisplayPromptAsync(it.Name, "상품 주소 (공유 글을 붙여넣어도 돼요, 비우면 링크 지움)", "저장", "취소", initialValue: it.Link ?? "", keyboard: Keyboard.Url);
			if (s == null) return;
			var url = ShopLinks.HasUrl(s) ? ShopLinks.Split(s).Url : "";
			if (s.Trim() != "" && url == "") { Toast.Show("링크 주소를 찾지 못했어요"); return; }
			it.Link = url; _store.Save($"쇼핑 링크: {it.Name}"); Refresh();
		}
		else if (a?.StartsWith("분류 바꾸기") == true)
		{
			var cats = ShopCategories.Of(_store.Data);
			var c = await Shell.Current.DisplayActionSheet($"{it.Name} — 어느 분류로?", "취소", null, cats.Append("✎ 분류 편집").ToArray());
			if (c == "✎ 분류 편집") { await EditCategories(); return; }
			if (c == null || c == "취소" || c == it.Category || !cats.Contains(c)) return;
			it.Category = c; _store.Save($"쇼핑 분류 바꿈: {it.Name} → {c}"); Refresh();
		}
		else if (a == "지우기") Delete(it);
		else if (a?.StartsWith("급함") == true) { it.Urgent = !it.Urgent; _store.Save($"쇼핑 수정: {it.Name}"); Refresh(); }
		else if (a == "가격 입력")
		{
			var p = await Shell.Current.DisplayPromptAsync(it.Name, "가격 (원)", "저장", "취소", keyboard: Keyboard.Numeric, initialValue: it.Price > 0 ? it.Price.ToString("0") : "");
			if (p != null) { it.Price = MoneyText.Parse(p) ?? 0; Remember(it); _store.Save($"쇼핑 수정: {it.Name}"); Refresh(); }
		}
	}

	private void Delete(ShopItem it)
	{
		var idx = _store.Data.Items.IndexOf(it);
		_store.Data.Items.Remove(it);
		_store.Save($"쇼핑 삭제: {it.Name}");
		Refresh();
		Toast.Show($"'{it.Name}' 지웠어요", "되돌리기", () => { _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it); _store.Save($"쇼핑 복구: {it.Name}"); MainThread.BeginInvokeOnMainThread(Refresh); });
	}

	/// <summary>체크한 살 것 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
	private void DeleteMany(List<object> tags)
	{
		var ids = tags.OfType<ShopItem>().Select(i => i.Id).ToHashSet();
		var removed = _store.Data.Items.Select((it, i) => (Idx: i, Item: it)).Where(x => ids.Contains(x.Item.Id)).ToList();
		if (removed.Count == 0) return;
		foreach (var (_, it) in removed) _store.Data.Items.Remove(it);
		_store.Save($"쇼핑 삭제: {removed.Count}개");
		Refresh();
		Toast.Show($"{removed.Count}개를 지웠어요", "되돌리기", () =>
		{
			foreach (var (idx, it) in removed) _store.Data.Items.Insert(Math.Min(idx, _store.Data.Items.Count), it);
			_store.Save($"쇼핑 복구: {removed.Count}개");
			MainThread.BeginInvokeOnMainThread(Refresh);
		});
	}

	[RelayCommand]
	private void ClearDone()
	{
		var done = _store.Data.Items.Where(i => i.IsDone).ToList();
		if (done.Count == 0) return;
		_store.Data.Items.RemoveAll(i => i.IsDone);
		_store.Save($"산 것 정리 {done.Count}개");
		Refresh();
		Toast.Show($"산 것 {done.Count}개를 정리했어요", "되돌리기", () => { _store.Data.Items.AddRange(done); _store.Save("산 것 정리 취소"); MainThread.BeginInvokeOnMainThread(Refresh); });
	}

	/// <summary>산 것(가계부에 아직 안 적은 것)을 한 번에 가계부 지출로 (PC와 같은 규칙)</summary>
	[RelayCommand]
	private async Task RecordToLedger()
	{
		var items = _store.Data.Items.Where(i => i.IsDone && string.IsNullOrEmpty(i.LedgerEntryId)).ToList();
		if (items.Count == 0) { Toast.Show("가계부에 적을 산 것이 없어요"); return; }
		var food = items.Count(i => i.Category is "식품" or "간식/음료");
		var names = string.Join(", ", items.Select(i => i.Name).Take(6)) + (items.Count > 6 ? $" 외 {items.Count - 6}개" : "");
		var entry = new LedgerEntry
		{
			Type = EntryTypes.Expense, Date = DateTime.Today, Amount = items.Sum(i => i.Price),
			Category = food * 2 >= items.Count ? "식비" : "생활용품",
			Description = "장보기", Memo = names, Owner = items.GroupBy(i => i.AddedBy).OrderByDescending(g => g.Count()).First().Key
		};
		var vm = new EntryEditorVM(entry, null, entry.Owner, isCopy: true)
		{
			TitleOverride = "장본 것 가계부에 기록",
			BeforeSave = e =>
			{
				foreach (var i in items) i.LedgerEntryId = e.Id;
				_store.Save($"쇼핑 → 가계부 기록 {items.Count}개");
			}
		};
		await EntryPage.OpenAsync(vm);
	}
}

public static class ShoppingPage
{
	public static Page Create()
	{
		var vm = new ShoppingVM();
		var page = new VmPage("쇼핑 리스트", vm, vm.Refresh);
		var name = Entry(nameof(ShoppingVM.InName), "살 물건 (예: 우유)");
		name.ReturnCommand = vm.AddCommand;
		var addRow = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8 };
		addRow.Add(Box(name)); addRow.Add(new Button { Text = "추가", Style = Sty("Primary"), WidthRequest = 80, Command = vm.AddCommand }, 1);
		var more = new VerticalStackLayout
		{
			Children =
			{
				Chips(vm, nameof(ShoppingVM.CategoryChips), nameof(ShoppingVM.SetCategoryCommand)),
				Field("수량", Entry(nameof(ShoppingVM.InQty), "예: 2, 1팩")),
				Field("예상 가격", Money(nameof(ShoppingVM.InPrice))),
				Field("링크 (상품 주소)", LinkEntry()),
				BoundHint(nameof(ShoppingVM.InShopName)),
				SwitchRow("급해요 🔥", nameof(ShoppingVM.InUrgent))
			}
		}.Visible(nameof(ShoppingVM.ShowMore));
		Entry LinkEntry() { var e = Entry(nameof(ShoppingVM.InLink), "쇼핑앱 '공유' 글이나 주소 붙여넣기"); e.Keyboard = Keyboard.Url; return e; }
		var moreBtn = new Button { Text = "분류·수량·가격·링크 ▾", Style = Sty("Small"), BackgroundColor = Colors.Transparent, HorizontalOptions = LayoutOptions.Start, Command = vm.ToggleMoreCommand };

		var groups = LifeSelectUI.Sections(nameof(ShoppingVM.Groups), vm.TapCommand, vm.Selection, vm.Move);
		var done = Rows(nameof(ShoppingVM.Done), vm.TapCommand);
		page.Content = new ScrollView
		{
			Content = Stack(
				Card(addRow, moreBtn, more, BoundHint(nameof(ShoppingVM.Summary))),
				Card(CardTitle("자주 사는 것 (누르면 바로 추가)"), Chips(vm, nameof(ShoppingVM.Frequent), nameof(ShoppingVM.QuickAddCommand))).Visible($"{nameof(ShoppingVM.Frequent)}.Count"),
				Pad(Hint("물건을 누르면 '샀음'으로 체크돼요. 🔗는 링크 열기, ⋯는 링크·가격·급함·분류. 길게 눌러 끌면 순서·분류를 바꿀 수 있어요."), 16),
				Pad(LifeSelectUI.Header(vm.Selection), 12, 2, 0),
				groups,
				Card(
					CardTitle("산 것 (누르면 되돌리기·지우기)"),
					done,
					BoundHint(nameof(ShoppingVM.UnrecordedText)),
					new HorizontalStackLayout
					{
						Spacing = 8, Margin = new Thickness(0, 8, 0, 0),
						Children =
						{
							new Button { Text = "가계부에 기록", Style = Sty("Small"), Command = vm.RecordToLedgerCommand },
							new Button { Text = "산 것 정리", Style = Sty("Small"), BackgroundColor = Color.FromArgb("#F1F3F6"), TextColor = Col("Sub"), Command = vm.ClearDoneCommand }
						}
					}).Visible($"{nameof(ShoppingVM.Done)}.Count"))
		};
		return page;
	}
}

// ═══════════════════════════════ 일정 ═══════════════════════════════
public class SchedCell
{
	public DateTime Date { get; init; }
	public bool InMonth { get; init; }
	public bool IsSelected { get; init; }
	public string Holiday { get; init; } = "";
	public List<Color> Dots { get; init; } = new();
	public int Day => Date.Day;
	public bool IsToday => Date == DateTime.Today;
	public Color DayColor => Color.FromArgb(Date.DayOfWeek == DayOfWeek.Sunday || Holiday != "" ? "#E5484D" : Date.DayOfWeek == DayOfWeek.Saturday ? "#3D63DD" : "#1F2A44");
	public Color Bg => IsSelected ? Color.FromArgb("#E7EFFE") : Colors.Transparent;
	public Color Ring => IsToday ? Color.FromArgb("#3D63DD") : Colors.Transparent;
	public double Opacity => InMonth ? 1 : 0.4;
	public string HolidayShort => Holiday.Length > 4 ? Holiday[..4] : Holiday;
}

public partial class ScheduleVM : ObservableObject
{
	public readonly LifeStore<ScheduleData> Store = new("schedule.json");
	[ObservableProperty] private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
	[ObservableProperty] private DateTime _selected = DateTime.Today;
	[ObservableProperty] private List<SchedCell> _cells = new();
	[ObservableProperty] private List<RowItem> _dayRows = new();
	[ObservableProperty] private List<RowItem> _upcoming = new();
	public string MonthLabel => Month.ToString("yyyy년 M월") + " ▾";
	public string SelectedLabel => Selected.ToString("M월 d일 dddd") + (KoreanHolidays.Name(Selected) is { } h ? $" · {h}" : "");
	partial void OnMonthChanged(DateTime value) { OnPropertyChanged(nameof(MonthLabel)); Refresh(); }
	partial void OnSelectedChanged(DateTime value)
	{
		OnPropertyChanged(nameof(SelectedLabel));
		if (value.Year != Month.Year || value.Month != Month.Month) Month = new(value.Year, value.Month, 1); else Refresh();
	}
	[RelayCommand] private void PrevMonth() => Month = Month.AddMonths(-1);
	[RelayCommand] private void NextMonth() => Month = Month.AddMonths(1);
	[RelayCommand] private void Today() => Selected = DateTime.Today;
	/// <summary>제목 누르면 연도 → 월 → 일 고르기</summary>
	[RelayCommand] private async Task Jump() { if (await DateJumpPicker.PickAsync(Selected) is { } d) { Month = new(d.Year, d.Month, 1); Selected = d; } }
	[RelayCommand] private void Pick(SchedCell c) => Selected = c.Date;
	[RelayCommand] private Task Add() => VmPage.Push(ScheduleEditPage.Create(this, null, Selected));
	[RelayCommand]
	private async Task Open(RowItem r)
	{
		if (r.Tag is not Occurrence o) return;
		var acts = new List<string> { "수정" };
		if (o.Item.Repeat == "없음") acts.Add(o.Item.IsDone ? "완료 취소" : "완료 ✔");
		var a = await Shell.Current.DisplayActionSheet(o.Title, "닫기", "지우기", acts.ToArray());
		if (a == "수정") await VmPage.Push(ScheduleEditPage.Create(this, o.Item, o.Start));
		else if (a?.StartsWith("완료") == true)
		{
			o.Item.IsDone = !o.Item.IsDone;
			Store.Save($"일정 {(o.Item.IsDone ? "완료" : "완료 취소")}: {o.Item.Title}");
			Refresh();
		}
		else if (a == "지우기") await DeleteAsync(o.Item);
	}

	/// <summary>그날 일정 선택 모드 (체크해서 한꺼번에 삭제)</summary>
	public LifeSelect Selection { get; }
	public ScheduleVM() => Selection = new LifeSelect(t => ((Occurrence)t).Item.Id, DeleteMany, list =>
	{
		var items = list.OfType<Occurrence>().Select(o => o.Item).Distinct().ToList();
		return $"{items.Count}개를 삭제할까요?" + (items.Any(i => i.Repeat != "없음") ? "\n(반복 일정은 모든 회차가 지워져요)" : "");
	});

	/// <summary>체크한 일정 한꺼번에 삭제 (한 개 삭제와 같은 방법, 저장은 한 번, 되돌리기 가능)</summary>
	private void DeleteMany(List<object> tags)
	{
		var ids = tags.OfType<Occurrence>().Select(o => o.Item.Id).ToHashSet();
		var del = Store.Data.Items.Where(i => ids.Contains(i.Id)).ToList();
		if (del.Count == 0) return;
		foreach (var it in del) Store.Data.Items.Remove(it);
		Store.Save($"일정 삭제: {del.Count}개");
		Refresh();
		Toast.Show($"일정 {del.Count}개를 지웠어요", "되돌리기", () => { Store.Data.Items.AddRange(del); Store.Save($"일정 복구: {del.Count}개"); MainThread.BeginInvokeOnMainThread(Refresh); });
	}

	public async Task DeleteAsync(ScheduleItem it)
	{
		if (!await Shell.Current.DisplayAlert("삭제", $"'{it.Title}' 일정을 지울까요?" + (it.Repeat == "없음" ? "" : "\n(반복 일정 전체가 지워져요)"), "지우기", "취소")) return;
		Store.Data.Items.Remove(it);
		Store.Save($"일정 삭제: {it.Title}");
		Refresh();
		Toast.Show("일정을 지웠어요", "되돌리기", () => { Store.Data.Items.Add(it); Store.Save($"일정 복구: {it.Title}"); MainThread.BeginInvokeOnMainThread(Refresh); });
	}

	public void Refresh()
	{
		Store.ReloadIfChanged();
		if (ScheduleLogic.FixUp(Store.Data)) Store.Save("일정 형식 정리");
		var start = Month.AddDays(-(int)Month.DayOfWeek);
		var end = start.AddDays(41);
		var occ = ScheduleLogic.Expand(Store.Data.Items, start, end).ToList();
		Cells = Enumerable.Range(0, 42).Select(i =>
		{
			var d = start.AddDays(i);
			return new SchedCell
			{
				Date = d, InMonth = d.Month == Month.Month, IsSelected = d == Selected.Date, Holiday = KoreanHolidays.Name(d) ?? "",
				Dots = occ.Where(o => o.Start <= d && o.End >= d).Take(3).Select(o => Color.FromArgb(o.Color)).ToList()
			};
		}).ToList();
		var dayRows = ScheduleLogic.Expand(Store.Data.Items, Selected.Date, Selected.Date).OrderBy(o => o.Item.IsAllDay ? 0 : 1).ThenBy(o => o.Item.StartTime).Select(Row).ToList();
		Selection.SetRows(dayRows);
		DayRows = dayRows;
		Upcoming = ScheduleLogic.Expand(Store.Data.Items, DateTime.Today, DateTime.Today.AddDays(60)).Where(o => !o.IsDone).OrderBy(o => o.Start).Take(15).Select(Row).ToList();
	}

	private static RowItem Row(Occurrence o) => new()
	{
		Title = o.Title, Sub = $"{o.DateText} · {o.Sub}", Badge = o.Owner, BadgeColor = Color.FromArgb(o.Color),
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
	[ObservableProperty] private string _error = "";
	public bool IsEdit => _item != null;
	public bool ShowTime => !AllDay;
	public List<Chip> OwnerChips => Owners.List.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
	public List<Chip> CategoryChips => ScheduleLogic.Categories.Select(c => new Chip(c, c == Category)).ToList();
	public List<Chip> RepeatChips => ScheduleLogic.Repeats.Select(c => new Chip(c, c == Repeat)).ToList();
	public List<Chip> RemindChips => ScheduleLogic.Reminds.Select(r => new Chip(r.Text, r.Text == Remind)).ToList();
	partial void OnOwnerChanged(string value) => OnPropertyChanged(nameof(OwnerChips));
	partial void OnCategoryChanged(string value)
	{
		OnPropertyChanged(nameof(CategoryChips));
		if (value is "기념일" or "생일" && Repeat == "없음" && !IsEdit) Repeat = "매년";
	}
	partial void OnRepeatChanged(string value) => OnPropertyChanged(nameof(RepeatChips));
	partial void OnRemindChanged(string value) => OnPropertyChanged(nameof(RemindChips));
	partial void OnAllDayChanged(bool value) => OnPropertyChanged(nameof(ShowTime));
	partial void OnStartChanged(DateTime value) { if (End < value) End = value; }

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
	}
	[RelayCommand] private void SetOwner(string o) => Owner = o;
	[RelayCommand] private void SetCategory(string c) => Category = c;
	[RelayCommand] private void SetRepeat(string r) => Repeat = r;
	[RelayCommand] private void SetRemind(string r) => Remind = r;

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
		if (_item == null) store.Data.Items.Add(it);
		store.Save($"일정 {(_item == null ? "추가" : "수정")}: {it.Title}");
		Toast.Show($"✔ 일정 저장: {it.Title}");
		_list.Refresh();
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
	public static Page Create()
	{
		var vm = new ScheduleVM();
		var page = new VmPage("일정", vm, vm.Refresh);
		var grid = new MonthGrid();
		grid.SetBinding(MonthGrid.ItemsProperty, nameof(ScheduleVM.Cells));
		grid.Template = new DataTemplate(() =>
		{
			var day = Bound(nameof(SchedCell.Day), 13, true); day.HorizontalOptions = LayoutOptions.Center;
			day.SetBinding(Label.TextColorProperty, nameof(SchedCell.DayColor));
			var hol = Bound(nameof(SchedCell.HolidayShort), 8.5, color: "Up"); hol.HorizontalOptions = LayoutOptions.Center;
			var dots = new HorizontalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Center };
			dots.SetBinding(BindableLayout.ItemsSourceProperty, nameof(SchedCell.Dots));
			BindableLayout.SetItemTemplate(dots, new DataTemplate(() =>
			{
				var b = new BoxView { WidthRequest = 6, HeightRequest = 6, CornerRadius = 3 };
				b.SetBinding(BoxView.ColorProperty, ".");
				return b;
			}));
			var cell = new Border
			{
				HeightRequest = 54, StrokeThickness = 1.5, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, Padding = new Thickness(0, 3),
				Content = new VerticalStackLayout { Spacing = 1, Children = { day, dots, hol } }
			};
			cell.SetBinding(Border.StrokeProperty, nameof(SchedCell.Ring));
			cell.SetBinding(VisualElement.BackgroundColorProperty, nameof(SchedCell.Bg));
			cell.SetBinding(VisualElement.OpacityProperty, nameof(SchedCell.Opacity));
			var t = new TapGestureRecognizer { Command = vm.PickCommand };
			t.SetBinding(TapGestureRecognizer.CommandParameterProperty, ".");
			cell.GestureRecognizers.Add(t);
			return cell;
		});
		var week = new Grid();
		var names = new[] { "일", "월", "화", "수", "목", "금", "토" };
		for (int i = 0; i < 7; i++)
		{
			week.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			week.Add(new Label { Text = names[i], FontSize = 12, HorizontalOptions = LayoutOptions.Center, TextColor = Color.FromArgb(i == 0 ? "#E5484D" : i == 6 ? "#3D63DD" : "#6B7280") }, i);
		}
		var today = new Button { Text = "오늘", Style = Sty("Small"), Command = vm.TodayCommand, HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 16, 0) };
		page.Content = new Grid
		{
			Children =
			{
				new ScrollView { Content = Stack(
					Nav(nameof(ScheduleVM.MonthLabel), vm.PrevMonthCommand, vm.NextMonthCommand, vm.JumpCommand),
					today,
					new Border { Style = Sty("Card"), Padding = new Thickness(6, 8), Content = new VerticalStackLayout { Children = { week, grid } } },
					Card(Bound(nameof(ScheduleVM.SelectedLabel), 15, true), Hint("일정이 없어요. + 로 추가하세요.").Visible($"{nameof(ScheduleVM.DayRows)}.Count", invert: true),
						LifeSelectUI.Header(vm.Selection), LifeSelectUI.Rows(nameof(ScheduleVM.DayRows), vm.OpenCommand, vm.Selection)),
					Card(CardTitle("다가오는 일정 (60일)"), Rows(nameof(ScheduleVM.Upcoming), vm.OpenCommand))) },
				Fab(vm.AddCommand)
			}
		};
		return page;
	}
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
		times.Visible(nameof(ScheduleEditVM.ShowTime));
		var dates = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 8 };
		dates.Add(Field("시작", Date(nameof(ScheduleEditVM.Start)))); dates.Add(Field("끝", Date(nameof(ScheduleEditVM.End))), 1);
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
				SwitchRow("하루 종일", nameof(ScheduleEditVM.AllDay)),
				times,
				new Label { Text = "반복", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.RepeatChips), nameof(ScheduleEditVM.SetRepeatCommand)),
				new Label { Text = "알림 (앱을 켤 때 알려줘요)", Style = Sty("Field") }, Chips(vm, nameof(ScheduleEditVM.RemindChips), nameof(ScheduleEditVM.SetRemindCommand)),
				Field("장소 (선택)", Entry(nameof(ScheduleEditVM.Place))),
				Field("메모 (선택)", Editor(nameof(ScheduleEditVM.Memo), "", 60)),
				err, del
			}
		}, Button("저장", "Primary", vm.SaveCommand));
		return page;
	}
}

// ═══════════════════════ 생활 목록 공통: 선택 모드 (체크해서 한꺼번에 삭제) ═══════════════════════
/// <summary>
/// 목록의 "선택" 모드: 줄마다 체크 칸, 줄을 누르면 (열지 않고) 체크만 바뀜, 전체 선택, 선택 삭제 (N), 취소.
/// 체크 상태는 화면에만 두고 저장 데이터에는 안 넣음. 줄은 RowItem.Tag의 key(Id)로 기억해서 목록을 새로 그려도 유지.
/// </summary>
public partial class LifeSelect : ObservableObject
{
	private readonly Func<object, string> _key;
	private readonly Action<List<object>> _delete;
	private readonly Func<List<object>, string>? _confirm;
	private readonly HashSet<string> _checked = new();
	private readonly Dictionary<CheckBox, string> _boxes = new();
	private List<RowItem> _rows = new();

	[ObservableProperty] private bool _isOn;
	[ObservableProperty] private int _count;
	public bool HasChecked => Count > 0;
	public string DeleteText => $"선택 삭제 ({Count})";
	public bool AllChecked => _rows.Count > 0 && Count == _rows.Count;
	public string AllText => AllChecked ? "☑ 전체 선택" : "☐ 전체 선택";
	public bool CanStart => !IsOn && _rows.Count > 0;

	public LifeSelect(Func<object, string> key, Action<List<object>> delete, Func<List<object>, string>? confirm = null)
	{
		_key = key; _delete = delete; _confirm = confirm;
	}

	partial void OnIsOnChanged(bool value) { if (!value) _checked.Clear(); Sync(); }
	partial void OnCountChanged(int value) { OnPropertyChanged(nameof(HasChecked)); OnPropertyChanged(nameof(DeleteText)); }

	/// <summary>목록을 새로 만들기 직전에 (지금 보이는 줄). 안 보이게 된 줄의 체크는 지움</summary>
	public void SetRows(IEnumerable<RowItem> rows)
	{
		_rows = rows.Where(r => r.Tag != null).ToList();
		_checked.IntersectWith(_rows.Select(r => _key(r.Tag!)));
		_boxes.Clear();
		if (_rows.Count == 0 && IsOn) IsOn = false; else Sync();
	}

	public bool IsChecked(RowItem r) => r.Tag != null && _checked.Contains(_key(r.Tag));

	public void Toggle(RowItem r)
	{
		if (r.Tag == null) return;
		var k = _key(r.Tag);
		if (!_checked.Remove(k)) _checked.Add(k);
		Sync();
	}

	/// <summary>줄의 체크 칸을 기억 (BindingContext가 바뀔 때)</summary>
	public void Register(CheckBox cb, RowItem? r)
	{
		if (r?.Tag == null) { _boxes.Remove(cb); return; }
		var k = _key(r.Tag);
		_boxes[cb] = k;
		cb.IsChecked = _checked.Contains(k);
	}

	[RelayCommand] private void Start() => IsOn = true;
	[RelayCommand] private void Cancel() => IsOn = false;

	[RelayCommand]
	private void ToggleAll()
	{
		if (AllChecked) _checked.Clear();
		else foreach (var r in _rows) _checked.Add(_key(r.Tag!));
		Sync();
	}

	[RelayCommand]
	private async Task DeleteChecked()
	{
		var list = _rows.Where(IsChecked).Select(r => r.Tag!).ToList();
		if (list.Count == 0) return;
		var msg = _confirm?.Invoke(list) ?? $"{list.Count}개를 삭제할까요?";
		if (!await Shell.Current.DisplayAlert("삭제 확인", msg, "삭제", "취소")) return;
		IsOn = false;   // 체크도 지움
		_delete(list);
	}

	private void Sync()
	{
		foreach (var (cb, k) in _boxes) cb.IsChecked = _checked.Contains(k);
		Count = _rows.Count(IsChecked);
		OnPropertyChanged(nameof(AllChecked)); OnPropertyChanged(nameof(AllText)); OnPropertyChanged(nameof(CanStart));
	}
}

/// <summary>선택 모드 화면 부품: 머리줄 버튼 + 체크 칸이 붙는 목록 (UI.Rows / UI.Sections와 같은 모양)</summary>
public static class LifeSelectUI
{
	/// <summary>"선택" 버튼 / 선택 모드: 전체 선택 · 선택 삭제 (N) · 취소</summary>
	public static View Header(LifeSelect sel)
	{
		var start = new Button { Text = "선택", Style = Sty("Small"), BackgroundColor = Color.FromArgb("#F1F3F6"), TextColor = Col("Sub"), HorizontalOptions = LayoutOptions.End, Command = sel.StartCommand };
		start.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(LifeSelect.CanStart), source: sel));
		var all = new Button { Style = Sty("Small"), BackgroundColor = Color.FromArgb("#F1F3F6"), TextColor = Col("Text"), Command = sel.ToggleAllCommand };
		all.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, new Binding(nameof(LifeSelect.AllText), source: sel));
		var del = new Button { Style = Sty("Small"), BackgroundColor = Color.FromArgb("#FDECEC"), TextColor = Color.FromArgb("#E5484D"), Command = sel.DeleteCheckedCommand };
		del.SetBinding(Microsoft.Maui.Controls.Button.TextProperty, new Binding(nameof(LifeSelect.DeleteText), source: sel));
		del.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(LifeSelect.HasChecked), source: sel));
		var cancel = new Button { Text = "취소", Style = Sty("Small"), BackgroundColor = Colors.Transparent, TextColor = Col("Sub"), Command = sel.CancelCommand };
		var mode = new HorizontalStackLayout { Spacing = 6, Children = { all, del, cancel } };
		mode.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(LifeSelect.IsOn), source: sel));
		var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
		g.Add(mode, 0); g.Add(start, 1);
		return g;
	}

	/// <summary>RowItem 목록 + 선택 모드 체크 칸</summary>
	public static VerticalStackLayout Rows(string itemsPath, System.Windows.Input.ICommand tap, LifeSelect sel, Action<RowItem, RowItem>? onDrop = null)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() => Row(tap, sel, onDrop)));
		return v;
	}

	/// <summary>Section 목록 (묶음마다 카드) + 선택 모드 체크 칸</summary>
	public static VerticalStackLayout Sections(string itemsPath, System.Windows.Input.ICommand tap, LifeSelect sel, Action<RowItem, RowItem>? onDrop = null)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var head = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
			head.Add(Bound(nameof(Section.Title), 15, true)); head.Add(Bound(nameof(Section.Right), 13.5, true, "Sub"), 1);
			head.SetBinding(VisualElement.IsVisibleProperty, nameof(Section.HasTitle));
			var rows = new VerticalStackLayout();
			rows.SetBinding(BindableLayout.ItemsSourceProperty, nameof(Section.Rows));
			BindableLayout.SetItemTemplate(rows, new DataTemplate(() => Row(tap, sel, onDrop)));
			return new Border { Style = Sty("Card"), Content = new VerticalStackLayout { Children = { head, rows } } };
		}));
		return v;
	}

	/// <summary>한 줄: 선택 모드면 왼쪽에 체크 칸이 보이고, 누르면 체크만 바뀜 (아니면 원래 동작)</summary>
	private static View Row(System.Windows.Input.ICommand tap, LifeSelect sel, Action<RowItem, RowItem>? onDrop)
	{
		var cb = new CheckBox { InputTransparent = true, VerticalOptions = LayoutOptions.Center, MinimumWidthRequest = 0, Margin = new Thickness(-8, 0, 4, 0), Color = Col("Brand") };
		cb.SetBinding(VisualElement.IsVisibleProperty, new Binding(nameof(LifeSelect.IsOn), source: sel));
		cb.BindingContextChanged += (_, _) => sel.Register(cb, cb.BindingContext as RowItem);
		var g = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, BackgroundColor = Colors.Transparent };
		g.Add(cb, 0); g.Add(RowView(null), 1);
		var t = new TapGestureRecognizer();
		t.Tapped += (_, _) =>
		{
			if (g.BindingContext is not RowItem r) return;
			if (sel.IsOn) sel.Toggle(r);
			else if (tap.CanExecute(r)) tap.Execute(r);
		};
		g.GestureRecognizers.Add(t);
		if (onDrop != null) ReorderUI.Attach(g, (a, b) => { if (a is RowItem x && b is RowItem y) onDrop(x, y); });   // 길게 눌러 끌어서 순서 바꾸기
		return g;
	}
}
