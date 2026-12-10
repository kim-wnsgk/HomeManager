using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Mobile.Services;
using HomeManager.Transaction.Models;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.ViewModels;

/// <summary>화면 공통: 데이터, 보는 사람 필터</summary>
public abstract partial class PageVM : ObservableObject
{
	protected static LedgerStore Store => AppState.Store;
	protected static LedgerData Data => Store.Data;
	public string Owner => AppState.Owner;

	[ObservableProperty] private List<Chip> _ownerChips = new();

	public void RefreshAll()
	{
		OwnerChips = new[] { Owners.All, Owners.Husband, Owners.Wife, Owners.Joint }
			.Select(o => new Chip(o, o == Owner, AppState.OwnerColor(o))).ToList();
		OnPropertyChanged(nameof(Owner));
		Refresh();
	}
	public abstract void Refresh();

	[RelayCommand] private void SetOwner(string owner) => AppState.Owner = owner;
}

/// <summary>고를 수 있는 동그란 버튼 하나</summary>
public class Chip
{
	public Chip(string text, bool selected, Color? accent = null, string? value = null)
	{
		Text = text; Selected = selected; Accent = accent ?? Color.FromArgb("#3D63DD"); Value = value ?? text;
	}
	public string Text { get; }
	public string Value { get; }
	public bool Selected { get; }
	public Color Accent { get; }
	public Color Bg => Selected ? Accent : Colors.White;
	public Color Fg => Selected ? Colors.White : Color.FromArgb("#1F2A44");
	public Color Border => Selected ? Accent : Color.FromArgb("#E5E8EE");
}

