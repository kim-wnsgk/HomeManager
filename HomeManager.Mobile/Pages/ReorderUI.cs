using HomeManager.Mobile.Services;
using System.Windows.Input;
using static HomeManager.Mobile.Services.UI;

namespace HomeManager.Mobile.Pages;

/// <summary>끌어 놓기 결과: Dragged(끈 줄의 항목)를 Target(놓은 줄의 항목) 자리로</summary>
public record ReorderPair(object Dragged, object Target);

/// <summary>
/// 폰 목록 줄에 '길게 눌러 끌어서 순서 바꾸기'를 붙이는 도우미 (Services/Reorder.cs 사용).
/// 템플릿 줄은 BindingContext가 나중에 들어오므로, 그때마다 Reorder.Enable을 다시 연결함.
/// XAML: pg:ReorderUI.DropCommand="{Binding ..., Path=MoveXxxCommand}" (매개변수 = ReorderPair)
/// </summary>
public static class ReorderUI
{
	public static readonly BindableProperty DropCommandProperty = BindableProperty.CreateAttached(
		"DropCommand", typeof(ICommand), typeof(ReorderUI), null, propertyChanged: (b, o, n) =>
		{
			if (b is not View v || n == null || _hooked.TryGetValue(v, out _)) return;
			_hooked.Add(v, new object());   // 한 번만 연결 (명령은 놓을 때 다시 읽음)
			Attach(v, (a, t) => GetDropCommand(v)?.Execute(new ReorderPair(a, t)));
		});
	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, object> _hooked = new();
	public static ICommand? GetDropCommand(BindableObject b) => (ICommand?)b.GetValue(DropCommandProperty);
	public static void SetDropCommand(BindableObject b, ICommand? v) => b.SetValue(DropCommandProperty, v);

	/// <summary>줄(View)에 끌어 놓기를 붙임. 항목 = 그 줄의 BindingContext</summary>
	public static void Attach(View v, Action<object, object> onDrop)
	{
		List<IGestureRecognizer>? added = null;
		object? current = null;
		void Hook()
		{
			var ctx = v.BindingContext;
			if (ReferenceEquals(ctx, current)) return;
			if (added != null) { foreach (var g in added) v.GestureRecognizers.Remove(g); added = null; }
			current = ctx;
			if (ctx == null) return;
			var before = v.GestureRecognizers.ToList();
			Reorder.Enable(v, ctx, onDrop);
			added = v.GestureRecognizers.Except(before).ToList();
		}
		v.BindingContextChanged += (_, _) => Hook();
		Hook();
	}

	/// <summary>UI.Rows와 같은 모양 + 끌어서 순서 바꾸기 (항목 = RowItem)</summary>
	public static VerticalStackLayout Rows(string itemsPath, ICommand? tap, Action<RowItem, RowItem> onDrop)
	{
		var v = new VerticalStackLayout();
		v.SetBinding(BindableLayout.ItemsSourceProperty, itemsPath);
		BindableLayout.SetItemTemplate(v, new DataTemplate(() =>
		{
			var row = RowView(tap);
			Attach(row, (a, b) => { if (a is RowItem x && b is RowItem y) onDrop(x, y); });
			return row;
		}));
		return v;
	}

	/// <summary>순서 바꾸기 공통: 같은 목록 안에서 옮기고 저장 (가계부 데이터)</summary>
	public static void MoveAndSave<T>(List<T> list, T item, T target, string what)
	{
		if (HomeManager.Core.Helpers.ListOrder.Move(list, item, target))
			AppState.Save(HomeManager.Core.Helpers.ListOrder.Label(what));
	}
}
