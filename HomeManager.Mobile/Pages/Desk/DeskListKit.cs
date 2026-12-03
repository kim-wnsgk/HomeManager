using HomeManager.Core.Helpers;
using HomeManager.Mobile.Services;

namespace HomeManager.Mobile.Pages.Desk;

/// <summary>맥 화면 공통: 끌어서 순서 바꾸기(줄에 붙이기) + 내역 메모 둘째 줄</summary>
internal static class DeskListKit
{
	/// <summary>
	/// 표(DK.Table) 칸 안에 ⋮⋮ 손잡이 + 내용. 칸이 줄(Grid)에 들어가는 순간 그 줄 전체에 끌기/놓기를 붙임 (줄 누르기는 그대로)
	/// </summary>
	public static View GripCell(View content, object item, Action<object, object> onDrop)
	{
		var h = new HorizontalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center, Children = { Reorder.Handle(), content } };
		AttachToParentRow(h, item, onDrop);
		return h;
	}

	/// <summary>칸(view)이 들어간 줄(부모 Grid)에 끌기/놓기 붙이기</summary>
	public static void AttachToParentRow(View cell, object item, Action<object, object> onDrop)
	{
		bool done = false;
		cell.ParentChanged += (_, _) =>
		{
			if (done || cell.Parent is not View row) return;
			done = true;
			Reorder.Enable(row, item, onDrop);
		};
	}

	/// <summary>목록에서 옮기고 가계부 저장 (되돌리기·변경 기록·동기화) — 화면은 AppState.Changed로 새로 그려짐</summary>
	public static void MoveAndSave<T>(IList<T> list, T item, T target, string what)
	{
		if (ListOrder.Move(list, item, target)) AppState.Save(ListOrder.Label(what));
	}

	/// <summary>내역 메모 둘째 줄 ("📝 메모", 회색 12, 길면 … · 마우스 올리면 전체). 메모가 없으면 null</summary>
	public static Label? MemoLine(string? memo)
	{
		if (string.IsNullOrWhiteSpace(memo)) return null;
		var l = new Label
		{
			Text = "📝 " + memo.Trim().ReplaceLineEndings(" "), FontSize = 12, TextColor = DK.Sub,
			MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center,
		};
		ToolTipProperties.SetText(l, memo.Trim());
		return l;
	}

	/// <summary>main 아래에 메모 줄을 붙인 묶음 (메모 없으면 main 그대로)</summary>
	public static View WithMemo(View main, string? memo)
	{
		var line = MemoLine(memo);
		if (line == null) return main;
		return new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { main, line } };
	}
}