/// <summary>내역 한 줄</summary>
public class EntryItem
{
	public LedgerEntry Entry { get; }
	public EntryItem(LedgerEntry e)
	{
		Entry = e;
		MethodText = AppState.Store.EntryMethodLabel(e);
		var ic = AppState.Store.EntryMethodIcon(e);
		HasPayIcon = ic != null;
		if (ic != null)
		{
			PayIconText = ic.Text; PayIconBg = Color.FromArgb(ic.Bg); PayIconFg = Color.FromArgb(ic.Fg);
			PayIconFont = ic.Text.Length <= 2 ? (ic.Text.Any(c => c > 0x3000) ? 5.8 : 6.8) : 5.2;
		}
	}
	/// <summary>결제수단 앞 작은 은행·카드사 아이콘</summary>
	public bool HasPayIcon { get; }
	public string PayIconText { get; } = "";
	public Color PayIconBg { get; } = Colors.Transparent;
	public Color PayIconFg { get; } = Colors.White;
	public double PayIconFont { get; } = 6;
	public string Title => string.IsNullOrWhiteSpace(Entry.Description) ? Entry.Category : Entry.Description;
	public string MethodText { get; }
	// 내용이 없으면 제목이 분류라서 아래 줄에서는 분류를 빼서 같은 말이 두 번 안 나오게
	public string Sub => string.Join(" · ", new[] { Title == Entry.Category ? "" : Entry.Category, MethodText, Entry.Installment > 1 ? $"{Entry.Installment}개월" : "", string.IsNullOrEmpty(Entry.RecurringId) ? "" : "고정" }
		.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
	/// <summary>메모 한 줄 ("📝 메모") — 메모가 있을 때만 목록에 보임</summary>
	public bool HasMemo => !string.IsNullOrWhiteSpace(Entry.Memo);
	public string MemoText => HasMemo ? "📝 " + Entry.Memo.Trim().ReplaceLineEndings(" ") : "";
	public string DateText => Entry.Date.ToString("M.d (ddd)");
	public string OwnerText => Entry.Owner;
	public Color OwnerColor => AppState.OwnerColor(Entry.Owner);
	public string AmountText => Entry.Type switch
	{
		EntryTypes.Income => $"+{Entry.Amount:N0}원",
		EntryTypes.Expense => $"-{Entry.Amount:N0}원",
		_ => $"{Entry.Amount:N0}원"
	};
	public Color AmountColor => Color.FromArgb(Entry.Type switch
	{
		EntryTypes.Income => "#1E9E6A",
		EntryTypes.Expense => "#1F2A44",
		_ => "#6B7280"
	});
	public string TypeMark => Entry.Type switch { EntryTypes.Transfer => "이체", EntryTypes.CardPayment => "카드대금", _ => "" };
	public bool HasTypeMark => TypeMark != "";
}

/// <summary>날짜별 묶음 (내역 목록)</summary>
public class DayGroup : List<EntryItem>
{
	public DayGroup(DateTime date, IEnumerable<EntryItem> items) : base(items)
	{
		Date = date;
		var exp = this.Where(i => i.Entry.Type == EntryTypes.Expense).Sum(i => i.Entry.Amount);
		var inc = this.Where(i => i.Entry.Type == EntryTypes.Income).Sum(i => i.Entry.Amount);
		TotalText = string.Join("  ", new[] { inc > 0 ? $"+{inc:N0}" : "", exp > 0 ? $"-{exp:N0}" : "" }.Where(s => s != ""));
	}
	public DateTime Date { get; }
	public string DateText => Date.ToString("M월 d일 dddd") + (HomeManager.Core.Helpers.KoreanHolidays.Name(Date) is { } h ? $" · {h}" : "");
	public string TotalText { get; }
}

/// <summary>막대 한 줄 (분류별 지출 등)</summary>
public record Bar(string Name, decimal Amount, double Ratio, string Sub, Color Color)
{
	public string AmountText => $"{Amount:N0}원";
	public GridLength Fill => new(Math.Max(0.001, Ratio), GridUnitType.Star);
	public GridLength Rest => new(Math.Max(0.001, 1 - Ratio), GridUnitType.Star);
	public static List<Bar> From(IEnumerable<(string name, decimal amount, string sub)> items, string color)
	{
		var list = items.Where(x => x.amount != 0).OrderByDescending(x => x.amount).ToList();
		var max = list.Count == 0 ? 1 : list.Max(x => Math.Abs(x.amount));
		return list.Select(x => new Bar(x.name, x.amount, max == 0 ? 0 : (double)(Math.Abs(x.amount) / max), x.sub, Color.FromArgb(color))).ToList();
	}
}

/// <summary>고를 항목 (계좌/카드): 피커에 "남편 · 현대카드 M · 신용 14일" 처럼</summary>
public record Opt(string Id, string Text, string Owner = "", string Sub = "", string Group = "")
{
	public string Display => string.Join(" · ", new[] { Owner, Text, Sub }.Where(s => !string.IsNullOrEmpty(s)));
	/// <summary>은행·카드사 동그란 아이콘 (계좌·카드만)</summary>
	public BankIcons.Icon? Icon { get; init; }
	/// <summary>선택 목록에서 묶는 이름 (계좌 종류 / 신용카드·체크카드) — GroupPicker가 이걸로 묶어 보여줌</summary>
	public static Opt Of(AccountInfo a) =>
		new(a.Id, BankIcons.ShortName(a), a.Owner, $"{AppState.Store.AccountBalance(a) + AppState.Store.StockValueOf(a):N0}원", a.Kind) { Icon = BankIcons.ForAccount(a) };
	public static Opt Of(CardInfo c) =>
		new(c.Id, BankIcons.ShortName(c), c.Owner,
			c.Kind == PayMethods.Credit ? $"신용 {c.PaymentDay}일" : c.Kind == PayMethods.EasyPay ? EasySub(c) : "체크 · 바로 출금",
			c.Kind == PayMethods.Credit ? "신용카드" : c.Kind == PayMethods.EasyPay ? "간편결제" : "체크카드") { Icon = BankIcons.ForCard(c) };
	private static string EasySub(CardInfo c) =>
		AppState.Store.CardName(c.LinkedCardId) is { Length: > 0 } card ? $"→ {card}" : AppState.Store.AccountName(c.LinkedAccountId) is { Length: > 0 } acc ? $"→ {acc}" : "간편결제";
	public static readonly Opt None = new("", "(선택 안 함)");
}
